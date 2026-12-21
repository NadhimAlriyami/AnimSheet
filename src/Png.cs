// AnimSheet - Designed by Nadhim Al.riyami
// PNG writer with maximum deflate + adaptive row filters, a 256-colour quantizer (median cut + dithering),
// and optional pngquant.exe / zopflipng.exe when they sit next to AnimSheet.exe.
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.IO.Compression;

namespace AnimSheet
{
    static class Png
    {
        public static readonly string[] ModeNames = { "Standard", "Smaller — lossless (max compression)", "Smallest — 256 colours (lossy)" };

        static string Tool(string exe)
        {
            string p = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, exe);
            return File.Exists(p) ? p : null;
        }

        static bool Run(string exe, string args)
        {
            try
            {
                ProcessStartInfo si = new ProcessStartInfo(exe, args);
                si.CreateNoWindow = true; si.UseShellExecute = false; si.WindowStyle = ProcessWindowStyle.Hidden;
                using (Process p = Process.Start(si))
                {
                    if (!p.WaitForExit(180000)) { try { p.Kill(); } catch { } return false; }
                    return p.ExitCode == 0 || p.ExitCode == 99;   // pngquant 99 = quality not reached (kept original)
                }
            }
            catch { return false; }
        }

        /// <summary>mode 0 standard, 1 lossless smaller, 2 palette. Returns a short note about the tool used.</summary>
        public static string Save(string path, byte[] bgra, int w, int h, int mode, int colors, bool dither)
        {
            if (mode <= 0) { Img.SavePng(path, bgra, w, h); return null; }
            if (mode == 2)
            {
                string pq = Tool("pngquant.exe");
                WriteRgba(path, bgra, w, h);
                if (pq != null && Run(pq, "--force --skip-if-larger --speed 1 --quality=70-98 " + Math.Max(2, Math.Min(256, colors)) + (dither ? "" : " --nofs") + " --output \"" + path + "\" \"" + path + "\""))
                    return "pngquant";
                WritePalette(path, bgra, w, h, colors, dither);
                return "palette";
            }
            WriteRgba(path, bgra, w, h);
            string zp = Tool("zopflipng.exe");
            if (zp != null && Run(zp, "-y \"" + path + "\" \"" + path + "\"")) return "zopflipng";
            return "deflate";
        }

        // ------------------------------------------------------------------ writer

        static readonly uint[] CrcTable = MakeCrc();
        static uint[] MakeCrc()
        {
            uint[] t = new uint[256];
            for (uint n = 0; n < 256; n++) { uint c = n; for (int k = 0; k < 8; k++) c = (c & 1) != 0 ? 0xEDB88320u ^ (c >> 1) : c >> 1; t[n] = c; }
            return t;
        }

        static void Chunk(Stream s, string type, byte[] data)
        {
            byte[] len = { (byte)(data.Length >> 24), (byte)(data.Length >> 16), (byte)(data.Length >> 8), (byte)data.Length };
            s.Write(len, 0, 4);
            byte[] tb = System.Text.Encoding.ASCII.GetBytes(type);
            s.Write(tb, 0, 4); s.Write(data, 0, data.Length);
            uint c = 0xFFFFFFFFu;
            foreach (byte b in tb) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
            foreach (byte b in data) c = CrcTable[(c ^ b) & 0xFF] ^ (c >> 8);
            c ^= 0xFFFFFFFFu;
            byte[] cb = { (byte)(c >> 24), (byte)(c >> 16), (byte)(c >> 8), (byte)c };
            s.Write(cb, 0, 4);
        }

        static byte[] Zlib(byte[] raw)
        {
            using (MemoryStream ms = new MemoryStream())
            {
                ms.WriteByte(0x78); ms.WriteByte(0xDA);
                using (DeflateStream ds = new DeflateStream(ms, CompressionLevel.Optimal, true)) ds.Write(raw, 0, raw.Length);
                uint a = 1, b = 0;
                foreach (byte x in raw) { a = (a + x) % 65521; b = (b + a) % 65521; }
                uint ad = (b << 16) | a;
                ms.WriteByte((byte)(ad >> 24)); ms.WriteByte((byte)(ad >> 16)); ms.WriteByte((byte)(ad >> 8)); ms.WriteByte((byte)ad);
                return ms.ToArray();
            }
        }

