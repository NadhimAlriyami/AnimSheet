// AnimSheet - Designed by Nadhim Al.riyami
// Publishes packed sheets: PNG, Unity .meta (multiple-sprite import), JSON (hash), Unity .anim clips.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text;
using System.Text.RegularExpressions;

namespace AnimSheet
{
    static partial class Exporter
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        static string F(double v) { return v.ToString("0.######", Inv); }

        public static readonly string[] PivotNames = { "Center", "Top Left", "Top", "Top Right", "Left", "Right", "Bottom Left", "Bottom", "Bottom Right", "Custom" };
        static readonly double[,] PivotXY = { { .5, .5 }, { 0, 1 }, { .5, 1 }, { 1, 1 }, { 0, .5 }, { 1, .5 }, { 0, 0 }, { .5, 0 }, { 1, 0 } };

        /// <summary>Pivot of a sprite in its original (untrimmed) image, normalised, y up.</summary>
        public static void Pivot(SpriteItem it, Settings s, out double px, out double py)
        {
            int m = it.PivotMode >= 0 ? it.PivotMode : it.FPivot >= 0 ? it.FPivot : s.Pivot;
            if (m >= 0 && m <= 8) { px = PivotXY[m, 0]; py = PivotXY[m, 1]; }
            else if (it.PivotMode == 9) { px = it.PivX; py = it.PivY; }
            else { px = s.PivotX; py = s.PivotY; }
        }

        /// <summary>Pivot relative to the trimmed rect, so trimmed animation frames stay aligned in Unity.</summary>
        static void TrimmedPivot(SpriteItem it, Settings s, out double px, out double py)
        {
            double ox, oy; Pivot(it, s, out ox, out oy);
            ox *= it.W; oy *= it.H;
            int bottom = it.H - (it.TY + it.TH);
            px = (ox - it.TX) / it.TW; py = (oy - bottom) / it.TH;
        }

        /// <summary>Folder that makes a clip: the dropped folder's own name for frames directly inside it,
        /// or the sub-folder path below it ("Run", "Hero_Attack"). Null for loose files.</summary>
        public static string FolderKey(SpriteItem it, Dictionary<string, string> rootNames)
        {
            if (it.Root == null) return null;
            try
            {
                string root = it.Root.TrimEnd('\\', '/'), dir = Path.GetDirectoryName(it.Path);
                string rn;
                if (rootNames == null || !rootNames.TryGetValue(root, out rn)) rn = Path.GetFileName(root);
                if (string.IsNullOrEmpty(rn)) rn = root;
                if (dir.Length <= root.Length) return rn;
                string rel = dir.Substring(root.Length).Trim('\\', '/');
                return rel.Length == 0 ? rn : rel.Replace('\\', '_').Replace('/', '_');
            }
            catch { return null; }
        }

