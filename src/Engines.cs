// AnimSheet - Designed by Nadhim Al.riyami
// Engine data files besides Unity: Godot 4 SpriteFrames, Phaser 3 atlas + animations, PixiJS spritesheets,
// GameMaker strip images and generic JSON / XML with a clips file.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;

namespace AnimSheet
{
    static partial class Exporter
    {
        /// <summary>Engine / data format ids (saved in projects — never reorder).</summary>
        public static readonly string[] EngineNames = { "Unity", "Godot 4", "Phaser 3", "PixiJS", "GameMaker", "JSON (Hash)", "cocos2d-x / Axmol", "libGDX", "Spine", "Sprite sheet only", "JSON (Array)", "XML (Sparrow / Starling)",
            "Unreal Engine Paper2D", "Solar2D (Corona)", "Cocos Creator", "cocos2d (old, format 2)", "MonoGame (Extended)", "HaxeFlixel", "OpenFL", "Starling",
            "melonJS", "LayaAir", "PlayCanvas", "LÖVE (Love2D)", "CSS (simple)", "CSS (retina @2x)", "UIKit plist", "CEGUI / OGRE", "NoesisGUI XAML", "AppGameKit", "Mapbox" };
        /// <summary>Picker order: popular, then generic.</summary>
        public static readonly int[] PopularEngines = { 9, 0, 1, 12, 2, 3, 4, 6, 7, 8 }, GenericEngines = { 5, 10, 11 };
        /// <summary>Every engine A → Z (the "all" group).</summary>
        public static int[] AllSorted()
        {
            List<int> l = new List<int>(); for (int i = 0; i < EngineNames.Length; i++) l.Add(i);
            l.Sort(delegate(int a, int b) { return string.Compare(EngineNames[a], EngineNames[b], StringComparison.OrdinalIgnoreCase); });
            return l.ToArray();
        }
        public static string EngineName(int id) { return id >= 0 && id < EngineNames.Length ? EngineNames[id] : EngineNames[0]; }
        public static bool IsGeneric(int id) { return id == 5 || id == 10 || id == 11; }
        static int DataFormat(Settings s) { return s.Engine == 10 ? 1 : s.Engine == 11 ? 2 : 0; }

        /// <summary>Engines whose data can describe sprites turned 90° on the sheet.</summary>
        public static bool RotationOk(Settings s) { return s.Engine == 2 || s.Engine == 3 || s.Engine == 5 || s.Engine == 10; }

        /// <summary>Data files the current engine writes, for the status bar and the Output tab.</summary>
        public static string EngineFilesText(Settings s)
        {
            string t = EngineFilesRaw(s);
            if (s.Engine == 4 || t.IndexOf("PNG", StringComparison.Ordinal) != 0) return t;
            return Tex.Ext(s).TrimStart('.').ToUpperInvariant() + t.Substring(3);
        }

        static string EngineFilesRaw(Settings s)
        {
            switch (s.Engine)
            {
                case 0: return "PNG + .meta" + (s.ExportMeta && s.ExportAnim ? " + .anim" : "") + (s.ExportMeta && s.ExportAnim && s.ExportController ? " + .controller" : "") + (s.ExportJson ? " + JSON" : "");
                case 1: return "PNG" + (s.GodotFrames ? " + SpriteFrames .tres" : "") + (s.GodotAtlas ? " + AtlasTextures" : "");
                case 2: return "PNG + atlas JSON" + (s.PhaserAnims ? " + animations JSON" : "");
                case 3: return "PNG + spritesheet JSON" + (s.PixiAnims ? " with animations" : "");
                case 4: return (s.GmStrips ? "strip PNG per clip" : "PNG") + (s.GmStrips && s.GmSheet ? " + sheet" : "");
                case 6: return "PNG + .plist";
                case 7: case 8: return "PNG + .atlas";
                case 9: return "PNG only";
                case 12: return "PNG + Paper2D JSON (.paper2dsprites)";
                case 13: return "PNG + Lua image sheet with sequences";
                case 14: return "PNG + .plist";
                case 15: return "PNG + .plist (format 2)";
                case 16: return "PNG + JSON (array)";
                case 17: case 18: case 19: return "PNG + Sparrow XML";
                case 20: return "PNG + JSON (hash)";
                case 21: return "PNG + .atlas";
                case 22: return "PNG + atlas JSON";
                case 23: return "PNG + Lua table with animations";
                case 24: return "PNG + CSS";
                case 25: return "PNG (2×) + CSS";
                case 26: return "PNG + .plist";
                case 27: return "PNG + .imageset";
                case 28: return "PNG + XAML ResourceDictionary";
                case 29: return "PNG + subimages.txt";
                case 30: return "PNG + sprite JSON";
                default: return "PNG + " + (s.Engine == 11 ? "XML" : "JSON") + (s.DataClips ? " + clips JSON" : "");
            }
        }

