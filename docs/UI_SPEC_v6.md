# LaserLayer 1.5 UI changes (agent D): colour shape mode

These changes apply on top of UI_SPEC_v5 and the earlier specs, which still hold everywhere this spec is silent.

Core already done:
- `src/Contracts.cs`: `ShapeMode.Colors`, `ColorImage`, `ColorEntry` (Color, Gray 0=black..255=white, Share), `ColorOptions` (ColorDifference, Palette), `DesignRecipe.SourceColor/Colors`, `ProcessedSource.Colors`.
- `src/ColorSegmenter.cs`: `LoadColor`, `ToBitmap`, `ToGray`, `Resize`, `HasColor`, `FindPalette(img, difference)`, `RenderPreview(img, options, ppm)`.
- `src/Pipeline.cs`: `DesignBoundsColors`, `PrepareColors`.
- `src/ProjectFile.cs`: saves the colour image and palette greys; `Rebuild` handles colour mode.

## Step 1 – Import
- **Opening an image:**
  - Also load `sourceColor = ColorSegmenter.LoadColor(path)`. Keep it only when `ColorSegmenter.HasColor(sourceColor)` is true, otherwise null.
  - When it is kept: `colorOptions.Palette = ColorSegmenter.FindPalette(sourceColor, colorOptions.ColorDifference)`, and the suggested mode is Colours.
  - Without colour, the suggestion stays as in v5 (`ToneSegmenter.SuggestMode`).
- **"Shapes from"** gets a third radio, `rbModeColors` "Colours (each colour is a shape)". It is enabled only when the image has colour.
- **Colours mode hides** the threshold and tone controls and the Invert box, and shows:
  - **Colour table** (`lvColors`, a ListView with check boxes off). One row per palette entry:
    - a swatch: small square image with the colour, via an ImageList;
    - the name: "Background" for entry 0, otherwise "Colour N";
    - the hex value;
    - the share in %;
    - "Engrave as": the grey in % burn, 0% = no burn, 100% = black. `pct = round((255 - Gray) / 2.55)`.
  - **Engrave-as controls:** a NumericUpDown `nudColorGray` (0–100 %) plus quick buttons "Black", "70%", "50%", "30%" and "None". They edit the grey of the selected row(s). Multi-select is allowed, so several colours can be set at once.
  - **Background row:** the background is never cut or engraved. Show its grey as "—" and disable editing for it.
  - **"Colour difference"** NumericUpDown `nudColorDiff` (10–150, default 60), caption "colours closer than this count as one colour (find the colours again)". Changing it re-runs FindPalette, keeping the greys of colours that are still there (nearest match within the difference).
  - **Button "Find colours again"**, which does the same re-run.
  - Caption: "Each colour becomes its own shape, even when two colours engrave as the same grey."
- **Preview:**
  - Left: the original image in colour (`ColorSegmenter.ToBitmap` of a reduced copy, made with `ColorSegmenter.Resize`).
  - Right, titled "Shapes (what will be cut)": `ColorSegmenter.RenderPreview(reducedColor, colorOptions, ppm)`, where `ppm` = reduced width / `settings.LastWidthMm`. It is debounced 250 ms after any grey or palette change.
- **Size step:** bounds come from `Pipeline.DesignBoundsColors(sourceColor, colorOptions)`, and the preview is `RenderPreview` of the cropped colour image.
- **Prepare:** `EnsureProcessed` calls `Pipeline.PrepareColors(sourceColor, colorOptions, widthMm, settings.PxPerMm)`. The processed key includes the mode, ColorDifference and every palette colour plus grey.
- **Hover status** on layer pages in colour mode: "· colour #RRGGBB" for the region's majority palette colour, if easy; otherwise "· grey N%".

## Recipes, projects, dirty flag
- The recipe stores `SourceColor` (null when the image has no colour), `Mode` and `Colors` (Clone).
- `OpenProject` restores the colour image, the table and the mode.
- Any grey or palette change marks the project dirty.

## Tests (tests\TestUi.cs)
- Open `t.ExamplesDir\cats_colors.jpg` if it exists. Check that Colours mode is suggested and selected and that the table has 5–7 rows.
- Set every non-green, non-background colour to Black and green to 30% via the hooks or controls. Walk to Export with no error.
- Save and reopen a project and check that the greys come back.
- With --ui-shots, save step 1 in colour mode (cats) and the cats Background page. LOOK at them.

## Names to keep
Everything from v5, plus `rbModeColors`, `lvColors`, `nudColorGray`, `nudColorDiff`, `sourceColor`, `colorOptions`.

Public test hook: `void SetColorGray(int paletteIndex, byte gray)`.
