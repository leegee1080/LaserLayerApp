// MakeIcon.cs - generates assets\LaserLayer.ico (stacked wood layers). Not part of the app build.
//   csc /r:System.Drawing.dll assets\MakeIcon.cs && MakeIcon.exe assets\LaserLayer.ico
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;

internal static class MakeIcon
{
    private static void Main(string[] args)
    {
        int[] sizes = { 16, 24, 32, 48, 64, 256 };
        List<byte[]> images = new List<byte[]>();
        foreach (int s in sizes) images.Add(Render(s));

        using (FileStream fs = File.Create(args[0]))
        using (BinaryWriter w = new BinaryWriter(fs))
        {
            w.Write((short)0); w.Write((short)1); w.Write((short)sizes.Length);
            int offset = 6 + 16 * sizes.Length;
            for (int i = 0; i < sizes.Length; i++)
            {
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)(sizes[i] >= 256 ? 0 : sizes[i]));
                w.Write((byte)0); w.Write((byte)0);
                w.Write((short)1); w.Write((short)32);
                w.Write(images[i].Length); w.Write(offset);
                offset += images[i].Length;
            }
            foreach (byte[] img in images) w.Write(img);
        }
    }

    private static byte[] Render(int s)
    {
        using (Bitmap b = new Bitmap(s, s, PixelFormat.Format32bppArgb))
        using (Graphics g = Graphics.FromImage(b))
        {
            g.SmoothingMode = SmoothingMode.AntiAlias;
            g.Clear(Color.Transparent);
            float u = s / 32f;
            Layer(g, 3 * u, 7 * u, 24 * u, 22 * u, Color.FromArgb(0x5A, 0x3A, 0x22), u);
            Layer(g, 6 * u, 4.5f * u, 20 * u, 18 * u, Color.FromArgb(0xE3, 0xC7, 0x9A), u);
            Layer(g, 10 * u, 2 * u, 12 * u, 12 * u, Color.FromArgb(0x9A, 0x62, 0x36), u);
            // laser beam + spot
            using (Pen beam = new Pen(Color.FromArgb(230, 255, 40, 40), Math.Max(1f, 1.6f * u)))
                g.DrawLine(beam, 30 * u, 1 * u, 19 * u, 12 * u);
            using (SolidBrush spot = new SolidBrush(Color.FromArgb(255, 255, 230, 120)))
                g.FillEllipse(spot, 17 * u, 10 * u, 4 * u, 4 * u);
            using (MemoryStream ms = new MemoryStream())
            {
                if (s >= 256) { b.Save(ms, ImageFormat.Png); return ms.ToArray(); }
                WriteDib(b, ms);   // classic 32-bit DIB entry: readable by System.Drawing.Icon and every Windows version
                return ms.ToArray();
            }
        }
    }

    private static void WriteDib(Bitmap b, Stream ms)
    {
        int s = b.Width;
        int maskStride = ((s + 31) / 32) * 4;
        BinaryWriter w = new BinaryWriter(ms);
        w.Write(40); w.Write(s); w.Write(s * 2); w.Write((short)1); w.Write((short)32);
        w.Write(0); w.Write(s * s * 4 + maskStride * s); w.Write(0); w.Write(0); w.Write(0); w.Write(0);
        for (int y = s - 1; y >= 0; y--)
            for (int x = 0; x < s; x++)
            {
                Color c = b.GetPixel(x, y);
                w.Write(c.B); w.Write(c.G); w.Write(c.R); w.Write(c.A);
            }
        for (int y = s - 1; y >= 0; y--)
        {
            byte[] row = new byte[maskStride];
            for (int x = 0; x < s; x++) if (b.GetPixel(x, y).A == 0) row[x / 8] |= (byte)(0x80 >> (x % 8));
            w.Write(row);
        }
        w.Flush();
    }

    private static void Layer(Graphics g, float x, float y, float w, float h, Color c, float u)
    {
        float r = 4 * u;
        using (GraphicsPath p = new GraphicsPath())
        {
            p.AddArc(x, y, r, r, 180, 90);
            p.AddArc(x + w - r, y, r, r, 270, 90);
            p.AddArc(x + w - r, y + h - r, r, r, 0, 90);
            p.AddArc(x, y + h - r, r, r, 90, 90);
            p.CloseFigure();
            using (GraphicsPath shadow = (GraphicsPath)p.Clone())
            using (Matrix m = new Matrix())
            {
                m.Translate(0.8f * u, 0.8f * u);
                shadow.Transform(m);
                using (SolidBrush sb = new SolidBrush(Color.FromArgb(90, 0, 0, 0))) g.FillPath(sb, shadow);
            }
            using (SolidBrush br = new SolidBrush(c)) g.FillPath(br, p);
            using (Pen edge = new Pen(Color.FromArgb(160, 40, 25, 15), Math.Max(0.6f, 0.7f * u))) g.DrawPath(edge, p);
        }
    }
}
