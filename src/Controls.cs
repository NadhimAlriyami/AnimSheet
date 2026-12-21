// AnimSheet - Designed by Nadhim Al.riyami
// Small UI helpers shared by the windows.
using System;
using System.Globalization;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace AnimSheet
{
    class NumBox : TextBox
    {
        static readonly CultureInfo Inv = CultureInfo.InvariantCulture;
        public double Min, Max, Step; public bool IsInt; public Action<double> Commit;
        double val;

        public NumBox(double v, double min, double max, bool isInt, Action<double> commit)
        {
            Min = min; Max = max; IsInt = isInt; Commit = commit; Step = isInt ? 1 : 0.05;
            Style = (Style)Application.Current.FindResource("NumBox");
            Value = v;
            LostKeyboardFocus += delegate { Apply(); };
            KeyDown += delegate(object s, KeyEventArgs e)
            {
                if (e.Key == Key.Enter) { Apply(); SelectAll(); }
                else if (e.Key == Key.Up || e.Key == Key.Down) { Apply(); Set(val + (e.Key == Key.Up ? Step : -Step)); SelectAll(); e.Handled = true; }
            };
            GotKeyboardFocus += delegate { SelectAll(); };
        }

        public override void OnApplyTemplate()
        {
            base.OnApplyTemplate();
            System.Windows.Controls.Primitives.RepeatButton up = GetTemplateChild("up") as System.Windows.Controls.Primitives.RepeatButton,
                down = GetTemplateChild("down") as System.Windows.Controls.Primitives.RepeatButton;
            if (up != null) up.Click += delegate { Apply(); Set(val + Step); };
            if (down != null) down.Click += delegate { Apply(); Set(val - Step); };
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (!IsKeyboardFocusWithin) { base.OnMouseWheel(e); return; }
            Apply(); Set(val + (e.Delta > 0 ? Step : -Step)); SelectAll(); e.Handled = true;
        }

        public double Value { get { return val; } set { val = value; Text = IsInt ? ((long)Math.Round(value)).ToString(Inv) : value.ToString("0.####", Inv); } }

        void Set(double d)
        {
            d = Math.Max(Min, Math.Min(Max, d));
            if (IsInt) d = Math.Round(d);
            bool ch = d != val;
            Value = d;
            if (ch && Commit != null) Commit(d);
        }

        void Apply()
        {
            double d;
            if (double.TryParse(Text.Trim().Replace(',', '.'), NumberStyles.Float, Inv, out d)) Set(d); else Value = val;
        }
    }

    static class U
    {
        public static readonly FontFamily Icons = new FontFamily("Segoe Fluent Icons, Segoe MDL2 Assets");

        // engine icons: one tile design for every engine / format — rounded square, two-tone gradient, white monogram
        static readonly string[] EngMono = { "U", "G4", "Ph", "Px", "GM", "{ }", "co", "gdx", "Sp", "", "[ ]", "</>",
            "UE", "S2D", "CC", "c2", "MG", "HF", "OFL", "St", "mJS", "LA", "PC", "LÖ", "css", "@2x", "UI", "CE", "XAML", "AGK", "MB" };
        static readonly int[,] EngCol = { { 0x5D6B7A, 0x3A4552 }, { 0x4F9AD0, 0x2F6E9E }, { 0x9B5BD6, 0x6A35A8 }, { 0xEC4F8C, 0xB72A63 }, { 0x3FB07A, 0x23804F },
            { 0x23B5B0, 0x137F7B }, { 0xF0923A, 0xC0661C }, { 0xE0524A, 0xA8302A }, { 0xF2B43A, 0xC5851A }, { 0x7C8794, 0x545E69 }, { 0x23B5B0, 0x137F7B }, { 0x6E7FA8, 0x4A5A80 },
            { 0x4B5563, 0x1F2937 }, { 0xF5A524, 0xC27A0E }, { 0x5A9CE0, 0x2F6CB0 }, { 0x7DA8D8, 0x4F7AAA }, { 0xE7553C, 0xB33620 }, { 0x2F6FD6, 0x1C4AA0 }, { 0xD9A03A, 0xA6741E },
            { 0x8A6BD8, 0x5D43A8 }, { 0x45B5D8, 0x2585A8 }, { 0x3A7FE0, 0x2255B0 }, { 0xE85F3A, 0xB53E1E }, { 0xE0559A, 0xAC3070 }, { 0x2D9CDB, 0x1B6FA3 }, { 0x2D9CDB, 0x1B6FA3 },
            { 0x5B8DEF, 0x3360C0 }, { 0x6BAF3A, 0x467F1F }, { 0x3F7FD0, 0x2756A0 }, { 0xD0463A, 0x9E2A20 }, { 0x4264FB, 0x2A44C8 } };

        /// <summary>Logo files: put PNGs named like these in the Icons folder next to AnimSheet.exe and the list uses them (same rounded tile).</summary>
        public static readonly string[] EngineIconFiles = { "unity", "godot", "phaser", "pixijs", "gamemaker", "json-hash", "cocos2d", "libgdx", "spine", "sheet", "json-array", "xml",
            "unreal", "solar2d", "cocos-creator", "cocos2d-old", "monogame", "haxeflixel", "openfl", "starling", "melonjs", "layaair", "playcanvas", "love", "css", "css-retina", "uikit", "cegui", "noesisgui", "appgamekit", "mapbox" };
        static readonly System.Collections.Generic.Dictionary<int, ImageSource> logoCache = new System.Collections.Generic.Dictionary<int, ImageSource>();
        public static string IconDir { get { return System.IO.Path.Combine(System.IO.Path.GetDirectoryName(System.Reflection.Assembly.GetExecutingAssembly().Location), "Icons"); } }

        static ImageSource Logo(int id)
        {
            ImageSource src;
            if (logoCache.TryGetValue(id, out src)) return src;
            src = null;
            try
            {
                string f = System.IO.Path.Combine(IconDir, EngineIconFiles[id] + ".png");
                if (System.IO.File.Exists(f))
                {
                    System.Windows.Media.Imaging.BitmapImage b = new System.Windows.Media.Imaging.BitmapImage();
                    b.BeginInit(); b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad; b.UriSource = new Uri(f); b.DecodePixelWidth = 96; b.EndInit(); b.Freeze();
                    src = b;
                }
            }
            catch { }
            logoCache[id] = src; return src;
        }

        public static FrameworkElement EngineIcon(int id, double size)
        {
            if (id < 0 || id >= EngMono.Length) id = 0;
            ImageSource logo = Logo(id);
            if (logo != null)
            {   // logo in the same rounded tile as the drawn icons
                Border lb = new Border(); lb.Width = lb.Height = size; lb.CornerRadius = new CornerRadius(size * 0.24);
                lb.Background = new ImageBrush(logo) { Stretch = Stretch.UniformToFill };
                lb.BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)); lb.BorderThickness = new Thickness(1);
                RenderOptions.SetBitmapScalingMode(lb, BitmapScalingMode.HighQuality);
                return lb;
            }
            Func<int, Color> c = delegate(int v) { return Color.FromRgb((byte)(v >> 16), (byte)(v >> 8), (byte)v); };
            Border b = new Border(); b.Width = b.Height = size; b.CornerRadius = new CornerRadius(size * 0.24);
            b.Background = new LinearGradientBrush(c(EngCol[id, 0]), c(EngCol[id, 1]), 45);
            b.BorderBrush = new SolidColorBrush(Color.FromArgb(70, 255, 255, 255)); b.BorderThickness = new Thickness(1);
            b.SnapsToDevicePixels = true;
            if (id == 9)
            {   // sheet only: a 2×2 frame grid
                System.Windows.Controls.Primitives.UniformGrid g = new System.Windows.Controls.Primitives.UniformGrid(); g.Rows = g.Columns = 2; g.Margin = new Thickness(size * 0.22);
                for (int i = 0; i < 4; i++) { Border cell = new Border(); cell.Margin = new Thickness(size * 0.04); cell.CornerRadius = new CornerRadius(size * 0.05); cell.Background = Brushes.White; cell.Opacity = 0.92; g.Children.Add(cell); }
                b.Child = g; return b;
            }
            TextBlock t = new TextBlock(); t.Text = EngMono[id]; t.Foreground = Brushes.White; t.FontWeight = FontWeights.Bold;
            t.FontFamily = new FontFamily("Segoe UI"); t.FontSize = size * (EngMono[id].Length >= 4 ? 0.29 : EngMono[id].Length == 3 ? 0.36 : EngMono[id].Length == 2 ? 0.44 : 0.56);
            t.HorizontalAlignment = HorizontalAlignment.Center; t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(0, 0, 0, size * 0.04);
            b.Child = t; return b;
        }

        /// <summary>Icon + name, for buttons and menu rows.</summary>
        public static StackPanel EngineLabel(int id, double size, string text)
        {
            StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal;
            sp.Children.Add(EngineIcon(id, size));
            TextBlock t = new TextBlock(); t.Text = text ?? Exporter.EngineName(id); t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(8, 0, 0, 0);
            sp.Children.Add(t); return sp;
        }

        public static TextBlock Glyph(string g, double size)
        {
            TextBlock t = new TextBlock(); t.Text = g; t.FontFamily = Icons; t.FontSize = size;
            t.VerticalAlignment = VerticalAlignment.Center;
            return t;
        }

        public static Button Tool(string glyph, string text, string tip, Action click)
        {
            Button b = new Button();
            b.Style = (Style)Application.Current.FindResource("Tool");
            StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal;
            sp.Children.Add(Glyph(glyph, 15));
            if (text != null) { TextBlock t = new TextBlock(); t.Text = text; t.Margin = new Thickness(7, 0, 2, 0); t.VerticalAlignment = VerticalAlignment.Center; sp.Children.Add(t); }
            b.Content = sp; b.ToolTip = tip; b.Padding = new Thickness(9, 6, 9, 6);
            if (click != null) b.Click += delegate { click(); };
            return b;
        }

        public static TextBlock Header(string text)
        {
            TextBlock t = new TextBlock(); t.Text = text.ToUpperInvariant(); t.FontSize = 11; t.FontWeight = FontWeights.SemiBold;
            t.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            t.Margin = new Thickness(0, 16, 0, 6);
            return t;
        }

        // small option icons, picked from the option's label (one icon family: Segoe Fluent / MDL2)
        static readonly string[,] OptIcons = {
            { "engine", "\uE7FC" }, { "profile", "\uE734" }, { "pivot", "\uE707" }, { "folder", "\uE8B7" }, { "sheet name", "\uE8AC" }, { "auto-publish", "\uE895" },
            { "loop", "\uE8EE" }, { ".meta", "\uE8A5" }, { "controller", "\uE7FC" }, { "animation", "\uE768" }, { "clips", "\uE768" }, { "spriteframes", "\uE768" }, { "strip", "\uE80A" },
            { "atlastexture", "\uE91B" }, { "packed sheet", "\uE80A" }, { "json", "\uE943" }, { "xml", "\uE943" }, { "filter", "\uE71C" }, { "pixels per unit", "\uE740" },
            { "mesh", "\uE80A" }, { "outline", "\uE8B3" }, { "vertices", "\uE8B3" }, { "physics", "\uE8B3" }, { "crunch", "\uE73F" }, { "compression", "\uE73F" },
            { "colours", "\uE790" }, { "dither", "\uE790" }, { "fps", "\uE916" }, { "loop", "\uE8EE" }, { "ping-pong", "\uE895" }, { "rotation", "\uE7AD" },
            { "square", "\uE740" }, { "max size", "\uE740" }, { "size", "\uE740" }, { "scale", "\uE740" }, { "resize", "\uE740" }, { "layout", "\uE80A" },
            { "columns", "\uE80A" }, { "order", "\uE8CB" }, { "algorithm", "\uE713" }, { "padding", "\uE73F" }, { "extrude", "\uE73F" }, { "border", "\uE73F" },
            { "margin", "\uE73F" }, { "trim", "\uE7A8" }, { "alpha", "\uE790" }, { "premultiply", "\uE790" }, { "bleed", "\uE790" }, { "chroma", "\uE790" },
            { "tolerance", "\uE9E9" }, { "spill", "\uE9E9" }, { "identical", "\uE8C8" }, { "prefix", "\uE8EC" }, { "suffix", "\uE8EC" }, { "normal", "\uE706" },
            { "sheets", "\uE8F1" }, { "custom x", "\uE707" }, { "default", "\uE713" } };

        static string OptGlyph(string label)
        {
            string l = (label ?? "").ToLowerInvariant();
            for (int i = 0; i < OptIcons.GetLength(0); i++) if (l.Contains(OptIcons[i, 0])) return OptIcons[i, 1];
            return null;
        }

        /// <summary>Label with its small icon in front (a blank slot keeps rows aligned when no icon fits).</summary>
        static StackPanel IconText(string text, bool dim)
        {
            StackPanel sp = new StackPanel(); sp.Orientation = Orientation.Horizontal;
            string g = OptGlyph(text);
            TextBlock ic = Glyph(g ?? "", 12); ic.Width = 16; ic.Margin = new Thickness(0, 1, 6, 0); ic.VerticalAlignment = VerticalAlignment.Center; ic.Opacity = 0.75;
            ic.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            sp.Children.Add(ic);
            TextBlock t = new TextBlock(); t.Text = text; t.VerticalAlignment = VerticalAlignment.Center; t.TextTrimming = TextTrimming.CharacterEllipsis;
            if (dim) t.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            sp.Children.Add(t);
            return sp;
        }

        public static Grid Row(string label, UIElement ctl, string tip)
        {
            Grid g = new Grid(); g.Margin = new Thickness(0, 4, 0, 4);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(128) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.Children.Add(IconText(label, true));
            Grid.SetColumn(ctl, 1); g.Children.Add(ctl);
            if (tip != null) g.ToolTip = tip;
            return g;
        }

        /// <summary>Label · slider · value, committing on change (packing is debounced elsewhere).</summary>
        public static Grid SliderRow(string label, double val, double min, double max, string suffix, Action<double> set, string tip)
        {
            Grid g = new Grid(); g.Margin = new Thickness(0, 4, 0, 4);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(128) });
            g.ColumnDefinitions.Add(new ColumnDefinition());
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(44) });
            StackPanel t = IconText(label, true);
            Slider s = new Slider(); s.Minimum = min; s.Maximum = max; s.Value = val; s.IsSnapToTickEnabled = true; s.TickFrequency = 1; s.SmallChange = 1; s.LargeChange = Math.Max(1, (max - min) / 10);
            s.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(s, 1);
            TextBlock v = new TextBlock(); v.Text = val + suffix; v.HorizontalAlignment = HorizontalAlignment.Right; v.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(v, 2);
            s.ValueChanged += delegate { v.Text = s.Value + suffix; set(s.Value); };
            g.Children.Add(t); g.Children.Add(s); g.Children.Add(v);
            if (tip != null) g.ToolTip = tip;
            return g;
        }

        public static ComboBox Combo(string[] items, int sel, Action<int> set)
        {
            ComboBox c = new ComboBox();
            foreach (string s in items) c.Items.Add(s);
            c.SelectedIndex = Math.Max(0, Math.Min(items.Length - 1, sel));
            c.SelectionChanged += delegate { if (c.SelectedIndex >= 0) set(c.SelectedIndex); };
            return c;
        }

        public static CheckBox Check(string text, bool val, Action<bool> set, string tip)
        {
            CheckBox c = new CheckBox(); c.Content = IconText(text, false); c.IsChecked = val; c.ToolTip = tip;
            c.Checked += delegate { set(true); }; c.Unchecked += delegate { set(false); };
            return c;
        }

        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr hwnd, int attr, ref int val, int size);
        public static void DarkTitle(Window w)
        {
            w.SourceInitialized += delegate
            {
                try
                {
                    IntPtr h = new WindowInteropHelper(w).Handle;
                    int one = 1; DwmSetWindowAttribute(h, 20, ref one, 4);
                    int round = 2; DwmSetWindowAttribute(h, 33, ref round, 4);
                }
                catch { }
            };
        }

        public static void Style(Window w)
        {
            w.SetResourceReference(Window.BackgroundProperty, "Bg");
            w.SetResourceReference(Window.ForegroundProperty, "Text");
            w.FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI");
            w.FontSize = 13;
            TextOptions.SetTextFormattingMode(w, TextFormattingMode.Display);
            UseLayoutRounding(w);
            DarkTitle(w);
        }
        static void UseLayoutRounding(Window w) { w.UseLayoutRounding = true; w.SnapsToDevicePixels = true; }

        public static void Info(Window owner, string title, string text)
        {
            Window w = new Window(); Style(w);
            w.Title = title; w.Owner = owner; w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            w.Width = 560; w.SizeToContent = SizeToContent.Height; w.ResizeMode = ResizeMode.NoResize; w.ShowInTaskbar = false;
            StackPanel sp = new StackPanel(); sp.Margin = new Thickness(22);
            TextBlock t = new TextBlock(); t.Text = text; t.TextWrapping = TextWrapping.Wrap; t.LineHeight = 20;
            ScrollViewer sv = new ScrollViewer(); sv.Content = t; sv.MaxHeight = 620; sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            sp.Children.Add(sv);
            Button ok = new Button(); ok.Content = "OK"; ok.Style = (Style)Application.Current.FindResource("AccentBtn");
            ok.HorizontalAlignment = HorizontalAlignment.Right; ok.Margin = new Thickness(0, 18, 0, 0); ok.IsDefault = true; ok.IsCancel = true; ok.MinWidth = 90;
            ok.Click += delegate { w.Close(); };
            sp.Children.Add(ok);
            w.Content = sp;
            w.ShowDialog();
        }

        public static string Prompt(Window owner, string title, string text, string def)
        {
            string result = null;
            Window w = new Window(); Style(w);
            w.Title = title; w.Owner = owner; w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            w.Width = 420; w.SizeToContent = SizeToContent.Height; w.ResizeMode = ResizeMode.NoResize; w.ShowInTaskbar = false;
            StackPanel sp = new StackPanel(); sp.Margin = new Thickness(22);
            TextBlock t = new TextBlock(); t.Text = text; t.TextWrapping = TextWrapping.Wrap; sp.Children.Add(t);
            TextBox tb = new TextBox(); tb.Text = def ?? ""; tb.Margin = new Thickness(0, 10, 0, 0); sp.Children.Add(tb);
            StackPanel btns = new StackPanel(); btns.Orientation = Orientation.Horizontal; btns.HorizontalAlignment = HorizontalAlignment.Right; btns.Margin = new Thickness(0, 18, 0, 0);
            Button ok = new Button(); ok.Content = "OK"; ok.Style = (Style)Application.Current.FindResource("AccentBtn"); ok.IsDefault = true; ok.MinWidth = 80;
            ok.Click += delegate { result = tb.Text; w.Close(); };
            Button c = new Button(); c.Content = "Cancel"; c.IsCancel = true; c.Padding = new Thickness(14, 6, 14, 6); c.Click += delegate { w.Close(); };
            btns.Children.Add(ok); btns.Children.Add(c); sp.Children.Add(btns);
            w.Content = sp;
            w.Loaded += delegate { tb.Focus(); tb.SelectAll(); };
            w.ShowDialog();
            return result;
        }

        /// <summary>Yes / No / Cancel style question with custom labels. Returns 0,1,2 (2 = cancel/close).</summary>
        public static int Ask(Window owner, string title, string text, string a, string b)
        {
            int result = 2;
            Window w = new Window(); Style(w);
            w.Title = title; w.Owner = owner; w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            w.Width = 460; w.SizeToContent = SizeToContent.Height; w.ResizeMode = ResizeMode.NoResize; w.ShowInTaskbar = false;
            StackPanel sp = new StackPanel(); sp.Margin = new Thickness(22);
            TextBlock t = new TextBlock(); t.Text = text; t.TextWrapping = TextWrapping.Wrap; sp.Children.Add(t);
            StackPanel btns = new StackPanel(); btns.Orientation = Orientation.Horizontal; btns.HorizontalAlignment = HorizontalAlignment.Right; btns.Margin = new Thickness(0, 18, 0, 0);
            Button ba = new Button(); ba.Content = a; ba.Style = (Style)Application.Current.FindResource("AccentBtn"); ba.IsDefault = true; ba.Click += delegate { result = 0; w.Close(); };
            btns.Children.Add(ba);
            if (b != null) { Button bb = new Button(); bb.Content = b; bb.Click += delegate { result = 1; w.Close(); }; bb.Padding = new Thickness(14, 6, 14, 6); btns.Children.Add(bb); }
            Button bc = new Button(); bc.Content = "Cancel"; bc.IsCancel = true; bc.Padding = new Thickness(14, 6, 14, 6); bc.Click += delegate { w.Close(); };
            btns.Children.Add(bc);
            sp.Children.Add(btns);
            w.Content = sp;
            w.ShowDialog();
            return result;
        }
    }
}
