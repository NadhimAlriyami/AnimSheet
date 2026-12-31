// AnimSheet - Designed by Nadhim Al.riyami
// MaxRects bin packing with automatic sheet sizing and multi-page output, plus the pack job.
using System;
using System.Collections.Generic;
using System.IO;
using System.Threading.Tasks;

namespace AnimSheet
{
    public class Page
    {
        public int W, H;
        public string Name;   // per-folder sheets: the folder name (file becomes Sheet_Name.png)
        public List<SpriteItem> Items = new List<SpriteItem>();
        public byte[] Px, NormalPx;
        public object Bmp;
        public long Used;
    }

    public class PackResult
    {
        public List<Page> Pages = new List<Page>();
        public List<string> Warnings = new List<string>();
        public List<string> Hints = new List<string>();   // "how to get a smaller sheet" suggestions
        public string Error;
        public int Count, AliasCount;
        public Settings S;
    }

    class MaxRects
    {
        struct R { public int X, Y, W, H; }
        List<R> free = new List<R>();
        public MaxRects(int w, int h) { R r; r.X = 0; r.Y = 0; r.W = w; r.H = h; free.Add(r); }

        public bool Insert(int w0, int h0, int heur, bool allowRot, out int x, out int y, out bool rotated)
        {
            long b1 = long.MaxValue, b2 = long.MaxValue; int best = -1; bool bestRot = false;
            for (int i = 0; i < free.Count; i++)
            {
                R f = free[i];
                for (int o = 0; o < (allowRot && w0 != h0 ? 2 : 1); o++)
                {
                    int w = o == 0 ? w0 : h0, h = o == 0 ? h0 : w0;
                    if (f.W < w || f.H < h) continue;
                    long s1, s2; int dw = f.W - w, dh = f.H - h;
                    if (heur == 2) { s1 = Math.Max(dw, dh); s2 = Math.Min(dw, dh); }
                    else if (heur == 3) { s1 = (long)f.W * f.H - (long)w * h; s2 = Math.Min(dw, dh); }
                    else if (heur == 4) { s1 = f.Y + h; s2 = f.X; }
                    else { s1 = Math.Min(dw, dh); s2 = Math.Max(dw, dh); }
                    if (s1 < b1 || (s1 == b1 && s2 < b2)) { b1 = s1; b2 = s2; best = i; bestRot = o == 1; }
                }
            }
            rotated = bestRot;
            if (best < 0) { x = y = 0; return false; }
            int w2 = bestRot ? h0 : w0, h2 = bestRot ? w0 : h0;
            x = free[best].X; y = free[best].Y;
            int x2 = x + w2, y2 = y + h2;
            List<R> add = new List<R>();
            for (int i = free.Count - 1; i >= 0; i--)
            {
                R f = free[i];
                if (x >= f.X + f.W || x2 <= f.X || y >= f.Y + f.H || y2 <= f.Y) continue;
                free.RemoveAt(i);
                R n;
                if (x > f.X) { n = f; n.W = x - f.X; add.Add(n); }
                if (x2 < f.X + f.W) { n = f; n.X = x2; n.W = f.X + f.W - x2; add.Add(n); }
                if (y > f.Y) { n = f; n.H = y - f.Y; add.Add(n); }
                if (y2 < f.Y + f.H) { n = f; n.Y = y2; n.H = f.Y + f.H - y2; add.Add(n); }
            }
            for (int i = 0; i < add.Count; i++)
            {
                R a = add[i]; bool inside = false;
                for (int j = 0; j < free.Count && !inside; j++) inside = In(a, free[j]);
                for (int j = 0; j < add.Count && !inside; j++) if (j != i && In(a, add[j]) && !(In(add[j], a) && j > i)) inside = true;
                if (!inside) free.Add(a);
            }
            return true;
        }
        static bool In(R a, R b) { return a.X >= b.X && a.Y >= b.Y && a.X + a.W <= b.X + b.W && a.Y + a.H <= b.Y + b.H; }
    }

    static class Packer
    {
        class Layout
        {
            public int W, H; public long Area;
            public List<SpriteItem> Items = new List<SpriteItem>();
            public List<int> X = new List<int>(), Y = new List<int>();
            public List<bool> R = new List<bool>();
        }

