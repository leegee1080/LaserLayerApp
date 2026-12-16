// Pipeline.cs - OWNER: lead (Opus). Source image -> shared processed canvas.
using System;
using System.Drawing;

namespace LaserLayer
{
    public static class Pipeline
    {
        /// <summary>White margin added around the design on every output canvas.</summary>
        public const double MarginMm = 2.0;

        /// <summary>Engrave pixels at or above this grey always become pure white (no faint burn).</summary>
        public const int WhitePoint = 250;

        /// <summary>Largest canvas side (px) Prepare will produce; larger requests are refused
        /// (8000 px = 800 mm at the default 10 px/mm; memory use is about 100 bytes per pixel).</summary>
        public const int MaxCanvasPx = 8000;

        /// <summary>
        /// Bounding box of the design in the native greyscale image (ink = pixel &lt; threshold), ignoring specks
        /// smaller than 0.02% of the image area (at least 4 px). Rectangle.Empty if there is no ink.
        /// </summary>
        public static Rectangle DesignBounds(GrayImage nativeGray, int threshold)
        {
            if (nativeGray == null) throw new ArgumentNullException("nativeGray");
            Mask ink = ImageOps.Threshold(nativeGray, threshold);
            int minArea = Math.Max(4, (int)(0.0002 * nativeGray.Width * (double)nativeGray.Height));
            return Regions.InkBounds(ink, minArea);
        }

        /// <summary>Margin in pixels for a resolution.</summary>
        public static int MarginPx(double pxPerMm)
        {
            return Math.Max(2, (int)Math.Round(MarginMm * pxPerMm));
        }

        /// <summary>Canvas size (px, including margin) that Prepare would produce, and the design height in mm.</summary>
        public static Size PredictCanvasPx(Rectangle designBounds, double designWidthMm, double pxPerMm, out double designHeightMm)
        {
            if (designBounds.Width <= 0 || designBounds.Height <= 0 || designWidthMm <= 0 || pxPerMm <= 0)
            {
                designHeightMm = 0;
                return Size.Empty;
            }
            double aspect = designBounds.Height / (double)designBounds.Width;
            designHeightMm = designWidthMm * aspect;
            int wPx = DesignPx(designWidthMm, pxPerMm);
            int hPx = DesignPx(designHeightMm, pxPerMm);
            int m = MarginPx(pxPerMm);
            return new Size(wPx + 2 * m, hPx + 2 * m);
        }

        // ------------------------------------------------------------------ grey-tones mode

        /// <summary>
        /// Bounding box of the design in grey-tones mode: everything that differs from the background tone (the
        /// most common border tone) by more than the tone difference, ignoring specks. Rectangle.Empty if none.
        /// </summary>
        public static Rectangle DesignBoundsTones(GrayImage nativeGray, ToneOptions o)
        {
            if (nativeGray == null) throw new ArgumentNullException("nativeGray");
            if (o == null) o = new ToneOptions();
            byte bg = ToneSegmenter.BackgroundTone(nativeGray);
            int tol = Math.Max(4, o.ToneDifference / 2 + 1);
            Mask m = new Mask(nativeGray.Width, nativeGray.Height);
            for (int p = 0; p < m.Bits.Length; p++) m.Bits[p] = Math.Abs(nativeGray.Pixels[p] - bg) > tol;
            int minArea = Math.Max(4, (int)(0.0002 * nativeGray.Width * (double)nativeGray.Height));
            return Regions.InkBounds(m, minArea);
        }

