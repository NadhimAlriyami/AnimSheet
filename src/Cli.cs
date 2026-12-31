// AnimSheet - Designed by Nadhim Al.riyami
// Command line: lets scripts, build tools, git hooks and other apps drive AnimSheet without opening the window.
using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Text;
using System.Windows;
using System.Windows.Markup;

namespace AnimSheet
{
    static class Cli
    {
        [System.Runtime.InteropServices.DllImport("kernel32.dll")] static extern bool AttachConsole(int pid);

        static readonly string[] Commands = { "--build", "-b", "--pack", "--slice", "--help", "-h", "/?", "--version" };
        // options that take a value; everything else starting with -- is a switch
        static readonly HashSet<string> WithValue = new HashSet<string>(StringComparer.OrdinalIgnoreCase) {
            "out", "grid-rows", "pivot-x", "pivot-y", "once", "project", "physics", "physics-detail", "physics-alpha", "normal-suffix", "name", "profile", "engine", "texture", "pixel", "transparency", "quality", "layout", "max", "size", "padding", "extrude", "border", "scale", "fps", "order", "columns", "png", "colors", "ppu", "pivot", "filter",
            "mode", "cols", "rows", "cell", "offset-x", "offset-y", "spacing-x", "spacing-y", "alpha", "min-size", "merge", "key", "key-tolerance", "anchor",
            "pattern", "start", "digits", "row-names", "resize" };

        public static bool IsCommand(string[] a) { return a.Length > 0 && Array.IndexOf(Commands, a[0].ToLowerInvariant()) >= 0; }

        static bool json;
        static StringBuilder log = new StringBuilder();
        static void Say(string s) { if (!json) Console.WriteLine(s); }

        public static int Run(string[] args)
        {
            try { AttachConsole(-1); StreamWriter w = new StreamWriter(Console.OpenStandardOutput()); w.AutoFlush = true; Console.SetOut(w); Console.WriteLine(); } catch { }
            List<string> pos = new List<string>(); Dictionary<string, string> o = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            for (int i = 1; i < args.Length; i++)
            {
                string a = args[i];
                if (a.StartsWith("--"))
                {
                    string k = a.Substring(2), v = "";
                    int eq = k.IndexOf('='); if (eq > 0) { v = k.Substring(eq + 1); k = k.Substring(0, eq); }
                    else if (WithValue.Contains(k) && i + 1 < args.Length) v = args[++i];
                    o[k] = v;
                }
                else pos.Add(a.Trim('"'));
            }
            json = o.ContainsKey("json");
            string cmd = args[0].ToLowerInvariant();
            int code;
            try
            {
                if (cmd == "--help" || cmd == "-h" || cmd == "/?") { Console.WriteLine(HelpText()); return 0; }
                if (cmd == "--version") { Console.WriteLine("AnimSheet " + Assembly.GetExecutingAssembly().GetName().Version + " — " + MainWindow.Credit); return 0; }
                EnsureApp();
                if (cmd == "--build" || cmd == "-b") code = Build(pos);
                else if (cmd == "--pack") code = Pack(pos, o);
                else code = Slice(pos, o);
            }
            catch (Exception ex) { Fail(ex.Message); code = 1; }
            if (json) Console.WriteLine("{\"ok\":" + (code == 0 ? "true" : "false") + ",\"code\":" + code + ",\"results\":[" + log + "]}");
            return code;
        }

        /// <summary>WPF imaging and the slicer use the app theme: load it without opening a window.</summary>
        static void EnsureApp()
        {
            if (Application.Current != null) return;
            Application app = new Application();
            using (Stream st = Assembly.GetExecutingAssembly().GetManifestResourceStream("theme.xaml"))
                app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(st));
        }

        static string Esc(string s) { return (s ?? "").Replace("\\", "\\\\").Replace("\"", "\\\""); }

        static void Result(string input, bool ok, string message, int sprites, int sheets, List<string> files)
        {
            if (log.Length > 0) log.Append(",");
            log.Append("{\"input\":\"").Append(Esc(input)).Append("\",\"ok\":").Append(ok ? "true" : "false").Append(",\"message\":\"").Append(Esc(message))
               .Append("\",\"sprites\":").Append(sprites).Append(",\"sheets\":").Append(sheets).Append(",\"files\":[");
            if (files != null) for (int i = 0; i < files.Count; i++) log.Append(i > 0 ? "," : "").Append("\"").Append(Esc(files[i])).Append("\"");
            log.Append("]}");
        }

