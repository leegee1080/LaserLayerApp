# LaserLayer 1.5.1 - 2026-12-15

## What's new

- Darkness slider for engraving: once an effect is chosen on a layer page, a slider (0-100 %) sets how
  dark the selected pieces burn. 100 % is the effect at full strength, 50 % burns half as dark, 0 % burns
  nothing. It is set per piece and per layer, can be undone, and is saved in project files.

## Requirements

- Windows 10 or 11. Nothing to install. A single LaserLayer.exe, about 250 KB.

## 1.5.0 - 2026-12-13

LaserLayer turns one JPG or PNG into stacked layers for LaserGRBL.
The background is layer 0, and layers 1 to 3 are glued on top of it. Each layer
has its own wizard page. Export writes one set of files per layer, or one sheet.

### What's new

- Shapes from: step 1 Import has a third choice, "Colours (each colour is a shape)". It is suggested for images that contain colour. Colour the areas of your design in a paint program to say exactly which parts are separate (e.g. outlines blue, fur green, stripes yellow, eyes red).
- Colour table: "Colours (pick what each one engraves as)" lists every colour found, with its share. Set "Engrave as" (% burn: 100% = black, 0% = none) per colour with the number box or the Black / 70% / 50% / 30% / None buttons. Select several rows to set them at once. The Background row is never cut or engraved.
- Every colour is its own shape, even when two colours engrave as the same grey. Colours that only appear where two colours blend at an edge are not listed. "Colour difference" (default 60) and "Find colours again" control how close colours merge. A JPG may show an extra shade of a colour (e.g. a darker blue inside outlines): give it the same % as that colour.
- Thin coloured lines (thinner than 0.8 mm) become engraved detail on the shape around them, burned in their chosen grey, instead of tiny cut pieces. Un-press Merge into surrounding on a layer page to cut one as its own piece.
- Projects save the colour image and every colour's grey.

### Requirements

- Windows 10 or 11. Nothing to install: it uses the .NET Framework built into Windows.
- A single LaserLayer.exe, about 250 KB. Copy it anywhere and run it.

### Known limitations

- Shapes that touch each other are one piece in black-and-white mode. There is no split tool, so leave a gap in your design if two parts must be cut separately.
- LaserGRBL does not read the DPI stored in the PNG files, so type the size shown on the Export step for every file.
- Big designs are slow, and more layers take longer. Lower the Resolution in Preferences if needed.
- The "Add another design" and the Open/Save project file dialogs are not covered by the automated tests.
- Tested at 100% display scaling and at a simulated 150%. Not yet tested in LaserGRBL itself.
- The shapes preview on step 1 is an estimate made before the size is set. The Size step and later use the final size.

See TUTORIAL.txt in this folder for step-by-step instructions.

## 1.4.0 - 2026-12-13

LaserLayer turns one JPG or PNG into stacked layers for LaserGRBL.
The background is layer 0, and layers 1 to 3 are glued on top of it. Each layer
has its own wizard page. Export writes one set of files per layer, or one sheet.

### What's new

- Shapes from: step 1 Import has a new choice. "Black and white (threshold)" works as before. "Grey tones (each flat tone is a shape)" makes every flat grey tone its own shape, even where different tones touch. The app suggests one for each image ("Suggested for this image").
- Grey tones: shading, glows, dithering and patterns inside a shape stay part of that shape. Thin line drawings (thinner than 0.8 mm, like eyes or a smile) are kept as engraved detail, not cut as pieces.
- Grey-tone settings: "Tone difference" (default 8; lower it if two shapes merge, raise it if one shape splits) and "Ignore texture finer than" (default 0.30 mm). The right preview shows "Shapes (what will be cut)" with shape borders in blue. Invert still works. Engraving still copies the image's own grey tones exactly.
- Projects remember the shape mode and its settings. Black-and-white mode works exactly as before, so older projects build the same files.

### Requirements

- Windows 10 or 11. Nothing to install: it uses the .NET Framework built into Windows.
- A single LaserLayer.exe, about 230 KB. Copy it anywhere and run it.

### Known limitations

- Shapes that touch each other are one piece in black-and-white mode. There is no split tool, so leave a gap in your design if two parts must be cut separately.
- LaserGRBL does not read the DPI stored in the PNG files, so type the size shown on the Export step for every file.
- Big designs are slow, and more layers take longer. Lower the Resolution in Preferences if needed.
- The "Add another design" and the Open/Save project file dialogs are not covered by the automated tests.
- Tested at 100% display scaling and at a simulated 150%. Not yet tested in LaserGRBL itself.
- The shapes preview on step 1 is an estimate made before the size is set. The Size step and later use the final size.

See TUTORIAL.txt in this folder for step-by-step instructions.

## 1.3.0 - 2026-12-13

