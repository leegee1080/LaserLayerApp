# LaserLayer — Plan

Turns one black-and-white JPG/PNG design into stacked laser layers for LaserGRBL.
Layer 1 = one PNG (cutout of the whole silhouette). Layers 2–4 = two PNGs each (engrave + cutout).

## 1. Research: what LaserGRBL wants (sources: lasergrbl.com docs + LaserGRBL source on GitHub)

| Topic | Finding | Decision |
|---|---|---|
| Cutting ("Vectorize", Potrace) | Traces black/white borders after a threshold. A drawn *outline* has two edges, so it gives a double cut. The docs say to fill shapes into silhouettes. | Cut PNGs are **solid black filled pieces on pure white**, pure 0/255 with no grey. Holes inside a piece stay white and get their own path. |
| Engraving ("Line To Line", grayscale) | Power = (255 − grey) scaled between min and max S. Near-white (e.g. 245) still burns faintly. | Engrave PNGs are **8-bit greyscale with an exact 255 white background**. Near-white is clipped to 255. |
| Transparency | Transparent pixels are treated as white, but this is an edge case. | **No alpha channel**. Every PNG is opaque white. |
| Size / DPI | LaserGRBL ignores the PNG DPI for Line To Line and Vectorize. You type W×H in mm in the import dialog. | The DPI is still written (correct value), and the app shows the exact **W × H to type**. It also writes them to `<name>_sizes.txt`. |
| Alignment | Nothing is auto-trimmed unless you press AutoTrim. Identical canvases imported with the same W/H and offset line up. | **Every output has the same canvas size** (content + a 2 mm white margin). Don't press AutoTrim. |
| Kerf | Diode kerf is about 0.2 mm on 3 mm ply. Keep gaps and bridges at 1.5 mm or more. | Kerf compensation grows cut pieces by kerf/2 (default 0.2 mm, set in Preferences). |

## 2. Runtime: runs on stock Windows 10/11, nothing to install

- C# 5 **WinForms** on **.NET Framework 4.8.1**, which ships with Windows 11 (confirmed on this PC: release 533272).
- Built with the `csc.exe` that ships in Windows (`C:\Windows\Microsoft.NET\Framework64\v4.0.30319\csc.exe`). No Visual Studio, NuGet or Python.
- Output is one `LaserLayer.exe` (~130 KB). `build.bat` rebuilds it on any Windows PC.
- C# 5 rules for all code: no `$""`, `?.`, `nameof`, `=>` members, auto-property initialisers, tuples, `out var`, pattern matching, local functions or `when` filters. Use LockBits, never GetPixel loops. No recursive flood fill.

## 3. How layers are built

1. Load the image, composite any transparency over white, convert to greyscale, invert if chosen, and threshold (Otsu auto or slider).
2. Crop to the ink bounds (specks ignored) and scale so the **design width = the width you enter**. Resample at the chosen px/mm, then add a 2 mm white margin.
3. Label regions: ink is 8-connected, paper 4-connected. Each region's **nesting depth** is computed (outside=0, silhouette=1, panels=2, art=3, details=4, …).
4. Default level of a region = min(depth, layer count). Pieces smaller than the tiny-piece size are auto-merged into the region around them.
5. Your edits are applied on the Layers page (click or lasso):
   - **Move to layer 1–4**.
   - **Through-hole**: cut out of every layer.
   - **Merge into surrounding**: no longer a separate piece; it becomes engraved detail.
   - **Keep as piece**: undoes an auto-merge.
   - **Join together**: the selected pieces are filled between (convex hull) into one piece.
6. Layer k cutout = every pixel whose level ≥ k. Kerf/2 is added, and it is rendered black on white.
   Layer k engrave (k ≥ 2) = the original greyscale where level = k, i.e. the visible part of that layer. Everything else is white.
7. Stacked wood preview: the layers are drawn bottom to top in the preference colours, with engraving darkening the wood.

## 4. UI (wizard, Back on every step except the first)

Menu: File (Open, Exit) · Edit (Preferences) · Help (Tutorial, About). You can drag and drop an image anywhere.