        static void Fail(string m) { if (json) Result("", false, m, 0, 0, null); else Console.WriteLine("AnimSheet: " + m); }

        // ------------------------------------------------------------------ --build

        static int Build(List<string> projects)
        {
            if (projects.Count == 0) { Fail("usage: AnimSheet.exe --build project.animsheet [more.animsheet ...]"); return 2; }
            int code = 0;
            foreach (string path in projects)
            {
                try
                {
                    Project p = Project.Load(Path.GetFullPath(path));
                    p.Rescan(); p.ResolveFolders();
                    if (string.IsNullOrEmpty(p.S.OutputDir)) { Say("AnimSheet: " + path + " has no output folder set"); Result(path, false, "no output folder", 0, 0, null); code = Math.Max(code, 2); continue; }
                    code = Math.Max(code, PackAndPublish(path, p));
                }
                catch (Exception ex) { Say("AnimSheet: " + path + " FAILED: " + ex.Message); Result(path, false, ex.Message, 0, 0, null); code = 1; }
            }
            return code;
        }

        static int PackAndPublish(string label, Project p)
        {
            PackResult r = Job.Run(new List<SpriteItem>(p.Sprites).ToArray(), p.S.Clone());
            foreach (string wn in r.Warnings) Say("  warning: " + wn);
            if (r.Error != null || r.Pages.Count == 0)
            {
                string m = r.Error ?? "no sprites";
                Say("AnimSheet: " + label + " FAILED: " + m); Result(label, false, m, 0, 0, null); return 1;
            }
            List<string> files = Exporter.Publish(r, p.Clips);
            string sizes = ""; foreach (Page pg in r.Pages) sizes += (sizes.Length > 0 ? ", " : "") + pg.W + "×" + pg.H;
            Say("AnimSheet: " + label + " -> " + r.Count + " sprites, " + r.Pages.Count + " sheet(s) [" + sizes + "], " + files.Count + " files in " + p.S.OutputDir);
            foreach (string h in r.Hints) Say("  hint: " + h);
            Result(label, true, sizes, r.Count, r.Pages.Count, files);
            return 0;
        }

        // ------------------------------------------------------------------ --pack