        /// <summary>
        /// Grey-tones version of Prepare: crop to DesignBoundsTones, resample to designWidthMm at pxPerMm, add the
        /// margin in the background tone, and find the shapes with ToneSegmenter. Gray keeps the image's own tones
        /// (only near-white is clipped to white) so engraving copies them exactly.
        /// </summary>
        public static ProcessedSource PrepareTones(GrayImage nativeGray, ToneOptions o, double designWidthMm, double pxPerMm)
        {
            if (nativeGray == null) throw new ArgumentNullException("nativeGray");
            if (o == null) o = new ToneOptions();
            if (designWidthMm <= 0) throw new InvalidOperationException("The design width must be greater than zero.");
            if (pxPerMm <= 0) throw new InvalidOperationException("The resolution must be greater than zero.");
            Rectangle bounds = DesignBoundsTones(nativeGray, o);
            if (bounds.IsEmpty || bounds.Width < 1 || bounds.Height < 1)
                throw new InvalidOperationException("No shapes were found in this image: everything is the background tone. Try a smaller tone difference.");
            double designHeightMm;
            Size canvas = PredictCanvasPx(bounds, designWidthMm, pxPerMm, out designHeightMm);
            if (canvas.Width > MaxCanvasPx || canvas.Height > MaxCanvasPx)
                throw new InvalidOperationException(String.Format(
                    "That would make a {0} x {1} pixel image, which is too large. Use a smaller width or a lower resolution (Preferences).",
                    canvas.Width, canvas.Height));
            int margin = MarginPx(pxPerMm);
            int wPx = canvas.Width - 2 * margin, hPx = canvas.Height - 2 * margin;
            byte bg = ToneSegmenter.BackgroundTone(nativeGray);
            GrayImage scaled = ImageOps.Resize(ImageOps.Crop(nativeGray, bounds), wPx, hPx);
            GrayImage padded = ImageOps.Pad(scaled, margin, bg);

            ProcessedSource src = new ProcessedSource();
            src.Mode = ShapeMode.Tones;
            src.Tones = o.Clone();
            src.Map = ToneSegmenter.Segment(padded, o, pxPerMm, Math.Max(1.0, wPx / (double)bounds.Width));
            src.Gray = ImageOps.WhiteClip(padded, WhitePoint);
            Mask ink = new Mask(padded.Width, padded.Height);
            for (int p = 0; p < ink.Bits.Length; p++) ink.Bits[p] = src.Map.Regions[src.Map.Labels[p]].IsInk;
            src.Ink = ink;
            src.PxPerMm = pxPerMm;
            src.MarginPx = margin;
            src.Threshold = 0;
            src.DesignWidthMm = wPx / pxPerMm;
            src.DesignHeightMm = hPx / pxPerMm;
            return src;
        }

        // ------------------------------------------------------------------ colour mode

        /// <summary>Bounding box of everything that is not the background colour (palette entry 0), ignoring specks.</summary>
        public static Rectangle DesignBoundsColors(ColorImage native, ColorOptions o)
        {
            if (native == null) throw new ArgumentNullException("native");
            if (o == null || o.Palette.Count == 0) return Rectangle.Empty;
            Mask m = new Mask(native.Width, native.Height);
            int n = native.Width * native.Height;
            Color bg = o.Palette[0].Color;
            for (int p = 0; p < n; p++)
            {
                int i = p * 3;
                double best = Sq(native.Rgb[i] - bg.R) + Sq(native.Rgb[i + 1] - bg.G) + Sq(native.Rgb[i + 2] - bg.B);
                bool other = false;
                for (int c = 1; c < o.Palette.Count && !other; c++)
                {
                    Color pc = o.Palette[c].Color;
                    if (Sq(native.Rgb[i] - pc.R) + Sq(native.Rgb[i + 1] - pc.G) + Sq(native.Rgb[i + 2] - pc.B) < best) other = true;
                }
                m.Bits[p] = other;
            }
            int minArea = Math.Max(4, (int)(0.0002 * n));
            return Regions.InkBounds(m, minArea);
        }

        private static double Sq(int v) { return v * (double)v; }

        /// <summary>
        /// Colour-mode version of Prepare: crop to DesignBoundsColors, resample, add the margin in the background
        /// colour, and make every colour its own shape. Gray is each pixel's colour mapped to its chosen grey.
        /// </summary>
        public static ProcessedSource PrepareColors(ColorImage native, ColorOptions o, double designWidthMm, double pxPerMm)
        {
            if (native == null) throw new ArgumentNullException("native");
            if (o == null || o.Palette.Count < 2) throw new InvalidOperationException("No colours other than the background were found in this image.");
            if (designWidthMm <= 0) throw new InvalidOperationException("The design width must be greater than zero.");
            if (pxPerMm <= 0) throw new InvalidOperationException("The resolution must be greater than zero.");
            Rectangle bounds = DesignBoundsColors(native, o);
            if (bounds.IsEmpty) throw new InvalidOperationException("No shapes were found: everything is the background colour.");
            double designHeightMm;
            Size canvas = PredictCanvasPx(bounds, designWidthMm, pxPerMm, out designHeightMm);
            if (canvas.Width > MaxCanvasPx || canvas.Height > MaxCanvasPx)
                throw new InvalidOperationException(String.Format(
                    "That would make a {0} x {1} pixel image, which is too large. Use a smaller width or a lower resolution (Preferences).",
                    canvas.Width, canvas.Height));
            int margin = MarginPx(pxPerMm);
            int wPx = canvas.Width - 2 * margin, hPx = canvas.Height - 2 * margin;
            ColorImage padded = ColorSegmenter.Pad(ColorSegmenter.Resize(ColorSegmenter.Crop(native, bounds), wPx, hPx), margin, o.Palette[0].Color);
            ProcessedSource src = new ProcessedSource();
            GrayImage gray;
            src.Map = ColorSegmenter.Segment(padded, o, pxPerMm, out gray);
            src.Gray = ImageOps.WhiteClip(gray, WhitePoint);
            src.Mode = ShapeMode.Colors;
            src.Colors = o.Clone();
            Mask ink = new Mask(gray.Width, gray.Height);
            for (int p = 0; p < ink.Bits.Length; p++) ink.Bits[p] = src.Map.Regions[src.Map.Labels[p]].IsInk;
            src.Ink = ink;
            src.PxPerMm = pxPerMm;
            src.MarginPx = margin;
            src.DesignWidthMm = wPx / pxPerMm;
            src.DesignHeightMm = hPx / pxPerMm;
            return src;
        }

