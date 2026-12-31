// AnimSheet - Designed by Nadhim Al.riyami
// Tight collider outlines: traces every visible piece (and its holes) along pixel edges, then simplifies.
using System;
using System.Collections.Generic;

namespace AnimSheet
{
    static class Collider
    {
        /// <summary>Paths (x,y pairs, trimmed-rect pixels, y down). Outer paths run clockwise on screen, holes the other way.</summary>
        public static List<double[]> Tight(byte[] px, int w, int tx, int ty, int tw, int th, int thr, double tol, int minArea, bool holes)
        {
            List<double[]> res = new List<double[]>();
            if (px == null || tw <= 0 || th <= 0) return res;
            Func<int, int, bool> In = delegate(int x, int y)
            {
                if (x < 0 || y < 0 || x >= tw || y >= th) return false;
                return px[((ty + y) * w + tx + x) * 4 + 3] > thr;
            };
            // directed boundary edges, inside on the right (clockwise around solid areas, screen coordinates)
            int vw = tw + 1;
            List<int> ex = new List<int>(), ey = new List<int>(), edx = new List<int>(), edy = new List<int>();
            for (int y = 0; y < th; y++)
                for (int x = 0; x < tw; x++)
                {
                    if (!In(x, y)) continue;
                    if (!In(x, y - 1)) { ex.Add(x); ey.Add(y); edx.Add(1); edy.Add(0); }
                    if (!In(x + 1, y)) { ex.Add(x + 1); ey.Add(y); edx.Add(0); edy.Add(1); }
                    if (!In(x, y + 1)) { ex.Add(x + 1); ey.Add(y + 1); edx.Add(-1); edy.Add(0); }
                    if (!In(x - 1, y)) { ex.Add(x); ey.Add(y + 1); edx.Add(0); edy.Add(-1); }
                }
            int n = ex.Count;
            if (n == 0) return res;
            // up to two outgoing edges per vertex
            int[] out1 = new int[vw * (th + 1)], out2 = new int[vw * (th + 1)];
            for (int i = 0; i < out1.Length; i++) out1[i] = out2[i] = -1;
            for (int i = 0; i < n; i++) { int k = ey[i] * vw + ex[i]; if (out1[k] < 0) out1[k] = i; else out2[k] = i; }
            bool[] used = new bool[n];
            for (int s = 0; s < n; s++)
            {
                if (used[s]) continue;
                List<double> pts = new List<double>();
                int e = s, guard = 0;
                while (!used[e] && guard++ < n + 4)
                {
                    used[e] = true;
                    int nx = ex[e] + edx[e], ny = ey[e] + edy[e], k = ny * vw + nx;
                    int a = out1[k], b = out2[k], next = -1;
                    if (a >= 0 && b >= 0)
                    {   // diagonal touch: turn right (keeps pieces that only touch at a corner apart)
                        int rx = -edy[e], ry = edx[e];
                        next = (edx[a] == rx && edy[a] == ry) ? a : (edx[b] == rx && edy[b] == ry) ? b : (!used[a] ? a : b);
                    }
                    else next = a >= 0 ? a : b;
                    if (next < 0) break;
                    if (edx[next] != edx[e] || edy[next] != edy[e]) { pts.Add(nx); pts.Add(ny); }
                    e = next;
                }
                if (pts.Count < 6) continue;
                double area = Area(pts);
                if (Math.Abs(area) < Math.Max(1, minArea)) continue;
                if (area < 0 && !holes) continue;
                double[] simple = Simplify(pts, tol);
                if (simple.Length >= 6) res.Add(simple);
            }
            // biggest first
            res.Sort(delegate(double[] p, double[] q) { return Math.Abs(Area(q)).CompareTo(Math.Abs(Area(p))); });
            return res;
        }

        static double Area(IList<double> p)
        {
            double a = 0; int m = p.Count / 2;
            for (int i = 0; i < m; i++) { int j = (i + 1) % m; a += p[i * 2] * p[j * 2 + 1] - p[j * 2] * p[i * 2 + 1]; }
            return a / 2;
        }

        /// <summary>Douglas–Peucker on a closed loop.</summary>
        static double[] Simplify(List<double> p, double tol)
        {
            int m = p.Count / 2;
            if (tol <= 0 || m <= 4) return p.ToArray();
            // split at the two points farthest apart
            int far = 0; double best = -1;
            for (int i = 1; i < m; i++) { double d = Sq(p[0] - p[i * 2]) + Sq(p[1] - p[i * 2 + 1]); if (d > best) { best = d; far = i; } }
            bool[] keep = new bool[m]; keep[0] = keep[far] = true;
            Dp(p, 0, far, tol * tol, keep, m); Dp(p, far, m, tol * tol, keep, m);
            List<double> o = new List<double>();
            for (int i = 0; i < m; i++) if (keep[i]) { o.Add(p[i * 2]); o.Add(p[i * 2 + 1]); }
            return o.ToArray();
        }

        static double Sq(double v) { return v * v; }

        static void Dp(List<double> p, int a, int b, double tol2, bool[] keep, int m)
        {
            if (b - a < 2) return;
            double ax = p[a * 2], ay = p[a * 2 + 1], bx = p[(b % m) * 2], by = p[(b % m) * 2 + 1];
            double dx = bx - ax, dy = by - ay, len2 = dx * dx + dy * dy;
            int idx = -1; double max = -1;
            for (int i = a + 1; i < b; i++)
            {
                double px = p[i * 2], py = p[i * 2 + 1], d;
                if (len2 < 1e-12) d = Sq(px - ax) + Sq(py - ay);
                else { double c = (dx * (py - ay) - dy * (px - ax)); d = c * c / len2; }
                if (d > max) { max = d; idx = i; }
            }
            if (max > tol2) { keep[idx] = true; Dp(p, a, idx, tol2, keep, m); Dp(p, idx, b, tol2, keep, m); }
        }
    }
}