        static Layout Run(List<SpriteItem> sorted, int W, int H, Settings s, int heur, bool needAll)
        {
            int pad = s.Padding, bw = W - 2 * s.BorderPadding + pad, bh = H - 2 * s.BorderPadding + pad;
            if (bw <= 0 || bh <= 0) return null;
            MaxRects bin = new MaxRects(bw, bh);
            Layout L = new Layout(); L.W = W; L.H = H;
            foreach (SpriteItem it in sorted)
            {
                int x, y; bool rot;
                if (bin.Insert(it.PW + pad, it.PH + pad, heur, CanRotate(s), out x, out y, out rot))
                {
                    L.Items.Add(it); L.X.Add(x + s.BorderPadding); L.Y.Add(y + s.BorderPadding); L.R.Add(rot);
                    L.Area += (long)it.PW * it.PH;
                }
                else if (needAll) return null;
            }
            return L;
        }

        /// <summary>Unity's sprite importer cannot read rotated rects, so rotation only applies when the .meta export is off.</summary>
        public static bool CanRotate(Settings s) { return s.AllowRotation && Exporter.RotationOk(s) && s.Layout == 0; }

        static List<List<SpriteItem>> Sorts(List<SpriteItem> items)
        {
            List<List<SpriteItem>> r = new List<List<SpriteItem>>();
            Comparison<SpriteItem>[] cmp = new Comparison<SpriteItem>[] {
                delegate(SpriteItem a, SpriteItem b) { int c = Math.Max(b.PW, b.PH).CompareTo(Math.Max(a.PW, a.PH)); return c != 0 ? c : (b.PW * b.PH).CompareTo(a.PW * a.PH); },
                delegate(SpriteItem a, SpriteItem b) { int c = ((long)b.PW * b.PH).CompareTo((long)a.PW * a.PH); return c != 0 ? c : b.PH.CompareTo(a.PH); },
                delegate(SpriteItem a, SpriteItem b) { int c = b.PH.CompareTo(a.PH); return c != 0 ? c : b.PW.CompareTo(a.PW); },
                delegate(SpriteItem a, SpriteItem b) { int c = b.PW.CompareTo(a.PW); return c != 0 ? c : b.PH.CompareTo(a.PH); } };
            foreach (Comparison<SpriteItem> c in cmp)
            {
                List<SpriteItem> l = new List<SpriteItem>(items);
                // stable: tie-break on name so the layout is deterministic
                l.Sort(delegate(SpriteItem a, SpriteItem b) { int k = c(a, b); return k != 0 ? k : string.CompareOrdinal(a.Name, b.Name); });
                r.Add(l);
            }
            return r;
        }

        // {sort, heuristic}: 1 best short side, 2 best long side, 3 best area, 4 bottom-left
        static readonly int[][] Auto = { new[] { 0, 1 }, new[] { 2, 4 }, new[] { 1, 1 }, new[] { 0, 3 }, new[] { 2, 1 }, new[] { 3, 1 } };

        static List<int[]> Combos(Settings s)
        {
            List<int[]> c = new List<int[]>();
            if (s.Heuristic == 0) c.AddRange(Auto);
            else for (int i = 0; i < 4; i++) c.Add(new[] { i, s.Heuristic });
            return c;
        }

        static Layout Fit(List<List<SpriteItem>> sorts, List<int[]> combos, int W, int H, Settings s)
        {
            foreach (int[] c in combos) { Layout L = Run(sorts[c[0]], W, H, s, c[1], true); if (L != null) return L; }
            return null;
        }

