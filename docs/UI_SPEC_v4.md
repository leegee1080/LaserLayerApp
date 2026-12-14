# LaserLayer 1.3 UI changes (agent D)

These changes apply on top of UI_SPEC_v3/v2/v1, which still hold everywhere this spec is silent. The core is already done:
- `src/Contracts.cs`: `DesignRecipe`, `LaserLayerProject`.
- `src/ProjectFile.cs`: `Save`, `Load`, `Rebuild`, `Extension`, `Filter`.
- `src/Exporter.cs`: `SheetBaseName`, `SheetOutputFolderFor`.

## 1. Choose which designs the sheet exports

**Designs list**
- "Designs on the sheet" becomes a CheckedListBox `lstDesigns`. Each design has a tick, and every design is ticked by default.
- Ticked designs are exported. An unticked design keeps its cells, so the layout does not move.
- In the grid view an unticked design's pieces are drawn faded (blend about 70% towards white) with no marching ants. Its cell number stays visible.
- At least one design must stay ticked; if none is, Export is disabled.
- A small grey note under the list reads "Untick a design to leave it out of the export. Its cells stay reserved."

**Export**
- `sheetCells` stays as it is. The cells passed to the builder are a copy where every item of an unticked design gets -1: `SheetBuilder.Build(sheetItems, exportCells, ...)` (cell -1 means "not on the sheet").
- Use that exported subset for the Preview page sheet entries, the file list, the size line and the sizes note.

**Naming**
- Sheet base name: `sb = Exporter.SheetBaseName(names of the ticked designs in sheet order: tray designs first, then the current one)`. Examples: "ori", "ori-Axe".
- Files: `Exporter.PlanSheetFiles(sb, sheetResult)`, giving `ori-Axe_sheet_engrave.png` and `ori-Axe_sheet_cutout.png`, plus the sizes note `Exporter.SizesFileName(sb)` = `ori-Axe_sizes.txt`.
- Folder: `Exporter.SheetOutputFolderFor(sourcePath, exportParent ?? settings.DefaultOutputFolder, sb)`, for example `...\ori-Axe_sheet`. The output-folder box shows it in sheet mode.
- The stale-file check uses `sb`. Separate-files mode is unchanged (`<name>_layers`, `<name>_L0_...`).

**Tray entries**
- Tray entries must now keep their recipe. Each tray item holds a `DesignRecipe` (name, source path, source gray, invert, auto/threshold, width, `LayerBuilder.ClonePlan(plan)`) plus its processed/result.
- Build the recipe for the current design the same way when it is added or copied.

## 2. Project files (.laserlayer)

**File menu**, top to bottom:
- Open image… (Ctrl+O)
- Open project… (Ctrl+Shift+O)
- separator
- Save project (Ctrl+S)
- Save project as… (Ctrl+Shift+S)
- separator
- Exit

Save is disabled until an image is open. Add the new items to Help > Keyboard shortcuts and to the header shortcut strip for the non-layer pages.

**Build the project to save** (`BuildProject()`):
- `Current` = the recipe of the current design: name, sourcePath, `sourceGray` (as loaded), invert checkbox, Auto checkbox, `trackTh.Value`, `widthMm`, `ClonePlan(plan)`.
- `Tray` = the tray recipes.
- `SheetCells` = `sheetCells`; `SheetInclude` = the tick states.
- `ExportMode` = the current radio; `Step` = `CurrentStep`; `PxPerMm` = `settings.PxPerMm`.

**Save project**
- If the project has no file yet, behave like Save as. Otherwise call `ProjectFile.Save(projectPath, BuildProject())`.
- Save as: a SaveFileDialog with `ProjectFile.Filter`. The default name is the design name + ".laserlayer"; the default folder is the image's folder.
- After saving: `projectPath` = the path, `dirty` = false, update the title, status "Saved project to …".

**Title**
- `LaserLayer - <project file name or image name>`, followed by ` *` when there are unsaved changes.

**Dirty flag** (`dirty`)
- Set to true after:
  - any layer-page action, layer-count change or width/threshold/invert change;
  - tray add/copy/remove, cell swap or assignment, or design tick change;
  - export-mode change.
- Set to false after Save, after Open project, and on a new image. A new image is a new project, so `projectPath` = null.
- Before Open image, Open project, drag-drop or closing the window, if `dirty` and not Unattended:
  - Ask "Save changes to <name>?" with Yes / No / Cancel.
  - Yes saves first. If that save is cancelled or fails, stop.
  - Cancel aborts the action.
  - In Unattended mode, carry on as if No.

**Open project** (`public bool OpenProject(string path)`, also a test hook)
1. `ProjectFile.Load`. On InvalidDataException, show the message via the usual error path and return false.
2. Inside `RunBusy`, rebuild every tray design with `ProjectFile.Rebuild(recipe, settings.PxPerMm, ...)` and restore the tray.
3. Restore the current design:
   - `sourcePath` and `sourceGray` = `SourceGray`.
   - Set the invert, Auto, threshold and width controls under suppress.
   - `plan` = the project's plan.
   - Clear the undo stack and the selection.
   - Restore `sheetCells`, the include ticks (default all ticked) and the export mode.
4. Go to the saved step, clamped to 1..StepCount, running Prepare/Build on the way (as GoToStep does).
5. `projectPath` = path, `dirty` = false, update the title. Also remember `settings.LastOpenFolder`.

**Opening a project from outside**
- Drag-and-drop accepts `*.laserlayer` too, which opens the project.
- `StartupFile` with the `.laserlayer` extension also opens the project (decide inside MainForm).

**Test hooks**: `public string ProjectPath`, `public bool Dirty`, `public bool SaveProjectTo(string path)` (no dialog), `public bool OpenProject(string path)`, `public void SetDesignIncluded(int index, bool included)` (index in the designs list order), `public string SheetBaseName` (get, for the current ticks).

## Names the lead's tests reflect on (keep them)
- Earlier names: `curLevel, selection, levels, plan, processed, result, cvLayers, cvPreview, lstPreview, lblSizeBig, exportParent, rbOutLayers, rbOutSheet, btnExport, btnOpenFolder, btnNext, btnBack, btnSelAll, btnClearSel, btnUndo, btnResetSel, btnResetLayer, chkOnLayer, chkHole, chkMerge, chkJoin, chkEngrave, cboEffect, LastError, ApplyPreferences, OnDragEnter, OnDragDrop`.
- Public sheet hooks: `SheetCells, SheetItemCount, SheetSwapCells, AddCopyToSheet`.
- New names: `lstDesigns, projectPath, dirty`.
