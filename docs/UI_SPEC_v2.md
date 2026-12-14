# LaserLayer 1.1 UI changes (agent D)

This replaces the Layers step of docs/UI_SPEC.md. Everything not mentioned here stays as it is (Import step, Size step, drag-and-drop, RunBusy, menus, scaling rules, test hooks).

## Layer numbering (user-facing)
- Internal levels stay 1..N (0 = no material). The user sees them as **layer 0 = Background**, then Layer 1, Layer 2, Layer 3.
- Always use `LayerNaming.Name(level)` ("Background", "Layer 1"…) and `LayerNaming.LongName(level)` ("Background (layer 0)", "Layer 1"…).
- The number of layers N counts the background (1–4). The **default is 2** (background + layer 1) and comes from `settings.LastLayerCount`.

## Steps (dynamic)
`1 Import › 2 Size › 3 Background › 4 Layer 1 › … › Preview › Export`, so there are 4 + N steps in total.

- There is one wizard step per layer, and each is gated with Back/Next like every other step. Back is still hidden on step 1 only.
- The header strip is rebuilt whenever N changes. The current step is bold, earlier steps normal, later steps grey.
- Public test hooks:
  - Keep `GoToStep(int)`, `CurrentStep` and `OpenImage`.
  - Add `int StepCount`, `int LayerStep(int level)` (the step number of a layer page), `int PreviewStep` and `int ExportStep`.
- When leaving step 2, Prepare runs as before. Entering any layer page needs `processed` and `levels`.

## Step 2 – Size (addition)
- Add "Number of layers (including the background)" with 4 radio buttons: 1, 2, 3, 4.
- Grey caption below it: "Layer 0 is the background piece. Layers 1–3 are glued on top of it."
- Changing the count does three things:
  - Sets plan.LayerCount and settings.LastLayerCount.
  - Invalidates `result`.
  - Rebuilds the header. When `processed` exists, it also rebuilds `levels`.

## Layer page (one panel, re-bound to level L each time it is shown)
Left panel (scrollable, about S(410) wide), top to bottom:
1. **Title** in bold, 1.3× font: `LayerNaming.LongName(L)`.
2. **Steps text**, grey and wrapped:
   - "1. Pick the shape to cut out: click or lasso pieces, then Add to this layer or Remove from this layer."
   - "2. Pick what to engrave: select pieces, then Engrave. Engraving copies the original artwork exactly; everything else stays plain light wood."
   - "3. Check the picture, then press Next."
3. **Legend** (swatches):
   - Cut line (dotted): a small black/white dashed swatch.
   - Engraved: a dark brown swatch.
   - Through-hole: red checker.
   - Merged, not cut (engraved detail): hatch.
   - Selected: blue.
4. **Info line**: "This layer: N pieces" (`levels.PieceCounts[L]`) plus "· engraving: yes/no" (`levels.LayerHasEngrave[L]`).
5. **Selection line** in bold: "Nothing selected" or "3 pieces selected".
6. **Button groups**. Each group has a small bold caption, and the buttons sit in a 2-column flow, S(150) wide.
   - **Cut out**:
     - Add to this layer: `LayerBuilder.AddToLayer(processed, plan, levels, selection, L)`.
     - Remove from this layer: `LayerBuilder.RemoveFromLayer(...)`.
     - Through-hole: `MakeEdit(id, SetLevel, 0)` for each selected piece.
     - Join together: needs 2 or more selected; `plan.Joins.Add(LayerBuilder.MakeJoin(processed, selection, L))`.
     - Merge into surrounding: EditKind.Merge.
     - Keep as piece: EditKind.Keep.
   - **Engrave**:
     - Engrave: `LayerBuilder.SetEngrave(processed, plan, selection, L, true)`.
     - Don't engrave: same call with `false`.
   - **Select**:
     - Select all on this layer: selection = `LayerBuilder.RegionsOnLayer(levels, L)`.
     - Clear selection.
   - **Edit**:
     - Reset to automatic: `LayerBuilder.ResetRegions`.
     - Undo: also Ctrl+Z; one shared undo stack for all layer pages.
     - Reset all edits: asks for confirmation.
7. **Hole tip**, orange text: "Through-holes (like a keyring hole) are cut through every layer, so a hole you make on the background is already there on the later layers."

Every action does the following, in order: push an undo snapshot (ClonePlan), apply the action, then rebuild with `levels = LayerBuilder.BuildLevels(processed, plan)`. After that it re-renders the picture and re-traces the ants. The selection is kept.

Right side: an interactive ImageCanvas showing:
- `LayerOverlay.RenderPage(processed, levels, L, selection, settings.WoodColor)`.
- `canvas.AntPaths = Contours.Trace(LayerBuilder.LayerMask(levels, w, h, L))`. Re-trace only when the levels change; a selection change alone does not need it.

