// AnimSheet - Designed by Nadhim Al.riyami
// Pixel work on straight-alpha BGRA byte arrays: load, scale, trim, extrude, alpha bleed, save.
using System;
using System.Collections.Generic;
using System.IO;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AnimSheet
{
    static class Img
    {
        public static byte[] Load(string path, out int w, out int h)
        {
            if (Path.GetExtension(path).ToLowerInvariant() == ".tga") return Tga.Load(path, out w, out h);
            using (FileStream fs = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.ReadWrite))
            {
                BitmapDecoder d = BitmapDecoder.Create(fs, BitmapCreateOptions.PreservePixelFormat | BitmapCreateOptions.IgnoreColorProfile, BitmapCacheOption.OnLoad);
                BitmapSource f = d.Frames[0];
                if (f.Format != PixelFormats.Bgra32) f = new FormatConvertedBitmap(f, PixelFormats.Bgra32, null, 0);
                w = f.PixelWidth; h = f.PixelHeight;
                byte[] px = new byte[w * h * 4];
                f.CopyPixels(px, w * 4, 0);
                return px;
            }
        }

        public static BitmapSource ToBitmap(byte[] px, int w, int h)
        {
            BitmapSource b = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            b.Freeze();
            return b;
        }

        public static void SavePng(string path, byte[] px, int w, int h)
        {
            PngBitmapEncoder enc = new PngBitmapEncoder();
            enc.Frames.Add(BitmapFrame.Create(ToBitmap(px, w, h)));
            using (FileStream fs = new FileStream(path, FileMode.Create, FileAccess.Write)) enc.Save(fs);
        }

        public static BitmapSource Thumb(byte[] px, int w, int h, int max)
        {
            double k = Math.Min(1.0, (double)max / Math.Max(w, h));
            int tw = Math.Max(1, (int)(w * k)), th = Math.Max(1, (int)(h * k));
            byte[] t = new byte[tw * th * 4];
            for (int y = 0; y < th; y++)
            {
                int sy = Math.Min(h - 1, (int)((y + 0.5) * h / th));
                for (int x = 0; x < tw; x++)
                {
                    int sx = Math.Min(w - 1, (int)((x + 0.5) * w / tw));
                    Buffer.BlockCopy(px, (sy * w + sx) * 4, t, (y * tw + x) * 4, 4);
                }
            }
            return ToBitmap(t, tw, th);
        }

        public static readonly string[] FilterNames = { "Point (no filter)", "Bilinear", "Mitchell (Unity default)", "Lanczos (sharpest)" };

        static double Kern(int f, double x)
        {
            x = Math.Abs(x);
            if (f == 1) return x < 1 ? 1 - x : 0;
            if (f == 3)
            {
                if (x < 1e-9) return 1;
                if (x >= 3) return 0;
                double px = Math.PI * x;
                return 3 * Math.Sin(px) * Math.Sin(px / 3) / (px * px);
            }
            const double B = 1.0 / 3, C = 1.0 / 3;   // Mitchell-Netravali
            if (x < 1) return ((12 - 9 * B - 6 * C) * x * x * x + (-18 + 12 * B + 6 * C) * x * x + (6 - 2 * B)) / 6;
            if (x < 2) return ((-B - 6 * C) * x * x * x + (6 * B + 30 * C) * x * x + (-12 * B - 48 * C) * x + (8 * B + 24 * C)) / 6;
            return 0;
        }

        /// <summary>Per output pixel: first source index and weights (separable resampling).</summary>
        static void Weights(int src, int dst, int f, out int[] start, out double[][] w)
        {
            double scale = (double)src / dst, fs = Math.Max(1, scale), sup = (f == 1 ? 1 : f == 2 ? 2 : 3) * fs;
            start = new int[dst]; w = new double[dst][];
            for (int i = 0; i < dst; i++)
            {
                double c = (i + 0.5) * scale;
                int l = (int)Math.Floor(c - sup), r = (int)Math.Ceiling(c + sup);
                double[] k = new double[r - l + 1]; double sum = 0;
                for (int j = l; j <= r; j++) { double v = Kern(f, (j + 0.5 - c) / fs); k[j - l] = v; sum += v; }
                if (Math.Abs(sum) > 1e-12) for (int j = 0; j < k.Length; j++) k[j] /= sum;
                start[i] = l; w[i] = k;
            }
        }

        /// <summary>Resize to an exact size. Filters work on premultiplied colour so transparent edges never go dark.</summary>
        public static byte[] ScaleTo(byte[] src, int sw, int sh, int dw, int dh, int filter)
        {
            byte[] dst = new byte[dw * dh * 4];
            if (filter <= 0)
            {
                double fx = (double)sw / dw, fy = (double)sh / dh;
                for (int y = 0; y < dh; y++)
                {
                    int sy = Math.Min(sh - 1, (int)((y + 0.5) * fy));
                    for (int x = 0; x < dw; x++)
                    {
                        int sx = Math.Min(sw - 1, (int)((x + 0.5) * fx));
                        Buffer.BlockCopy(src, (sy * sw + sx) * 4, dst, (y * dw + x) * 4, 4);
                    }
                }
                return dst;
            }
            float[] pm = new float[sw * sh * 4];
            for (int i = 0; i < sw * sh; i++)
            {
                float a = src[i * 4 + 3] / 255f;
                pm[i * 4] = src[i * 4] * a; pm[i * 4 + 1] = src[i * 4 + 1] * a; pm[i * 4 + 2] = src[i * 4 + 2] * a; pm[i * 4 + 3] = a;
            }
            int[] hs, vs; double[][] hw, vw;
            Weights(sw, dw, filter, out hs, out hw);
            Weights(sh, dh, filter, out vs, out vw);
            float[] tmp = new float[dw * sh * 4];
            for (int y = 0; y < sh; y++)
                for (int x = 0; x < dw; x++)
                {
                    double b = 0, g = 0, r = 0, a = 0; double[] k = hw[x]; int l = hs[x];
                    for (int j = 0; j < k.Length; j++)
                    {
                        int sx = l + j; if (sx < 0) sx = 0; else if (sx >= sw) sx = sw - 1;
                        int o = (y * sw + sx) * 4; double kv = k[j];
                        b += pm[o] * kv; g += pm[o + 1] * kv; r += pm[o + 2] * kv; a += pm[o + 3] * kv;
                    }
                    int d = (y * dw + x) * 4; tmp[d] = (float)b; tmp[d + 1] = (float)g; tmp[d + 2] = (float)r; tmp[d + 3] = (float)a;
                }
            for (int y = 0; y < dh; y++)
            {
                double[] k = vw[y]; int l = vs[y];
                for (int x = 0; x < dw; x++)
                {
                    double b = 0, g = 0, r = 0, a = 0;
                    for (int j = 0; j < k.Length; j++)
                    {
                        int sy = l + j; if (sy < 0) sy = 0; else if (sy >= sh) sy = sh - 1;
                        int o = (sy * dw + x) * 4; double kv = k[j];
                        b += tmp[o] * kv; g += tmp[o + 1] * kv; r += tmp[o + 2] * kv; a += tmp[o + 3] * kv;
                    }
                    int d = (y * dw + x) * 4;
                    if (a > 1) a = 1;
                    if (a > 0.5 / 255)
                    {
                        dst[d] = Clamp(b / a); dst[d + 1] = Clamp(g / a); dst[d + 2] = Clamp(r / a); dst[d + 3] = Clamp(a * 255);
                    }
                }
            }
            return dst;
        }
        static byte Clamp(double v) { return v <= 0 ? (byte)0 : v >= 255 ? (byte)255 : (byte)(v + 0.5); }

        public static void TrimRect(byte[] px, int w, int h, int thr, int margin, out int tx, out int ty, out int tw, out int th)
        {
            int top = -1, bottom = -1, left = w, right = -1;
            for (int y = 0; y < h; y++)
            {
                int o = y * w * 4 + 3;
                bool any = false;
                for (int x = 0; x < w; x++, o += 4)
                    if (px[o] > thr) { any = true; if (x < left) left = x; if (x > right) right = x; }
                if (any) { if (top < 0) top = y; bottom = y; }
            }
            if (top < 0) { tx = 0; ty = 0; tw = 1; th = 1; return; }
            left = Math.Max(0, left - margin); top = Math.Max(0, top - margin);
            right = Math.Min(w - 1, right + margin); bottom = Math.Min(h - 1, bottom + margin);
            tx = left; ty = top; tw = right - left + 1; th = bottom - top + 1;
        }

        /// <summary>Cuts a rect and turns it 90° clockwise (TexturePacker convention). Result is th wide, tw high.</summary>
        public static byte[] RotateCW(byte[] px, int w, int tx, int ty, int tw, int th)
        {
            byte[] r = new byte[tw * th * 4];
            for (int y = 0; y < th; y++)
                for (int x = 0; x < tw; x++)
                    Buffer.BlockCopy(px, ((ty + y) * w + tx + x) * 4, r, (x * th + (th - 1 - y)) * 4, 4);
            return r;
        }

        public static ulong Hash(byte[] px, int w, int tx, int ty, int tw, int th, ulong seed)
        {
            ulong hsh = 14695981039346656037UL ^ seed;
            for (int y = ty; y < ty + th; y++)
            {
                int o = (y * w + tx) * 4, end = o + tw * 4;
                for (; o < end; o++) { hsh ^= px[o]; hsh *= 1099511628211UL; }
            }
            return hsh;
        }

        /// <summary>Copies a w*h block and repeats its edge pixels outward by 'extrude'.</summary>
        public static void Blit(byte[] dst, int dw, byte[] src, int sw, int sx, int sy, int w, int h, int dx, int dy, int extrude)
        {
            for (int y = 0; y < h; y++)
            {
                int d = ((dy + y) * dw + dx) * 4;
                Buffer.BlockCopy(src, ((sy + y) * sw + sx) * 4, dst, d, w * 4);
                for (int e = 1; e <= extrude; e++)
                {
                    Buffer.BlockCopy(dst, d, dst, d - e * 4, 4);
                    Buffer.BlockCopy(dst, d + (w - 1) * 4, dst, d + (w - 1 + e) * 4, 4);
                }
            }
            int rowLen = (w + 2 * extrude) * 4;
            int first = (dy * dw + dx - extrude) * 4, last = ((dy + h - 1) * dw + dx - extrude) * 4;
            for (int e = 1; e <= extrude; e++)
            {
                Buffer.BlockCopy(dst, first, dst, first - e * dw * 4, rowLen);
                Buffer.BlockCopy(dst, last, dst, last + e * dw * 4, rowLen);
            }
        }

        /// <summary>Spreads edge colours into fully transparent pixels (alpha stays 0) so filtering never picks up black fringes.</summary>
        public static void Bleed(byte[] p, int w, int h, int passes)
        {
            bool[] solid = new bool[w * h];
            for (int i = 0; i < solid.Length; i++) solid[i] = p[i * 4 + 3] != 0;
            List<int> front = new List<int>();
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = y * w + x;
                    if (solid[i]) continue;
                    if ((x > 0 && solid[i - 1]) || (x < w - 1 && solid[i + 1]) || (y > 0 && solid[i - w]) || (y < h - 1 && solid[i + w])) front.Add(i);
                }
            int[] col = new int[3];
            for (int pass = 0; pass < passes && front.Count > 0; pass++)
            {
                List<int> vals = new List<int>(front.Count);
                foreach (int i in front)
                {
                    int x = i % w, y = i / w, n = 0; col[0] = col[1] = col[2] = 0;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx < 0 || yy < 0 || xx >= w || yy >= h) continue;
                            int j = yy * w + xx;
                            if (!solid[j]) continue;
                            col[0] += p[j * 4]; col[1] += p[j * 4 + 1]; col[2] += p[j * 4 + 2]; n++;
                        }
                    vals.Add(n == 0 ? -1 : (col[0] / n) | ((col[1] / n) << 8) | ((col[2] / n) << 16));
                }
                List<int> next = new List<int>();
                for (int k = 0; k < front.Count; k++)
                {
                    int i = front[k], v = vals[k];
                    if (v < 0 || solid[i]) continue;
                    p[i * 4] = (byte)v; p[i * 4 + 1] = (byte)(v >> 8); p[i * 4 + 2] = (byte)(v >> 16);
                    solid[i] = true;
                }
                foreach (int i in front)
                {
                    int x = i % w, y = i / w;
                    if (x > 0 && !solid[i - 1]) next.Add(i - 1);
                    if (x < w - 1 && !solid[i + 1]) next.Add(i + 1);
                    if (y > 0 && !solid[i - w]) next.Add(i - w);
                    if (y < h - 1 && !solid[i + w]) next.Add(i + w);
                }
                next.Sort();
                front.Clear();
                int prev = -1;
                foreach (int i in next) if (i != prev) { front.Add(i); prev = i; }
            }
        }

        /// <summary>Removes a key colour (e.g. magenta #FF00FF): pixels within tolerance become transparent with a soft edge,
        /// and spill reduction pulls the key tint out of the remaining edge pixels.</summary>
        public static byte[] ChromaKey(byte[] src, int key, int tolPct, int spillPct)
        {
            byte[] p = (byte[])src.Clone();
            int kr = (key >> 16) & 255, kg = (key >> 8) & 255, kb = key & 255;
            double tol = tolPct / 100.0, feather = 0.08, spill = spillPct / 100.0;
            double km = (kr + kg + kb) / 3.0, dx = kr - km, dy = kg - km, dz = kb - km, dl = Math.Sqrt(dx * dx + dy * dy + dz * dz);
            if (dl > 1e-6) { dx /= dl; dy /= dl; dz /= dl; }
            for (int i = 0; i < p.Length; i += 4)
            {
                if (p[i + 3] == 0) continue;
                int r = p[i + 2], g = p[i + 1], b = p[i];
                double d = Math.Sqrt((r - kr) * (r - kr) + (g - kg) * (g - kg) + (b - kb) * (b - kb)) / 441.673;
                if (d <= tol) { p[i + 3] = 0; continue; }
                if (d < tol + feather) p[i + 3] = (byte)(p[i + 3] * (d - tol) / feather);
                if (spill > 0 && dl > 1e-6)
                {
                    double m = (r + g + b) / 3.0, vx = r - m, vy = g - m, vz = b - m;
                    double proj = vx * dx + vy * dy + vz * dz;
                    if (proj > 0)
                    {
                        double k = spill * proj * Math.Max(0, 1 - (d - tol) * 1.5);
                        p[i + 2] = Clamp(r - k * dx); p[i + 1] = Clamp(g - k * dy); p[i] = Clamp(b - k * dz);
                    }
                }
            }
            return p;
        }

        public static void Premultiply(byte[] p)
        {
            for (int i = 0; i < p.Length; i += 4)
            {
                int a = p[i + 3];
                if (a == 255) continue;
                p[i] = (byte)(p[i] * a / 255); p[i + 1] = (byte)(p[i + 1] * a / 255); p[i + 2] = (byte)(p[i + 2] * a / 255);
            }
        }
    }

    static class Tga
    {
        public static byte[] Load(string path, out int w, out int h)
        {
            byte[] f = File.ReadAllBytes(path);
            if (f.Length < 18) throw new InvalidDataException("Not a TGA file");
            int type = f[2], bpp = f[16], pos = 18 + f[0];
            w = f[12] | (f[13] << 8); h = f[14] | (f[15] << 8);
            bool rle = type == 10 || type == 11, gray = type == 3 || type == 11;
            if (!(type == 2 || type == 10 || gray) || f[1] != 0 || !(bpp == 24 || bpp == 32 || (gray && bpp == 8)) || w <= 0 || h <= 0)
                throw new InvalidDataException("Unsupported TGA (only 24/32-bit true colour or 8-bit grey)");
            int bytes = bpp / 8, n = w * h;
            byte[] px = new byte[n * 4];
            byte[] one = new byte[4];
            int i = 0;
            while (i < n)
            {
                int count = 1; bool run = false;
                if (rle) { int hd = f[pos++]; count = (hd & 127) + 1; run = (hd & 128) != 0; }
                for (int c = 0; c < count && i < n; c++, i++)
                {
                    if (!run || c == 0) { for (int k = 0; k < bytes; k++) one[k] = f[pos++]; }
                    int o = i * 4;
                    if (gray) { px[o] = px[o + 1] = px[o + 2] = one[0]; px[o + 3] = 255; }
                    else { px[o] = one[0]; px[o + 1] = one[1]; px[o + 2] = one[2]; px[o + 3] = bytes == 4 ? one[3] : (byte)255; }
                }
            }
            if ((f[17] & 0x20) == 0)   // bottom-left origin: flip
            {
                byte[] row = new byte[w * 4];
                for (int y = 0; y < h / 2; y++)
                {
                    int a = y * w * 4, b = (h - 1 - y) * w * 4;
                    Buffer.BlockCopy(px, a, row, 0, row.Length);
                    Buffer.BlockCopy(px, b, px, a, row.Length);
                    Buffer.BlockCopy(row, 0, px, b, row.Length);
                }
            }
            return px;
        }
    }
}