        static void Write(string path, int w, int h, byte colorType, byte[] plte, byte[] trns, byte[] raw)
        {
            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write))
            {
                fs.Write(new byte[] { 137, 80, 78, 71, 13, 10, 26, 10 }, 0, 8);
                byte[] ih = { (byte)(w >> 24), (byte)(w >> 16), (byte)(w >> 8), (byte)w, (byte)(h >> 24), (byte)(h >> 16), (byte)(h >> 8), (byte)h, 8, colorType, 0, 0, 0 };
                Chunk(fs, "IHDR", ih);
                if (plte != null) Chunk(fs, "PLTE", plte);
                if (trns != null && trns.Length > 0) Chunk(fs, "tRNS", trns);
                Chunk(fs, "IDAT", Zlib(raw));
                Chunk(fs, "IEND", new byte[0]);
            }
        }

        static int Paeth(int a, int b, int c)
        {
            int p = a + b - c, pa = Math.Abs(p - a), pb = Math.Abs(p - b), pc = Math.Abs(p - c);
            return pa <= pb && pa <= pc ? a : pb <= pc ? b : c;
        }

        /// <summary>32-bit RGBA, each row gets the filter with the smallest sum (standard PNG heuristic).</summary>
        static void WriteRgba(string path, byte[] bgra, int w, int h)
        {
            int stride = w * 4;
            byte[] raw = new byte[(stride + 1) * h], prev = new byte[stride], cur = new byte[stride];
            byte[][] cand = new byte[5][];
            for (int f = 0; f < 5; f++) cand[f] = new byte[stride];
            for (int y = 0; y < h; y++)
            {
                int o = y * stride;
                for (int x = 0; x < w; x++)
                {
                    int i = o + x * 4;
                    byte a = bgra[i + 3];
                    // fully transparent pixels: zero the colour so they compress to nothing
                    if (a == 0) { cur[x * 4] = cur[x * 4 + 1] = cur[x * 4 + 2] = cur[x * 4 + 3] = 0; }
                    else { cur[x * 4] = bgra[i + 2]; cur[x * 4 + 1] = bgra[i + 1]; cur[x * 4 + 2] = bgra[i]; cur[x * 4 + 3] = a; }
                }
                long best = long.MaxValue; int bf = 0;
                for (int f = 0; f < 5; f++)
                {
                    byte[] c = cand[f]; long sum = 0;
                    for (int i = 0; i < stride; i++)
                    {
                        int left = i >= 4 ? cur[i - 4] : 0, up = prev[i], ul = i >= 4 ? prev[i - 4] : 0, v;
                        switch (f) { case 0: v = cur[i]; break; case 1: v = cur[i] - left; break; case 2: v = cur[i] - up; break; case 3: v = cur[i] - ((left + up) >> 1); break; default: v = cur[i] - Paeth(left, up, ul); break; }
                        c[i] = (byte)v; int sv = (sbyte)c[i]; sum += sv < 0 ? -sv : sv;
                    }
                    if (sum < best) { best = sum; bf = f; }
                }
                raw[y * (stride + 1)] = (byte)bf;
                Buffer.BlockCopy(cand[bf], 0, raw, y * (stride + 1) + 1, stride);
                byte[] t = prev; prev = cur; cur = t;
            }
            Write(path, w, h, 6, null, null, raw);
        }

        // ------------------------------------------------------------------ quantizer

        class Bucket { public long N, R, G, B, A; public int Key; }

        class Box
        {
            public List<Bucket> Items = new List<Bucket>();
            public int Ch; public int Range; public long N;
            public void Measure()
            {
                int[] lo = { 255, 255, 255, 255 }, hi = { 0, 0, 0, 0 }; N = 0;
                foreach (Bucket b in Items)
                {
                    N += b.N;
                    int[] v = Avg(b);
                    for (int c = 0; c < 4; c++) { if (v[c] < lo[c]) lo[c] = v[c]; if (v[c] > hi[c]) hi[c] = v[c]; }
                }
                Range = -1;
                for (int c = 0; c < 4; c++) if (hi[c] - lo[c] > Range) { Range = hi[c] - lo[c]; Ch = c; }
            }
        }

        static int[] Avg(Bucket b) { return new[] { (int)(b.R / b.N), (int)(b.G / b.N), (int)(b.B / b.N), (int)(b.A / b.N) }; }

        static void WritePalette(string path, byte[] bgra, int w, int h, int colors, bool dither)
        {
            colors = Math.Max(2, Math.Min(256, colors));
            int n = w * h;
            // histogram on 6-bit buckets, sums kept at full precision; all fully transparent pixels share one entry
            Dictionary<int, Bucket> hist = new Dictionary<int, Bucket>();
            bool anyClear = false;
            for (int i = 0; i < n; i++)
            {
                int o = i * 4; int a = bgra[o + 3];
                if (a == 0) { anyClear = true; continue; }
                int key = ((bgra[o + 2] >> 2) << 18) | ((bgra[o + 1] >> 2) << 12) | ((bgra[o] >> 2) << 6) | (a >> 2);
                Bucket b;
                if (!hist.TryGetValue(key, out b)) { b = new Bucket(); b.Key = key; hist[key] = b; }
                b.N++; b.R += bgra[o + 2]; b.G += bgra[o + 1]; b.B += bgra[o]; b.A += a;
            }
            int slots = colors - (anyClear ? 1 : 0);
            List<int[]> pal = new List<int[]>();
            if (anyClear) pal.Add(new[] { 0, 0, 0, 0 });
            if (hist.Count > 0)
            {
                List<Box> boxes = new List<Box>();
                Box first = new Box(); first.Items.AddRange(hist.Values); first.Measure(); boxes.Add(first);
                while (boxes.Count < slots)
                {
                    Box pick = null; double score = -1;
                    foreach (Box bx in boxes)
                        if (bx.Items.Count > 1 && bx.Range > 0) { double sc = bx.Range * Math.Sqrt(bx.N); if (sc > score) { score = sc; pick = bx; } }
                    if (pick == null) break;
                    int ch = pick.Ch;
                    pick.Items.Sort(delegate(Bucket a, Bucket b) { return Avg(a)[ch].CompareTo(Avg(b)[ch]); });
                    long half = pick.N / 2, acc = 0; int cut = 1;
                    for (int i = 0; i < pick.Items.Count - 1; i++) { acc += pick.Items[i].N; if (acc >= half) { cut = i + 1; break; } }
                    Box nb = new Box(); nb.Items.AddRange(pick.Items.GetRange(cut, pick.Items.Count - cut));
                    pick.Items.RemoveRange(cut, pick.Items.Count - cut);
                    pick.Measure(); nb.Measure(); boxes.Add(nb);
                }
                foreach (Box bx in boxes)
                {
                    long r = 0, g = 0, b = 0, a = 0, cnt = 0;
                    foreach (Bucket k in bx.Items) { r += k.R; g += k.G; b += k.B; a += k.A; cnt += k.N; }
                    pal.Add(new[] { (int)(r / cnt), (int)(g / cnt), (int)(b / cnt), (int)(a / cnt) });
                }
            }
            // transparent entries first so tRNS stays short
            pal.Sort(delegate(int[] x, int[] y) { return x[3].CompareTo(y[3]); });
            int pc = pal.Count;
            Dictionary<int, byte> near = new Dictionary<int, byte>();
            Func<int, int, int, int, byte> find = delegate(int r, int g, int b, int a)
            {
                if (a == 0 && anyClear) return 0;
                int key = (r << 24) ^ (g << 16) ^ (b << 8) ^ a;
                byte idx;
                if (near.TryGetValue(key, out idx)) return idx;
                long best = long.MaxValue;
                for (int i = 0; i < pc; i++)
                {
                    int[] p = pal[i];
                    long dr = p[0] - r, dg = p[1] - g, db = p[2] - b, da = p[3] - a;
                    long dist = (dr * dr * 3 + dg * dg * 4 + db * db * 2) * (a + 1) / 256 + da * da * 6;
                    if (dist < best) { best = dist; idx = (byte)i; }
                }
                if (near.Count < 400000) near[key] = idx;
                return idx;
            };
            byte[] raw = new byte[(w + 1) * h];
            float[] err = dither ? new float[(w + 2) * 2 * 4] : null;
            for (int y = 0; y < h; y++)
            {
                raw[y * (w + 1)] = 0;
                int curRow = (y & 1) * (w + 2) * 4, nextRow = ((y + 1) & 1) * (w + 2) * 4;
                if (dither) Array.Clear(err, nextRow, (w + 2) * 4);
                for (int x = 0; x < w; x++)
                {
                    int o = (y * w + x) * 4;
                    int r = bgra[o + 2], g = bgra[o + 1], b = bgra[o], a = bgra[o + 3];
                    if (dither && a != 0)
                    {
                        int e = curRow + (x + 1) * 4;
                        r = Cl(r + err[e]); g = Cl(g + err[e + 1]); b = Cl(b + err[e + 2]); a = Math.Max(1, Cl(a + err[e + 3]));
                    }
                    byte idx = find(r, g, b, a);
                    raw[y * (w + 1) + 1 + x] = idx;
                    if (dither && bgra[o + 3] != 0)
                    {
                        int[] p = pal[idx];
                        float[] d = { r - p[0], g - p[1], b - p[2], a - p[3] };
                        for (int c = 0; c < 4; c++)
                        {
                            float v = d[c] * 0.85f;   // slightly damped Floyd-Steinberg: less noise on flat UI colours
                            err[curRow + (x + 2) * 4 + c] += v * 7 / 16;
                            err[nextRow + x * 4 + c] += v * 3 / 16;
                            err[nextRow + (x + 1) * 4 + c] += v * 5 / 16;
                            err[nextRow + (x + 2) * 4 + c] += v * 1 / 16;
                        }
                    }
                }
                if (dither) Array.Clear(err, curRow, (w + 2) * 4);
            }
            byte[] plte = new byte[pc * 3];
            int lastAlpha = -1;
            for (int i = 0; i < pc; i++) { plte[i * 3] = (byte)pal[i][0]; plte[i * 3 + 1] = (byte)pal[i][1]; plte[i * 3 + 2] = (byte)pal[i][2]; if (pal[i][3] < 255) lastAlpha = i; }
            byte[] trns = new byte[lastAlpha + 1];
            for (int i = 0; i <= lastAlpha; i++) trns[i] = (byte)pal[i][3];
            Write(path, w, h, 3, plte, trns, raw);
        }

        static int Cl(float v) { return v < 0 ? 0 : v > 255 ? 255 : (int)(v + 0.5f); }
    }
}
