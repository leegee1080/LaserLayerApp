// LayerOverlay.cs - OWNER: lead (Opus). Colour-coded picture for the Layers page.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LaserLayer
{
    public static class LayerOverlay
    {
        /// <summary>
        /// Picture for one layer page: the stack of layers 1..pageLevel seen from above, every layer in the same
        /// wood colour, darkened where engraved (the original artwork), lower layers shaded by the layer above,
        /// thin guide lines along region borders, through-holes as a red/white checker, merged regions hatched,
        /// selected regions tinted blue, white where there is no material. Draw this layer's cut line on top
        /// with Contours.Trace(LayerBuilder.LayerMask(levels, w, h, pageLevel)). Caller disposes.
        /// </summary>
        public static Bitmap RenderPage(ProcessedSource src, LayerResult levels, int pageLevel, ICollection<int> selected, Color wood)
        {
            return RenderPage(src, levels, pageLevel, selected, wood, new LegendColors());
        }

        /// <summary>Same, in the user's legend colours: merged pieces hatched in legend.Merged (bright green by
        /// default), through-holes checkered in legend.ThroughHole, selection tinted legend.Selected, engraving
        /// (with its effect) darkening towards legend.Engraved.</summary>
        public static Bitmap RenderPage(ProcessedSource src, LayerResult levels, int pageLevel, ICollection<int> selected, Color wood, LegendColors legend)
        {
            if (legend == null) legend = new LegendColors();
            RegionMap map = src.Map;
            int w = map.Width, h = map.Height;
            int[] labels = map.Labels;
            byte[] gray = src.Gray.Pixels;
            int n = map.Regions.Count;
            byte[] top = StackPreview.TopLevels(levels.LevelMap, Math.Max(1, pageLevel));
            int shadow = Math.Max(1, (int)Math.Round(0.6 * src.PxPerMm));
            bool[] sel = new bool[n];
            if (selected != null) foreach (int id in selected) if (id >= 0 && id < n) sel[id] = true;

            float[] cr = new float[w * h], cg = new float[w * h], cb = new float[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int p = y * w + x;
                    int label = labels[p];
                    int k = top[p];
                    float r, g, b;
                    if (k == 0)
                    {
                        if (levels.RegionHole[label])
                        {
                            bool on = (((x >> 2) + (y >> 2)) & 1) == 0;
                            r = on ? legend.ThroughHole.R : 255; g = on ? legend.ThroughHole.G : 255; b = on ? legend.ThroughHole.B : 255;
                        }
                        else { r = 255; g = 255; b = 255; }
                    }
                    else
                    {
                        r = wood.R; g = wood.G; b = wood.B;
                        byte[] emap = (levels.EngraveMaps != null && k < levels.EngraveMaps.Length) ? levels.EngraveMaps[k] : null;
                        bool engraved = (levels.RegionEngrave[label] & (1 << k)) != 0;
                        if (engraved) StackPreview.Burn(emap != null ? emap[p] : gray[p], ref r, ref g, ref b, legend.Engraved);
                        else if ((x + 1 < w && labels[p + 1] != label) || (y + 1 < h && labels[p + w] != label))
                        { r *= 0.8f; g *= 0.8f; b *= 0.8f; }          // faint guide line along the artwork
                        if (x == 0 || top[p - 1] < k || x == w - 1 || top[p + 1] < k ||
                            y == 0 || top[p - w] < k || y == h - 1 || top[p + w] < k)
                        { r *= 0.72f; g *= 0.72f; b *= 0.72f; }       // piece edge
                        if (levels.RegionMerged[label] && ((x + y) % 5) < 2)
                        { r = legend.Merged.R; g = legend.Merged.G; b = legend.Merged.B; }   // bright hatch lines
                    }
                    if (x >= shadow && y >= shadow && top[(y - shadow) * w + (x - shadow)] > k)
                    { r *= 0.66f; g *= 0.66f; b *= 0.66f; }          // shadow of a higher layer
                    if (sel[label] && label != 0)
                    {
                        r = r * 0.45f + legend.Selected.R * 0.55f;
                        g = g * 0.45f + legend.Selected.G * 0.55f;
                        b = b * 0.45f + legend.Selected.B * 0.55f;
                    }
                    cr[p] = r; cg[p] = g; cb[p] = b;
                }
            }
            return StackPreview.ToBitmap(w, h, cr, cg, cb);
        }

        /// <summary>One finished layer for the Preview page: wood where the layer has material, darkened by its
        /// engrave image, white elsewhere. Needs a full Build result. Caller disposes.</summary>
        public static Bitmap RenderLayer(ProcessedSource src, LayerResult result, int level, Color wood)
        {
            return RenderLayer(src, result, level, wood, new LegendColors());
        }

        /// <summary>Same, engraving darkening towards legend.Engraved.</summary>
        public static Bitmap RenderLayer(ProcessedSource src, LayerResult result, int level, Color wood, LegendColors legend)
        {
            if (legend == null) legend = new LegendColors();
            int w = src.Map.Width, h = src.Map.Height;
            byte[] lm = result.LevelMap;
            GrayImage eng = (result.Engraves != null && level < result.Engraves.Length) ? result.Engraves[level] : null;
            float[] cr = new float[w * h], cg = new float[w * h], cb = new float[w * h];
            for (int p = 0; p < cr.Length; p++)
            {
                float r = 255, g = 255, b = 255;
                if (lm[p] >= level)
                {
                    r = wood.R; g = wood.G; b = wood.B;
                    if (eng != null) StackPreview.Burn(eng.Pixels[p], ref r, ref g, ref b, legend.Engraved);
                }
                cr[p] = r; cg[p] = g; cb[p] = b;
            }
            return StackPreview.ToBitmap(w, h, cr, cg, cb);
        }

        private static readonly Color SelectColor = Color.FromArgb(0, 120, 215);

    }
}
