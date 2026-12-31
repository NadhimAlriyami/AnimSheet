// AnimSheet - Designed by Nadhim Al.riyami
// Data model: settings, sprites, project file.
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Web.Script.Serialization;

namespace AnimSheet
{
    public class Settings
    {
        public string OutputDir = "", SheetName = "SpriteSheet", NormalSuffix = "_n";
        public int MaxSize = 0, SizeMode = 0, Heuristic = 0;   // MaxSize 0 = Auto (smallest standard size that fits, up to 8192)
        public bool ForceSquare = false, Multipack = true;
        public bool SheetPerFolder = false;   // each folder / clip gets its own sheet
        public bool AllOneSheet = false;      // Folders tab switch: every folder on the shared sheet
        public bool Trim = true;
        public int AlphaThreshold = 0, TrimMargin = 0;
        public int Extrude = 1, Padding = 2, BorderPadding = 0;
        public bool Aliases = true;
        public double Scale = 1.0;
        public int Resize = 2;               // 0 Point, 1 Bilinear, 2 Mitchell (Unity default), 3 Lanczos
        public bool AlphaBleed = true, Premultiply = false, PrependFolder = false;
        public int PPU = 100, FilterMode = 1, Pivot = 0, MeshType = 1;
        public double PivotX = 0.5, PivotY = 0.5;
        public bool ExportMeta = true, ExportJson = false, ExportAnim = false, PackNormals = true;
        public int AnimFps = 12;
        public bool AutoPublish = false;
        public int Layout = 0, Order = 0, GridCols = 0, GridRows = 0;   // Order 5 = manual; GridRows 0 = as many as fit
        public bool AllowRotation = false, PingPong = false;
        public int ClipMode = 0;              // 0 sub-folders become clips (else names), 1 names only
        public bool ExportController = true;
        public int PngMode = 0, PngColors = 256;      // 0 standard, 1 lossless smaller, 2 palette (lossy)
        public bool PngDither = true;
        public int UnityCompression = 1;              // TextureImporter: 0 none, 1 normal, 2 high quality, 3 low quality
        public bool Crunch = false;
        public int CrunchQuality = 50;
        public int OutlineMode = 0, OutlineVerts = 8;   // 0 Unity default, 1 convex outline written into the .meta
        public bool OutlinePhysics = true;
        // physics shape (Unity PolygonCollider2D): 0 Unity default, 1 same as the convex sprite outline, 2 tight outline
        public int PhysMode = 1, PhysAlpha = 32, PhysMinArea = 16;
        public double PhysTol = 1.5;
        public bool PhysHoles = true;
        public bool ChromaKey = false;
        public int KeyColor = 0xFF00FF, KeyTolerance = 24, KeySpill = 15;   // tolerance / spill in %
        public bool AnimLoop = true;
        // target engine (top bar): decides which data files Publish writes and which options the Output tab shows
        public int Engine = 0;                        // see Exporter.EngineNames
        public bool GodotFrames = true, GodotAtlas = false;
        public bool PhaserAnims = true, PixiAnims = true;
        public bool GmStrips = true, GmSheet = false;
        public bool DataClips = true;
        // texture file (Output tab)
        public int TexFormat = 0;                     // Tex.FormatNames
        public int PixelFormat = 0;                   // Tex.PixelNames
        public int AlphaMode = 2;                     // Tex.AlphaNames: 2 = reduce border artifacts (alpha bleeding)
        public bool PixDither = true, WebpLossless = true;
        public int JpgQuality = 90, DdsMode = 0;                 // Generic: clips file with fps, loop, frame times and events

        public Settings Clone() { return (Settings)MemberwiseClone(); }

        public Dictionary<string, object> ToDict()
        {
            Dictionary<string, object> d = new Dictionary<string, object>();
            foreach (FieldInfo f in typeof(Settings).GetFields()) d[f.Name] = f.GetValue(this);
            return d;
        }
        public void FromDict(Dictionary<string, object> d)
        {
            foreach (FieldInfo f in typeof(Settings).GetFields())
            {
                object v;
                if (!d.TryGetValue(f.Name, out v) || v == null) continue;
                try { f.SetValue(this, Convert.ChangeType(v, f.FieldType, CultureInfo.InvariantCulture)); } catch { }
            }
        }
    }

