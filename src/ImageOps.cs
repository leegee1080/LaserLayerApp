// ImageOps.cs - OWNER: agent A. Image loading and pixel-level greyscale operations.
// Performance: use LockBits + Marshal.Copy; never GetPixel/SetPixel in loops. 6000x6000 must take < 2 s.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Runtime.InteropServices;

namespace LaserLayer
{
    public static class ImageOps
    {
        private const string NotImage = "This file is not an image LaserLayer can read.";

        /// <summary>
        /// Load a JPG/PNG/BMP/GIF file as greyscale (file is read fully, not locked). Transparent pixels are
        /// composited over white. Throws InvalidDataException if the file cannot be decoded.
        /// </summary>
        public static GrayImage LoadGray(string path)
        {
            byte[] bytes = File.ReadAllBytes(path);
            try
            {
                using (MemoryStream ms = new MemoryStream(bytes))
                using (Bitmap bmp = new Bitmap(ms))
                {
                    return FromBitmap(bmp);
                }
            }
            catch (ArgumentException)
            {
                throw new InvalidDataException(NotImage);
            }
            catch (ExternalException)
            {
                throw new InvalidDataException(NotImage);
            }
            catch (OutOfMemoryException)
            {
                throw new InvalidDataException(NotImage);
            }
        }

        /// <summary>Same conversion as LoadGray, from an in-memory bitmap.</summary>
        public static GrayImage FromBitmap(Bitmap bmp)
        {
            if (bmp == null) throw new ArgumentNullException("bmp");
            int w = bmp.Width, h = bmp.Height;
            Bitmap argb = null;
            Bitmap src = bmp;
            try
            {
                if (bmp.PixelFormat != PixelFormat.Format32bppArgb)
                {
                    argb = new Bitmap(w, h, PixelFormat.Format32bppArgb);
                    using (Graphics g = Graphics.FromImage(argb))
                    using (ImageAttributes ia = new ImageAttributes())
                    {
                        g.CompositingMode = CompositingMode.SourceCopy;
                        g.InterpolationMode = InterpolationMode.NearestNeighbor;
                        g.PixelOffsetMode = PixelOffsetMode.Half;
                        ia.SetWrapMode(WrapMode.TileFlipXY);
                        g.DrawImage(bmp, new Rectangle(0, 0, w, h), 0, 0, w, h, GraphicsUnit.Pixel, ia);
                    }
                    src = argb;
                }
                BitmapData bd = src.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
                byte[] buf;
                int stride = bd.Stride;
                try
                {
                    buf = new byte[Math.Abs(stride) * h];
                    Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
                }
                finally
                {
                    src.UnlockBits(bd);
                }
                byte[] outPx = new byte[w * h];
                for (int y = 0; y < h; y++)
                {
                    int p = y * stride;
                    int o = y * w;
                    for (int x = 0; x < w; x++, p += 4)
                    {
                        int a = buf[p + 3];
                        // BGRA order. lum scaled by 1000: 299 R + 587 G + 114 B
                        int lum1000 = 299 * buf[p + 2] + 587 * buf[p + 1] + 114 * buf[p];
                        // v = lum * a/255 + 255 * (1 - a/255), rounded
                        long num = (long)lum1000 * a + 255000L * (255 - a);
                        int v = (int)((num + 127500L) / 255000L);
                        if (v > 255) v = 255;
                        outPx[o + x] = (byte)v;
                    }
                }
                return new GrayImage(w, h, outPx);
            }
            finally
            {
                if (argb != null) argb.Dispose();
            }
        }

        private static Bitmap Gray24(byte[] values, int w, int h)
        {
            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            BitmapData bd = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
            try
            {
                int stride = bd.Stride;
                byte[] row = new byte[Math.Abs(stride)];
                for (int y = 0; y < h; y++)
                {
                    int o = y * w;
                    int p = 0;
                    for (int x = 0; x < w; x++)
                    {
                        byte v = values[o + x];
                        row[p++] = v; row[p++] = v; row[p++] = v;
                    }
                    Marshal.Copy(row, 0, new IntPtr(bd.Scan0.ToInt64() + (long)y * stride), row.Length);
                }
            }
            finally
            {
                bmp.UnlockBits(bd);
            }
            return bmp;
        }

        /// <summary>New 24bppRgb bitmap with R=G=B=grey. Caller disposes.</summary>
        public static Bitmap ToBitmap(GrayImage img)
        {
            return Gray24(img.Pixels, img.Width, img.Height);
        }

        /// <summary>New 24bppRgb bitmap: true = black, false = white. Caller disposes.</summary>
        public static Bitmap MaskToBitmap(Mask m)
        {
            byte[] v = new byte[m.Bits.Length];
            for (int i = 0; i < v.Length; i++) v[i] = m.Bits[i] ? (byte)0 : (byte)255;
            return Gray24(v, m.Width, m.Height);
        }

        /// <summary>255 - v for every pixel (new image).</summary>
        public static GrayImage Invert(GrayImage img)
        {
            byte[] o = new byte[img.Pixels.Length];
            for (int i = 0; i < o.Length; i++) o[i] = (byte)(255 - img.Pixels[i]);
            return new GrayImage(img.Width, img.Height, o);
        }