        static int Pack(List<string> inputs, Dictionary<string, string> o)
        {
            if (inputs.Count == 0 || !o.ContainsKey("out")) { Fail("usage: AnimSheet.exe --pack <folders or images ...> --out <folder> [options]   (see --help)"); return 2; }
            Project p = new Project();
            foreach (string raw in inputs)
            {
                string f = Path.GetFullPath(raw);
                if (Directory.Exists(f)) p.Folders.Add(f.TrimEnd('\\'));
                else if (File.Exists(f) && Project.IsImage(f)) p.Files.Add(f);
                else Say("  warning: not found or not an image: " + raw);
            }
            Settings s = p.S;
            s.OutputDir = Path.GetFullPath(o["out"]);
            string v;
            if (o.TryGetValue("name", out v) && v.Length > 0) s.SheetName = v;
            p.Rescan();
            if (o.TryGetValue("profile", out v) && v.Length > 0) ApplyProfile(s, v, p.Sprites.Count);
            if (o.TryGetValue("engine", out v) && v.Length > 0) { int e = EngineId(v); if (e < 0) throw new InvalidOperationException("unknown engine: " + v + " (unity, godot, phaser, pixi, gamemaker, cocos, libgdx, spine, sheet, json, json-array, xml)"); MainWindow.ProfileTo(s, e, p.Sprites.Count); }
            if (o.TryGetValue("layout", out v)) s.Layout = v.ToLowerInvariant().StartsWith("grid") ? 1 : 0;
            if (o.TryGetValue("columns", out v)) s.GridCols = v.ToLowerInvariant() == "auto" ? 0 : Int(v, 0);
            if (o.TryGetValue("grid-rows", out v)) s.GridRows = v.ToLowerInvariant() == "auto" ? 0 : Int(v, 0);
            if (o.TryGetValue("max", out v)) s.MaxSize = v.ToLowerInvariant() == "auto" ? 0 : Int(v, 0);
            if (o.TryGetValue("size", out v)) { v = v.ToLowerInvariant(); s.SizeMode = v.StartsWith("any") ? 1 : v.StartsWith("mult") || v == "4" ? 2 : 0; }
            if (o.ContainsKey("square")) s.ForceSquare = true;
            if (o.ContainsKey("per-folder")) { s.SheetPerFolder = true; s.Multipack = true; }
            if (o.ContainsKey("one-sheet")) s.Multipack = false;
            if (o.TryGetValue("padding", out v)) s.Padding = Int(v, s.Padding);
            if (o.TryGetValue("extrude", out v)) s.Extrude = Int(v, s.Extrude);
            if (o.TryGetValue("border", out v)) s.BorderPadding = Int(v, s.BorderPadding);
            if (o.TryGetValue("scale", out v)) s.Scale = Dbl(v, s.Scale);
            if (o.TryGetValue("resize", out v)) { v = v.ToLowerInvariant(); s.Resize = v.StartsWith("point") ? 0 : v.StartsWith("bilinear") ? 1 : v.StartsWith("lanczos") ? 3 : 2; }
            if (o.ContainsKey("no-trim")) s.Trim = false;
            if (o.ContainsKey("rotate")) s.AllowRotation = true;
            if (o.TryGetValue("order", out v)) { v = v.ToLowerInvariant(); s.Order = v.StartsWith("rev") ? 1 : v.StartsWith("modified") ? 2 : v.StartsWith("created") ? 3 : v.StartsWith("folder") ? 4 : 0; }
            if (o.TryGetValue("fps", out v)) s.AnimFps = Int(v, s.AnimFps);
            if (o.ContainsKey("pingpong")) s.PingPong = true;
            if (o.ContainsKey("no-loop")) s.AnimLoop = false;
            if (o.ContainsKey("json-data")) s.ExportJson = true;
            if (o.ContainsKey("no-meta")) s.ExportMeta = false;
            if (o.ContainsKey("no-anim")) { s.ExportAnim = false; s.ExportController = false; }
            if (o.ContainsKey("no-controller")) s.ExportController = false;
            if (o.TryGetValue("ppu", out v)) s.PPU = Int(v, s.PPU);
            if (o.TryGetValue("filter", out v)) { v = v.ToLowerInvariant(); s.FilterMode = v.StartsWith("point") ? 0 : v.StartsWith("tri") ? 2 : 1; }
            if (o.TryGetValue("pivot", out v)) { int pi = Array.FindIndex(Exporter.PivotNames, delegate(string n) { return n.Replace(" ", "").ToLowerInvariant() == v.Replace(" ", "").Replace("-", "").ToLowerInvariant(); }); if (pi >= 0) s.Pivot = pi; }
            if (o.TryGetValue("png", out v)) { v = v.ToLowerInvariant(); s.PngMode = v.StartsWith("small") || v == "lossless" ? 1 : v.StartsWith("pal") || v == "256" ? 2 : 0; }
            if (o.TryGetValue("colors", out v)) s.PngColors = Int(v, s.PngColors);
            if (o.ContainsKey("crunch")) s.Crunch = true;
            if (o.TryGetValue("texture", out v) && v.Length > 0)
            {
                string[] tf = { "png", "png8", "pvr", "pvrgz", "pvrccz", "jpg", "bmp", "tga", "tiff", "webp", "ktx", "dds" };
                int t = Array.IndexOf(tf, v.ToLowerInvariant().Replace("-", "").Replace(".", "").Replace("jpeg", "jpg").Replace("tif", "tiff").Replace("tifff", "tiff"));
                if (t < 0) throw new InvalidOperationException("unknown texture format: " + v + " (" + string.Join(", ", tf) + ")");
                s.TexFormat = t; if (t == 1) s.PngMode = 2;
            }
            if (o.TryGetValue("pixel", out v) && v.Length > 0) { int t = Array.IndexOf(Tex.PixelNames, v.ToUpperInvariant()); if (t < 0) throw new InvalidOperationException("unknown pixel format: " + v + " (" + string.Join(", ", Tex.PixelNames) + ")"); s.PixelFormat = t; }
            if (o.TryGetValue("transparency", out v) && v.Length > 0)
            {
                string[] tm = { "keep", "clear", "bleed", "premultiply", "discard" };
                int t = Array.IndexOf(tm, v.ToLowerInvariant()); if (t < 0) throw new InvalidOperationException("unknown transparency: " + v + " (keep, clear, bleed, premultiply, discard)");
                s.AlphaMode = t; s.AlphaBleed = t == 2; s.Premultiply = t == 3;
            }
            if (o.TryGetValue("quality", out v)) s.JpgQuality = Int(v, s.JpgQuality);
            if (o.ContainsKey("pivot-x") || o.ContainsKey("pivot-y"))
            {
                s.Pivot = 9;
                if (o.TryGetValue("pivot-x", out v)) s.PivotX = Dbl(v, 0.5);
                if (o.TryGetValue("pivot-y", out v)) s.PivotY = Dbl(v, 0);
            }
            if (o.TryGetValue("physics", out v)) { v = v.ToLowerInvariant(); s.PhysMode = v.StartsWith("tight") ? 2 : v.StartsWith("convex") || v.StartsWith("outline") ? 1 : 0; }
            if (o.TryGetValue("physics-detail", out v)) s.PhysTol = Dbl(v, s.PhysTol);
            if (o.TryGetValue("physics-alpha", out v)) s.PhysAlpha = Int(v, s.PhysAlpha);
            if (o.ContainsKey("no-normals")) s.PackNormals = false;
            if (o.TryGetValue("normal-suffix", out v) && v.Length > 0) { s.NormalSuffix = v; s.PackNormals = true; }
            if (o.ContainsKey("dxt1")) s.DdsMode = 1; if (o.ContainsKey("dxt5")) s.DdsMode = 2;
            if (o.TryGetValue("once", out v) && v.Length > 0)
                foreach (string cn in v.Split(','))
                {
                    string k = cn.Trim(); if (k.Length == 0) continue;
                    ClipCfg cc; if (!p.Clips.TryGetValue(k, out cc)) { cc = new ClipCfg(); p.Clips[k] = cc; }
                    cc.Loop = false;
                }
            if (o.TryGetValue("project", out v) && v.Length > 0)
            {
                string pf = Path.GetFullPath(v); Directory.CreateDirectory(Path.GetDirectoryName(pf)); p.Save(pf); Say("  project saved: " + pf);
            }
            if (o.ContainsKey("save-project"))
            {
                string pf = Path.Combine(s.OutputDir, s.SheetName + ".animsheet");
                Directory.CreateDirectory(s.OutputDir); p.Save(pf); Say("  project saved: " + pf);
            }
            p.Rescan(); p.ResolveFolders();
            return PackAndPublish(string.Join(" ", inputs.ToArray()), p);
        }