        class Seq { public string Key; public ClipCfg Cfg; public double Fps; public List<SpriteItem> Frames; }

        /// <summary>Clips in name order; ping-pong (packed layout) adds the reversed frames when the engine can't play back and forth itself.</summary>
        static List<Seq> Sequences(PackResult r, Dictionary<string, ClipCfg> clips, bool expandPingPong)
        {
            Settings s = r.S;
            List<SpriteItem> placed = new List<SpriteItem>();
            foreach (Page p in r.Pages) placed.AddRange(p.Items);
            Dictionary<string, List<SpriteItem>> groups = Groups(placed, s.ClipMode);
            List<string> keys = new List<string>(groups.Keys); keys.Sort(Project.Natural);
            List<Seq> res = new List<Seq>();
            foreach (string k in keys)
            {
                ClipCfg cfg; if (clips == null || !clips.TryGetValue(k, out cfg)) { cfg = new ClipCfg(); cfg.Loop = s.AnimLoop; }
                List<SpriteItem> f = new List<SpriteItem>(groups[k]);
                if (expandPingPong && s.PingPong && s.Layout == 0 && f.Count > 2) for (int i = f.Count - 2; i >= 1; i--) f.Add(f[i]);
                res.Add(new Seq { Key = k, Cfg = cfg, Fps = cfg.Fps > 0 ? cfg.Fps : Math.Max(1, s.AnimFps), Frames = f });
            }
            return res;
        }