        /// <summary>
        /// Make the paper colour pure white for engraving. The paper level is the most common grey among the
        /// paper (non-ink) pixels of the design; everything within 6 levels of it (and anything at or above
        /// WhitePoint) becomes 255, and darker greys are stretched by the same factor so black stays black.
        /// A scan with off-white paper (e.g. 243) therefore does not leave a faint burn across every panel.
        /// </summary>
        public static GrayImage LevelPaper(GrayImage padded, int threshold, int margin)
        {
            long[] hist = new long[256];
            byte[] px = padded.Pixels;
            int w = padded.Width, h = padded.Height;
            for (int y = margin; y < h - margin; y++)
            {
                int row = y * w;
                for (int x = margin; x < w - margin; x++)
                {
                    int v = px[row + x];
                    if (v >= threshold) hist[v]++;
                }
            }
            int mode = 255;
            long best = -1;
            for (int v = Math.Max(0, threshold); v < 256; v++)
                if (hist[v] > best) { best = hist[v]; mode = v; }
            if (best <= 0) mode = 255;
            int cut = Math.Max(threshold + 1, Math.Min(WhitePoint, mode - 6));
            if (cut > 255) cut = 255;

            byte[] lut = new byte[256];
            for (int v = 0; v < 256; v++)
            {
                if (v >= cut) lut[v] = 255;
                else lut[v] = (byte)Math.Min(254, (int)Math.Round(v * 255.0 / cut));
            }
            GrayImage o = new GrayImage(w, h);
            byte[] op = o.Pixels;
            for (int i = 0; i < px.Length; i++) op[i] = lut[px[i]];
            return o;
        }

        private static int DesignPx(double mm, double pxPerMm)
        {
            double px = Math.Round(mm * pxPerMm);
            if (px > int.MaxValue / 4) return int.MaxValue / 4;
            return Math.Max(1, (int)px);
        }

        /// <summary>
        /// Crop the native greyscale to the design bounds, resample so the design is designWidthMm wide at
        /// pxPerMm, add a MarginMm white margin, then threshold and label regions. The canvas greyscale is
        /// levelled so the paper colour becomes pure white (LevelPaper). Throws InvalidOperationException with a user-readable message if the
        /// image has no ink or the canvas would exceed MaxCanvasPx.
        /// </summary>
        public static ProcessedSource Prepare(GrayImage nativeGray, int threshold, double designWidthMm, double pxPerMm)
        {
            if (nativeGray == null) throw new ArgumentNullException("nativeGray");
            if (designWidthMm <= 0) throw new InvalidOperationException("The design width must be greater than zero.");
            if (pxPerMm <= 0) throw new InvalidOperationException("The resolution must be greater than zero.");

            Rectangle bounds = DesignBounds(nativeGray, threshold);
            if (bounds.IsEmpty || bounds.Width < 1 || bounds.Height < 1)
                throw new InvalidOperationException("No dark design was found in this image. Try another threshold, or tick Invert if the design is white on black.");

            double designHeightMm;
            Size canvas = PredictCanvasPx(bounds, designWidthMm, pxPerMm, out designHeightMm);
            if (canvas.Width > MaxCanvasPx || canvas.Height > MaxCanvasPx)
                throw new InvalidOperationException(String.Format(
                    "That would make a {0} x {1} pixel image, which is too large. Use a smaller width or a lower resolution (Preferences).",
                    canvas.Width, canvas.Height));

            int margin = MarginPx(pxPerMm);
            int wPx = canvas.Width - 2 * margin;
            int hPx = canvas.Height - 2 * margin;

            GrayImage cropped = ImageOps.Crop(nativeGray, bounds);
            GrayImage scaled = ImageOps.Resize(cropped, wPx, hPx);
            GrayImage padded = ImageOps.Pad(scaled, margin, 255);
            Mask ink = ImageOps.Threshold(padded, threshold);
            GrayImage levelled = LevelPaper(padded, threshold, margin);

            ProcessedSource src = new ProcessedSource();
            src.Gray = levelled;
            src.Ink = ink;
            src.Map = Regions.Label(ink);
            src.PxPerMm = pxPerMm;
            src.MarginPx = margin;
            src.Threshold = threshold;
            src.DesignWidthMm = wPx / pxPerMm;
            src.DesignHeightMm = hPx / pxPerMm;
            return src;
        }
    }
}