        static Layout Smallest(List<SpriteItem> items, List<List<SpriteItem>> sorts, List<int[]> combos, Settings s)
        {
            long area = 0; int mw = 0, mh = 0;
            bool canRot = CanRotate(s);
            foreach (SpriteItem it in items)
            {
                area += (long)(it.PW + s.Padding) * (it.PH + s.Padding);
                if (canRot) { int m = Math.Min(it.PW, it.PH); mw = Math.Max(mw, m); mh = Math.Max(mh, m); }
                else { mw = Math.Max(mw, it.PW); mh = Math.Max(mh, it.PH); }
            }
            int bp = 2 * s.BorderPadding, max = s.MaxSize;
            if (s.SizeMode == 0)
            {
                List<int[]> sizes = new List<int[]>();
                for (int w = 16; w <= max; w *= 2)
                    for (int h = 16; h <= max; h *= 2)
                    {
                        if (s.ForceSquare && w != h) continue;
                        if (w < mw + bp || h < mh + bp || (long)(w - bp + s.Padding) * (h - bp + s.Padding) < area) continue;
                        sizes.Add(new[] { w, h });
                    }
                sizes.Sort(delegate(int[] a, int[] b) { int c = (a[0] * (long)a[1]).CompareTo(b[0] * (long)b[1]); return c != 0 ? c : Math.Max(a[0], a[1]).CompareTo(Math.Max(b[0], b[1])); });
                foreach (int[] z in sizes) { Layout L = Fit(sorts, combos, z[0], z[1], s); if (L != null) return L; }
                return null;
            }
            // free size: binary search the smallest square that fits, then crop to what is used
            int lo = Math.Max(Math.Max(mw, mh) + bp, (int)Math.Ceiling(Math.Sqrt(area)) + bp - s.Padding);
            if (lo > max) return null;
            Layout best = Fit(sorts, combos, max, max, s);
            if (best == null) return null;
            int hi = max;
            while (lo < hi)
            {
                int mid = (lo + hi) / 2;
                Layout L = Fit(sorts, combos, mid, mid, s);
                if (L != null) { best = L; hi = mid; } else lo = mid + 1;
            }
            int uw = 0, uh = 0;
            for (int i = 0; i < best.Items.Count; i++)
            {
                SpriteItem it = best.Items[i]; bool rr = best.R[i];
                uw = Math.Max(uw, best.X[i] + (rr ? it.PH : it.PW)); uh = Math.Max(uh, best.Y[i] + (rr ? it.PW : it.PH));
            }
            uw += s.BorderPadding; uh += s.BorderPadding;
            if (s.SizeMode == 2) { uw = (uw + 3) / 4 * 4; uh = (uh + 3) / 4 * 4; }
            if (s.ForceSquare) uw = uh = Math.Max(uw, uh);
            best.W = uw; best.H = uh;
            return best;
        }

        static int P2(int v) { int p = 1; while (p < v) p *= 2; return p; }

        static int GridSide(int k, int cell, int pad, int bp) { return 2 * bp + k * (cell + pad) - pad; }

        /// <summary>When a grid sheet just misses the next smaller standard size, explain what would make it fit.</summary>
        static void GridHint(int n, int cw, int ch, int pad, int bp, int cols, Settings s, PackResult r)
        {
            if (s.SizeMode != 0) return;
            int rows = (n + cols - 1) / cols;
            int W = P2(GridSide(cols, cw, pad, bp)), H = P2(GridSide(rows, ch, pad, bp));
            if (s.ForceSquare) W = H = Math.Max(W, H);
            int big = Math.Max(W, H), target = big / 2;
            if (target < 64) return;
            int sprite = Math.Max(cw, ch) - 2 * s.Extrude;
            List<string> ways = new List<string>();
            // 1) same sprites, no padding / extrude
            int k1 = (int)Math.Floor((double)(target - 2 * bp) / Math.Max(cw - 2 * s.Extrude, ch - 2 * s.Extrude));
            if ((s.Padding > 0 || s.Extrude > 0) && k1 > 0 && (long)k1 * k1 >= n) ways.Add("Extrude 0 + Shape padding 0");
            // 2) slightly smaller sprites with the current padding
            int k = (int)Math.Ceiling(Math.Sqrt(n));
            int maxCell = (target - 2 * bp + pad) / k - pad;   // cell includes extrude
            int maxSprite = maxCell - 2 * s.Extrude;
            if (maxSprite >= sprite * 0.85 && maxSprite < sprite) ways.Add("sprites ≤ " + maxSprite + " px (now " + sprite + ")");
            // 3) not square
            if (s.ForceSquare)
            {
                int c2 = Math.Min(n, Math.Max(1, (target - 2 * bp + pad) / (cw + pad)));
                int r2 = (n + c2 - 1) / c2;
                int W2 = P2(GridSide(c2, cw, pad, bp)), H2 = P2(GridSide(r2, ch, pad, bp));
                if (Math.Max(W2, H2) <= big && (long)W2 * H2 < (long)big * big) ways.Add("Force square off (" + W2 + "×" + H2 + ")");
            }
            if (ways.Count > 0)
                r.Hints.Add(n + " cells of " + cw + " px need a " + big + " sheet. To fit " + target + (s.ForceSquare ? "×" + target : "") + ": " + string.Join(", or ", ways) + ".");
        }