LaserLayer turns one black-and-white JPG or PNG into stacked layers for LaserGRBL.
The background is layer 0, and layers 1 to 3 are glued on top of it. Each layer
has its own wizard page. Export writes one set of files per layer, or one sheet.

### What's new

- Sheet export: "Designs on the sheet" has a tick box per design, all ticked by default. Untick a design to leave it out of the export. Its cells stay reserved and it is drawn faded on the sheet. Export one design or all of them. At least one must be ticked.
- Sheet export names use the first 3 letters of each ticked design (a copy counts once), joined with "-". For example ori_sheet_engrave.png, ori_sheet_cutout.png and ori_sizes.txt in a folder named ori_sheet. With the designs "original" and "Axel": ori-Axe_sheet_engrave.png, ori-Axe_sheet_cutout.png and ori-Axe_sizes.txt in ori-Axe_sheet. Separate-files export is unchanged.
- Project files (.laserlayer): File > Open project... (Ctrl+Shift+O), Save project (Ctrl+S) and Save project as... (Ctrl+Shift+S). A project keeps everything: each design's image (stored inside the file, so it opens even if the original image moved), threshold, invert and width, the number of layers, every layer edit (cut shapes, through-holes, merges, joins, engraving and effects), the designs waiting on the sheet, the cell layout, which designs are ticked, the export choice and the step you were on.
- The title shows * when there are unsaved changes, and LaserLayer asks to save before closing or opening something else. You can also drag a .laserlayer file onto the window, or open it with LaserLayer.exe.
- A reopened project builds exactly the same files. It uses the resolution set in Preferences when it is reopened.

### Requirements

- Windows 10 or 11. Nothing to install: it uses the .NET Framework built into Windows.
- A single LaserLayer.exe, about 210 KB. Copy it anywhere and run it.

### Known limitations

- Shapes that touch each other are one piece. There is no split tool, so leave a gap in your design if two parts must be cut separately.
- LaserGRBL does not read the DPI stored in the PNG files, so type the size shown on the Export step for every file.
- Big designs are slow, and more layers take longer. Lower the Resolution in Preferences if needed.
- The "Add another design" and the Open/Save project file dialogs are not covered by the automated tests.
- Tested at 100% display scaling and at a simulated 150%. Not yet tested in LaserGRBL itself.

See TUTORIAL.txt in this folder for step-by-step instructions.

## 1.2.0 - 2026-12-13

LaserLayer turns one black-and-white JPG or PNG into stacked layers for LaserGRBL.
The background is layer 0, and layers 1 to 3 are glued on top of it. Each layer
has its own wizard page. Export writes one set of files per layer, or one sheet.

### What's new

- Layer-page tools are toggles. A tool shows pressed when the selected pieces already have that feature, and clicking a pressed tool again undoes it: Cut on this layer, Through-hole, Merge into surrounding, Join together and Engrave.
- Keep as piece, Add to this layer, Remove from this layer and Don't engrave are gone. Un-press Merge, Cut on this layer or Engrave instead. Un-pressing Join on any member removes that join.
- Reset this layer replaces Reset all edits. It only removes the changes made on the current layer page.
- Effect drop-down for engraved pieces, with 15 effects. Choosing an effect also engraves the selected pieces. Shading effects (Original, Halftone dots, Horizontal lines, Stipple, Dither, Inverted) follow the picture's tones; the others fill the whole piece.
- Legend colours can be changed in Preferences (Cut line, Engraved, Through-hole, Merged, Selected). Merged pieces now show bright green hatching by default.
- Keyboard shortcuts: Ctrl+A, Esc, Ctrl+L, Ctrl+H, Ctrl+M, Ctrl+J, Ctrl+E, Ctrl+Z, Ctrl+O, Ctrl+P, F1, Alt+N and Alt+B. They show in the header (hidden when the window is too narrow) and under Help > Keyboard shortcuts.
- Several designs on one sheet: on the Export page with "One sheet" chosen, use Add another design..., Add a copy of this design and Remove from sheet. Every cell is as big as the largest piece. Click a cell then another to swap them, right-click a cell to choose its design and layer, and use the arrow buttons for extra sheets. Separate-files export saves the current design only.
- Help > About now says "An app made by Mitch for big duu and little duu."

### Requirements

- Windows 10 or 11. Nothing to install: it uses the .NET Framework built into Windows.
- A single LaserLayer.exe, about 190 KB. Copy it anywhere and run it.

### Known limitations

- Shapes that touch each other are one piece. There is no split tool, so leave a gap in your design if two parts must be cut separately.
- LaserGRBL does not read the DPI stored in the PNG files, so type the size shown on the Export step for every file.
- Big designs are slow, and more layers take longer. Lower the Resolution in Preferences if needed.
- The "Add another design" file dialog is not covered by the automated tests.
- Tested with the sample design at 100% display scaling and at a simulated 150%. Not yet tested in LaserGRBL itself.