1. **Import**: open or drop an image. Shows the B&W preview, a threshold slider with an Auto option, and an Invert checkbox.
2. **Size**: enter the final width (height is locked to the aspect ratio). Shows the canvas size, px and DPI.
3. **Layers**: pick a layer count of 1–4. A clickable, zoomable preview is coloured by layer. Click / Shift-click / lasso to select, then use the action buttons. A legend shows the piece count per layer.
4. **Preview**: shows every output PNG plus the stacked wood view.
5. **Export**: shows the folder (`<image folder>\<name>_layers\` or the default folder from Preferences) and the file list. Export writes the files, with an overwrite prompt. There is also an Open-folder button. The W × H to type into LaserGRBL is shown.

Preferences (saved in `%APPDATA%\LaserLayer\settings.ini`): units (mm/in), kerf (0.2 mm), resolution (10 px/mm), tiny-piece size (3 mm²), wood colours per layer, default output folder. The app also remembers the last width, layer count and open folder.

Files: `Axel_L1_cutout.png`, `Axel_L2_engrave.png`, `Axel_L2_cutout.png`, … `Axel_sizes.txt`.

## 5. Task split (Fable's advice, applied)

Conventions frozen in `src/Contracts.cs`. Each agent owns only its own files, builds with `build.bat`, and adds unit tests in `tests/`.

| # | Task | Files | Who |
|---|---|---|---|
| P0 | Contracts, stubs, build.bat, test runner | `src/Contracts.cs`, stubs, `build.bat`, `tests/TestMain.cs` | Opus (me) |
| A | PNG writer (grey8 + pHYs, zlib/CRC/Adler) + image ops (load, flatten, grey, Otsu, resize, crop, pad, clip) | `src/PngWriter.cs`, `src/ImageOps.cs` | Sonnet |
| B | Region labeling, depth tree, interior points, ink bounds + morphology (exact EDT dilate, hull, polygon fill) | `src/Regions.cs`, `src/Morphology.cs` | Sonnet |
| C | Settings (ini), unit conversion, exporter (names, sizes.txt, write) | `src/Settings.cs`, `src/Exporter.cs` | Haiku |
| D | WinForms wizard, region canvas (zoom/pan/click/lasso), Preferences dialog | `src/UI/*.cs` | Sonnet |
| E | Pipeline + LayerBuilder + stack preview (product logic) | `src/Pipeline.cs`, `src/LayerBuilder.cs`, `src/StackPreview.cs` | Opus (me) |
| F | Integration, end-to-end tests on `original.jpg` (same canvas/DPI everywhere, pure 0/255 cuts, nesting L(k+1) ⊆ L(k), timing) | `tests/` | Opus (me) |
| G | Independent review against this plan + your requirements | read-only | Fable (fresh context) |
| H | Release notes + text tutorial | `release/` | Haiku |

Order: P0 → (A, B, C, D in parallel; E alongside) → F → G → fixes → H → release.

## Version 1.1 changes (requested 2026-12-13)

- **Numbering and default:** layers are numbered from 0. Layer 0 is the Background, then Layer 1–3. The default is **2 layers** (background + layer 1), and the count is chosen on the Size step. Old settings files reset to 2 once.
- **One gated wizard step per layer:** Import › Size › Background › Layer 1 › … › Preview › Export.
  - On each layer page you pick the cut-out shape: Add to / Remove from this layer, plus Through-hole, Join, Merge, Keep.
  - You also pick what to engrave: Engrave / Don't engrave, and Select all.
  - The automatic split pre-fills each layer's cut shape.
  - Through-holes carry forward to every later layer.
- **Engraving is opt-in.** Every layer is the same light wood, darkened only where you choose to engrave. The engrave PNG copies the original pixels exactly inside the chosen pieces, clipped to that layer's material. A layer with nothing engraved has no engrave file.
- **Marching ants:** cut lines are shown as animated dotted lines on the layer pages and in Preview. The saved cutout PNGs stay solid black shapes for Vectorize.
- **Two outputs:**
  - Separate files: `name_L0_cutout.png`, `name_L1_engrave.png`, …
  - One sheet (default 12 × 12 in, set in Preferences): all layer canvases side by side, background first. It is written as two registered PNGs, `name_sheet_engrave.png` and `name_sheet_cutout.png`. Engrave first, then cut. Extra sheets are added when the layers don't fit.
- **Preferences:** a single wood colour, and the sheet size.
- **Task split:**
  - Opus (lead): contracts, engrave model, contour tracer, sheet layout, renderers, tests.
  - Sonnet: UI rework.
  - Haiku: settings/exporter and docs.

## Version 1.2 changes (requested 2026-12-13)

- **Reset this layer** replaces Reset all edits. Every edit records the page it was made on, and the reset removes only that page's edits.
- **Toggle tools** show pressed when the selection has the feature, and a second click undoes it (`LayerBuilder.GetToolState` / `Set*`). The tools are Cut on this layer, Through-hole, Merge, Join and Engrave. Keep as piece, Add, Remove and Don't engrave are gone.
- **15 engrave effects** (`EngraveEffects`), sized in mm.
  - Shading effects follow the picture: Original, Halftone, Horizontal lines, Stipple, Dither, Inverted.
  - Fill patterns cover the whole piece: Solid, Half shade, Diagonal, Cross-hatch, Wavy, Contour rings, Outline, Checkerboard, Fade.
- **Legend colours** are user-defined. Merged pieces default to bright green hatching.
- **Shortcuts:** Ctrl+A, Esc, Ctrl+L/H/M/J/E, Ctrl+Z, Ctrl+O, Ctrl+P, F1, Alt+N, Alt+B.
  - They show in the header's white space, hidden when the window is too narrow.
  - Help > Keyboard shortcuts lists them.
- **About:** adds "An app made by Mitch for big duu and little duu."
- **Several designs on one sheet.** Add another design (it waits on the sheet while you set up a new image), add a copy, or remove one.
  - Cells are as big as the largest canvas, and pieces are centred in their cells.
  - Click to swap cells, or right-click a cell to choose what goes in it.
  - Extra sheets are added when needed, and designs made at another resolution are resampled to match.

## Version 1.3 changes (requested 2026-12-13)

- **Choose what the sheet exports.** "Designs on the sheet" has a tick per design, all ticked by default. An unticked design keeps its cells, is drawn faded, and is left out of the files (its items get cell -1 in `SheetBuilder.Build`).
- **Sheet export names** use `Exporter.SheetBaseName`: the first 3 letters of each ticked design, joined with "-", with copies counted once. Example: `ori-Axe_sheet_engrave.png` / `_cutout.png` / `ori-Axe_sizes.txt` in the folder `ori-Axe_sheet`.
- **Project files (`.laserlayer`, `ProjectFile`).**
  - Stored as XML. Each design's image is embedded as a lossless greyscale PNG, along with its recipe (invert, threshold, width, layer count, kerf, tiny size, every edit and join), the tray designs, the sheet cells, the design ticks, the export mode and the step.
  - Reopening rebuilds the same files, using the current resolution.
  - DTDs are disabled, damaged or newer files get clear errors, and saving goes through a temp file.
  - File menu: Open project (Ctrl+Shift+O), Save (Ctrl+S), Save as (Ctrl+Shift+S).
  - Unsaved changes show as `*` in the title, with a save prompt before losing them. Projects also open by drag-drop or from the command line.

## Version 1.4 changes (requested 2026-12-13)

- **Repository prep:**
  - `.gitignore` keeps out build output, `.stubs`, scratch files, the unzipped release folders and `_exampleinputs/`. The example inputs stay outside the source, and tests skip what needs them.
  - `README.md` added.
  - The scripts look for sample images in `_exampleinputs\`.
  - Local git repository with the source and the zipped releases; the user pushes it.
- **Grey-tones shape mode (`ToneSegmenter`)** for multi-tone images such as the Brittany ornament:
  - A median filter (texture size in mm) removes dithering, hatching and fine shading.
  - The tones are the histogram peaks at least `ToneDifference` apart, with gaps filled so gradients get bands. Each pixel takes its nearest tone.
  - Regions are 4-connected same-tone areas. Slivers and specks merge into their longest-border neighbour.
  - Neighbours with a gradual border (one-pixel step much smaller than the change over a few pixels, scaled for enlargement) merge, which covers shading, glows and gradients. The background is never merged this way.
  - Depth is breadth-first from the background; the parent is the neighbour one step closer with the longest shared border. The existing layer logic is unchanged.
  - Shapes thinner than 0.8 mm (line drawings) auto-merge as engraved detail.
  - The mode is suggested per image (`SuggestMode`) and saved in project files. Black-and-white mode is unchanged, so old projects rebuild identically.

## 6. Done means

- [x] `LaserLayer.exe` runs on stock Windows by double-click. Nothing is installed.
- [x] Imports JPG and PNG (including transparent PNGs). Outputs 1–4 layers: L1 = 1 cutout PNG, L2–L4 = engrave + cutout PNGs.
- [x] All outputs are opaque PNGs with identical canvas px and DPI. Cuts are pure black/white solid fills. Engraves have a pure-white background.
- [x] Width in mm or in; kerf, resolution, tiny size, colours, folder and units can be set in Preferences and are remembered.
- [x] Layers page: auto split, click / shift-click / lasso, move to layer, through-hole, merge, keep, join.
- [x] Wizard with Back on steps 2–5, stacked wood preview, drag-and-drop.
- [x] Self-tests pass, and the sample image exports correctly.
- [x] Release notes + text tutorial in `release/`.
