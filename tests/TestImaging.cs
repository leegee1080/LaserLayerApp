// TestImaging.cs - OWNER: agent A. Tests for PngWriter and ImageOps.
using System;
using System.Drawing;
using System.Drawing.Imaging;
using System.IO;

namespace LaserLayer.Tests
{
    public static class ImagingTests
    {
        private static GrayImage MakeRandom(int w, int h, int seed)
        {
            Random rnd = new Random(seed);
            GrayImage g = new GrayImage(w, h);
            for (int i = 0; i < g.Pixels.Length; i++) g.Pixels[i] = (byte)rnd.Next(256);
            return g;
        }

        private static GrayImage MakeGradient(int w, int h)
        {
            GrayImage g = new GrayImage(w, h);
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                    g[x, y] = (byte)((x * 255) / Math.Max(1, w - 1));
            return g;
        }

        private static bool BitmapMatches(Bitmap bmp, GrayImage g)
        {
            if (bmp.Width != g.Width || bmp.Height != g.Height) return false;
            for (int y = 0; y < g.Height; y++)
                for (int x = 0; x < g.Width; x++)
                {
                    Color c = bmp.GetPixel(x, y);
                    if (c.R != g[x, y] || c.G != g[x, y] || c.B != g[x, y]) return false;
                }
            return true;
        }

        private static void RoundTrip(T t, GrayImage g, double dpi, string label)
        {
            byte[] png = PngWriter.EncodeGray8(g, dpi);
            using (Bitmap bmp = new Bitmap(new MemoryStream(png)))
            {
                t.Check(BitmapMatches(bmp, g), "PNG round trip pixels " + label);
                t.Near(dpi, bmp.HorizontalResolution, 0.5, "PNG HorizontalResolution " + label);
                t.Near(dpi, bmp.VerticalResolution, 0.5, "PNG VerticalResolution " + label);
            }
        }