    public class SpriteItem : INotifyPropertyChanged
    {
        public event PropertyChangedEventHandler PropertyChanged;
        public string Path, Root, NormalPath;
        string name = "", info = "";
        object thumb;
        public string Name { get { return name; } set { if (name != value) { name = value; Raise("Name"); } } }
        public string Info { get { return info; } set { if (info != value) { info = value; Raise("Info"); } } }
        public object Thumb { get { return thumb; } set { thumb = value; Raise("Thumb"); } }
        string clip = "", clipInfo = "", shortName = "", sizeText = "";
        bool clipLoop, hasEvent;
        public string Clip { get { return clip; } set { if (clip != value) { clip = value; Raise("Clip"); } } }
        public string ClipInfo { get { return clipInfo; } set { if (clipInfo != value) { clipInfo = value; Raise("ClipInfo"); } } }
        public bool ClipLoop { get { return clipLoop; } set { if (clipLoop != value) { clipLoop = value; Raise("ClipLoop"); Raise("ClipLoopVis"); } } }
        public System.Windows.Visibility ClipLoopVis { get { return clipLoop ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed; } }
        public string Short { get { return shortName; } set { if (shortName != value) { shortName = value; Raise("Short"); } } }
        public string SizeText { get { return sizeText; } set { if (sizeText != value) { sizeText = value; Raise("SizeText"); } } }
        public bool HasEvent { get { return hasEvent; } set { if (hasEvent != value) { hasEvent = value; Raise("HasEvent"); Raise("EventVis"); } } }
        public System.Windows.Visibility EventVis { get { return hasEvent ? System.Windows.Visibility.Visible : System.Windows.Visibility.Collapsed; } }
        void Raise(string p) { PropertyChangedEventHandler h = PropertyChanged; if (h != null) h(this, new PropertyChangedEventArgs(p)); }

        // per-sprite overrides (saved in the project)
        public int PivotMode = -1;            // -1 sheet default, 0..8 preset, 9 custom
        public double PivX = 0.5, PivY = 0.5;
        public int BL, BB, BR, BT;            // 9-slice borders in source pixels
        public int TargetW, TargetH;          // per-sprite output size, 0 = use the sheet Scale
        public int Filter = -1;               // per-sprite resize filter, -1 = sheet default
        public int Hold = 1;                  // animation: how many frame ticks this frame stays
        public List<FrameEvent> Events = new List<FrameEvent>();   // Unity Animation Events fired when this frame starts
        public bool HasBorder { get { return BL > 0 || BB > 0 || BR > 0 || BT > 0; } }

        // loaded / prepared data (worker thread)
        public byte[] Raw, NRaw, Px, NPx;
        public int RawW, RawH, W, H, TX, TY, TW, TH;
        public DateTime Stamp, NStamp;
        public string PrepKey, Error;
        public ulong Hash;
        public bool ThumbDirty;

        // packing result
        public int PW, PH, Page, X, Y;
        public bool Placed, Rot;
        public List<double[]> Physics;        // collider paths (x,y pairs) in trimmed-rect pixels, y down
        public double[] Outline;              // convex outline (x,y pairs) in trimmed-rect pixels, y down
        public int SW { get { return Rot ? TH : TW; } }   // size on the sheet
        public int SH { get { return Rot ? TW : TH; } }
        public SpriteItem AliasOf, CopyOf;
        // resolved from the sprite's folder before each pack (Folders tab)
        public string FolderName, SheetKey = "";
        public bool FSkip; public int FPivot = -1, FFilter = -1, FW, FH; public double FScale; public bool FKeep = true;

