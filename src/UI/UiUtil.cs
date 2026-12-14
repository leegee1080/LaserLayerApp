// UiUtil.cs - OWNER: agent D (UI). DPI helper and the small legend swatch control.
using System;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Windows.Forms;

namespace LaserLayer
{
    internal static class UiUtil
    {
        private static float scale = 1f;
        private static float fontScale = 1f;

        static UiUtil()
        {
            try
            {
                using (Graphics g = Graphics.FromHwnd(IntPtr.Zero)) scale = g.DpiX / 96f;
            }
            catch (Exception) { scale = 1f; }
            if (scale < 1f) scale = 1f;
            // Test hook: LASERLAYER_UISCALE=1.5 simulates 150% Windows display scaling on a 100% screen.
            float forced;
            string env = Environment.GetEnvironmentVariable("LASERLAYER_UISCALE");
            if (!string.IsNullOrEmpty(env) && float.TryParse(env, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out forced) && forced >= 1f && forced <= 3f)
            {
                fontScale = forced / scale;
                scale = forced;
            }
        }

        /// <summary>The dialog font (Segoe UI 9 at the system DPI), enlarged only by the test scale hook.</summary>
        public static Font UiFont()
        {
            Font f = SystemFonts.MessageBoxFont;
            if (Math.Abs(fontScale - 1f) < 0.001f) return f;
            return new Font(f.FontFamily, f.Size * fontScale, f.Style);
        }

        /// <summary>Scale a pixel size designed for 96 DPI.</summary>
        public static int S(int v)
        {
            return (int)Math.Round(v * scale);
        }

        public static Color TextColorOn(Color back)
        {
            double lum = 0.299 * back.R + 0.587 * back.G + 0.114 * back.B;
            return lum > 140 ? Color.Black : Color.White;
        }
    }

    internal enum SwatchMode { Solid = 0, Hole = 1, Hatch = 2, Selected = 3, CutLine = 4 }

    /// <summary>Small colour square for the legend.</summary>
    internal sealed class Swatch : Control
    {
        private Color color = Color.Gray;
        private SwatchMode mode = SwatchMode.Solid;

        public Swatch()
        {
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
            Size = new Size(UiUtil.S(18), UiUtil.S(18));
            Margin = new Padding(UiUtil.S(3));
        }

        public Color SwatchColor { get { return color; } set { color = value; Invalidate(); } }
        public SwatchMode Mode { get { return mode; } set { mode = value; Invalidate(); } }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            Rectangle r = new Rectangle(0, 0, Width - 1, Height - 1);
            if (mode == SwatchMode.Solid)
            {
                using (Brush b = new SolidBrush(color)) g.FillRectangle(b, r);
            }
            else if (mode == SwatchMode.Hole)
            {
                using (Brush b = new HatchBrush(HatchStyle.LargeCheckerBoard, color, Color.White)) g.FillRectangle(b, r);
            }
            else if (mode == SwatchMode.Hatch)
            {
                using (Brush b = new HatchBrush(HatchStyle.WideUpwardDiagonal, color, Color.White)) g.FillRectangle(b, r);
            }
            else if (mode == SwatchMode.CutLine)
            {
                g.FillRectangle(Brushes.White, r);
                float w = Math.Max(2, UiUtil.S(2));
                using (Pen white = new Pen(Color.White, w))
                using (Pen black = new Pen(color, w))
                {
                    black.DashPattern = new float[] { 3f, 3f };
                    float y = Height / 2f;
                    g.DrawLine(white, 2, y, Width - 3, y);
                    g.DrawLine(black, 2, y, Width - 3, y);
                }
            }
            else
            {
                using (Brush b = new SolidBrush(color)) g.FillRectangle(b, r);
            }
            g.DrawRectangle(Pens.DimGray, r);
        }
    }
}