        public static void Run(T t)
        {
            t.Section("Imaging");

            // ---- PNG writer ----
            GrayImage grad = MakeGradient(37, 23);
            GrayImage rnd = MakeRandom(37, 23, 12345);
            RoundTrip(t, grad, 254, "gradient 254");
            RoundTrip(t, rnd, 254, "random 254");
            RoundTrip(t, grad, 300, "gradient 300");
            RoundTrip(t, rnd, 300, "random 300");
            RoundTrip(t, GrayImage.Filled(1, 1, 77), 254, "1x1");
            RoundTrip(t, MakeRandom(200, 150, 7), 254.0, "200x150");

            byte[] sample = PngWriter.EncodeGray8(rnd, 254);
            t.Check(sample[0] == 0x89 && sample[1] == 0x50 && sample[2] == 0x4E && sample[3] == 0x47, "PNG signature");
            t.Equal(8, (int)sample[24], "PNG bit depth");
            t.Equal(0, (int)sample[25], "PNG colour type greyscale");
            using (Bitmap bmp = new Bitmap(new MemoryStream(sample)))
                t.Check(bmp.PixelFormat == PixelFormat.Format8bppIndexed || bmp.PixelFormat == PixelFormat.Format24bppRgb || bmp.PixelFormat == PixelFormat.Format32bppArgb || bmp.PixelFormat == PixelFormat.Format32bppRgb, "PNG decodes to an opaque format");

            string pngFile = Path.Combine(t.OutDir, "imaging_roundtrip.png");
            PngWriter.WriteGray8(pngFile, rnd, 300);
            GrayImage reload = ImageOps.LoadGray(pngFile);
            t.Equal(37, reload.Width, "reloaded width");
            t.Equal(23, reload.Height, "reloaded height");
            bool same = true;
            for (int i = 0; i < rnd.Pixels.Length; i++) if (rnd.Pixels[i] != reload.Pixels[i]) { same = false; break; }
            t.Check(same, "file round trip pixels via LoadGray");
            using (Bitmap bmp = new Bitmap(new MemoryStream(File.ReadAllBytes(pngFile))))
                t.Near(300, bmp.HorizontalResolution, 0.5, "file DPI 300");
            // overwrite works
            PngWriter.WriteGray8(pngFile, grad, 254);
            t.Equal(37, ImageOps.LoadGray(pngFile).Width, "overwrite ok");

            // ---- LoadGray with alpha ----
            string alphaFile = Path.Combine(t.OutDir, "imaging_alpha.png");
            using (Bitmap a = new Bitmap(30, 10, PixelFormat.Format32bppArgb))
            {
                for (int y = 0; y < 10; y++)
                    for (int x = 0; x < 30; x++)
                    {
                        if (x < 10) a.SetPixel(x, y, Color.FromArgb(0, 0, 0, 0));         // fully transparent
                        else if (x < 20) a.SetPixel(x, y, Color.FromArgb(128, 0, 0, 0));  // ~50% black
                        else a.SetPixel(x, y, Color.FromArgb(255, 0, 0, 0));              // opaque black
                    }
                a.Save(alphaFile, ImageFormat.Png);
            }
            GrayImage ag = ImageOps.LoadGray(alphaFile);
            t.Equal(255, (int)ag[3, 3], "transparent -> 255");
            t.Near(127, ag[15, 5], 1.5, "50% black -> ~128");
            t.Equal(0, (int)ag[25, 5], "opaque black -> 0");

            // ---- LoadGray on the sample ----
            if (t.SamplePath != null)
            {
                GrayImage s = null;
                t.Timed("LoadGray sample", 2000, delegate { s = ImageOps.LoadGray(t.SamplePath); });
                t.Equal(888, s.Width, "sample width");
                t.Equal(922, s.Height, "sample height");
                bool unlocked = false;
                try
                {
                    using (FileStream fs = File.Open(t.SamplePath, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
                        unlocked = true;
                }
                catch (IOException) { unlocked = false; }
                catch (UnauthorizedAccessException)
                {
                    // read-only file: fall back to a read open with no sharing
                    try { using (FileStream fs = File.Open(t.SamplePath, FileMode.Open, FileAccess.Read, FileShare.None)) unlocked = true; }
                    catch (IOException) { unlocked = false; }
                }
                t.Check(unlocked, "sample file not locked after LoadGray");
            }
            else
            {
                t.Check(true, "sample not provided (skipped)");
            }

            // ---- LoadGray invalid ----
            string bad = Path.Combine(t.OutDir, "imaging_notimage.png");
            File.WriteAllText(bad, "this is just some text, not a PNG");
            bool threw = false;
            try { ImageOps.LoadGray(bad); }
            catch (InvalidDataException ex) { threw = ex.Message.Length > 0; }
            t.Check(threw, "LoadGray text file throws InvalidDataException");

            // ---- Otsu / Threshold ----
            GrayImage two = new GrayImage(20, 20);
            for (int i = 0; i < two.Pixels.Length; i++) two.Pixels[i] = (i % 3 == 0) ? (byte)30 : (byte)220;
            int ot = ImageOps.OtsuThreshold(two);
            t.Check(ot > 30 && ot <= 220, "Otsu between 30 and 220 (got " + ot + ")");
            Mask tm = ImageOps.Threshold(two, ot);
            t.Check(tm.Bits[0] && !tm.Bits[1] && !tm.Bits[2], "Otsu threshold separates levels");
            t.Equal(128, ImageOps.OtsuThreshold(GrayImage.Filled(10, 10, 200)), "Otsu uniform -> 128");
            t.Equal(128, ImageOps.OtsuThreshold(GrayImage.Filled(10, 10, 0)), "Otsu uniform black -> 128");

            GrayImage pol = new GrayImage(3, 1, new byte[] { 99, 100, 101 });
            Mask pm = ImageOps.Threshold(pol, 100);
            t.Check(pm[0, 0] && !pm[1, 0] && !pm[2, 0], "Threshold polarity: pixel < t is ink");

            // ---- Crop ----
            GrayImage cs = new GrayImage(6, 5);
            for (int y = 0; y < 5; y++) for (int x = 0; x < 6; x++) cs[x, y] = (byte)(y * 10 + x);
            GrayImage cc = ImageOps.Crop(cs, new Rectangle(2, 1, 3, 2));
            t.Equal(3, cc.Width, "crop width");
            t.Equal(2, cc.Height, "crop height");
            t.Equal(12, (int)cc[0, 0], "crop (0,0)");
            t.Equal(24, (int)cc[2, 1], "crop (2,1)");
            bool cropThrew = false;
            try { ImageOps.Crop(cs, new Rectangle(4, 0, 3, 2)); } catch (ArgumentException) { cropThrew = true; }
            t.Check(cropThrew, "crop outside throws ArgumentException");
            cropThrew = false;
            try { ImageOps.Crop(cs, new Rectangle(-1, 0, 2, 2)); } catch (ArgumentException) { cropThrew = true; }
            t.Check(cropThrew, "crop negative origin throws");
            t.Equal(45, (int)ImageOps.Crop(cs, new Rectangle(0, 0, 6, 5))[5, 4], "crop full image");

            // ---- Pad ----
            GrayImage pd = ImageOps.Pad(GrayImage.Filled(2, 2, 10), 3, 255);
            t.Equal(8, pd.Width, "pad width");
            t.Equal(8, pd.Height, "pad height");
            t.Equal(255, (int)pd[0, 0], "pad corner");
            t.Equal(255, (int)pd[2, 3], "pad edge");
            t.Equal(10, (int)pd[3, 3], "pad content tl");
            t.Equal(10, (int)pd[4, 4], "pad content br");
            t.Equal(255, (int)pd[5, 5], "pad after content");
            t.Equal(2, ImageOps.Pad(GrayImage.Filled(2, 2, 10), 0, 255).Width, "pad 0");

            // ---- Invert ----
            GrayImage inv = ImageOps.Invert(new GrayImage(3, 1, new byte[] { 0, 100, 255 }));
            t.Check(inv[0, 0] == 255 && inv[1, 0] == 155 && inv[2, 0] == 0, "Invert values");

            // ---- WhiteClip ----
            GrayImage wc = ImageOps.WhiteClip(new GrayImage(4, 1, new byte[] { 0, 239, 240, 250 }), 240);
            t.Check(wc[0, 0] == 0 && wc[1, 0] == 239 && wc[2, 0] == 255 && wc[3, 0] == 255, "WhiteClip values");

            // ---- ToBitmap / MaskToBitmap ----
            GrayImage tb = new GrayImage(3, 2, new byte[] { 0, 50, 100, 150, 200, 255 });
            using (Bitmap b = ImageOps.ToBitmap(tb))
            {
                t.Check(b.PixelFormat == PixelFormat.Format24bppRgb, "ToBitmap is 24bppRgb");
                t.Check(BitmapMatches(b, tb), "ToBitmap values");
            }
            GrayImage wide = MakeRandom(37, 5, 3);   // padded stride
            using (Bitmap b = ImageOps.ToBitmap(wide))
                t.Check(BitmapMatches(b, wide), "ToBitmap odd width");
            Mask mk = new Mask(3, 1, new bool[] { true, false, true });
            using (Bitmap b = ImageOps.MaskToBitmap(mk))
            {
                t.Check(b.PixelFormat == PixelFormat.Format24bppRgb, "MaskToBitmap is 24bppRgb");
                t.Check(b.GetPixel(0, 0).R == 0 && b.GetPixel(1, 0).R == 255 && b.GetPixel(2, 0).B == 0, "MaskToBitmap values");
            }
            using (Bitmap b = ImageOps.ToBitmap(wide))
            {
                GrayImage back = ImageOps.FromBitmap(b);
                bool eq = true;
                for (int i = 0; i < back.Pixels.Length; i++) if (back.Pixels[i] != wide.Pixels[i]) { eq = false; break; }
                t.Check(eq, "FromBitmap(ToBitmap) identity");
            }

            // ---- Resize ----
            GrayImage rs = ImageOps.Resize(rnd, 37, 23);
            t.Check(rs != rnd && rs.Width == 37 && rs.Height == 23, "Resize same size clones");
            GrayImage white = ImageOps.Resize(GrayImage.Filled(100, 80, 255), 37, 41);
            t.Equal(37, white.Width, "resize w");
            t.Equal(41, white.Height, "resize h");
            bool allWhite = true;
            for (int i = 0; i < white.Pixels.Length; i++) if (white.Pixels[i] != 255) { allWhite = false; break; }
            t.Check(allWhite, "all white stays exactly 255 (down)");
            GrayImage whiteUp = ImageOps.Resize(GrayImage.Filled(10, 8, 255), 53, 47);
            allWhite = true;
            for (int i = 0; i < whiteUp.Pixels.Length; i++) if (whiteUp.Pixels[i] != 255) { allWhite = false; break; }
            t.Check(allWhite, "all white stays exactly 255 (up)");

            GrayImage sq = GrayImage.Filled(200, 200, 255);
            for (int y = 50; y < 150; y++) for (int x = 50; x < 150; x++) sq[x, y] = 0;
            GrayImage sqr = ImageOps.Resize(sq, 100, 100);
            bool interior = true;
            for (int y = 30; y < 70; y++) for (int x = 30; x < 70; x++) if (sqr[x, y] != 0) interior = false;
            t.Check(interior, "black square interior stays exactly 0 (down)");
            t.Equal(255, (int)sqr[2, 2], "white corner stays 255 after resize");
            GrayImage squ = ImageOps.Resize(sq, 400, 400);
            interior = true;
            for (int y = 110; y < 290; y++) for (int x = 110; x < 290; x++) if (squ[x, y] != 0) interior = false;
            t.Check(interior, "black square interior stays exactly 0 (up)");
            t.Equal(255, (int)squ[3, 3], "white corner stays 255 after upscale");

            // all-black image: border must not lighten
            GrayImage blk = ImageOps.Resize(GrayImage.Filled(60, 60, 0), 25, 25);
            bool allBlack = true;
            for (int i = 0; i < blk.Pixels.Length; i++) if (blk.Pixels[i] != 0) { allBlack = false; break; }
            t.Check(allBlack, "all black stays 0 including edges");

            // ---- Timing ----
            GrayImage big = GrayImage.Filled(4000, 4000, 255);
            for (int y = 1000; y < 3000; y++) for (int x = 1000; x < 3000; x++) big[x, y] = 0;
            GrayImage bigOut = null;
            t.Timed("Resize 4000x4000 -> 2000x2000", 2000, delegate { bigOut = ImageOps.Resize(big, 2000, 2000); });
            t.Equal(2000, bigOut.Width, "big resize width");
            t.Equal(0, (int)bigOut[1000, 1000], "big resize centre black");
            t.Equal(255, (int)bigOut[10, 10], "big resize corner white");
        }
    }
}