        /// <summary>A copy sharing the pixels, used for the reversed half of a baked ping-pong sequence.</summary>
        public SpriteItem CloneAs(string newName)
        {
            SpriteItem c = (SpriteItem)MemberwiseClone();
            c.PropertyChanged = null; c.name = newName; c.CopyOf = this; c.AliasOf = null;
            return c;
        }
    }

    /// <summary>One Unity Animation Event. Type: 0 none, 1 int, 2 float, 3 string.</summary>
    public class FrameEvent
    {
        public string Name = "", Value = "";
        public int Type = 0;
        public bool Require = true;
        public FrameEvent Clone() { return (FrameEvent)MemberwiseClone(); }
    }

    /// <summary>Per-folder options (Folders tab). Sheet: 0 follow the Sheets setting, 1 own sheet, 2 shared sheet.</summary>
    public class FolderCfg
    {
        public bool Include = true;
        public int Sheet = 0, Pivot = -1, Filter = -1;
        public double Scale = 0;   // 0 = project scale
        public int W = 0, H = 0;   // 0 = no limit; with Keep: fit inside W×H, without: exact size
        public bool Keep = true;
    }

    public class ClipCfg { public bool Loop = true; public int Fps = 0; }

    public class Project
    {
        public Dictionary<string, ClipCfg> Clips = new Dictionary<string, ClipCfg>(StringComparer.OrdinalIgnoreCase);
        public Dictionary<string, FolderCfg> FolderCfgs = new Dictionary<string, FolderCfg>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Copies each folder's options onto its sprites (folder name, own sheet, skip, pivot, scale, size, filter).</summary>
        public void ResolveFolders()
        {
            Dictionary<string, string> roots = Exporter.RootNames(Sprites);
            foreach (SpriteItem it in Sprites)
            {
                string key = Exporter.FolderKey(it, roots);
                it.FolderName = key;
                if (key == null) { it.FSkip = false; it.FPivot = -1; it.FFilter = -1; it.FScale = 0; it.FW = it.FH = 0; it.SheetKey = S.SheetPerFolder && !S.AllOneSheet ? "Sprites" : ""; continue; }
                FolderCfg c; FolderCfgs.TryGetValue(key, out c); if (c == null) c = new FolderCfg();
                it.FSkip = !c.Include; it.FPivot = c.Pivot; it.FFilter = c.Filter; it.FScale = c.Scale > 0 ? c.Scale / 100.0 : 0;
                it.FW = c.W; it.FH = c.H; it.FKeep = c.Keep;
                bool own = !S.AllOneSheet && (c.Sheet == 1 || (c.Sheet == 0 && S.SheetPerFolder));
                it.SheetKey = own ? key : "";
            }
        }

        public FolderCfg Folder(string key)
        {
            FolderCfg c;
            if (!FolderCfgs.TryGetValue(key, out c)) { c = new FolderCfg(); FolderCfgs[key] = c; }
            return c;
        }
        public ClipCfg Clip(string key)
        {
            ClipCfg c;
            if (!Clips.TryGetValue(key, out c)) { c = new ClipCfg(); c.Loop = S.AnimLoop; Clips[key] = c; }
            return c;
        }
        public Settings S = new Settings();
        public List<string> Folders = new List<string>(), Files = new List<string>();
        public HashSet<string> Excluded = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        /// <summary>Sprite paths in the order set by hand (Order = Manual). Sprites not listed follow, folder then name.</summary>
        public List<string> ManualOrder = new List<string>();
        public ObservableCollection<SpriteItem> Sprites = new ObservableCollection<SpriteItem>();
        public string FilePath;
        Dictionary<string, Dictionary<string, object>> pending = new Dictionary<string, Dictionary<string, object>>(StringComparer.OrdinalIgnoreCase);

        static readonly HashSet<string> Exts = new HashSet<string>(StringComparer.OrdinalIgnoreCase) { ".png", ".jpg", ".jpeg", ".bmp", ".gif", ".tif", ".tiff", ".tga" };
        public static bool IsImage(string path) { return Exts.Contains(System.IO.Path.GetExtension(path)); }

