// Regions.cs - OWNER: agent B. Connected regions and their nesting.
// Iterative algorithms only (explicit stacks/queues) - no recursion. 4000x4000 must take < 2 s.
using System;
using System.Collections.Generic;
using System.Drawing;

namespace LaserLayer
{
    public static class Regions
    {
        private static readonly int[] Ndx = new int[] { 0, 0, -1, 1, -1, 1, -1, 1 };
        private static readonly int[] Ndy = new int[] { -1, 1, 0, 0, -1, -1, 1, 1 };

        /// <summary>
        /// Label every pixel of ink (true = ink). Ink regions are 8-connected, paper regions 4-connected.
        /// Region ids are assigned in scan order of each region's first pixel, so region 0 is the region
        /// containing pixel (0,0) (callers guarantee it is paper). Regions[i].Id == i.
        /// Depth: breadth-first over region adjacency (two regions are adjacent if any 4-neighbour pixel pair
        /// has those two labels) starting at region 0 with Depth 0.
        /// ParentId = the adjacent region with Depth - 1 (unique with this 8/4 connectivity pair; if several,
        /// take the lowest id); -1 for region 0. Children = ids whose ParentId is this id, ascending.
        /// Area and Bounds per region. Interior = the pixel of the region with the largest chamfer (3-4) distance
        /// to the nearest pixel with a different label (pixels outside the image count as different);
        /// ties -> first in scan order. MaxDepth = max Depth.
        /// </summary>
        public static RegionMap Label(Mask ink)
        {
            int w = ink.Width, h = ink.Height, n = w * h;
            bool[] bits = ink.Bits;
            int[] labels = new int[n];
            for (int i = 0; i < n; i++) labels[i] = -1;
            int[] stack = new int[n];
            List<RegionInfo> regions = new List<RegionInfo>();

            for (int s = 0; s < n; s++)
            {
                if (labels[s] >= 0) continue;
                bool isInk = bits[s];
                int id = regions.Count;
                int nk = isInk ? 8 : 4;
                int sp = 0;
                stack[sp++] = s;
                labels[s] = id;
                int area = 0, minX = w, maxX = -1, minY = h, maxY = -1;
                while (sp > 0)
                {
                    int p = stack[--sp];
                    area++;
                    int y = p / w;
                    int x = p - y * w;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                    for (int k = 0; k < nk; k++)
                    {
                        int nx = x + Ndx[k], ny = y + Ndy[k];
                        if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;
                        int q = ny * w + nx;
                        if (labels[q] < 0 && bits[q] == isInk)
                        {
                            labels[q] = id;
                            stack[sp++] = q;
                        }
                    }
                }
                RegionInfo ri = new RegionInfo();
                ri.Id = id;
                ri.IsInk = isInk;
                ri.Area = area;
                ri.Bounds = new Rectangle(minX, minY, maxX - minX + 1, maxY - minY + 1);
                ri.ParentId = -1;
                ri.Depth = -1;
                ri.Interior = new Point(minX, minY);
                regions.Add(ri);
            }
            int rc = regions.Count;

            // Adjacency (4-neighbour pairs of different labels).
            HashSet<long> pairs = new HashSet<long>();
            long lastR = -1, lastD = -1;
            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    int i = row + x;
                    int l = labels[i];
                    if (x + 1 < w)
                    {
                        int r = labels[i + 1];
                        if (r != l)
                        {
                            long key = l < r ? ((long)l << 32) | (uint)r : ((long)r << 32) | (uint)l;
                            if (key != lastR) { pairs.Add(key); lastR = key; }
                        }
                    }
                    if (y + 1 < h)
                    {
                        int d = labels[i + w];
                        if (d != l)
                        {
                            long key = l < d ? ((long)l << 32) | (uint)d : ((long)d << 32) | (uint)l;
                            if (key != lastD) { pairs.Add(key); lastD = key; }
                        }
                    }
                }
            }
            int[] deg = new int[rc + 1];
            foreach (long key in pairs)
            {
                deg[(int)(key >> 32)]++;
                deg[(int)(key & 0xFFFFFFFFL)]++;
            }
            int[] start = new int[rc + 1];
            for (int i = 0; i < rc; i++) start[i + 1] = start[i] + deg[i];
            int[] fill = new int[rc];
            int[] adj = new int[start[rc]];
            foreach (long key in pairs)
            {
                int a = (int)(key >> 32), b = (int)(key & 0xFFFFFFFFL);
                adj[start[a] + fill[a]++] = b;
                adj[start[b] + fill[b]++] = a;
            }

            // BFS depth from region 0.
            int[] queue = new int[rc];
            int qh = 0, qt = 0;
            regions[0].Depth = 0;
            queue[qt++] = 0;
            int maxDepth = 0;
            while (qh < qt)
            {
                int u = queue[qh++];
                int du = regions[u].Depth;
                for (int e = start[u]; e < start[u + 1]; e++)
                {
                    int v = adj[e];
                    if (regions[v].Depth < 0)
                    {
                        regions[v].Depth = du + 1;
                        if (du + 1 > maxDepth) maxDepth = du + 1;
                        queue[qt++] = v;
                    }
                }
            }
            for (int i = 1; i < rc; i++)
            {
                RegionInfo ri = regions[i];
                if (ri.Depth < 0) { ri.Depth = 0; continue; } // cannot happen for a connected image
                int bestParent = -1;
                for (int e = start[i]; e < start[i + 1]; e++)
                {
                    int v = adj[e];
                    if (regions[v].Depth == ri.Depth - 1 && (bestParent < 0 || v < bestParent)) bestParent = v;
                }
                ri.ParentId = bestParent;
            }
            for (int i = 1; i < rc; i++)
            {
                int p = regions[i].ParentId;
                if (p >= 0) regions[p].Children.Add(i);
            }

