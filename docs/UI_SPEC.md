# LaserLayer UI spec (agent D)

The user picked a **step-by-step wizard**, with **Back on every step except the first**.
Window title: `LaserLayer - <file name>` (just `LaserLayer` when no image is loaded).

## Shell (MainForm)
- Menu bar: **File** (Open image… Ctrl+O, Exit) · **Edit** (Undo Ctrl+Z, Preferences…) · **Help** (Tutorial, About LaserLayer).
  - Tutorial opens `TUTORIAL.txt` next to the exe with the default program (Process.Start). If the file is missing, it shows a short MessageBox summary instead.
  - About shows "LaserLayer 1.0 - layered laser art for LaserGRBL".
- Header strip: `1 Import  ›  2 Size  ›  3 Layers  ›  4 Preview  ›  5 Export`. The current step is bold; finished steps are normal and future steps grey. The header is not clickable.
- Body: one panel per step (only one visible).
- Footer: a status label (left), then **Back** and **Next ›** buttons (right).
  - Back is hidden on step 1 and goes back exactly one step.
  - Next is hidden on step 5, where the big Export button takes its place.
  - Next is disabled until the step is valid. Step 1 needs an image; step 2 needs a width > 0 that gives a canvas no bigger than Pipeline.MaxCanvasPx.
- Drag-and-drop: the whole window accepts a dropped .jpg/.jpeg/.png/.bmp/.gif file at any step. It opens the file and shows step 1.
- Long work (Prepare, Build) shows the wait cursor and status text ("Building layers…"). Exceptions are caught and shown in a MessageBox, and the app stays on the current step.
- Remembered values: LastOpenFolder (on open), LastWidthMm (when leaving step 2), LastLayerCount (on change). Settings are saved on close.
- Layout must survive 125–200% Windows scaling. Use Dock, TableLayoutPanel/FlowLayoutPanel and AutoSize. Multiply any fixed pixel size by (DeviceDpi or Graphics.DpiX)/96. Font = SystemFonts.MessageBoxFont. MinimumSize about 1000×680 at 100%. Start maximised if the screen is smaller than 1280×800.
- Test hooks (keep public): `StartupFile` property (opened in Shown), `bool OpenImage(string path)`, `void GoToStep(int step)` (runs whatever processing Next would run on the way; throws on failure), `int CurrentStep`.

## Data flow (all in MainForm, or a small state class in src\UI)
- `sourceGray` = ImageOps.LoadGray(path); `workGray` = invert ? ImageOps.Invert(sourceGray) : sourceGray.
- threshold = Auto ? ImageOps.OtsuThreshold(workGray) : slider value.
- `bounds` = Pipeline.DesignBounds(workGray, threshold). Size page: Pipeline.PredictCanvasPx(bounds, widthMm, settings.PxPerMm, out heightMm).
- Leaving step 2: `processed` = Pipeline.Prepare(workGray, threshold, widthMm, settings.PxPerMm). Reuse it if none of image, invert, threshold, width or PxPerMm changed.
- `plan` = new LayerPlan { LayerCount = settings.LastLayerCount, TinyAreaMm2 = settings.TinyAreaMm2, KerfMm = settings.KerfMm }. It is kept when going back and forth. A new image gives a new plan, and the edits survive re-processing by themselves (they are anchored).
- Step 3 overlay: `levels` = LayerBuilder.BuildLevels(processed, plan), drawn with LayerOverlay.Render(processed, levels, selection, settings.WoodColors).
- Leaving step 3: `result` = LayerBuilder.Build(processed, plan).
- Preferences OK: copy the values into plan.KerfMm and plan.TinyAreaMm2. If PxPerMm changed, drop `processed` and `result`; if you are on step 3–5, re-run Prepare (and Build) for the current step. Refresh every label that shows units.

## Step 1 – Import
- Big drop zone / **Open image…** button. Before an image is loaded, show the text "Drop a black-and-white JPG or PNG here, or click Open image…".
- Two view-only canvases side by side: "Original" and "Black & white (what will be cut)". The B&W view is ImageOps.MaskToBitmap(ImageOps.Threshold(display gray, threshold)).
  - For speed, build the display images from a copy resized so the longest side is ≤ 1400 px (ImageOps.Resize). Thresholding uses the same threshold value.
- Controls:
  - **Auto** threshold checkbox (default on, uses Otsu) plus a **Threshold** TrackBar 1–254 (disabled while Auto is on; it shows the Otsu value).
  - **Invert (design is white on black)** checkbox.
  - Image info: file name, pixel size.
- Hint label: when more than 60% of the border pixels of the B&W image are ink, show "This looks like a white-on-black design – tick Invert."

## Step 2 – Size
- "Final width of the design": NumericUpDown in the user's units (mm: 1 decimal, 5–2000 mm; in: 3 decimals, 0.2–78 in). The default is settings.LastWidthMm.
- Read-only labels:
  - Height (locked to the aspect ratio).
  - Canvas incl. 2 mm margin: W × H (both units if inches).
  - Resolution: UnitConv.FormatResolution(settings.PxPerMm, units), plus a link "change in Preferences" that opens Preferences.
  - Output size: W × H px.
- A warning label when the canvas exceeds 6000 px on a side ("large – export will be slow").
- Preview: a view-only canvas of the B&W design cropped to the bounds.