        /// <summary>Syncs the sprite list with the source folders/files. Returns true if anything changed.</summary>
        public bool Rescan()
        {
            Dictionary<string, string> found = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            foreach (string dir in Folders)
            {
                if (!Directory.Exists(dir)) continue;
                try
                {
                    foreach (string f in Directory.EnumerateFiles(dir, "*", SearchOption.AllDirectories))
                        if (IsImage(f) && !found.ContainsKey(f)) found[f] = dir;
                }
                catch { }
            }
            foreach (string f in Files) if (File.Exists(f) && !found.ContainsKey(f)) found[f] = null;
            foreach (string x in Excluded) found.Remove(x);
            if (!string.IsNullOrEmpty(S.OutputDir))
            {
                // skip only the sheets AnimSheet publishes (Sheet.png, Sheet_0.png, Sheet_n.png …), never the user's own images
                try
                {
                    string od = System.IO.Path.GetFullPath(S.OutputDir).TrimEnd('\\');
                    System.Text.RegularExpressions.Regex own = new System.Text.RegularExpressions.Regex(
                        "^" + System.Text.RegularExpressions.Regex.Escape(S.SheetName) + @"(_\d+)?(" + System.Text.RegularExpressions.Regex.Escape(S.NormalSuffix ?? "") + @")?\.png$",
                        System.Text.RegularExpressions.RegexOptions.IgnoreCase);
                    List<string> drop = new List<string>();
                    foreach (string f in found.Keys)
                        if (string.Equals(System.IO.Path.GetDirectoryName(f).TrimEnd('\\'), od, StringComparison.OrdinalIgnoreCase) && own.IsMatch(System.IO.Path.GetFileName(f))) drop.Add(f);
                    foreach (string f in drop) found.Remove(f);
                }
                catch { }
            }
            List<string> paths = new List<string>(found.Keys);
            SortPaths(paths);

            // normal-map companions: "name_n.png" next to "name.png"
            Dictionary<string, string> normalOf = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            if (S.PackNormals && !string.IsNullOrEmpty(S.NormalSuffix))
            {
                HashSet<string> stems = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
                foreach (string p in paths) stems.Add(Stem(p));
                foreach (string p in paths)
                {
                    string st = Stem(p);
                    if (!st.EndsWith(S.NormalSuffix, StringComparison.OrdinalIgnoreCase)) continue;
                    string b = st.Substring(0, st.Length - S.NormalSuffix.Length);
                    if (b.Length > 0 && stems.Contains(b)) normalOf[b] = p;
                }
                foreach (string n in normalOf.Values) paths.Remove(n);
            }

            Dictionary<string, SpriteItem> old = new Dictionary<string, SpriteItem>(StringComparer.OrdinalIgnoreCase);
            foreach (SpriteItem s in Sprites) old[s.Path] = s;
            bool changed = paths.Count != Sprites.Count;
            List<SpriteItem> list = new List<SpriteItem>();
            HashSet<string> used = new HashSet<string>(StringComparer.Ordinal);
            for (int i = 0; i < paths.Count; i++)
            {
                string p = paths[i];
                SpriteItem s;
                if (!old.TryGetValue(p, out s))
                {
                    s = new SpriteItem(); s.Path = p; changed = true;
                    Dictionary<string, object> o;
                    if (pending.TryGetValue(p, out o)) ApplyOverride(s, o);
                }
                else if (!changed && Sprites[i] != s) changed = true;
                s.Root = found[p];
                string nm = System.IO.Path.GetFileNameWithoutExtension(p);
                if (S.PrependFolder && s.Root != null)
                {
                    string rel = System.IO.Path.GetDirectoryName(p).Substring(s.Root.TrimEnd('\\', '/').Length).Trim('\\', '/');
                    if (rel.Length > 0) nm = rel.Replace('\\', '_').Replace('/', '_') + "_" + nm;
                }
                string baseName = nm; int k = 2;
                while (!used.Add(nm)) nm = baseName + "_" + (k++);
                if (s.Name != nm) { s.Name = nm; changed = true; }
                string np; normalOf.TryGetValue(Stem(p), out np);
                if (s.NormalPath != np) { s.NormalPath = np; s.NRaw = null; changed = true; }
                if (s.Raw != null)
                {
                    try { if (File.GetLastWriteTimeUtc(p) != s.Stamp) changed = true; } catch { }
                    try { if (np != null && s.NRaw != null && File.GetLastWriteTimeUtc(np) != s.NStamp) changed = true; } catch { }
                }
                list.Add(s);
            }
            if (paths.Count != Sprites.Count || changed)
            {
                bool same = list.Count == Sprites.Count;
                for (int i = 0; same && i < list.Count; i++) same = list[i] == Sprites[i];
                if (!same) { Sprites.Clear(); foreach (SpriteItem s in list) Sprites.Add(s); }
            }
            return changed;
        }

