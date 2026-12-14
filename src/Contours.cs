// Contours.cs - OWNER: lead (Opus). Outlines of a mask as closed polylines (for marching-ants display).
//
// Method: every side of a true pixel that faces a false pixel (or the image edge) is a unit "crack" edge on
// the pixel-corner grid, directed so the material is on its right (y points down). Outer outlines then run
// clockwise on screen and holes counter-clockwise. At a saddle corner (two true pixels touching only
// diagonally) two edges leave the corner; taking the left turn keeps diagonal pixels in one outline, which
// matches the 8-connected ink used everywhere else. Each closed walk becomes one polyline, keeping only the
// corners where the direction changes.
using System;
using System.Collections.Generic;
using System.Drawing;

namespace LaserLayer
{
    public static class Contours
    {
        // directions: 0 right (+x), 1 down (+y), 2 left (-x), 3 up (-y)
        private static readonly int[] Dx = { 1, 0, -1, 0 };
        private static readonly int[] Dy = { 0, 1, 0, -1 };

        /// <summary>
        /// Closed outlines of every true area of m, following pixel edges, in pixel-corner coordinates
        /// (a single pixel at (3,4) gives the square (3,4)-(4,4)-(4,5)-(3,5)). Outer outlines run clockwise on
        /// screen, hole outlines counter-clockwise. Diagonal-touching pixels count as connected (8-connected
        /// material). Straight runs are collapsed to their end points. Draw them scaled by the view zoom.
        /// </summary>
        public static List<PointF[]> Trace(Mask m)
        {
            List<PointF[]> result = new List<PointF[]>();
            if (m == null) return result;
            int w = m.Width, h = m.Height;
            int vw = w + 1;                       // vertex grid is (w+1) x (h+1)
            byte[] outEdges = new byte[vw * (h + 1)];   // bit d: an edge leaves this vertex in direction d
            bool[] b = m.Bits;
            bool any = false;

            for (int y = 0; y < h; y++)
            {
                int row = y * w;
                for (int x = 0; x < w; x++)
                {
                    if (!b[row + x]) continue;
                    any = true;
                    if (y == 0 || !b[row - w + x]) outEdges[y * vw + x] |= 1;                 // top: (x,y) -> (x+1,y) right
                    if (x == w - 1 || !b[row + x + 1]) outEdges[y * vw + x + 1] |= 2;         // right: (x+1,y) -> (x+1,y+1) down
                    if (y == h - 1 || !b[row + w + x]) outEdges[(y + 1) * vw + x + 1] |= 4;   // bottom: (x+1,y+1) -> (x,y+1) left
                    if (x == 0 || !b[row + x - 1]) outEdges[(y + 1) * vw + x] |= 8;           // left: (x,y+1) -> (x,y) up
                }
            }
            if (!any) return result;

            List<PointF> pts = new List<PointF>();
            for (int start = 0; start < outEdges.Length; start++)
            {
                while (outEdges[start] != 0)
                {
                    // Walk one closed loop. Every vertex has as many edges in as out, so the walk can only end
                    // back at the start (a saddle start vertex may be passed twice: that gives two loops, which
                    // is fine for drawing).
                    int d = FirstBit(outEdges[start]);
                    int vx = start % vw, vy = start / vw;
                    int v = start;
                    pts.Clear();
                    int prevDir = -1;
                    while (true)
                    {
                        outEdges[v] &= (byte)~(1 << d);
                        if (d != prevDir) pts.Add(new PointF(vx, vy));   // a corner: the direction changes here
                        prevDir = d;
                        vx += Dx[d]; vy += Dy[d];
                        v = vy * vw + vx;
                        if (v == start) break;
                        byte opts = outEdges[v];
                        if (opts == 0) break;                              // cannot happen for a valid mask
                        d = NextDir(opts, d);
                    }
                    if (pts.Count >= 3) result.Add(SimplifyClosed(pts));
                }
            }
            return result;
        }

        /// <summary>Pick the next direction at a vertex: the only one, or at a saddle the left turn.</summary>
        private static int NextDir(byte opts, int cameFrom)
        {
            int left = (cameFrom + 3) & 3, straight = cameFrom, right = (cameFrom + 1) & 3;
            if ((opts & (1 << left)) != 0) return left;
            if ((opts & (1 << straight)) != 0) return straight;
            if ((opts & (1 << right)) != 0) return right;
            return FirstBit(opts);
        }

        private static int FirstBit(byte v)
        {
            for (int i = 0; i < 4; i++) if ((v & (1 << i)) != 0) return i;
            return 0;
        }

        /// <summary>Remove points that lie on a straight line between their neighbours (including across the
        /// wrap-around of the closed loop).</summary>
        private static PointF[] SimplifyClosed(List<PointF> pts)
        {
            List<PointF> o = new List<PointF>(pts.Count);
            int n = pts.Count;
            for (int i = 0; i < n; i++)
            {
                PointF a = pts[(i + n - 1) % n], p = pts[i], c = pts[(i + 1) % n];
                float cross = (p.X - a.X) * (c.Y - p.Y) - (p.Y - a.Y) * (c.X - p.X);
                if (Math.Abs(cross) > 1e-6f) o.Add(p);
            }
            if (o.Count < 3) return pts.ToArray();
            return o.ToArray();
        }
    }
}
