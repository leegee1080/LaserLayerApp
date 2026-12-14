# LaserLayer 1.2 UI changes (agent D)

These are changes on top of docs/UI_SPEC_v2.md and docs/UI_SPEC.md; everything not mentioned stays.
The core APIs already exist (see src/LayerBuilder.cs "1.2: toggle tools and page reset", src/EngraveEffects.cs,
src/SheetBuilder.cs, src/Contracts.cs: ToolState, LegendColors, EngraveEffect, SheetItem, SheetGrid).

## 1. Layer page tools become toggles
Use CheckBoxes with `Appearance = Appearance.Button` (pressed = Checked) for the feature tools. Each one shows whether
the selected pieces already have that feature. Clicking a pressed toggle removes the feature.

| Group | Control | On | Off |
|---|---|---|---|
| Cut out | `chkOnLayer` "Cut on this layer" (Ctrl+L) | `LayerBuilder.SetOnLayer(processed, plan, levels, sel, curLevel, true)` | same with `false` |
| Cut out | `chkHole` "Through-hole" (Ctrl+H) | `LayerBuilder.SetHole(processed, plan, levels, sel, curLevel, true)` | `false` |
| Cut out | `chkMerge` "Merge into surrounding" (Ctrl+M) | `LayerBuilder.SetMerged(processed, plan, levels, sel, curLevel, true)` | `false` (this replaces Keep as piece) |
| Cut out | `chkJoin` "Join together" (Ctrl+J) | `LayerBuilder.SetJoined(processed, plan, selList, curLevel, true)` (needs 2+) | `false` |
| Engrave | `chkEngrave` "Engrave" (Ctrl+E) | `LayerBuilder.SetEngrave(processed, plan, sel, curLevel, true)` | `false` |
| Engrave | `cboEffect` ComboBox (DropDownList) of `EngraveEffects.AllNames()`, labelled "Effect" | on user change: `LayerBuilder.SetEffect(processed, plan, sel, curLevel, (EngraveEffect)index)` (this also engraves the pieces) | – |

The Engrave group also has a small grey wrapping label showing `EngraveEffects.Description(effect)` for the effect in the box.

Removed buttons: Add to this layer, Remove from this layer, Keep as piece, Don't engrave.

Other buttons:
- Select group: `btnSelAll` "Select all" (Ctrl+A) and `btnClearSel` "Clear selection" (Esc).
- Edit group:
  - `btnResetSel` "Reset to automatic" (unchanged).
  - `btnUndo` "Undo" (Ctrl+Z).
  - `btnResetLayer` "Reset this layer". It asks "Remove every change you made on this layer?" (Yes in Unattended mode), pushes undo, then calls `LayerBuilder.ResetPage(plan, curLevel)`. This replaces Reset all edits; it only affects the current layer page.

Toggle state is refreshed after every selection change and every rebuild:
- `ToolState st = LayerBuilder.GetToolState(levels, selection, curLevel)`.
- Set Checked under a suppress flag so no action fires: OnLayer = st.AllOnLayer, Hole = st.AllHole, Merge = st.AllMerged, Join = st.AllJoined, Engrave = st.AllEngraved.
- `cboEffect.SelectedIndex = st.CommonEffect` (-1 shows blank).
- Enabled:
  - Every toggle and the effect box are disabled when the selection is empty.
  - chkJoin is enabled when `st.AllJoined || selection.Count >= 2`.

Every action works as in v2: push an undo snapshot, apply, `levels = BuildLevels`, re-render, re-trace the ants, refresh the toggles, and keep the selection.

The hover status adds the effect: "· engraved here (Halftone dots)". The effect is `levels.RegionEffect[curLevel][id]`.

## 2. Legend colours (user-defined)
- `settings.Legend` (LegendColors): CutLine, Engraved, ThroughHole, Merged (bright green by default), Selected.
- Legend swatches use these colours. The "Merged, not cut" swatch is a hatch in `Legend.Merged`.
- Rendering:
  - `LayerOverlay.RenderPage(processed, levels, curLevel, selection, settings.WoodColor, settings.Legend)`.
  - `LayerOverlay.RenderLayer(..., settings.Legend)`, `StackPreview.Render(..., settings.Legend)`.
  - `SheetBuilder.RenderPreview(sheet, i, wood, settings.Legend)`.
- ImageCanvas gets `public Color AntColor`, the black dash colour (default Black), set from `settings.Legend.CutLine`.
- Preferences gets a "Legend colours" row with 5 colour buttons: Cut line, Engraved, Through-hole, Merged, Selected. Each button's BackColor is its colour and a click opens a ColorDialog (never in Unattended). Restore defaults resets them. Copy with `Legend.Clone()`.

## 3. Shortcuts
- Handle keys in `ProcessCmdKey`. The layer-page keys work only on layer pages, and only when focus is not in a TextBox, NumericUpDown or ComboBox:
  - Ctrl+A select all, Esc clear selection.
  - Ctrl+L, Ctrl+H, Ctrl+M, Ctrl+J, Ctrl+E behave exactly like clicking the toggle (only when it is enabled).
- Global keys:
  - Ctrl+Z undo (existing).
  - Ctrl+O open.
  - Ctrl+P Preferences (set ShortcutKeys on the menu item).
  - F1 Tutorial.
  - Alt+N Next and Alt+B Back, as mnemonics on the buttons: "&Next ›" and "‹ &Back".
