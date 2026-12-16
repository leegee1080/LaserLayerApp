// ImageCanvas.cs - OWNER: agent D (UI). Zoom / pan / click / lasso image viewer.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.Windows.Forms;

namespace LaserLayer
{
    public class CanvasMouseEventArgs : EventArgs
    {
        public int X;
        public int Y;
        public bool Shift;
        public bool Ctrl;
        /// <summary>Mouse position in the canvas' client coordinates.</summary>
        public Point Client;

        public CanvasMouseEventArgs(int x, int y, bool shift, bool ctrl)
        {
            X = x; Y = y; Shift = shift; Ctrl = ctrl;
        }
    }

    public class CanvasLassoEventArgs : EventArgs
    {
        public List<PointF> Polygon;
        public bool Shift;

        public CanvasLassoEventArgs(List<PointF> polygon, bool shift)
        {
            Polygon = polygon; Shift = shift;
        }
    }

    /// <summary>Shows a bitmap with wheel zoom, right-drag pan, double-click fit, and optional click / lasso.</summary>
    public class ImageCanvas : Control
    {
        private const float MaxZoom = 32f;

        private Bitmap image;
        private int imgW;
        private int imgH;
        private float zoom = 1f;
        private float offX;
        private float offY;
        private bool fitted = true;

        private bool pressed;
        private bool lassoing;
        private bool panning;
        private Point downPt;
        private Point lastPt;
        private List<PointF> lasso;
        private bool interactive;
        private string emptyText = "";

        public event EventHandler<CanvasMouseEventArgs> PixelClicked;
        public event EventHandler<CanvasLassoEventArgs> LassoCompleted;
        public event EventHandler<CanvasMouseEventArgs> PixelHover;
        /// <summary>Right button released without dragging (a right-drag still pans).</summary>
        public event EventHandler<CanvasMouseEventArgs> PixelRightClicked;
        /// <summary>Raised at the end of painting, in screen space (for overlays such as the sheet grid).</summary>
        public event PaintEventHandler PaintOverlay;
        private Point rightDown;
        private bool rightMoved;
        private Color antColor = Color.Black;

        // marching ants (cut lines)
        private List<PointF[]> antPaths;
        private RectangleF[] antBounds;
        private GraphicsPath antGp;
        private bool antValid;
        private float antZoom, antOffX, antOffY;
        private float antPhase;
        private readonly System.Windows.Forms.Timer antTimer = new System.Windows.Forms.Timer();

        public ImageCanvas()
        {
            antTimer.Interval = 100;
            antTimer.Tick += delegate
            {
                antPhase += 0.5f;
                if (antPhase >= 6f) antPhase -= 6f;
                Invalidate();
            };
            SetStyle(ControlStyles.OptimizedDoubleBuffer | ControlStyles.AllPaintingInWmPaint |
                     ControlStyles.UserPaint | ControlStyles.ResizeRedraw | ControlStyles.Selectable, true);
            BackColor = SystemColors.ControlDark;
            TabStop = false;
        }

        /// <summary>Does not dispose the previous image. Same size keeps the zoom, otherwise fit.</summary>
        public Bitmap Image
        {
            get { return image; }
            set
            {
                bool sameSize = value != null && image != null && value.Width == imgW && value.Height == imgH;
                image = value;
                if (value == null) { imgW = 0; imgH = 0; UpdateAntTimer(); Invalidate(); return; }
                imgW = value.Width;
                imgH = value.Height;
                UpdateAntTimer();
                if (!sameSize) FitToWindow();
                else Invalidate();
            }
        }

        /// <summary>Colour of the dashes of the marching ants (the cut-line colour). Default black.</summary>
        public Color AntColor
        {
            get { return antColor; }
            set { if (antColor != value) { antColor = value; Invalidate(); } }
        }

        /// <summary>Image pixel position (pixel corners) to client coordinates.</summary>
        public PointF ImageToClient(PointF p)
        {
            return new PointF(p.X * zoom + offX, p.Y * zoom + offY);
        }

        public bool Interactive { get { return interactive; } set { interactive = value; } }

