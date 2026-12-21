// AnimSheet - Designed by Nadhim Al.riyami
// More engine / framework data formats (ids 12+): Paper2D, Solar2D, Cocos, MonoGame, Sparrow family, melonJS, LayaAir,
// PlayCanvas, LÖVE, CSS, UIKit, CEGUI, NoesisGUI, AppGameKit, Mapbox.
using System;
using System.Collections.Generic;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace AnimSheet
{
    static partial class Exporter
    {
        static string Ident(string n, string fallback)
        {
            string r = Regex.Replace(n ?? "", @"[^A-Za-z0-9_-]+", "-").Trim('-');
            return r.Length == 0 ? fallback : r;
        }

        static string Lua(string v) { return "\"" + (v ?? "").Replace("\\", "\\\\").Replace("\"", "\\\"") + "\""; }

        /// <summary>Writes the data files of engines 12+. Returns false for an unknown id.</summary>
        static bool MoreEngineFiles(PackResult r, Dictionary<string, ClipCfg> clips, string[] bases, List<string> written)
        {
            Settings s = r.S; string dir = s.OutputDir;
            Action<string, string> put = delegate(string name, string text) { string f = Path.Combine(dir, name); File.WriteAllText(f, text); written.Add(f); };
            switch (s.Engine)
            {
                case 12:   // Unreal Paper2D: TexturePacker-style JSON hash, imported with "Paper2D sprite sheet"
                    for (int i = 0; i < r.Pages.Count; i++) put(bases[i] + ".paper2dsprites", FramesJson(r.Pages[i], s, bases[i] + IX, false, false, null, null).Replace("\"meta\": {\"app\": \"AnimSheet\"", "\"meta\": {\"app\": \"AnimSheet\", \"target\": \"paper2d\""));
                    return true;
                case 13:   // Solar2D: image sheet module + sequence data
                    {
                        List<Seq> seqs = Sequences(r, clips, false);
                        for (int i = 0; i < r.Pages.Count; i++) put(bases[i] + ".lua", Solar(r.Pages[i], s, i, seqs));
                        return true;
                    }
                case 14: for (int i = 0; i < r.Pages.Count; i++) put(bases[i] + ".plist", Plist(r.Pages[i], bases[i] + IX)); return true;
                case 15: case 26: for (int i = 0; i < r.Pages.Count; i++) put(bases[i] + ".plist", Plist2(r.Pages[i], bases[i] + IX)); return true;
                case 16: for (int i = 0; i < r.Pages.Count; i++) put(bases[i] + ".json", FramesJson(r.Pages[i], s, bases[i] + IX, true, false, null, null)); return true;
                case 17: case 18: case 19: for (int i = 0; i < r.Pages.Count; i++) put(bases[i] + ".xml", Sparrow(r.Pages[i], s, bases[i] + IX)); return true;
                case 20: for (int i = 0; i < r.Pages.Count; i++) put(bases[i] + ".json", FramesJson(r.Pages[i], s, bases[i] + IX, false, false, null, null)); return true;
                case 21: for (int i = 0; i < r.Pages.Count; i++) put(bases[i] + ".atlas", Laya(r.Pages[i], bases[i] + IX)); return true;
                case 22: for (int i = 0; i < r.Pages.Count; i++) put(bases[i] + ".json", PlayCanvas(r.Pages[i], s, bases[i] + IX)); return true;
                case 23: put(s.SheetName + ".lua", Love(r, s, bases, Sequences(r, clips, true))); return true;
                case 24: case 25: for (int i = 0; i < r.Pages.Count; i++) put(bases[i] + ".css", Css(r.Pages[i], s, bases[i] + IX, s.Engine == 25)); return true;
                case 27: for (int i = 0; i < r.Pages.Count; i++) put(bases[i] + ".imageset", Cegui(r.Pages[i], bases[i], bases[i] + IX)); return true;
                case 28: put(s.SheetName + ".xaml", Xaml(r, bases)); return true;
                case 29: for (int i = 0; i < r.Pages.Count; i++) put(bases[i] + " subimages.txt", Agk(r.Pages[i])); return true;
                case 30: for (int i = 0; i < r.Pages.Count; i++) put(bases[i] + ".json", Mapbox(r.Pages[i])); return true;
            }
            return false;
        }

        // cocos2d (old, format 2) and UIKit plist
        static string Plist2(Page p, string image)
        {
            StringBuilder b = new StringBuilder("<?xml version=\"1.0\" encoding=\"UTF-8\"?>\n<!DOCTYPE plist PUBLIC \"-//Apple//DTD PLIST 1.0//EN\" \"http://www.apple.com/DTDs/PropertyList-1.0.dtd\">\n<plist version=\"1.0\">\n<dict>\n<key>frames</key>\n<dict>\n");
            foreach (SpriteItem it in p.Items)
            {
                double ox = it.TX + it.TW / 2.0 - it.W / 2.0, oy = it.H / 2.0 - (it.TY + it.TH / 2.0);
                b.Append("<key>").Append(X(it.Name + ".png")).Append("</key>\n<dict>\n<key>frame</key>\n<string>{{").Append(it.X).Append(",").Append(it.Y).Append("},{").Append(it.TW).Append(",").Append(it.TH)
                 .Append("}}</string>\n<key>offset</key>\n<string>{").Append(F(ox)).Append(",").Append(F(oy)).Append("}</string>\n<key>rotated</key>\n<false/>\n<key>sourceColorRect</key>\n<string>{{")
                 .Append(it.TX).Append(",").Append(it.TY).Append("},{").Append(it.TW).Append(",").Append(it.TH).Append("}}</string>\n<key>sourceSize</key>\n<string>{").Append(it.W).Append(",").Append(it.H).Append("}</string>\n</dict>\n");
            }
            b.Append("</dict>\n<key>metadata</key>\n<dict>\n<key>format</key>\n<integer>2</integer>\n<key>realTextureFileName</key>\n<string>").Append(X(image))
             .Append("</string>\n<key>size</key>\n<string>{").Append(p.W).Append(",").Append(p.H).Append("}</string>\n<key>textureFileName</key>\n<string>").Append(X(image)).Append("</string>\n</dict>\n</dict>\n</plist>\n");
            return b.ToString();
        }

        /// <summary>Solar2D image sheet: graphics.newImageSheet("x.png", require("x"):getSheet()); sequences for display.newSprite.</summary>
        static string Solar(Page p, Settings s, int page, List<Seq> seqs)
        {
            StringBuilder b = new StringBuilder("-- Created with AnimSheet\n--   local info = require(\"" + (s.SheetName) + "\")\n--   local sheet = graphics.newImageSheet(\"<this sheet>.png\", info:getSheet())\n--   local sprite = display.newSprite(sheet, info.sequences)\n\nlocal SheetInfo = {}\n\nSheetInfo.sheet =\n{\n    frames = {\n");
            Dictionary<string, int> idx = new Dictionary<string, int>();
            for (int i = 0; i < p.Items.Count; i++)
            {
                SpriteItem it = p.Items[i]; idx[it.Name] = i + 1;
                b.Append("        { x=").Append(it.X).Append(", y=").Append(it.Y).Append(", width=").Append(it.TW).Append(", height=").Append(it.TH)
                 .Append(", sourceX=").Append(it.TX).Append(", sourceY=").Append(it.TY).Append(", sourceWidth=").Append(it.W).Append(", sourceHeight=").Append(it.H).Append(" }, -- ").Append(it.Name).Append("\n");
            }
            b.Append("    },\n    sheetContentWidth = ").Append(p.W).Append(",\n    sheetContentHeight = ").Append(p.H).Append("\n}\n\nSheetInfo.frameIndex =\n{\n");
            foreach (SpriteItem it in p.Items) b.Append("    [").Append(Lua(it.Name)).Append("] = ").Append(idx[it.Name]).Append(",\n");
            b.Append("}\n\nSheetInfo.sequences =\n{\n");
            foreach (Seq q in seqs)
            {
                List<int> f = new List<int>(); double ms = 0;
                foreach (SpriteItem it in q.Frames) { if (it.Page != page) continue; for (int h = 0; h < Math.Max(1, it.Hold); h++) f.Add(idx[it.Name]); ms += Math.Max(1, it.Hold) * 1000.0 / q.Fps; }
                if (f.Count == 0) continue;
                b.Append("    { name=").Append(Lua(q.Key)).Append(", frames={ ").Append(string.Join(", ", f.ConvertAll(delegate(int v) { return v.ToString(); }).ToArray()))
                 .Append(" }, time=").Append((int)Math.Round(ms)).Append(", loopCount=").Append(q.Cfg.Loop ? 0 : 1)
                 .Append(s.PingPong && s.Layout == 0 ? ", loopDirection=\"bounce\"" : "").Append(" },\n");
            }
            b.Append("}\n\nfunction SheetInfo:getSheet() return self.sheet end\nfunction SheetInfo:getFrameIndex(name) return self.frameIndex[name] end\n\nreturn SheetInfo\n");
            return b.ToString();
        }

        static string Laya(Page p, string image)
        {
            StringBuilder b = new StringBuilder("{\"frames\":{\n");
            for (int i = 0; i < p.Items.Count; i++)
            {
                SpriteItem it = p.Items[i];
                b.Append("\"").Append(Esc(it.Name + ".png")).Append("\":{\"frame\":{\"h\":").Append(it.TH).Append(",\"idx\":0,\"w\":").Append(it.TW).Append(",\"x\":").Append(it.X).Append(",\"y\":").Append(it.Y)
                 .Append("},\"sourceSize\":{\"h\":").Append(it.H).Append(",\"w\":").Append(it.W).Append("},\"spriteSourceSize\":{\"x\":").Append(it.TX).Append(",\"y\":").Append(it.TY).Append("}}")
                 .Append(i < p.Items.Count - 1 ? ",\n" : "\n");
            }
            b.Append("},\n\"meta\":{\"image\":\"").Append(Esc(image)).Append("\",\"prefix\":\"\"}}\n");
            return b.ToString();
        }

        /// <summary>PlayCanvas texture atlas frames: rect [x, y from bottom, w, h], pivot, border [left, bottom, right, top].</summary>
        static string PlayCanvas(Page p, Settings s, string image)
        {
            StringBuilder b = new StringBuilder("{\"frames\": {\n");
            for (int i = 0; i < p.Items.Count; i++)
            {
                SpriteItem it = p.Items[i];
                double px, py; TrimmedPivot(it, s, out px, out py);
                b.Append("  \"").Append(i).Append("\": {\"name\": \"").Append(Esc(it.Name)).Append("\", \"rect\": [").Append(it.X).Append(", ").Append(p.H - it.Y - it.TH).Append(", ").Append(it.TW).Append(", ").Append(it.TH)
                 .Append("], \"pivot\": [").Append(F(px)).Append(", ").Append(F(py)).Append("], \"border\": [").Append(it.BL).Append(", ").Append(it.BB).Append(", ").Append(it.BR).Append(", ").Append(it.BT).Append("]}")
                 .Append(i < p.Items.Count - 1 ? ",\n" : "\n");
            }
            b.Append("},\n\"meta\": {\"app\": \"AnimSheet\", \"image\": \"").Append(Esc(image)).Append("\", \"size\": {\"w\": ").Append(p.W).Append(", \"h\": ").Append(p.H).Append("}}\n}\n");
            return b.ToString();
        }

        /// <summary>LÖVE: a Lua table of frames (for love.graphics.newQuad) and animations.</summary>
        static string Love(PackResult r, Settings s, string[] bases, List<Seq> seqs)
        {
            StringBuilder b = new StringBuilder("-- Created with AnimSheet\n-- local data = require(\"" + s.SheetName + "\")\n-- local f = data.frames[\"name\"]\n-- local quad = love.graphics.newQuad(f.x, f.y, f.w, f.h, sheets[f.sheet]:getDimensions())\n-- draw at (x + f.ox, y + f.oy) to keep trimmed frames aligned; f.sw, f.sh = original size\n\nreturn {\n  sheets = { ");
            for (int i = 0; i < bases.Length; i++) b.Append(i > 0 ? ", " : "").Append("{ image = ").Append(Lua(bases[i] + IX)).Append(", width = ").Append(r.Pages[i].W).Append(", height = ").Append(r.Pages[i].H).Append(" }");
            b.Append(" },\n  frames = {\n");
            foreach (Page p in r.Pages)
                foreach (SpriteItem it in p.Items)
                {
                    double px, py; Pivot(it, s, out px, out py);
                    b.Append("    [").Append(Lua(it.Name)).Append("] = { sheet = ").Append(it.Page + 1).Append(", x = ").Append(it.X).Append(", y = ").Append(it.Y).Append(", w = ").Append(it.TW).Append(", h = ").Append(it.TH)
                     .Append(", ox = ").Append(it.TX).Append(", oy = ").Append(it.TY).Append(", sw = ").Append(it.W).Append(", sh = ").Append(it.H)
                     .Append(", px = ").Append(F(px * it.W)).Append(", py = ").Append(F((1 - py) * it.H)).Append(" },\n");
                }
            b.Append("  },\n  animations = {\n");
            foreach (Seq q in seqs)
            {
                b.Append("    [").Append(Lua(q.Key)).Append("] = { fps = ").Append(F(q.Fps)).Append(", loop = ").Append(q.Cfg.Loop ? "true" : "false").Append(", frames = { ");
                for (int i = 0; i < q.Frames.Count; i++) b.Append(i > 0 ? ", " : "").Append(Lua(q.Frames[i].Name));
                b.Append(" }, durations = { ");
                for (int i = 0; i < q.Frames.Count; i++) b.Append(i > 0 ? ", " : "").Append(F(Math.Max(1, q.Frames[i].Hold) / q.Fps));
                b.Append(" } },\n");
            }
            b.Append("  },\n}\n");
            return b.ToString();
        }

        /// <summary>CSS sprites: class .sprite-name per sprite. Retina: the sheet is drawn at half size (2× PNG).</summary>
        static string Css(Page p, Settings s, string image, bool retina)
        {
            double k = retina ? 0.5 : 1;
            string root = Ident(s.SheetName, "sprite").ToLowerInvariant();
            StringBuilder b = new StringBuilder("/* Created with AnimSheet — <span class=\"" + root + " " + root + "-NAME\"></span> */\n");
            b.Append(".").Append(root).Append(" { display: inline-block; background-image: url(\"").Append(image).Append("\"); background-repeat: no-repeat;")
             .Append(retina ? " background-size: " + F(p.W * k) + "px " + F(p.H * k) + "px;" : "").Append(" }\n");
            foreach (SpriteItem it in p.Items)
            {
                b.Append(".").Append(root).Append("-").Append(Ident(it.Name, "sprite")).Append(" { width: ").Append(F(it.TW * k)).Append("px; height: ").Append(F(it.TH * k))
                 .Append("px; background-position: -").Append(F(it.X * k)).Append("px -").Append(F(it.Y * k)).Append("px;");
                if (it.TW != it.W || it.TH != it.H)
                    b.Append(" margin: ").Append(F(it.TY * k)).Append("px ").Append(F((it.W - it.TW - it.TX) * k)).Append("px ").Append(F((it.H - it.TH - it.TY) * k)).Append("px ").Append(F(it.TX * k)).Append("px;");
                b.Append(" }\n");
            }
            return b.ToString();
        }

        static string Cegui(Page p, string name, string image)
        {
            StringBuilder b = new StringBuilder("<?xml version=\"1.0\" ?>\n<!-- Created with AnimSheet -->\n<Imageset version=\"2\" name=\"");
            b.Append(X(name)).Append("\" imagefile=\"").Append(X(image)).Append("\" nativeHorzRes=\"").Append(p.W).Append("\" nativeVertRes=\"").Append(p.H).Append("\" autoScaled=\"false\">\n");
            foreach (SpriteItem it in p.Items)
                b.Append("    <Image name=\"").Append(X(it.Name)).Append("\" xPos=\"").Append(it.X).Append("\" yPos=\"").Append(it.Y).Append("\" width=\"").Append(it.TW).Append("\" height=\"").Append(it.TH)
                 .Append("\" xOffset=\"").Append(it.TX).Append("\" yOffset=\"").Append(it.TY).Append("\" />\n");
            b.Append("</Imageset>\n");
            return b.ToString();
        }

        /// <summary>NoesisGUI / WPF ResourceDictionary: an ImageBrush per sprite ({StaticResource name}).</summary>
        static string Xaml(PackResult r, string[] bases)
        {
            StringBuilder b = new StringBuilder("<!-- Created with AnimSheet -->\n<ResourceDictionary xmlns=\"http://schemas.microsoft.com/winfx/2006/xaml/presentation\" xmlns:x=\"http://schemas.microsoft.com/winfx/2006/xaml\">\n");
            foreach (Page p in r.Pages)
                foreach (SpriteItem it in p.Items)
                {
                    string key = Regex.Replace(it.Name, @"[^A-Za-z0-9_]", "_"); if (key.Length == 0 || char.IsDigit(key[0])) key = "_" + key;
                    b.Append("    <ImageBrush x:Key=\"").Append(key).Append("\" ImageSource=\"").Append(X(bases[it.Page] + IX)).Append("\" ViewboxUnits=\"Absolute\" Viewbox=\"")
                     .Append(it.X).Append(",").Append(it.Y).Append(",").Append(it.TW).Append(",").Append(it.TH).Append("\" Stretch=\"Uniform\"/>\n");
                }
            b.Append("</ResourceDictionary>\n");
            return b.ToString();
        }

        /// <summary>AppGameKit "<image> subimages.txt": name:x:y:width:height per line, read by LoadSubImage.</summary>
        static string Agk(Page p)
        {
            StringBuilder b = new StringBuilder();
            foreach (SpriteItem it in p.Items) b.Append(it.Name.Replace(":", "_")).Append(":").Append(it.X).Append(":").Append(it.Y).Append(":").Append(it.TW).Append(":").Append(it.TH).Append("\n");
            return b.ToString();
        }

        static string Mapbox(Page p)
        {
            StringBuilder b = new StringBuilder("{\n");
            for (int i = 0; i < p.Items.Count; i++)
            {
                SpriteItem it = p.Items[i];
                b.Append("  \"").Append(Esc(it.Name)).Append("\": {\"x\": ").Append(it.X).Append(", \"y\": ").Append(it.Y).Append(", \"width\": ").Append(it.TW).Append(", \"height\": ").Append(it.TH).Append(", \"pixelRatio\": 1}")
                 .Append(i < p.Items.Count - 1 ? ",\n" : "\n");
            }
            return b.Append("}\n").ToString();
        }
    }
}
