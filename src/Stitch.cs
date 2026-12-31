// AnimSheet - Designed by Nadhim Al.riyami
// Stitch Textures: joins image pieces laid out in a grid into one texture with invisible joins.
// Streams the output row by row (only two rows of pieces in memory), so 20k × 20k results are fine.
using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Text.RegularExpressions;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AnimSheet
{
    class StitchPiece
    {
        public string Path; public int R, C, W, H;
        public byte[] Px; public int PW, PH;          // pixels while loaded (PW×PH, maybe scaled)
        public byte[][] Lut;                          // colour match per channel (B, G, R)
    }

    class StitchSettings
    {
        public int Order;                 // 0 name row by row, 1 name column by column, 2 numbers row,col, 3 numbers x,y
        public int Cols = 0;              // 0 = auto
        public int OverlapMode;           // 0 none, 1 manual, 2 auto-detected
        public int OverX = 64, OverY = 64;
        public int[] AutoX, AutoY;        // per column / row boundary (full-res px) from Detect
        public int Method;                // 0 best seam + feather, 1 feather (cross-fade)
        public int Feather = 24;
        public int Soften = 64;           // zero-overlap joins: tone ramp width (px)
        public bool ColorMatch = true; public int Strength = 100;
        public int MaxSearchPct = 35;
        public bool Fast;
    }

    /// <summary>The stitching engine. Works at any scale: the preview runs it on small copies of the pieces.</summary>
    class Stitcher
    {
        public StitchPiece[,] Grid; public int Rows, Cols;
        public int[] ColW, RowH, Ox, Oy, ColX, RowY; public int W, H;
        public StitchSettings S; public double Scale = 1;
        public Func<StitchPiece, double, byte[]> Loader;   // returns BGRA at the given scale, sets PW/PH
        public bool ShowJoins;
        public volatile bool Cancel;
        public float[][] Gains;   // per piece index (R*Cols+C): B, G, R gain

        public static List<StitchPiece> Arrange(List<StitchPiece> pieces, StitchSettings s, out int rows, out int cols)
        {
            List<StitchPiece> list = new List<StitchPiece>(pieces);
            list.Sort(delegate(StitchPiece a, StitchPiece b) { return Project.Natural(System.IO.Path.GetFileName(a.Path), System.IO.Path.GetFileName(b.Path)); });
            int n = list.Count; rows = cols = 0;
            if (n == 0) return list;
            if (s.Order >= 2)
            {
                bool ok = true; int mr = int.MaxValue, mc = int.MaxValue;
                foreach (StitchPiece p in list)
                {
                    MatchCollection m = Regex.Matches(System.IO.Path.GetFileNameWithoutExtension(p.Path), @"\d+");
                    if (m.Count < 2) { ok = false; break; }
                    int a = int.Parse(m[m.Count - 2].Value), b = int.Parse(m[m.Count - 1].Value);
                    if (s.Order == 2) { p.R = a; p.C = b; } else { p.C = a; p.R = b; }
                    mr = Math.Min(mr, p.R); mc = Math.Min(mc, p.C);
                }
                if (ok)
                {
                    foreach (StitchPiece p in list) { p.R -= mr; p.C -= mc; rows = Math.Max(rows, p.R + 1); cols = Math.Max(cols, p.C + 1); }
                    return list;
                }
            }
            cols = s.Cols > 0 ? Math.Min(s.Cols, n) : Math.Max(1, (int)Math.Round(Math.Sqrt(n)));
            rows = (n + cols - 1) / cols;
            for (int i = 0; i < n; i++)
            {
                if (s.Order == 1) { list[i].C = i / rows; list[i].R = i % rows; }   // fill column by column
                else { list[i].R = i / cols; list[i].C = i % cols; }
            }
            return list;
        }

        public void Layout(List<StitchPiece> pieces, int rows, int cols)
        {
            Rows = rows; Cols = cols; Grid = new StitchPiece[rows, cols];
            foreach (StitchPiece p in pieces) if (p.R < rows && p.C < cols) Grid[p.R, p.C] = p;
            ColW = new int[cols]; RowH = new int[rows];
            for (int r = 0; r < rows; r++) for (int c = 0; c < cols; c++) if (Grid[r, c] != null) { ColW[c] = Math.Max(ColW[c], Sc(Grid[r, c].W)); RowH[r] = Math.Max(RowH[r], Sc(Grid[r, c].H)); }
            Ox = new int[Math.Max(0, cols - 1)]; Oy = new int[Math.Max(0, rows - 1)];
            for (int c = 0; c < cols - 1; c++) Ox[c] = Math.Min(Over(true, c), Math.Min(ColW[c], ColW[c + 1]) - 1);
            for (int r = 0; r < rows - 1; r++) Oy[r] = Math.Min(Over(false, r), Math.Min(RowH[r], RowH[r + 1]) - 1);
            for (int c = 0; c < Ox.Length; c++) Ox[c] = Math.Max(0, Ox[c]);
            for (int r = 0; r < Oy.Length; r++) Oy[r] = Math.Max(0, Oy[r]);
            ColX = new int[cols]; RowY = new int[rows];
            for (int c = 1; c < cols; c++) ColX[c] = ColX[c - 1] + ColW[c - 1] - Ox[c - 1];
            for (int r = 1; r < rows; r++) RowY[r] = RowY[r - 1] + RowH[r - 1] - Oy[r - 1];
            W = cols > 0 ? ColX[cols - 1] + ColW[cols - 1] : 0; H = rows > 0 ? RowY[rows - 1] + RowH[rows - 1] : 0;
        }

        int Sc(int v) { return Math.Max(1, (int)Math.Round(v * Scale)); }

        int Over(bool x, int i)
        {
            if (S.OverlapMode == 0) return 0;
            if (S.OverlapMode == 2) { int[] a = x ? S.AutoX : S.AutoY; if (a != null && i < a.Length) return (int)Math.Round(a[i] * Scale); return 0; }
            return (int)Math.Round((x ? S.OverX : S.OverY) * Scale);
        }

        // ------------------------------------------------------------------ pixel access

        void Px(StitchPiece p, int x, int y, out int b, out int g, out int r, out int a)
        {
            if (p == null || p.Px == null || x < 0 || y < 0 || x >= p.PW || y >= p.PH) { b = g = r = a = 0; return; }
            int i = (y * p.PW + x) * 4;
            if (p.Lut != null) { b = p.Lut[0][p.Px[i]]; g = p.Lut[1][p.Px[i + 1]]; r = p.Lut[2][p.Px[i + 2]]; }
            else { b = p.Px[i]; g = p.Px[i + 1]; r = p.Px[i + 2]; }
            a = p.Px[i + 3];
        }

        static int Diff(int b1, int g1, int r1, int a1, int b2, int g2, int r2, int a2)
        {
            if (a1 == 0 && a2 == 0) return 0;
            return Math.Abs(b1 - b2) + Math.Abs(g1 - g2) + Math.Abs(r1 - r2) + Math.Abs(a1 - a2);
        }

        static float T(int local, int path, int f)
        {
            if (f <= 0) return local >= path ? 1f : 0f;
            float t = (local - path) / (float)f + 0.5f;
            return t < 0 ? 0 : t > 1 ? 1 : t;
        }

        // ------------------------------------------------------------------ seams

        int[][][] vSeam;      // [r][c] path per local y (x within overlap)
        float[][][] vSoft;    // [r][c] zero-overlap tone difference per y (B,G,R)
        int[][] hSeam;        // [r] path per X (y within overlap)
        float[][] hSoft;      // [r] zero-overlap tone difference per X (B,G,R)

        int Fw(int o) { int f = (int)Math.Round(S.Feather * Scale); return S.Method == 1 ? o : Math.Min(f, Math.Max(0, o - 2)); }
        int SoftW() { return (int)Math.Round(S.Soften * Scale); }

        /// <summary>Minimum-error path through an overlap (cost[len, wide]); stays half a feather away from the edges.</summary>
        static int[] Dp(int[] cost, int len, int wide, int margin)
        {
            int[] path = new int[len];
            if (wide <= 1) return path;
            int lo = Math.Min(margin, (wide - 1) / 2), hi = Math.Max(lo, wide - 1 - margin);
            long[] acc = new long[wide], nxt = new long[wide];
            sbyte[] dir = new sbyte[len * wide];
            for (int x = 0; x < wide; x++) acc[x] = x < lo || x > hi ? long.MaxValue / 4 : cost[x];
            for (int y = 1; y < len; y++)
            {
                for (int x = 0; x < wide; x++)
                {
                    long best = acc[x]; sbyte d = 0;
                    if (x > 0 && acc[x - 1] < best) { best = acc[x - 1]; d = -1; }
                    if (x < wide - 1 && acc[x + 1] < best) { best = acc[x + 1]; d = 1; }
                    long c = x < lo || x > hi ? long.MaxValue / 4 : cost[y * wide + x];
                    nxt[x] = best + c; dir[y * wide + x] = d;
                }
                long[] t = acc; acc = nxt; nxt = t;
            }
            int bx = lo; for (int x = lo; x <= hi; x++) if (acc[x] < acc[bx]) bx = x;
            for (int y = len - 1; y >= 0; y--) { path[y] = bx; bx += dir[y * wide + bx]; if (bx < 0) bx = 0; if (bx >= wide) bx = wide - 1; }
            return path;
        }

        void RowSeams(int r)
        {
            vSeam[r] = new int[Math.Max(0, Cols - 1)][]; vSoft[r] = new float[Math.Max(0, Cols - 1)][];
            for (int c = 0; c < Cols - 1; c++)
            {
                StitchPiece A = Grid[r, c], B = Grid[r, c + 1];
                if (A == null || B == null) continue;
                int o = Ox[c], h = RowH[r];
                if (o > 0)
                {
                    int f = Fw(o);
                    if (S.Method == 1) { int[] p = new int[h]; for (int y = 0; y < h; y++) p[y] = o / 2; vSeam[r][c] = p; continue; }
                    int ax0 = ColX[c + 1] - ColX[c];
                    int[] cost = new int[h * o];
                    for (int y = 0; y < h; y++)
                        for (int x = 0; x < o; x++)
                        {
                            int b1, g1, r1, a1, b2, g2, r2, a2;
                            Px(A, ax0 + x, y, out b1, out g1, out r1, out a1); Px(B, x, y, out b2, out g2, out r2, out a2);
                            cost[y * o + x] = Diff(b1, g1, r1, a1, b2, g2, r2, a2);
                        }
                    vSeam[r][c] = Dp(cost, h, o, f / 2 + 1);
                }
                else if (S.Soften > 0)
                {
                    float[] d = new float[h * 3];
                    for (int y = 0; y < h; y++)
                    {
                        float[] sa = new float[3], sb = new float[3]; int na = 0, nb = 0;
                        for (int k = 1; k <= 3; k++)
                        {
                            int b1, g1, r1, a1; Px(A, A.PW - k, y, out b1, out g1, out r1, out a1);
                            if (a1 > 0) { sa[0] += b1; sa[1] += g1; sa[2] += r1; na++; }
                            int b2, g2, r2, a2; Px(B, k - 1, y, out b2, out g2, out r2, out a2);
                            if (a2 > 0) { sb[0] += b2; sb[1] += g2; sb[2] += r2; nb++; }
                        }
                        if (na > 0 && nb > 0) for (int ch = 0; ch < 3; ch++) d[y * 3 + ch] = sa[ch] / na - sb[ch] / nb;
                    }
                    vSoft[r][c] = Smooth(d, h, (int)Math.Max(3, 12 * Scale));
                }
            }
        }

        static float[] Smooth(float[] d, int n, int rad)
        {
            float[] o = new float[d.Length];
            for (int ch = 0; ch < 3; ch++)
            {
                double sum = 0; int cnt = 0;
                for (int i = -rad; i < n + rad; i++)
                {
                    int ia = i + rad, ir = i - rad - 1;
                    if (ia >= 0 && ia < n) { sum += d[ia * 3 + ch]; cnt++; }
                    if (ir >= 0 && ir < n) { sum -= d[ir * 3 + ch]; cnt--; }
                    if (i >= 0 && i < n && cnt > 0) o[i * 3 + ch] = (float)(sum / cnt);
                }
            }
            return o;
        }

        /// <summary>One line of row r (row-local y) after its vertical seams, as premultiplied-free float BGRA + weight.</summary>
        void RowLine(int r, int y, float[] line)
        {
            Array.Clear(line, 0, line.Length);
            int sw = SoftW();
            for (int c = 0; c < Cols; c++)
            {
                StitchPiece p = Grid[r, c]; if (p == null) continue;
                int x0 = ColX[c], x1 = Math.Min(W, ColX[c] + ColW[c]);
                bool lo = c > 0 && Ox[c - 1] > 0 && Grid[r, c - 1] != null, ro = c < Cols - 1 && Ox[c] > 0 && Grid[r, c + 1] != null;
                int[] lp = lo ? vSeam[r][c - 1] : null, rp = ro ? vSeam[r][c] : null;
                int lf = lo ? Fw(Ox[c - 1]) : 0, rf = ro ? Fw(Ox[c]) : 0, ro0 = ro ? ColX[c + 1] - x0 : 0;
                float[] ls = c > 0 && Ox[c - 1] == 0 && vSoft[r][c - 1] != null ? vSoft[r][c - 1] : null;
                float[] rs = c < Cols - 1 && Ox[c] == 0 && vSoft[r][c] != null ? vSoft[r][c] : null;
                int yy = Math.Min(y, RowH[r] - 1);
                for (int X = x0; X < x1; X++)
                {
                    int lx = X - x0;
                    int b, g, rr, a; Px(p, lx, y, out b, out g, out rr, out a);
                    if (a == 0) continue;
                    float w = 1;
                    if (lp != null && lx < Ox[c - 1]) w *= T(lx, lp[yy], lf);
                    if (rp != null && lx >= ro0) w *= 1 - T(lx - ro0, rp[yy], rf);
                    if (w <= 0) continue;
                    float fb = b, fg = g, fr = rr;
                    if (ls != null && lx < sw) { float k = 0.5f * (1 - lx / (float)sw); fb += ls[yy * 3] * k; fg += ls[yy * 3 + 1] * k; fr += ls[yy * 3 + 2] * k; }
                    if (rs != null && ColW[c] - 1 - lx < sw) { float k = 0.5f * (1 - (ColW[c] - 1 - lx) / (float)sw); fb -= rs[yy * 3] * k; fg -= rs[yy * 3 + 1] * k; fr -= rs[yy * 3 + 2] * k; }
                    int i = X * 5; float wa = w * a;
                    line[i] += fb * wa; line[i + 1] += fg * wa; line[i + 2] += fr * wa; line[i + 3] += wa; line[i + 4] += w;
                }
                if (ShowJoins && (lp != null || rp != null))
                {
                    if (lp != null) Mark(line, x0 + lp[yy]);
                    if (rp != null) Mark(line, x0 + ro0 + rp[yy]);
                }
                if (ShowJoins && ls != null) Mark(line, x0);
            }
        }

        void Mark(float[] line, int X)
        {
            if (X < 0 || X >= W) return;
            int i = X * 5; line[i] = 255 * 255f; line[i + 1] = 200 * 255f; line[i + 2] = 40 * 255f; line[i + 3] = 255f; line[i + 4] = 1;
        }

        void HorzSeam(int r)
        {
            int o = Oy[r];
            float[] a = new float[W * 5], b = new float[W * 5];
            if (o > 0)
            {
                int f = Fw(o);
                if (S.Method == 1) { int[] p = new int[W]; for (int x = 0; x < W; x++) p[x] = o / 2; hSeam[r] = p; return; }
                int[] cost = new int[W * o];   // transposed: len = W, wide = o
                int top0 = RowY[r + 1] - RowY[r];
                for (int y = 0; y < o; y++)
                {
                    RowLine(r, top0 + y, a); RowLine(r + 1, y, b);
                    for (int x = 0; x < W; x++)
                    {
                        int i = x * 5;
                        float wa = a[i + 3], wb = b[i + 3];
                        int d;
                        if (wa <= 0 && wb <= 0) d = 0;
                        else if (wa <= 0 || wb <= 0) d = 255 * 3;
                        else d = (int)(Math.Abs(a[i] / wa - b[i] / wb) + Math.Abs(a[i + 1] / wa - b[i + 1] / wb) + Math.Abs(a[i + 2] / wa - b[i + 2] / wb));
                        cost[x * o + y] = d;
                    }
                }
                hSeam[r] = Dp(cost, W, o, f / 2 + 1);
            }
            else if (S.Soften > 0)
            {
                float[] d = new float[W * 3]; float[] sa = new float[W * 4], sb = new float[W * 4];
                for (int k = 1; k <= 3; k++)
                {
                    RowLine(r, RowH[r] - k, a); RowLine(r + 1, k - 1, b);
                    for (int x = 0; x < W; x++)
                    {
                        int i = x * 5;
                        if (a[i + 3] > 0) { for (int ch = 0; ch < 3; ch++) sa[x * 4 + ch] += a[i + ch] / a[i + 3]; sa[x * 4 + 3]++; }
                        if (b[i + 3] > 0) { for (int ch = 0; ch < 3; ch++) sb[x * 4 + ch] += b[i + ch] / b[i + 3]; sb[x * 4 + 3]++; }
                    }
                }
                for (int x = 0; x < W; x++)
                    if (sa[x * 4 + 3] > 0 && sb[x * 4 + 3] > 0) for (int ch = 0; ch < 3; ch++) d[x * 3 + ch] = sa[x * 4 + ch] / sa[x * 4 + 3] - sb[x * 4 + ch] / sb[x * 4 + 3];
                hSoft[r] = Smooth(d, W, (int)Math.Max(3, 12 * Scale));
            }
        }

        // ------------------------------------------------------------------ colour match

        /// <summary>Per-piece channel gains so neighbouring pieces agree where they meet (overlap, or the edge bands when there is none).</summary>
        public void ComputeGains()
        {
            int n = Rows * Cols;
            Gains = new float[n][];
            for (int i = 0; i < n; i++) Gains[i] = new float[] { 1, 1, 1 };
            if (!S.ColorMatch) return;
            List<int[]> pairs = new List<int[]>(); List<double[]> means = new List<double[]>();
            for (int r = 0; r < Rows; r++)
                for (int c = 0; c < Cols; c++)
                {
                    StitchPiece A = Grid[r, c]; if (A == null || A.Px == null) continue;
                    for (int k = 0; k < 2; k++)
                    {
                        int r2 = r + (k == 1 ? 1 : 0), c2 = c + (k == 0 ? 1 : 0);
                        if (r2 >= Rows || c2 >= Cols) continue;
                        StitchPiece B = Grid[r2, c2]; if (B == null || B.Px == null) continue;
                        int o = k == 0 ? Ox[c] : Oy[r], band = Math.Max(2, o > 0 ? o : (int)Math.Max(4, 16 * Scale));
                        double[] m = new double[8];
                        int len = k == 0 ? Math.Min(A.PH, B.PH) : Math.Min(A.PW, B.PW);
                        for (int t = 0; t < len; t += 2)
                            for (int s = 0; s < band; s += 2)
                            {
                                int ax = k == 0 ? (o > 0 ? ColX[c + 1] - ColX[c] + s : A.PW - 1 - s) : t, ay = k == 0 ? t : (o > 0 ? RowY[r + 1] - RowY[r] + s : A.PH - 1 - s);
                                int bx = k == 0 ? s : t, by = k == 0 ? t : s;
                                if (ax >= A.PW || ay >= A.PH || bx >= B.PW || by >= B.PH) continue;
                                int ia = (ay * A.PW + ax) * 4, ib = (by * B.PW + bx) * 4;
                                if (A.Px[ia + 3] < 128 || B.Px[ib + 3] < 128) continue;
                                for (int ch = 0; ch < 3; ch++) { m[ch] += A.Px[ia + ch]; m[3 + ch] += B.Px[ib + ch]; }
                                m[6]++;
                            }
                        if (m[6] < 16) continue;
                        pairs.Add(new[] { r * Cols + c, r2 * Cols + c2 }); means.Add(m);
                    }
                }
            for (int it = 0; it < 40; it++)
            {
                float[][] acc = new float[n][]; int[] cnt = new int[n];
                for (int i = 0; i < n; i++) acc[i] = new float[3];
                for (int p = 0; p < pairs.Count; p++)
                {
                    int ia = pairs[p][0], ib = pairs[p][1]; double[] m = means[p];
                    for (int ch = 0; ch < 3; ch++)
                    {
                        double ma = Math.Max(1, m[ch] / m[6]), mb = Math.Max(1, m[3 + ch] / m[6]);
                        acc[ia][ch] += (float)(Gains[ib][ch] * mb / ma); acc[ib][ch] += (float)(Gains[ia][ch] * ma / mb);
                    }
                    cnt[ia]++; cnt[ib]++;
                }
                for (int i = 0; i < n; i++) if (cnt[i] > 0) for (int ch = 0; ch < 3; ch++) Gains[i][ch] = 0.5f * Gains[i][ch] + 0.5f * acc[i][ch] / cnt[i];
                for (int ch = 0; ch < 3; ch++)
                {   // keep the average brightness
                    double sum = 0; int k = 0; for (int i = 0; i < n; i++) if (cnt[i] > 0) { sum += Gains[i][ch]; k++; }
                    if (k > 0) for (int i = 0; i < n; i++) Gains[i][ch] /= (float)(sum / k);
                }
            }
        }

        void ApplyLut(StitchPiece p)
        {
            p.Lut = null;
            if (Gains == null || !S.ColorMatch) return;
            float[] g = Gains[p.R * Cols + p.C]; float k = S.Strength / 100f;
            p.Lut = new byte[3][];
            for (int ch = 0; ch < 3; ch++)
            {
                float gg = 1 + (g[ch] - 1) * k; p.Lut[ch] = new byte[256];
                for (int v = 0; v < 256; v++) p.Lut[ch][v] = (byte)Math.Max(0, Math.Min(255, (int)Math.Round(v * gg)));
            }
        }

        // ------------------------------------------------------------------ render

        /// <summary>Renders the whole texture line by line. Rows of pieces are loaded and freed as the output moves down.</summary>
        public void Render(Action<int, byte[]> writeLine, Action<double> progress)
        {
            vSeam = new int[Rows][][]; vSoft = new float[Rows][][]; hSeam = new int[Math.Max(0, Rows - 1)][]; hSoft = new float[Math.Max(0, Rows - 1)][];
            bool[] loaded = new bool[Rows], seamDone = new bool[Math.Max(0, Rows - 1)];
            float[] la = new float[W * 5], lb = new float[W * 5];
            byte[] outLine = new byte[W * 4];
            int sw = SoftW();
            Action<int> load = delegate(int r)
            {
                if (loaded[r]) return;
                for (int c = 0; c < Cols; c++) { StitchPiece p = Grid[r, c]; if (p != null) { p.Px = Loader(p, Scale); ApplyLut(p); } }
                loaded[r] = true; RowSeams(r);
            };
            Action<int> free = delegate(int r)
            {
                if (!loaded[r]) return;
                for (int c = 0; c < Cols; c++) { StitchPiece p = Grid[r, c]; if (p != null) p.Px = null; }
                loaded[r] = false; vSeam[r] = null; vSoft[r] = null;
            };
            for (int Y = 0; Y < H; Y++)
            {
                if (Cancel) return;
                // rows covering this line
                int r0 = -1, r1 = -1;
                for (int r = 0; r < Rows; r++) if (Y >= RowY[r] && Y < RowY[r] + RowH[r]) { if (r0 < 0) r0 = r; else r1 = r; }
                for (int r = 0; r < Rows; r++) if (loaded[r] && RowY[r] + RowH[r] + Math.Max(sw, 1) < Y && (r0 < 0 || r < r0)) free(r);
                if (r0 < 0) { Array.Clear(outLine, 0, outLine.Length); writeLine(Y, outLine); continue; }
                load(r0);
                bool nearNext = r0 + 1 < Rows && (r1 == r0 + 1 || (Oy[r0] == 0 && RowY[r0] + RowH[r0] - Y <= sw));
                if (nearNext) { load(r0 + 1); if (!seamDone[r0]) { HorzSeam(r0); seamDone[r0] = true; } }
                if (r0 > 0 && Oy[r0 - 1] == 0 && Y - RowY[r0] < sw && !seamDone[r0 - 1]) { load(r0 - 1); HorzSeam(r0 - 1); seamDone[r0 - 1] = true; }
                RowLine(r0, Y - RowY[r0], la);
                if (r1 == r0 + 1)
                {
                    RowLine(r1, Y - RowY[r1], lb);
                    int ly = Y - RowY[r1], f = Fw(Oy[r0]); int[] hp = hSeam[r0];
                    for (int X = 0; X < W; X++)
                    {
                        float t = hp != null ? T(ly, hp[X], f) : 1;
                        int i = X * 5;
                        if (la[i + 3] <= 0) t = 1; else if (lb[i + 3] <= 0) t = 0;
                        for (int k = 0; k < 5; k++) la[i + k] = la[i + k] * (1 - t) + lb[i + k] * t;
                        if (ShowJoins && hp != null && ly == hp[X]) { la[i] = 255 * 255f; la[i + 1] = 200 * 255f; la[i + 2] = 40 * 255f; la[i + 3] = 255; la[i + 4] = 1; }
                    }
                }
                // zero-overlap row joins: tone ramp
                float[] hsA = r0 + 1 < Rows && Oy[r0] == 0 ? hSoft[r0] : null, hsB = r0 > 0 && Oy[r0 - 1] == 0 ? hSoft[r0 - 1] : null;
                int dA = RowY[r0] + RowH[r0] - 1 - Y, dB = Y - RowY[r0];
                for (int X = 0; X < W; X++)
                {
                    int i = X * 5; float wa = la[i + 3];
                    int o = X * 4;
                    if (wa <= 0) { outLine[o] = outLine[o + 1] = outLine[o + 2] = outLine[o + 3] = 0; continue; }
                    float b = la[i] / wa, g = la[i + 1] / wa, rr = la[i + 2] / wa, a = wa / Math.Max(1e-6f, la[i + 4]);
                    if (hsA != null && dA < sw) { float k = 0.5f * (1 - dA / (float)sw); b -= hsA[X * 3] * k; g -= hsA[X * 3 + 1] * k; rr -= hsA[X * 3 + 2] * k; }
                    if (hsB != null && dB < sw) { float k = 0.5f * (1 - dB / (float)sw); b += hsB[X * 3] * k; g += hsB[X * 3 + 1] * k; rr += hsB[X * 3 + 2] * k; }
                    if (ShowJoins && ((hsA != null && dA == 0) || (hsB != null && dB == 0))) { b = 255; g = 200; rr = 40; a = 255; }
                    outLine[o] = (byte)(b < 0 ? 0 : b > 255 ? 255 : b + 0.5f); outLine[o + 1] = (byte)(g < 0 ? 0 : g > 255 ? 255 : g + 0.5f);
                    outLine[o + 2] = (byte)(rr < 0 ? 0 : rr > 255 ? 255 : rr + 0.5f); outLine[o + 3] = (byte)(a < 0 ? 0 : a > 255 ? 255 : a + 0.5f);
                }
                writeLine(Y, outLine);
                if (progress != null && (Y & 63) == 0) progress(Y / (double)H);
            }
            for (int r = 0; r < Rows; r++) free(r);
        }

        // ------------------------------------------------------------------ overlap detection

        /// <summary>Finds the overlap at each column / row boundary by matching edge strips of neighbouring pieces (on loaded, possibly scaled pieces).</summary>
        public static int[] Detect(StitchPiece[,] g, int rows, int cols, bool horizontal, int maxPct, double scale)
        {
            int n = horizontal ? cols - 1 : rows - 1;
            int[] res = new int[Math.Max(0, n)];
            for (int i = 0; i < n; i++)
            {
                List<int> found = new List<int>();
                int lanes = horizontal ? rows : cols;
                for (int l = 0; l < lanes; l++)
                {
                    StitchPiece A = horizontal ? g[l, i] : g[i, l], B = horizontal ? g[l, i + 1] : g[i + 1, l];
                    if (A == null || B == null || A.Px == null || B.Px == null) continue;
                    int sizeA = horizontal ? A.PW : A.PH, sizeB = horizontal ? B.PW : B.PH, len = horizontal ? Math.Min(A.PH, B.PH) : Math.Min(A.PW, B.PW);
                    int maxO = Math.Max(2, Math.Min(sizeA, sizeB) * maxPct / 100), minO = 2;
                    double best = double.MaxValue; int bo = 0;
                    int step = Math.Max(1, len / 256);
                    for (int o = minO; o <= maxO; o++)
                    {
                        double sum = 0; int cnt = 0; int sstep = Math.Max(1, o / 16);
                        for (int t = 0; t < len; t += step)
                            for (int s = 0; s < o; s += sstep)
                            {
                                int ax = horizontal ? sizeA - o + s : t, ay = horizontal ? t : sizeA - o + s, bx = horizontal ? s : t, by = horizontal ? t : s;
                                int ia = (ay * A.PW + ax) * 4, ib = (by * B.PW + bx) * 4;
                                sum += Math.Abs(A.Px[ia] - B.Px[ib]) + Math.Abs(A.Px[ia + 1] - B.Px[ib + 1]) + Math.Abs(A.Px[ia + 2] - B.Px[ib + 2]);
                                cnt++;
                            }
                        double sc = sum / Math.Max(1, cnt) / 3.0;
                        sc *= 1 + 0.15 * minO / o;   // tiny bias against very small overlaps
                        if (sc < best) { best = sc; bo = o; }
                    }
                    if (best < 14) found.Add((int)Math.Round(bo / scale));
                }
                if (found.Count > 0) { found.Sort(); res[i] = found[found.Count / 2]; }
            }
            return res;
        }
    }

    /// <summary>Writes a PNG line by line (8-bit RGBA, adaptive filters, zlib) so huge images never sit in memory whole.</summary>
    class PngStream : IDisposable
    {
        FileStream fs; IdatStream idat; DeflateStream z; int w; byte[] prev, cur, f, best; uint adler1 = 1, adler2;
        static uint[] crcTable;

        public PngStream(string path, int width, int height, bool fast)
        {
            w = width; prev = new byte[w * 4]; cur = new byte[w * 4]; f = new byte[w * 4 + 1]; best = new byte[w * 4 + 1];
            fs = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 1 << 20);
            fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
            byte[] ih = new byte[13]; Be(ih, 0, (uint)width); Be(ih, 4, (uint)height); ih[8] = 8; ih[9] = 6;
            Chunk(fs, "IHDR", ih, 13);
            idat = new IdatStream(fs);
            idat.Write(new byte[] { 0x78, 0xDA }, 0, 2);
            z = new DeflateStream(idat, fast ? CompressionLevel.Fastest : CompressionLevel.Optimal, true);
        }

        /// <summary>One line of BGRA pixels.</summary>
        public void Line(byte[] bgra)
        {
            for (int i = 0; i < bgra.Length; i += 4) { cur[i] = bgra[i + 2]; cur[i + 1] = bgra[i + 1]; cur[i + 2] = bgra[i]; cur[i + 3] = bgra[i + 3]; }
            long bestSum = long.MaxValue; int n = w * 4;
            for (int t = 0; t < 5; t++)
            {
                if (t == 3) continue;   // average rarely wins; skip for speed
                long sum = 0; f[0] = (byte)t;
                for (int i = 0; i < n; i++)
                {
                    int a = i >= 4 ? cur[i - 4] : 0, b = prev[i], c = i >= 4 ? prev[i - 4] : 0, v;
                    switch (t)
                    {
                        case 0: v = cur[i]; break;
                        case 1: v = cur[i] - a; break;
                        case 2: v = cur[i] - b; break;
                        default:
                            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
                            v = cur[i] - (pa <= pb && pa <= pc ? a : pb <= pc ? b : c); break;
                    }
                    byte bv = (byte)v; f[i + 1] = bv; sum += bv < 128 ? bv : 256 - bv;
                    if (sum >= bestSum) break;
                }
                if (sum < bestSum) { bestSum = sum; byte[] tmp = best; best = f; f = tmp; }
            }
            z.Write(best, 0, n + 1);
            for (int i = 0; i <= n; i++) { adler1 = (adler1 + best[i]) % 65521; adler2 = (adler2 + adler1) % 65521; }
            byte[] t2 = prev; prev = cur; cur = t2;
        }

        public void Dispose()
        {
            if (fs == null) return;
            z.Dispose();
            uint ad = adler2 << 16 | adler1; byte[] a = new byte[4]; Be(a, 0, ad); idat.Write(a, 0, 4);
            idat.Flush();
            Chunk(fs, "IEND", new byte[0], 0);
            fs.Dispose(); fs = null;
        }

        static void Be(byte[] b, int o, uint v) { b[o] = (byte)(v >> 24); b[o + 1] = (byte)(v >> 16); b[o + 2] = (byte)(v >> 8); b[o + 3] = (byte)v; }

        internal static void Chunk(Stream s, string type, byte[] data, int len)
        {
            if (crcTable == null)
            {
                crcTable = new uint[256];
                for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; crcTable[n] = c; }
            }
            byte[] hdr = new byte[8]; Be(hdr, 0, (uint)len); for (int i = 0; i < 4; i++) hdr[4 + i] = (byte)type[i];
            s.Write(hdr, 0, 8); s.Write(data, 0, len);
            uint crc = 0xFFFFFFFF;
            for (int i = 4; i < 8; i++) crc = crcTable[(crc ^ hdr[i]) & 0xFF] ^ (crc >> 8);
            for (int i = 0; i < len; i++) crc = crcTable[(crc ^ data[i]) & 0xFF] ^ (crc >> 8);
            byte[] cb = new byte[4]; Be(cb, 0, crc ^ 0xFFFFFFFF); s.Write(cb, 0, 4);
        }

        /// <summary>Collects zlib bytes and writes them as IDAT chunks of 1 MB.</summary>
        class IdatStream : Stream
        {
            Stream o; byte[] buf = new byte[1 << 20]; int n;
            public IdatStream(Stream s) { o = s; }
            public override void Write(byte[] b, int off, int cnt)
            {
                while (cnt > 0) { int k = Math.Min(cnt, buf.Length - n); Buffer.BlockCopy(b, off, buf, n, k); n += k; off += k; cnt -= k; if (n == buf.Length) Flush(); }
            }
            public override void Flush() { if (n > 0) { Chunk(o, "IDAT", buf, n); n = 0; } }
            public override bool CanRead { get { return false; } }
            public override bool CanSeek { get { return false; } }
            public override bool CanWrite { get { return true; } }
            public override long Length { get { return 0; } }
            public override long Position { get { return 0; } set { } }
            public override int Read(byte[] b, int o2, int c) { throw new NotSupportedException(); }
            public override long Seek(long a, SeekOrigin b) { throw new NotSupportedException(); }
            public override void SetLength(long v) { }
        }
    }

    /// <summary>The Stitch Textures tab.</summary>
    class StitchView : Grid
    {
        static readonly object gate = new object();
        public event Action<string> Status;

        List<StitchPiece> pieces = new List<StitchPiece>();
        StitchSettings S = new StitchSettings();
        Dictionary<string, byte[]> prevCache = new Dictionary<string, byte[]>();
        Dictionary<string, int[]> prevSize = new Dictionary<string, int[]>();
        float[][] gains;

        Image img = new Image(); ScaleTransform zoom = new ScaleTransform(1, 1); ScrollViewer sv = new ScrollViewer();
        TextBlock info = new TextBlock(), sizeInfo = new TextBlock(), detectInfo = new TextBlock(), empty = new TextBlock();
        TextBox outBox = new TextBox();
        ProgressBar bar = new ProgressBar(); Button go, cancel;
        StackPanel manualOpts = new StackPanel(), autoOpts = new StackPanel(), seamOpts = new StackPanel();
        DispatcherTimer prevTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
        bool showJoins = true, building;
        Stitcher job;
        int prevVersion;

        public StitchView()
        {
            Margin = new Thickness(8, 0, 8, 0);
            ColumnDefinitions.Add(new ColumnDefinition());
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(390) });

            // ---- left: preview
            Border pb = new Border(); pb.CornerRadius = new CornerRadius(8); pb.SetResourceReference(Border.BackgroundProperty, "Panel"); pb.ClipToBounds = true;
            DockPanel left = new DockPanel();
            DockPanel tb = new DockPanel(); tb.Margin = new Thickness(12, 8, 10, 8); DockPanel.SetDock(tb, Dock.Top);
            TextBlock title = U.Header("Stitch Textures"); title.Margin = new Thickness(0); title.VerticalAlignment = VerticalAlignment.Center; tb.Children.Add(title);
            StackPanel tools = new StackPanel(); tools.Orientation = Orientation.Horizontal; tools.HorizontalAlignment = HorizontalAlignment.Right;
            Button fit = new Button(); fit.Content = "Fit"; fit.Padding = new Thickness(10, 3, 10, 3); fit.Click += delegate { Fit(); }; tools.Children.Add(fit);
            CheckBox joins = U.Check("Show joins", true, delegate(bool v) { showJoins = v; Preview(); }, "Draws the seam lines on the preview (never in the output)");
            joins.Style = (Style)Application.Current.FindResource("Switch"); joins.Margin = new Thickness(14, 0, 0, 0); joins.VerticalAlignment = VerticalAlignment.Center; tools.Children.Add(joins);
            tb.Children.Add(tools); left.Children.Add(tb);
            info.FontSize = 11; info.Margin = new Thickness(12, 4, 12, 8); info.TextWrapping = TextWrapping.Wrap; info.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            DockPanel.SetDock(info, Dock.Bottom); left.Children.Add(info);
            Grid stage = new Grid();
            img.LayoutTransform = zoom; img.Stretch = Stretch.None; img.HorizontalAlignment = HorizontalAlignment.Center; img.VerticalAlignment = VerticalAlignment.Center;
            sv.HorizontalScrollBarVisibility = sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; sv.Content = img;
            sv.PreviewMouseWheel += delegate(object o, MouseWheelEventArgs e)
            {
                double k = e.Delta > 0 ? 1.2 : 1 / 1.2; zoom.ScaleX = zoom.ScaleY = Math.Max(0.05, Math.Min(16, zoom.ScaleX * k));
                RenderOptions.SetBitmapScalingMode(img, zoom.ScaleX > 1.5 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.HighQuality); e.Handled = true;
            };
            stage.Children.Add(sv);
            empty.Text = "Drop the texture pieces here (images or a folder)"; empty.HorizontalAlignment = HorizontalAlignment.Center; empty.VerticalAlignment = VerticalAlignment.Center;
            empty.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); stage.Children.Add(empty);
            left.Children.Add(stage);
            pb.Child = left; Children.Add(pb);

            // ---- right: settings
            Border rb = new Border(); rb.CornerRadius = new CornerRadius(8); rb.SetResourceReference(Border.BackgroundProperty, "Panel"); Grid.SetColumn(rb, 2);
            ScrollViewer rs = new ScrollViewer(); rs.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            StackPanel p = new StackPanel(); p.Margin = new Thickness(14, 8, 14, 14); rs.Content = p; rb.Child = rs; Children.Add(rb);
            Action<UIElement> add = delegate(UIElement e) { p.Children.Add(e); };

            add(U.Header("Pieces"));
            StackPanel pbn = new StackPanel(); pbn.Orientation = Orientation.Horizontal;
            Button addF = new Button(); addF.Content = "Add images…"; addF.Padding = new Thickness(10, 3, 10, 3);
            addF.Click += delegate
            {
                Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog(); d.Multiselect = true; d.Filter = "Images|*.png;*.jpg;*.jpeg;*.tga;*.bmp;*.tif;*.tiff|All files|*.*";
                if (d.ShowDialog() == true) AddFiles(d.FileNames);
            };
            Button addD = new Button(); addD.Content = "Add folder…"; addD.Padding = new Thickness(10, 3, 10, 3); addD.Margin = new Thickness(4, 0, 0, 0);
            addD.Click += delegate
            {
                System.Windows.Forms.FolderBrowserDialog d = new System.Windows.Forms.FolderBrowserDialog(); d.Description = "Folder with the texture pieces";
                if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) AddFiles(new[] { d.SelectedPath });
            };
            Button clr = new Button(); clr.Content = "Clear"; clr.Padding = new Thickness(10, 3, 10, 3); clr.Margin = new Thickness(4, 0, 0, 0);
            clr.Click += delegate { pieces.Clear(); prevCache.Clear(); prevSize.Clear(); S.AutoX = S.AutoY = null; Refresh(); };
            pbn.Children.Add(addF); pbn.Children.Add(addD); pbn.Children.Add(clr); add(pbn);

            add(U.Header("Grid"));
            NumBox colsBox = new NumBox(4, 1, 256, true, delegate(double v) { S.Cols = (int)v; Changed(); });
            colsBox.IsEnabled = false;
            ComboBox colsMode = U.Combo(new[] { "Auto (square-ish)", "Custom" }, 0, delegate(int i) { S.Cols = i == 0 ? 0 : (int)colsBox.Value; colsBox.IsEnabled = i == 1; Changed(); });
            DockPanel cd = new DockPanel(); colsBox.Width = 80; colsBox.Margin = new Thickness(4, 0, 0, 0); DockPanel.SetDock(colsBox, Dock.Right); cd.Children.Add(colsBox); cd.Children.Add(colsMode);
            add(U.Row("Order", U.Combo(new[] { "Name order, row by row", "Name order, column by column", "Numbers in name: row, col", "Numbers in name: x, y" }, 0, delegate(int i) { S.Order = i; Changed(); }),
                "How pieces find their place. Number modes read the last two numbers of each file name (tile_2_3.png, r02_c03, x3_y2 …)."));
            add(U.Row("Columns", cd, "Name orders only: pieces per row (or per column). Auto picks a square-ish grid."));

            add(U.Header("Overlap"));
            ComboBox om = U.Combo(new[] { "None (pieces touch)", "Manual", "Auto-detect" }, 0, delegate(int i) { S.OverlapMode = i; OverlapVis(); Changed(); });
            add(U.Row("Overlap", om, "How much neighbouring pieces repeat each other. Upscalers and tiled generators usually overlap tiles; auto-detect finds it by matching the edges."));
            manualOpts.Children.Add(U.Row("Overlap X / Y", Pair(new NumBox(S.OverX, 0, 8192, true, delegate(double v) { S.OverX = (int)v; Changed(); }), new NumBox(S.OverY, 0, 8192, true, delegate(double v) { S.OverY = (int)v; Changed(); })), "Pixels shared by neighbours, horizontally / vertically (full-size pixels)"));
            add(manualOpts);
            Button det = new Button(); det.Content = "Detect overlaps"; det.Padding = new Thickness(10, 3, 10, 3); det.HorizontalAlignment = HorizontalAlignment.Left;
            det.Click += delegate { DetectOverlaps(); };
            autoOpts.Children.Add(U.Row("Search up to", new NumBox(S.MaxSearchPct, 2, 60, true, delegate(double v) { S.MaxSearchPct = (int)v; }), "% of a piece's width / height"));
            StackPanel dr = new StackPanel(); dr.Margin = new Thickness(128, 2, 0, 0); dr.Children.Add(det);
            detectInfo.FontSize = 11; detectInfo.TextWrapping = TextWrapping.Wrap; detectInfo.Margin = new Thickness(0, 4, 0, 0); detectInfo.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); dr.Children.Add(detectInfo);
            autoOpts.Children.Add(dr);
            add(autoOpts);

            add(U.Header("Joins"));
            seamOpts.Children.Add(U.Row("Method", U.Combo(new[] { "Best seam + feather (invisible)", "Feather (cross-fade)" }, 0, delegate(int i) { S.Method = i; Changed(); }),
                "Best seam: cuts each overlap along the path where both pieces look most alike, then feathers it — no ghosting. Feather: plain cross-fade across the whole overlap."));
            seamOpts.Children.Add(U.SliderRow("Feather", S.Feather, 0, 256, " px", delegate(double v) { S.Feather = (int)v; Changed(); }, "Soft blend width around the seam"));
            add(seamOpts);
            add(U.SliderRow("Soften touching joins", S.Soften, 0, 512, " px", delegate(double v) { S.Soften = (int)v; Changed(); }, "Joins with no overlap: evens out the tone step across this width on both sides"));
            add(U.Check("Match colours across joins", S.ColorMatch, delegate(bool v) { S.ColorMatch = v; gains = null; Changed(); }, "Evens out brightness / tint differences between pieces (common with generated or separately exported tiles)"));
            add(U.SliderRow("Strength", S.Strength, 0, 100, " %", delegate(double v) { S.Strength = (int)v; Changed(); }, null));

            add(U.Header("Output"));
            Button br = new Button(); br.Content = "…"; br.Padding = new Thickness(8, 2, 8, 2); br.Margin = new Thickness(4, 0, 0, 0);
            br.Click += delegate
            {
                Microsoft.Win32.SaveFileDialog d = new Microsoft.Win32.SaveFileDialog(); d.Filter = "PNG|*.png"; d.FileName = Path.GetFileName(outBox.Text);
                if (d.ShowDialog() == true) outBox.Text = d.FileName;
            };
            DockPanel od = new DockPanel(); DockPanel.SetDock(br, Dock.Right); od.Children.Add(br); od.Children.Add(outBox);
            add(U.Row("File", od, "The stitched texture (PNG, written line by line — any size)"));
            add(U.Check("Fast compression (bigger file)", false, delegate(bool v) { S.Fast = v; }, "Much faster for 16k+ textures"));
            sizeInfo.FontSize = 11; sizeInfo.TextWrapping = TextWrapping.Wrap; sizeInfo.Margin = new Thickness(0, 6, 0, 6); sizeInfo.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); add(sizeInfo);
            go = new Button(); go.Style = (Style)Application.Current.FindResource("AccentBtn"); go.Content = "Stitch"; go.Padding = new Thickness(16, 6, 16, 6); go.HorizontalAlignment = HorizontalAlignment.Left;
            go.Click += delegate { Build(); };
            cancel = new Button(); cancel.Content = "Cancel"; cancel.Padding = new Thickness(12, 6, 12, 6); cancel.Margin = new Thickness(6, 0, 0, 0); cancel.Visibility = Visibility.Collapsed;
            cancel.Click += delegate { if (job != null) job.Cancel = true; };
            StackPanel gb = new StackPanel(); gb.Orientation = Orientation.Horizontal; gb.Children.Add(go); gb.Children.Add(cancel); add(gb);
            bar.Height = 6; bar.Margin = new Thickness(0, 8, 0, 0); bar.Maximum = 1; bar.Visibility = Visibility.Collapsed; add(bar);

            OverlapVis();
            prevTimer.Tick += delegate { prevTimer.Stop(); Preview(); };
            AllowDrop = true;
            Drop += delegate(object o, DragEventArgs e) { string[] f = e.Data.GetData(DataFormats.FileDrop) as string[]; if (f != null) { AddFiles(f); e.Handled = true; } };
            Refresh();
        }

        static UIElement Pair(FrameworkElement a, FrameworkElement b)
        {
            Grid g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(6) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(a); Grid.SetColumn(b, 2); g.Children.Add(b); return g;
        }

        void OverlapVis()
        {
            manualOpts.Visibility = S.OverlapMode == 1 ? Visibility.Visible : Visibility.Collapsed;
            autoOpts.Visibility = S.OverlapMode == 2 ? Visibility.Visible : Visibility.Collapsed;
            seamOpts.Visibility = S.OverlapMode == 0 ? Visibility.Collapsed : Visibility.Visible;
        }

        void Changed() { gains = null; Refresh(); }

        public void AddFiles(IEnumerable<string> paths)
        {
            List<string> files = new List<string>();
            foreach (string p in paths)
            {
                if (Directory.Exists(p)) { foreach (string f in Directory.GetFiles(p)) if (Project.IsImage(f)) files.Add(f); }
                else if (File.Exists(p) && Project.IsImage(p)) files.Add(p);
            }
            foreach (string f in files)
            {
                if (pieces.Exists(delegate(StitchPiece x) { return string.Equals(x.Path, f, StringComparison.OrdinalIgnoreCase); })) continue;
                int w, h; if (!Dims(f, out w, out h)) continue;
                pieces.Add(new StitchPiece { Path = f, W = w, H = h });
            }
            if (pieces.Count > 0 && outBox.Text.Trim().Length == 0)
                outBox.Text = Path.Combine(Path.GetDirectoryName(pieces[0].Path), new DirectoryInfo(Path.GetDirectoryName(pieces[0].Path)).Name + "_stitched.png");
            S.AutoX = S.AutoY = null; prevCache.Clear(); prevSize.Clear();
            Refresh();
            Fit();
        }

        static bool Dims(string f, out int w, out int h)
        {
            w = h = 0;
            try
            {
                if (Path.GetExtension(f).ToLowerInvariant() == ".tga") { Img.Load(f, out w, out h); return true; }
                using (FileStream fs = new FileStream(f, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
                {
                    BitmapDecoder d = BitmapDecoder.Create(fs, BitmapCreateOptions.DelayCreation | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.None);
                    w = d.Frames[0].PixelWidth; h = d.Frames[0].PixelHeight; return true;
                }
            }
            catch { return false; }
        }

        /// <summary>Loads a piece at a scale (preview copies are cached).</summary>
        byte[] LoadPiece(StitchPiece p, double scale)
        {
            if (scale >= 0.999)
            {
                int w, h; byte[] px = Img.Load(p.Path, out w, out h); p.PW = w; p.PH = h; return px;
            }
            byte[] c; int[] sz; string key = p.Path + "|" + scale.ToString("R");
            if (prevCache.TryGetValue(key, out c) && prevSize.TryGetValue(key, out sz)) { p.PW = sz[0]; p.PH = sz[1]; return c; }
            if (prevCache.Count > 4 * Math.Max(1, pieces.Count)) { prevCache.Clear(); prevSize.Clear(); }   // old scales
            int tw = Math.Max(1, (int)Math.Round(p.W * scale)), th = Math.Max(1, (int)Math.Round(p.H * scale));
            byte[] o;
            try
            {
                if (Path.GetExtension(p.Path).ToLowerInvariant() == ".tga") { int w, h; byte[] full = Img.Load(p.Path, out w, out h); o = Img.ScaleTo(full, w, h, tw, th, 1); }
                else
                {
                    BitmapImage bi = new BitmapImage(); bi.BeginInit(); bi.CacheOption = BitmapCacheOption.OnLoad; bi.CreateOptions = BitmapCreateOptions.IgnoreColorProfile;
                    bi.UriSource = new Uri(p.Path); bi.DecodePixelWidth = tw; bi.EndInit(); bi.Freeze();
                    BitmapSource f = bi; if (f.Format != PixelFormats.Bgra32) f = new FormatConvertedBitmap(f, PixelFormats.Bgra32, null, 0);
                    tw = f.PixelWidth; th = f.PixelHeight; o = new byte[tw * th * 4]; f.CopyPixels(o, tw * 4, 0);
                }
            }
            catch { o = new byte[tw * th * 4]; }
            prevCache[key] = o; prevSize[key] = new[] { tw, th };
            p.PW = tw; p.PH = th; return o;
        }

        Stitcher Make(double scale)
        {
            int rows, cols;
            List<StitchPiece> list = Stitcher.Arrange(pieces, S, out rows, out cols);
            Stitcher st = new Stitcher(); st.S = S; st.Scale = scale; st.Loader = LoadPiece;
            st.Layout(list, rows, cols);
            return st;
        }

        void Refresh()
        {
            empty.Visibility = pieces.Count == 0 ? Visibility.Visible : Visibility.Collapsed;
            if (pieces.Count == 0) { img.Source = null; info.Text = "Drop pieces in any order — they are placed by name (or by the row / column numbers in their names)."; sizeInfo.Text = ""; return; }
            Stitcher st = Make(1);
            info.Text = pieces.Count + " pieces · " + st.Rows + " rows × " + st.Cols + " columns · Wheel: zoom";
            sizeInfo.Text = "Output: " + st.W + " × " + st.H + " px" + (Math.Max(st.W, st.H) > 16384 ? " — larger than Unity's 16384 import limit" : "") + " · needs about " + RamGb(st).ToString("0.0") + " GB of free memory (two rows of pieces)";
            prevTimer.Stop(); prevTimer.Start();
        }

        static double RamGb(Stitcher st)
        {
            double best = 0;
            for (int r = 0; r < st.Rows; r++)
            {
                double sum = 0;
                for (int k = r; k < Math.Min(st.Rows, r + 2); k++) for (int c = 0; c < st.Cols; c++) if (st.Grid[k, c] != null) sum += (double)st.Grid[k, c].W * st.Grid[k, c].H * 4;
                best = Math.Max(best, sum);
            }
            return (best + (double)st.W * 4 * 32) / (1024.0 * 1024 * 1024);
        }

        void Preview()
        {
            if (pieces.Count == 0 || building) return;
            Stitcher full = Make(1);
            double scale = Math.Min(1, 2048.0 / Math.Max(1, Math.Max(full.W, full.H)));
            int version = ++prevVersion; bool joins = showJoins;
            float[][] g0 = gains;
            ThreadPool.QueueUserWorkItem(delegate
            {
                lock (gate) try
                {
                    Stitcher st = Make(scale); st.ShowJoins = joins;
                    // load all preview pieces (small) for colour match
                    foreach (StitchPiece p in pieces) p.Px = LoadPiece(p, scale);
                    if (g0 == null) { st.ComputeGains(); g0 = st.Gains; } else st.Gains = g0;
                    foreach (StitchPiece p in pieces) p.Px = null;
                    byte[] buf = new byte[st.W * st.H * 4];
                    st.Render(delegate(int y, byte[] line) { Buffer.BlockCopy(line, 0, buf, y * st.W * 4, line.Length); }, null);
                    BitmapSource bmp = Img.ToBitmap(buf, st.W, st.H);
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        if (version != prevVersion) return;
                        gains = g0; img.Source = bmp;
                        double k = full.W / (double)Math.Max(1, st.W); img.Width = st.W; img.Height = st.H;
                        info.Text = pieces.Count + " pieces · " + full.Rows + " rows × " + full.Cols + " columns · preview at " + Math.Round(100 / k) + "% · Wheel: zoom";
                    }));
                }
                catch (Exception ex) { Dispatcher.BeginInvoke(new Action(delegate { info.Text = "Preview failed: " + ex.Message; })); }
            });
        }

        void Fit()
        {
            Dispatcher.BeginInvoke(new Action(delegate
            {
                BitmapSource b = img.Source as BitmapSource; if (b == null) return;
                double k = Math.Min(Math.Max(50, sv.ActualWidth - 20) / b.PixelWidth, Math.Max(50, sv.ActualHeight - 20) / b.PixelHeight);
                zoom.ScaleX = zoom.ScaleY = Math.Max(0.05, k);
            }), DispatcherPriority.Background);
        }

        void DetectOverlaps()
        {
            if (pieces.Count < 2) return;
            detectInfo.Text = "Detecting…";
            ThreadPool.QueueUserWorkItem(delegate
            {
                lock (gate) try
                {
                    StitchSettings tmp = new StitchSettings { Order = S.Order, Cols = S.Cols };
                    int rows, cols; List<StitchPiece> list = Stitcher.Arrange(pieces, tmp, out rows, out cols);
                    Stitcher st = new Stitcher(); st.S = tmp; st.Layout(list, rows, cols);
                    // coarse on small copies, then refine on full-size edge strips
                    double sc = Math.Min(1, 1024.0 / Math.Max(1, Math.Max(st.ColW.Length > 0 ? MaxOf(st.ColW) : 1, MaxOf(st.RowH))));
                    foreach (StitchPiece p in pieces) p.Px = LoadPiece(p, sc);
                    int[] ax = Stitcher.Detect(st.Grid, rows, cols, true, S.MaxSearchPct, sc), ay = Stitcher.Detect(st.Grid, rows, cols, false, S.MaxSearchPct, sc);
                    foreach (StitchPiece p in pieces) p.Px = null;
                    if (sc < 0.999) { Refine(st, ax, true, sc); Refine(st, ay, false, sc); }
                    Dispatcher.BeginInvoke(new Action(delegate
                    {
                        S.AutoX = ax; S.AutoY = ay;
                        detectInfo.Text = "Found X: " + Range(ax) + " · Y: " + Range(ay) + (Zero(ax) || Zero(ay) ? "  (0 = no overlap found, pieces touch there)" : "");
                        Changed();
                    }));
                }
                catch (Exception ex) { Dispatcher.BeginInvoke(new Action(delegate { detectInfo.Text = "Detection failed: " + ex.Message; })); }
            });
        }

        static int MaxOf(int[] a) { int m = 1; foreach (int v in a) m = Math.Max(m, v); return m; }
        static bool Zero(int[] a) { foreach (int v in a) if (v == 0) return true; return false; }
        static string Range(int[] a)
        {
            if (a.Length == 0) return "—";
            int lo = int.MaxValue, hi = 0; foreach (int v in a) { lo = Math.Min(lo, v); hi = Math.Max(hi, v); }
            return lo == hi ? lo + " px" : lo + "–" + hi + " px";
        }

        /// <summary>Full-size check around the coarse overlap of the first pair at each boundary (±2 preview pixels).</summary>
        void Refine(Stitcher st, int[] o, bool horizontal, double sc)
        {
            int win = (int)Math.Ceiling(2 / sc) + 1;
            for (int i = 0; i < o.Length; i++)
            {
                if (o[i] <= 0) continue;
                StitchPiece A = null, B = null;
                int lanes = horizontal ? st.Rows : st.Cols;
                for (int l = 0; l < lanes && A == null; l++)
                {
                    StitchPiece a = horizontal ? st.Grid[l, i] : st.Grid[i, l], b = horizontal ? st.Grid[l, i + 1] : st.Grid[i + 1, l];
                    if (a != null && b != null) { A = a; B = b; }
                }
                if (A == null) continue;
                int wa, ha, wb, hb; byte[] pa = Img.Load(A.Path, out wa, out ha), pb = Img.Load(B.Path, out wb, out hb);
                int sizeA = horizontal ? wa : ha, len = horizontal ? Math.Min(ha, hb) : Math.Min(wa, wb);
                int lo = Math.Max(2, o[i] - win), hi = Math.Min(Math.Min(sizeA, horizontal ? wb : hb) - 1, o[i] + win);
                double best = double.MaxValue; int bo = o[i]; int step = Math.Max(1, len / 512);
                for (int ov = lo; ov <= hi; ov++)
                {
                    double sum = 0; int cnt = 0; int ss = Math.Max(1, ov / 24);
                    for (int t = 0; t < len; t += step)
                        for (int s = 0; s < ov; s += ss)
                        {
                            int ax = horizontal ? sizeA - ov + s : t, ay = horizontal ? t : sizeA - ov + s, bx = horizontal ? s : t, by = horizontal ? t : s;
                            int ia = (ay * wa + ax) * 4, ib = (by * wb + bx) * 4;
                            sum += Math.Abs(pa[ia] - pb[ib]) + Math.Abs(pa[ia + 1] - pb[ib + 1]) + Math.Abs(pa[ia + 2] - pb[ib + 2]); cnt++;
                        }
                    double v = sum / Math.Max(1, cnt);
                    if (v < best) { best = v; bo = ov; }
                }
                o[i] = bo;
            }
        }

        void Build()
        {
            if (pieces.Count == 0) { if (Status != null) Status("Add the texture pieces first"); return; }
            string path = outBox.Text.Trim();
            if (path.Length == 0) { if (Status != null) Status("Choose the output file"); return; }
            if (!path.ToLowerInvariant().EndsWith(".png")) path += ".png";
            building = true; go.IsEnabled = false; cancel.Visibility = Visibility.Visible; bar.Visibility = Visibility.Visible; bar.Value = 0;
            Stitcher st = Make(1); job = st; st.Gains = gains;
            if (st.Gains == null && S.ColorMatch) lock (gate)
            {   // gains from small copies
                Stitcher sm = Make(Math.Min(1, 2048.0 / Math.Max(1, Math.Max(st.W, st.H))));
                foreach (StitchPiece p in pieces) p.Px = LoadPiece(p, sm.Scale);
                sm.ComputeGains(); st.Gains = sm.Gains; gains = sm.Gains;
                foreach (StitchPiece p in pieces) p.Px = null;
            }
            DateTime t0 = DateTime.Now;
            Thread th = new Thread(delegate()
            {
                string err = null;
                lock (gate) try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(path));
                    using (PngStream png = new PngStream(path, st.W, st.H, S.Fast))
                        st.Render(delegate(int y, byte[] line) { png.Line(line); }, delegate(double v) { Dispatcher.BeginInvoke(new Action(delegate { bar.Value = v; })); });
                    if (st.Cancel) { try { File.Delete(path); } catch { } err = "Cancelled"; }
                }
                catch (OutOfMemoryException) { err = "Not enough memory — close other apps or use smaller pieces"; }
                catch (Exception ex) { err = ex.Message; }
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    building = false; go.IsEnabled = true; cancel.Visibility = Visibility.Collapsed; bar.Visibility = Visibility.Collapsed; job = null;
                    foreach (StitchPiece p in pieces) p.Px = null;
                    GC.Collect();
                    if (Status != null) Status(err != null ? "Stitch: " + err : "Stitched " + st.W + " × " + st.H + " → " + path + " in " + (DateTime.Now - t0).TotalSeconds.ToString("0.0") + " s");
                }));
            });
            th.IsBackground = true; th.Start();
        }
    }
}