        static void EngineFiles(PackResult r, Dictionary<string, ClipCfg> clips, string[] bases, List<string> written)
        {
            Settings s = r.S; string dir = s.OutputDir;
            switch (s.Engine)
            {
                case 1: Godot(r, clips, bases, written); break;
                case 2:
                    {
                        string data = Path.Combine(dir, s.SheetName + ".json");
                        if (r.Pages.Count == 1) File.WriteAllText(Path.Combine(dir, bases[0] + ".json"), FramesJson(r.Pages[0], s, bases[0] + IX, false, false, null, null));
                        else File.WriteAllText(data, MultiAtlas(r, bases));
                        written.Add(r.Pages.Count == 1 ? Path.Combine(dir, bases[0] + ".json") : data);
                        if (s.PhaserAnims)
                        {
                            List<Seq> seqs = Sequences(r, clips, false);
                            if (seqs.Count > 0) { string a = Path.Combine(dir, s.SheetName + "_anims.json"); File.WriteAllText(a, PhaserAnims(seqs, s)); written.Add(a); }
                        }
                        break;
                    }
                case 3:
                    {
                        List<Seq> seqs = s.PixiAnims ? Sequences(r, clips, true) : new List<Seq>();
                        for (int i = 0; i < r.Pages.Count; i++)
                        {
                            Dictionary<string, List<string>> anims = new Dictionary<string, List<string>>();
                            foreach (Seq q in seqs)
                            {
                                if (q.Frames.Count == 0 || q.Frames[0].Page != i) continue;
                                List<string> n = new List<string>();
                                foreach (SpriteItem it in q.Frames) for (int h = 0; h < Math.Max(1, it.Hold); h++) n.Add(it.Name);
                                anims[q.Key] = n;
                            }
                            List<string> related = null;
                            if (i == 0 && r.Pages.Count > 1) { related = new List<string>(); for (int k = 1; k < bases.Length; k++) related.Add(bases[k] + ".json"); }
                            string js = Path.Combine(dir, bases[i] + ".json");
                            File.WriteAllText(js, FramesJson(r.Pages[i], s, bases[i] + IX, false, true, anims, related)); written.Add(js);
                        }
                        break;
                    }
                case 4: if (s.GmStrips) Strips(r, clips, written); break;
                case 6:
                    for (int i = 0; i < r.Pages.Count; i++)
                    {
                        string f = Path.Combine(dir, bases[i] + ".plist");
                        File.WriteAllText(f, Plist(r.Pages[i], bases[i] + IX)); written.Add(f);
                    }
                    break;
                case 7: case 8:
                    {
                        string f = Path.Combine(dir, s.SheetName + ".atlas");
                        File.WriteAllText(f, GdxAtlas(r, bases, s.Engine == 7)); written.Add(f);
                        break;
                    }
                case 9: break;
                case 5: case 10: case 11: default:
                    if (MoreEngineFiles(r, clips, bases, written)) break;
                    {
                        for (int i = 0; i < r.Pages.Count; i++)
                        {
                            string f = Path.Combine(dir, bases[i] + (DataFormat(s) == 2 ? ".xml" : ".json"));
                            File.WriteAllText(f, DataFormat(s) == 2 ? Sparrow(r.Pages[i], s, bases[i] + IX) : FramesJson(r.Pages[i], s, bases[i] + IX, DataFormat(s) == 1, false, null, null));
                            written.Add(f);
                        }
                        if (s.DataClips)
                        {
                            List<Seq> seqs = Sequences(r, clips, true);
                            if (seqs.Count > 0) { string c = Path.Combine(dir, s.SheetName + "_clips.json"); File.WriteAllText(c, ClipsJson(seqs, s, bases)); written.Add(c); }
                        }
                        break;
                    }
            }
        }

        // ------------------------------------------------------------------ JSON (TexturePacker hash / array, Pixi extras)

        static string FrameBody(SpriteItem it, Settings s, bool anchor)
        {
            double px, py; Pivot(it, s, out px, out py);
            bool trimmed = it.TW != it.W || it.TH != it.H;
            StringBuilder b = new StringBuilder();
            b.Append("\"frame\": {\"x\":").Append(it.X).Append(",\"y\":").Append(it.Y).Append(",\"w\":").Append(it.Rot ? it.TH : it.TW).Append(",\"h\":").Append(it.Rot ? it.TW : it.TH)
             .Append("}, \"rotated\": ").Append(it.Rot ? "true" : "false").Append(", \"trimmed\": ").Append(trimmed ? "true" : "false")
             .Append(", \"spriteSourceSize\": {\"x\":").Append(it.TX).Append(",\"y\":").Append(it.TY).Append(",\"w\":").Append(it.TW).Append(",\"h\":").Append(it.TH)
             .Append("}, \"sourceSize\": {\"w\":").Append(it.W).Append(",\"h\":").Append(it.H)
             .Append("}, \"pivot\": {\"x\":").Append(F(px)).Append(",\"y\":").Append(F(1 - py)).Append("}");
            if (anchor) b.Append(", \"anchor\": {\"x\":").Append(F(px)).Append(",\"y\":").Append(F(1 - py)).Append("}");
            if (it.HasBorder) b.Append(", \"borders\": {\"left\":").Append(it.BL).Append(",\"top\":").Append(it.BT).Append(",\"right\":").Append(it.BR).Append(",\"bottom\":").Append(it.BB).Append("}");
            return b.ToString();
        }

