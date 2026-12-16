// EngraveEffects.cs - OWNER: lead (Opus). Engrave effects for the regions the user marks for engraving.
//
// Two kinds of effect:
//  * Shading effects follow the picture's tones (dark parts burn more): Original, Halftone dots,
//    Horizontal lines, Stipple, Dither, Inverted.
//  * Fill patterns cover the whole selected piece no matter what the picture shows there: Solid fill,
//    Half shade, Diagonal lines, Cross-hatch, Wavy lines, Contour rings, Outline only, Checkerboard, Fade.
// Sizes are in millimetres (converted with the canvas resolution) so a pattern looks the same at any
// resolution. Patterns are pure black/white where possible, which diode lasers reproduce best.
using System;
using System.Collections.Generic;
using System.Drawing;

namespace LaserLayer
{
    public static class EngraveEffects
    {
        public const int Count = 15;

        private static readonly string[] Names =
        {
            "Original (exact copy)", "Solid fill", "Half shade (50%)", "Halftone dots", "Diagonal lines",
            "Cross-hatch", "Horizontal lines", "Wavy lines", "Contour rings", "Outline only",
            "Stipple", "Dither", "Checkerboard", "Inverted", "Fade (top to bottom)"
        };

        private static readonly string[] Descriptions =
        {
            "Burns the picture exactly as it is: black burns fully, white stays wood.",
            "Burns the whole piece fully dark.",
            "Burns the whole piece at half power for a medium tone.",
            "Newspaper-style dots: bigger dots where the picture is darker.",
            "Fills the piece with 45-degree lines.",
            "Fills the piece with crossing diagonal lines.",
            "Engraving-style horizontal lines, thicker where the picture is darker.",
            "Fills the piece with gentle wavy lines.",
            "Rings that follow the piece's outline inwards, like a topographic map.",
            "Burns only a thin line just inside the piece's edge.",
            "Random dots, denser where the picture is darker.",
            "Black-and-white dither of the picture's shading (good for photos).",
            "Fills the piece with a checkerboard of small squares.",
            "The negative: white parts burn, black parts stay wood.",
            "Fades from fully dark at the top of the piece to plain wood at the bottom."
        };

        // pattern sizes in millimetres
        private const double HalftoneCellMm = 1.0;
        private const double LineSpacingMm = 0.8;
        private const double HLineSpacingMm = 0.6;
        private const double WaveSpacingMm = 1.0, WaveAmplitudeMm = 0.4, WaveLengthMm = 4.0;
        private const double RingSpacingMm = 1.0, RingWidthMm = 0.35;
        private const double OutlineWidthMm = 0.4;
        private const double CheckerMm = 2.0;

        public static string Name(EngraveEffect e)
        {
            int i = (int)e;
            return i >= 0 && i < Count ? Names[i] : Names[0];
        }

        public static string Description(EngraveEffect e)
        {
            int i = (int)e;
            return i >= 0 && i < Count ? Descriptions[i] : Descriptions[0];
        }

        /// <summary>Every effect name in enum order (for a drop-down list).</summary>
        public static string[] AllNames()
        {
            return (string[])Names.Clone();
        }

        /// <summary>True for effects that follow the picture's tones (they leave white parts unburned).</summary>
        public static bool FollowsShading(EngraveEffect e)
        {
            return e == EngraveEffect.Original || e == EngraveEffect.Halftone || e == EngraveEffect.HorizontalLines ||
                   e == EngraveEffect.Stipple || e == EngraveEffect.Dither || e == EngraveEffect.Inverted;
        }