See TUTORIAL.txt in this folder for step-by-step instructions.

## 1.1.0 - 2026-12-13

LaserLayer turns one black-and-white JPG or PNG into stacked layers for LaserGRBL.
The background is layer 0, and layers 1 to 3 are glued on top of it. Each layer
has its own wizard page. Export writes one set of files per layer, or one sheet.

### What's new

- Layers are numbered from 0: layer 0 is the Background, then Layer 1, Layer 2 and Layer 3.
- The default is 2 layers (background and Layer 1). Choose 1 to 4 layers, including the background, on the Size step.
- Each layer has its own wizard step: 1 Import, 2 Size, 3 Background, 4 Layer 1, then Preview and Export.
- Each layer page picks the shape to cut out (Add to this layer, Remove from this layer, Through-hole, Join together, Merge into surrounding, Keep as piece) and what to engrave (Engrave, Don't engrave).
- Through-holes made on the background stay holes on every later layer.
- Engraving copies the original image exactly. Nothing is engraved unless you choose it. Every layer uses the same light wood colour, and it only darkens where you engrave.
- Cut lines are moving dotted lines on the layer pages and in Preview. The saved cutout PNGs are still solid black shapes for LaserGRBL Vectorize.
- Export has two outputs: separate files for each layer (`<name>_L0_cutout.png`, `<name>_L1_engrave.png`, ...), or one sheet with all layers side by side (`<name>_sheet_engrave.png` and `<name>_sheet_cutout.png`).
- The sheet is 12 x 12 in by default. Change it in Preferences > Sheet size. Import both sheet files at the sheet size with the same offset, engrave sheet first.
- Preferences: one Wood colour instead of four, and the new Sheet size.
- Settings from 1.0.0 are migrated. The layer count resets to 2 once.
- Re-exporting offers to move the old layer or sheet files from a previous export to the Recycle Bin.

### Requirements

- Windows 10 or 11. Nothing to install: it uses the .NET Framework built into Windows.
- A single LaserLayer.exe, about 155 KB. Copy it anywhere and run it.

### Known limitations

- Shapes that touch each other are one piece. There is no split tool, so leave a gap in your design if two parts must be cut separately.
- LaserGRBL does not read the DPI stored in the PNG files, so type the size shown on the Export step for every file.
- Big designs are slow, and more layers take longer. Lower the Resolution in Preferences if needed.
- Tested with the sample design at 100% display scaling and at a simulated 150%. Not yet tested in LaserGRBL itself.

See TUTORIAL.txt in this folder for step-by-step instructions.

## 1.0.0 - 2026-12-07

LaserLayer turns one black-and-white JPG or PNG into stacked layers for LaserGRBL.
It writes one cutout PNG for layer 1, and an engrave PNG and a cutout PNG for each
layer above it, all on the same canvas size.

### Highlights

- Five-step wizard: Import, Size, Layers, Preview, Export, with Back on every step after the first.
- Automatic split of the design into 1 to 4 layers, based on nesting.
- Layers page: click, Shift+click and lasso to select pieces, then move them between layers.
- Through-hole, Merge into surrounding, Keep as piece, Join together, Undo and Reset all edits.
- Stacked wood preview with wood colours you choose.
- Kerf compensation, resolution, tiny-piece size and units are set in Preferences and remembered.
- Export writes the PNG files and a `<name>_sizes.txt` file with the exact W x H to type in LaserGRBL.
- Drag and drop an image onto the window at any step.
- Off-white paper (e.g. a scan) is levelled to pure white, so panels do not get a faint burn.
- Re-exporting with fewer layers offers to move the old layer files to the Recycle Bin.
- Slow steps on big designs run in the background with a small "working" window.
- Help > Tutorial opens TUTORIAL.txt.

### Requirements

- Windows 10 or 11.
- Nothing to install. It uses the .NET Framework that is built into Windows.
- A single LaserLayer.exe, about 130 KB. Copy it anywhere and run it.

### Known limitations

- Shapes that touch each other are one piece. There is no split tool, so leave a
  gap in your design if two parts must be cut separately.
- LaserGRBL does not read the DPI stored in the PNG files, so type the W x H shown
  on the Export step (and in `<name>_sizes.txt`) for every file.
- Holes such as a keyring hole are filled in by default. Click the hole on the Layers
  step and press Through-hole to cut it through every layer.
- Big designs are slow: a 400 mm design at 10 px/mm takes about 6 seconds to build and
  uses about 1.6 GB of memory. The largest canvas is 8000 px on a side.
- Tested with the sample design at 100% display scaling and at a simulated 150%. Not yet
  tested in LaserGRBL itself.