        public string EmptyText { get { return emptyText; } set { emptyText = value ?? ""; Invalidate(); } }

        public float Zoom { get { return zoom; } }

        /// <summary>Closed outlines in image-pixel coordinates (pixel corners), drawn as marching ants.
        /// null or empty = none.</summary>
        public List<PointF[]> AntPaths
        {
            get { return antPaths; }
            set
            {
                if (object.ReferenceEquals(value, antPaths)) return;
                antPaths = value;
                antBounds = null;
                if (value != null && value.Count > 0)
                {
                    antBounds = new RectangleF[value.Count];
                    for (int i = 0; i < value.Count; i++)
                    {
                        PointF[] pts = value[i];
                        if (pts == null || pts.Length == 0) { antBounds[i] = RectangleF.Empty; continue; }
                        float x0 = pts[0].X, x1 = x0, y0 = pts[0].Y, y1 = y0;
                        for (int k = 1; k < pts.Length; k++)
                        {
                            if (pts[k].X < x0) x0 = pts[k].X; else if (pts[k].X > x1) x1 = pts[k].X;
                            if (pts[k].Y < y0) y0 = pts[k].Y; else if (pts[k].Y > y1) y1 = pts[k].Y;
                        }
                        antBounds[i] = new RectangleF(x0, y0, x1 - x0, y1 - y0);
                    }
                }
                antValid = false;
                UpdateAntTimer();
                Invalidate();
            }
        }

        private bool HasAnts { get { return antPaths != null && antPaths.Count > 0; } }

        private void UpdateAntTimer()
        {
            bool run = HasAnts && image != null && Visible && IsHandleCreated && !IsDisposed;
            if (run && !antTimer.Enabled) antTimer.Start();
            else if (!run && antTimer.Enabled) antTimer.Stop();
        }

        protected override void OnVisibleChanged(EventArgs e)
        {
            base.OnVisibleChanged(e);
            UpdateAntTimer();
        }

        protected override void OnHandleCreated(EventArgs e)
        {
            base.OnHandleCreated(e);
            UpdateAntTimer();
        }