        /// <summary>Auto columns: try every column count and keep the one whose final sheet (after the Size rule and
        /// Force square) uses the least area — fewest pages first, then the squarest sheet.</summary>
        static int BestCols(int n, int cw, int ch, int pad, int bp, int maxCols, int maxRows, Settings s)
        {
            int best = 1; long bestArea = long.MaxValue, bestContent = long.MaxValue; int bestPages = int.MaxValue, bestDiff = int.MaxValue;
            for (int cols = 1; cols <= Math.Min(n, maxCols); cols++)
            {
                int perPage = cols * maxRows, pages = (n + perPage - 1) / perPage, onFirst = Math.Min(n, perPage);
                int rows = (onFirst + cols - 1) / cols;
                int W = 2 * bp + cols * (cw + pad) - pad, H = 2 * bp + rows * (ch + pad) - pad;
                int cW = W, cH = H;   // content size before rounding up
                if (s.SizeMode == 0) { W = P2(W); H = P2(H); }
                else if (s.SizeMode == 2) { W = (W + 3) / 4 * 4; H = (H + 3) / 4 * 4; }
                if (s.ForceSquare) W = H = Math.Max(W, H);
                if (W > s.MaxSize || H > s.MaxSize) continue;
                long area = (long)W * H * pages, content = (long)Math.Max(cW, cH) * Math.Max(cW, cH); int diff = Math.Abs(cW - cH);
                // fewest pages, smallest texture, then the most compact, squarest arrangement of the cells themselves
                bool better = pages < bestPages || (pages == bestPages && (area < bestArea || (area == bestArea && (content < bestContent || (content == bestContent && diff < bestDiff)))));
                if (better) { best = cols; bestArea = area; bestPages = pages; bestDiff = diff; bestContent = content; }
            }
            return best;
        }

        /// <summary>Uniform cells filled left-to-right, top-to-bottom in the sprite order (flipbook layout).</summary>
        static void PackGrid(List<SpriteItem> items, Settings s, PackResult r)
        {
            int pad = s.Padding, e2 = 2 * s.Extrude, bp = s.BorderPadding, cw = 0, ch = 0;
            foreach (SpriteItem it in items) { it.PW = it.TW + e2; it.PH = it.TH + e2; it.Placed = false; it.Rot = false; cw = Math.Max(cw, it.PW); ch = Math.Max(ch, it.PH); }
            int lim = s.MaxSize - 2 * bp;
            if (cw > lim || ch > lim) { r.Error = "A frame (" + cw + "×" + ch + ") does not fit in a " + s.MaxSize + " sheet. Raise Max size or lower Scale."; return; }
            int n = items.Count;
            int maxCols = Math.Max(1, (lim + pad) / (cw + pad)), maxRows = Math.Max(1, (lim + pad) / (ch + pad));
            int rowsMax = s.GridRows > 0 ? Math.Min(s.GridRows, maxRows) : maxRows;
            int cols = s.GridCols > 0 ? Math.Max(1, Math.Min(Math.Min(s.GridCols, maxCols), n))
                     : s.GridRows > 0 ? Math.Max(1, Math.Min(maxCols, (n + rowsMax - 1) / rowsMax))
                     : BestCols(n, cw, ch, pad, bp, maxCols, maxRows, s);
            int perPage = cols * rowsMax;
            GridHint(n, cw, ch, pad, bp, cols, s, r);
            if (!s.Multipack && n > perPage) { r.Error = n + " frames do not fit in one " + s.MaxSize + " sheet with " + cols + " columns" + (s.GridRows > 0 ? " × " + rowsMax + " rows" : "") + ". Raise Max size or the row count, lower Scale or turn on Multipack."; return; }
            for (int start = 0; start < n; start += perPage)
            {
                int count = Math.Min(perPage, n - start), rows = (count + cols - 1) / cols;
                int W = 2 * bp + cols * (cw + pad) - pad, H = 2 * bp + rows * (ch + pad) - pad;
                if (s.SizeMode == 0) { W = P2(W); H = P2(H); }
                else if (s.SizeMode == 2) { W = (W + 3) / 4 * 4; H = (H + 3) / 4 * 4; }
                if (s.ForceSquare) W = H = Math.Max(W, H);
                Page p = new Page(); p.W = W; p.H = H;
                for (int k = 0; k < count; k++)
                {
                    SpriteItem it = items[start + k];
                    int c = k % cols, row = k / cols;
                    it.Page = r.Pages.Count;
                    it.X = bp + c * (cw + pad) + s.Extrude + (cw - it.PW) / 2;
                    it.Y = bp + row * (ch + pad) + s.Extrude + (ch - it.PH);
                    it.Placed = true;
                    p.Items.Add(it); p.Used += (long)it.TW * it.TH;
                }
                r.Pages.Add(p);
            }
        }

