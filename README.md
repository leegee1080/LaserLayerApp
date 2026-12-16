# LaserLayer

LaserLayer turns one image (JPG or PNG) into stacked layers for a **LaserGRBL** laser cutter. The background is layer 0; up to three more layers are glued on top. For every layer it writes a **cutout PNG** (solid black shapes for LaserGRBL *Vectorize*) and, if you engrave anything on it, an **engrave PNG** (greyscale for *Line To Line*). Alternatively it lays all layers out on one **12 × 12 in sheet**.

*An app made by Mitch for big duu and little duu.*

## Features

- **Three ways to find shapes:**
  - *Black and white*: threshold the image.
  - *Grey tones*: every flat grey tone is its own shape, even where tones touch, and shading, dithering and patterns stay inside their shape.
  - *Colours*: each colour is its own shape, and you choose what grey each colour engraves as.
- **One wizard page per layer.** You pick the cut-out shape and what to engrave. The toggle tools are cut on this layer, through-hole, merge, join and engrave. Lasso selection and undo are available, and Reset only affects the current layer.
- **15 engrave effects:** halftone, hatching, contour rings, dither and more.
- **Marching-ants cut lines** and a stacked wood preview.
- **Export as separate files per layer, or as one sheet.** A sheet can hold several designs; you choose the grid cells and which designs to export.
- **Project files (`.laserlayer`)** save everything, including the images, so you can resume later.
- **Kerf compensation, inch or mm units, keyboard shortcuts.**

## Download and run

Use the newest `release/LaserLayer-x.y.z.zip`. Unzip it anywhere and double-click `LaserLayer.exe`.

There is nothing to install. It runs on Windows 10 and 11 using the .NET Framework that ships with Windows. `TUTORIAL.txt` in the zip walks through every step.

## Build from source

Everything builds with the C# compiler that ships with Windows (.NET Framework 4.x). No Visual Studio, NuGet or SDK is needed.

```bat
build.bat            :: builds bin\LaserLayer.exe and bin\LaserLayerTests.exe
build.bat test       :: builds, then runs the self-tests
build.bat shots      :: same, and saves UI screenshots to bin\testout\shots
```

```powershell
powershell -ExecutionPolicy Bypass -File release.ps1   # build + test + package release\LaserLayer-x.y.z(.zip)
```

Some tests need the example images in `_exampleinputs\` (for example `original.jpg`). That folder is not part of the repository; without it, those tests are skipped.

The code is **C# 5** (the language version of the in-box compiler). That means no `$""`, `?.`, `nameof`, expression-bodied members, tuples, pattern matching or local functions.

## Layout

| Path | What |
|---|---|
| `src/` | The app. `Contracts.cs` holds the shared types. |
| `src/` processing | `Pipeline`, `ToneSegmenter`, `Regions`, `LayerBuilder`, `EngraveEffects`, `SheetBuilder`, `Contours` |
| `src/` file I/O | `Exporter`, `PngWriter`, `ProjectFile`, `Settings` |
| `src/UI/` | The WinForms wizard (`MainForm`), the zoomable canvas (`ImageCanvas`) and Preferences. |
| `tests/` | The self-test runner (`LaserLayerTests.exe`). |
| `assets/` | The app icon and its generator. |
| `docs/` | UI specs for each version. |
| `PLAN.md` | Design notes and decisions per version. |
| `release/` | Release notes, tutorial and the zipped builds of every version. |
| `buildpart.ps1` | Isolated builds for parallel work (`-Part ALL` builds everything). |

## Versions

| Version | Date | Highlights |
|---|---|---|
| 1.5.1 | 2026-12-15 | Darkness slider (0-100 %) for engrave effects |
| 1.5.0 | 2026-12-13 | Colour shape mode: each colour is a shape, you pick its engrave grey |
| 1.4.0 | 2026-12-13 | Grey-tones shape mode for multi-tone images |
| 1.3.0 | 2026-12-13 | Project files; choose which designs a sheet exports; short sheet names |
| 1.2.0 | 2026-12-13 | Toggle tools, 15 engrave effects, legend colours, shortcuts, several designs per sheet |
| 1.1.0 | 2026-12-13 | One page per layer, background = layer 0, marching ants, 12 × 12 in sheet export |
| 1.0.0 | 2026-12-07 | First release |

See `release/RELEASE_NOTES.md` for details.
