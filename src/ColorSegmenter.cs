// ColorSegmenter.cs - OWNER: lead (Opus). Colour shape mode: every colour is its own shape.
//
// The user colours areas to say "these are separate", then picks the grey each colour engraves as (yellow =
// black, green = 30% grey ...). Two colours with the same grey stay separate shapes.
//  1. Palette (found once per image, at its own resolution): the most common colours, at least ColorDifference
//     apart; colours that are just a blend of two stronger ones (anti-aliased edges) are left out. The
//     background colour (most common border colour) is always first.
//  2. Every pixel takes its nearest palette colour; touching pixels of one colour form a region; specks and
//     1-2 px slivers merge into the neighbour they share the most border with (ToneSegmenter steps).
//  3. The engrave greyscale is each pixel's colour mapped to its grey, so engraving burns what the user chose.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace LaserLayer
{
    public static class ColorSegmenter
    {
        // ------------------------------------------------------------------ colour images

        /// <summary>Load a JPG/PNG/BMP/GIF as colour, transparent pixels composited over white. The file is not
        /// locked. Throws InvalidDataException with a user-readable message if it is not an image.</summary>
        public static ColorImage LoadColor(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            try
            {
                using (MemoryStream ms = new MemoryStream(bytes))
                using (Bitmap b = new Bitmap(ms))
                    return FromBitmap(b);
            }
            catch (ArgumentException ex) { throw new InvalidDataException("This file is not an image LaserLayer can read.", ex); }
        }

        public static ColorImage FromBitmap(Bitmap src)
        {
            int w = src.Width, h = src.Height;
            ColorImage img = new ColorImage(w, h);
            using (Bitmap b = new Bitmap(w, h, PixelFormat.Format32bppArgb))
            {
                using (Graphics g = Graphics.FromImage(b)) { g.Clear(Color.Transparent); g.DrawImage(src, 0, 0, w, h); }
                BitmapData d = b.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                try
                {
                    byte[] row = new byte[w * 4];
                    for (int y = 0; y < h; y++)
                    {
                        Marshal.Copy(new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), row, 0, w * 4);
                        for (int x = 0; x < w; x++)
                        {
                            int a = row[x * 4 + 3], o = (y * w + x) * 3;
                            for (int c = 0; c < 3; c++)
                            {
                                int v = row[x * 4 + 2 - c];                       // BGRA -> R, G, B
                                img.Rgb[o + c] = (byte)((v * a + 255 * (255 - a) + 127) / 255);
                            }
                        }
                    }
                }
                finally { b.UnlockBits(d); }
            }
            return img;
        }

        /// <summary>24bpp bitmap of a colour image. Caller disposes.</summary>
        public static Bitmap ToBitmap(ColorImage img)
        {
            int w = img.Width, h = img.Height;
            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            BitmapData d = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
            try
            {
                byte[] row = new byte[d.Stride];
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int i = (y * w + x) * 3;
                        row[x * 3] = img.Rgb[i + 2]; row[x * 3 + 1] = img.Rgb[i + 1]; row[x * 3 + 2] = img.Rgb[i];
                    }
                    Marshal.Copy(row, 0, new IntPtr(d.Scan0.ToInt64() + (long)y * d.Stride), d.Stride);
                }
            }
            finally { bmp.UnlockBits(d); }
            return bmp;
        }

        /// <summary>Lossless PNG bytes of a colour image (for project files).</summary>
        public static byte[] EncodePng(ColorImage img)
        {
            using (Bitmap b = ToBitmap(img))
            using (MemoryStream ms = new MemoryStream())
            {
                b.Save(ms, ImageFormat.Png);
                return ms.ToArray();
            }
        }

        public static ColorImage DecodePng(byte[] png)
        {
            using (MemoryStream ms = new MemoryStream(png))
            using (Bitmap b = new Bitmap(ms))
                return FromBitmap(b);
        }

        /// <summary>Luminance greyscale of a colour image (0.299 R + 0.587 G + 0.114 B).</summary>
        public static GrayImage ToGray(ColorImage img)
        {
            GrayImage g = new GrayImage(img.Width, img.Height);
            for (int p = 0; p < g.Pixels.Length; p++)
                g.Pixels[p] = Lum(img.Rgb[p * 3], img.Rgb[p * 3 + 1], img.Rgb[p * 3 + 2]);
            return g;
        }

        public static ColorImage Crop(ColorImage img, Rectangle r)
        {
            ColorImage o = new ColorImage(r.Width, r.Height);
            for (int y = 0; y < r.Height; y++)
                Buffer.BlockCopy(img.Rgb, ((r.Y + y) * img.Width + r.X) * 3, o.Rgb, y * r.Width * 3, r.Width * 3);
            return o;
        }

        /// <summary>High-quality bicubic resample (edges not darkened).</summary>
        public static ColorImage Resize(ColorImage img, int width, int height)
        {
            if (width == img.Width && height == img.Height)
            {
                ColorImage c = new ColorImage(width, height);
                Buffer.BlockCopy(img.Rgb, 0, c.Rgb, 0, img.Rgb.Length);
                return c;
            }
            using (Bitmap src = ToBitmap(img))
            using (Bitmap dst = new Bitmap(width, height, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(dst))
                using (ImageAttributes ia = new ImageAttributes())
                {
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(src, new Rectangle(0, 0, width, height), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
                }
                return FromBitmap(dst);
            }
        }

        public static ColorImage Pad(ColorImage img, int margin, Color fill)
        {
            ColorImage o = new ColorImage(img.Width + 2 * margin, img.Height + 2 * margin);
            for (int p = 0; p < o.Width * o.Height; p++) { o.Rgb[p * 3] = fill.R; o.Rgb[p * 3 + 1] = fill.G; o.Rgb[p * 3 + 2] = fill.B; }
            for (int y = 0; y < img.Height; y++)
                Buffer.BlockCopy(img.Rgb, y * img.Width * 3, o.Rgb, ((y + margin) * o.Width + margin) * 3, img.Width * 3);
            return o;
        }

        // ------------------------------------------------------------------ palette

        /// <summary>Most common colour of the outer border (the background colour).</summary>
        public static Color BackgroundColor(ColorImage img)
        {
            Dictionary<int, int> counts = new Dictionary<int, int>();
            int bw = Math.Max(1, Math.Min(img.Width, img.Height) / 50);
            for (int y = 0; y < img.Height; y++)
                for (int x = 0; x < img.Width; x++)
                {
                    if (x >= bw && y >= bw && x < img.Width - bw && y < img.Height - bw) continue;
                    int k = Bin(img, (y * img.Width + x) * 3), c;
                    counts.TryGetValue(k, out c);
                    counts[k] = c + 1;
                }
            int best = -1, bestC = -1;
            foreach (KeyValuePair<int, int> kv in counts) if (kv.Value > bestC) { bestC = kv.Value; best = kv.Key; }
            return BinColor(best);
        }

        /// <summary>True when the image has real colour (a few percent of clearly saturated pixels).</summary>
        public static bool HasColor(ColorImage img)
        {
            int step = Math.Max(1, (int)Math.Sqrt(img.Width * (double)img.Height / 250000.0));
            int sat = 0, n = 0;
            for (int y = 0; y < img.Height; y += step)
                for (int x = 0; x < img.Width; x += step)
                {
                    int i = (y * img.Width + x) * 3;
                    int mx = Math.Max(img.Rgb[i], Math.Max(img.Rgb[i + 1], img.Rgb[i + 2]));
                    int mn = Math.Min(img.Rgb[i], Math.Min(img.Rgb[i + 1], img.Rgb[i + 2]));
                    n++;
                    if (mx - mn > 60) sat++;
                }
            return sat * 50 >= n;     // at least 2% clearly coloured pixels
        }

        /// <summary>
        /// The image's colours: background first, then the most common colours at least colorDifference apart,
        /// each holding at least 0.15% of the pixels, leaving out colours that are only a blend of two stronger
        /// ones (anti-aliased edges). Each entry's Gray starts as the colour's luminance. At most 24 colours.
        /// </summary>
        public static List<ColorEntry> FindPalette(ColorImage img, int colorDifference)
        {
            int n = img.Width * img.Height;
            int step = Math.Max(1, (int)Math.Sqrt(n / 1000000.0));
            int[] count = new int[4096];
            long[] sr = new long[4096], sg = new long[4096], sb = new long[4096];
            int sampled = 0;
            for (int y = 0; y < img.Height; y += step)
                for (int x = 0; x < img.Width; x += step)
                {
                    int i = (y * img.Width + x) * 3, k = Bin(img, i);
                    count[k]++; sr[k] += img.Rgb[i]; sg[k] += img.Rgb[i + 1]; sb[k] += img.Rgb[i + 2];
                    sampled++;
                }
            List<int> bins = new List<int>();
            for (int k = 0; k < 4096; k++) if (count[k] > 0) bins.Add(k);
            bins.Sort(delegate(int a, int b) { return count[b].CompareTo(count[a]); });

            Color bg = BackgroundColor(img);
            List<ColorEntry> pal = new List<ColorEntry>();
            List<int> palCount = new List<int>();
            ColorEntry be = new ColorEntry();
            be.Color = bg;
            pal.Add(be);
            palCount.Add(0);
            double minCount = Math.Max(10, sampled * 0.0015);
            foreach (int k in bins)
            {
                if (count[k] < minCount || pal.Count >= 24) break;
                Color c = Color.FromArgb((int)(sr[k] / count[k]), (int)(sg[k] / count[k]), (int)(sb[k] / count[k]));
                int near = -1;
                double nd = double.MaxValue;
                for (int i = 0; i < pal.Count; i++) { double d = Dist(c, pal[i].Color); if (d < nd) { nd = d; near = i; } }
                if (nd < colorDifference) { palCount[near] += count[k]; continue; }
                if (IsBlend(c, pal, colorDifference * 0.5)) continue;
                ColorEntry e = new ColorEntry();
                e.Color = c;
                pal.Add(e);
                palCount.Add(count[k]);
            }
            // shares: nearest palette colour of every sampled pixel
            int[] share = new int[pal.Count];
            for (int y = 0; y < img.Height; y += step)
                for (int x = 0; x < img.Width; x += step)
                    share[Nearest(pal, img, (y * img.Width + x) * 3)]++;
            for (int i = 0; i < pal.Count; i++)
            {
                pal[i].Share = share[i] / (double)Math.Max(1, sampled);
                pal[i].Gray = Lum(pal[i].Color.R, pal[i].Color.G, pal[i].Color.B);
            }
            return pal;
        }

        /// <summary>True if c lies (within tol) on the straight line between two palette colours.</summary>
        private static bool IsBlend(Color c, List<ColorEntry> pal, double tol)
        {
            for (int a = 0; a < pal.Count; a++)
                for (int b = a + 1; b < pal.Count; b++)
                {
                    double ax = pal[a].Color.R, ay = pal[a].Color.G, az = pal[a].Color.B;
                    double dx = pal[b].Color.R - ax, dy = pal[b].Color.G - ay, dz = pal[b].Color.B - az;
                    double len2 = dx * dx + dy * dy + dz * dz;
                    if (len2 < 1) continue;
                    double t = ((c.R - ax) * dx + (c.G - ay) * dy + (c.B - az) * dz) / len2;
                    if (t <= 0.05 || t >= 0.95) continue;
                    double px = ax + t * dx - c.R, py = ay + t * dy - c.G, pz = az + t * dz - c.B;
                    if (Math.Sqrt(px * px + py * py + pz * pz) < tol) return true;
                }
            return false;
        }

        // ------------------------------------------------------------------ segmentation

        /// <summary>
        /// Shapes of a colour canvas whose margin is the background colour: every pixel takes its nearest palette
        /// colour, same-colour areas become regions (specks and slivers merged), region 0 is the background.
        /// gray receives the engrave greyscale (each pixel's colour mapped to its palette grey).
        /// </summary>
        public static RegionMap Segment(ColorImage canvas, ColorOptions o, double pxPerMm, out GrayImage gray)
        {
            int w = canvas.Width, h = canvas.Height, n = w * h;
            if (o.Palette.Count == 0) throw new InvalidOperationException("The colour list is empty.");
            byte[] cls = new byte[n];
            gray = new GrayImage(w, h);
            Dictionary<int, byte> cache = new Dictionary<int, byte>();
            for (int p = 0; p < n; p++)
            {
                int i = p * 3, key = (canvas.Rgb[i] << 16) | (canvas.Rgb[i + 1] << 8) | canvas.Rgb[i + 2];
                byte c;
                if (!cache.TryGetValue(key, out c)) { c = (byte)Nearest(o.Palette, canvas, i); cache[key] = c; }
                cls[p] = c;
                gray.Pixels[p] = o.Palette[c].Gray;
            }
            int[] labels = ToneSegmenter.LabelClasses(cls, w, h);
            double minArea = Math.Max(4.0, Math.Pow(0.35 * pxPerMm, 2));
            for (int round = 0; round < 6; round++)
                if (!ToneSegmenter.MergeSmall(labels, gray.Pixels, w, h, minArea)) break;
            ToneSegmenter.Compact(labels, w, h);
            // engrave grey follows the merged regions' colours: each pixel takes its region's majority class grey
            RegionMap map = ToneSegmenter.BuildMap(labels, gray.Pixels, w, h);
            int k = map.Regions.Count;
            int[,] votes = new int[k, o.Palette.Count];
            for (int p = 0; p < n; p++) votes[labels[p], cls[p]]++;
            byte[] regionGray = new byte[k];
            for (int r = 0; r < k; r++)
            {
                int best = 0;
                for (int c = 1; c < o.Palette.Count; c++) if (votes[r, c] > votes[r, best]) best = c;
                regionGray[r] = o.Palette[best].Gray;
                map.Regions[r].Tone = regionGray[r];
                map.Regions[r].IsInk = regionGray[r] < 128;
            }
            for (int p = 0; p < n; p++) gray.Pixels[p] = regionGray[labels[p]];
            return map;
        }

        /// <summary>Preview of the shapes for the Import page: each shape in its chosen grey, borders in blue.
        /// pxPerMm sizes the speck clean-up. Caller disposes.</summary>
        public static Bitmap RenderPreview(ColorImage img, ColorOptions o, double pxPerMm)
        {
            Color bg = o.Palette.Count > 0 ? o.Palette[0].Color : BackgroundColor(img);
            ColorImage padded = Pad(img, 2, bg);
            GrayImage gray;
            RegionMap map = Segment(padded, o, pxPerMm, out gray);
            int w = img.Width, h = img.Height, pw = padded.Width;
            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
            try
            {
                byte[] row = new byte[data.Stride];
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int p = (y + 2) * pw + x + 2, lab = map.Labels[p];
                        bool border = map.Labels[p + 1] != lab || map.Labels[p + pw] != lab;
                        byte t = gray.Pixels[p];
                        if (border) { row[x * 3] = 215; row[x * 3 + 1] = 120; row[x * 3 + 2] = 0; }
                        else { row[x * 3] = t; row[x * 3 + 1] = t; row[x * 3 + 2] = t; }
                    }
                    Marshal.Copy(row, 0, new IntPtr(data.Scan0.ToInt64() + (long)y * data.Stride), data.Stride);
                }
            }
            finally { bmp.UnlockBits(data); }
            return bmp;
        }

        // ------------------------------------------------------------------ helpers

        private static int Nearest(List<ColorEntry> pal, ColorImage img, int i)
        {
            int best = 0;
            double bd = double.MaxValue;
            for (int c = 0; c < pal.Count; c++)
            {
                double dr = img.Rgb[i] - pal[c].Color.R, dg = img.Rgb[i + 1] - pal[c].Color.G, db = img.Rgb[i + 2] - pal[c].Color.B;
                double d = dr * dr + dg * dg + db * db;
                if (d < bd) { bd = d; best = c; }
            }
            return best;
        }

        private static double Dist(Color a, Color b)
        {
            double dr = a.R - b.R, dg = a.G - b.G, db = a.B - b.B;
            return Math.Sqrt(dr * dr + dg * dg + db * db);
        }

        private static int Bin(ColorImage img, int i)
        {
            return ((img.Rgb[i] >> 4) << 8) | ((img.Rgb[i + 1] >> 4) << 4) | (img.Rgb[i + 2] >> 4);
        }

        private static Color BinColor(int k)
        {
            return Color.FromArgb(((k >> 8) & 15) * 16 + 8, ((k >> 4) & 15) * 16 + 8, (k & 15) * 16 + 8);
        }

        internal static byte Lum(int r, int g, int b)
        {
            return (byte)Math.Min(255, (int)Math.Round(0.299 * r + 0.587 * g + 0.114 * b));
        }
    }
}
