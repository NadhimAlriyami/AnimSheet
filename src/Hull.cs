// AnimSheet - Designed by Nadhim Al.riyami
// Low-vertex convex outline that always contains every visible pixel and stays inside the sprite rect.
using System;
using System.Collections.Generic;

namespace AnimSheet
{
    static class Hull
    {
        struct P { public double X, Y; public P(double x, double y) { X = x; Y = y; } }
        static double Cross(P o, P a, P b) { return (a.X - o.X) * (b.Y - o.Y) - (a.Y - o.Y) * (b.X - o.X); }

        /// <summary>Returns x,y pairs in trimmed-rect pixel coordinates (y down), or null.</summary>
        public static double[] Convex(byte[] px, int w, int tx, int ty, int tw, int th, int thr, int maxVerts)
        {
            // y-up working space: Y = th - y. Corners of the leftmost / rightmost visible pixel of every row.
            List<P> pts = new List<P>();
            for (int y = 0; y < th; y++)
            {
                int row = ((ty + y) * w + tx) * 4, l = -1, r = -1;
                for (int x = 0; x < tw; x++) if (px[row + x * 4 + 3] > thr) { if (l < 0) l = x; r = x; }
                if (l < 0) continue;
                pts.Add(new P(l, th - y)); pts.Add(new P(l, th - y - 1)); pts.Add(new P(r + 1, th - y)); pts.Add(new P(r + 1, th - y - 1));
            }
            if (pts.Count < 3) return null;
            pts.Sort(delegate(P a, P b) { int c = a.X.CompareTo(b.X); return c != 0 ? c : a.Y.CompareTo(b.Y); });
            List<P> h = new List<P>();
            for (int pass = 0; pass < 2; pass++)
            {
                int start = h.Count;
                for (int k = 0; k < pts.Count; k++)
                {
                    P p = pts[pass == 0 ? k : pts.Count - 1 - k];
                    while (h.Count >= start + 2 && Cross(h[h.Count - 2], h[h.Count - 1], p) <= 0) h.RemoveAt(h.Count - 1);
                    h.Add(p);
                }
                h.RemoveAt(h.Count - 1);
            }
            if (h.Count < 3) return null;
            // reduce: replace an edge by extending its two neighbours, choosing the smallest added area
            while (h.Count > maxVerts)
            {
                int n = h.Count, best = -1; double bestArea = double.MaxValue; P bestQ = new P();
                for (int i = 0; i < n; i++)
                {
                    P a0 = h[(i - 1 + n) % n], a1 = h[i], b0 = h[(i + 1) % n], b1 = h[(i + 2) % n];
                    double d1x = a1.X - a0.X, d1y = a1.Y - a0.Y, d2x = b1.X - b0.X, d2y = b1.Y - b0.Y;
                    double den = d1x * d2y - d1y * d2x;
                    if (Math.Abs(den) < 1e-9) continue;
                    double t = ((b0.X - a1.X) * d2y - (b0.Y - a1.Y) * d2x) / den;
                    if (t < 0) continue;
                    P q = new P(a1.X + d1x * t, a1.Y + d1y * t);
                    if ((q.X - b0.X) * d2x + (q.Y - b0.Y) * d2y > 1e-9) continue;   // q must come before b0 on the next edge's line
                    if (Cross(a1, b0, q) > 0) continue;      // must lie outside the edge (convex, CCW)
                    double area = Math.Abs(Cross(a1, b0, q)) / 2;
                    if (area < bestArea) { bestArea = area; best = i; bestQ = q; }
                }
                if (best < 0) break;
                int j = (best + 1) % n;
                h[best] = bestQ;
                h.RemoveAt(j);
            }
            // keep it inside the rect (never samples neighbouring sprites); clipping a convex polygon keeps it convex
            h = Clip(h, 0, true, true); h = Clip(h, tw, true, false); h = Clip(h, 0, false, true); h = Clip(h, th, false, false);
            if (h.Count < 3) return null;
            double[] r2 = new double[h.Count * 2];
            for (int i = 0; i < h.Count; i++) { r2[i * 2] = h[i].X; r2[i * 2 + 1] = th - h[i].Y; }
            return r2;
        }

        static List<P> Clip(List<P> poly, double v, bool isX, bool keepGreater)
        {
            List<P> o = new List<P>();
            for (int i = 0; i < poly.Count; i++)
            {
                P a = poly[i], b = poly[(i + 1) % poly.Count];
                double av = isX ? a.X : a.Y, bv = isX ? b.X : b.Y;
                bool ain = keepGreater ? av >= v : av <= v, bin = keepGreater ? bv >= v : bv <= v;
                if (ain) o.Add(a);
                if (ain != bin)
                {
                    double t = (v - av) / (bv - av);
                    o.Add(new P(a.X + (b.X - a.X) * t, a.Y + (b.Y - a.Y) * t));
                }
            }
            return o;
        }
    }
}
