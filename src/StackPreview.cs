// StackPreview.cs - OWNER: lead (Opus). Simulated glued stack of wood layers.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LaserLayer
{
    public static class StackPreview
    {
        private const double ShadowMm = 0.6;

        /// <summary>
        /// Canvas-sized 24bpp bitmap of the finished stack seen from above: every layer in the same wood colour,
        /// a small drop shadow under each layer, engraving darkening the wood. Needs a full Build result.
        /// Caller disposes.
        /// </summary>
        public static Bitmap Render(ProcessedSource src, LayerResult result, Color wood)
        {
            return Render(src, result, wood, new LegendColors());
        }

        /// <summary>Same, with the user's legend colours (engraving darkens towards legend.Engraved).</summary>
        public static Bitmap Render(ProcessedSource src, LayerResult result, Color wood, LegendColors legend)
        {
            Color burnTo = legend != null ? legend.Engraved : new LegendColors().Engraved;
            int w = src.Map.Width, h = src.Map.Height;
            int s = Math.Max(1, (int)Math.Round(ShadowMm * src.PxPerMm));
            byte[] top = TopLevels(result.LevelMap, result.LayerCount);
            float[] cr = new float[w * h], cg = new float[w * h], cb = new float[w * h];
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int p = y * w + x;
                    int k = top[p];
                    float r, g, b;
                    if (k == 0) { r = 255; g = 255; b = 255; }
                    else
                    {
                        r = wood.R; g = wood.G; b = wood.B;
                        GrayImage engrave = (result.Engraves != null && k < result.Engraves.Length) ? result.Engraves[k] : null;
                        if (engrave != null) Burn(engrave.Pixels[p], ref r, ref g, ref b, burnTo);
                        // cut edge of this piece: slightly darker rim
                        if (x == 0 || top[p - 1] < k || x == w - 1 || top[p + 1] < k ||
                            y == 0 || top[p - w] < k || y == h - 1 || top[p + w] < k)
                        { r *= 0.72f; g *= 0.72f; b *= 0.72f; }
                    }
                    // shadow cast down-right by any higher layer
                    if (x >= s && y >= s && top[(y - s) * w + (x - s)] > k) { r *= 0.66f; g *= 0.66f; b *= 0.66f; }
                    cr[p] = r; cg[p] = g; cb[p] = b;
                }
            }
            return ToBitmap(w, h, cr, cg, cb);
        }

        /// <summary>Darken a wood colour like the laser would for engrave value v (0 = full burn, 255 = none).</summary>
        internal static void Burn(int v, ref float r, ref float g, ref float b)
        {
            Burn(v, ref r, ref g, ref b, Color.FromArgb(38, 24, 14));
        }

        /// <summary>Darken towards burnTo: v = 0 is a full burn (88% of the way), 255 none.</summary>
        internal static void Burn(int v, ref float r, ref float g, ref float b, Color burnTo)
        {
            if (v >= 255) return;
            float burn = (255 - v) / 255f * 0.88f;
            r = r + (burnTo.R - r) * burn; g = g + (burnTo.G - g) * burn; b = b + (burnTo.B - b) * burn;
        }

        /// <summary>Top-most layer at each pixel, capped at maxLevel.</summary>
        internal static byte[] TopLevels(byte[] levelMap, int maxLevel)
        {
            byte[] top = new byte[levelMap.Length];
            for (int p = 0; p < top.Length; p++) top[p] = (byte)Math.Min(levelMap[p], maxLevel);
            return top;
        }

        internal static Bitmap ToBitmap(int w, int h, float[] cr, float[] cg, float[] cb)
        {
            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
            try
            {
                int stride = data.Stride;
                byte[] row = new byte[stride];
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int p = y * w + x, o = x * 3;
                        row[o] = ToByte(cb[p]); row[o + 1] = ToByte(cg[p]); row[o + 2] = ToByte(cr[p]);
                    }
                    Marshal.Copy(row, 0, new IntPtr(data.Scan0.ToInt64() + (long)y * stride), stride);
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
            return bmp;
        }

        private static byte ToByte(float v)
        {
            if (v <= 0) return 0;
            if (v >= 255) return 255;
            return (byte)(v + 0.5f);
        }
    }
}