## Step 3 – Layers
- Left panel, top to bottom:
  - "Number of layers": 4 radio buttons 1/2/3/4 (or a NumericUpDown). Changing it sets plan.LayerCount and rebuilds the levels.
  - Legend, one row per layer k = 1..N: colour swatch (settings.WoodColors[k-1]), "Layer k", and "n pieces" (levels.PieceCounts[k]). Extra rows: "Through-hole" (red checker), "Merged into surrounding (engraved)" (hatched), "Selected" (blue).
  - Help text: "Click a piece to select it. Shift+click adds. Drag to lasso several pieces. Wheel = zoom, right-drag = pan, double-click = fit."
  - Action buttons (enabled only when the selection is not empty):
    - **Move to layer 1 … N**: one button per layer, plan.Edits.Add(LayerBuilder.MakeEdit(processed, id, EditKind.SetLevel, k)) for each selected id.
    - **Through-hole**: SetLevel 0.
    - **Merge into surrounding**: EditKind.Merge.
    - **Keep as piece**: EditKind.Keep.
    - **Join together**: plan.Joins.Add(LayerBuilder.MakeJoin(processed, selectedIds, level)), where level = the max of levels.RegionLevel[id] over the selection, at least 1. Needs 2 or more selected.
    - **Reset to automatic**: LayerBuilder.ResetRegions(processed, plan, selection).
  - Below the actions: **Undo** (also Ctrl+Z; restores the previous LayerBuilder.ClonePlan snapshot, taken before every action) and **Reset all edits** (clears Edits and Joins, after a confirm).
  - Every action pushes an undo snapshot, applies the change, rebuilds the levels, re-renders the overlay and keeps the selection.
- Center: an interactive canvas showing the overlay.
  - Click picks region id = processed.Map.LabelAt(x, y). Region 0 (outside) clears the selection unless Shift is held. Without Shift the click replaces the selection; with Shift (or Ctrl) it toggles.
  - Lasso selects every region except 0 whose pixels all lie inside the lasso polygon. Use Morphology.RasterizePolygon at canvas size, then count the inside pixels per label and compare with RegionInfo.Area. With Shift it adds to the selection, otherwise it replaces it.
  - Hover updates the status bar: "Piece: layer 2 · 12.3 mm² · merged" (area = Area / PxPerMm², in user units via UnitConv.FormatArea).

## Step 4 – Preview
- Left: ListBox with "Stacked wood preview" (selected by default), then "Layer 1 – cutout", "Layer 2 – engrave", "Layer 2 – cutout", … up to N.
- Right: view-only zoomable canvas.
  - Stacked = StackPreview.Render(processed, result, settings.WoodColors).
  - Cutout k = ImageOps.ToBitmap(result.Cutouts[k]); engrave k = ImageOps.ToBitmap(result.Engraves[k]).
  - Cache the bitmaps and dispose them on rebuild.
- Note under the list: "Black = laser. Cutouts → LaserGRBL Vectorize. Engraves → Line To Line, Grayscale."

## Step 5 – Export
- Output folder line (read-only TextBox) showing Exporter.OutputFolderFor(sourcePath, settings.DefaultOutputFolder), plus **Change…** (FolderBrowserDialog). The chosen folder becomes the parent, so output = chosen\<name>_layers, and it applies to this session only.
- ListView of Exporter.PlanFiles(baseName, result) with columns File and What it is (Description). The last row is `<name>_sizes.txt`.
- Big bold label: "In LaserGRBL, import every file at exactly W × H" (UnitConv.Format of CanvasWidthMm/CanvasHeightMm; if inches also "(= … mm)"). Next to it, **Copy size** copies "W x H mm" to the clipboard.
- **Export** button (large):
  - Check Exporter.FindExisting. If any file exists, ask "Replace N existing files?" (Yes/No).
  - Exporter.WriteAll(folder, baseName, files, processed.Dpi, Exporter.BuildSizesText(baseName, processed, result, files, units, plan.KerfMm)).
  - Status: "Saved N files to …".
- **Open folder** (enabled after export: Process.Start("explorer.exe", "\"" + folder + "\"")) and **Start over with a new image** (File > Open).

## Preferences dialog (Edit > Preferences…), modal, OK / Cancel / Restore defaults
- Units: mm / inches (radio).
- Kerf: NumericUpDown in units (mm 0.00–2.00 step 0.01, default 0.2; inches 0.000–0.080 step 0.001).
- Resolution: px/mm 2–40 (in inch mode show and edit DPI 51–1016).
- Tiny-piece size: area in units² (mm² 0–100 step 0.5; in² 0–0.155 step 0.0005). 0 means "never auto-merge".
- Wood colours: 4 colour buttons "Layer 1" … "Layer 4" (button BackColor = colour, ColorDialog on click).
- Default output folder: TextBox + Browse… + "Next to the image" (clears it).
- Editing the values updates a copy of AppSettings. OK copies it back, saves, and notifies MainForm.

## Canvas control (src\UI\ImageCanvas.cs)
- `public Bitmap Image { get; set; }` – does not dispose old images. Setting a new image keeps the zoom when the size is unchanged, otherwise it fits.
- `public bool Interactive` – enables click/lasso.
- Events:
  - `PixelClicked(object, CanvasMouseEventArgs)` with X, Y in image pixels and Shift/Ctrl flags.
  - `LassoCompleted(object, CanvasLassoEventArgs)` with a List<PointF> polygon in image pixels and the Shift flag.
  - `PixelHover(object, CanvasMouseEventArgs)`.
- Left press plus a drag of more than 4 px starts a lasso (dashed line while dragging); a smaller movement is a click.
- Wheel zooms ×1.25 about the cursor (range fit/2 … 32×). Right or middle drag pans. Double-click fits.
- Double-buffered. NearestNeighbor when zoom ≥ 1, otherwise Bilinear, and PixelOffsetMode.Half. Grey checkerboard-free background (SystemColors.ControlDark).