        /// <summary>
        /// Engrave values for one layer (0 = full burn, 255 = none): every pixel of a region marked for engraving
        /// on `level` and inside that layer's material gets its region's effect. Null if nothing burns.
        /// </summary>
        internal static byte[] Render(ProcessedSource src, LayerResult r, int level)
        {
            RegionMap map = src.Map;
            int w = map.Width, h = map.Height, n = map.Regions.Count;
            int[] labels = map.Labels;
            byte[] gray = src.Gray.Pixels;
            byte[] lm = r.LevelMap;
            int bit = 1 << level;
            EngraveEffect[] fx = (r.RegionEffect != null && level < r.RegionEffect.Length && r.RegionEffect[level] != null)
                ? r.RegionEffect[level] : new EngraveEffect[n];
            double ppm = src.PxPerMm;

            // owner: merged regions count as part of the region they were merged into
            int[] owner = new int[n];
            for (int id = 0; id < n; id++)
            {
                int o = id, guard = 0;
                while (o > 0 && r.RegionMerged[o] && map.Regions[o].ParentId >= 0 && guard++ < 64) o = map.Regions[o].ParentId;
                owner[id] = o;
            }

            bool[] on = new bool[w * h];
            bool needDist = false, any = false;
            for (int p = 0; p < on.Length; p++)
            {
                int lab = labels[p];
                if (lm[p] < level || (r.RegionEngrave[lab] & bit) == 0) continue;
                on[p] = true;
                any = true;
                EngraveEffect e = fx[lab];
                if (e == EngraveEffect.ContourRings || e == EngraveEffect.Outline) needDist = true;
            }
            if (!any) return null;

            // distance (px) from the edge of each engraved piece, for Contour rings / Outline only
            float[] dist = null;
            if (needDist)
            {
                Mask edge = new Mask(w, h);
                bool[] eb = edge.Bits;
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int p = y * w + x;
                        if (!on[p]) continue;
                        int ow = owner[labels[p]];
                        if (x == 0 || y == 0 || x == w - 1 || y == h - 1 ||
                            !on[p - 1] || owner[labels[p - 1]] != ow || !on[p + 1] || owner[labels[p + 1]] != ow ||
                            !on[p - w] || owner[labels[p - w]] != ow || !on[p + w] || owner[labels[p + w]] != ow)
                            eb[p] = true;
                    }
                dist = Morphology.SquaredDistanceToSet(edge);
            }

            double cell = Math.Max(3.0, HalftoneCellMm * ppm);
            double lineSp = Math.Max(3.0, LineSpacingMm * ppm);
            double hSp = Math.Max(3.0, HLineSpacingMm * ppm);
            double waveSp = Math.Max(3.0, WaveSpacingMm * ppm), waveA = WaveAmplitudeMm * ppm, waveL = Math.Max(4.0, WaveLengthMm * ppm);
            double ringSp = Math.Max(3.0, RingSpacingMm * ppm), ringW = Math.Max(1.0, RingWidthMm * ppm);
            double outlineW = Math.Max(1.0, OutlineWidthMm * ppm);
            int checker = Math.Max(2, (int)Math.Round(CheckerMm * ppm));
            const double S = 0.70710678;