        void SortPaths(List<string> paths)
        {
            if (S.Order == 2 || S.Order == 3)
            {
                Dictionary<string, DateTime> t = new Dictionary<string, DateTime>(StringComparer.OrdinalIgnoreCase);
                foreach (string p in paths) { try { t[p] = S.Order == 2 ? File.GetLastWriteTimeUtc(p) : File.GetCreationTimeUtc(p); } catch { t[p] = DateTime.MinValue; } }
                paths.Sort(delegate(string a, string b) { int c = t[a].CompareTo(t[b]); return c != 0 ? c : Natural(a, b); });
            }
            else if (S.Order == 1) paths.Sort(delegate(string a, string b) { return Natural(b, a); });
            else if (S.Order == 5)
            {   // manual: hand-set order first, then new sprites folder by folder
                Dictionary<string, int> at = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
                for (int i = 0; i < ManualOrder.Count; i++) if (!at.ContainsKey(ManualOrder[i])) at[ManualOrder[i]] = i;
                List<string> known = paths.FindAll(delegate(string x) { return at.ContainsKey(x); }), rest = paths.FindAll(delegate(string x) { return !at.ContainsKey(x); });
                known.Sort(delegate(string a, string b) { return at[a].CompareTo(at[b]); });
                rest.Sort(delegate(string a, string b)
                {
                    int c = Natural(System.IO.Path.GetDirectoryName(a), System.IO.Path.GetDirectoryName(b));
                    return c != 0 ? c : Natural(System.IO.Path.GetFileName(a), System.IO.Path.GetFileName(b));
                });
                paths.Clear(); paths.AddRange(known); paths.AddRange(rest);
            }
            else if (S.Order == 4)
                paths.Sort(delegate(string a, string b)
                {
                    int c = Natural(System.IO.Path.GetDirectoryName(a), System.IO.Path.GetDirectoryName(b));   // folder by folder (A → Z)
                    return c != 0 ? c : Natural(System.IO.Path.GetFileName(a), System.IO.Path.GetFileName(b));  // then by name inside it
                });
            else paths.Sort(Natural);
        }

        /// <summary>Name order that treats digit runs as numbers: frame_2 before frame_10.</summary>
        public static int Natural(string a, string b)
        {
            int i = 0, j = 0;
            while (i < a.Length && j < b.Length)
            {
                if (char.IsDigit(a[i]) && char.IsDigit(b[j]))
                {
                    int si = i, sj = j;
                    while (i < a.Length && char.IsDigit(a[i])) i++;
                    while (j < b.Length && char.IsDigit(b[j])) j++;
                    string na = a.Substring(si, i - si).TrimStart('0'), nb = b.Substring(sj, j - sj).TrimStart('0');
                    int c = na.Length.CompareTo(nb.Length);
                    if (c == 0) c = string.CompareOrdinal(na, nb);
                    if (c != 0) return c;
                }
                else
                {
                    int c = char.ToLowerInvariant(a[i]).CompareTo(char.ToLowerInvariant(b[j]));
                    if (c != 0) return c;
                    i++; j++;
                }
            }
            return (a.Length - i).CompareTo(b.Length - j);
        }

        static string Stem(string p) { return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(p), System.IO.Path.GetFileNameWithoutExtension(p)); }