        /// <summary>Unique display name per dropped folder ("Run", "Run (2)" …) in the order they appear.</summary>
        public static Dictionary<string, string> RootNames(IEnumerable<SpriteItem> sprites)
        {
            Dictionary<string, string> r = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SpriteItem it in sprites)
            {
                if (it.Root == null) continue;
                string root = it.Root.TrimEnd('\\', '/');
                if (r.ContainsKey(root)) continue;
                string n = Path.GetFileName(root); if (string.IsNullOrEmpty(n)) n = root;
                string u = n; int k = 2;
                while (!used.Add(u)) u = n + " (" + (k++) + ")";
                r[root] = u;
            }
            return r;
        }

        /// <summary>Animation clips: each sub-folder (mode 0) or each name_NN sequence. Frames in play order; ping-pong copies last.</summary>
        public static Dictionary<string, List<SpriteItem>> Groups(IEnumerable<SpriteItem> sprites, int mode)
        {
            Regex rx = new Regex(@"^(.*?)[_\-\. ]?(\d+)$");
            Dictionary<string, List<SpriteItem>> folders = new Dictionary<string, List<SpriteItem>>(StringComparer.OrdinalIgnoreCase);
            Dictionary<string, List<KeyValuePair<long, SpriteItem>>> g = new Dictionary<string, List<KeyValuePair<long, SpriteItem>>>(StringComparer.OrdinalIgnoreCase);
            List<SpriteItem> copies = new List<SpriteItem>();
            Dictionary<string, string> rootNames = mode == 0 ? RootNames(sprites) : null;
            foreach (SpriteItem it in sprites)
            {
                if (it.CopyOf != null) { copies.Add(it); continue; }
                string fk = mode == 0 ? FolderKey(it, rootNames) : null;
                if (fk != null)
                {
                    List<SpriteItem> fl;
                    if (!folders.TryGetValue(fk, out fl)) folders[fk] = fl = new List<SpriteItem>();
                    fl.Add(it); continue;
                }
                Match m = rx.Match(it.Name);
                if (!m.Success) continue;
                string key = m.Groups[1].Value.TrimEnd('_', '-', '.', ' ');
                if (key.Length == 0) key = "anim";
                long n; long.TryParse(m.Groups[2].Value.Length > 15 ? m.Groups[2].Value.Substring(0, 15) : m.Groups[2].Value, out n);
                List<KeyValuePair<long, SpriteItem>> l;
                if (!g.TryGetValue(key, out l)) g[key] = l = new List<KeyValuePair<long, SpriteItem>>();
                l.Add(new KeyValuePair<long, SpriteItem>(n, it));
            }
            Dictionary<string, List<SpriteItem>> r = new Dictionary<string, List<SpriteItem>>(StringComparer.OrdinalIgnoreCase);
            foreach (KeyValuePair<string, List<SpriteItem>> kv in folders)
            {
                kv.Value.Sort(delegate(SpriteItem a, SpriteItem b) { return Project.Natural(a.Path, b.Path); });
                r[kv.Key] = kv.Value;
            }
            foreach (KeyValuePair<string, List<KeyValuePair<long, SpriteItem>>> kv in g)
            {
                if (kv.Value.Count < 2) continue;
                kv.Value.Sort(delegate(KeyValuePair<long, SpriteItem> a, KeyValuePair<long, SpriteItem> b) { int c = a.Key.CompareTo(b.Key); return c != 0 ? c : string.CompareOrdinal(a.Value.Name, b.Value.Name); });
                List<SpriteItem> l = new List<SpriteItem>();
                foreach (KeyValuePair<long, SpriteItem> x in kv.Value) l.Add(x.Value);
                string key = kv.Key; int k = 2;
                while (r.ContainsKey(key)) key = kv.Key + "_" + (k++);
                r[key] = l;
            }
            // baked ping-pong copies follow their originals' clip, in sheet order
            foreach (SpriteItem c in copies)
                foreach (List<SpriteItem> l in r.Values)
                    if (l.Contains(c.CopyOf)) { l.Add(c); break; }
            return r;
        }

        static ulong Fnv(string s)
        {
            ulong h = 14695981039346656037UL;
            foreach (char c in s) { h ^= c; h *= 1099511628211UL; }
            return h;
        }
        public static long InternalId(string name)
        {
            long v = (long)(Fnv("AnimSheet:" + name) & 0x7FFFFFFFFFFFFFFFUL);
            return v < 100000000 ? v + 100000000 : v;
        }
        static string SpriteId(string name) { return Fnv("sid:" + name).ToString("x16") + Fnv("sid2:" + name).ToString("x16"); }

        static string GuidFor(string metaPath)
        {
            try
            {
                if (File.Exists(metaPath))
                {
                    Match m = Regex.Match(File.ReadAllText(metaPath), @"guid:\s*([0-9a-fA-F]{32})");
                    if (m.Success) return m.Groups[1].Value.ToLowerInvariant();
                }
            }
            catch { }
            return Guid.NewGuid().ToString("N");
        }

        /// <summary>Extension of the sheet image for this publish (.png, .pvr.ccz, .dds …).</summary>
        static string IX = ".png";
        static bool PremultOut;

        public static List<string> Publish(PackResult r, Dictionary<string, ClipCfg> clips)
        {
            Settings s = r.S;
            IX = Tex.Ext(s); PremultOut = s.Premultiply;
            List<string> written = new List<string>();
            string dir = s.OutputDir;
            Directory.CreateDirectory(dir);
            int unnamed = 0; foreach (Page pg in r.Pages) if (pg.Name == null) unnamed++;
            bool multi = unnamed > 1; int ui = 0;
            string[] guids = new string[r.Pages.Count], bases = new string[r.Pages.Count];
            bool unity = s.Engine == 0, sheetPng = !(s.Engine == 4 && s.GmStrips && !s.GmSheet);
            for (int i = 0; i < r.Pages.Count; i++)
            {
                Page p = r.Pages[i];
                string baseName = p.Name != null ? s.SheetName + "_" + Safe(p.Name) : s.SheetName + (multi ? "_" + (ui++) : "");
                bases[i] = baseName;
                if (!sheetPng) continue;
                string png = Tex.Save(Path.Combine(dir, baseName), p.Px, p.W, p.H, s); written.Add(png);
                string nguid = null;
                if (p.NormalPx != null)
                {
                    string npng = Path.Combine(dir, baseName + s.NormalSuffix + ".png");
                    Png.Save(npng, p.NormalPx, p.W, p.H, Math.Min(s.PngMode, 1), 256, false); written.Add(npng);   // normal maps never lose colours
                    if (unity && s.ExportMeta)
                    {
                        nguid = GuidFor(npng + ".meta");
                        File.WriteAllText(npng + ".meta", NormalMeta(nguid, s, Math.Max(p.W, p.H))); written.Add(npng + ".meta");
                    }
                }
                if (unity && s.ExportMeta)
                {
                    guids[i] = GuidFor(png + ".meta");
                    File.WriteAllText(png + ".meta", SheetMeta(guids[i], p, s, nguid)); written.Add(png + ".meta");
                }
                if (unity && s.ExportJson)
                {
                    string js = Path.Combine(dir, baseName + ".json");
                    File.WriteAllText(js, Json(p, s, baseName + IX)); written.Add(js);
                }
            }
            if (!unity) { EngineFiles(r, clips, bases, written); return written; }
            if (s.ExportAnim && s.ExportMeta)
            {
                List<SpriteItem> placed = new List<SpriteItem>();
                foreach (Page p in r.Pages) placed.AddRange(p.Items);
                Dictionary<string, List<SpriteItem>> groups = Groups(placed, s.ClipMode);
                if (groups.Count > 0)
                {
                    string ad = dir;   // clips and controller sit next to the sheet
                    List<KeyValuePair<string, string>> made = new List<KeyValuePair<string, string>>();   // clip key -> .anim guid
                    List<string> keys = new List<string>(groups.Keys);
                    keys.Sort(Project.Natural);
                    foreach (string key in keys)
                    {
                        ClipCfg cfg; if (clips == null || !clips.TryGetValue(key, out cfg)) { cfg = new ClipCfg(); cfg.Loop = s.AnimLoop; }
                        string f = Path.Combine(ad, s.SheetName + "_" + Safe(key) + ".anim");
                        File.WriteAllText(f, Anim(key, groups[key], guids, s, cfg)); written.Add(f);
                        string g = GuidFor(f + ".meta");
                        File.WriteAllText(f + ".meta", NativeMeta(g, 7400000)); written.Add(f + ".meta");
                        made.Add(new KeyValuePair<string, string>(key, g));
                    }
                    if (s.ExportController)
                    {
                        string cf = Path.Combine(ad, s.SheetName + ".controller");
                        File.WriteAllText(cf, Controller(s.SheetName, made, clips, s)); written.Add(cf);
                        File.WriteAllText(cf + ".meta", NativeMeta(GuidFor(cf + ".meta"), 9100000)); written.Add(cf + ".meta");
                    }
                }
            }
            return written;
        }

        static string Safe(string n)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            return n;
        }

        static string Yaml(string v)
        {
            if (v.Length == 0) return "''";
            foreach (char c in v) if (!(char.IsLetterOrDigit(c) || c == '_' || c == '-' || c == '.')) return "'" + v.Replace("'", "''") + "'";
            if (char.IsDigit(v[0]) || v[0] == '-' || v[0] == '.') return "'" + v + "'";
            return v;
        }

        static void Platform(StringBuilder b, string target, int max, Settings s)
        {
            b.Append("  - serializedVersion: 3\n    buildTarget: ").Append(target).Append("\n    maxTextureSize: ").Append(max)
             .Append("\n    resizeAlgorithm: 0\n    textureFormat: -1\n    textureCompression: ").Append(s.UnityCompression)
             .Append("\n    compressionQuality: ").Append(s.CrunchQuality).Append("\n    crunchedCompression: ").Append(s.Crunch && s.UnityCompression != 0 ? 1 : 0).Append("\n    allowsAlphaSplitting: 0\n    overridden: 0\n    androidETC2FallbackOverride: 0\n    forceMaximumCompressionQuality_BC6H_BC7: 0\n");
        }

        static int MaxTex(int n) { int m = 32; while (m < n) m *= 2; return Math.Min(16384, m); }

        static void Common(StringBuilder b, string guid, Settings s, int textureType, int spriteMode, bool alpha, int max)
        {
            b.Append("fileFormatVersion: 2\nguid: ").Append(guid).Append("\nTextureImporter:\n  internalIDToNameTable: []\n  externalObjects: {}\n  serializedVersion: 12\n");
            b.Append("  mipmaps:\n    mipMapMode: 0\n    enableMipMap: 0\n    sRGBTexture: ").Append(textureType == 1 ? 0 : 1)
             .Append("\n    linearTexture: 0\n    fadeOut: 0\n    borderMipMap: 0\n    mipMapsPreserveCoverage: 0\n    alphaTestReferenceValue: 0.5\n    mipMapFadeDistanceStart: 1\n    mipMapFadeDistanceEnd: 3\n");
            b.Append("  bumpmap:\n    convertToNormalMap: 0\n    externalNormalMap: 0\n    heightScale: 0.25\n    normalMapFilter: 0\n    flipGreenChannel: 0\n");
            b.Append("  isReadable: 0\n  streamingMipmaps: 0\n  streamingMipmapsPriority: 0\n  vTOnly: 0\n  ignoreMipmapLimit: 0\n  grayScaleToAlpha: 0\n  generateCubemap: 6\n  cubemapConvolution: 0\n  seamlessCubemap: 0\n  textureFormat: 1\n");
            b.Append("  maxTextureSize: ").Append(max).Append("\n  textureSettings:\n    serializedVersion: 2\n    filterMode: ").Append(s.FilterMode)
             .Append("\n    aniso: 1\n    mipBias: 0\n    wrapU: 1\n    wrapV: 1\n    wrapW: 1\n  nPOTScale: 0\n  lightmap: 0\n  compressionQuality: 50\n");
            b.Append("  spriteMode: ").Append(spriteMode).Append("\n  spriteExtrude: 1\n  spriteMeshType: ").Append(s.MeshType)
             .Append("\n  alignment: 0\n  spritePivot: {x: 0.5, y: 0.5}\n  spritePixelsToUnits: ").Append(s.PPU)
             .Append("\n  spriteBorder: {x: 0, y: 0, z: 0, w: 0}\n  spriteGenerateFallbackPhysicsShape: 1\n  alphaUsage: ").Append(alpha ? 1 : 0)
             .Append("\n  alphaIsTransparency: ").Append(alpha && !s.Premultiply ? 1 : 0)
             .Append("\n  spriteTessellationDetail: -1\n  textureType: ").Append(textureType)
             .Append("\n  textureShape: 1\n  singleChannelComponent: 0\n  flipbookRows: 1\n  flipbookColumns: 1\n  maxTextureSizeSet: 0\n  compressionQualitySet: 0\n  textureFormatSet: 0\n  ignorePngGamma: 0\n  applyGammaDecoding: 0\n  swizzle: 50462976\n  cookieLightType: 0\n  platformSettings:\n");
            Platform(b, "DefaultTexturePlatform", max, s);
            Platform(b, "Standalone", max, s);
        }

        /// <summary>Unity sprite outline: points relative to the sprite rect centre, y up.</summary>
        static string PathsYaml(SpriteItem it, List<double[]> paths)
        {
            if (paths == null || paths.Count == 0 || it.Rot) return " []\n";
            StringBuilder o = new StringBuilder("\n");
            foreach (double[] pth in paths)
                for (int i = 0; i < pth.Length; i += 2)
                {
                    double x = pth[i] - it.TW / 2.0, y = it.TH / 2.0 - pth[i + 1];
                    o.Append(i == 0 ? "      - - " : "        - ").Append("{x: ").Append(F(x)).Append(", y: ").Append(F(y)).Append("}\n");
                }
            return o.ToString();
        }

        static string OutlineYaml(SpriteItem it)
        {
            if (it.Outline == null || it.Outline.Length < 6 || it.Rot) return " []\n";
            StringBuilder o = new StringBuilder("\n");
            for (int i = 0; i < it.Outline.Length; i += 2)
            {
                double x = it.Outline[i] - it.TW / 2.0, y = it.TH / 2.0 - it.Outline[i + 1];
                o.Append(i == 0 ? "      - - " : "        - ").Append("{x: ").Append(F(x)).Append(", y: ").Append(F(y)).Append("}\n");
            }
            return o.ToString();
        }

        static string SheetMeta(string guid, Page p, Settings s, string normalGuid)
        {
            StringBuilder b = new StringBuilder();
            Common(b, guid, s, 8, 2, true, MaxTex(Math.Max(p.W, p.H)));
            b.Append("  spriteSheet:\n    serializedVersion: 2\n    sprites:\n");
            List<SpriteItem> items = new List<SpriteItem>(p.Items);
            items.Sort(delegate(SpriteItem a, SpriteItem c) { return string.CompareOrdinal(a.Name, c.Name); });
            foreach (SpriteItem it in items)
            {
                double px, py; TrimmedPivot(it, s, out px, out py);
                int ry = p.H - it.Y - it.TH;
                b.Append("    - serializedVersion: 2\n      name: ").Append(Yaml(it.Name))
                 .Append("\n      rect:\n        serializedVersion: 2\n        x: ").Append(it.X).Append("\n        y: ").Append(ry)
                 .Append("\n        width: ").Append(it.TW).Append("\n        height: ").Append(it.TH)
                 .Append("\n      alignment: 9\n      pivot: {x: ").Append(F(px)).Append(", y: ").Append(F(py)).Append("}\n");
                double kx = it.RawW > 0 ? (double)it.W / it.RawW : s.Scale, ky = it.RawH > 0 ? (double)it.H / it.RawH : s.Scale;
                b.Append("      border: {x: ").Append((int)Math.Round(it.BL * kx)).Append(", y: ").Append((int)Math.Round(it.BB * ky))
                 .Append(", z: ").Append((int)Math.Round(it.BR * kx)).Append(", w: ").Append((int)Math.Round(it.BT * ky)).Append("}\n");
                string ol = OutlineYaml(it);
                b.Append("      customData: \n      outline:").Append(ol).Append("      physicsShape:").Append(PathsYaml(it, it.Physics)).Append("      tessellationDetail: -1\n      bones: []\n      spriteID: ").Append(SpriteId(it.Name))
                 .Append("\n      internalID: ").Append(InternalId(it.Name)).Append("\n      vertices: []\n      indices: \n      edges: []\n      weights: []\n");
            }
            b.Append("    outline: []\n    customData: \n    physicsShape: []\n    bones: []\n    spriteID: \n    internalID: 0\n    vertices: []\n    indices: \n    edges: []\n    weights: []\n");
            if (normalGuid != null)
                b.Append("    secondaryTextures:\n    - name: _NormalMap\n      texture: {fileID: 2800000, guid: ").Append(normalGuid).Append(", type: 3}\n");
            else b.Append("    secondaryTextures: []\n");
            b.Append("    spriteCustomMetadata:\n      entries: []\n    nameFileIdTable:\n");
            foreach (SpriteItem it in items) b.Append("      ").Append(Yaml(it.Name)).Append(": ").Append(InternalId(it.Name)).Append("\n");
            b.Append("  mipmapLimitGroupName: \n  pSDRemoveMatte: 0\n  userData: AnimSheet\n  assetBundleName: \n  assetBundleVariant: \n");
            return b.ToString();
        }

        static string NormalMeta(string guid, Settings s, int size)
        {
            StringBuilder b = new StringBuilder();
            Common(b, guid, s, 1, 1, false, MaxTex(size));
            b.Append("  spriteSheet:\n    serializedVersion: 2\n    sprites: []\n    outline: []\n    physicsShape: []\n    bones: []\n    spriteID: \n    internalID: 0\n    vertices: []\n    indices: \n    edges: []\n    weights: []\n    secondaryTextures: []\n    nameFileIdTable: {}\n");
            b.Append("  mipmapLimitGroupName: \n  pSDRemoveMatte: 0\n  userData: AnimSheet\n  assetBundleName: \n  assetBundleVariant: \n");
            return b.ToString();
        }

        static string Esc(string v) { return v.Replace("\\", "\\\\").Replace("\"", "\\\""); }

        static string Json(Page p, Settings s, string image)
        {
            StringBuilder b = new StringBuilder("{\"frames\": {\n");
            for (int i = 0; i < p.Items.Count; i++)
            {
                SpriteItem it = p.Items[i];
                double px, py; Pivot(it, s, out px, out py);
                bool trimmed = it.TW != it.W || it.TH != it.H;
                b.Append("  \"").Append(Esc(it.Name)).Append("\": {\"frame\": {\"x\":").Append(it.X).Append(",\"y\":").Append(it.Y).Append(",\"w\":").Append(it.TW).Append(",\"h\":").Append(it.TH)
                 .Append("}, \"rotated\": ").Append(it.Rot ? "true" : "false").Append(", \"trimmed\": ").Append(trimmed ? "true" : "false")
                 .Append(", \"spriteSourceSize\": {\"x\":").Append(it.TX).Append(",\"y\":").Append(it.TY).Append(",\"w\":").Append(it.TW).Append(",\"h\":").Append(it.TH)
                 .Append("}, \"sourceSize\": {\"w\":").Append(it.W).Append(",\"h\":").Append(it.H)
                 .Append("}, \"pivot\": {\"x\":").Append(F(px)).Append(",\"y\":").Append(F(1 - py)).Append("}")
                 .Append(it.AliasOf != null ? ", \"duplicateOf\": \"" + Esc(it.AliasOf.Name) + "\"" : "")
                 .Append("}").Append(i < p.Items.Count - 1 ? ",\n" : "\n");
            }
            b.Append("},\n\"meta\": {\"app\": \"AnimSheet\", \"image\": \"").Append(Esc(image)).Append("\", \"format\": \"RGBA8888\", \"size\": {\"w\":").Append(p.W).Append(",\"h\":").Append(p.H)
             .Append("}, \"scale\": \"").Append(F(s.Scale)).Append("\", \"premultipliedAlpha\": ").Append(s.Premultiply ? "true" : "false").Append("}\n}\n");
            return b.ToString();
        }

        static string NativeMeta(string guid, long mainId)
        {
            return "fileFormatVersion: 2\nguid: " + guid + "\nNativeFormatImporter:\n  externalObjects: {}\n  mainObjectFileID: " + mainId + "\n  userData: AnimSheet\n  assetBundleName: \n  assetBundleVariant: \n";
        }

        static string Anim(string name, List<SpriteItem> frames, string[] guids, Settings s, ClipCfg cfg)
        {
            if (s.PingPong && s.Layout == 0 && frames.Count > 2)
            {
                frames = new List<SpriteItem>(frames);
                for (int k = frames.Count - 2; k >= 1; k--) frames.Add(frames[k]);
            }
            double fps = cfg.Fps > 0 ? cfg.Fps : Math.Max(1, s.AnimFps);
            StringBuilder keys = new StringBuilder(), map = new StringBuilder(), events = new StringBuilder();
            HashSet<string> mapped = new HashSet<string>();
            double t = 0;
            for (int i = 0; i <= frames.Count; i++)
            {
                SpriteItem it = frames[Math.Min(i, frames.Count - 1)];
                string reff = "{fileID: " + InternalId(it.Name) + ", guid: " + guids[it.Page] + ", type: 3}";
                keys.Append("    - time: ").Append(F(t)).Append("\n      value: ").Append(reff).Append("\n");
                if (mapped.Add(reff)) map.Append("    - ").Append(reff).Append("\n");
                if (i == frames.Count) break;
                foreach (FrameEvent fe in it.Events) if (fe.Name.Trim().Length > 0) events.Append(Event(t, fe));
                t += Math.Max(1, it.Hold) / fps;
            }
            StringBuilder b = new StringBuilder();
            b.Append("%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!74 &7400000\nAnimationClip:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n  m_Name: ")
             .Append(Yaml(s.SheetName + "_" + name))
             .Append("\n  serializedVersion: 7\n  m_Legacy: 0\n  m_Compressed: 0\n  m_UseHighQualityCurve: 1\n  m_RotationCurves: []\n  m_CompressedRotationCurves: []\n  m_EulerCurves: []\n  m_PositionCurves: []\n  m_ScaleCurves: []\n  m_FloatCurves: []\n  m_PPtrCurves:\n  - curve:\n")
             .Append(keys).Append("    attribute: m_Sprite\n    path: \n    classID: 212\n    script: {fileID: 0}\n    flags: 2\n  m_SampleRate: ").Append(F(fps))
             .Append("\n  m_WrapMode: 0\n  m_Bounds:\n    m_Center: {x: 0, y: 0, z: 0}\n    m_Extent: {x: 0, y: 0, z: 0}\n  m_ClipBindingConstant:\n    genericBindings:\n    - serializedVersion: 2\n      path: 0\n      attribute: 0\n      script: {fileID: 0}\n      typeID: 212\n      customType: 23\n      isPPtrCurve: 1\n      isIntCurve: 0\n      isSerializeReferenceCurve: 0\n    pptrCurveMapping:\n")
             .Append(map)
             .Append("  m_AnimationClipSettings:\n    serializedVersion: 2\n    m_AdditiveReferencePoseClip: {fileID: 0}\n    m_AdditiveReferencePoseTime: 0\n    m_StartTime: 0\n    m_StopTime: ").Append(F(t))
             .Append("\n    m_OrientationOffsetY: 0\n    m_Level: 0\n    m_CycleOffset: 0\n    m_HasAdditiveReferencePose: 0\n    m_LoopTime: ").Append(cfg.Loop ? 1 : 0)
             .Append("\n    m_LoopBlend: 0\n    m_LoopBlendOrientation: 0\n    m_LoopBlendPositionY: 0\n    m_LoopBlendPositionXZ: 0\n    m_KeepOriginalOrientation: 0\n    m_KeepOriginalPositionY: 1\n    m_KeepOriginalPositionXZ: 0\n    m_HeightFromFeet: 0\n    m_Mirror: 0\n  m_EditorCurves: []\n  m_EulerEditorCurves: []\n  m_HasGenericRootTransform: 0\n  m_HasMotionFloatCurves: 0\n  m_Events:");
            if (events.Length == 0) b.Append(" []\n"); else b.Append("\n").Append(events);
            return b.ToString();
        }

        static string Event(double t, FrameEvent e)
        {
            string v = (e.Value ?? "").Trim(), data = ""; int iv = 0; double fv = 0;
            if (e.Type == 1) int.TryParse(v, NumberStyles.Integer, Inv, out iv);
            else if (e.Type == 2) double.TryParse(v, NumberStyles.Float, Inv, out fv);
            else if (e.Type == 3) data = v;
            return "  - time: " + F(t) + "\n    functionName: " + Yaml(e.Name.Trim()) + "\n    data: " + (data.Length > 0 ? Yaml(data) : "") +
                   "\n    objectReferenceParameter: {fileID: 0}\n    floatParameter: " + F(fv) + "\n    intParameter: " + iv + "\n    messageOptions: " + (e.Require ? 0 : 1) + "\n";
        }

        static long Fid(string what) { return InternalId("ctl:" + what); }

        /// <summary>Animator Controller: one state per clip, a Trigger per state from Any State, one-shot clips return to the default state.</summary>
        static string Controller(string name, List<KeyValuePair<string, string>> clips, Dictionary<string, ClipCfg> cfgs, Settings s)
        {
            long sm = Fid(name + ":sm");
            int def = 0;
            for (int i = 0; i < clips.Count; i++) if (clips[i].Key.IndexOf("idle", StringComparison.OrdinalIgnoreCase) >= 0) { def = i; break; }
            StringBuilder b = new StringBuilder("%YAML 1.1\n%TAG !u! tag:unity3d.com,2011:\n--- !u!91 &9100000\nAnimatorController:\n  m_ObjectHideFlags: 0\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n  m_Name: ");
            b.Append(Yaml(name)).Append("\n  serializedVersion: 5\n  m_AnimatorParameters:\n");
            foreach (KeyValuePair<string, string> c in clips)
                b.Append("  - m_Name: ").Append(Yaml(c.Key)).Append("\n    m_Type: 9\n    m_DefaultFloat: 0\n    m_DefaultInt: 0\n    m_DefaultBool: 0\n    m_Controller: {fileID: 9100000}\n");
            b.Append("  m_AnimatorLayers:\n  - serializedVersion: 5\n    m_Name: Base Layer\n    m_StateMachine: {fileID: ").Append(sm)
             .Append("}\n    m_Mask: {fileID: 0}\n    m_Motions: []\n    m_Behaviours: []\n    m_BlendingMode: 0\n    m_SyncedLayerIndex: -1\n    m_DefaultWeight: 0\n    m_IKPass: 0\n    m_SyncedLayerAffectsTiming: 0\n    m_Controller: {fileID: 9100000}\n");
            // state machine
            b.Append("--- !u!1107 &").Append(sm).Append("\nAnimatorStateMachine:\n  serializedVersion: 6\n  m_ObjectHideFlags: 1\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n  m_Name: Base Layer\n  m_ChildStates:\n");
            for (int i = 0; i < clips.Count; i++)
                b.Append("  - serializedVersion: 1\n    m_State: {fileID: ").Append(Fid(name + ":st:" + clips[i].Key)).Append("}\n    m_Position: {x: ").Append(300 + (i % 3) * 230).Append(", y: ").Append(40 + (i / 3) * 80).Append(", z: 0}\n");
            b.Append("  m_ChildStateMachines: []\n  m_AnyStateTransitions:\n");
            foreach (KeyValuePair<string, string> c in clips) b.Append("  - {fileID: ").Append(Fid(name + ":any:" + c.Key)).Append("}\n");
            b.Append("  m_EntryTransitions: []\n  m_StateMachineTransitions: {}\n  m_StateMachineBehaviours: []\n  m_AnyStatePosition: {x: 40, y: 40, z: 0}\n  m_EntryPosition: {x: 40, y: 120, z: 0}\n  m_ExitPosition: {x: 40, y: 200, z: 0}\n  m_ParentStateMachinePosition: {x: 800, y: 20, z: 0}\n  m_DefaultState: {fileID: ")
             .Append(Fid(name + ":st:" + clips[def].Key)).Append("}\n");
            for (int i = 0; i < clips.Count; i++)
            {
                KeyValuePair<string, string> c = clips[i];
                ClipCfg cfg; if (cfgs == null || !cfgs.TryGetValue(c.Key, out cfg)) { cfg = new ClipCfg(); cfg.Loop = s.AnimLoop; }
                long st = Fid(name + ":st:" + c.Key), back = Fid(name + ":back:" + c.Key);
                bool oneShot = !cfg.Loop && i != def;
                b.Append("--- !u!1102 &").Append(st).Append("\nAnimatorState:\n  serializedVersion: 6\n  m_ObjectHideFlags: 1\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n  m_Name: ")
                 .Append(Yaml(c.Key)).Append("\n  m_Speed: 1\n  m_CycleOffset: 0\n  m_Transitions:");
                if (oneShot) b.Append("\n  - {fileID: ").Append(back).Append("}\n"); else b.Append(" []\n");
                b.Append("  m_StateMachineBehaviours: []\n  m_Position: {x: 50, y: 50, z: 0}\n  m_IKOnFeet: 0\n  m_WriteDefaultValues: 1\n  m_Mirror: 0\n  m_SpeedParameterActive: 0\n  m_MirrorParameterActive: 0\n  m_CycleOffsetParameterActive: 0\n  m_TimeParameterActive: 0\n  m_Motion: {fileID: 7400000, guid: ")
                 .Append(c.Value).Append(", type: 2}\n  m_Tag: \n  m_SpeedParameter: \n  m_MirrorParameter: \n  m_CycleOffsetParameter: \n  m_TimeParameter: \n");
                b.Append(Transition(Fid(name + ":any:" + c.Key), st, c.Key, false));
                if (oneShot) b.Append(Transition(back, Fid(name + ":st:" + clips[def].Key), null, true));
            }
            return b.ToString();
        }

        static string Transition(long id, long dst, string trigger, bool exitTime)
        {
            StringBuilder b = new StringBuilder("--- !u!1101 &");
            b.Append(id).Append("\nAnimatorStateTransition:\n  m_ObjectHideFlags: 1\n  m_CorrespondingSourceObject: {fileID: 0}\n  m_PrefabInstance: {fileID: 0}\n  m_PrefabAsset: {fileID: 0}\n  m_Name: \n  m_Conditions:");
            if (trigger != null) b.Append("\n  - m_ConditionMode: 1\n    m_ConditionEvent: ").Append(Yaml(trigger)).Append("\n    m_EventTreshold: 0\n"); else b.Append(" []\n");
            b.Append("  m_DstStateMachine: {fileID: 0}\n  m_DstState: {fileID: ").Append(dst).Append("}\n  m_Solo: 0\n  m_Mute: 0\n  m_IsExit: 0\n  serializedVersion: 3\n  m_TransitionDuration: 0\n  m_TransitionOffset: 0\n  m_ExitTime: 1\n  m_HasExitTime: ")
             .Append(exitTime ? 1 : 0).Append("\n  m_HasFixedDuration: 1\n  m_InterruptionSource: 0\n  m_OrderedInterruption: 1\n  m_CanTransitionToSelf: 0\n");
            return b.ToString();
        }
    }
}