        public static void Pack(List<SpriteItem> items, Settings s, PackResult r)
        {
            if (s.Layout == 1) { PackGrid(items, s, r); return; }
            int e2 = 2 * s.Extrude, lim = s.MaxSize - 2 * s.BorderPadding;
            foreach (SpriteItem it in items)
            {
                it.PW = it.TW + e2; it.PH = it.TH + e2; it.Placed = false; it.Rot = false;
                if (it.PW > lim || it.PH > lim)
                {
                    r.Error = "\"" + it.Name + "\" (" + it.TW + "×" + it.TH + ") does not fit in a " + s.MaxSize + "×" + s.MaxSize + " sheet. Raise Max size or lower Scale.";
                    return;
                }
            }
            List<int[]> combos = Combos(s);
            List<SpriteItem> rest = new List<SpriteItem>(items);
            while (rest.Count > 0)
            {
                List<List<SpriteItem>> sorts = Sorts(rest);
                Layout L = Smallest(rest, sorts, combos, s);
                if (L == null)
                {
                    if (!s.Multipack)
                    {
                        r.Error = "The sprites do not fit in one " + s.MaxSize + "×" + s.MaxSize + " sheet. Raise Max size, lower Scale, or turn on Multipack.";
                        return;
                    }
                    foreach (int[] c in combos)
                    {
                        Layout t = Run(sorts[c[0]], s.MaxSize, s.MaxSize, s, c[1], false);
                        if (t != null && (L == null || t.Area > L.Area)) L = t;
                    }
                    if (L == null || L.Items.Count == 0) { r.Error = "Packing failed."; return; }
                }
                Page p = new Page(); p.W = L.W; p.H = L.H;
                for (int i = 0; i < L.Items.Count; i++)
                {
                    SpriteItem it = L.Items[i];
                    it.Page = r.Pages.Count; it.X = L.X[i] + s.Extrude; it.Y = L.Y[i] + s.Extrude; it.Placed = true; it.Rot = L.R[i];
                    p.Items.Add(it); p.Used += (long)it.TW * it.TH;
                }
                r.Pages.Add(p);
                HashSet<SpriteItem> done = new HashSet<SpriteItem>(L.Items);
                rest.RemoveAll(delegate(SpriteItem x) { return done.Contains(x); });
            }
        }
    }