            // Interior: 3-4 chamfer distance to a pixel of a different label. Reuse the stack buffer.
            int[] dist = stack;
            const int Inf = 1 << 29;
            for (int i = 0; i < n; i++) dist[i] = Inf;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    int l = labels[i];
                    int best = Inf, c, q;
                    if (x == 0 || y == 0) c = 4; else { q = i - w - 1; c = labels[q] != l ? 4 : dist[q] + 4; }
                    if (c < best) best = c;
                    if (y == 0) c = 3; else { q = i - w; c = labels[q] != l ? 3 : dist[q] + 3; }
                    if (c < best) best = c;
                    if (y == 0 || x == w - 1) c = 4; else { q = i - w + 1; c = labels[q] != l ? 4 : dist[q] + 4; }
                    if (c < best) best = c;
                    if (x == 0) c = 3; else { q = i - 1; c = labels[q] != l ? 3 : dist[q] + 3; }
                    if (c < best) best = c;
                    dist[i] = best;
                }
            }
            for (int y = h - 1; y >= 0; y--)
            {
                for (int x = w - 1; x >= 0; x--)
                {
                    int i = y * w + x;
                    int l = labels[i];
                    int best = dist[i], c, q;
                    if (x == w - 1 || y == h - 1) c = 4; else { q = i + w + 1; c = labels[q] != l ? 4 : dist[q] + 4; }
                    if (c < best) best = c;
                    if (y == h - 1) c = 3; else { q = i + w; c = labels[q] != l ? 3 : dist[q] + 3; }
                    if (c < best) best = c;
                    if (y == h - 1 || x == 0) c = 4; else { q = i + w - 1; c = labels[q] != l ? 4 : dist[q] + 4; }
                    if (c < best) best = c;
                    if (x == w - 1) c = 3; else { q = i + 1; c = labels[q] != l ? 3 : dist[q] + 3; }
                    if (c < best) best = c;
                    dist[i] = best;
                }
            }
            int[] bestD = new int[rc];
            for (int i = 0; i < rc; i++) bestD[i] = -1;
            for (int y = 0; y < h; y++)
            {
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    int l = labels[i];
                    if (dist[i] > bestD[l])
                    {
                        bestD[l] = dist[i];
                        regions[l].Interior = new Point(x, y);
                    }
                }
            }

            RegionMap map = new RegionMap();
            map.Width = w;
            map.Height = h;
            map.Labels = labels;
            map.Regions = regions;
            map.MaxDepth = maxDepth;
            return map;
        }

        /// <summary>
        /// Bounding box of all ink pixels that belong to 8-connected ink components with Area &gt;= minArea.
        /// Returns Rectangle.Empty if there are none. (Used to auto-crop the design and ignore JPG specks.)
        /// </summary>
        public static Rectangle InkBounds(Mask ink, int minArea)
        {
            Rectangle r;
            Components(ink, minArea, out r);
            return r;
        }

        /// <summary>Number of 8-connected true components in m.</summary>
        public static int CountComponents(Mask m)
        {
            Rectangle r;
            return Components(m, 1, out r);
        }

        private static int Components(Mask m, int minArea, out Rectangle bounds)
        {
            int w = m.Width, h = m.Height, n = w * h;
            bool[] bits = m.Bits;
            bool[] seen = new bool[n];
            int[] stack = new int[n];
            int count = 0;
            int uMinX = int.MaxValue, uMinY = int.MaxValue, uMaxX = -1, uMaxY = -1;
            for (int s = 0; s < n; s++)
            {
                if (!bits[s] || seen[s]) continue;
                int sp = 0;
                stack[sp++] = s;
                seen[s] = true;
                int area = 0, minX = w, maxX = -1, minY = h, maxY = -1;
                while (sp > 0)
                {
                    int p = stack[--sp];
                    area++;
                    int y = p / w;
                    int x = p - y * w;
                    if (x < minX) minX = x;
                    if (x > maxX) maxX = x;
                    if (y < minY) minY = y;
                    if (y > maxY) maxY = y;
                    for (int k = 0; k < 8; k++)
                    {
                        int nx = x + Ndx[k], ny = y + Ndy[k];
                        if (nx < 0 || nx >= w || ny < 0 || ny >= h) continue;
                        int q = ny * w + nx;
                        if (bits[q] && !seen[q]) { seen[q] = true; stack[sp++] = q; }
                    }
                }
                if (area >= minArea)
                {
                    count++;
                    if (minX < uMinX) uMinX = minX;
                    if (minY < uMinY) uMinY = minY;
                    if (maxX > uMaxX) uMaxX = maxX;
                    if (maxY > uMaxY) uMaxY = maxY;
                }
            }
            bounds = count == 0 ? Rectangle.Empty : new Rectangle(uMinX, uMinY, uMaxX - uMinX + 1, uMaxY - uMinY + 1);
            return count;
        }
    }
}
