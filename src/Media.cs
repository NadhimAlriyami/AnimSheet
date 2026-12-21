// AnimSheet - Designed by Nadhim Al.riyami
// GIF / video frame import and GIF / WebM preview export (ffmpeg for video).
using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AnimSheet
{
    static class Media
    {
        public static readonly string[] VideoExts = { ".mp4", ".webm", ".mov", ".avi", ".mkv", ".m4v" };
        static readonly string AppDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnimSheet");

        public static bool IsVideo(string path) { return Array.IndexOf(VideoExts, Path.GetExtension(path).ToLowerInvariant()) >= 0; }

        public static bool IsAnimatedGif(string path)
        {
            if (!path.EndsWith(".gif", StringComparison.OrdinalIgnoreCase)) return false;
            try
            {
                using (FileStream fs = File.OpenRead(path))
                    return BitmapDecoder.Create(fs, BitmapCreateOptions.None, BitmapCacheOption.None).Frames.Count > 1;
            }
            catch { return false; }
        }

        // ------------------------------------------------------------------ ffmpeg

        public static string FindFfmpeg()
        {
            List<string> c = new List<string>();
            try { string saved = Path.Combine(AppDir, "ffmpeg.txt"); if (File.Exists(saved)) c.Add(File.ReadAllText(saved).Trim()); } catch { }
            c.Add(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "ffmpeg.exe"));
            string apps = Path.GetDirectoryName(AppDomain.CurrentDomain.BaseDirectory.TrimEnd('\\'));
            if (apps != null)
            {
                c.Add(Path.Combine(apps, "GameAudioBalancer", "ffmpeg.exe"));
                try
                {
                    string cfg = Path.Combine(apps, "Video Utilities", "Video Utilities.cfg");
                    if (File.Exists(cfg)) foreach (string line in File.ReadAllLines(cfg)) { string l = line.Trim().Trim('"'); if (l.EndsWith("ffmpeg.exe", StringComparison.OrdinalIgnoreCase)) c.Add(l); }
                }
                catch { }
                c.Add(Path.Combine(apps, "Video Utilities", "ffmpeg.exe"));
            }
            string path = Environment.GetEnvironmentVariable("PATH") ?? "";
            foreach (string d in path.Split(';')) { try { if (d.Trim().Length > 0) c.Add(Path.Combine(d.Trim(), "ffmpeg.exe")); } catch { } }
            foreach (string f in c) try { if (!string.IsNullOrEmpty(f) && File.Exists(f)) return f; } catch { }
            return null;
        }

        public static void RememberFfmpeg(string exe)
        {
            try { Directory.CreateDirectory(AppDir); File.WriteAllText(Path.Combine(AppDir, "ffmpeg.txt"), exe); } catch { }
        }

        public static string Run(string exe, string args, out int code)
        {
            ProcessStartInfo si = new ProcessStartInfo(exe, args);
            si.CreateNoWindow = true; si.UseShellExecute = false; si.RedirectStandardError = true; si.RedirectStandardOutput = true;
            using (Process p = Process.Start(si))
            {
                p.OutputDataReceived += delegate { };
                p.BeginOutputReadLine();
                string err = p.StandardError.ReadToEnd();
                p.WaitForExit();
                code = p.ExitCode;
                return err;
            }
        }

        static string Tail(string s) { if (s == null) return ""; s = s.Trim(); return s.Length > 600 ? s.Substring(s.Length - 600) : s; }

        // ------------------------------------------------------------------ import

        /// <summary>Extracts every frame of a GIF or video into outDir as name_0001.png. Returns the frame count.</summary>
        public static int Extract(string file, string outDir, double fps, int maxWidth, string ffmpeg)
        {
            Directory.CreateDirectory(outDir);
            string stem = Path.GetFileNameWithoutExtension(file);
            foreach (char ch in Path.GetInvalidFileNameChars()) stem = stem.Replace(ch, '_');
            if (file.EndsWith(".gif", StringComparison.OrdinalIgnoreCase) && fps <= 0 && maxWidth <= 0) return ExtractGif(file, outDir, stem);
            if (ffmpeg == null) throw new InvalidOperationException("ffmpeg.exe is needed for video");
            List<string> vf = new List<string>();
            if (fps > 0) vf.Add("fps=" + fps.ToString(System.Globalization.CultureInfo.InvariantCulture));
            if (maxWidth > 0) vf.Add("scale='min(" + maxWidth + ",iw)':-1:flags=lanczos");
            string head = "-hide_banner -y -i \"" + file + "\" " + (vf.Count > 0 ? "-vf \"" + string.Join(",", vf) + "\" " : "");
            string tail = "-pix_fmt rgba \"" + Path.Combine(outDir, stem + "_%04d.png") + "\"";
            // ffmpeg 5.1+ uses -fps_mode; older builds only know -vsync (removed in ffmpeg 7)
            int code; string err = Run(ffmpeg, head + "-fps_mode passthrough " + tail, out code);
            if (code != 0 && err != null && err.Contains("fps_mode")) err = Run(ffmpeg, head + "-vsync 0 " + tail, out code);
            int n = Directory.GetFiles(outDir, stem + "_*.png").Length;
            if (code != 0 || n == 0) throw new InvalidOperationException("ffmpeg could not read the file:\n" + Tail(err));
            return n;
        }

        /// <summary>GIF frames composited the way browsers show them (position, disposal), saved as RGBA PNGs.</summary>
        static int ExtractGif(string file, string outDir, string stem)
        {
            GifBitmapDecoder dec;
            using (FileStream fs = File.OpenRead(file)) dec = new GifBitmapDecoder(fs, BitmapCreateOptions.PreservePixelFormat, BitmapCacheOption.OnLoad);
            int W = 0, H = 0;
            try { BitmapMetadata m = dec.Metadata; W = Convert.ToInt32(m.GetQuery("/logscrdesc/Width")); H = Convert.ToInt32(m.GetQuery("/logscrdesc/Height")); } catch { }
            if (W <= 0 || H <= 0) { W = dec.Frames[0].PixelWidth; H = dec.Frames[0].PixelHeight; }
            byte[] canvas = new byte[W * H * 4], saved = null;
            int n = 0;
            foreach (BitmapFrame f in dec.Frames)
            {
                int left = 0, top = 0, disp = 0;
                BitmapMetadata md = f.Metadata as BitmapMetadata;
                try { left = Convert.ToInt32(md.GetQuery("/imgdesc/Left")); top = Convert.ToInt32(md.GetQuery("/imgdesc/Top")); } catch { }
                try { disp = Convert.ToInt32(md.GetQuery("/grctlext/Disposal")); } catch { }
                if (disp == 3) saved = (byte[])canvas.Clone();
                BitmapSource src = new FormatConvertedBitmap(f, PixelFormats.Bgra32, null, 0);
                int fw = src.PixelWidth, fh = src.PixelHeight;
                byte[] px = new byte[fw * fh * 4]; src.CopyPixels(px, fw * 4, 0);
                for (int y = 0; y < fh; y++)
                    for (int x = 0; x < fw; x++)
                    {
                        int cx = left + x, cy = top + y;
                        if (cx >= W || cy >= H) continue;
                        int s = (y * fw + x) * 4;
                        if (px[s + 3] == 0) continue;
                        Buffer.BlockCopy(px, s, canvas, (cy * W + cx) * 4, 4);
                    }
                n++;
                Img.SavePng(Path.Combine(outDir, stem + "_" + n.ToString("0000") + ".png"), canvas, W, H);
                if (disp == 2)
                    for (int y = top; y < Math.Min(H, top + fh); y++) Array.Clear(canvas, (y * W + left) * 4, Math.Max(0, Math.Min(fw, W - left)) * 4);
                else if (disp == 3 && saved != null) canvas = saved;
            }
            return n;
        }

        // ------------------------------------------------------------------ preview export

        /// <summary>Renders the clip aligned on its pivots (like the preview), one image per tick (holds repeat), then encodes with ffmpeg.</summary>
        public static void ExportPreview(List<SpriteItem> frames, Settings s, double fps, bool loop, Color? backdrop, int scale, string outFile, string ffmpeg)
        {
            double l = 0, r = 0, u = 0, d = 0;
            foreach (SpriteItem f in frames)
            {
                SpriteItem g = f.CopyOf ?? f;
                if (g.Px == null) continue;
                double px, py; Exporter.Pivot(g, s, out px, out py);
                double ax = px * g.W, ay = (1 - py) * g.H;
                l = Math.Max(l, ax); r = Math.Max(r, g.W - ax); u = Math.Max(u, ay); d = Math.Max(d, g.H - ay);
            }
            int W = (int)Math.Ceiling(l + r) * scale, H = (int)Math.Ceiling(u + d) * scale;
            W += W & 1; H += H & 1;   // even sizes for video encoders
            if (W <= 0 || H <= 0) throw new InvalidOperationException("No frames to export");
            string tmp = Path.Combine(Path.GetTempPath(), "AnimSheet_preview_" + Guid.NewGuid().ToString("N").Substring(0, 8));
            Directory.CreateDirectory(tmp);
            try
            {
                int n = 0;
                foreach (SpriteItem f in frames)
                {
                    SpriteItem g = f.CopyOf ?? f;
                    if (g.Px == null) continue;
                    double px, py; Exporter.Pivot(g, s, out px, out py);
                    int ox = (int)Math.Round((l - px * g.W) * scale), oy = (int)Math.Round((u - (1 - py) * g.H) * scale);
                    byte[] img = new byte[W * H * 4];
                    if (backdrop.HasValue) { Color c = backdrop.Value; for (int i = 0; i < img.Length; i += 4) { img[i] = c.B; img[i + 1] = c.G; img[i + 2] = c.R; img[i + 3] = 255; } }
                    for (int y = 0; y < g.H * scale; y++)
                    {
                        int ty = oy + y; if (ty < 0 || ty >= H) continue;
                        for (int x = 0; x < g.W * scale; x++)
                        {
                            int tx = ox + x; if (tx < 0 || tx >= W) continue;
                            int si = ((y / scale) * g.W + x / scale) * 4, di = (ty * W + tx) * 4;
                            int a = g.Px[si + 3];
                            if (a == 0) continue;
                            if (a == 255 || !backdrop.HasValue) { Buffer.BlockCopy(g.Px, si, img, di, 4); continue; }
                            for (int ch = 0; ch < 3; ch++) img[di + ch] = (byte)((g.Px[si + ch] * a + img[di + ch] * (255 - a)) / 255);
                        }
                    }
                    for (int k = 0; k < Math.Max(1, f.Hold); k++)
                        Img.SavePng(Path.Combine(tmp, (n++).ToString("00000") + ".png"), img, W, H);
                }
                string fr = fps.ToString(System.Globalization.CultureInfo.InvariantCulture), args;
                if (outFile.EndsWith(".webm", StringComparison.OrdinalIgnoreCase))
                    args = "-hide_banner -y -framerate " + fr + " -i \"" + Path.Combine(tmp, "%05d.png") + "\" -c:v libvpx-vp9 -pix_fmt yuva420p -b:v 0 -crf 26 -auto-alt-ref 0 \"" + outFile + "\"";
                else if (outFile.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase))
                    args = "-hide_banner -y -framerate " + fr + " -i \"" + Path.Combine(tmp, "%05d.png") + "\" -c:v libx264 -pix_fmt yuv420p -crf 18 -movflags +faststart \"" + outFile + "\"";
                else
                    args = "-hide_banner -y -framerate " + fr + " -i \"" + Path.Combine(tmp, "%05d.png") + "\" -vf \"split[a][b];[a]palettegen=reserve_transparent=1:stats_mode=full[p];[b][p]paletteuse=dither=sierra2_4a:alpha_threshold=128\" -loop " + (loop ? "0" : "-1") + " \"" + outFile + "\"";
                int code; string err = Run(ffmpeg, args, out code);
                if (code != 0 || !File.Exists(outFile)) throw new InvalidOperationException("ffmpeg failed:\n" + Tail(err));
            }
            finally { try { Directory.Delete(tmp, true); } catch { } }
        }
    }
}