    static class Job
    {
        static void Prep(SpriteItem sp, Settings s)
        {
            DateTime st = File.GetLastWriteTimeUtc(sp.Path);
            if (sp.Raw == null || st != sp.Stamp)
            {
                sp.Raw = Img.Load(sp.Path, out sp.RawW, out sp.RawH);
                sp.Stamp = st; sp.PrepKey = null;
            }
            if (sp.NormalPath != null)
            {
                DateTime ns = File.GetLastWriteTimeUtc(sp.NormalPath);
                if (sp.NRaw == null || ns != sp.NStamp)
                {
                    int nw, nh;
                    byte[] n = Img.Load(sp.NormalPath, out nw, out nh);
                    sp.NRaw = (nw == sp.RawW && nh == sp.RawH) ? n : new byte[0];
                    sp.NStamp = ns; sp.PrepKey = null;
                }
            }
            else sp.NRaw = null;
            bool trim = s.Trim && s.Layout == 0;
            int dw, dh;
            if (sp.TargetW > 0 && sp.TargetH > 0) { dw = sp.TargetW; dh = sp.TargetH; }
            else if (sp.FW > 0 || sp.FH > 0)
            {   // folder size: fit inside W×H keeping the aspect ratio, or exact W×H
                if (sp.FKeep)
                {
                    double k = Math.Min(sp.FW > 0 ? (double)sp.FW / sp.RawW : double.MaxValue, sp.FH > 0 ? (double)sp.FH / sp.RawH : double.MaxValue);
                    dw = Math.Max(1, (int)Math.Round(sp.RawW * k)); dh = Math.Max(1, (int)Math.Round(sp.RawH * k));
                }
                else { dw = sp.FW > 0 ? sp.FW : sp.RawW; dh = sp.FH > 0 ? sp.FH : sp.RawH; }
            }
            else { double sc = sp.FScale > 0 ? sp.FScale : s.Scale; dw = Math.Max(1, (int)Math.Round(sp.RawW * sc)); dh = Math.Max(1, (int)Math.Round(sp.RawH * sc)); }
            int flt = sp.Filter >= 0 ? sp.Filter : sp.FFilter >= 0 ? sp.FFilter : s.Resize;
            string ck = s.ChromaKey ? s.KeyColor + "/" + s.KeyTolerance + "/" + s.KeySpill : "-";
            string key = dw + "x" + dh + "|" + flt + "|" + ck + "|" + trim + "|" + s.AlphaThreshold + "|" + s.TrimMargin + "|" + sp.HasBorder + "|" + sp.NormalPath;
            if (key == sp.PrepKey) return;
            bool hasN = sp.NRaw != null && sp.NRaw.Length > 0;
            byte[] src = s.ChromaKey ? Img.ChromaKey(sp.Raw, s.KeyColor, s.KeyTolerance, s.KeySpill) : sp.Raw;
            if (dw == sp.RawW && dh == sp.RawH) { sp.Px = src; sp.W = sp.RawW; sp.H = sp.RawH; sp.NPx = hasN ? sp.NRaw : null; }
            else
            {
                sp.Px = Img.ScaleTo(src, sp.RawW, sp.RawH, dw, dh, flt); sp.W = dw; sp.H = dh;
                sp.NPx = hasN ? Img.ScaleTo(sp.NRaw, sp.RawW, sp.RawH, dw, dh, Math.Min(flt, 1)) : null;
            }
            if (trim && !sp.HasBorder) Img.TrimRect(sp.Px, sp.W, sp.H, s.AlphaThreshold, s.TrimMargin, out sp.TX, out sp.TY, out sp.TW, out sp.TH);
            else { sp.TX = 0; sp.TY = 0; sp.TW = sp.W; sp.TH = sp.H; }
            sp.Hash = Img.Hash(sp.Px, sp.W, sp.TX, sp.TY, sp.TW, sp.TH, 0);
            if (sp.NPx != null) sp.Hash = Img.Hash(sp.NPx, sp.W, sp.TX, sp.TY, sp.TW, sp.TH, sp.Hash);
            sp.Thumb = Img.Thumb(sp.Px, sp.W, sp.H, 56);
            sp.PrepKey = key;
        }