Click, Shift/Ctrl+click and lasso selection work exactly as before. The selection is cleared whenever another page is shown.

Hover status: "Piece: background to Layer 1 · engraved here · 12.3 mm²".
- The first part names the levels the piece has material on: LayerNaming.Name(1) up to LayerNaming.Name(RegionLevel). If RegionLevel is 0, say "through-hole".
- "engraved here" appears when `(levels.RegionEngrave[id] & (1 << L)) != 0`.
- Add "· merged" when the piece is merged.

Gating:
- On the background page (L = 1), Next is disabled while `levels.PieceCounts[1] == 0`. The status then reads "The background needs at least one piece."
- On other layers an empty layer is allowed, but the status shows "This layer has no pieces."

## Preview step
The list contains, in order:
1. "Stacked preview".
2. One entry per layer, using `LayerNaming.LongName(level)`.
3. When `SheetBuilder.Capacity(processed, settings.SheetWidthMm, settings.SheetHeightMm) > 0`, one entry per sheet: "Sheet layout (12.000 x 12.000 in)", or "Sheet 1 of 2 (…)" when there are several. The size is in the user's units.

What each entry shows:
- Stacked: `StackPreview.Render(processed, result, settings.WoodColor)`, with no ants.
- Layer: `LayerOverlay.RenderLayer(processed, result, level, settings.WoodColor)` with `AntPaths = Contours.Trace(LayerBuilder.LayerMask(result, w, h, level))`.
- Sheet:
  - Build the sheet with `SheetBuilder.Build(processed, result, settings.SheetWidthMm, settings.SheetHeightMm)` and cache it until `result` changes.
  - Image: `SheetBuilder.RenderPreview(sheet, i, settings.WoodColor)`.
  - Ants: `Contours.Trace(sheet.ExactMasks[i])`.

Cache bitmaps and contour lists per entry. Dispose the bitmaps when they are rebuilt.

Note under the list: "Dotted lines show where the laser cuts. Dark areas are engraved. The saved cut files are solid black shapes for LaserGRBL Vectorize."

## Export step
- **Output** has two radio buttons:
  - "Separate files for each layer".
  - "One sheet with all layers side by side (12.000 x 12.000 in)", with the size from settings in the user's units.
  - The default is `settings.LastExportMode`, and a change is remembered.
  - If the capacity is 0, the sheet option is disabled and its text ends with "– the design is larger than the sheet (change the sheet size in Preferences)".
- **File list**:
  - Layers mode: `Exporter.PlanFiles(bn, result)`. Layers with nothing engraved simply have no engrave file.
  - Sheet mode: `Exporter.PlanSheetFiles(bn, sheet)`.
  - Both modes end with the `<bn>_sizes.txt` row.
- **Big size line**:
  - Layers mode: "In LaserGRBL, import every file at exactly W x H" (the canvas size).
  - Sheet mode: "In LaserGRBL, import both sheet files at exactly SW x SH" (the sheet size).
  - Copy size copies whichever size is shown.
- **Export** works as before: overwrite prompt, stale prompt (`Exporter.FindStale`), then `RunBusy(WriteAll)`. The sizes text comes from `Exporter.BuildSizesText(...)` in layers mode and `Exporter.BuildSheetSizesText(...)` in sheet mode.

## Preferences
- Remove the 4 colour buttons. Add one **Wood colour** button bound to `settings.WoodColor`.
- Add **Sheet size**: width and height NumericUpDowns in the user's units. In mm the range is 50–2000 with 1 decimal; in inches 2–78 with 3 decimals. The defaults are `SheetWidthMm`/`SheetHeightMm` = 304.8 (12 in).
- Keep units, kerf, resolution, tiny-piece size, default output folder, Restore defaults, OK and Cancel.
- Do not use `settings.WoodColors` anywhere; that field will be deleted.

## ImageCanvas: marching ants
- Add the property `public List<PointF[]> AntPaths { get; set; }`, in image-pixel coordinates (pixel corners). null or empty means no ants.
- Painting, after the image:
  - Transform every point to the screen (x*zoom + offX, y*zoom + offY).
  - Draw each closed path twice: first with a solid white pen, then with a black pen, both S(2) px wide.
  - The black pen uses DashPattern {3, 3} and `DashOffset = phase`.
  - Cache the screen-space GraphicsPath and rebuild it only when the paths, the zoom or the offset change.
- Animation:
  - A `System.Windows.Forms.Timer` (100 ms) advances the phase and invalidates.
  - It runs only while AntPaths is non-empty and the control is Visible with a handle. Stop it on hide and on dispose.
- Marching ants must not slow down panning. It is fine to skip paths whose bounding box is off screen.

## Tests (tests\TestUi.cs)
Navigate steps 1 to StepCount with N = 2 (6 steps). Check CurrentStep at each step and that Back is visible from step 2 onwards. With --ui-shots, save a screenshot of every step plus Preferences.
