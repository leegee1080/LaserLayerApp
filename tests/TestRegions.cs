// TestRegions.cs - OWNER: agent B. Tests for Regions and Morphology.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;

namespace LaserLayer.Tests
{
    public static class RegionsTests
    {
        private static Mask Rect(int w, int h, int x0, int y0, int x1, int y1)
        {
            Mask m = new Mask(w, h);
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++) m[x, y] = true;
            return m;
        }

        private static void Fill(Mask m, int x0, int y0, int x1, int y1, bool v)
        {
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++) m[x, y] = v;
        }

        public static void Run(T t)
        {
            t.Section("Regions");
            NestedSquares(t);
            Connectivity(t);
            InkBoundsTests(t);
            DistanceTests(t);
            MorphTests(t);
            HullTests(t);
            RasterTests(t);
            SampleTest(t);
            PerfTests(t);
        }

        private static void NestedSquares(T t)
        {
            // 12x12: ink square 2..9, paper hole 4..7, ink dot 5..6.
            Mask m = Rect(12, 12, 2, 2, 9, 9);
            Fill(m, 4, 4, 7, 7, false);
            Fill(m, 5, 5, 6, 6, true);
            RegionMap map = Regions.Label(m);
            t.Equal(4, map.Regions.Count, "nested: 4 regions");
            t.Equal(3, map.MaxDepth, "nested: MaxDepth");
            t.Equal(0, map.LabelAt(0, 0), "nested: pixel (0,0) is region 0");
            t.Equal(1, map.LabelAt(2, 2), "nested: ring id 1");
            t.Equal(2, map.LabelAt(4, 4), "nested: hole id 2");
            t.Equal(3, map.LabelAt(5, 5), "nested: dot id 3");
            for (int i = 0; i < 4; i++)
            {
                t.Equal(i, map.Regions[i].Id, "nested: Id " + i);
                t.Equal(i, map.Regions[i].Depth, "nested: depth " + i);
                t.Equal(i - 1, map.Regions[i].ParentId, "nested: parent " + i);
            }
            t.Equal(80, map.Regions[0].Area, "nested: area 0");
            t.Equal(48, map.Regions[1].Area, "nested: area 1");
            t.Equal(12, map.Regions[2].Area, "nested: area 2");
            t.Equal(4, map.Regions[3].Area, "nested: area 3");
            t.Check(!map.Regions[0].IsInk && map.Regions[1].IsInk && !map.Regions[2].IsInk && map.Regions[3].IsInk, "nested: polarity");
            t.Equal(new Rectangle(0, 0, 12, 12), map.Regions[0].Bounds, "nested: bounds 0");
            t.Equal(new Rectangle(2, 2, 8, 8), map.Regions[1].Bounds, "nested: bounds 1");
            t.Equal(new Rectangle(4, 4, 4, 4), map.Regions[2].Bounds, "nested: bounds 2");
            t.Equal(new Rectangle(5, 5, 2, 2), map.Regions[3].Bounds, "nested: bounds 3");
            t.Equal(1, map.Regions[0].Children.Count, "nested: children 0 count");
            t.Equal(1, map.Regions[0].Children[0], "nested: children 0");
            t.Equal(2, map.Regions[1].Children[0], "nested: children 1");
            t.Equal(3, map.Regions[2].Children[0], "nested: children 2");
            t.Equal(0, map.Regions[3].Children.Count, "nested: children 3 empty");
            t.Equal(-1, map.Regions[0].ParentId, "nested: root parent -1");
            for (int i = 0; i < 4; i++)
                t.Equal(i, map.LabelAt(map.Regions[i].Interior.X, map.Regions[i].Interior.Y), "nested: interior " + i + " has own label");
            // Ring (thickness 2): the interior must be a ring pixel (label 1).
            Point ip = map.Regions[1].Interior;
            t.Equal(1, map.LabelAt(ip.X, ip.Y), "nested: ring interior inside the ring");
            // Outside: (0,0) is only 3 from the image edge; (1,1) is 4 from the ink corner (2,2) -> first with 4.
            t.Equal(new Point(1, 1), map.Regions[0].Interior, "nested: outside interior (chamfer 4 at (1,1))");
            // Hole: every pixel touches ink orthogonally (distance 3) -> tie -> first in scan order.
            t.Equal(new Point(4, 4), map.Regions[2].Interior, "nested: hole interior tie -> scan order");
        }

        private static void Connectivity(T t)
        {
            Mask d = new Mask(5, 5);
            d[1, 1] = true; d[2, 2] = true;
            t.Equal(1, Regions.CountComponents(d), "diagonal ink = 1 component");
            RegionMap md = Regions.Label(d);
            t.Equal(2, md.Regions.Count, "diagonal ink: paper + 1 ink region");
            t.Equal(2, md.Regions[1].Area, "diagonal ink: area 2");

            Mask p = Rect(6, 6, 1, 1, 4, 4);
            p[2, 2] = false; p[3, 3] = false;
            RegionMap mp = Regions.Label(p);
            t.Equal(4, mp.Regions.Count, "diagonal paper: 2 holes -> 4 regions");
            t.Check(!mp.Regions[2].IsInk && !mp.Regions[3].IsInk, "diagonal paper: regions 2,3 are paper");
            t.Equal(1, mp.Regions[2].Area, "diagonal paper: hole area");
            t.Equal(2, mp.Regions[2].Depth, "diagonal paper: depth");
            t.Equal(1, mp.Regions[3].ParentId, "diagonal paper: parent");
            t.Equal(2, mp.Regions[1].Children.Count, "diagonal paper: ink has 2 children");

            // (0,0) is ink: must not crash.
            Mask all = Rect(3, 3, 0, 0, 2, 2);
            RegionMap ma = Regions.Label(all);
            t.Equal(1, ma.Regions.Count, "all ink: one region");
            t.Check(ma.Regions[0].IsInk, "all ink: region 0 is ink");
            t.Equal(0, ma.MaxDepth, "all ink: MaxDepth 0");
            Mask ring = Rect(7, 7, 0, 0, 6, 6);
            Fill(ring, 2, 2, 4, 4, false);
            RegionMap mr = Regions.Label(ring);
            t.Equal(2, mr.Regions.Count, "edge ring: 2 regions");
            t.Equal(1, mr.MaxDepth, "edge ring: depth");
            Mask none = new Mask(4, 4);
            RegionMap mn = Regions.Label(none);
            t.Equal(1, mn.Regions.Count, "all paper: one region");
            t.Equal(new Rectangle(0, 0, 4, 4), mn.Regions[0].Bounds, "all paper: bounds");
        }

        private static void InkBoundsTests(T t)
        {
            Mask m = new Mask(30, 30);
            m[1, 1] = true; m[2, 1] = true;
            Fill(m, 10, 8, 14, 12, true);
            t.Equal(new Rectangle(10, 8, 5, 5), Regions.InkBounds(m, 4), "InkBounds ignores 2px speck");
            t.Equal(new Rectangle(1, 1, 14, 12), Regions.InkBounds(m, 1), "InkBounds minArea 1 includes speck");
            t.Equal(Rectangle.Empty, Regions.InkBounds(m, 100), "InkBounds none big enough");
            t.Equal(Rectangle.Empty, Regions.InkBounds(new Mask(10, 10), 1), "InkBounds all paper");
            t.Equal(2, Regions.CountComponents(m), "CountComponents = 2");
            t.Equal(0, Regions.CountComponents(new Mask(5, 5)), "CountComponents empty = 0");
        }

        private static void DistanceTests(T t)
        {
            Random rnd = new Random(12345);
            int w = 40, h = 30;
            Mask m = new Mask(w, h);
            for (int i = 0; i < m.Bits.Length; i++) m.Bits[i] = rnd.NextDouble() < 0.04;
            float[] d = Morphology.SquaredDistanceToSet(m);
            bool ok = true;
            for (int y = 0; y < h && ok; y++)
                for (int x = 0; x < w && ok; x++)
                {
                    float best = float.PositiveInfinity;
                    for (int yy = 0; yy < h; yy++)
                        for (int xx = 0; xx < w; xx++)
                            if (m[xx, yy])
                            {
                                float dd = (xx - x) * (xx - x) + (yy - y) * (yy - y);
                                if (dd < best) best = dd;
                            }
                    if (best != d[y * w + x]) ok = false;
                }
            t.Check(ok, "SquaredDistanceToSet equals brute force (random 40x30)");
            float[] e = Morphology.SquaredDistanceToSet(new Mask(7, 5));
            bool allInf = true;
            for (int i = 0; i < e.Length; i++) if (!float.IsPositiveInfinity(e[i])) allInf = false;
            t.Check(allInf && e.Length == 35, "SquaredDistanceToSet all-false -> +Infinity");
            // Single row / single column shapes.
            Mask row = new Mask(9, 1); row[2, 0] = true;
            float[] dr = Morphology.SquaredDistanceToSet(row);
            t.Equal(25f, dr[7], "distance on a 1-row mask");
            Mask col = new Mask(1, 9); col[0, 8] = true;
            float[] dc = Morphology.SquaredDistanceToSet(col);
            t.Equal(64f, dc[0], "distance on a 1-column mask");
        }

        private static void MorphTests(T t)
        {
            // Single pixel dilation vs brute-force disk (including one clipped by the corner).
            int[][] centres = new int[][] { new int[] { 12, 12 }, new int[] { 1, 2 } };
            foreach (int[] c in centres)
            {
                Mask m = new Mask(25, 25);
                m[c[0], c[1]] = true;
                Mask dil = Morphology.Dilate(m, 3);
                int expected = 0;
                bool same = true;
                for (int y = 0; y < 25; y++)
                    for (int x = 0; x < 25; x++)
                    {
                        bool inDisk = (x - c[0]) * (x - c[0]) + (y - c[1]) * (y - c[1]) <= 9;
                        if (inDisk) expected++;
                        if (inDisk != dil[x, y]) same = false;
                    }
                t.Equal(expected, dil.Count(), "dilate single pixel count at (" + c[0] + "," + c[1] + ")");
                t.Check(same, "dilate single pixel equals disk at (" + c[0] + "," + c[1] + ")");
            }
            t.Equal(29, Morphology.Dilate(Singleton(25, 12, 12), 3).Count(), "dilate r=3 disk has 29 pixels");

            Mask sq = Rect(40, 40, 15, 15, 24, 24);
            Mask closed = Morphology.Erode(Morphology.Dilate(sq, 3), 3);
            bool eq = true;
            for (int i = 0; i < sq.Bits.Length; i++) if (sq.Bits[i] != closed.Bits[i]) eq = false;
            t.Check(eq, "erode(dilate(square)) restores the square");
            Mask er = Morphology.Erode(sq, 2);
            t.Equal(36, er.Count(), "erode 10x10 square by 2 -> 6x6");
            t.Check(er[17, 17] && er[22, 22] && !er[16, 17] && !er[23, 22], "erode keeps the centred 6x6");

            Mask full = Rect(10, 10, 0, 0, 9, 9);
            t.Equal(36, Morphology.Erode(full, 2).Count(), "erode full mask: outside counts as false");

            Mask orig = Rect(8, 8, 2, 2, 4, 4);
            Mask c0 = Morphology.Dilate(orig, 0);
            Mask c1 = Morphology.Erode(orig, -1);
            t.Check(!object.ReferenceEquals(c0, orig) && !object.ReferenceEquals(c1, orig), "radius <= 0 returns a new instance");
            bool same2 = true;
            for (int i = 0; i < orig.Bits.Length; i++) if (orig.Bits[i] != c0.Bits[i] || orig.Bits[i] != c1.Bits[i]) same2 = false;
            t.Check(same2, "radius <= 0 clone equals the input");
        }

        private static Mask Singleton(int size, int x, int y)
        {
            Mask m = new Mask(size, size);
            m[x, y] = true;
            return m;
        }

        private static void HullTests(T t)
        {
            List<Point> pts = new List<Point>();
            pts.Add(new Point(0, 0)); pts.Add(new Point(10, 0)); pts.Add(new Point(10, 10)); pts.Add(new Point(0, 10));
            pts.Add(new Point(5, 5)); pts.Add(new Point(5, 0)); pts.Add(new Point(0, 5)); pts.Add(new Point(10, 5));
            pts.Add(new Point(3, 3)); pts.Add(new Point(10, 10)); pts.Add(new Point(5, 10));
            List<Point> hull = Morphology.ConvexHull(pts);
            t.Equal(4, hull.Count, "hull of square + interior/collinear = 4 points");
            t.Check(hull.Contains(new Point(0, 0)) && hull.Contains(new Point(10, 0)) &&
                    hull.Contains(new Point(10, 10)) && hull.Contains(new Point(0, 10)), "hull has the 4 corners");
            // Order around the hull: consecutive cross products all share a sign.
            int pos = 0, neg = 0;
            for (int i = 0; i < hull.Count; i++)
            {
                Point a = hull[i], b = hull[(i + 1) % hull.Count], c = hull[(i + 2) % hull.Count];
                long cr = (long)(b.X - a.X) * (c.Y - b.Y) - (long)(b.Y - a.Y) * (c.X - b.X);
                if (cr > 0) pos++; else if (cr < 0) neg++;
            }
            t.Check(pos == 4 || neg == 4, "hull points are in order around the hull");
            t.Equal(1, Morphology.ConvexHull(new Point[] { new Point(3, 4) }).Count, "hull of 1 point");
            t.Equal(1, Morphology.ConvexHull(new Point[] { new Point(3, 4), new Point(3, 4), new Point(3, 4) }).Count, "hull of duplicate points");
            t.Equal(2, Morphology.ConvexHull(new Point[] { new Point(3, 4), new Point(8, 1) }).Count, "hull of 2 points");
            List<Point> col = Morphology.ConvexHull(new Point[] { new Point(0, 0), new Point(2, 2), new Point(1, 1), new Point(3, 3) });
            t.Equal(2, col.Count, "hull of collinear points = 2 extremes");
            t.Check(col.Contains(new Point(0, 0)) && col.Contains(new Point(3, 3)), "collinear extremes");
            t.Equal(0, Morphology.ConvexHull(new Point[0]).Count, "hull of nothing");
        }

        private static int CountRect(Mask m, int x0, int y0, int x1, int y1)
        {
            int n = 0;
            for (int y = y0; y <= y1; y++)
                for (int x = x0; x <= x1; x++) if (m[x, y]) n++;
            return n;
        }

        private static void RasterTests(T t)
        {
            // Rule (documented in Morphology.RasterizePolygon): pixel = centre inside (even-odd) OR the polygon edge
            // contains a point of the half-open square [x,x+1) x [y,y+1).
            // Rectangle (2,2)-(6,5): centres give x 2..5, y 2..4; the edge on x=6.0 touches column 6 and the edge
            // on y=5.0 touches row 5, so the exact result is x 2..6, y 2..5 (20 pixels).
            List<PointF> r = new List<PointF>();
            r.Add(new PointF(2f, 2f)); r.Add(new PointF(6f, 2f)); r.Add(new PointF(6f, 5f)); r.Add(new PointF(2f, 5f));
            Mask m = Morphology.RasterizePolygon(10, 10, r);
            t.Equal(20, m.Count(), "raster integer rect: total 20 px");
            t.Equal(20, CountRect(m, 2, 2, 6, 5), "raster integer rect: exactly x 2..6, y 2..5");
            t.Equal(12, CountRect(m, 2, 2, 5, 4), "raster integer rect: centre-inside block 4x3 is filled");

            // Non-integer rectangle: edges stay inside their boundary pixels, so exactly x 2..5, y 2..4.
            List<PointF> r2 = new List<PointF>();
            r2.Add(new PointF(2.2f, 2.2f)); r2.Add(new PointF(5.8f, 2.2f)); r2.Add(new PointF(5.8f, 4.8f)); r2.Add(new PointF(2.2f, 4.8f));
            Mask m2 = Morphology.RasterizePolygon(10, 10, r2);
            t.Equal(12, m2.Count(), "raster fractional rect: total 12 px");
            t.Equal(12, CountRect(m2, 2, 2, 5, 4), "raster fractional rect: exactly x 2..5, y 2..4");

            // Triangle: area roughly half of the bounding square.
            List<PointF> tri = new List<PointF>();
            tri.Add(new PointF(0.5f, 0.5f)); tri.Add(new PointF(20.5f, 0.5f)); tri.Add(new PointF(0.5f, 20.5f));
            int tc = Morphology.RasterizePolygon(30, 30, tri).Count();
            t.Check(tc > 190 && tc < 260, "raster triangle area plausible (" + tc + ")");

            // 2-point polygon (horizontal line) and 1-point polygon.
            List<PointF> line = new List<PointF>();
            line.Add(new PointF(1.5f, 1.5f)); line.Add(new PointF(8.5f, 1.5f));
            Mask ml = Morphology.RasterizePolygon(10, 10, line);
            t.Equal(8, ml.Count(), "raster 2-point line marks 8 px");
            t.Equal(8, CountRect(ml, 1, 1, 8, 1), "raster 2-point line is x 1..8 on row 1");
            List<PointF> diag = new List<PointF>();
            diag.Add(new PointF(0.5f, 0.5f)); diag.Add(new PointF(9.5f, 9.5f));
            Mask md = Morphology.RasterizePolygon(10, 10, diag);
            bool dg = true;
            for (int i = 0; i < 10; i++) if (!md[i, i]) dg = false;
            t.Check(dg, "raster 2-point diagonal marks the diagonal");
            List<PointF> one = new List<PointF>();
            one.Add(new PointF(3.2f, 4.7f));
            Mask m1 = Morphology.RasterizePolygon(10, 10, one);
            t.Check(m1.Count() == 1 && m1[3, 4], "raster 1-point marks its pixel");

            // Clipping: polygon far larger than the image fills it; far-away polygon marks nothing and does not crash.
            List<PointF> big = new List<PointF>();
            big.Add(new PointF(-5f, -5f)); big.Add(new PointF(100f, -5f)); big.Add(new PointF(100f, 100f)); big.Add(new PointF(-5f, 100f));
            t.Equal(100, Morphology.RasterizePolygon(10, 10, big).Count(), "raster oversize polygon fills the image");
            List<PointF> far = new List<PointF>();
            far.Add(new PointF(-500f, -500f)); far.Add(new PointF(-400f, -500f)); far.Add(new PointF(-400f, -400f));
            t.Equal(0, Morphology.RasterizePolygon(10, 10, far).Count(), "raster polygon outside the image marks nothing");
            t.Equal(0, Morphology.RasterizePolygon(10, 10, new List<PointF>()).Count(), "raster empty polygon");
            List<PointF> cross = new List<PointF>();
            cross.Add(new PointF(-1000f, 5.5f)); cross.Add(new PointF(1000f, 5.5f));
            t.Equal(10, Morphology.RasterizePolygon(10, 10, cross).Count(), "raster long line crossing the image clips to 10 px");
        }

        private static Mask LoadSampleMask(string path)
        {
            using (Bitmap bmp = new Bitmap(path))
            {
                int w = bmp.Width, h = bmp.Height;
                Rectangle rc = new Rectangle(0, 0, w, h);
                BitmapData bd = bmp.LockBits(rc, ImageLockMode.ReadOnly, PixelFormat.Format24bppRgb);
                byte[] buf = new byte[Math.Abs(bd.Stride) * h];
                System.Runtime.InteropServices.Marshal.Copy(bd.Scan0, buf, 0, buf.Length);
                int stride = bd.Stride;
                bmp.UnlockBits(bd);
                int pad = 2;
                Mask m = new Mask(w + 2 * pad, h + 2 * pad);
                for (int y = 0; y < h; y++)
                    for (int x = 0; x < w; x++)
                    {
                        int o = y * stride + x * 3;
                        double lum = 0.114 * buf[o] + 0.587 * buf[o + 1] + 0.299 * buf[o + 2];
                        if (lum < 128) m[x + pad, y + pad] = true;
                    }
                return m;
            }
        }

        private static void SampleTest(T t)
        {
            if (string.IsNullOrEmpty(t.SamplePath)) return;
            Mask m = LoadSampleMask(t.SamplePath);
            RegionMap map = null;
            t.Timed("Label 888x922 sample", 1000, delegate { map = Regions.Label(m); });
            t.Equal(0, map.Regions[0].Depth, "sample: region 0 depth 0");
            t.Check(!map.Regions[0].IsInk, "sample: region 0 is paper");
            t.Check(map.MaxDepth >= 3, "sample: MaxDepth >= 3 (got " + map.MaxDepth + ")");
            Console.WriteLine("  sample: " + map.Regions.Count + " regions, MaxDepth " + map.MaxDepth);
            long total = 0;
            bool consistent = true;
            for (int i = 0; i < map.Regions.Count; i++)
            {
                RegionInfo ri = map.Regions[i];
                total += ri.Area;
                if (i > 0 && map.Regions[ri.ParentId].Depth != ri.Depth - 1) consistent = false;
                if (map.LabelAt(ri.Interior.X, ri.Interior.Y) != i) consistent = false;
            }
            t.Equal((long)m.Bits.Length, total, "sample: areas sum to image size");
            t.Check(consistent, "sample: parent depths and interiors are consistent");
        }

        private static Mask RandomBlobs(int size, int seed)
        {
            Random rnd = new Random(seed);
            Mask m = new Mask(size, size);
            int blobs = size * size / 5000;
            for (int b = 0; b < blobs; b++)
            {
                int r = 3 + rnd.Next(30);
                int cx = r + 2 + rnd.Next(size - 2 * r - 4);
                int cy = r + 2 + rnd.Next(size - 2 * r - 4);
                bool v = rnd.Next(4) != 0;
                for (int y = cy - r; y <= cy + r; y++)
                    for (int x = cx - r; x <= cx + r; x++)
                        if ((x - cx) * (x - cx) + (y - cy) * (y - cy) <= r * r) m[x, y] = v;
            }
            return m;
        }

        private static void PerfTests(T t)
        {
            Mask m = RandomBlobs(4000, 7);
            RegionMap map = null;
            t.Timed("Label 4000x4000 blobs", 2000, delegate { map = Regions.Label(m); });
            t.Check(map.Regions.Count > 10, "perf label produced regions (" + map.Regions.Count + ")");
            Mask dil = null;
            t.Timed("Dilate 4000x4000 blobs r=5", 2000, delegate { dil = Morphology.Dilate(m, 5); });
            t.Check(dil.Count() >= m.Count(), "perf dilate does not shrink");
        }
    }
}