            byte[] o2 = new byte[w * h];
            for (int i = 0; i < o2.Length; i++) o2[i] = 255;
            float[] err = null;
            bool burns = false;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int p = y * w + x;
                    if (!on[p]) continue;
                    int lab = labels[p];
                    EngraveEffect e = fx[lab];
                    int v = gray[p];
                    double dark = (255 - v) / 255.0;
                    int outV;
                    switch (e)
                    {
                        case EngraveEffect.Solid: outV = 0; break;
                        case EngraveEffect.HalfShade: outV = 128; break;
                        case EngraveEffect.Halftone:
                        {
                            double u = (x + y) * S / cell, t = (x - y) * S / cell;
                            double fu = u - Math.Floor(u) - 0.5, ft = t - Math.Floor(t) - 0.5;
                            double radius = 0.5 * Math.Sqrt(dark) * 0.95;
                            outV = (fu * fu + ft * ft) < radius * radius ? 0 : 255;
                            break;
                        }
                        case EngraveEffect.DiagonalLines:
                            outV = Mod((x + y) * S, lineSp) < lineSp * 0.45 ? 0 : 255;
                            break;
                        case EngraveEffect.CrossHatch:
                            outV = (Mod((x + y) * S, lineSp) < lineSp * 0.3 || Mod((x - y) * S, lineSp) < lineSp * 0.3) ? 0 : 255;
                            break;
                        case EngraveEffect.HorizontalLines:
                            outV = Mod(y, hSp) < hSp * 0.9 * dark ? 0 : 255;
                            break;
                        case EngraveEffect.WavyLines:
                        {
                            double yy = y + waveA * Math.Sin(2 * Math.PI * x / waveL);
                            outV = Mod(yy, waveSp) < waveSp * 0.4 ? 0 : 255;
                            break;
                        }
                        case EngraveEffect.ContourRings:
                        {
                            double d = Math.Sqrt(dist[p]);
                            outV = Mod(d, ringSp) < ringW ? 0 : 255;
                            break;
                        }
                        case EngraveEffect.Outline:
                            outV = Math.Sqrt(dist[p]) < outlineW ? 0 : 255;
                            break;
                        case EngraveEffect.Stipple:
                            outV = Hash01(x, y) < dark * 0.55 ? 0 : 255;
                            break;
                        case EngraveEffect.Dither:
                        {
                            if (err == null) err = new float[w * h];
                            double value = v + err[p];
                            outV = value < 128 ? 0 : 255;
                            float e2 = (float)(value - outV);
                            Spread(err, on, fx, labels, w, h, x + 1, y, e2 * 7f / 16f);
                            Spread(err, on, fx, labels, w, h, x - 1, y + 1, e2 * 3f / 16f);
                            Spread(err, on, fx, labels, w, h, x, y + 1, e2 * 5f / 16f);
                            Spread(err, on, fx, labels, w, h, x + 1, y + 1, e2 * 1f / 16f);
                            break;
                        }
                        case EngraveEffect.Checkerboard:
                            outV = (((x / checker) + (y / checker)) & 1) == 0 ? 0 : 255;
                            break;
                        case EngraveEffect.Inverted: outV = 255 - v; break;
                        case EngraveEffect.Fade:
                        {
                            Rectangle b = map.Regions[owner[lab]].Bounds;
                            double t = b.Height <= 1 ? 0.0 : (y - b.Top) / (double)(b.Height - 1);
                            outV = (int)Math.Round(255.0 * Math.Max(0.0, Math.Min(1.0, t)));
                            break;
                        }
                        default: outV = v; break;   // Original
                    }
                    if (outV < 0) outV = 0; else if (outV > 255) outV = 255;
                    // darkness: scale the burn (255 = none) by the region's darkness on this layer
                    int dk = (r.RegionDarkness != null && level < r.RegionDarkness.Length && r.RegionDarkness[level] != null)
                        ? r.RegionDarkness[level][lab] : 100;
                    if (dk < 100) outV = 255 - (255 - outV) * dk / 100;
                    o2[p] = (byte)outV;
                    if (outV < 255) burns = true;
                }
            }
            return burns ? o2 : null;
        }

        private static double Mod(double a, double m)
        {
            double r = a % m;
            return r < 0 ? r + m : r;
        }

        private static void Spread(float[] err, bool[] on, EngraveEffect[] fx, int[] labels, int w, int h, int x, int y, float amount)
        {
            if (x < 0 || y < 0 || x >= w || y >= h) return;
            int p = y * w + x;
            if (!on[p] || fx[labels[p]] != EngraveEffect.Dither) return;
            err[p] += amount;
        }

        /// <summary>Repeatable pseudo-random number in [0,1) per pixel.</summary>
        private static double Hash01(int x, int y)
        {
            unchecked
            {
                uint hsh = (uint)(x * 73856093) ^ (uint)(y * 19349663);
                hsh ^= hsh >> 13; hsh *= 0x5bd1e995; hsh ^= hsh >> 15;
                return (hsh & 0xFFFFFF) / 16777216.0;
            }
        }
    }
}