- **Shortcut strip**: a right-aligned grey label (small font, at most 2 lines) in the white header strip, to the right of the step labels. It shows the shortcuts of the current page:
  - Layer pages: "Ctrl+A select all · Esc clear · Ctrl+L cut · Ctrl+H hole · Ctrl+M merge · Ctrl+J join · Ctrl+E engrave · Ctrl+Z undo".
  - Other pages: "Ctrl+O open · Ctrl+P preferences · F1 tutorial · Alt+N next · Alt+B back".
  - The strip is hidden whenever it would overlap the step labels or be clipped. Re-check on every resize and step change.
- **Help menu**: a "Keyboard shortcuts" submenu listing every shortcut as an item, e.g. "Select all on this layer" with `ShortcutKeyDisplayString = "Ctrl+A"`. Clicking an item runs it when it is available.

## 4. About
`"LaserLayer 1.2 - layered laser art for LaserGRBL\r\n\r\nAn app made by Mitch for big duu and little duu."`

## 5. Export page: several designs on one sheet
When "One sheet…" is selected, show a sheet panel: the designs list on the left and the sheet grid on the right. In separate-files mode the panel is hidden.

**Designs**
- **Designs list** (ListBox): first the designs waiting in `sheetTray` (in the order they were added), then "(this design) <name>".
- **Buttons:**
  - `btnAddDesign` "Add another design…": moves the current design (name = BaseName(), processed, result) into `sheetTray` and opens the file dialog. If the dialog is cancelled, undo the move. Otherwise OpenImage, which keeps the tray, and the user goes through the wizard again.
  - `btnAddCopy` "Add a copy of this design": adds a copy (same processed/result) to `sheetTray`.
  - `btnRemoveDesign` "Remove from sheet": removes the selected tray design. The current design cannot be removed.
- The tray survives OpenImage and lasts until the app closes.
- On step 1, when the tray is not empty, the status says "N design(s) waiting on the sheet (Axel, ...). Finish this design to add it."

**Items and cells**
- `sheetItems` = `SheetBuilder.ItemsFor(name, src, result)` for every tray design, then for the current design.
- `sheetCells` (int[]) holds one cell per item.
  - Default: `SheetBuilder.DefaultCells(n)`.
  - When designs are added, existing items keep their cells and new items go into the first free cells.
  - When a design is removed, its items are dropped.
- `grid = SheetBuilder.Grid(sheetItems, settings.SheetWidthMm, settings.SheetHeightMm, settings.PxPerMm)`.
- If `grid.PerSheet == 0`, the sheet option is disabled with the existing message.

**Grid view** (an ImageCanvas or your own control)
- Shows `SheetBuilder.RenderPreview(sheetResult, shownSheet, wood, legend)` with the ants from `Contours.Trace(sheetResult.ExactMasks[shownSheet])`.
- `sheetResult = SheetBuilder.Build(sheetItems, sheetCells, settings.SheetWidthMm, settings.SheetHeightMm, settings.PxPerMm)`. Rebuild it after every change.
- Overlay drawn in screen space: the cell grid lines (thin grey), the cell number in each cell's corner, and the selected cell highlighted. Use `SheetBuilder.CellRect`.
- Interaction:
  - Click a cell to select it. Click another cell to swap their contents; an empty cell means a move.
  - Right-click a cell for a menu of every item label (`SheetItem.Label`, with a check on the one in that cell) plus "(empty)". Choosing an item puts it in this cell and swaps the previous occupant into the chosen item's old cell. Choosing "(empty)" moves the occupant to the first free cell after all used cells.
  - If there are several sheets, show "Sheet 1 of 2" with ◀ ▶ buttons. Always allow viewing one more (empty) sheet than is used, so pieces can be moved onto a new sheet.
- Info line: "3 x 3 cells per sheet, each 84.0 x 95.1 mm · 2 designs, 4 pieces · 1 sheet".

**Export in sheet mode**
- Files: `Exporter.PlanSheetFiles(bn, sheetResult)`.
- Sizes note: `Exporter.BuildSheetSizesText(bn, sheetItems, sheetResult, files, units, plan.KerfMm)`. This overload is being added by another agent; if it is not there yet, use the existing one.
- The Preview page "Sheet layout" entries use the same items and cells.
- In separate-files mode, when the tray is not empty, show the grey note "Separate files are saved for this design only."

**Test hooks** (public): `int[] SheetCells` (get), `void SheetSwapCells(int cellA, int cellB)`, `void AddCopyToSheet()`, `int SheetItemCount`.

## Names the lead's tests reflect on (keep them)
`curLevel, selection, levels, plan, processed, result, cvLayers, cvPreview, lstPreview, lblSizeBig, exportParent,
rbOutLayers, rbOutSheet, btnExport, btnOpenFolder, btnNext, btnBack, btnSelAll, btnClearSel, btnUndo, btnResetSel,
LastError, ApplyPreferences, OnDragEnter, OnDragDrop`. The new names are `chkOnLayer, chkHole, chkMerge, chkJoin, chkEngrave,
cboEffect, btnResetLayer, sheetTray, sheetItems, sheetCells, btnAddDesign, btnAddCopy, btnRemoveDesign`.