        static void ApplyOverride(SpriteItem s, Dictionary<string, object> o)
        {
            try
            {
                s.PivotMode = Convert.ToInt32(o["pm"]);
                s.PivX = Convert.ToDouble(o["px"], CultureInfo.InvariantCulture);
                s.PivY = Convert.ToDouble(o["py"], CultureInfo.InvariantCulture);
                s.BL = Convert.ToInt32(o["bl"]); s.BB = Convert.ToInt32(o["bb"]); s.BR = Convert.ToInt32(o["br"]); s.BT = Convert.ToInt32(o["bt"]);
                if (o.ContainsKey("tw")) { s.TargetW = Convert.ToInt32(o["tw"]); s.TargetH = Convert.ToInt32(o["th"]); }
                if (o.ContainsKey("rf")) s.Filter = Convert.ToInt32(o["rf"]);
                if (o.ContainsKey("hd")) s.Hold = Math.Max(1, Convert.ToInt32(o["hd"]));
                if (o.ContainsKey("evs") && o["evs"] is System.Collections.IEnumerable)
                    foreach (object e in (System.Collections.IEnumerable)o["evs"])
                    {
                        Dictionary<string, object> d = e as Dictionary<string, object>;
                        if (d == null) continue;
                        FrameEvent fe = new FrameEvent();
                        try { fe.Name = Convert.ToString(d["n"]); fe.Value = Convert.ToString(d["v"]); fe.Type = Convert.ToInt32(d["t"]); fe.Require = Convert.ToBoolean(d["r"]); } catch { }
                        if (fe.Name.Length > 0) s.Events.Add(fe);
                    }
                else if (o.ContainsKey("ev") && Convert.ToString(o["ev"]).Length > 0)
                {   // older projects: one event, type guessed from the value
                    FrameEvent fe = new FrameEvent(); fe.Name = Convert.ToString(o["ev"]); fe.Value = o.ContainsKey("evv") ? Convert.ToString(o["evv"]) : "";
                    int iv; double dv;
                    fe.Type = fe.Value.Length == 0 ? 0 : int.TryParse(fe.Value, out iv) ? 1 : double.TryParse(fe.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out dv) ? 2 : 3;
                    s.Events.Add(fe);
                }
            }
            catch { }
        }

        public void Save(string path)
        {
            Dictionary<string, object> root = new Dictionary<string, object>();
            root["app"] = "AnimSheet"; root["version"] = 1;
            root["settings"] = S.ToDict();
            root["folders"] = Folders; root["files"] = Files; root["excluded"] = new List<string>(Excluded); root["manual_order"] = ManualOrder;
            Dictionary<string, object> ov = new Dictionary<string, object>();
            foreach (SpriteItem s in Sprites)
            {
                if (s.PivotMode < 0 && !s.HasBorder && s.TargetW <= 0 && s.Filter < 0 && s.Hold <= 1 && s.Events.Count == 0) continue;
                Dictionary<string, object> o = new Dictionary<string, object>();
                o["pm"] = s.PivotMode; o["px"] = s.PivX; o["py"] = s.PivY;
                o["bl"] = s.BL; o["bb"] = s.BB; o["br"] = s.BR; o["bt"] = s.BT; o["tw"] = s.TargetW; o["th"] = s.TargetH; o["rf"] = s.Filter; o["hd"] = s.Hold; List<object> evs = new List<object>();
                foreach (FrameEvent fe in s.Events) { Dictionary<string, object> d = new Dictionary<string, object>(); d["n"] = fe.Name; d["v"] = fe.Value; d["t"] = fe.Type; d["r"] = fe.Require; evs.Add(d); }
                o["evs"] = evs;
                ov[s.Path] = o;
            }
            root["sprites"] = ov;
            Dictionary<string, object> cl = new Dictionary<string, object>();
            foreach (KeyValuePair<string, ClipCfg> kv in Clips) { Dictionary<string, object> o = new Dictionary<string, object>(); o["loop"] = kv.Value.Loop; o["fps"] = kv.Value.Fps; cl[kv.Key] = o; }
            root["clips"] = cl;
            Dictionary<string, object> fo = new Dictionary<string, object>();
            foreach (KeyValuePair<string, FolderCfg> kv in FolderCfgs)
            {
                Dictionary<string, object> o = new Dictionary<string, object>();
                o["inc"] = kv.Value.Include; o["sheet"] = kv.Value.Sheet; o["piv"] = kv.Value.Pivot; o["flt"] = kv.Value.Filter; o["scale"] = kv.Value.Scale;
                o["w"] = kv.Value.W; o["h"] = kv.Value.H; o["keep"] = kv.Value.Keep;
                fo[kv.Key] = o;
            }
            root["folders_cfg"] = fo;
            JavaScriptSerializer js = new JavaScriptSerializer(); js.MaxJsonLength = int.MaxValue;
            File.WriteAllText(path, js.Serialize(root));
            FilePath = path;
        }