        protected override void OnHandleDestroyed(EventArgs e)
        {
            antTimer.Stop();
            base.OnHandleDestroyed(e);
        }

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                antTimer.Stop();
                antTimer.Dispose();
                if (antGp != null) { antGp.Dispose(); antGp = null; }
            }
            base.Dispose(disposing);
        }

        private void DrawAnts(Graphics g)
        {
            if (!HasAnts) return;
            if (!antValid || antGp == null || antZoom != zoom || antOffX != offX || antOffY != offY)
            {
                if (antGp != null) antGp.Dispose();
                antGp = new GraphicsPath();
                RectangleF view = new RectangleF(-4, -4, ClientSize.Width + 8, ClientSize.Height + 8);
                for (int i = 0; i < antPaths.Count; i++)
                {
                    PointF[] pts = antPaths[i];
                    if (pts == null || pts.Length < 2) continue;
                    RectangleF b = antBounds[i];
                    RectangleF sb = new RectangleF(b.X * zoom + offX, b.Y * zoom + offY, b.Width * zoom, b.Height * zoom);
                    if (!sb.IntersectsWith(view)) continue;
                    PointF[] sp = new PointF[pts.Length];
                    for (int k = 0; k < sp.Length; k++) sp[k] = new PointF(pts[k].X * zoom + offX, pts[k].Y * zoom + offY);
                    antGp.StartFigure();
                    antGp.AddPolygon(sp);
                }
                antValid = true;
                antZoom = zoom; antOffX = offX; antOffY = offY;
            }
            if (antGp.PointCount < 2) return;
            float w = UiUtil.S(2);
            using (Pen white = new Pen(Color.White, w))
            using (Pen black = new Pen(antColor, w))
            {
                white.LineJoin = LineJoin.Miter;
                black.LineJoin = LineJoin.Miter;
                black.DashPattern = new float[] { 3f, 3f };
                black.DashOffset = antPhase;
                g.SmoothingMode = SmoothingMode.None;
                try
                {
                    g.DrawPath(white, antGp);
                    g.DrawPath(black, antGp);
                }
                catch (OutOfMemoryException) { }
                catch (ArgumentException) { }
            catch (ObjectDisposedException) { }
            }
        }

        private float FitZoom()
        {
            if (imgW <= 0 || imgH <= 0) return 1f;
            float pad = UiUtil.S(6);
            float zx = (ClientSize.Width - 2 * pad) / imgW;
            float zy = (ClientSize.Height - 2 * pad) / imgH;
            float z = Math.Min(zx, zy);
            if (z <= 0.0001f) z = 0.0001f;
            return z;
        }

        public void FitToWindow()
        {
            if (imgW <= 0) { Invalidate(); return; }
            zoom = Math.Min(FitZoom(), MaxZoom);
            offX = (ClientSize.Width - imgW * zoom) / 2f;
            offY = (ClientSize.Height - imgH * zoom) / 2f;
            fitted = true;
            Invalidate();
        }

        protected override void OnResize(EventArgs e)
        {
            base.OnResize(e);
            if (fitted && imgW > 0) FitToWindow();
        }

        private PointF ToImage(Point p)
        {
            return new PointF((p.X - offX) / zoom, (p.Y - offY) / zoom);
        }

        private PointF ToScreen(PointF p)
        {
            return new PointF(p.X * zoom + offX, p.Y * zoom + offY);
        }

        protected override void OnPaint(PaintEventArgs e)
        {
            Graphics g = e.Graphics;
            g.Clear(BackColor);
            if (image == null)
            {
                if (emptyText.Length > 0)
                {
                    TextRenderer.DrawText(g, emptyText, Font, ClientRectangle, SystemColors.ControlLightLight,
                        TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter | TextFormatFlags.WordBreak);
                }
                return;
            }
            g.InterpolationMode = zoom >= 1f ? InterpolationMode.NearestNeighbor : InterpolationMode.HighQualityBilinear;
            g.PixelOffsetMode = PixelOffsetMode.Half;
            try
            {
                RectangleF dest = new RectangleF(offX, offY, imgW * zoom, imgH * zoom);
                g.DrawImage(image, dest, new RectangleF(0, 0, imgW, imgH), GraphicsUnit.Pixel);
            }
            catch (ArgumentException) { }
            catch (InvalidOperationException) { }
            g.PixelOffsetMode = PixelOffsetMode.Default;
            DrawAnts(g);
            if (lassoing && lasso != null && lasso.Count > 1)
            {
                PointF[] pts = new PointF[lasso.Count];
                for (int i = 0; i < pts.Length; i++) pts[i] = ToScreen(lasso[i]);
                g.SmoothingMode = SmoothingMode.AntiAlias;
                using (Pen dark = new Pen(Color.Black, 2f))
                using (Pen light = new Pen(Color.White, 1f))
                {
                    light.DashStyle = DashStyle.Dash;
                    g.DrawLines(dark, pts);
                    g.DrawLine(dark, pts[pts.Length - 1], pts[0]);
                    g.DrawLines(light, pts);
                    g.DrawLine(light, pts[pts.Length - 1], pts[0]);
                }
                g.SmoothingMode = SmoothingMode.Default;
            }
            if (PaintOverlay != null) PaintOverlay(this, e);
        }

        protected override void OnMouseDown(MouseEventArgs e)
        {
            base.OnMouseDown(e);
            Focus();
            if (image == null) return;
            lastPt = e.Location;
            if (e.Button == MouseButtons.Left)
            {
                if (interactive)
                {
                    pressed = true;
                    lassoing = false;
                    downPt = e.Location;
                    Capture = true;
                }
                else
                {
                    panning = true;
                    Capture = true;
                }
            }
            else if (e.Button == MouseButtons.Right || e.Button == MouseButtons.Middle)
            {
                rightDown = e.Location;
                rightMoved = false;
                panning = true;
                Capture = true;
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            base.OnMouseMove(e);
            if (image == null) return;
            if (panning)
            {
                if (Math.Abs(e.X - rightDown.X) > 4 || Math.Abs(e.Y - rightDown.Y) > 4) rightMoved = true;
                offX += e.X - lastPt.X;
                offY += e.Y - lastPt.Y;
                fitted = false;
                lastPt = e.Location;
                Invalidate();
                return;
            }
            if (pressed)
            {
                if (!lassoing)
                {
                    int dx = e.X - downPt.X, dy = e.Y - downPt.Y;
                    if (dx * dx + dy * dy > 16)
                    {
                        lassoing = true;
                        lasso = new List<PointF>();
                        lasso.Add(ToImage(downPt));
                    }
                }
                if (lassoing)
                {
                    int dx2 = e.X - lastPt.X, dy2 = e.Y - lastPt.Y;
                    if (dx2 * dx2 + dy2 * dy2 >= 4)
                    {
                        lasso.Add(ToImage(e.Location));
                        lastPt = e.Location;
                        Invalidate();
                    }
                }
                return;
            }
            if (PixelHover != null)
            {
                PointF p = ToImage(e.Location);
                int x = (int)Math.Floor(p.X), y = (int)Math.Floor(p.Y);
                if (x >= 0 && y >= 0 && x < imgW && y < imgH)
                    PixelHover(this, new CanvasMouseEventArgs(x, y, (ModifierKeys & Keys.Shift) != 0, (ModifierKeys & Keys.Control) != 0));
            }
        }

        protected override void OnMouseUp(MouseEventArgs e)
        {
            base.OnMouseUp(e);
            if (panning && e.Button != MouseButtons.Left || (panning && !interactive))
            {
                panning = false;
                Capture = false;
                if (e.Button == MouseButtons.Right && !rightMoved && PixelRightClicked != null)
                {
                    PointF rp = ToImage(e.Location);
                    int rx = (int)Math.Floor(rp.X), ry = (int)Math.Floor(rp.Y);
                    if (rx >= 0 && ry >= 0 && rx < imgW && ry < imgH)
                    {
                        CanvasMouseEventArgs ra = new CanvasMouseEventArgs(rx, ry, false, false);
                        ra.Client = e.Location;
                        PixelRightClicked(this, ra);
                    }
                }
                return;
            }
            if (pressed && e.Button == MouseButtons.Left)
            {
                bool wasLasso = lassoing;
                pressed = false;
                lassoing = false;
                Capture = false;
                List<PointF> poly = lasso;
                lasso = null;
                Invalidate();
                bool shift = (ModifierKeys & Keys.Shift) != 0;
                if (wasLasso && poly != null && poly.Count >= 3)
                {
                    if (LassoCompleted != null) LassoCompleted(this, new CanvasLassoEventArgs(poly, shift));
                }
                else if (!wasLasso)
                {
                    PointF p = ToImage(e.Location);
                    int x = (int)Math.Floor(p.X), y = (int)Math.Floor(p.Y);
                    if (x >= 0 && y >= 0 && x < imgW && y < imgH && PixelClicked != null)
                        PixelClicked(this, new CanvasMouseEventArgs(x, y, shift, (ModifierKeys & Keys.Control) != 0));
                }
            }
        }

        protected override void OnMouseDoubleClick(MouseEventArgs e)
        {
            base.OnMouseDoubleClick(e);
            if (e.Button == MouseButtons.Left) FitToWindow();
        }

        protected override void OnMouseWheel(MouseEventArgs e)
        {
            base.OnMouseWheel(e);
            if (image == null || e.Delta == 0) return;
            float factor = e.Delta > 0 ? 1.25f : 0.8f;
            float fit = FitZoom();
            float minZ = Math.Min(fit / 2f, MaxZoom);
            float nz = Math.Max(minZ, Math.Min(MaxZoom, zoom * factor));
            if (Math.Abs(nz - zoom) < 1e-6f) return;
            PointF ip = ToImage(e.Location);
            zoom = nz;
            offX = e.X - ip.X * zoom;
            offY = e.Y - ip.Y * zoom;
            fitted = false;
            Invalidate();
        }

        protected override void OnMouseCaptureChanged(EventArgs e)
        {
            base.OnMouseCaptureChanged(e);
            if (!Capture && (pressed || panning))
            {
                pressed = false; panning = false; lassoing = false; lasso = null;
                Invalidate();
            }
        }
    }
}
