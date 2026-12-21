// AnimSheet - Designed by Nadhim Al.riyami
// Texture output: file format (PNG-32/8, PVR, PVR.gz, PVR.ccz, JPG, BMP, TGA, TIFF, WebP, KTX, DDS),
// pixel format (RGBA8888 … ALPHA_INTENSITY) and transparency handling.
using System;
using System.IO;
using System.IO.Compression;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AnimSheet
{
    static class Tex
    {
        public static readonly string[] FormatNames = { "PNG-32", "PNG-8 (indexed)", "PVR (Ver.3)", "PVR+GZip (.pvr.gz)", "PVR+zlib (.pvr.ccz)", "JPG", "BMP", "TGA", "TIFF", "WebP", "KTX", "DDS" };
        static readonly string[] Exts = { ".png", ".png", ".pvr", ".pvr.gz", ".pvr.ccz", ".jpg", ".bmp", ".tga", ".tif", ".webp", ".ktx", ".dds" };
        public static readonly string[] PixelNames = { "RGBA8888", "RGBA4444", "RGBA5551", "BGRA8888", "RGB888", "RGB565", "ALPHA", "ALPHA_INTENSITY" };
        public static readonly string[] AlphaNames = { "Keep transparent pixels", "Clear transparent pixels", "Reduce border artifacts", "Premultiply alpha", "Discard alpha channel" };
        public static readonly string[] DdsNames = { "Uncompressed (pixel format)", "BC1 / DXT1 (no or 1-bit alpha)", "BC3 / DXT5 (full alpha)" };

        public static string Ext(Settings s) { return Exts[Math.Max(0, Math.Min(Exts.Length - 1, s.TexFormat))]; }
        /// <summary>Formats whose pixel data AnimSheet writes itself in the chosen pixel format.</summary>
        public static bool RawContainer(int f) { return f >= 2 && f <= 4 || f == 10 || f == 11; }
        public static bool HasAlpha(Settings s) { return s.TexFormat != 5 && s.PixelFormat != 4 && s.PixelFormat != 5 && s.AlphaMode != 4; }

        /// <summary>Writes the sheet; path is without extension. Returns the file written.</summary>
        public static string Save(string pathNoExt, byte[] bgraIn, int w, int h, Settings s)
        {
            string path = pathNoExt + Ext(s);
            byte[] px = (byte[])bgraIn.Clone();
            // transparency handling (bleed and premultiply are done while packing)
            for (int i = 0; i < px.Length; i += 4)
            {
                if (s.AlphaMode == 1 && px[i + 3] == 0) { px[i] = px[i + 1] = px[i + 2] = 0; }
                if (s.AlphaMode == 4 || s.TexFormat == 5) px[i + 3] = 255;
            }
            Reduce(px, w, h, s.PixelFormat, s.PixDither);
            switch (s.TexFormat)
            {
                case 0: Png.Save(path, px, w, h, s.PngMode, s.PngColors, s.PngDither); break;   // PngMode 2 = palette (older projects)
                case 1: Png.Save(path, px, w, h, 2, s.PngColors, s.PngDither); break;
                case 2: File.WriteAllBytes(path, Pvr(px, w, h, s.PixelFormat)); break;
                case 3:
                    using (FileStream f = File.Create(path)) using (GZipStream g = new GZipStream(f, CompressionLevel.Optimal)) { byte[] d = Pvr(px, w, h, s.PixelFormat); g.Write(d, 0, d.Length); }
                    break;
                case 4: File.WriteAllBytes(path, Ccz(Pvr(px, w, h, s.PixelFormat))); break;
                case 5: Wpf(path, new JpegBitmapEncoder { QualityLevel = Math.Max(1, Math.Min(100, s.JpgQuality)) }, px, w, h, false); break;
                case 6: Wpf(path, new BmpBitmapEncoder(), px, w, h, true); break;
                case 7: File.WriteAllBytes(path, Tga(px, w, h, HasAlpha(s))); break;
                case 8: Wpf(path, new TiffBitmapEncoder { Compression = TiffCompressOption.Zip }, px, w, h, true); break;
                case 9: WebP(path, px, w, h, s); break;
                case 10: File.WriteAllBytes(path, Ktx(px, w, h, s.PixelFormat)); break;
                case 11: File.WriteAllBytes(path, Dds(px, w, h, s.PixelFormat, s.DdsMode)); break;
            }
            return path;
        }

        // ------------------------------------------------------------------ pixel format reduction (BGRA in place)

        static readonly int[][] Bits = {   // r, g, b, a bits per pixel format
            new[] { 8, 8, 8, 8 }, new[] { 4, 4, 4, 4 }, new[] { 5, 5, 5, 1 }, new[] { 8, 8, 8, 8 }, new[] { 8, 8, 8, 0 }, new[] { 5, 6, 5, 0 }, new[] { 0, 0, 0, 8 }, new[] { 8, 8, 8, 8 } };

        static void Reduce(byte[] px, int w, int h, int fmt, bool dither)
        {
            int[] bits = Bits[Math.Max(0, Math.Min(7, fmt))];
            if (fmt == 6) { for (int i = 0; i < px.Length; i += 4) px[i] = px[i + 1] = px[i + 2] = 255; return; }   // ALPHA: white + alpha
            if (fmt == 7) { for (int i = 0; i < px.Length; i += 4) { byte l = (byte)((px[i + 2] * 77 + px[i + 1] * 150 + px[i] * 29) >> 8); px[i] = px[i + 1] = px[i + 2] = l; } return; }
            if (bits[3] == 0) for (int i = 3; i < px.Length; i += 4) px[i] = 255;
            int[] cb = { bits[2], bits[1], bits[0], bits[3] };   // B, G, R, A byte order
            bool any = false; foreach (int b in cb) if (b > 0 && b < 8) any = true;
            if (!any) return;
            float[] err = dither ? new float[(w + 2) * 2 * 4] : null;
            for (int y = 0; y < h; y++)
            {
                if (dither) { Array.Copy(err, (w + 2) * 4, err, 0, (w + 2) * 4); Array.Clear(err, (w + 2) * 4, (w + 2) * 4); }
                for (int x = 0; x < w; x++)
                    for (int c = 0; c < 4; c++)
                    {
                        int b = cb[c]; if (b <= 0 || b >= 8) continue;
                        int i = (y * w + x) * 4 + c;
                        float v = px[i] + (dither ? err[(x + 1) * 4 + c] : 0);
                        int levels = (1 << b) - 1;
                        int q = (int)Math.Round(Math.Max(0, Math.Min(255, v)) * levels / 255.0);
                        byte o = (byte)Math.Round(q * 255.0 / levels);
                        if (dither && !(c == 3 && px[i] == 0))
                        {
                            float e = v - o;
                            err[(x + 2) * 4 + c] += e * 7 / 16f;
                            int nr = (w + 2) * 4;
                            err[nr + x * 4 + c] += e * 3 / 16f; err[nr + (x + 1) * 4 + c] += e * 5 / 16f; err[nr + (x + 2) * 4 + c] += e / 16f;
                        }
                        px[i] = o;
                    }
            }
        }

        static int Q(byte v, int bits) { return (v * ((1 << bits) - 1) + 127) / 255; }

        /// <summary>Packs BGRA into the raw layout of a pixel format (OpenGL / PVR channel order).</summary>
        static byte[] Pack(byte[] px, int w, int h, int fmt, int rowAlign)
        {
            int bpp = fmt == 0 || fmt == 3 ? 4 : fmt == 4 ? 3 : fmt == 6 ? 1 : 2;
            int stride = (w * bpp + rowAlign - 1) / rowAlign * rowAlign;
            byte[] o = new byte[stride * h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int i = (y * w + x) * 4, j = y * stride + x * bpp;
                    byte b = px[i], g = px[i + 1], r = px[i + 2], a = px[i + 3];
                    int v;
                    switch (fmt)
                    {
                        case 0: o[j] = r; o[j + 1] = g; o[j + 2] = b; o[j + 3] = a; break;
                        case 3: o[j] = b; o[j + 1] = g; o[j + 2] = r; o[j + 3] = a; break;
                        case 4: o[j] = r; o[j + 1] = g; o[j + 2] = b; break;
                        case 6: o[j] = a; break;
                        case 7: o[j] = r; o[j + 1] = a; break;
                        case 1: v = Q(r, 4) << 12 | Q(g, 4) << 8 | Q(b, 4) << 4 | Q(a, 4); o[j] = (byte)v; o[j + 1] = (byte)(v >> 8); break;
                        case 2: v = Q(r, 5) << 11 | Q(g, 5) << 6 | Q(b, 5) << 1 | (a >= 128 ? 1 : 0); o[j] = (byte)v; o[j + 1] = (byte)(v >> 8); break;
                        default: v = Q(r, 5) << 11 | Q(g, 6) << 5 | Q(b, 5); o[j] = (byte)v; o[j + 1] = (byte)(v >> 8); break;
                    }
                }
            return o;
        }

        // ------------------------------------------------------------------ PVR v3 (+ ccz)

        static byte[] Pvr(byte[] px, int w, int h, int fmt)
        {
            string order; int[] bits;
            switch (fmt)
            {
                case 1: order = "rgba"; bits = new[] { 4, 4, 4, 4 }; break;
                case 2: order = "rgba"; bits = new[] { 5, 5, 5, 1 }; break;
                case 3: order = "bgra"; bits = new[] { 8, 8, 8, 8 }; break;
                case 4: order = "rgb"; bits = new[] { 8, 8, 8 }; break;
                case 5: order = "rgb"; bits = new[] { 5, 6, 5 }; break;
                case 6: order = "a"; bits = new[] { 8 }; break;
                case 7: order = "la"; bits = new[] { 8, 8 }; break;
                default: order = "rgba"; bits = new[] { 8, 8, 8, 8 }; break;
            }
            byte[] data = Pack(px, w, h, fmt, 1);
            using (MemoryStream m = new MemoryStream())
            using (BinaryWriter b = new BinaryWriter(m))
            {
                b.Write(0x03525650u); b.Write(0u);
                for (int i = 0; i < 4; i++) b.Write((byte)(i < order.Length ? order[i] : 0));
                for (int i = 0; i < 4; i++) b.Write((byte)(i < bits.Length ? bits[i] : 0));
                b.Write(0u);                                            // colour space: linear
                b.Write(fmt == 1 || fmt == 2 || fmt == 5 ? 4u : 0u);    // channel type: ushort / ubyte normalised
                b.Write((uint)h); b.Write((uint)w); b.Write(1u); b.Write(1u); b.Write(1u); b.Write(1u); b.Write(0u);
                b.Write(data);
                return m.ToArray();
            }
        }

        /// <summary>cocos2d .ccz: "CCZ!" header, zlib type, version 2, length (big-endian), zlib stream.</summary>
        static byte[] Ccz(byte[] data)
        {
            using (MemoryStream m = new MemoryStream())
            {
                m.Write(new byte[] { (byte)'C', (byte)'C', (byte)'Z', (byte)'!', 0, 0, 0, 2, 0, 0, 0, 0 }, 0, 12);
                m.Write(new[] { (byte)(data.Length >> 24), (byte)(data.Length >> 16), (byte)(data.Length >> 8), (byte)data.Length }, 0, 4);
                m.WriteByte(0x78); m.WriteByte(0xDA);
                using (DeflateStream d = new DeflateStream(m, CompressionLevel.Optimal, true)) d.Write(data, 0, data.Length);
                uint a = 1, bb = 0; foreach (byte x in data) { a = (a + x) % 65521; bb = (bb + a) % 65521; }
                uint ad = bb << 16 | a;
                m.Write(new[] { (byte)(ad >> 24), (byte)(ad >> 16), (byte)(ad >> 8), (byte)ad }, 0, 4);
                return m.ToArray();
            }
        }

        // ------------------------------------------------------------------ KTX 1.1

        static byte[] Ktx(byte[] px, int w, int h, int fmt)
        {
            uint type, size, format, internalFormat, baseFormat;
            switch (fmt)
            {
                case 1: type = 0x8033; size = 2; format = 0x1908; internalFormat = 0x8056; baseFormat = 0x1908; break;
                case 2: type = 0x8034; size = 2; format = 0x1908; internalFormat = 0x8057; baseFormat = 0x1908; break;
                case 3: type = 0x1401; size = 1; format = 0x80E1; internalFormat = 0x8058; baseFormat = 0x1908; break;
                case 4: type = 0x1401; size = 1; format = 0x1907; internalFormat = 0x8051; baseFormat = 0x1907; break;
                case 5: type = 0x8363; size = 2; format = 0x1907; internalFormat = 0x8D62; baseFormat = 0x1907; break;
                case 6: type = 0x1401; size = 1; format = 0x1906; internalFormat = 0x803C; baseFormat = 0x1906; break;
                case 7: type = 0x1401; size = 1; format = 0x190A; internalFormat = 0x8045; baseFormat = 0x190A; break;
                default: type = 0x1401; size = 1; format = 0x1908; internalFormat = 0x8058; baseFormat = 0x1908; break;
            }
            byte[] data = Pack(px, w, h, fmt, 4);
            using (MemoryStream m = new MemoryStream())
            using (BinaryWriter b = new BinaryWriter(m))
            {
                b.Write(new byte[] { 0xAB, 0x4B, 0x54, 0x58, 0x20, 0x31, 0x31, 0xBB, 0x0D, 0x0A, 0x1A, 0x0A });
                b.Write(0x04030201u); b.Write(type); b.Write(size); b.Write(format); b.Write(internalFormat); b.Write(baseFormat);
                b.Write((uint)w); b.Write((uint)h); b.Write(0u); b.Write(0u); b.Write(1u); b.Write(1u); b.Write(0u);
                b.Write((uint)data.Length); b.Write(data);
                return m.ToArray();
            }
        }

        // ------------------------------------------------------------------ DDS (uncompressed or BC1 / BC3)

        static byte[] Dds(byte[] px, int w, int h, int fmt, int mode)
        {
            using (MemoryStream m = new MemoryStream())
            using (BinaryWriter b = new BinaryWriter(m))
            {
                byte[] data; uint flags = 0x1 | 0x2 | 0x4 | 0x1000, pitch, pfFlags, four = 0, bitCount = 0, rM = 0, gM = 0, bM = 0, aM = 0;
                if (mode > 0)
                {
                    data = Bc(px, w, h, mode == 2);
                    flags |= 0x80000; pitch = (uint)data.Length; pfFlags = 0x4; four = mode == 2 ? 0x35545844u : 0x31545844u;   // "DXT5" / "DXT1"
                }
                else
                {
                    int bpp = fmt == 0 || fmt == 3 ? 4 : fmt == 4 ? 3 : fmt == 6 ? 1 : 2;
                    data = new byte[w * h * bpp];
                    for (int i = 0, j = 0; i < px.Length; i += 4, j += bpp)
                    {
                        byte B = px[i], G = px[i + 1], R = px[i + 2], A = px[i + 3]; int v;
                        switch (fmt)
                        {
                            case 0: data[j] = R; data[j + 1] = G; data[j + 2] = B; data[j + 3] = A; break;
                            case 3: data[j] = B; data[j + 1] = G; data[j + 2] = R; data[j + 3] = A; break;
                            case 4: data[j] = B; data[j + 1] = G; data[j + 2] = R; break;
                            case 6: data[j] = A; break;
                            case 7: data[j] = R; data[j + 1] = A; break;
                            case 1: v = Q(A, 4) << 12 | Q(R, 4) << 8 | Q(G, 4) << 4 | Q(B, 4); data[j] = (byte)v; data[j + 1] = (byte)(v >> 8); break;
                            case 2: v = (A >= 128 ? 1 : 0) << 15 | Q(R, 5) << 10 | Q(G, 5) << 5 | Q(B, 5); data[j] = (byte)v; data[j + 1] = (byte)(v >> 8); break;
                            default: v = Q(R, 5) << 11 | Q(G, 6) << 5 | Q(B, 5); data[j] = (byte)v; data[j + 1] = (byte)(v >> 8); break;
                        }
                    }
                    flags |= 0x8; pitch = (uint)(w * bpp); bitCount = (uint)(bpp * 8);
                    switch (fmt)
                    {
                        case 0: pfFlags = 0x41; rM = 0xFF; gM = 0xFF00; bM = 0xFF0000; aM = 0xFF000000; break;
                        case 3: pfFlags = 0x41; rM = 0xFF0000; gM = 0xFF00; bM = 0xFF; aM = 0xFF000000; break;
                        case 4: pfFlags = 0x40; rM = 0xFF0000; gM = 0xFF00; bM = 0xFF; break;
                        case 6: pfFlags = 0x2; aM = 0xFF; break;
                        case 7: pfFlags = 0x20001; rM = 0xFF; aM = 0xFF00; break;
                        case 1: pfFlags = 0x41; rM = 0x0F00; gM = 0x00F0; bM = 0x000F; aM = 0xF000; break;
                        case 2: pfFlags = 0x41; rM = 0x7C00; gM = 0x03E0; bM = 0x001F; aM = 0x8000; break;
                        default: pfFlags = 0x40; rM = 0xF800; gM = 0x07E0; bM = 0x001F; break;
                    }
                }
                b.Write(0x20534444u); b.Write(124u); b.Write(flags); b.Write((uint)h); b.Write((uint)w); b.Write(pitch); b.Write(0u); b.Write(1u);
                for (int i = 0; i < 11; i++) b.Write(0u);
                b.Write(32u); b.Write(pfFlags); b.Write(four); b.Write(bitCount); b.Write(rM); b.Write(gM); b.Write(bM); b.Write(aM);
                b.Write(0x1000u); b.Write(0u); b.Write(0u); b.Write(0u); b.Write(0u);
                b.Write(data);
                return m.ToArray();
            }
        }

        static int To565(int r, int g, int b) { return (r * 31 + 127) / 255 << 11 | (g * 63 + 127) / 255 << 5 | (b * 31 + 127) / 255; }
        static void From565(int c, out int r, out int g, out int b) { r = (c >> 11 & 31) * 255 / 31; g = (c >> 5 & 63) * 255 / 63; b = (c & 31) * 255 / 31; }

        /// <summary>Simple bounding-box BC1 / BC3 encoder.</summary>
        static byte[] Bc(byte[] px, int w, int h, bool bc3)
        {
            int bw = (w + 3) / 4, bh = (h + 3) / 4;
            byte[] o = new byte[bw * bh * (bc3 ? 16 : 8)]; int p = 0;
            int[] R = new int[16], G = new int[16], B = new int[16], A = new int[16];
            for (int by = 0; by < bh; by++)
                for (int bx = 0; bx < bw; bx++)
                {
                    bool transparent = false;
                    for (int k = 0; k < 16; k++)
                    {
                        int x = Math.Min(w - 1, bx * 4 + k % 4), y = Math.Min(h - 1, by * 4 + k / 4), i = (y * w + x) * 4;
                        B[k] = px[i]; G[k] = px[i + 1]; R[k] = px[i + 2]; A[k] = px[i + 3];
                        if (A[k] < 128) transparent = true;
                    }
                    if (bc3)
                    {
                        int a0 = 0, a1 = 255; for (int k = 0; k < 16; k++) { a0 = Math.Max(a0, A[k]); a1 = Math.Min(a1, A[k]); }
                        o[p] = (byte)a0; o[p + 1] = (byte)a1;
                        ulong bitsA = 0;
                        for (int k = 0; k < 16; k++)
                        {
                            int idx;
                            if (a0 == a1) idx = 0;
                            else
                            {
                                int t = (int)Math.Round((a0 - A[k]) * 7.0 / (a0 - a1));   // 0 = a0 … 7 = a1
                                idx = t == 0 ? 0 : t == 7 ? 1 : t + 1;
                            }
                            bitsA |= (ulong)idx << (3 * k);
                        }
                        for (int k = 0; k < 6; k++) o[p + 2 + k] = (byte)(bitsA >> (8 * k));
                        p += 8; transparent = false;
                    }
                    int mnR = 255, mnG = 255, mnB = 255, mxR = 0, mxG = 0, mxB = 0;
                    for (int k = 0; k < 16; k++)
                    {
                        if (!bc3 && A[k] < 128) continue;
                        mnR = Math.Min(mnR, R[k]); mnG = Math.Min(mnG, G[k]); mnB = Math.Min(mnB, B[k]);
                        mxR = Math.Max(mxR, R[k]); mxG = Math.Max(mxG, G[k]); mxB = Math.Max(mxB, B[k]);
                    }
                    if (mnR > mxR) { mnR = mxR = mnG = mxG = mnB = mxB = 0; }
                    int iR = (mxR - mnR) >> 4, iG = (mxG - mnG) >> 4, iB = (mxB - mnB) >> 4;
                    int c0 = To565(mxR - iR, mxG - iG, mxB - iB), c1 = To565(mnR + iR, mnG + iG, mnB + iB);
                    bool three = transparent;
                    if (three ? c0 > c1 : c0 < c1) { int t = c0; c0 = c1; c1 = t; }
                    if (!three && c0 == c1) { /* flat block: all indices 0 */ }
                    int[,] pal = new int[4, 3];
                    int r0, g0, b0, r1, g1, b1; From565(c0, out r0, out g0, out b0); From565(c1, out r1, out g1, out b1);
                    pal[0, 0] = r0; pal[0, 1] = g0; pal[0, 2] = b0; pal[1, 0] = r1; pal[1, 1] = g1; pal[1, 2] = b1;
                    if (three) { pal[2, 0] = (r0 + r1) / 2; pal[2, 1] = (g0 + g1) / 2; pal[2, 2] = (b0 + b1) / 2; }
                    else { pal[2, 0] = (2 * r0 + r1) / 3; pal[2, 1] = (2 * g0 + g1) / 3; pal[2, 2] = (2 * b0 + b1) / 3; pal[3, 0] = (r0 + 2 * r1) / 3; pal[3, 1] = (g0 + 2 * g1) / 3; pal[3, 2] = (b0 + 2 * b1) / 3; }
                    uint idxs = 0;
                    for (int k = 0; k < 16; k++)
                    {
                        int best = 0;
                        if (three && A[k] < 128) best = 3;
                        else if (c0 != c1)
                        {
                            int bd = int.MaxValue;
                            for (int c = 0; c < (three ? 3 : 4); c++)
                            {
                                int dr = R[k] - pal[c, 0], dg = G[k] - pal[c, 1], db = B[k] - pal[c, 2], d = dr * dr + dg * dg + db * db;
                                if (d < bd) { bd = d; best = c; }
                            }
                        }
                        idxs |= (uint)best << (2 * k);
                    }
                    o[p] = (byte)c0; o[p + 1] = (byte)(c0 >> 8); o[p + 2] = (byte)c1; o[p + 3] = (byte)(c1 >> 8);
                    o[p + 4] = (byte)idxs; o[p + 5] = (byte)(idxs >> 8); o[p + 6] = (byte)(idxs >> 16); o[p + 7] = (byte)(idxs >> 24);
                    p += 8;
                }
            return o;
        }

        // ------------------------------------------------------------------ TGA, WPF encoders, WebP

        static byte[] Tga(byte[] px, int w, int h, bool alpha)
        {
            int bpp = alpha ? 4 : 3;
            byte[] o = new byte[18 + w * h * bpp];
            o[2] = 2; o[12] = (byte)w; o[13] = (byte)(w >> 8); o[14] = (byte)h; o[15] = (byte)(h >> 8);
            o[16] = (byte)(bpp * 8); o[17] = (byte)(0x20 | (alpha ? 8 : 0));   // top-left origin
            for (int i = 0, j = 18; i < px.Length; i += 4, j += bpp)
            {
                o[j] = px[i]; o[j + 1] = px[i + 1]; o[j + 2] = px[i + 2];
                if (alpha) o[j + 3] = px[i + 3];
            }
            return o;
        }

        static void Wpf(string path, BitmapEncoder enc, byte[] px, int w, int h, bool alpha)
        {
            BitmapSource src = BitmapSource.Create(w, h, 96, 96, PixelFormats.Bgra32, null, px, w * 4);
            if (!alpha) src = new FormatConvertedBitmap(src, PixelFormats.Bgr24, null, 0);
            enc.Frames.Add(BitmapFrame.Create(src));
            using (FileStream f = File.Create(path)) enc.Save(f);
        }

        static void WebP(string path, byte[] px, int w, int h, Settings s)
        {
            string ff = Media.FindFfmpeg();
            if (ff == null) throw new InvalidOperationException("WebP needs ffmpeg.exe (next to AnimSheet, in GameAudioBalancer / Video Utilities, or on the PATH)");
            string tmp = Path.Combine(Path.GetTempPath(), "animsheet_" + Guid.NewGuid().ToString("N") + ".png");
            try
            {
                Img.SavePng(tmp, px, w, h);
                int code;
                string err = Media.Run(ff, "-y -v error -i \"" + tmp + "\" -c:v libwebp " + (s.WebpLossless ? "-lossless 1 -compression_level 6" : "-quality " + Math.Max(1, Math.Min(100, s.JpgQuality))) + " \"" + path + "\"", out code);
                if (code != 0 || !File.Exists(path)) throw new InvalidOperationException("ffmpeg could not write WebP: " + err);
            }
            finally { try { File.Delete(tmp); } catch { } }
        }
    }
}