        static int EngineId(string name)
        {
            string n = name.ToLowerInvariant().Replace(" ", "").Replace("-", "");
            string[] keys = { "unity", "godot", "phaser", "pixi", "gamemaker", "json", "cocos2dx", "libgdx", "spine", "sheet", "jsonarray", "xml",
                "unreal", "solar2d", "cocoscreator", "cocos2d", "monogame", "haxeflixel", "openfl", "starling", "melonjs", "layaair", "playcanvas", "love", "css", "cssretina", "uikit", "cegui", "noesis", "appgamekit", "mapbox" };
            if (n == "gm") return 4; if (n == "none" || n == "png") return 9; if (n == "jsonhash") return 5; if (n == "sparrow") return 11; if (n == "axmol" || n == "cocos") return 6; if (n == "paper2d") return 12; if (n == "corona") return 13; if (n == "ogre") return 27; if (n == "agk") return 29; if (n == "love2d") return 23;
            int ex = Array.IndexOf(keys, n); if (ex >= 0) return ex;
            for (int i = keys.Length - 1; i >= 0; i--) if (n.StartsWith(keys[i])) return i;
            return -1;
        }

        static void ApplyProfile(Settings s, string name, int count)
        {
            int i = EngineId(name);
            if (i >= 0) { MainWindow.ProfileTo(s, i, count); return; }
            string f = MainWindow.ProfilePath(name);
            if (!File.Exists(f)) throw new InvalidOperationException("profile not found: " + name + " (built-in: any engine name; or a profile you saved in the app)");
            Dictionary<string, object> d = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(f));
            d.Remove("OutputDir"); d.Remove("SheetName");
            s.FromDict(d);
        }

        static int Int(string v, int d) { int r; return int.TryParse(v, out r) ? r : d; }
        static double Dbl(string v, double d) { double r; return double.TryParse(v, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out r) ? r : d; }

        // ------------------------------------------------------------------ --slice

        static int Slice(List<string> sheets, Dictionary<string, string> o)
        {
            if (sheets.Count == 0) { Fail("usage: AnimSheet.exe --slice <sheet.png ...> [--out <folder>] [options]   (see --help)"); return 2; }
            int code = 0;
            foreach (string raw in sheets)
            {
                string f = Path.GetFullPath(raw);
                try
                {
                    string stem = Path.GetFileNameWithoutExtension(f), outDir;
                    if (o.ContainsKey("out")) outDir = sheets.Count == 1 ? Path.GetFullPath(o["out"]) : Path.Combine(Path.GetFullPath(o["out"]), stem);
                    else outDir = Path.Combine(Path.GetDirectoryName(f), stem + "_frames");
                    SliceView v = new SliceView();
                    int n = v.CliSlice(f, o, outDir);
                    Say("AnimSheet: " + Path.GetFileName(f) + " -> " + n + " frames in " + outDir);
                    Result(f, true, outDir, n, 0, new List<string> { outDir });
                }
                catch (Exception ex) { Say("AnimSheet: " + Path.GetFileName(f) + " FAILED: " + ex.Message); Result(f, false, ex.Message, 0, 0, null); code = 1; }
            }
            return code;
        }

        // ------------------------------------------------------------------ help

        public static string HelpText()
        {
            return
@"AnimSheet command line — " + MainWindow.Credit + @"
Drive AnimSheet from scripts, build tools, git hooks or other apps. No window opens.
Exit code: 0 = OK, 1 = failed, 2 = nothing to do / wrong usage. Add --json for one machine-readable JSON line.

  AnimSheet.exe --build project.animsheet [more.animsheet ...]
      Repack and publish saved projects with all their settings.

  AnimSheet.exe --pack <folders or images ...> --out <folder> [options]
      Pack straight from folders (each sub-folder = a clip) and publish.
      --engine unity|godot|unreal|phaser|pixi|gamemaker|cocos2d-x|cocos-creator|libgdx|spine|solar2d|monogame|haxeflixel|starling|love|css|… (see the engine list)   (applies its best settings)
      --name <sheet name>         --profile <engine>|""My saved profile""   (recommended settings, sets the engine)
      --layout packed|grid        --columns auto|N  --grid-rows auto|N        --order name|reversed|modified|created|folder
      --max auto|256…16384        --size pow2|any|mult4   --square    --per-folder    --one-sheet
      --padding N  --extrude N  --border N   --scale 0.5   --resize point|bilinear|mitchell|lanczos
      --no-trim  --rotate   --fps N  --pingpong  --no-loop  --pivot bottom|center|…  --ppu N
      --filter point|bilinear|trilinear   --no-meta  --no-anim  --no-controller  --json-data
      --texture png|png8|pvr|pvr.gz|pvr.ccz|jpg|bmp|tga|tiff|webp|ktx|dds  [--dxt1|--dxt5]  --quality N
      --pixel RGBA8888|RGBA4444|RGBA5551|BGRA8888|RGB888|RGB565|ALPHA|ALPHA_INTENSITY
      --transparency keep|clear|bleed|premultiply|discard
      --pivot-x 0..1 --pivot-y 0..1 (custom pivot, y up)   --physics none|convex|tight  --physics-detail PX  --physics-alpha N
      --no-normals | --normal-suffix _n   (normal-map companions name_n.png)
      --png standard|smaller|palette  --colors N  --crunch   --save-project  (writes a .animsheet next to the output)   --project <file.animsheet>  (saves it there instead)
      --once Death,Hit   (clips that play once instead of looping)

  AnimSheet.exe --slice <sheet.png ...> [--out <folder>] [options]
      Cut sheets back into frames (the opposite of packing). Without --out: <sheet>_frames next to each sheet.
      --mode meta|auto|grid|cells (default: meta when a .meta/.json sits next to the sheet, else auto)
      --cols N --rows N  |  --cell WxH  [--offset-x N --offset-y N --spacing-x N --spacing-y N]  --find-grid
      --alpha N  --min-size N  --merge N   --key auto|FF00FF  --key-tolerance N
      --trim  --same-size  --anchor bottom|center|top|bottom-left|bottom-right|top-left  --padding N
      --rows-as-clips  --row-names idle,run,attack   --pattern ""{name}_{index}""  --start N  --digits N
      --keep-duplicates  --keep-empty  --no-restore   (pattern tokens: {name} {index} {row} {col} {sprite})

  AnimSheet.exe --help | --version

Examples:
  AnimSheet.exe --pack ""D:\Art\Eira"" --out ""E:\Game\Assets\Sprites"" --name Eira --profile unity
  AnimSheet.exe --slice old_sheet.png --mode grid --cols 8 --rows 4 --rows-as-clips --row-names idle,run,jump,fall
  AnimSheet.exe --build ""D:\Projects\Hero.animsheet"" --json";
        }
    }
}