        public static Project Load(string path)
        {
            JavaScriptSerializer js = new JavaScriptSerializer(); js.MaxJsonLength = int.MaxValue;
            Dictionary<string, object> root = js.Deserialize<Dictionary<string, object>>(File.ReadAllText(path));
            Project p = new Project(); p.FilePath = path;
            object v;
            if (root.TryGetValue("settings", out v) && v is Dictionary<string, object>) p.S.FromDict((Dictionary<string, object>)v);
            if (root.TryGetValue("folders", out v)) foreach (object o in (System.Collections.IEnumerable)v) p.Folders.Add(Convert.ToString(o));
            if (root.TryGetValue("files", out v)) foreach (object o in (System.Collections.IEnumerable)v) p.Files.Add(Convert.ToString(o));
            if (root.TryGetValue("excluded", out v)) foreach (object o in (System.Collections.IEnumerable)v) p.Excluded.Add(Convert.ToString(o));
            if (root.TryGetValue("manual_order", out v) && v is System.Collections.IEnumerable) foreach (object o in (System.Collections.IEnumerable)v) p.ManualOrder.Add(Convert.ToString(o));
            if (root.TryGetValue("sprites", out v) && v is Dictionary<string, object>)
                foreach (KeyValuePair<string, object> kv in (Dictionary<string, object>)v)
                    if (kv.Value is Dictionary<string, object>) p.pending[kv.Key] = (Dictionary<string, object>)kv.Value;
            if (root.TryGetValue("folders_cfg", out v) && v is Dictionary<string, object>)
                foreach (KeyValuePair<string, object> kv in (Dictionary<string, object>)v)
                {
                    Dictionary<string, object> o = kv.Value as Dictionary<string, object>;
                    if (o == null) continue;
                    FolderCfg c = new FolderCfg();
                    try
                    {
                        c.Include = Convert.ToBoolean(o["inc"]); c.Sheet = Convert.ToInt32(o["sheet"]); c.Pivot = Convert.ToInt32(o["piv"]);
                        c.Filter = Convert.ToInt32(o["flt"]); c.Scale = Convert.ToDouble(o["scale"], CultureInfo.InvariantCulture);
                        if (o.ContainsKey("w")) { c.W = Convert.ToInt32(o["w"]); c.H = Convert.ToInt32(o["h"]); c.Keep = Convert.ToBoolean(o["keep"]); }
                    }
                    catch { }
                    p.FolderCfgs[kv.Key] = c;
                }
            if (root.TryGetValue("clips", out v) && v is Dictionary<string, object>)
                foreach (KeyValuePair<string, object> kv in (Dictionary<string, object>)v)
                {
                    Dictionary<string, object> o = kv.Value as Dictionary<string, object>;
                    if (o == null) continue;
                    ClipCfg c = new ClipCfg();
                    try { c.Loop = Convert.ToBoolean(o["loop"]); c.Fps = Convert.ToInt32(o["fps"]); } catch { }
                    p.Clips[kv.Key] = c;
                }
            return p;
        }
    }
}