        static string Meta(Settings s, string image, int w, int h, List<string> related)
        {
            StringBuilder b = new StringBuilder("\"meta\": {\"app\": \"AnimSheet\", \"version\": \"1.0\", \"image\": \"");
            b.Append(Esc(image)).Append("\", \"format\": \"").Append(Tex.PixelNames[Math.Max(0, Math.Min(7, s.PixelFormat))]).Append("\", \"size\": {\"w\":").Append(w).Append(",\"h\":").Append(h)
             .Append("}, \"scale\": \"").Append(F(s.Scale)).Append("\", \"premultipliedAlpha\": ").Append(s.Premultiply ? "true" : "false");
            if (related != null && related.Count > 0)
            {
                b.Append(", \"related_multi_packs\": [");
                for (int i = 0; i < related.Count; i++) b.Append(i > 0 ? ", " : "").Append("\"").Append(Esc(related[i])).Append("\"");
                b.Append("]");
            }
            return b.Append("}").ToString();
        }

        static string FramesJson(Page p, Settings s, string image, bool array, bool pixi, Dictionary<string, List<string>> anims, List<string> related)
        {
            StringBuilder b = new StringBuilder(array ? "{\"frames\": [\n" : "{\"frames\": {\n");
            for (int i = 0; i < p.Items.Count; i++)
            {
                SpriteItem it = p.Items[i];
                if (array) b.Append("  {\"filename\": \"").Append(Esc(it.Name)).Append("\", ");
                else b.Append("  \"").Append(Esc(it.Name)).Append("\": {");
                b.Append(FrameBody(it, s, pixi)).Append("}").Append(i < p.Items.Count - 1 ? ",\n" : "\n");
            }
            b.Append(array ? "],\n" : "},\n");
            if (anims != null && anims.Count > 0)
            {
                b.Append("\"animations\": {\n");
                int k = 0;
                foreach (KeyValuePair<string, List<string>> a in anims)
                {
                    b.Append("  \"").Append(Esc(a.Key)).Append("\": [");
                    for (int i = 0; i < a.Value.Count; i++) b.Append(i > 0 ? ", " : "").Append("\"").Append(Esc(a.Value[i])).Append("\"");
                    b.Append("]").Append(++k < anims.Count ? ",\n" : "\n");
                }
                b.Append("},\n");
            }
            b.Append(Meta(s, image, p.W, p.H, related)).Append("\n}\n");
            return b.ToString();
        }

        /// <summary>Phaser 3 multi-atlas: every sheet in one file, loaded with this.load.multiatlas(key, url).</summary>
        static string MultiAtlas(PackResult r, string[] bases)
        {
            Settings s = r.S;
            StringBuilder b = new StringBuilder("{\"textures\": [\n");
            for (int pi = 0; pi < r.Pages.Count; pi++)
            {
                Page p = r.Pages[pi];
                b.Append(" {\"image\": \"").Append(Esc(bases[pi] + IX)).Append("\", \"format\": \"RGBA8888\", \"size\": {\"w\":").Append(p.W).Append(",\"h\":").Append(p.H)
                 .Append("}, \"scale\": ").Append(F(s.Scale)).Append(", \"frames\": [\n");
                for (int i = 0; i < p.Items.Count; i++)
                    b.Append("  {\"filename\": \"").Append(Esc(p.Items[i].Name)).Append("\", ").Append(FrameBody(p.Items[i], s, false)).Append("}").Append(i < p.Items.Count - 1 ? ",\n" : "\n");
                b.Append(" ]}").Append(pi < r.Pages.Count - 1 ? ",\n" : "\n");
            }
            b.Append("],\n\"meta\": {\"app\": \"AnimSheet\", \"version\": \"1.0\"}\n}\n");
            return b.ToString();
        }