        static void PrepOutline(SpriteItem sp, Settings s)
        {
            sp.Outline = null; sp.Physics = null;
            if (sp.Px == null) return;
            if (s.OutlineMode == 1) sp.Outline = Hull.Convex(sp.Px, sp.W, sp.TX, sp.TY, sp.TW, sp.TH, s.AlphaThreshold, Math.Max(3, s.OutlineVerts));
            if (s.Engine != 0) return;
            if (s.PhysMode == 2) sp.Physics = Collider.Tight(sp.Px, sp.W, sp.TX, sp.TY, sp.TW, sp.TH, s.PhysAlpha, s.PhysTol, s.PhysMinArea, s.PhysHoles);
            else if (s.PhysMode == 1)
            {
                double[] c = sp.Outline ?? Hull.Convex(sp.Px, sp.W, sp.TX, sp.TY, sp.TW, sp.TH, s.AlphaThreshold, Math.Max(3, s.OutlineVerts));
                if (c != null) sp.Physics = new List<double[]> { c };
            }
        }

        /// <summary>Bakes the reversed frames of every animation into the sequence: 1..N, then N-1..2, numbered on from N.</summary>
        static List<SpriteItem> PingPong(List<SpriteItem> ok, int clipMode)
        {
            Dictionary<string, List<SpriteItem>> groups = Exporter.Groups(ok, clipMode);
            if (groups.Count == 0 && ok.Count > 2) { groups = new Dictionary<string, List<SpriteItem>>(); groups["all"] = ok; }
            Dictionary<SpriteItem, List<SpriteItem>> lastOf = new Dictionary<SpriteItem, List<SpriteItem>>();
            foreach (List<SpriteItem> g in groups.Values)
            {
                if (g.Count < 3) continue;
                SpriteItem lastInSeq = null; int pos = -1;
                foreach (SpriteItem it in g) { int i = ok.IndexOf(it); if (i > pos) { pos = i; lastInSeq = it; } }
                lastOf[lastInSeq] = g;
            }
            System.Text.RegularExpressions.Regex rx = new System.Text.RegularExpressions.Regex(@"^(.*?)(\d+)$");
            List<SpriteItem> seq = new List<SpriteItem>();
            foreach (SpriteItem it in ok)
            {
                seq.Add(it);
                List<SpriteItem> g;
                if (!lastOf.TryGetValue(it, out g)) continue;
                SpriteItem last = g[g.Count - 1];
                System.Text.RegularExpressions.Match m = rx.Match(last.Name);
                string prefix = m.Success ? m.Groups[1].Value : last.Name + "_";
                int width = m.Success ? m.Groups[2].Value.Length : 2;
                long num = 0;
                if (m.Success && m.Groups[2].Value.Length <= 15) long.TryParse(m.Groups[2].Value, out num);
                else num = g.Count;
                for (int k = g.Count - 2, j = 1; k >= 1; k--, j++)
                    seq.Add(g[k].CloneAs(prefix + (num + j).ToString().PadLeft(width, '0')));
            }
            return seq;
        }

