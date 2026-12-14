# LaserLayer 1.4 UI changes (agent D): grey-tones shape mode

These changes apply on top of UI_SPEC_v4/v3/v2/v1, which still hold everywhere this spec is silent.

The core is done:
- `src/Contracts.cs`: `ShapeMode`, `ToneOptions`, and the new fields `DesignRecipe.Mode/Tones` and `ProcessedSource.Mode/Tones`.
- `src/ToneSegmenter.cs`: `SuggestMode`, `RenderPreview`, `BackgroundTone`.
- `src/Pipeline.cs`: `DesignBoundsTones`, `PrepareTones`.
- `src/ProjectFile.cs`: saves and loads the mode and options, and `Rebuild` handles both modes.

## Step 1 – Import: choose how shapes are found
- Add a "Shapes from" row above the threshold controls with two radio buttons:
  - `rbModeBw` "Black and white (threshold)"
  - `rbModeTones` "Grey tones (each flat tone is a shape)"
- When an image is opened, pick the mode with `ToneSegmenter.SuggestMode(workGray)`. Show a grey hint "Suggested for this image" next to the suggested radio.
- **Black-and-white mode:** everything stays exactly as now (Auto threshold, slider, Invert, B&W preview).
- **Grey-tones mode:** hide the threshold controls (Auto checkbox, slider, value) and show two controls:
  - "Tone difference" NumericUpDown 2–64, default `ToneOptions.ToneDifference` (8), with the grey caption "tones closer than this count as one tone".
  - "Ignore texture finer than" NumericUpDown 0.00–2.00 mm (in inch mode 0.000–0.080 in), default 0.3 mm, with the grey caption "dithering, hatching and shading finer than this stay inside their shape".
  - Invert stays visible; it is applied before everything as now.
- The right-hand preview, renamed in this mode to "Shapes (what will be cut)", shows `ToneSegmenter.RenderPreview(dispWork, toneOptions, ppm)`.
  - Use the reduced display image.
  - `ppm` = reduced width / `settings.LastWidthMm` (an estimate, because the size is not known yet).
  - Rebuild the preview when a tone option changes, debounced by 250 ms.
  - Show the wait cursor while it runs.
- `MinWidthMm` keeps its default and has no control.

## Steps 2+
- **Step 2 bounds:** in tone mode use `Pipeline.DesignBoundsTones(workGray, toneOptions)` instead of `DesignBounds`. The Size-page preview shows `RenderPreview` of the cropped design.
- **Prepare:** `EnsureProcessed` calls `Pipeline.PrepareTones(workGray, toneOptions, widthMm, settings.PxPerMm)` in tone mode, and Prepare as before in B&W mode. The processed key must include the mode, ToneDifference and TextureMm.
- **Hover status** on layer pages: in tone mode also show the shape's tone, e.g. "· tone 120".

## Recipes and project files
- The recipe gets `Mode` and `Tones` (Clone) from the current controls. That applies to `BuildProject`, the tray recipes and copies.
- `OpenProject` restores the radio and the tone controls under suppress.
- Changing the mode or a tone option marks the project dirty.

## Tests (tests\TestUi.cs)
1. Open `t.ExamplesDir\Brittany_Ornament_L2_cutout.png` if it exists. Check that grey tones is selected (suggested), then run GoToStep through to the Export step with no errors.
2. Open the sample (original.jpg) and check that black and white is selected.
3. Save a project in tone mode and reopen it: the mode and options come back.

With --ui-shots, save screenshots of step 1 in tone mode (Brittany) and of the Background page for Brittany.

## Names the lead's tests reflect on (keep them)
All the names listed in UI_SPEC_v4, plus the new `rbModeBw`, `rbModeTones`, `nudToneDiff` and `nudTexture`.
