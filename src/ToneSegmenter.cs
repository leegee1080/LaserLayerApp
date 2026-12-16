// ToneSegmenter.cs - OWNER: lead (Opus). Shapes from a multi-tone (greyscale) image.
//
// In the grey-tones shape mode every flat grey tone is its own shape, even where two tones touch, and
// texture inside a shape (dithering, patterns, shading) does not split it:
//  1. A median filter (radius = ToneOptions.TextureMm) removes texture finer than that size.
//  2. The tones of the smoothed image are found as histogram peaks at least ToneDifference apart
//     (the background tone is always one of them); every pixel takes the nearest tone.
//  3. Touching pixels of the same tone (4-connected) form a region.
//  4. Clean-up: anti-aliasing slivers (1-2 px wide) and specks merge into the neighbour they share the most
//     border with; neighbours separated only by a soft step (shading bands) merge into one shape.
//  5. Nesting: depth = how many regions away from the background; parent = the neighbour one step closer to
//     the background with the longest shared border. That gives the same tree the black-and-white mode
//     produces, so layers, edits and exports work unchanged.
using System;
using System.Collections.Generic;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace LaserLayer
{
    public static class ToneSegmenter
    {
        /// <summary>A border whose one-pixel step is less than this share of its change over a few pixels on each
        /// side is gradual (a crisp anti-aliased edge is about 0.5).</summary>
        private const double SoftRatio = 0.35;

        // ------------------------------------------------------------------ public helpers

        /// <summary>Most common grey among the outer border pixels (the background tone).</summary>
        public static byte BackgroundTone(GrayImage g)
        {
            int[] hist = new int[256];
            int bw = Math.Max(1, Math.Min(g.Width, g.Height) / 50);
            for (int y = 0; y < g.Height; y++)
                for (int x = 0; x < g.Width; x++)
                    if (x < bw || y < bw || x >= g.Width - bw || y >= g.Height - bw) hist[g.Pixels[y * g.Width + x]]++;
            // smooth a little so JPEG noise around one tone still counts as that tone
            int best = 255, bestCount = -1;
            for (int v = 0; v < 256; v++)
            {
                int c = 0;
                for (int d = -3; d <= 3; d++) { int u = v + d; if (u >= 0 && u < 256) c += hist[u]; }
                if (c > bestCount) { bestCount = c; best = v; }
            }
            // the exact most common grey inside the best window
            int exact = best, exactCount = -1;
            for (int d = -3; d <= 3; d++)
            {
                int u = best + d;
                if (u >= 0 && u < 256 && hist[u] > exactCount) { exactCount = hist[u]; exact = u; }
            }
            return (byte)exact;
        }

        /// <summary>Suggest the shape mode for an image: grey tones when it has two or more large flat mid-grey
        /// areas (or a mid-grey background with other tones), black and white otherwise.</summary>
        public static ShapeMode SuggestMode(GrayImage nativeGray)
        {
            GrayImage g = nativeGray;
            int max = Math.Max(g.Width, g.Height);
            if (max > 600) g = ImageOps.Resize(g, Math.Max(1, g.Width * 600 / max), Math.Max(1, g.Height * 600 / max));
            GrayImage sm = Median(g, 1);
            byte bg = BackgroundTone(sm);
            List<byte> pal = Palette(sm, 14, bg);
            int[] hist = Histogram(sm);
            int n = sm.Pixels.Length, midTones = 0;
            foreach (byte t in pal)
            {
                if (t <= 40 || t >= 215) continue;
                int c = 0;
                for (int d = -4; d <= 4; d++) { int u = t + d; if (u >= 0 && u < 256) c += hist[u]; }
                if (c >= n / 40) midTones++;          // at least 2.5% of the image
            }
            bool midBackground = bg > 40 && bg < 215;
            return (midTones >= 2 || (midBackground && pal.Count >= 3)) ? ShapeMode.Tones : ShapeMode.BlackWhite;
        }

        /// <summary>Median filter (square window of radius r, edges repeated). r &lt;= 0 returns a clone.</summary>
        public static GrayImage Median(GrayImage g, int r)
        {
            if (r <= 0) return g.Clone();
            int w = g.Width, h = g.Height;
            byte[] src = g.Pixels;
            GrayImage o = new GrayImage(w, h);
            byte[] dst = o.Pixels;
            int[] hist = new int[256];
            int count = (2 * r + 1) * (2 * r + 1), half = count / 2;
            int[] rows = new int[2 * r + 1];
            for (int y = 0; y < h; y++)
            {
                for (int i = 0; i < rows.Length; i++) rows[i] = Clamp(y - r + i, h) * w;
                Array.Clear(hist, 0, 256);
                for (int i = 0; i < rows.Length; i++)
                    for (int dx = -r; dx <= r; dx++) hist[src[rows[i] + Clamp(dx, w)]]++;
                int med = 0, lt = 0;
                while (lt + hist[med] <= half) { lt += hist[med]; med++; }
                dst[y * w] = (byte)med;
                for (int x = 1; x < w; x++)
                {
                    int xo = Clamp(x - r - 1, w), xi = Clamp(x + r, w);
                    for (int i = 0; i < rows.Length; i++)
                    {
                        int vo = src[rows[i] + xo], vi = src[rows[i] + xi];
                        hist[vo]--; if (vo < med) lt--;
                        hist[vi]++; if (vi < med) lt++;
                    }
                    while (lt > half) { med--; lt -= hist[med]; }
                    while (lt + hist[med] <= half) { lt += hist[med]; med++; }
                    dst[y * w + x] = (byte)med;
                }
            }
            return o;
        }

        /// <summary>The tones of an image: histogram peaks (each at least 0.05% of the pixels) at least
        /// toneDifference apart, strongest first; mustInclude is always one of them.</summary>
        public static List<byte> Palette(GrayImage g, int toneDifference, byte mustInclude)
        {
            int[] hist = Histogram(g);
            int n = g.Pixels.Length;
            double[] sm = new double[256];
            for (int v = 0; v < 256; v++)
            {
                double s = 0;
                for (int d = -2; d <= 2; d++) { int u = v + d; if (u >= 0 && u < 256) s += hist[u] * (3 - Math.Abs(d)); }
                sm[v] = s / 9.0;
            }
            List<int> peaks = new List<int>();
            double minCount = Math.Max(20.0, n * 0.0005);
            for (int v = 0; v < 256; v++)
            {
                double left = v > 0 ? sm[v - 1] : -1, right = v < 255 ? sm[v + 1] : -1;
                if (sm[v] >= minCount && sm[v] >= left && sm[v] > right) peaks.Add(v);
            }
            peaks.Sort(delegate(int a, int b) { return sm[b].CompareTo(sm[a]); });
            List<byte> pal = new List<byte>();
            pal.Add(mustInclude);
            int gap = Math.Max(2, toneDifference);
            foreach (int p in peaks)
            {
                bool far = true;
                foreach (byte q in pal) if (Math.Abs(p - q) < gap) { far = false; break; }
                if (far) pal.Add((byte)p);
            }
            // cover gradients (flat histograms have no peaks): any grey level holding a real share of the image
            // that is not within the tone difference of a tone gets one, strongest first
            double cover = Math.Max(4.0, n * 0.0002);
            while (true)
            {
                int bestV = -1;
                double bestC = cover;
                for (int v = 0; v < 256; v++)
                {
                    if (hist[v] < bestC) continue;
                    bool covered = false;
                    foreach (byte q in pal) if (Math.Abs(v - q) < gap) { covered = true; break; }
                    if (!covered) { bestC = hist[v]; bestV = v; }
                }
                if (bestV < 0 || pal.Count >= 64) break;
                pal.Add((byte)bestV);
            }
            return pal;
        }

        // ------------------------------------------------------------------ segmentation

        /// <summary>
        /// Shapes of a canvas whose margin is the background tone (pixel (0,0) is background): region 0 is the
        /// background, depth/parent/children as in black-and-white mode, plus Tone and MaxWidthPx per region.
        /// </summary>
        public static RegionMap Segment(GrayImage canvas, ToneOptions o, double pxPerMm)
        {
            return Segment(canvas, o, pxPerMm, 1.0);
        }

        /// <summary>Same, for a canvas enlarged edgeScale times from the source image (crisp edges are wider).</summary>
        public static RegionMap Segment(GrayImage canvas, ToneOptions o, double pxPerMm, double edgeScale)
        {
            if (o == null) o = new ToneOptions();
            int w = canvas.Width, h = canvas.Height, n = w * h;
            int radius = Math.Max(0, Math.Min(12, (int)Math.Round(o.TextureMm * pxPerMm)));
            GrayImage sm = Median(canvas, radius);
            byte bg = canvas.Pixels[0];
            List<byte> pal = Palette(sm, o.ToneDifference, bg);

            // nearest tone per grey level
            byte[] lut = new byte[256];
            for (int v = 0; v < 256; v++)
            {
                int best = 0, bd = int.MaxValue;
                for (int i = 0; i < pal.Count; i++) { int d = Math.Abs(v - pal[i]); if (d < bd) { bd = d; best = i; } }
                lut[v] = (byte)best;
            }
            byte[] cls = new byte[n];
            for (int p = 0; p < n; p++) cls[p] = lut[sm.Pixels[p]];

            int[] labels = LabelClasses(cls, w, h);
            double minArea = Math.Max(4.0, Math.Pow(0.35 * pxPerMm, 2));
            for (int round = 0; round < 6; round++)
                if (!MergeSmall(labels, sm.Pixels, w, h, minArea)) break;
            MergeSoft(labels, sm.Pixels, w, h, edgeScale);
            for (int round = 0; round < 3; round++)
                if (!MergeSmall(labels, sm.Pixels, w, h, minArea)) break;
            Compact(labels, w, h);
            return BuildMap(labels, sm.Pixels, w, h);
        }

        /// <summary>Picture of the shapes for the Import page: each shape filled with its tone, shape borders in
        /// blue. pxPerMm is only used to size the texture smoothing. Caller disposes.</summary>
        public static Bitmap RenderPreview(GrayImage gray, ToneOptions o, double pxPerMm)
        {
            byte bg = BackgroundTone(gray);
            GrayImage padded = ImageOps.Pad(gray, 2, bg);
            RegionMap map = Segment(padded, o, pxPerMm);
            int w = gray.Width, h = gray.Height, pw = padded.Width;
            Bitmap bmp = new Bitmap(w, h, PixelFormat.Format24bppRgb);
            BitmapData data = bmp.LockBits(new Rectangle(0, 0, w, h), ImageLockMode.WriteOnly, PixelFormat.Format24bppRgb);
            try
            {
                int stride = data.Stride;
                byte[] row = new byte[stride];
                for (int y = 0; y < h; y++)
                {
                    for (int x = 0; x < w; x++)
                    {
                        int p = (y + 2) * pw + x + 2;
                        int lab = map.Labels[p];
                        byte t = map.Regions[lab].Tone;
                        bool border = map.Labels[p + 1] != lab || map.Labels[p + pw] != lab;
                        int o2 = x * 3;
                        if (border) { row[o2] = 215; row[o2 + 1] = 120; row[o2 + 2] = 0; }   // BGR: blue line
                        else { row[o2] = t; row[o2 + 1] = t; row[o2 + 2] = t; }
                    }
                    Marshal.Copy(row, 0, new IntPtr(data.Scan0.ToInt64() + (long)y * stride), stride);
                }
            }
            finally
            {
                bmp.UnlockBits(data);
            }
            return bmp;
        }

        // ------------------------------------------------------------------ steps

        /// <summary>4-connected components of equal class. Ids in scan order (pixel 0 gets id 0).</summary>
        internal static int[] LabelClasses(byte[] cls, int w, int h)
        {
            int n = w * h;
            int[] lab = new int[n];
            for (int i = 0; i < n; i++) lab[i] = -1;
            int[] stack = new int[n];
            int next = 0;
            for (int s = 0; s < n; s++)
            {
                if (lab[s] >= 0) continue;
                byte c = cls[s];
                int sp = 0;
                stack[sp++] = s;
                lab[s] = next;
                while (sp > 0)
                {
                    int p = stack[--sp];
                    int x = p % w, y = p / w;
                    if (x > 0 && lab[p - 1] < 0 && cls[p - 1] == c) { lab[p - 1] = next; stack[sp++] = p - 1; }
                    if (x < w - 1 && lab[p + 1] < 0 && cls[p + 1] == c) { lab[p + 1] = next; stack[sp++] = p + 1; }
                    if (y > 0 && lab[p - w] < 0 && cls[p - w] == c) { lab[p - w] = next; stack[sp++] = p - w; }
                    if (y < h - 1 && lab[p + w] < 0 && cls[p + w] == c) { lab[p + w] = next; stack[sp++] = p + w; }
                }
                next++;
            }
            return lab;
        }

        /// <summary>Renumber labels 0..k-1 in scan order (merged labels stay connected).</summary>
        internal static int Compact(int[] labels, int w, int h)
        {
            Dictionary<int, int> map = new Dictionary<int, int>();
            for (int p = 0; p < labels.Length; p++)
            {
                int l = labels[p], m;
                if (!map.TryGetValue(l, out m)) { m = map.Count; map[l] = m; }
                labels[p] = m;
            }
            return map.Count;
        }

        private sealed class Pair
        {
            public int A, B;
            public int Count;
            public long SumStep;      // one-pixel tone step across the border
            public long SumSpan;      // tone change across a wider span around the border
        }

        /// <summary>Shared borders between regions. span = half-width (px) of the window used to measure how much
        /// the tone changes across the border in total.</summary>
        private static Dictionary<long, Pair> Adjacency(int[] labels, byte[] g, int w, int h, int span)
        {
            Dictionary<long, Pair> adj = new Dictionary<long, Pair>();
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int p = y * w + x, a = labels[p];
                    if (x + 1 < w && labels[p + 1] != a)
                        AddPair(adj, a, labels[p + 1], Math.Abs(g[p] - g[p + 1]),
                            Math.Abs(g[y * w + Math.Max(0, x - span + 1)] - g[y * w + Math.Min(w - 1, x + span)]));
                    if (y + 1 < h && labels[p + w] != a)
                        AddPair(adj, a, labels[p + w], Math.Abs(g[p] - g[p + w]),
                            Math.Abs(g[Math.Max(0, y - span + 1) * w + x] - g[Math.Min(h - 1, y + span) * w + x]));
                }
            }
            return adj;
        }

        private static void AddPair(Dictionary<long, Pair> adj, int a, int b, int step, int spanDiff)
        {
            int lo = Math.Min(a, b), hi = Math.Max(a, b);
            long key = ((long)lo << 32) | (uint)hi;
            Pair pr;
            if (!adj.TryGetValue(key, out pr)) { pr = new Pair(); pr.A = lo; pr.B = hi; adj[key] = pr; }
            pr.Count++;
            pr.SumStep += step;
            pr.SumSpan += spanDiff;
        }

        /// <summary>Chamfer (3-4) distance of every pixel to the nearest pixel with another label (or the image
        /// edge); returns the largest distance per label.</summary>
        private static int[] MaxDistance(int[] labels, int w, int h, int labelCount, out int[] argMax)
        {
            int n = w * h;
            int[] d = new int[n];
            const int INF = int.MaxValue / 4;
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int p = y * w + x, l = labels[p];
                    bool edge = x == 0 || y == 0 || x == w - 1 || y == h - 1 ||
                                labels[p - 1] != l || labels[p + 1] != l || labels[p - w] != l || labels[p + w] != l;
                    d[p] = edge ? 0 : INF;
                }
            for (int y = 1; y < h; y++)
                for (int x = 1; x < w - 1; x++)
                {
                    int p = y * w + x;
                    if (d[p] == 0) continue;
                    int v = d[p];
                    v = Math.Min(v, d[p - 1] + 3); v = Math.Min(v, d[p - w] + 3);
                    v = Math.Min(v, d[p - w - 1] + 4); v = Math.Min(v, d[p - w + 1] + 4);
                    d[p] = v;
                }
            for (int y = h - 2; y >= 0; y--)
                for (int x = w - 2; x >= 1; x--)
                {
                    int p = y * w + x;
                    if (d[p] == 0) continue;
                    int v = d[p];
                    v = Math.Min(v, d[p + 1] + 3); v = Math.Min(v, d[p + w] + 3);
                    v = Math.Min(v, d[p + w + 1] + 4); v = Math.Min(v, d[p + w - 1] + 4);
                    d[p] = v;
                }
            int[] best = new int[labelCount];
            argMax = new int[labelCount];
            for (int i = 0; i < labelCount; i++) { best[i] = -1; argMax[i] = -1; }
            for (int p = 0; p < n; p++)
            {
                int l = labels[p];
                if (d[p] > best[l]) { best[l] = d[p]; argMax[l] = p; }
            }
            return best;
        }

        private static int Find(int[] parent, int a)
        {
            while (parent[a] != a) { parent[a] = parent[parent[a]]; a = parent[a]; }
            return a;
        }

        /// <summary>Merge specks and 1-2 px slivers into the neighbour they share the most border with.
        /// Returns true if anything merged.</summary>
        internal static bool MergeSmall(int[] labels, byte[] g, int w, int h, double minArea)
        {
            int k = Compact(labels, w, h);
            int[] area = new int[k];
            foreach (int l in labels) area[l]++;
            int[] arg;
            int[] maxd = MaxDistance(labels, w, h, k, out arg);
            Dictionary<long, Pair> adj = Adjacency(labels, g, w, h, 3);
            int[] bestN = new int[k], bestC = new int[k];
            for (int i = 0; i < k; i++) bestN[i] = -1;
            foreach (Pair pr in adj.Values)
            {
                if (pr.Count > bestC[pr.A]) { bestC[pr.A] = pr.Count; bestN[pr.A] = pr.B; }
                if (pr.Count > bestC[pr.B]) { bestC[pr.B] = pr.Count; bestN[pr.B] = pr.A; }
            }
            int bgLabel = labels[0];
            int[] parent = new int[k];
            for (int i = 0; i < k; i++) parent[i] = i;
            bool any = false;
            for (int i = 0; i < k; i++)
            {
                if (i == bgLabel || bestN[i] < 0) continue;
                bool small = area[i] < minArea || maxd[i] <= 3;       // speck, or at most ~2 px wide
                if (!small) continue;
                // merge the smaller into the larger so chains do not swallow big regions
                int a = Find(parent, i), b = Find(parent, bestN[i]);
                if (a == b) continue;
                parent[a] = b;
                any = true;
            }
            if (!any) return false;
            for (int p = 0; p < labels.Length; p++) labels[p] = Find(parent, labels[p]);
            // keep the background id stable as the root of its set
            return true;
        }

        /// <summary>
        /// Merge neighbours whose border is a gradual change (shading bands, glows, soft highlights inside one shape)
        /// rather than a crisp edge. A crisp (anti-aliased) edge finishes its whole change within a pixel or two, so
        /// its one-pixel step is about half of the change over a few pixels on each side; shading and glows keep
        /// changing, so the one-pixel step is a small share of it. The window widens and the limit tightens by
        /// edgeScale (how much the source was enlarged, which widens crisp edges). Borders whose total change is
        /// under 4 grey levels are gradual too (gentle gradients, where 8-bit tones always step by at least 1).
        /// The background never merges this way, so a soft shadow does not swallow a shape.
        /// </summary>
        private static void MergeSoft(int[] labels, byte[] g, int w, int h, double edgeScale)
        {
            int k = Compact(labels, w, h);
            double scale = Math.Max(1.0, edgeScale);
            int span = Math.Max(3, (int)Math.Ceiling(3 * scale));
            Dictionary<long, Pair> adj = Adjacency(labels, g, w, h, span);
            int bgLabel = labels[0];
            int[] parent = new int[k];
            for (int i = 0; i < k; i++) parent[i] = i;
            double limit = SoftRatio / scale;
            foreach (Pair pr in adj.Values)
            {
                if (pr.A == bgLabel || pr.B == bgLabel) continue;
                double step = pr.SumStep / (double)pr.Count, total = pr.SumSpan / (double)pr.Count;
                bool soft = total < 4.0 || step / total < limit;
                if (!soft) continue;
                int a = Find(parent, pr.A), b = Find(parent, pr.B);
                if (a != b) parent[a] = b;
            }
            for (int p = 0; p < labels.Length; p++) labels[p] = Find(parent, labels[p]);
        }

        /// <summary>RegionMap from final labels (already compact, in scan order).</summary>
        internal static RegionMap BuildMap(int[] labels, byte[] g, int w, int h)
        {
            int k = 0;
            foreach (int l in labels) if (l + 1 > k) k = l + 1;
            RegionMap map = new RegionMap();
            map.Width = w;
            map.Height = h;
            map.Labels = labels;
            map.Regions = new List<RegionInfo>(k);
            long[] sum = new long[k];
            int[] area = new int[k], minX = new int[k], minY = new int[k], maxX = new int[k], maxY = new int[k];
            for (int i = 0; i < k; i++) { minX[i] = int.MaxValue; minY[i] = int.MaxValue; maxX[i] = -1; maxY[i] = -1; }
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int p = y * w + x, l = labels[p];
                    sum[l] += g[p]; area[l]++;
                    if (x < minX[l]) minX[l] = x; if (x > maxX[l]) maxX[l] = x;
                    if (y < minY[l]) minY[l] = y; if (y > maxY[l]) maxY[l] = y;
                }
            int[] arg;
            int[] maxd = MaxDistance(labels, w, h, k, out arg);
            for (int i = 0; i < k; i++)
            {
                RegionInfo ri = new RegionInfo();
                ri.Id = i;
                ri.Area = area[i];
                ri.Tone = (byte)(area[i] > 0 ? (sum[i] + area[i] / 2) / area[i] : 255);
                ri.IsInk = ri.Tone < 128;
                ri.Bounds = area[i] > 0 ? new Rectangle(minX[i], minY[i], maxX[i] - minX[i] + 1, maxY[i] - minY[i] + 1) : Rectangle.Empty;
                ri.Interior = arg[i] >= 0 ? new Point(arg[i] % w, arg[i] / w) : new Point(minX[i], minY[i]);
                ri.MaxWidthPx = (float)(2.0 * maxd[i] / 3.0 + 1.0);
                ri.ParentId = -1;
                map.Regions.Add(ri);
            }

            // depth: breadth-first from the background over shared borders; parent = longest border one step closer
            Dictionary<long, Pair> adj = Adjacency(labels, g, w, h, 3);
            List<int>[] nb = new List<int>[k];
            Dictionary<long, int> border = new Dictionary<long, int>();
            for (int i = 0; i < k; i++) nb[i] = new List<int>();
            foreach (Pair pr in adj.Values)
            {
                nb[pr.A].Add(pr.B); nb[pr.B].Add(pr.A);
                border[((long)pr.A << 32) | (uint)pr.B] = pr.Count;
            }
            int[] depth = new int[k];
            for (int i = 0; i < k; i++) depth[i] = -1;
            Queue<int> q = new Queue<int>();
            depth[0] = 0;
            q.Enqueue(0);
            int maxDepth = 0;
            while (q.Count > 0)
            {
                int r = q.Dequeue();
                foreach (int s in nb[r])
                    if (depth[s] < 0) { depth[s] = depth[r] + 1; if (depth[s] > maxDepth) maxDepth = depth[s]; q.Enqueue(s); }
            }
            for (int i = 0; i < k; i++)
            {
                if (depth[i] < 0) depth[i] = 1;          // not reachable (cannot happen with a margin): treat as a top shape
                map.Regions[i].Depth = depth[i];
                if (i == 0) continue;
                int best = -1, bestCount = -1;
                foreach (int s in nb[i])
                {
                    if (depth[s] != depth[i] - 1) continue;
                    int c = border[((long)Math.Min(i, s) << 32) | (uint)Math.Max(i, s)];
                    if (c > bestCount || (c == bestCount && s < best)) { bestCount = c; best = s; }
                }
                map.Regions[i].ParentId = best >= 0 ? best : 0;
            }
            for (int i = 1; i < k; i++) map.Regions[map.Regions[i].ParentId].Children.Add(i);
            map.MaxDepth = maxDepth;
            return map;
        }

        private static int[] Histogram(GrayImage g)
        {
            int[] hist = new int[256];
            foreach (byte v in g.Pixels) hist[v]++;
            return hist;
        }

        private static int Clamp(int v, int size)
        {
            return v < 0 ? 0 : (v >= size ? size - 1 : v);
        }
    }
}