        public static PackResult Run(SpriteItem[] sprites, Settings s)
        {
            PackResult r = new PackResult(); r.S = s;
            if (s.MaxSize <= 0) s.MaxSize = 8192;   // Auto: the packer already picks the smallest standard size that fits
            try
            {
                Parallel.ForEach(sprites, delegate(SpriteItem sp)
                {
                    try { Prep(sp, s); PrepOutline(sp, s); sp.Error = null; }
                    catch (Exception ex) { sp.Error = ex.Message; sp.Raw = null; sp.Px = null; sp.PrepKey = null; }
                });
                List<SpriteItem> ok = new List<SpriteItem>(), unique = new List<SpriteItem>();
                Dictionary<string, SpriteItem> seen = new Dictionary<string, SpriteItem>();
                Func<SpriteItem, string> sheetOf = delegate(SpriteItem x) { return (x.CopyOf ?? x).SheetKey ?? ""; };
                bool split = false; foreach (SpriteItem x in sprites) if (!string.IsNullOrEmpty(x.SheetKey)) { split = true; break; }
                bool normals = false;
                foreach (SpriteItem sp in sprites)
                {
                    sp.AliasOf = null; sp.Placed = false; sp.Rot = false;
                    if (sp.FSkip) continue;   // folder switched off in the Folders tab
                    if (sp.Error != null) { r.Warnings.Add(Path.GetFileName(sp.Path) + ": " + sp.Error); continue; }
                    if (sp.NRaw != null && sp.NRaw.Length == 0) r.Warnings.Add(Path.GetFileName(sp.NormalPath) + ": normal map size differs from its sprite, ignored");
                    if (sp.NPx != null) normals = true;
                    ok.Add(sp);
                    if (s.Aliases && s.Layout == 0)
                    {
                        string k = sheetOf(sp) + "|" + sp.Hash + ":" + sp.TW + "x" + sp.TH;   // duplicates are shared only inside the same sheet
                        SpriteItem first;
                        if (seen.TryGetValue(k, out first)) { sp.AliasOf = first; r.AliasCount++; continue; }
                        seen[k] = sp;
                    }
                    unique.Add(sp);
                }
                r.Count = ok.Count;
                if (ok.Count == 0) return r;
                if (s.PingPong && s.Layout == 1)
                {
                    ok = PingPong(ok, s.ClipMode);
                    unique = new List<SpriteItem>(ok);
                }
                if (!split) Packer.Pack(unique, s, r);
                else
                {
                    // one sheet per folder, in list order; a folder that is too big still gets extra pages
                    List<string> order = new List<string>();
                    Dictionary<string, List<SpriteItem>> bySheet = new Dictionary<string, List<SpriteItem>>();
                    foreach (SpriteItem sp in unique)
                    {
                        string k = sheetOf(sp); List<SpriteItem> l;
                        if (!bySheet.TryGetValue(k, out l)) { bySheet[k] = l = new List<SpriteItem>(); order.Add(k); }
                        l.Add(sp);
                    }
                    foreach (string k in order)
                    {
                        int start = r.Pages.Count;
                        Packer.Pack(bySheet[k], s, r);
                        if (r.Error != null) { if (k.Length > 0) r.Error = "Folder \"" + k + "\": " + r.Error; break; }
                        int made = r.Pages.Count - start;
                        if (k.Length > 0) for (int j = 0; j < made; j++) r.Pages[start + j].Name = made > 1 ? k + "_" + j : k;
                    }
                }
                if (r.Error != null) { r.Pages.Clear(); return r; }
                foreach (SpriteItem sp in ok)
                    if (sp.AliasOf != null) { sp.Page = sp.AliasOf.Page; sp.X = sp.AliasOf.X; sp.Y = sp.AliasOf.Y; sp.Rot = sp.AliasOf.Rot; sp.Placed = true; r.Pages[sp.Page].Items.Add(sp); }
                foreach (Page p in r.Pages)
                {
                    p.Px = new byte[p.W * p.H * 4];
                    if (normals)
                    {
                        p.NormalPx = new byte[p.Px.Length];
                        for (int i = 0; i < p.NormalPx.Length; i += 4) { p.NormalPx[i] = 255; p.NormalPx[i + 1] = 128; p.NormalPx[i + 2] = 128; p.NormalPx[i + 3] = 255; }
                    }
                    foreach (SpriteItem it in p.Items)
                    {
                        if (it.AliasOf != null) continue;
                        if (it.Rot)
                        {
                            Img.Blit(p.Px, p.W, Img.RotateCW(it.Px, it.W, it.TX, it.TY, it.TW, it.TH), it.TH, 0, 0, it.TH, it.TW, it.X, it.Y, s.Extrude);
                            if (normals && it.NPx != null) Img.Blit(p.NormalPx, p.W, Img.RotateCW(it.NPx, it.W, it.TX, it.TY, it.TW, it.TH), it.TH, 0, 0, it.TH, it.TW, it.X, it.Y, s.Extrude);
                        }
                        else
                        {
                            Img.Blit(p.Px, p.W, it.Px, it.W, it.TX, it.TY, it.TW, it.TH, it.X, it.Y, s.Extrude);
                            if (normals && it.NPx != null) Img.Blit(p.NormalPx, p.W, it.NPx, it.W, it.TX, it.TY, it.TW, it.TH, it.X, it.Y, s.Extrude);
                        }
                    }
                    if (s.AlphaBleed) Img.Bleed(p.Px, p.W, p.H, 4);
                    if (s.Premultiply) Img.Premultiply(p.Px);
                    p.Bmp = Img.ToBitmap(p.Px, p.W, p.H);
                }
            }
            catch (Exception ex) { r.Error = ex.Message; r.Pages.Clear(); }
            return r;
        }
    }
}