        /// <summary>Otsu threshold: t in 1..255 with ink = pixel &lt; t. Uniform image: 128.</summary>
        public static int OtsuThreshold(GrayImage img)
        {
            long[] hist = new long[256];
            byte[] px = img.Pixels;
            for (int i = 0; i < px.Length; i++) hist[px[i]]++;
            long total = px.Length;
            double sumAll = 0;
            for (int i = 0; i < 256; i++) sumAll += (double)i * hist[i];
            double sumB = 0;
            long wB = 0;
            double best = -1;
            int bestT = -1, lastBestT = -1;
            for (int t = 0; t < 256; t++)
            {
                wB += hist[t];
                if (wB == 0) continue;
                long wF = total - wB;
                if (wF == 0) break;
                sumB += (double)t * hist[t];
                double mB = sumB / wB;
                double mF = (sumAll - sumB) / wF;
                double between = (double)wB * wF * (mB - mF) * (mB - mF);
                if (between > best * (1.0 + 1e-12))
                {
                    best = between;
                    bestT = t;
                    lastBestT = t;
                }
                else if (between >= best * (1.0 - 1e-12))
                {
                    lastBestT = t;   // still on the same plateau (e.g. an empty gap between two clean levels)
                }
            }
            if (bestT < 0) return 128;
            // middle of the plateau: a clean two-level image (30 / 220) gets ~126, not 31
            int mid = (bestT + lastBestT) / 2;
            return Math.Max(1, Math.Min(255, mid + 1));
        }

        /// <summary>New mask: true (ink) where pixel &lt; threshold.</summary>
        public static Mask Threshold(GrayImage img, int threshold)
        {
            bool[] b = new bool[img.Pixels.Length];
            byte[] px = img.Pixels;
            for (int i = 0; i < b.Length; i++) b[i] = px[i] < threshold;
            return new Mask(img.Width, img.Height, b);
        }

        /// <summary>Copy of rectangle r (must lie inside the image; throw ArgumentException otherwise).</summary>
        public static GrayImage Crop(GrayImage img, Rectangle r)
        {
            if (r.Width <= 0 || r.Height <= 0 || r.X < 0 || r.Y < 0 || r.Right > img.Width || r.Bottom > img.Height)
                throw new ArgumentException("Crop rectangle must lie inside the image.");
            byte[] o = new byte[r.Width * r.Height];
            for (int y = 0; y < r.Height; y++)
                Buffer.BlockCopy(img.Pixels, (r.Y + y) * img.Width + r.X, o, y * r.Width, r.Width);
            return new GrayImage(r.Width, r.Height, o);
        }

        /// <summary>Resample with GDI+ high-quality bicubic. Same size returns a clone.</summary>
        public static GrayImage Resize(GrayImage img, int width, int height)
        {
            if (width <= 0 || height <= 0) throw new ArgumentException("Size must be positive.");
            if (width == img.Width && height == img.Height) return img.Clone();
            using (Bitmap srcBmp = ToBitmap(img))
            using (Bitmap dst = new Bitmap(width, height, PixelFormat.Format24bppRgb))
            {
                using (Graphics g = Graphics.FromImage(dst))
                using (ImageAttributes ia = new ImageAttributes())
                {
                    g.CompositingMode = CompositingMode.SourceCopy;
                    g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                    g.PixelOffsetMode = PixelOffsetMode.HighQuality;
                    g.SmoothingMode = SmoothingMode.HighQuality;
                    ia.SetWrapMode(WrapMode.TileFlipXY);
                    g.DrawImage(srcBmp, new Rectangle(0, 0, width, height), 0, 0, img.Width, img.Height, GraphicsUnit.Pixel, ia);
                }
                BitmapData bd = dst.LockBits(new Rectangle(0, 0, width, height), ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                byte[] o = new byte[width * height];
                try
                {
                    int stride = bd.Stride;
                    byte[] row = new byte[Math.Abs(stride)];
                    for (int y = 0; y < height; y++)
                    {
                        Marshal.Copy(new IntPtr(bd.Scan0.ToInt64() + (long)y * stride), row, 0, row.Length);
                        int p = 0;
                        int oo = y * width;
                        for (int x = 0; x < width; x++, p += 3) o[oo + x] = row[p + 1];
                    }
                }
                finally
                {
                    dst.UnlockBits(bd);
                }
                return new GrayImage(width, height, o);
            }
        }

        /// <summary>New image with margin pixels of fill on every side.</summary>
        public static GrayImage Pad(GrayImage img, int margin, byte fill)
        {
            if (margin < 0) throw new ArgumentException("Margin must not be negative.");
            int w = img.Width + 2 * margin, h = img.Height + 2 * margin;
            GrayImage o = GrayImage.Filled(w, h, fill);
            for (int y = 0; y < img.Height; y++)
                Buffer.BlockCopy(img.Pixels, y * img.Width, o.Pixels, (y + margin) * w + margin, img.Width);
            return o;
        }

        /// <summary>New image where every pixel &gt;= whitePoint becomes 255; others unchanged.</summary>
        public static GrayImage WhiteClip(GrayImage img, int whitePoint)
        {
            byte[] o = new byte[img.Pixels.Length];
            for (int i = 0; i < o.Length; i++) o[i] = img.Pixels[i] >= whitePoint ? (byte)255 : img.Pixels[i];
            return new GrayImage(img.Width, img.Height, o);
        }
    }
}