        /// <summary>Phaser 3 animations, loaded with this.load.animation(key, url). Ping-pong uses Phaser's own yoyo.</summary>
        static string PhaserAnims(List<Seq> seqs, Settings s)
        {
            StringBuilder b = new StringBuilder("{\"anims\": [\n");
            for (int q = 0; q < seqs.Count; q++)
            {
                Seq sq = seqs[q];
                b.Append(" {\"key\": \"").Append(Esc(sq.Key)).Append("\", \"type\": \"frame\", \"frameRate\": ").Append(F(sq.Fps))
                 .Append(", \"repeat\": ").Append(sq.Cfg.Loop ? -1 : 0).Append(", \"yoyo\": ").Append(s.PingPong && s.Layout == 0 ? "true" : "false").Append(", \"frames\": [\n");
                for (int i = 0; i < sq.Frames.Count; i++)
                {
                    SpriteItem it = sq.Frames[i];
                    b.Append("  {\"key\": \"").Append(Esc(s.SheetName)).Append("\", \"frame\": \"").Append(Esc(it.Name)).Append("\", \"duration\": ")
                     .Append(F((Math.Max(1, it.Hold) - 1) * 1000.0 / sq.Fps)).Append("}").Append(i < sq.Frames.Count - 1 ? ",\n" : "\n");
                }
                b.Append(" ]}").Append(q < seqs.Count - 1 ? ",\n" : "\n");
            }
            b.Append("]}\n");
            return b.ToString();
        }

        /// <summary>Generic clips file: fps, loop, each frame's sheet, time and events.</summary>
        static string ClipsJson(List<Seq> seqs, Settings s, string[] bases)
        {
            StringBuilder b = new StringBuilder("{\"clips\": [\n");
            for (int q = 0; q < seqs.Count; q++)
            {
                Seq sq = seqs[q];
                b.Append(" {\"name\": \"").Append(Esc(sq.Key)).Append("\", \"fps\": ").Append(F(sq.Fps)).Append(", \"loop\": ").Append(sq.Cfg.Loop ? "true" : "false").Append(", \"frames\": [\n");
                for (int i = 0; i < sq.Frames.Count; i++)
                {
                    SpriteItem it = sq.Frames[i];
                    b.Append("  {\"name\": \"").Append(Esc(it.Name)).Append("\", \"sheet\": \"").Append(Esc(bases[it.Page] + (DataFormat(s) == 2 ? ".xml" : ".json")))
                     .Append("\", \"duration\": ").Append(F(Math.Max(1, it.Hold) / sq.Fps));
                    List<FrameEvent> ev = it.Events.FindAll(delegate(FrameEvent e) { return e.Name.Trim().Length > 0; });
                    if (ev.Count > 0)
                    {
                        b.Append(", \"events\": [");
                        for (int k = 0; k < ev.Count; k++) b.Append(k > 0 ? ", " : "").Append("{\"name\": \"").Append(Esc(ev[k].Name.Trim())).Append("\", \"value\": \"").Append(Esc(ev[k].Value ?? "")).Append("\"}");
                        b.Append("]");
                    }
                    b.Append("}").Append(i < sq.Frames.Count - 1 ? ",\n" : "\n");
                }
                b.Append(" ]}").Append(q < seqs.Count - 1 ? ",\n" : "\n");
            }
            b.Append("]}\n");
            return b.ToString();
        }

        static string X(string v) { return System.Security.SecurityElement.Escape(v); }

        /// <summary>Sparrow / Starling XML (HaxeFlixel, OpenFL, Starling, Phaser's atlasXML …).</summary>
        static string Sparrow(Page p, Settings s, string image)
        {
            StringBuilder b = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!-- Created with AnimSheet -->\n<TextureAtlas imagePath=\"");
            b.Append(X(image)).Append("\" width=\"").Append(p.W).Append("\" height=\"").Append(p.H).Append("\">\n");
            foreach (SpriteItem it in p.Items)
            {
                double px, py; Pivot(it, s, out px, out py);
                b.Append("  <SubTexture name=\"").Append(X(it.Name)).Append("\" x=\"").Append(it.X).Append("\" y=\"").Append(it.Y).Append("\" width=\"").Append(it.TW).Append("\" height=\"").Append(it.TH).Append("\"");
                if (it.TW != it.W || it.TH != it.H)
                    b.Append(" frameX=\"").Append(-it.TX).Append("\" frameY=\"").Append(-it.TY).Append("\" frameWidth=\"").Append(it.W).Append("\" frameHeight=\"").Append(it.H).Append("\"");
                b.Append(" pivotX=\"").Append(F(px * it.W)).Append("\" pivotY=\"").Append(F((1 - py) * it.H)).Append("\"/>\n");
            }
            b.Append("</TextureAtlas>\n");
            return b.ToString();
        }

