// Morphology.cs - OWNER: agent B. Distance-based mask operations and polygon helpers.
using System;
using System.Collections.Generic;
using System.Drawing;

namespace LaserLayer
{
    public static class Morphology
    {
        private const double Big = 1e20;

        /// <summary>
        /// Exact squared Euclidean distance (pixels^2) from every pixel to the nearest true pixel of m
        /// (Felzenszwalb-Huttenlocher 1-D lower-envelope transform, rows then columns). 0 on true pixels.
        /// If m has no true pixel, every value is float.PositiveInfinity. 4000x4000 must take &lt; 2 s.
        /// </summary>
        public static float[] SquaredDistanceToSet(Mask m)
        {
            int w = m.Width, h = m.Height;
            float[] result = new float[w * h];
            bool[] bits = m.Bits;
            bool any = false;
            for (int i = 0; i < bits.Length; i++) if (bits[i]) { any = true; break; }
            if (!any)
            {
                for (int i = 0; i < result.Length; i++) result[i] = float.PositiveInfinity;
                return result;
            }

            int mx = Math.Max(w, h);
            double[] f = new double[mx];
            double[] d = new double[mx];
            double[] z = new double[mx + 1];
            int[] v = new int[mx];
            double[] tmp = new double[w * h];

            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++) f[x] = bits[row + x] ? 0.0 : Big;
                Transform1D(f, d, v, z, w);
                for (int x = 0; x < w; x++) tmp[row + x] = d[x];
            }
            for (int x = 0; x < w; x++)
            {
                for (int y = 0; y < h; y++) f[y] = tmp[y * w + x];
                Transform1D(f, d, v, z, h);
                for (int y = 0; y < h; y++)
                {
                    double val = d[y];
                    result[y * w + x] = val >= 1e19 ? float.PositiveInfinity : (float)val;
                }
            }
            return result;
        }

        private static void Transform1D(double[] f, double[] d, int[] v, double[] z, int n)
        {
            int k = 0;
            v[0] = 0;
            z[0] = double.NegativeInfinity;
            z[1] = double.PositiveInfinity;
            for (int q = 1; q < n; q++)
            {
                int p = v[k];
                double s = ((f[q] + (double)q * q) - (f[p] + (double)p * p)) / (2.0 * q - 2.0 * p);
                while (s <= z[k])
                {
                    k--;
                    p = v[k];
                    s = ((f[q] + (double)q * q) - (f[p] + (double)p * p)) / (2.0 * q - 2.0 * p);
                }
                k++;
                v[k] = q;
                z[k] = s;
                z[k + 1] = double.PositiveInfinity;
            }
            k = 0;
            for (int q = 0; q < n; q++)
            {
                while (z[k + 1] < q) k++;
                double dq = q - v[k];
                d[q] = dq * dq + f[v[k]];
            }
        }

        /// <summary>Pixel is true if its Euclidean distance to a true pixel of m is &lt;= radiusPx.
        /// radiusPx &lt;= 0 returns a clone.</summary>
        public static Mask Dilate(Mask m, double radiusPx)
        {
            if (!(radiusPx > 0)) return m.Clone();
            float[] d2 = SquaredDistanceToSet(m);
            double r2 = radiusPx * radiusPx;
            bool[] bits = new bool[d2.Length];
            for (int i = 0; i < bits.Length; i++) bits[i] = d2[i] <= r2;
            return new Mask(m.Width, m.Height, bits);
        }

        /// <summary>Pixel stays true only if its distance to every false pixel is &gt; radiusPx (pixels outside the
        /// image count as false). radiusPx &lt;= 0 returns a clone.</summary>
        public static Mask Erode(Mask m, double radiusPx)
        {
            if (!(radiusPx > 0)) return m.Clone();
            int w = m.Width, h = m.Height;
            bool[] inv = new bool[m.Bits.Length];
            for (int i = 0; i < inv.Length; i++) inv[i] = !m.Bits[i];
            float[] d2 = SquaredDistanceToSet(new Mask(w, h, inv));
            double r2 = radiusPx * radiusPx;
            bool[] bits = new bool[inv.Length];
            for (int y = 0; y < h; y++)
            {
                int ey = Math.Min(y + 1, h - y);
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (!m.Bits[i]) continue;
                    int e = Math.Min(ey, Math.Min(x + 1, w - x));
                    bits[i] = d2[i] > r2 && (double)e * e > r2;
                }
            }
            return new Mask(w, h, bits);
        }

        /// <summary>Convex hull (Andrew's monotone chain), no duplicate or collinear points, in order around the hull.
        /// Fewer than 3 distinct non-collinear points: return the distinct extreme points (1 or 2).</summary>
        public static List<Point> ConvexHull(IList<Point> points)
        {
            List<Point> pts = new List<Point>(points);
            pts.Sort(delegate (Point a, Point b)
            {
                int c = a.X.CompareTo(b.X);
                return c != 0 ? c : a.Y.CompareTo(b.Y);
            });
            List<Point> u = new List<Point>();
            for (int i = 0; i < pts.Count; i++)
                if (i == 0 || pts[i] != pts[i - 1]) u.Add(pts[i]);
            if (u.Count < 3) return u;

            Point[] hull = new Point[2 * u.Count];
            int k = 0;
            for (int i = 0; i < u.Count; i++)
            {
                while (k >= 2 && Cross(hull[k - 2], hull[k - 1], u[i]) <= 0) k--;
                hull[k++] = u[i];
            }
            int lower = k + 1;
            for (int i = u.Count - 2; i >= 0; i--)
            {
                while (k >= lower && Cross(hull[k - 2], hull[k - 1], u[i]) <= 0) k--;
                hull[k++] = u[i];
            }
            List<Point> res = new List<Point>();
            for (int i = 0; i < k - 1; i++) res.Add(hull[i]);
            return res;
        }

        private static long Cross(Point o, Point a, Point b)
        {
            return (long)(a.X - o.X) * (b.Y - o.Y) - (long)(a.Y - o.Y) * (b.X - o.X);
        }

        /// <summary>Fill a polygon given in pixel coordinates into a new width x height mask: a pixel is true if its
        /// centre (x + 0.5, y + 0.5) is inside (even-odd rule), or if a polygon edge passes through the pixel
        /// (so 1-point and 2-point "polygons" still mark pixels). Points outside the image are clipped.
        /// Exact edge rule: a pixel counts as touched by an edge if the segment contains a point of the
        /// half-open square [x, x+1) x [y, y+1). So an edge lying exactly on x = 6.0 touches pixel column 6.</summary>
        public static Mask RasterizePolygon(int width, int height, IList<PointF> polygon)
        {
            Mask mask = new Mask(width, height);
            int n = polygon.Count;
            if (n == 0) return mask;
            bool[] bits = mask.Bits;

            // Interior (even-odd, pixel centres).
            if (n >= 3)
            {
                double minY = double.MaxValue, maxY = double.MinValue;
                for (int i = 0; i < n; i++)
                {
                    if (polygon[i].Y < minY) minY = polygon[i].Y;
                    if (polygon[i].Y > maxY) maxY = polygon[i].Y;
                }
                int y0 = (int)Math.Max(0, Math.Floor(minY - 1));
                int y1 = (int)Math.Min(height - 1, Math.Ceiling(maxY + 1));
                double[] xs = new double[n];
                for (int y = y0; y <= y1; y++)
                {
                    double yc = y + 0.5;
                    int cnt = 0;
                    for (int i = 0; i < n; i++)
                    {
                        PointF a = polygon[i], b = polygon[(i + 1) % n];
                        if ((a.Y > yc) != (b.Y > yc))
                            xs[cnt++] = a.X + (yc - a.Y) * ((double)b.X - a.X) / ((double)b.Y - a.Y);
                    }
                    Array.Sort(xs, 0, cnt);
                    for (int j = 0; j + 1 < cnt; j += 2)
                    {
                        double fx0 = Math.Ceiling(xs[j] - 0.5);
                        double fx1 = Math.Floor(xs[j + 1] - 0.5);
                        int xa = (int)Math.Max(0, fx0);
                        int xb = (int)Math.Min(width - 1, fx1);
                        for (int x = xa; x <= xb; x++) bits[y * width + x] = true;
                    }
                }
            }

            // Edges.
            if (n == 1) MarkSegment(bits, width, height, polygon[0], polygon[0]);
            else
            {
                int edges = n == 2 ? 1 : n;
                for (int i = 0; i < edges; i++) MarkSegment(bits, width, height, polygon[i], polygon[(i + 1) % n]);
            }
            return mask;
        }

        private static void MarkSegment(bool[] bits, int width, int height, PointF pa, PointF pb)
        {
            double x0 = pa.X, y0 = pa.Y, dx = (double)pb.X - pa.X, dy = (double)pb.Y - pa.Y;
            // Clip the parameter range to the image box expanded by 1 pixel.
            double t0 = 0, t1 = 1;
            if (!ClipT(-dx, x0 + 1, ref t0, ref t1)) return;
            if (!ClipT(dx, width + 1 - x0, ref t0, ref t1)) return;
            if (!ClipT(-dy, y0 + 1, ref t0, ref t1)) return;
            if (!ClipT(dy, height + 1 - y0, ref t0, ref t1)) return;

            List<double> ts = new List<double>();
            ts.Add(t0);
            ts.Add(t1);
            AddCrossings(ts, x0, dx, t0, t1);
            AddCrossings(ts, y0, dy, t0, t1);
            ts.Sort();
            for (int i = 0; i + 1 < ts.Count; i++)
            {
                double tm = 0.5 * (ts[i] + ts[i + 1]);
                Plot(bits, width, height, x0 + dx * tm, y0 + dy * tm);
            }
            Plot(bits, width, height, x0 + dx * t1, y0 + dy * t1);
            Plot(bits, width, height, x0 + dx * t0, y0 + dy * t0);
        }

        private static bool ClipT(double p, double q, ref double t0, ref double t1)
        {
            if (p == 0) return q >= 0;
            double r = q / p;
            if (p < 0) { if (r > t1) return false; if (r > t0) t0 = r; }
            else { if (r < t0) return false; if (r < t1) t1 = r; }
            return true;
        }

        private static void AddCrossings(List<double> ts, double c0, double dc, double t0, double t1)
        {
            if (dc == 0) return;
            double a = c0 + dc * t0, b = c0 + dc * t1;
            double lo = Math.Min(a, b), hi = Math.Max(a, b);
            for (double k = Math.Ceiling(lo); k <= hi; k += 1.0)
            {
                double t = (k - c0) / dc;
                if (t > t0 && t < t1) ts.Add(t);
            }
        }

        private static void Plot(bool[] bits, int width, int height, double x, double y)
        {
            int px = (int)Math.Floor(x), py = (int)Math.Floor(y);
            if (px < 0 || py < 0 || px >= width || py >= height) return;
            bits[py * width + px] = true;
        }
    }
}