        // ------------------------------------------------------------------ cocos2d-x / Axmol (plist format 3)

        static string Plist(Page p, string image)
        {
            StringBuilder b = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n<plist version=\"1.0\">\n<dict>\n<key>frames</key>\n<dict>\n");
            foreach (SpriteItem it in p.Items)
            {
                // offset of the trimmed rect's centre from the original frame's centre, y up
                double ox = it.TX + it.TW / 2.0 - it.W / 2.0, oy = it.H / 2.0 - (it.TY + it.TH / 2.0);
                b.Append("<key>").Append(X(it.Name + ".png")).Append("</key>\n<dict>\n<key>aliases</key>\n<array/>\n<key>spriteOffset</key>\n<string>{").Append(F(ox)).Append(",").Append(F(oy))
                 .Append("}</string>\n<key>spriteSize</key>\n<string>{").Append(it.TW).Append(",").Append(it.TH)
                 .Append("}</string>\n<key>spriteSourceSize</key>\n<string>{").Append(it.W).Append(",").Append(it.H)
                 .Append("}</string>\n<key>textureRect</key>\n<string>{{").Append(it.X).Append(",").Append(it.Y).Append("},{").Append(it.TW).Append(",").Append(it.TH)
                 .Append("}}</string>\n<key>textureRotated</key>\n<false/>\n</dict>\n");
            }
            b.Append("</dict>\n<key>metadata</key>\n<dict>\n<key>format</key>\n<integer>3</integer>\n<key>pixelFormat</key>\n<string>RGBA8888</string>\n<key>premultiplyAlpha</key>\n").Append(PremultOut ? "<true/>" : "<false/>").Append("\n<key>realTextureFileName</key>\n<string>")
             .Append(X(image)).Append("</string>\n<key>size</key>\n<string>{").Append(p.W).Append(",").Append(p.H).Append("}</string>\n<key>textureFileName</key>\n<string>").Append(X(image))
             .Append("</string>\n</dict>\n</dict>\n</plist>\n");
            return b.ToString();
        }

        // ------------------------------------------------------------------ libGDX / Spine (.atlas)

        /// <summary>libGDX TextureAtlas / Spine atlas. libGDX: run_01 becomes region "run" index 1, so atlas.findRegions("run") gives the clip.
        /// 9-slice borders are written as split.</summary>
        static string GdxAtlas(PackResult r, string[] bases, bool indexFromName)
        {
            Settings s = r.S;
            string flt = s.FilterMode == 0 ? "Nearest,Nearest" : "Linear,Linear";
            StringBuilder b = new StringBuilder();
            for (int pi = 0; pi < r.Pages.Count; pi++)
            {
                Page p = r.Pages[pi];
                b.Append("\n").Append(bases[pi]).Append(".png\nsize: ").Append(p.W).Append(",").Append(p.H).Append("\nformat: RGBA8888\nfilter: ").Append(flt).Append("\nrepeat: none\n");
                foreach (SpriteItem it in p.Items)
                {
                    string name = it.Name; int index = -1;
                    if (indexFromName)
                    {
                        System.Text.RegularExpressions.Match m = System.Text.RegularExpressions.Regex.Match(name, @"^(.*[^\d_])_?(\d+)$");
                        if (m.Success) { name = m.Groups[1].Value; index = int.Parse(m.Groups[2].Value.Length > 9 ? m.Groups[2].Value.Substring(m.Groups[2].Value.Length - 9) : m.Groups[2].Value); }
                    }
                    b.Append(name).Append("\n  rotate: false\n  xy: ").Append(it.X).Append(", ").Append(it.Y).Append("\n  size: ").Append(it.TW).Append(", ").Append(it.TH);
                    if (it.HasBorder) b.Append("\n  split: ").Append(it.BL).Append(", ").Append(it.BR).Append(", ").Append(it.BT).Append(", ").Append(it.BB);
                    b.Append("\n  orig: ").Append(it.W).Append(", ").Append(it.H).Append("\n  offset: ").Append(it.TX).Append(", ").Append(it.H - it.TY - it.TH).Append("\n  index: ").Append(index).Append("\n");
                }
            }
            return b.ToString();
        }

        // ------------------------------------------------------------------ Godot 4

        /// <summary>res:// path when the output sits inside a Godot project (project.godot above it), else relative to the .tres.</summary>
        static string GodotPath(string file, string tresDir)
        {
            try
            {
                for (DirectoryInfo d = new DirectoryInfo(Path.GetDirectoryName(file)); d != null; d = d.Parent)
                    if (File.Exists(Path.Combine(d.FullName, "project.godot")))
                        return "res://" + file.Substring(d.FullName.TrimEnd('\\', '/').Length + 1).Replace('\\', '/');
            }
            catch { }
            Uri from = new Uri(tresDir.TrimEnd('\\', '/') + Path.DirectorySeparatorChar), to = new Uri(file);
            return Uri.UnescapeDataString(from.MakeRelativeUri(to).ToString());
        }

        static string Rect2(int x, int y, int w, int h) { return "Rect2(" + x + ", " + y + ", " + w + ", " + h + ")"; }

        static void AtlasProps(StringBuilder b, string atlasRef, SpriteItem it)
        {
            b.Append("atlas = ").Append(atlasRef).Append("\nregion = ").Append(Rect2(it.X, it.Y, it.TW, it.TH)).Append("\n");
            if (it.TW != it.W || it.TH != it.H) b.Append("margin = ").Append(Rect2(it.TX, it.TY, it.W - it.TW, it.H - it.TH)).Append("\n");
            b.Append("filter_clip = true\n");
        }

        static void Godot(PackResult r, Dictionary<string, ClipCfg> clips, string[] bases, List<string> written)
        {
            Settings s = r.S; string dir = s.OutputDir;
            if (s.GodotFrames)
            {
                List<Seq> seqs = Sequences(r, clips, true);
                if (seqs.Count == 0)
                {   // no clips: one "default" animation with every sprite in sheet order
                    List<SpriteItem> all = new List<SpriteItem>(); foreach (Page p in r.Pages) all.AddRange(p.Items);
                    ClipCfg c = new ClipCfg(); c.Loop = s.AnimLoop;
                    seqs.Add(new Seq { Key = "default", Cfg = c, Fps = Math.Max(1, s.AnimFps), Frames = all });
                }
                Dictionary<string, string> subIds = new Dictionary<string, string>();
                StringBuilder subs = new StringBuilder(), anim = new StringBuilder();
                foreach (Seq q in seqs)
                    foreach (SpriteItem it in q.Frames)
                    {
                        if (subIds.ContainsKey(it.Name)) continue;
                        string id = "AtlasTexture_" + (subIds.Count + 1);
                        subIds[it.Name] = id;
                        subs.Append("[sub_resource type=\"AtlasTexture\" id=\"").Append(id).Append("\"]\n");
                        AtlasProps(subs, "ExtResource(\"" + (it.Page + 1) + "_sheet\")", it);
                        subs.Append("\n");
                    }
                anim.Append("animations = [");
                for (int q = 0; q < seqs.Count; q++)
                {
                    Seq sq = seqs[q];
                    anim.Append(q > 0 ? ", " : "").Append("{\n\"frames\": [");
                    for (int i = 0; i < sq.Frames.Count; i++)
                        anim.Append(i > 0 ? ", " : "").Append("{\n\"duration\": ").Append(F(Math.Max(1, sq.Frames[i].Hold))).Append(".0".Substring(Math.Max(1, sq.Frames[i].Hold) % 1 == 0 ? 0 : 2))
                            .Append(",\n\"texture\": SubResource(\"").Append(subIds[sq.Frames[i].Name]).Append("\")\n}");
                    anim.Append("],\n\"loop\": ").Append(sq.Cfg.Loop ? "true" : "false").Append(",\n\"name\": &\"").Append(Esc(sq.Key)).Append("\",\n\"speed\": ").Append(F(sq.Fps)).Append(sq.Fps % 1 == 0 ? ".0" : "").Append("\n}");
                }
                anim.Append("]\n");
                string tres = Path.Combine(dir, s.SheetName + ".tres");
                StringBuilder b = new StringBuilder();
                b.Append("[gd_resource type=\"SpriteFrames\" load_steps=").Append(r.Pages.Count + subIds.Count + 1).Append(" format=3]\n\n");
                for (int i = 0; i < r.Pages.Count; i++)
                    b.Append("[ext_resource type=\"Texture2D\" path=\"").Append(Esc(GodotPath(Path.Combine(dir, bases[i] + IX), dir))).Append("\" id=\"").Append(i + 1).Append("_sheet\"]\n");
                b.Append("\n").Append(subs).Append("[resource]\n").Append(anim);
                File.WriteAllText(tres, b.ToString()); written.Add(tres);
            }
            if (s.GodotAtlas)
            {
                string ad = Path.Combine(dir, s.SheetName + "_atlas");
                Directory.CreateDirectory(ad);
                foreach (Page p in r.Pages)
                    foreach (SpriteItem it in p.Items)
                    {
                        StringBuilder b = new StringBuilder("[gd_resource type=\"AtlasTexture\" load_steps=2 format=3]\n\n[ext_resource type=\"Texture2D\" path=\"");
                        b.Append(Esc(GodotPath(Path.Combine(dir, bases[it.Page] + IX), ad))).Append("\" id=\"1_sheet\"]\n\n[resource]\n");
                        AtlasProps(b, "ExtResource(\"1_sheet\")", it);
                        string f = Path.Combine(ad, Safe(it.Name) + ".tres");
                        File.WriteAllText(f, b.ToString()); written.Add(f);
                    }
            }
        }

        // ------------------------------------------------------------------ GameMaker

        /// <summary>One horizontal strip per clip, named Sheet_Clip_stripN.png: GameMaker cuts it into N frames on import.
        /// Frames keep their full (untrimmed) size, aligned bottom-centre in equal cells; frame holds repeat the frame.</summary>
        static void Strips(PackResult r, Dictionary<string, ClipCfg> clips, List<string> written)
        {
            Settings s = r.S;
            List<Seq> seqs = Sequences(r, clips, true);
            if (seqs.Count == 0)
            {
                List<SpriteItem> all = new List<SpriteItem>(); foreach (Page p in r.Pages) foreach (SpriteItem it in p.Items) all.Add(it);
                seqs.Add(new Seq { Key = null, Frames = all });
            }
            foreach (Seq q in seqs)
            {
                List<SpriteItem> f = new List<SpriteItem>();
                foreach (SpriteItem it in q.Frames) if (it.Px != null) for (int h = 0; h < Math.Max(1, it.Hold); h++) f.Add(it);
                if (f.Count == 0) continue;
                int cw = 1, ch = 1;
                foreach (SpriteItem it in f) { cw = Math.Max(cw, it.W); ch = Math.Max(ch, it.H); }
                int W = cw * f.Count;
                byte[] px = new byte[W * ch * 4];
                for (int i = 0; i < f.Count; i++)
                {
                    SpriteItem it = f[i];
                    int ox = i * cw + (cw - it.W) / 2, oy = ch - it.H;
                    for (int y = 0; y < it.H; y++) Buffer.BlockCopy(it.Px, y * it.W * 4, px, ((oy + y) * W + ox) * 4, it.W * 4);
                }
                string name = s.SheetName + (q.Key != null ? "_" + Safe(q.Key) : "") + "_strip" + f.Count + ".png";
                string path = Path.Combine(s.OutputDir, name);
                Png.Save(path, px, W, ch, s.PngMode, s.PngColors, s.PngDither); written.Add(path);
            }
        }
    }
}
