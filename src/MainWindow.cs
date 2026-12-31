// AnimSheet - Designed by Nadhim Al.riyami
// Main window: sources, sprite list, live sheet preview, inspector, animation preview, settings.
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using WF = System.Windows.Forms;

namespace AnimSheet
{
    static class Program
    {
        [STAThread]
        static int Main(string[] args)
        {
            if (Cli.IsCommand(args)) return Cli.Run(args);
            AppDomain.CurrentDomain.UnhandledException += delegate(object s, UnhandledExceptionEventArgs e) { Crash(e.ExceptionObject as Exception); };
            try
            {
                Application app = new Application();
                app.ShutdownMode = ShutdownMode.OnMainWindowClose;
                using (Stream st = Assembly.GetExecutingAssembly().GetManifestResourceStream("theme.xaml"))
                    app.Resources.MergedDictionaries.Add((ResourceDictionary)XamlReader.Load(st));
                app.DispatcherUnhandledException += delegate(object s, DispatcherUnhandledExceptionEventArgs e)
                {
                    e.Handled = true;
                    Log(e.Exception);
                    MessageBox.Show(e.Exception.Message, "AnimSheet", MessageBoxButton.OK, MessageBoxImage.Warning);
                };
                app.Run(new MainWindow(args.Length > 0 ? args[0] : null));
            }
            catch (Exception ex) { Crash(ex); }
            return 0;
        }

        static string Log(Exception ex)
        {
            string f = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnimSheet", "crash.txt");
            try { Directory.CreateDirectory(Path.GetDirectoryName(f)); File.AppendAllText(f, DateTime.Now + "\r\n" + ex + "\r\n\r\n"); } catch { }
            return f;
        }

        static void Crash(Exception ex)
        {
            if (ex == null) return;
            string f = Log(ex);
            Exception inner = ex; while (inner.InnerException != null) inner = inner.InnerException;
            MessageBox.Show("AnimSheet could not start:\n\n" + inner.Message + "\n\nDetails saved to:\n" + f, "AnimSheet", MessageBoxButton.OK, MessageBoxImage.Error);
            Environment.Exit(1);
        }
    }

    public class MainWindow : Window
    {
        public const string Credit = "Designed by Nadhim Al.riyami";
        internal static readonly string AppDir = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "AnimSheet");

        Project P = new Project();
        SheetView view = new SheetView();
        ListBox list = new ListBox();
        StackPanel tabSprite = new StackPanel(), tabSheet = new StackPanel(), tabExport = new StackPanel();
        List<Button> tabBtns = new List<Button>();
        TextBlock status = new TextBlock(), countText = new TextBlock(), zoomText = new TextBlock(), warnText = new TextBlock();
        TextBox search = new TextBox();
        ComboBox pageBox = new ComboBox();
        PackResult last;
        DispatcherTimer packTimer, scanTimer, animTimer;
        bool packing, packAgain, dirty, publishPending, publishAfterPack;
        Button openOut;
        Stopwatch packWatch = new Stopwatch();
        List<FileSystemWatcher> watchers = new List<FileSystemWatcher>();

        // inspector
        StackPanel insp = new StackPanel();
        TextBlock inspName = new TextBlock(), inspInfo = new TextBlock();
        ComboBox pivBox, filterBox, maxBox; NumBox pivX, pivY, bL, bB, bR, bT, sizeW, sizeH; Grid pivRow; CheckBox lockAspect;
        bool inspLoading;

        // animation preview
        AnimView animView = new AnimView();
        StackPanel timeline = new StackPanel(), clipsPanel = new StackPanel();
        List<SpriteItem> animBase; string animKey, clipsSig; int holdLeft;
        NumBox holdBox; StackPanel tabEvents = new StackPanel(), tabFolders = new StackPanel(); TextBox focusEvent; string foldersSig;
        static readonly string[] AnimBgNames = { "Checker", "Magenta", "Dark navy", "Light grey" };
        static readonly Color[] AnimBgColors = { Colors.Transparent, Color.FromRgb(0xFF, 0x00, 0xFF), Color.FromRgb(0x1B, 0x22, 0x33), Color.FromRgb(0xC8, 0xC8, 0xC8) };
        List<Border> animSwatches = new List<Border>();
        static readonly string[] BgNames = { "Checker", "Magenta", "Dark navy", "Light grey", "Black", "White" };
        static readonly Color[] BgColors = { Colors.Transparent, Color.FromRgb(0xFF, 0x00, 0xFF), Color.FromRgb(0x1B, 0x22, 0x33), Color.FromRgb(0xC8, 0xC8, 0xC8), Colors.Black, Colors.White };
        List<Border> sheetSwatches = new List<Border>();
        Grid mainArea; SliceView sliceView = new SliceView(); StitchView stitchView = new StitchView();
        List<Button> modeBtns = new List<Button>();
        TextBlock stSprites = new TextBlock(), stSheet = new TextBlock(), stFill = new TextBlock(), stTime = new TextBlock(), stExports = new TextBlock(), stCli = new TextBlock();
        Button zoomBtn, tlLoop; Border timelinePanel; TextBlock tlTitle, tlFrame = new TextBlock(); NumBox tlFps;
        StackPanel cleanupPanel = new StackPanel();
        FrameworkElement cleanupHeader; ScrollViewer rightScroll;
        TextBlock selName = new TextBlock(), selSize = new TextBlock(), selOrig = new TextBlock(), selTrim = new TextBlock(), selPath = new TextBlock();
        int listFilter;
        TextBlock animInfo = new TextBlock();
        List<SpriteItem> animFrames;
        List<string> animFrameKeys;   // clip of each preview frame (play across clips)
        int playScope;                // 0 this clip, 1 selected clips, 2 all clips
        int animIndex; bool animPlaying = true;
        Button playBtn;

        public MainWindow(string open)
        {
            U.Style(this);
            Title = "AnimSheet"; Width = 1500; Height = 900; MinWidth = 1050; MinHeight = 620;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            try { Icon = BitmapFrame.Create(Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png")); } catch { }
            Content = BuildUi();

            packTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(180) };
            packTimer.Tick += delegate { packTimer.Stop(); StartPack(); };
            scanTimer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(400) };
            scanTimer.Tick += delegate { scanTimer.Stop(); if (P.Rescan()) { publishPending = true; RefreshList(); RequestPack(); } };
            animTimer = new DispatcherTimer();
            animTimer.Tick += delegate { if (--holdLeft > 0) return; StepAnim(1); };

            AllowDrop = true;
            DragOver += delegate(object s, DragEventArgs e) { e.Effects = e.Data.GetDataPresent(DataFormats.FileDrop) ? DragDropEffects.Copy : DragDropEffects.None; e.Handled = true; };
            Drop += delegate(object s, DragEventArgs e)
            {
                string[] f = e.Data.GetData(DataFormats.FileDrop) as string[];
                if (f == null) return;
                // on the Slice Sheet tab, a dropped image is the sheet to cut
                if (stitchView.Visibility == Visibility.Visible) { stitchView.AddFiles(f); return; }
                if (sliceView.Visibility == Visibility.Visible && f.Length >= 1 && File.Exists(f[0]) && Project.IsImage(f[0])) { sliceView.Load(f[0]); return; }
                AddPaths(f);
            };
            PreviewKeyDown += OnKey;
            Closing += OnClosing;

            Loaded += delegate
            {
                int bg = 0, ab = 0;
                try { string bf = Path.Combine(AppDir, "background.txt"); if (File.Exists(bf)) bg = int.Parse(File.ReadAllText(bf).Trim()); } catch { }
                try { string af = Path.Combine(AppDir, "anim_background.txt"); if (File.Exists(af)) ab = int.Parse(File.ReadAllText(af).Trim()); } catch { }
                SetBackdrop(bg, false); SetAnimBackdrop(ab, false);
                modeBtns[0].Background = (Brush)FindResource("Accent"); modeBtns[0].Foreground = Brushes.Black;
                string path = open;   // no file given (exe opened on its own) → start with a clean, empty project
                if (path != null && File.Exists(path))
                {
                    if (path.EndsWith(".animsheet", StringComparison.OrdinalIgnoreCase)) OpenProject(path);
                    else AddPaths(new[] { path });
                }
                else if (path != null && Directory.Exists(path)) AddPaths(new[] { path });
                else LoadProject(new Project());
            };
        }

        // ------------------------------------------------------------------ UI

        UIElement BuildUi()
        {
            Grid root = new Grid();
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            root.RowDefinitions.Add(new RowDefinition());
            root.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });

            // ---- top bar
            Grid bar = new Grid(); bar.Margin = new Thickness(8, 6, 10, 6);
            bar.ColumnDefinitions.Add(new ColumnDefinition()); bar.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); bar.ColumnDefinitions.Add(new ColumnDefinition());
            StackPanel left = new StackPanel(); left.Orientation = Orientation.Horizontal;
            Image logo = new Image(); logo.Width = 24; logo.Height = 24; logo.Margin = new Thickness(4, 0, 10, 0);
            try { logo.Source = BitmapFrame.Create(Assembly.GetExecutingAssembly().GetManifestResourceStream("logo.png")); } catch { }
            RenderOptions.SetBitmapScalingMode(logo, BitmapScalingMode.HighQuality);
            left.Children.Add(logo);
            Button file = Boxed(U.Tool("", "File", "New, open, save as, slice sheet, guide", null));
            file.Click += delegate
            {
                ContextMenu m = new ContextMenu();
                Action<string, string, Action> mi = delegate(string text, string key, Action a)
                {
                    MenuItem x = new MenuItem(); x.Header = key == null ? text : text + "        " + key; x.Click += delegate { a(); }; m.Items.Add(x);
                };
                mi("New project", "Ctrl+N", NewProject);
                mi("Open project…", "Ctrl+O", OpenDialog);
                mi("Save as…", "Ctrl+Shift+S", delegate { SaveProject(true); });
                m.Items.Add(new Separator());
                mi("Slice a sprite sheet into frames…", null, delegate { SetMode(3); });
                mi("Guide", "F1", ShowGuide);
                m.Items.Add(new Separator());
                mi("Exit", null, Close);
                m.PlacementTarget = file; m.Placement = PlacementMode.Bottom; m.IsOpen = true;
            };
            left.Children.Add(file);
            left.Children.Add(Boxed(U.Tool("", "Save", "Save project (Ctrl+S)", delegate { SaveProject(false); })));
            left.Children.Add(Boxed(U.Tool("", "Import Folder", "Add a folder of frames. Every sub-folder (Idle, Run, Attack …) becomes its own clip. Folders are watched for changes.", AddFolderDialog)));
            left.Children.Add(Boxed(U.Tool("", "Add Images", "Add single images (PNG, TGA, JPG, BMP, TIFF)", AddFilesDialog)));
            left.Children.Add(Boxed(U.Tool("", "Import Video / GIF", "Extract the frames of a GIF, MP4, WebM, MOV … (or just drop the file on the window)", ImportMediaDialog)));
            bar.Children.Add(left);

            Border modes = new Border(); modes.CornerRadius = new CornerRadius(7); modes.Padding = new Thickness(3); modes.SetResourceReference(Border.BackgroundProperty, "Panel");
            Grid.SetColumn(modes, 1);
            StackPanel mp = new StackPanel(); mp.Orientation = Orientation.Horizontal;
            string[] mn = { "Atlas View", "Cleanup & Prep", "Animation & Events", "Slice Sheet", "Stitch Textures" }; string[] mg = { "\uF0E2", "\uE771", "\uE916", "\uE8C6", "\uE80A" };
            string[] mt = { "Sheet layout and packing settings", "Chroma key, trimming, extrude and padding", "Timeline, frame holds and Unity animation events", "The opposite of packing: cut a sprite sheet back into frame files (from its .meta / JSON, a grid or auto-detect)" , "Join texture pieces (tiles, overlapping parts) into one big texture with invisible joins — up to 20k and beyond" };
            for (int i = 0; i < 5; i++) { int k = i; Button b = U.Tool(mg[i], mn[i], mt[i], delegate { SetMode(k); }); modeBtns.Add(b); mp.Children.Add(b); }
            modes.Child = mp; bar.Children.Add(modes);

            StackPanel right = new StackPanel(); right.Orientation = Orientation.Horizontal; right.HorizontalAlignment = HorizontalAlignment.Right; Grid.SetColumn(right, 2);
            Button engBtn = Boxed(new Button()); engBtn.Padding = new Thickness(7, 4, 10, 4); engBtn.Margin = new Thickness(0, 0, 8, 0);
            engBtn.ToolTip = "Target engine — picking one applies its best settings, decides which data files Publish writes and which options the Output tab shows";
            engBtn.Click += delegate { EnginePicker(engBtn); };
            engineBtn = engBtn; right.Children.Add(engBtn);
            Button pub = new Button(); pub.Style = (Style)FindResource("AccentBtn"); pub.Margin = new Thickness(0); pubBtn = pub;
            StackPanel pc = new StackPanel(); pc.Orientation = Orientation.Horizontal;
            pc.Children.Add(U.Glyph("", 14)); TextBlock pt = new TextBlock(); pt.Text = "Publish"; pt.Margin = new Thickness(8, 0, 0, 0); pc.Children.Add(pt);
            pub.Content = pc; pub.ToolTip = "Write the sheet and all Unity files to the output folder, using the Output tab settings (Ctrl+P)";
            pub.Click += delegate { Publish(false); };
            Button pubMore = new Button(); pubMore.Style = (Style)FindResource("AccentBtn"); pubMore.Padding = new Thickness(7, 6, 7, 6); pubMore.Margin = new Thickness(1, 0, 0, 0);
            pubMore.Content = U.Glyph("", 10); pubMore.ToolTip = "More publish options";
            pubMore.Click += delegate
            {
                ContextMenu m = new ContextMenu();
                Action<string, Action> mi = delegate(string text, Action a) { MenuItem x = new MenuItem(); x.Header = text; x.Click += delegate { a(); }; m.Items.Add(x); };
                mi("Publish", delegate { Publish(false); });
                mi("Publish to another folder…", delegate
                {
                    string d = PickFolder("Publish to (" + EngineFolderHint() + ")", P.S.OutputDir);
                    if (d != null) { P.S.OutputDir = d; BuildSettings(); publishAfterPack = true; Changed(true); }
                });
                mi("Open output folder", delegate { if (!string.IsNullOrEmpty(P.S.OutputDir)) ShowInFolder(P.S.OutputDir); });
                mi("Copy command-line build", CopyCli);
                m.PlacementTarget = pubMore; m.Placement = PlacementMode.Bottom; m.IsOpen = true;
            };
            right.Children.Add(pub); right.Children.Add(pubMore);
            Button prev = Boxed(U.Tool("", "Share clip (GIF/WebM)", "Save the playing animation as a GIF, WebM or MP4 to share (Discord, devlogs). Not used by Unity — Publish writes the game files.", ExportPreview));
            prev.Margin = new Thickness(8, 0, 0, 0);
            right.Children.Add(prev);
            Button help = Boxed(U.Tool("\uE897", null, "Help — every feature explained (F1)", ShowGuide));
            help.Margin = new Thickness(6, 0, 0, 0); help.Padding = new Thickness(9, 5, 9, 5);
            right.Children.Add(help);
            bar.Children.Add(right);
            root.Children.Add(bar);

            // ---- main area
            Grid main = new Grid(); Grid.SetRow(main, 1); mainArea = main;
            Grid.SetRow(sliceView, 1); sliceView.Visibility = Visibility.Collapsed; root.Children.Add(sliceView);
            Grid.SetRow(stitchView, 1); stitchView.Visibility = Visibility.Collapsed; root.Children.Add(stitchView);
            stitchView.Status += delegate(string m) { SetStatus(m); };
            sliceView.Done += delegate(string[] dirs) { SetMode(0); AddPaths(dirs); SetStatus("Frames sliced into " + dirs[0] + (dirs.Length > 1 ? " and " + (dirs.Length - 1) + " more" : "") + " and added to the project"); };
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(290), MinWidth = 220 });
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            main.ColumnDefinitions.Add(new ColumnDefinition { MinWidth = 360 });
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            main.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(370), MinWidth = 300 });
            root.Children.Add(main);
            main.Children.Add(Panel(BuildLeft(), 0));
            main.Children.Add(Splitter(1));
            main.Children.Add(Panel(BuildCenter(), 2));
            main.Children.Add(Splitter(3));
            main.Children.Add(Panel(BuildRight(), 4));

            // ---- status bar
            DockPanel sb = new DockPanel(); sb.Margin = new Thickness(12, 5, 12, 6); Grid.SetRow(sb, 2);
            TextBlock credit = new TextBlock(); credit.Text = Credit; credit.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            DockPanel.SetDock(credit, Dock.Right); sb.Children.Add(credit);
            openOut = U.Tool("", "Open output folder", "Show the published files", delegate { ShowInFolder(P.S.OutputDir); });
            openOut.Padding = new Thickness(6, 0, 6, 0); openOut.Margin = new Thickness(0, 0, 12, 0); openOut.Visibility = Visibility.Collapsed;
            openOut.Foreground = (Brush)FindResource("Accent");
            DockPanel.SetDock(openOut, Dock.Right); sb.Children.Add(openOut);
            warnText.Foreground = new SolidColorBrush(Color.FromRgb(0xF0, 0xA0, 0x40)); warnText.Margin = new Thickness(0, 0, 16, 0);
            DockPanel.SetDock(warnText, Dock.Right); sb.Children.Add(warnText);
            StackPanel stats = new StackPanel(); stats.Orientation = Orientation.Horizontal;
            TextBlock[] st = { stSprites, stSheet, stFill, stTime, stExports, stCli };
            for (int i = 0; i < st.Length; i++)
            {
                if (i > 0) { TextBlock sep = new TextBlock(); sep.Text = "|"; sep.Margin = new Thickness(10, 0, 10, 0); sep.SetResourceReference(TextBlock.ForegroundProperty, "Line"); stats.Children.Add(sep); }
                st[i].SetResourceReference(TextBlock.ForegroundProperty, "Dim"); stats.Children.Add(st[i]);
            }
            stCli.Text = "CLI Ready"; stCli.ToolTip = "AnimSheet.exe --build project.animsheet — repack and publish from build scripts or git hooks (Publish ▾ → Copy command-line build)";
            stExports.Foreground = new SolidColorBrush(Color.FromRgb(0x5B, 0xD9, 0x8A));
            DockPanel.SetDock(stats, Dock.Left); sb.Children.Add(stats);
            status.Margin = new Thickness(16, 0, 0, 0); status.TextTrimming = TextTrimming.CharacterEllipsis; status.Foreground = (Brush)FindResource("Accent");
            sb.Children.Add(status);
            root.Children.Add(sb);
            return root;
        }

        static Button Boxed(Button b)
        {
            b.Style = (Style)Application.Current.FindResource(typeof(Button));
            b.Margin = new Thickness(0, 0, 6, 0); b.Padding = new Thickness(10, 5, 11, 5);
            return b;
        }

        void SetMode(int k)
        {
            bool slice = k == 3, stitch = k == 4;
            mainArea.Visibility = slice || stitch ? Visibility.Collapsed : Visibility.Visible;
            sliceView.Visibility = slice ? Visibility.Visible : Visibility.Collapsed;
            stitchView.Visibility = stitch ? Visibility.Visible : Visibility.Collapsed;
            for (int i = 0; i < modeBtns.Count; i++)
            {
                if (i == k) { modeBtns[i].Background = (Brush)FindResource("Accent"); modeBtns[i].Foreground = Brushes.Black; }
                else { modeBtns[i].Background = Brushes.Transparent; modeBtns[i].Foreground = (Brush)FindResource("Text"); }
            }
            if (slice || stitch) return;
            if (k == 0) ShowTab(3);
            else if (k == 1) { ShowTab(0); if (cleanupHeader != null) cleanupHeader.BringIntoView(); }
            else { ShowTimeline(true); ShowTab(1); }
        }

        void ShowTimeline(bool show) { timelinePanel.Visibility = show ? Visibility.Visible : Visibility.Collapsed; }

        static Border Panel(UIElement content, int col)
        {
            Border b = new Border(); b.SetResourceReference(Border.BackgroundProperty, "Panel"); b.CornerRadius = new CornerRadius(8);
            b.Margin = new Thickness(col == 0 ? 8 : 0, 0, col == 4 ? 8 : 0, 0); b.Child = content; b.ClipToBounds = true;
            Grid.SetColumn(b, col); return b;
        }

        static GridSplitter Splitter(int col)
        {
            GridSplitter s = new GridSplitter(); s.Width = 4; s.HorizontalAlignment = HorizontalAlignment.Stretch; s.Background = Brushes.Transparent;
            Grid.SetColumn(s, col); return s;
        }

        static TextBlock Section(string text)
        {
            TextBlock t = U.Header(text); return t;
        }

        UIElement BuildLeft()
        {
            DockPanel d = new DockPanel(); d.Margin = new Thickness(8, 0, 4, 8);
            StackPanel top = new StackPanel(); DockPanel.SetDock(top, Dock.Top);
            DockPanel sh = new DockPanel(); sh.Margin = new Thickness(4, 0, 0, 0);
            TextBlock h = U.Header("Clips & Sprites"); sh.Children.Add(h);
            countText.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); countText.FontSize = 11; countText.Margin = new Thickness(8, 16, 0, 6);
            sh.Children.Add(countText);
            top.Children.Add(sh);
            DockPanel sr = new DockPanel(); sr.Margin = new Thickness(0, 0, 4, 6);
            Button flt = U.Tool("", null, "Filter the list", null);
            flt.Click += delegate
            {
                ContextMenu m = new ContextMenu();
                string[] names = { "All sprites", "Frames with events", "Resized sprites", "Sprites without a clip" };
                for (int i = 0; i < names.Length; i++)
                {
                    int k = i; MenuItem x = new MenuItem(); x.Header = (listFilter == i ? "✓  " : "     ") + names[i];
                    x.Click += delegate { listFilter = k; flt.Foreground = k == 0 ? (Brush)FindResource("Text") : (Brush)FindResource("Accent"); ApplyFilter(); };
                    m.Items.Add(x);
                }
                m.PlacementTarget = flt; m.Placement = PlacementMode.Bottom; m.IsOpen = true;
            };
            flt.Margin = new Thickness(4, 0, 0, 0); DockPanel.SetDock(flt, Dock.Right); sr.Children.Add(flt);
            search.ToolTip = "Filter sprites by name";
            search.TextChanged += delegate { ApplyFilter(); };
            sr.Children.Add(Watermarked(search, "Search sprites…"));
            top.Children.Add(sr);
            d.Children.Add(top);

            list.ItemTemplate = (DataTemplate)FindResource("FrameRow");
            list.SelectionMode = SelectionMode.Extended;
            list.GroupStyle.Add(new GroupStyle { ContainerStyle = (Style)FindResource("ClipGroup") });
            VirtualizingPanel.SetIsVirtualizing(list, true);
            VirtualizingPanel.SetIsVirtualizingWhenGrouping(list, true);
            list.SelectionChanged += delegate { OnSelection(); };
            list.ContextMenuOpening += delegate(object s, ContextMenuEventArgs e) { list.ContextMenu = SpriteMenu(); if (list.ContextMenu == null) e.Handled = true; };
            list.MouseDoubleClick += delegate { SpriteItem it = list.SelectedItem as SpriteItem; if (it != null) ShowInFolder(it.Path); };
            // manual order: drag selected sprites onto another sprite in the list
            Point dragStart = new Point(); bool dragArmed = false;
            list.PreviewMouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { dragStart = e.GetPosition(list); dragArmed = ItemAt(e.OriginalSource) != null; };
            list.PreviewMouseMove += delegate(object o, MouseEventArgs e)
            {
                if (!dragArmed || e.LeftButton != MouseButtonState.Pressed) return;
                Vector dv = e.GetPosition(list) - dragStart;
                if (Math.Abs(dv.Y) < SystemParameters.MinimumVerticalDragDistance * 2) return;
                dragArmed = false;
                List<SpriteItem> sel = SelectedSprites(); if (sel.Count == 0) return;
                DragDrop.DoDragDrop(list, new DataObject("AnimSheetSprites", sel), DragDropEffects.Move);
            };
            list.AllowDrop = true;
            list.DragOver += delegate(object o, DragEventArgs e)
            {
                if (!e.Data.GetDataPresent("AnimSheetSprites")) return;
                e.Effects = DragDropEffects.Move; e.Handled = true;
            };
            list.Drop += delegate(object o, DragEventArgs e)
            {
                if (!e.Data.GetDataPresent("AnimSheetSprites")) return;
                e.Handled = true;
                List<SpriteItem> moving = e.Data.GetData("AnimSheetSprites") as List<SpriteItem>;
                SpriteItem target = ItemAt(e.OriginalSource);
                if (moving == null || moving.Count == 0 || moving.Contains(target)) return;
                bool after = false;
                if (target != null)
                {
                    ListBoxItem lbi = list.ItemContainerGenerator.ContainerFromItem(target) as ListBoxItem;
                    if (lbi != null) after = e.GetPosition(lbi).Y > lbi.ActualHeight / 2;
                }
                MoveSprites(moving, target, after, 0);
            };
            d.Children.Add(list);
            return d;
        }

        static UIElement Watermarked(TextBox tb, string hint)
        {
            Grid g = new Grid();
            TextBlock w = new TextBlock(); w.Text = hint; w.IsHitTestVisible = false; w.Margin = new Thickness(9, 0, 0, 0); w.VerticalAlignment = VerticalAlignment.Center;
            w.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            tb.TextChanged += delegate { w.Visibility = tb.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            g.Children.Add(tb); g.Children.Add(w);
            return g;
        }

        Border Swatch(Brush fill, string tip, Action click)
        {
            Border sb = new Border(); sb.Width = 18; sb.Height = 18; sb.CornerRadius = new CornerRadius(4); sb.Margin = new Thickness(5, 0, 0, 0);
            sb.Background = fill; sb.BorderThickness = new Thickness(2); sb.Cursor = Cursors.Hand; sb.ToolTip = tip;
            sb.SetResourceReference(Border.BorderBrushProperty, "Line");
            sb.MouseLeftButtonUp += delegate { click(); };
            return sb;
        }

        static CheckBox Switch(string text, bool val, Action<bool> set, string tip)
        {
            CheckBox c = U.Check(text, val, set, tip);
            c.Style = (Style)Application.Current.FindResource("Switch");
            c.VerticalAlignment = VerticalAlignment.Center;
            return c;
        }

        UIElement BuildCenter()
        {
            DockPanel d = new DockPanel();
            // header
            DockPanel bar = new DockPanel(); bar.Margin = new Thickness(12, 8, 10, 8); DockPanel.SetDock(bar, Dock.Top);
            StackPanel l = new StackPanel(); l.Orientation = Orientation.Horizontal;
            TextBlock title = U.Header("Atlas View"); title.Margin = new Thickness(0, 0, 12, 0); title.VerticalAlignment = VerticalAlignment.Center; l.Children.Add(title);
            pageBox.Width = 170; pageBox.ToolTip = "Sheet page (Multipack creates several pages when the sprites do not fit in one)";
            pageBox.SelectionChanged += delegate { ShowPage(false); };
            l.Children.Add(pageBox);
            bar.Children.Add(l);
            StackPanel r = new StackPanel(); r.Orientation = Orientation.Horizontal; r.HorizontalAlignment = HorizontalAlignment.Right;
            zoomBtn = new Button(); zoomBtn.Content = "100%"; zoomBtn.MinWidth = 64; zoomBtn.Padding = new Thickness(8, 3, 8, 3); zoomBtn.ToolTip = "Zoom (mouse wheel). F = fit";
            zoomBtn.Click += delegate
            {
                ContextMenu m = new ContextMenu();
                MenuItem fit = new MenuItem(); fit.Header = "Fit to view"; fit.Click += delegate { view.Fit(); }; m.Items.Add(fit);
                foreach (double z in new[] { 0.25, 0.5, 1, 2, 4, 8 }) { double zz = z; MenuItem x = new MenuItem(); x.Header = (z * 100) + "%"; x.Click += delegate { view.ZoomTo(zz); }; m.Items.Add(x); }
                m.PlacementTarget = zoomBtn; m.Placement = PlacementMode.Bottom; m.IsOpen = true;
            };
            r.Children.Add(zoomBtn);
            Button one = new Button(); one.Content = "1:1"; one.Padding = new Thickness(8, 3, 8, 3); one.Margin = new Thickness(4, 0, 14, 0); one.ToolTip = "Actual pixels (1)";
            one.Click += delegate { view.Actual(); };
            r.Children.Add(one);
            CheckBox ol = Switch("Outlines", true, delegate(bool v) { view.ShowOutlines = v; view.InvalidateVisual(); }, "Sprite outlines on the sheet");
            ol.Margin = new Thickness(0, 0, 14, 0); r.Children.Add(ol);
            CheckBox pv = Switch("Pivots", false, delegate(bool v) { view.ShowPivots = v; view.InvalidateVisual(); }, "Show every sprite's pivot");
            pv.Margin = new Thickness(0, 0, 14, 0); r.Children.Add(pv);
            CheckBox sl = Switch("9-Slice", false, delegate(bool v) { view.EditSlice = v; view.InvalidateVisual(); }, "Drag the green border lines of the selected sprite to set its 9-slice borders");
            sl.Margin = new Thickness(0, 0, 14, 0); r.Children.Add(sl);
            TextBlock bd = new TextBlock(); bd.Text = "Backdrop"; bd.VerticalAlignment = VerticalAlignment.Center; bd.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); r.Children.Add(bd);
            for (int i = 0; i < BgNames.Length; i++)
            {
                int k = i;
                Border s = Swatch(i == 0 ? SheetView.Checker : new SolidColorBrush(BgColors[i]), BgNames[i] + " (view only — the sheet stays transparent)", delegate { SetBackdrop(k, true); });
                sheetSwatches.Add(s); r.Children.Add(s);
            }
            bar.Children.Add(r);
            d.Children.Add(bar);

            // timeline (bottom)
            timelinePanel = BuildTimelinePanel();
            DockPanel.SetDock(timelinePanel, Dock.Bottom);
            d.Children.Add(timelinePanel);

            view.Picked += delegate(SpriteItem it)
            {
                if (it != null && it.CopyOf != null) it = it.CopyOf;
                if (it == null) { list.SelectedItem = null; return; }
                list.SelectedItem = it; list.ScrollIntoView(it);
            };
            view.PivotPicked += delegate(SpriteItem it, double x, double y)
            {
                it.PivotMode = 9; it.PivX = x; it.PivY = y;
                LoadInspector(); Changed(false);
            };
            view.SliceChanged += delegate(SpriteItem it) { LoadInspector(); Changed(false); };
            view.ZoomChanged += delegate { zoomBtn.Content = Math.Round(view.Zoom * 100) + "%"; };
            view.ContextMenuOpening += delegate(object s, ContextMenuEventArgs e) { view.ContextMenu = SpriteMenu(); if (view.ContextMenu == null) e.Handled = true; };
            view.ToolTip = null;
            Border vb = new Border(); vb.Child = view; vb.Margin = new Thickness(8, 0, 8, 8); vb.CornerRadius = new CornerRadius(6); vb.ClipToBounds = true;
            d.Children.Add(vb);
            return d;
        }

        Border BuildTimelinePanel()
        {
            Border b = new Border(); b.SetResourceReference(Border.BorderBrushProperty, "Line"); b.BorderThickness = new Thickness(0, 1, 0, 0);
            StackPanel sp = new StackPanel(); sp.Margin = new Thickness(12, 4, 12, 8);
            DockPanel hd = new DockPanel();
            Button close = U.Tool("", null, "Hide the timeline (Animation & Events shows it again)", delegate { ShowTimeline(false); });
            close.Padding = new Thickness(6, 3, 6, 3); DockPanel.SetDock(close, Dock.Right); hd.Children.Add(close);
            tlTitle = U.Header("Timeline"); tlTitle.Margin = new Thickness(0, 6, 0, 4); hd.Children.Add(tlTitle);
            sp.Children.Add(hd);
            DockPanel ctl = new DockPanel(); ctl.Margin = new Thickness(0, 0, 0, 6);
            StackPanel cl = new StackPanel(); cl.Orientation = Orientation.Horizontal;
            cl.Children.Add(U.Tool("", null, "Play (Space)", delegate { animPlaying = true; UpdatePlay(); }));
            cl.Children.Add(U.Tool("", null, "Pause (Space)", delegate { animPlaying = false; UpdatePlay(); }));
            cl.Children.Add(U.Tool("", null, "Previous frame", delegate { animPlaying = false; UpdatePlay(); StepAnim(-1); }));
            cl.Children.Add(U.Tool("", null, "Next frame", delegate { animPlaying = false; UpdatePlay(); StepAnim(1); }));
            tlLoop = U.Tool("", null, "Loop this clip (written into the .anim and the Animator Controller)", delegate
            {
                if (animKey == null) return;
                ClipCfg c = P.Clip(animKey); c.Loop = !c.Loop; MarkDirty(); UpdateClipInfo(); LoadClipPanel(); StepAnim(0);
            });
            cl.Children.Add(tlLoop);
            tlFrame.Margin = new Thickness(12, 0, 10, 0); tlFrame.VerticalAlignment = VerticalAlignment.Center; cl.Children.Add(tlFrame);
            tlFps = new NumBox(12, 1, 120, true, delegate(double v)
            {
                if (animFrameKeys != null) foreach (string k in new HashSet<string>(animFrameKeys)) P.Clip(k).Fps = (int)v;   // playing across clips: same speed for all of them
                else if (animKey != null) P.Clip(animKey).Fps = (int)v; else P.S.AnimFps = (int)v;
                MarkDirty(); UpdateClipInfo(); UpdateAnimTimer(); StepAnim(0); LoadClipPanel();
            });
            tlFps.Width = 66; tlFps.ToolTip = "Frames per second of this clip (when playing several clips: all of them)"; cl.Children.Add(tlFps);
            TextBlock fl = new TextBlock(); fl.Text = "FPS"; fl.Margin = new Thickness(6, 0, 0, 0); fl.VerticalAlignment = VerticalAlignment.Center; fl.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); cl.Children.Add(fl);
            ComboBox scope = U.Combo(new[] { "This clip", "Selected clips", "All clips" }, playScope, delegate(int i) { playScope = i; LoadAnim(); });
            scope.Width = 130; scope.Margin = new Thickness(14, 0, 0, 0);
            scope.ToolTip = "Play: only this clip, every clip you selected sprites from (Ctrl-click in the list), or every clip one after another — e.g. all direction folders, preview only";
            cl.Children.Add(scope);
            ctl.Children.Add(cl);
            StackPanel cr = new StackPanel(); cr.Orientation = Orientation.Horizontal; cr.HorizontalAlignment = HorizontalAlignment.Right;
            CheckBox onion = Switch("Onion Skin", false, delegate(bool v) { animView.Onion = v; animView.InvalidateVisual(); }, "Shows the previous and next frame at 25% in the animation preview");
            onion.Margin = new Thickness(0, 0, 12, 0); cr.Children.Add(onion);
            Button addEv = new Button(); addEv.Padding = new Thickness(9, 3, 10, 3);
            StackPanel ae = new StackPanel(); ae.Orientation = Orientation.Horizontal; ae.Children.Add(U.Glyph("", 11));
            TextBlock aet = new TextBlock(); aet.Text = "Add Event"; aet.Margin = new Thickness(6, 0, 0, 0); ae.Children.Add(aet); addEv.Content = ae;
            addEv.ToolTip = "Add a Unity Animation Event on the current frame"; addEv.Click += delegate { AddEvent(); };
            cr.Children.Add(addEv);
            ctl.Children.Add(cr);
            sp.Children.Add(ctl);
            ScrollViewer tl = new ScrollViewer(); tl.HorizontalScrollBarVisibility = ScrollBarVisibility.Auto; tl.VerticalScrollBarVisibility = ScrollBarVisibility.Disabled;
            timeline.Orientation = Orientation.Horizontal; tl.Content = timeline;
            tl.PreviewMouseWheel += delegate(object o, MouseWheelEventArgs e) { tl.ScrollToHorizontalOffset(tl.HorizontalOffset - e.Delta / 2.0); e.Handled = true; };
            sp.Children.Add(tl);
            b.Child = sp;
            return b;
        }

        UIElement BuildRight()
        {
            DockPanel root = new DockPanel();
            StackPanel top = new StackPanel(); top.Margin = new Thickness(14, 0, 14, 6); DockPanel.SetDock(top, Dock.Top);
            top.Children.Add(U.Header("Animation Preview"));
            animView.Height = 190;
            top.Children.Add(animView);
            DockPanel ac = new DockPanel(); ac.Margin = new Thickness(0, 6, 0, 0); ac.Height = 28;
            StackPanel acb = new StackPanel(); acb.Orientation = Orientation.Horizontal; DockPanel.SetDock(acb, Dock.Right);
            acb.Children.Add(U.Tool("", null, "First frame", delegate { animPlaying = false; UpdatePlay(); animIndex = 0; StepAnim(0); }));
            acb.Children.Add(U.Tool("", null, "Previous frame", delegate { animPlaying = false; UpdatePlay(); StepAnim(-1); }));
            playBtn = U.Tool("", null, "Play / pause (Space)", delegate { animPlaying = !animPlaying; UpdatePlay(); });
            acb.Children.Add(playBtn);
            acb.Children.Add(U.Tool("", null, "Next frame", delegate { animPlaying = false; UpdatePlay(); StepAnim(1); }));
            acb.Children.Add(U.Tool("\uE740", null, "Big preview (90% of the screen) — Esc or double-click closes", delegate { BigPreview(); }));
            ac.Children.Add(acb);
            animInfo.VerticalAlignment = VerticalAlignment.Center; animInfo.TextTrimming = TextTrimming.CharacterEllipsis; animInfo.FontSize = 12;
            animInfo.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            ac.Children.Add(animInfo);
            top.Children.Add(ac);
            DockPanel bdr = new DockPanel(); bdr.Margin = new Thickness(0, 4, 0, 0);
            CheckBox guides = Switch("Guides", true, delegate(bool v) { animView.Guides = v; animView.InvalidateVisual(); }, "Frames are aligned on their pivot. The floor line and cross mark the pivot, so foot sliding and wobble are easy to spot.");
            DockPanel.SetDock(guides, Dock.Right); bdr.Children.Add(guides);
            StackPanel sw = new StackPanel(); sw.Orientation = Orientation.Horizontal;
            TextBlock bl = new TextBlock(); bl.Text = "Backdrop"; bl.VerticalAlignment = VerticalAlignment.Center; bl.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); sw.Children.Add(bl);
            for (int i = 0; i < AnimBgNames.Length; i++)
            {
                int k = i;
                Border s = Swatch(i == 0 ? SheetView.Checker : new SolidColorBrush(AnimBgColors[i]), "Preview on " + AnimBgNames[i] + " (view only)", delegate { SetAnimBackdrop(k, true); });
                animSwatches.Add(s); sw.Children.Add(s);
            }
            bdr.Children.Add(sw);
            top.Children.Add(bdr);

            Border strip = new Border(); strip.CornerRadius = new CornerRadius(7); strip.Padding = new Thickness(3); strip.Margin = new Thickness(0, 14, 0, 0);
            strip.SetResourceReference(Border.BackgroundProperty, "Bg");
            UniformGrid ug = new UniformGrid(); ug.Rows = 1;
            string[] names = { "Sprite", "Events", "Folders", "Packing", "Output" };
            for (int i = 0; i < 5; i++)
            {
                int k = i;
                Button b = U.Tool("", names[i], null, delegate { ShowTab(k); });
                ((StackPanel)b.Content).Children.RemoveAt(0);
                ((TextBlock)((StackPanel)b.Content).Children[0]).Margin = new Thickness(0);
                b.HorizontalContentAlignment = HorizontalAlignment.Center;
                tabBtns.Add(b); ug.Children.Add(b);
            }
            strip.Child = ug; top.Children.Add(strip);
            root.Children.Add(top);

            StackPanel[] tabs = { tabSprite, tabEvents, tabFolders, tabSheet, tabExport };
            foreach (StackPanel t in tabs) t.Margin = new Thickness(14, 0, 14, 16);
            BuildInspector();
            Grid host = new Grid(); host.Children.Add(tabSprite); host.Children.Add(tabEvents); host.Children.Add(tabFolders); host.Children.Add(tabSheet); host.Children.Add(tabExport);
            rightScroll = new ScrollViewer(); rightScroll.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            rightScroll.Content = host;
            root.Children.Add(rightScroll);
            ShowTab(0);
            return root;
        }

        void ShowTab(int k)
        {
            StackPanel[] tabs = { tabSprite, tabEvents, tabFolders, tabSheet, tabExport };
            for (int i = 0; i < 5; i++)
            {
                tabs[i].Visibility = i == k ? Visibility.Visible : Visibility.Collapsed;
                if (i == k) tabBtns[i].SetResourceReference(Control.BackgroundProperty, "Ctl"); else tabBtns[i].Background = Brushes.Transparent;
                tabBtns[i].Foreground = i == k ? (Brush)FindResource("Text") : (Brush)FindResource("Dim");
            }
            if (rightScroll != null) rightScroll.ScrollToTop();
        }

        static Grid KV(string k, TextBlock v)
        {
            Grid g = new Grid(); g.Margin = new Thickness(0, 2, 0, 2);
            g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(70) }); g.ColumnDefinitions.Add(new ColumnDefinition());
            TextBlock t = new TextBlock(); t.Text = k; t.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            v.TextTrimming = TextTrimming.CharacterEllipsis; Grid.SetColumn(v, 1);
            g.Children.Add(t); g.Children.Add(v);
            return g;
        }

        void BuildInspector()
        {
            // ---- selection
            insp.Children.Add(U.Header("Selection"));
            insp.Children.Add(KV("Name", selName));
            insp.Children.Add(KV("Size", selSize));
            insp.Children.Add(KV("Original", selOrig));
            insp.Children.Add(KV("Trimmed", selTrim));
            selPath.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); selPath.FontSize = 11; selPath.TextWrapping = TextWrapping.Wrap; selPath.Margin = new Thickness(0, 2, 0, 4);
            insp.Children.Add(selPath);
            sizeW = new NumBox(0, 1, 16384, true, delegate(double v) { SetSize((int)v, 0); });
            sizeH = new NumBox(0, 1, 16384, true, delegate(double v) { SetSize(0, (int)v); });
            sizeW.ToolTip = "Width in the sheet (px)"; sizeH.ToolTip = "Height in the sheet (px)";
            Grid sz = new Grid();
            sz.ColumnDefinitions.Add(new ColumnDefinition()); sz.ColumnDefinitions.Add(new ColumnDefinition()); sz.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            sizeH.Margin = new Thickness(4, 0, 0, 0); Grid.SetColumn(sizeH, 1);
            Button rs = U.Tool("", null, "Back to the original size (sheet Scale applies again)", delegate
            {
                foreach (SpriteItem it in SelectedSprites()) { it.TargetW = 0; it.TargetH = 0; }
                Changed(false);
            });
            rs.Padding = new Thickness(6, 4, 6, 4); rs.Margin = new Thickness(4, 0, 0, 0); Grid.SetColumn(rs, 2);
            sz.Children.Add(sizeW); sz.Children.Add(sizeH); sz.Children.Add(rs);
            insp.Children.Add(U.Row("Resize W / H", sz, "Final size of the selected sprites in the sheet. Overrides the sheet Scale for them."));
            lockAspect = U.Check("Keep aspect ratio", true, delegate(bool v) { }, "Changing W or H keeps each sprite's proportions");
            lockAspect.Margin = new Thickness(128, 0, 0, 4);
            insp.Children.Add(lockAspect);
            int[] maxes = { 16, 32, 64, 128, 256, 512, 1024, 2048, 4096 };
            string[] maxNames = new string[maxes.Length + 1]; maxNames[0] = "Original";
            for (int i = 0; i < maxes.Length; i++) maxNames[i + 1] = maxes[i].ToString();
            maxBox = U.Combo(maxNames, 0, delegate(int i)
            {
                if (inspLoading) return;
                foreach (SpriteItem it in SelectedSprites())
                {
                    if (it.RawW <= 0) continue;
                    if (i == 0) { it.TargetW = it.TargetH = 0; continue; }
                    int m = maxes[i - 1], big = Math.Max(it.RawW, it.RawH);
                    if (big <= m) { it.TargetW = it.TargetH = 0; continue; }   // like Unity: never enlarges
                    double k = (double)m / big;
                    it.TargetW = Math.Max(1, (int)Math.Round(it.RawW * k)); it.TargetH = Math.Max(1, (int)Math.Round(it.RawH * k));
                }
                Changed(false);
            });
            insp.Children.Add(U.Row("Max size", maxBox, "Like Unity's Max Size: shrinks the longest side to this value, keeps the aspect ratio, never enlarges"));
            string[] fl = new string[Img.FilterNames.Length + 1]; fl[0] = "Sheet default";
            Array.Copy(Img.FilterNames, 0, fl, 1, Img.FilterNames.Length);
            filterBox = U.Combo(fl, 0, delegate(int i)
            {
                if (inspLoading) return;
                foreach (SpriteItem it in SelectedSprites()) it.Filter = i - 1;
                Changed(false);
            });
            insp.Children.Add(U.Row("Resize filter", filterBox, "Point keeps hard pixel-art edges. Mitchell is Unity's default resize algorithm. Lanczos is the sharpest for painted art."));

            // ---- pivot & 9-slice
            insp.Children.Add(U.Header("Pivot & 9-Slice"));
            string[] piv = new string[11]; piv[0] = "Sheet default"; Array.Copy(Exporter.PivotNames, 0, piv, 1, 10);
            pivBox = U.Combo(piv, 0, delegate(int i)
            {
                if (inspLoading) return;
                foreach (SpriteItem it in SelectedSprites()) it.PivotMode = i - 1;
                pivRow.Visibility = i == 10 ? Visibility.Visible : Visibility.Collapsed;
                Changed(false);
            });
            insp.Children.Add(U.Row("Pivot", pivBox, "Unity pivot of the selected sprites. Ctrl+Click on the sheet to place a custom pivot."));
            pivX = new NumBox(0.5, -10, 10, false, delegate(double v) { if (inspLoading) return; foreach (SpriteItem it in SelectedSprites()) { it.PivotMode = 9; it.PivX = v; } Changed(false); });
            pivY = new NumBox(0.5, -10, 10, false, delegate(double v) { if (inspLoading) return; foreach (SpriteItem it in SelectedSprites()) { it.PivotMode = 9; it.PivY = v; } Changed(false); });
            pivRow = U.Row("Custom X / Y", Pair(pivX, pivY), "Pivot in the original image, 0..1, Y up (Unity convention)");
            pivRow.Visibility = Visibility.Collapsed;
            insp.Children.Add(pivRow);
            bL = Border9(0); bB = Border9(1); bR = Border9(2); bT = Border9(3);
            Grid bg = new Grid();
            string[] bn = { "L", "B", "R", "T" }; NumBox[] bs = { bL, bB, bR, bT };
            for (int i = 0; i < 4; i++)
            {
                bg.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto }); bg.ColumnDefinitions.Add(new ColumnDefinition());
                TextBlock t = new TextBlock(); t.Text = bn[i]; t.VerticalAlignment = VerticalAlignment.Center; t.Margin = new Thickness(i == 0 ? 0 : 6, 0, 4, 0); t.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
                Grid.SetColumn(t, i * 2); Grid.SetColumn(bs[i], i * 2 + 1); bg.Children.Add(t); bg.Children.Add(bs[i]);
            }
            insp.Children.Add(U.Row("9-Slice", bg, "Unity sprite border in source pixels. Or turn on 9-Slice above the sheet and drag the green lines. A sprite with a border is never trimmed."));

            // ---- frame timing & event
            insp.Children.Add(U.Header("Frame"));
            holdBox = new NumBox(1, 1, 120, true, delegate(double v) { if (inspLoading) return; foreach (SpriteItem it in SelectedSprites()) it.Hold = (int)v; Changed(false); });
            insp.Children.Add(U.Row("Hold (frames)", holdBox, "How many ticks this frame stays on screen — hold an impact frame for 3 instead of duplicating the PNG"));
            tabSprite.Children.Add(insp);
            tabSprite.Children.Add(cleanupPanel);
        }

        /// <summary>Sets the target size of every selected sprite. One of w/h may be 0 = derive (aspect lock) or keep.</summary>
        void SetSize(int w, int h)
        {
            if (inspLoading) return;
            bool keep = lockAspect.IsChecked == true;
            foreach (SpriteItem it in SelectedSprites())
            {
                if (it.RawW <= 0 || it.RawH <= 0) continue;
                int cw = it.TargetW > 0 ? it.TargetW : it.W, ch = it.TargetH > 0 ? it.TargetH : it.H;
                if (cw <= 0) cw = it.RawW; if (ch <= 0) ch = it.RawH;
                if (w > 0) { cw = w; if (keep) ch = Math.Max(1, (int)Math.Round(w * (double)it.RawH / it.RawW)); }
                if (h > 0) { ch = h; if (keep) cw = Math.Max(1, (int)Math.Round(h * (double)it.RawW / it.RawH)); }
                it.TargetW = cw; it.TargetH = ch;
            }
            Changed(false);
        }

        NumBox Border9(int side)
        {
            return new NumBox(0, 0, 8192, true, delegate(double v)
            {
                if (inspLoading) return;
                foreach (SpriteItem it in SelectedSprites())
                {
                    if (side == 0) it.BL = (int)v; else if (side == 1) it.BB = (int)v; else if (side == 2) it.BR = (int)v; else it.BT = (int)v;
                }
                Changed(false);
            });
        }

        static Grid Pair(FrameworkElement a, FrameworkElement b)
        {
            Grid g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition());
            b.Margin = new Thickness(4, 0, 0, 0); Grid.SetColumn(b, 1); g.Children.Add(a); g.Children.Add(b);
            return g;
        }

        // settings panels, rebuilt whenever a project is loaded
        void BuildSettings()
        {
            tabSheet.Children.Clear(); tabExport.Children.Clear(); cleanupPanel.Children.Clear();
            Settings s = P.S;
            StackPanel cur = cleanupPanel;
            Action<UIElement> add = delegate(UIElement e) { cur.Children.Add(e); };

            // ================= Sprite / Clip tab: cleanup & prep (whole project)
            TextBlock ch = U.Header("Cleanup & Prep  ·  all sprites"); cleanupHeader = ch; add(ch);
            Grid keyRow = new Grid(); keyRow.ColumnDefinitions.Add(new ColumnDefinition()); keyRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel keySw = new StackPanel(); keySw.Orientation = Orientation.Horizontal; Grid.SetColumn(keySw, 1);
            TextBox hex = new TextBox(); hex.Width = 74; hex.Text = "#" + s.KeyColor.ToString("X6"); hex.ToolTip = "Key colour (hex)";
            Action<int> setKey = delegate(int c) { P.S.KeyColor = c; hex.Text = "#" + c.ToString("X6"); Changed(false); };
            hex.LostKeyboardFocus += delegate
            {
                int c; string t = hex.Text.Trim().TrimStart('#');
                if (int.TryParse(t, System.Globalization.NumberStyles.HexNumber, null, out c) && t.Length == 6) { if (c != P.S.KeyColor) setKey(c); } else hex.Text = "#" + P.S.KeyColor.ToString("X6");
            };
            foreach (int c in new[] { 0xFF00FF, 0x00FF00, 0x0000FF, 0x000000, 0xFFFFFF })
            {
                int cc = c;
                keySw.Children.Add(Swatch(new SolidColorBrush(Color.FromRgb((byte)(c >> 16), (byte)(c >> 8), (byte)c)), "Key out #" + c.ToString("X6"), delegate { setKey(cc); }));
            }
            hex.Margin = new Thickness(6, 0, 0, 0); keySw.Children.Add(hex);
            CheckBox ck = U.Check("Chroma key", s.ChromaKey, delegate(bool v) { P.S.ChromaKey = v; Changed(false); }, "Removes a solid background colour (magenta, green screen …) from every sprite — for frames rendered or exported without alpha");
            keyRow.Children.Add(ck); keyRow.Children.Add(keySw);
            add(keyRow);
            add(U.SliderRow("Tolerance", s.KeyTolerance, 0, 100, "%", delegate(double v) { P.S.KeyTolerance = (int)v; Changed(false); }, "How far a colour may be from the key colour and still be removed"));
            add(U.SliderRow("Spill reduction", s.KeySpill, 0, 100, "%", delegate(double v) { P.S.KeySpill = (int)v; Changed(false); }, "Removes the key colour's tint from the edges that remain (pink / green fringes)"));
            add(U.Check("Trim transparent edges", s.Trim, delegate(bool v) { P.S.Trim = v; Changed(false); }, "Removes empty pixels around each sprite. The pivot is corrected so trimmed animation frames stay aligned in Unity."));
            add(U.SliderRow("Alpha threshold", s.AlphaThreshold, 0, 254, "", delegate(double v) { P.S.AlphaThreshold = (int)v; Changed(false); }, "Pixels with alpha at or below this count as empty when trimming"));
            add(U.SliderRow("Trim margin", s.TrimMargin, 0, 32, "", delegate(double v) { P.S.TrimMargin = (int)v; Changed(false); }, "Keep this many transparent pixels around trimmed sprites"));
            add(U.Row("Extrude", new NumBox(s.Extrude, 0, 16, true, delegate(double v) { P.S.Extrude = (int)v; Changed(false); }), "Repeats edge pixels outward. Stops seams and flicker in tilemaps and when the camera moves."));
            add(U.Row("Shape padding", new NumBox(s.Padding, 0, 64, true, delegate(double v) { P.S.Padding = (int)v; Changed(false); }), "Empty pixels between sprites (in addition to extrude)"));

            // ================= Packing tab
            cur = tabSheet;
            add(U.Header("Layout & order"));
            NumBox colsBox = new NumBox(s.GridCols > 0 ? s.GridCols : 5, 1, 1024, true, delegate(double v) { if (P.S.GridCols > 0) { P.S.GridCols = (int)v; Changed(false); } });
            NumBox rowsBox = new NumBox(s.GridRows > 0 ? s.GridRows : 4, 1, 1024, true, delegate(double v) { if (P.S.GridRows > 0) { P.S.GridRows = (int)v; Changed(false); } });
            colsBox.Width = rowsBox.Width = 72; colsBox.ToolTip = "Columns"; rowsBox.ToolTip = "Rows";
            TextBlock xs = new TextBlock(); xs.Text = "×"; xs.Margin = new Thickness(4, 0, 4, 0); xs.VerticalAlignment = VerticalAlignment.Center;
            StackPanel crp = new StackPanel(); crp.Orientation = Orientation.Horizontal; crp.Margin = new Thickness(4, 0, 0, 0);
            crp.Children.Add(colsBox); crp.Children.Add(xs); crp.Children.Add(rowsBox);
            int gm = s.GridCols > 0 && s.GridRows > 0 ? 3 : s.GridRows > 0 ? 2 : s.GridCols > 0 ? 1 : 0;
            Action<int> gridVis = delegate(int m)
            {
                crp.Visibility = m == 0 ? Visibility.Collapsed : Visibility.Visible;
                colsBox.Visibility = m == 1 || m == 3 ? Visibility.Visible : Visibility.Collapsed;
                rowsBox.Visibility = m == 2 || m == 3 ? Visibility.Visible : Visibility.Collapsed;
                xs.Visibility = m == 3 ? Visibility.Visible : Visibility.Collapsed;
            };
            gridVis(gm);
            ComboBox colsMode = U.Combo(new[] { "Auto (best fit)", "Columns", "Rows", "Columns × Rows" }, gm, delegate(int i)
            {
                P.S.GridCols = i == 1 || i == 3 ? (int)colsBox.Value : 0;
                P.S.GridRows = i == 2 || i == 3 ? (int)rowsBox.Value : 0;
                gridVis(i); Changed(false);
            });
            DockPanel colsDp = new DockPanel(); DockPanel.SetDock(crp, Dock.Right); colsDp.Children.Add(crp); colsDp.Children.Add(colsMode);
            Grid colsRow = U.Row("Grid", colsDp, "Auto tries every column count and keeps the smallest final sheet (with Force square, the best square). Columns: fixed columns, rows follow. Rows: fixed rows, columns follow. Columns × Rows: a fixed grid — extra frames go to the next sheet with Multipack.");
            colsRow.Visibility = s.Layout == 1 ? Visibility.Visible : Visibility.Collapsed;
            add(U.Row("Layout", U.Combo(new[] { "Packed (smallest sheet)", "Grid (frames in order)" }, s.Layout, delegate(int i) { P.S.Layout = i; colsRow.Visibility = i == 1 ? Visibility.Visible : Visibility.Collapsed; Changed(false); }),
                "Packed fits sprites as tightly as possible. Grid puts every frame in an equal cell, row by row in the order below (no trimming) — like a flipbook."));
            add(colsRow);
            add(U.Row("Order", U.Combo(new[] { "Name (1, 2 … 10)", "Name, reversed", "Date modified", "Date created", "Folder, then name", "Manual (drag in the list)" }, s.Order, delegate(int i)
            {
                if (i == 5 && P.ManualOrder.Count == 0) foreach (SpriteItem it in P.Sprites) P.ManualOrder.Add(it.Path);
                P.S.Order = i; Changed(true);
            }),
                "Order of the sprite list, of the grid cells and of the sprites in the Unity .meta. Name order reads numbers as numbers, so frame_2 comes before frame_10. Folder, then name goes folder by folder (A → Z) and sorts the files by name inside each folder. Manual: drag sprites in the list, or Alt+↑ / Alt+↓ (right-click for top / bottom) — moving a sprite switches to Manual automatically."));

            add(U.Header("Sheet"));
            int[] sizes = { 0, 256, 512, 1024, 2048, 4096, 8192, 16384 };
            int msel = Array.IndexOf(sizes, s.MaxSize); if (msel < 0) msel = 0;
            add(U.Row("Max size", U.Combo(Array.ConvertAll(sizes, delegate(int x) { return x == 0 ? "Auto (smallest standard size)" : x + " px"; }), msel, delegate(int i) { P.S.MaxSize = sizes[i]; Changed(false); }),
                "Auto picks the smallest standard sheet (256, 512, 1024, 2048 …) that fits all sprites, up to 8192. A fixed size is the largest sheet allowed; Multipack adds sheets beyond it."));
            add(U.Row("Size", U.Combo(new[] { "Power of 2", "Any size (tightest)", "Multiple of 4" }, s.SizeMode, delegate(int i) { P.S.SizeMode = i; Changed(false); }), "Power of 2 suits every platform and compression format. Multiple of 4 is enough for DXT/BC and ETC2 crunch."));
            add(U.Row("Algorithm", U.Combo(new[] { "MaxRects – best of all", "MaxRects – short side", "MaxRects – long side", "MaxRects – best area", "MaxRects – bottom left" }, s.Heuristic, delegate(int i) { P.S.Heuristic = i; Changed(false); }), "‘Best of all’ tries several sort orders and heuristics and keeps the smallest sheet"));
            add(U.Row("Border padding", new NumBox(s.BorderPadding, 0, 64, true, delegate(double v) { P.S.BorderPadding = (int)v; Changed(false); }), "Empty pixels along the sheet edges"));
            CheckBox rotBox = U.Check("Allow rotation", s.AllowRotation, delegate(bool v) { P.S.AllowRotation = v; Changed(false); },
                Exporter.RotationOk(s) ? "Turns sprites 90° when that packs tighter — " + Exporter.EngineName(s.Engine) + " reads rotated sprites."
                                       : "Not available for " + Exporter.EngineName(s.Engine) + ": its data can't describe rotated sprites. Works with Phaser 3, PixiJS and JSON.");
            rotBox.IsEnabled = Exporter.RotationOk(s);
            ToolTipService.SetShowOnDisabled(rotBox, true);
            add(rotBox);
            add(U.Check("Force square", s.ForceSquare, delegate(bool v) { P.S.ForceSquare = v; Changed(false); }, "Needed for PVRTC (old iOS)"));
            add(U.Row("Sheets", U.Combo(new[] { "One sheet (stop when full)", "Multipack (extra sheets when full)", "One sheet per folder" }, s.SheetPerFolder ? 2 : s.Multipack ? 1 : 0,
                delegate(int i) { P.S.SheetPerFolder = i == 2; P.S.Multipack = i != 0; Changed(false); }),
                "One sheet per folder: every dropped folder / sub-folder (each clip) is packed on its own sheet named after it, e.g. SpriteSheet_Idle.png, SpriteSheet_Run.png. A folder too big for one sheet still gets extra pages."));

            add(U.Header("Scale"));
            add(U.Row("Scale (all)", new NumBox(s.Scale, 0.05, 4, false, delegate(double v) { P.S.Scale = v; Changed(false); }), "Resize all sprites, e.g. 0.5 for a half-resolution (SD) sheet. Per-sprite size in the Sprite / Clip tab."));
            add(U.Row("Resize filter", U.Combo(Img.FilterNames, s.Resize, delegate(int i) { P.S.Resize = i; Changed(false); }), "Used when sprites are scaled or resized. Point = pixel art, Mitchell = Unity's default, Lanczos = sharpest."));

            add(U.Header("Sprites"));
            add(U.Check("Detect identical sprites (alias)", s.Aliases, delegate(bool v) { P.S.Aliases = v; Changed(false); }, "Pixel-identical frames are stored once and share the same rect"));
            add(U.Check("Prefix sub-folder names", s.PrependFolder, delegate(bool v) { P.S.PrependFolder = v; Changed(true); }, "hero/run/01.png becomes hero_run_01 instead of 01"));

            add(U.Header("Normal maps (2D lights)"));
            add(U.Check("Pack matching normal maps", s.PackNormals, delegate(bool v) { P.S.PackNormals = v; Changed(true); }, "hero_01_n.png next to hero_01.png is packed into a second sheet with the identical layout and linked as the _NormalMap secondary texture for URP 2D lights"));
            TextBox suf = new TextBox(); suf.Text = s.NormalSuffix;
            suf.LostKeyboardFocus += delegate { if (suf.Text != P.S.NormalSuffix) { P.S.NormalSuffix = suf.Text.Trim(); Changed(true); } };
            add(U.Row("Suffix", suf, "File-name ending that marks a normal map"));

            // ================= Export & Unity tab
            cur = tabExport;
            // ---- engine: decides the data files and which options below are shown
            int eng = s.Engine;
            add(U.Header("Engine"));
            Grid engRow = new Grid(); engRow.ColumnDefinitions.Add(new ColumnDefinition()); engRow.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            StackPanel engInfo = new StackPanel(); engInfo.Orientation = Orientation.Horizontal;
            engInfo.Children.Add(U.EngineIcon(eng, 34));
            StackPanel engTxt = new StackPanel(); engTxt.Margin = new Thickness(10, 0, 0, 0); engTxt.VerticalAlignment = VerticalAlignment.Center;
            TextBlock en = new TextBlock(); en.Text = Exporter.EngineName(eng); en.FontWeight = FontWeights.SemiBold; en.FontSize = 14; engTxt.Children.Add(en);
            TextBlock ew = new TextBlock(); ew.Text = "Writes: " + Exporter.EngineFilesText(s); ew.FontSize = 11; ew.TextWrapping = TextWrapping.Wrap; ew.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); engTxt.Children.Add(ew);
            engInfo.Children.Add(engTxt); engRow.Children.Add(engInfo);
            Button engChange = new Button(); engChange.Content = "Change…"; engChange.Padding = new Thickness(10, 3, 10, 3); engChange.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(engChange, 1);
            engChange.Click += delegate { EnginePicker(engChange); };
            engChange.ToolTip = "Pick an engine — its best settings are applied automatically";
            engRow.Children.Add(engChange);
            add(engRow);

            add(U.Header("My profiles"));
            List<string> saved = SavedProfiles();
            ComboBox prof = new ComboBox();
            foreach (string sp in saved) { StackPanel l = new StackPanel(); l.Orientation = Orientation.Horizontal; l.Children.Add(U.Glyph("\uE734", 13)); TextBlock lt = new TextBlock(); lt.Text = sp; lt.Margin = new Thickness(8, 0, 0, 0); l.Children.Add(lt); prof.Items.Add(l); }
            if (saved.Count == 0) { prof.Items.Add("(none saved yet)"); prof.IsEnabled = false; }
            prof.SelectedIndex = 0;
            Button apply = new Button(); apply.Content = "Apply"; apply.Padding = new Thickness(12, 3, 12, 3); apply.Margin = new Thickness(4, 0, 0, 0); apply.IsEnabled = saved.Count > 0;
            apply.Click += delegate { if (prof.SelectedIndex >= 0 && saved.Count > 0) LoadUserProfile(saved[prof.SelectedIndex]); };
            DockPanel pd = new DockPanel(); DockPanel.SetDock(apply, Dock.Right); pd.Children.Add(apply); pd.Children.Add(prof);
            add(U.Row("Profile", pd, "Your saved settings (engine, packing, cleanup and export). Picking an engine already applies its best settings — save your own tweaks here."));
            StackPanel pb = new StackPanel(); pb.Orientation = Orientation.Horizontal; pb.Margin = new Thickness(128, 2, 0, 0);
            Button save = new Button(); save.Content = "Save current as…"; save.Padding = new Thickness(10, 3, 10, 3);
            save.Click += delegate
            {
                string n = U.Prompt(this, "Save profile", "Name for this profile (engine, packing, cleanup and export settings):", "My profile");
                if (string.IsNullOrWhiteSpace(n)) return;
                SaveUserProfile(n.Trim()); BuildSettings(); SetStatus("Profile saved: " + n.Trim());
            };
            Button reset = new Button(); reset.Content = "Reset to best for " + Exporter.EngineName(eng); reset.Padding = new Thickness(10, 3, 10, 3); reset.Margin = new Thickness(4, 0, 0, 0);
            reset.Click += delegate { SetEngine(P.S.Engine); };
            Button del = new Button(); del.Content = "Delete"; del.Padding = new Thickness(10, 3, 10, 3); del.Margin = new Thickness(4, 0, 0, 0); del.IsEnabled = saved.Count > 0;
            del.ToolTip = "Delete the selected saved profile";
            del.Click += delegate
            {
                if (saved.Count == 0) return;
                string n = saved[prof.SelectedIndex];
                if (U.Ask(this, "Delete profile", "Delete the profile \"" + n + "\"?", "Delete", null) != 0) return;
                try { File.Delete(ProfilePath(n)); } catch { }
                BuildSettings();
            };
            pb.Children.Add(save); pb.Children.Add(del);
            add(pb);
            StackPanel pr = new StackPanel(); pr.Orientation = Orientation.Horizontal; pr.Margin = new Thickness(128, 4, 0, 0); reset.Margin = new Thickness(0); pr.Children.Add(reset); add(pr);

            add(U.Header("Output"));
            TextBox outBox = new TextBox(); outBox.Text = s.OutputDir; outBox.ToolTip = "Folder the sheet is published to — normally inside your game project (" + EngineFolderHint() + ")";
            outBox.LostKeyboardFocus += delegate { if (outBox.Text != P.S.OutputDir) { P.S.OutputDir = outBox.Text.Trim(); Changed(true); } };
            Button browse = new Button(); browse.Content = "…"; browse.Padding = new Thickness(8, 2, 8, 2); browse.Margin = new Thickness(4, 0, 0, 0);
            browse.Click += delegate { string d = PickFolder("Output folder (" + EngineFolderHint() + ")", P.S.OutputDir); if (d != null) { outBox.Text = d; P.S.OutputDir = d; Changed(true); } };
            DockPanel od = new DockPanel(); DockPanel.SetDock(browse, Dock.Right); od.Children.Add(browse); od.Children.Add(outBox);
            add(U.Row("Folder", od, null));
            TextBox nameBox = new TextBox(); nameBox.Text = s.SheetName;
            nameBox.LostKeyboardFocus += delegate { string v = nameBox.Text.Trim(); if (v.Length == 0) v = "SpriteSheet"; if (v != P.S.SheetName) { P.S.SheetName = v; Changed(false); } };
            add(U.Row("Sheet name", nameBox, "File name of the sheet and its data files. Multipack pages get _0, _1 … appended."));
            add(U.Check("Auto-publish when sprites change", s.AutoPublish, delegate(bool v) { P.S.AutoPublish = v; Changed(false); }, "Watches the source folders; when you save a sprite the sheet is repacked and published straight into your game project"));

            Action<string> note = delegate(string text)
            {
                TextBlock t = new TextBlock(); t.Text = text; t.TextWrapping = TextWrapping.Wrap; t.FontSize = 11; t.Margin = new Thickness(0, 4, 0, 2);
                t.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); add(t);
            };
            Action refreshEng = delegate { UpdateExportsText(); ew.Text = "Writes: " + Exporter.EngineFilesText(P.S); };
            add(U.Header(Exporter.EngineName(eng) + " data"));
            if (eng == 0)
            {
                add(U.Check("Unity .meta (sprites sliced, pivots, borders)", s.ExportMeta, delegate(bool v) { P.S.ExportMeta = v; refreshEng(); Changed(false); }, "Writes the TextureImporter .meta so Unity imports the PNG as Multiple sprites, already sliced. The GUID is kept between publishes, so references in your scenes survive."));
                add(U.Check("Unity animation clips (.anim)", s.ExportAnim, delegate(bool v) { P.S.ExportAnim = v; refreshEng(); Changed(false); }, "Every clip becomes an AnimationClip next to the sheet, with its frame events. Needs the .meta export."));
                add(U.Check("Animator Controller (.controller)", s.ExportController, delegate(bool v) { P.S.ExportController = v; refreshEng(); Changed(false); },
                    "A ready-to-use Animator Controller: one state per clip, a Trigger parameter per clip (Any State → clip); clips that don't loop return to Idle (or the first clip)."));
                add(U.Check("Also JSON data (hash)", s.ExportJson, delegate(bool v) { P.S.ExportJson = v; refreshEng(); Changed(false); }, "TexturePacker-style JSON next to the sheet, for your own tools"));
            }
            else if (eng == 1)
            {
                add(U.Check("SpriteFrames (.tres) with every clip", s.GodotFrames, delegate(bool v) { P.S.GodotFrames = v; refreshEng(); Changed(false); },
                    "One SpriteFrames resource: an animation per clip with its FPS, loop and frame holds (frame duration). Drag it onto an AnimatedSprite2D. Trimmed frames keep their alignment (AtlasTexture margin)."));
                add(U.Check("AtlasTexture per sprite (_atlas folder)", s.GodotAtlas, delegate(bool v) { P.S.GodotAtlas = v; refreshEng(); Changed(false); }, "A small .tres per sprite — use packed icons and UI pieces as normal textures (TextureRect, buttons, Sprite2D)."));
                note("Publish inside your Godot project: paths become res:// automatically (project.godot is found above the output folder). Pixel art: set the texture filter to Nearest on the node or in Project Settings.");
            }
            else if (eng == 2)
            {
                add(U.Check("Animations JSON", s.PhaserAnims, delegate(bool v) { P.S.PhaserAnims = v; refreshEng(); Changed(false); }, "Every clip with frame rate, repeat, frame holds and ping-pong (yoyo)."));
                note("One sheet:  this.load.atlas('" + s.SheetName + "', '" + s.SheetName + ".png', '" + s.SheetName + ".json');   Multipack:  this.load.multiatlas('" + s.SheetName + "', '" + s.SheetName + ".json');\nThen  this.load.animation('" + s.SheetName + "_anims', '" + s.SheetName + "_anims.json');  and  sprite.play('Run').");
            }
            else if (eng == 3)
            {
                add(U.Check("Animations in the spritesheet JSON", s.PixiAnims, delegate(bool v) { P.S.PixiAnims = v; refreshEng(); Changed(false); }, "sheet.animations['Run'] gives the frames for new AnimatedSprite(...). Frame holds repeat the frame. Pivots become each texture's default anchor."));
                note("const sheet = await Assets.load('" + s.SheetName + ".json');   Multipack pages are linked (related_multi_packs) and load together.");
            }
            else if (eng == 4)
            {
                add(U.Check("Strip image per clip (_stripN)", s.GmStrips, delegate(bool v) { P.S.GmStrips = v; refreshEng(); Changed(false); },
                    "Each clip becomes Sheet_Clip_stripN.png — drag it into GameMaker and it is cut into N frames automatically. Frames keep their full size, aligned bottom-centre; frame holds repeat the frame."));
                add(U.Check("Also the packed sheet", s.GmSheet, delegate(bool v) { P.S.GmSheet = v; refreshEng(); Changed(false); }, "Writes the normal packed sheet as well"));
                note("Set each sprite's origin (e.g. Bottom Centre) and speed in GameMaker — the strip name carries the frame count only.");
            }
            else if (eng == 6) note("Writes a cocos2d plist (format 3) per sheet. Load it with  SpriteFrameCache::getInstance()->addSpriteFramesWithFile(\"" + s.SheetName + ".plist\");  frame names end in .png.");
            else if (eng == 7)
            {
                add(U.Row("Filter", U.Combo(new[] { "Nearest (pixel art)", "Linear" }, s.FilterMode == 0 ? 0 : 1, delegate(int i) { P.S.FilterMode = i == 0 ? 0 : 1; Changed(false); }), "Written into the .atlas"));
                note("One .atlas for all pages: new TextureAtlas(\"" + s.SheetName + ".atlas\"). run_01, run_02 … become region \"run\" with index 1, 2 …, so atlas.findRegions(\"run\") gives the animation. 9-slice borders are written as split.");
            }
            else if (eng == 8)
            {
                add(U.Row("Filter", U.Combo(new[] { "Nearest (pixel art)", "Linear" }, s.FilterMode == 0 ? 0 : 1, delegate(int i) { P.S.FilterMode = i == 0 ? 0 : 1; Changed(false); }), "Written into the .atlas"));
                note("A Spine texture atlas: region names are the sprite names (use Prefix sub-folder names for folder paths). Import it next to your skeleton data.");
            }
            else if (eng == 9) note("Only the PNG sheet is written. Grid layout gives evenly spaced frames that any engine can cut by cell size.");
            else if (eng >= 12)
            {
                string[] tips = {
                    "Import the .paper2dsprites file in Unreal (it is TexturePacker-style JSON): Paper2D creates a sprite per frame. Make flipbooks from the sprites of each clip.",
                    "One Lua module per sheet: local info = require(\"" + s.SheetName + "\"); graphics.newImageSheet(\"" + s.SheetName + ".png\", info:getSheet()); display.newSprite(sheet, info.sequences). Clips become sequences with time, loop and bounce.",
                    "A plist (format 3) per sheet: drag it with the PNG into Cocos Creator's assets — every frame becomes a SpriteFrame.",
                    "A plist (format 2) for older cocos2d / cocos2d-x versions.",
                    "TexturePacker JSON array, read by MonoGame.Extended's texture atlas loader.",
                    "Sparrow XML: FlxAtlasFrames.fromSparrow(\"" + s.SheetName + ".png\", \"" + s.SheetName + ".xml\").",
                    "Sparrow XML for OpenFL / Starling tools.",
                    "Starling TextureAtlas XML with trim (frameX/Y) and pivots: new TextureAtlas(texture, xml).",
                    "TexturePacker JSON hash: melonJS TextureAtlas reads it directly.",
                    "LayaAir .atlas (JSON): Laya.loader.load(\"" + s.SheetName + ".atlas\").",
                    "PlayCanvas texture atlas frames: rect (y from bottom), pivot and 9-slice border — assign to atlas.frames.",
                    "One Lua table for all sheets: frames (newQuad values, trim offsets, pivots) and animations (fps, loop, frames, durations).",
                    "A CSS class per sprite:  <span class=\"" + s.SheetName.ToLowerInvariant() + " " + s.SheetName.ToLowerInvariant() + "-NAME\"></span>.",
                    "Retina: the PNG is drawn at half size — pack 2× art (Scale 1) for sharp HiDPI screens.",
                    "Plist with frame, offset, sourceColorRect and sourceSize for your iOS loader.",
                    "CEGUI imageset (version 2): an Image per sprite with its trim offset.",
                    "One ResourceDictionary: an ImageBrush per sprite — Background=\"{StaticResource name}\" in NoesisGUI or WPF.",
                    "\"<sheet> subimages.txt\" next to the PNG: LoadImage + LoadSubImage(image, \"name\").",
                    "Mapbox sprite JSON (pixelRatio 1)." };
                note(tips[Math.Min(tips.Length - 1, eng - 12)]);
            }
            else
            {
                add(U.Check("Clips file (" + s.SheetName + "_clips.json)", s.DataClips, delegate(bool v) { P.S.DataClips = v; refreshEng(); Changed(false); }, "Every clip with FPS, loop, each frame's sheet, duration (seconds) and frame events — for your own runtime."));
                note(eng == 11 ? "Sparrow / Starling TextureAtlas XML with trim (frameX/frameY) and pivots — HaxeFlixel, OpenFL, Starling, Phaser atlasXML …" : "TexturePacker-compatible JSON " + (eng == 10 ? "array" : "hash") + " with trim, rotation, pivots and 9-slice borders.");
            }

            if (eng == 0 || eng == 2 || eng == 3 || IsGenericEngine(eng))
            {
                add(U.Header(eng == 0 ? "Unity import" : "Pivot"));
                if (eng == 0) add(U.Row("Pixels per unit", new NumBox(s.PPU, 1, 10000, true, delegate(double v) { P.S.PPU = (int)v; Changed(false); }), null));
                NumBox dx = new NumBox(s.PivotX, -10, 10, false, delegate(double v) { P.S.PivotX = v; Changed(false); });
                NumBox dy = new NumBox(s.PivotY, -10, 10, false, delegate(double v) { P.S.PivotY = v; Changed(false); });
                Grid dRow = U.Row("Custom X / Y", Pair(dx, dy), "Default pivot, 0..1, Y up");
                dRow.Visibility = s.Pivot == 9 ? Visibility.Visible : Visibility.Collapsed;
                add(U.Row("Default pivot", U.Combo(Exporter.PivotNames, s.Pivot, delegate(int i) { P.S.Pivot = i; dRow.Visibility = i == 9 ? Visibility.Visible : Visibility.Collapsed; Changed(false); }), "Bottom is usual for characters standing on the ground"));
                add(dRow);
            }
            if (eng == 0)
            {
            add(U.Row("Filter mode", U.Combo(new[] { "Point (pixel art)", "Bilinear", "Trilinear" }, s.FilterMode, delegate(int i) { P.S.FilterMode = i; Changed(false); }), "Written into the Unity .meta"));
            add(U.Row("Mesh type", U.Combo(new[] { "Full rect", "Tight" }, s.MeshType, delegate(int i) { P.S.MeshType = i; Changed(false); }), "Tight follows the sprite shape (less overdraw). Full rect is needed for tiling / 9-slice draw modes."));
            Grid ovRow = U.Row("Max vertices", new NumBox(s.OutlineVerts, 4, 16, true, delegate(double v) { P.S.OutlineVerts = (int)v; Changed(false); }), "Fewer vertices = cheaper mesh, a little more transparent area");
            ovRow.Visibility = s.OutlineMode == 1 ? Visibility.Visible : Visibility.Collapsed;
            add(U.Row("Sprite outline", U.Combo(new[] { "Unity default", "Convex, few vertices (less overdraw)" }, s.OutlineMode, delegate(int i) { P.S.OutlineMode = i; ovRow.Visibility = i == 1 ? Visibility.Visible : Visibility.Collapsed; Changed(false); }),
                "Convex writes a tight custom outline (it always contains every visible pixel and stays inside the sprite) into the .meta. With Mesh type Tight it cuts GPU overdraw on big UI / VFX sprites."));
            add(ovRow);
            // ---- collider (physics shape)
            add(U.Header("Collider (physics shape)"));
            StackPanel tightOpts = new StackPanel();
            tightOpts.Children.Add(U.SliderRow("Detail", s.PhysTol, 0.25, 8, " px", delegate(double v) { P.S.PhysTol = Math.Round(v * 4) / 4; Changed(false); },
                "Largest distance the collider may cut from the true edge. Lower = more vertices, closer fit."));
            tightOpts.Children.Add(U.SliderRow("Alpha threshold", s.PhysAlpha, 0, 254, "", delegate(double v) { P.S.PhysAlpha = (int)v; Changed(false); }, "Pixels more transparent than this are not solid (soft glows / shadows stay out of the collider)"));
            tightOpts.Children.Add(U.Row("Ignore pieces under", new NumBox(s.PhysMinArea, 0, 100000, true, delegate(double v) { P.S.PhysMinArea = (int)v; Changed(false); }), "Area in pixels — drops specks and tiny islands"));
            tightOpts.Children.Add(U.Check("Keep holes", s.PhysHoles, delegate(bool v) { P.S.PhysHoles = v; Changed(false); }, "Rings, arches and gaps inside a shape stay open in the collider"));
            tightOpts.Visibility = s.PhysMode == 2 ? Visibility.Visible : Visibility.Collapsed;
            add(U.Row("Physics shape", U.Combo(new[] { "Unity default (made on import)", "Same as sprite outline (convex)", "Tight (follows the shape)" }, s.PhysMode, delegate(int i)
            {
                P.S.PhysMode = i; tightOpts.Visibility = i == 2 ? Visibility.Visible : Visibility.Collapsed; Changed(false);
            }), "Written into the .meta as each sprite's Custom Physics Shape: add a PolygonCollider2D to a sprite and it uses this. Tight traces every visible piece and its holes along the pixels, then simplifies. Shown in green on the sheet when Outlines is on."));
            add(tightOpts);
            Grid crq = U.Row("Crunch quality", new NumBox(s.CrunchQuality, 0, 100, true, delegate(double v) { P.S.CrunchQuality = (int)v; Changed(false); }), null);
            crq.Visibility = s.Crunch ? Visibility.Visible : Visibility.Collapsed;
            int[] uc = { 0, 3, 1, 2 };
            add(U.Row("Compression", U.Combo(new[] { "None", "Low quality", "Normal quality", "High quality" }, Array.IndexOf(uc, s.UnityCompression), delegate(int i) { P.S.UnityCompression = uc[i]; Changed(false); }),
                "This sets the BUILD size: Unity re-compresses the texture for each platform no matter how the PNG is stored. Written into the .meta."));
            add(U.Check("Crunch compression", s.Crunch, delegate(bool v) { P.S.Crunch = v; crq.Visibility = v ? Visibility.Visible : Visibility.Collapsed; Changed(false); }, "Much smaller builds and downloads; slight quality loss. Written into the .meta."));
            add(crq);
            }

            add(U.Header("Animation clips"));
            add(U.Row("Clips from", U.Combo(new[] { "Sub-folders (else names)", "File names (run_01 …)" }, s.ClipMode, delegate(int i) { P.S.ClipMode = i; clipsSig = null; Changed(false); }),
                "Folders: every dropped folder becomes a clip named after it, and each sub-folder (Idle/, Run/, Attack/) its own clip. Loose images group by name (run_01, run_02 …)."));
            add(U.Row("Default FPS", new NumBox(s.AnimFps, 1, 120, true, delegate(double v) { P.S.AnimFps = (int)v; UpdateAnimTimer(); Changed(false); }), "Used by clips whose FPS is 0"));
            add(U.Check("Loop new clips", s.AnimLoop, delegate(bool v) { P.S.AnimLoop = v; Changed(false); }, null));
            add(U.Check("Back and forth (ping-pong)", s.PingPong, delegate(bool v) { P.S.PingPong = v; Changed(false); },
                "Plays to the end, then backwards, then forwards again — hides a bad loop seam. Grid layout: the reversed frames are added to the sheet. Packed layout: only the Unity clip plays back and forth."));
            add(clipsPanel); clipsSig = null;

            add(U.Header("Texture"));
            Grid colRow = U.Row("Colours", new NumBox(s.PngColors, 2, 256, true, delegate(double v) { P.S.PngColors = (int)v; Changed(false); }), "Palette size for PNG-8");
            CheckBox dith = U.Check("Dithering (hides banding on gradients)", s.PngDither, delegate(bool v) { P.S.PngDither = v; Changed(false); }, null);
            Grid pngRow = U.Row("Png compression", U.Combo(new[] { "Standard", "Smaller (lossless, slower)" }, s.PngMode == 1 ? 1 : 0, delegate(int i) { P.S.PngMode = i; Changed(false); }),
                "Lossless — every pixel kept. zopflipng.exe next to AnimSheet.exe is used when present.");
            Grid qRow = U.Row("Quality", new NumBox(s.JpgQuality, 1, 100, true, delegate(double v) { P.S.JpgQuality = (int)v; Changed(false); }), "JPG / lossy WebP quality (1–100)");
            CheckBox wl = U.Check("Lossless WebP", s.WebpLossless, delegate(bool v) { P.S.WebpLossless = v; qRow.Visibility = v ? Visibility.Collapsed : Visibility.Visible; Changed(false); }, "WebP is written with ffmpeg");
            Grid ddsRow = U.Row("DDS compression", U.Combo(Tex.DdsNames, s.DdsMode, delegate(int i) { P.S.DdsMode = i; Changed(false); }), "BC1 / BC3 are GPU block-compressed (4 / 8 bits per pixel). Uncompressed uses the pixel format below.");
            Action texVis = delegate
            {
                int f = P.S.TexFormat;
                pngRow.Visibility = f == 0 ? Visibility.Visible : Visibility.Collapsed;
                colRow.Visibility = dith.Visibility = f == 1 ? Visibility.Visible : Visibility.Collapsed;
                wl.Visibility = f == 9 ? Visibility.Visible : Visibility.Collapsed;
                qRow.Visibility = f == 5 || (f == 9 && !P.S.WebpLossless) ? Visibility.Visible : Visibility.Collapsed;
                ddsRow.Visibility = f == 11 ? Visibility.Visible : Visibility.Collapsed;
            };
            if (s.TexFormat == 0 && s.PngMode == 2) s.TexFormat = 1;
            add(U.Row("Texture format", U.Combo(Tex.FormatNames, s.TexFormat, delegate(int i)
            {
                P.S.TexFormat = i; if (i == 1) P.S.PngMode = 2; else if (P.S.PngMode == 2) P.S.PngMode = 0;
                texVis(); refreshEng(); Changed(false);
            }), "File type of the sheet. Data files point at it automatically. PVR / PVR.gz / PVR.ccz (cocos2d), KTX and DDS store the pixel format below directly; WebP needs ffmpeg. Normal maps and GameMaker strips stay PNG."));
            add(pngRow); add(colRow); add(dith); add(wl); add(qRow); add(ddsRow);
            add(U.Row("Pixel format", U.Combo(Tex.PixelNames, s.PixelFormat, delegate(int i) { P.S.PixelFormat = i; Changed(false); }),
                "Colour depth of the texture. 4444 / 5551 / 565 save memory on mobile; PVR, KTX and DDS store them natively, other formats keep the reduced colours. ALPHA keeps only transparency; ALPHA_INTENSITY stores grey + alpha."));
            add(U.Check("Dither reduced pixel formats", s.PixDither, delegate(bool v) { P.S.PixDither = v; Changed(false); }, "Hides banding when the pixel format has fewer bits (4444, 5551, 565)"));
            add(U.Row("Transparency", U.Combo(Tex.AlphaNames, s.AlphaMode, delegate(int i)
            {
                P.S.AlphaMode = i; P.S.AlphaBleed = i == 2; P.S.Premultiply = i == 3; Changed(false);
            }), "Keep: pixels as they are. Clear: colour of fully transparent pixels set to black. Reduce border artifacts: invisible pixels take their neighbours' colour (no dark halos with filtering / mipmaps). Premultiply: for premultiplied-alpha shaders. Discard: no alpha channel."));
            texVis();

            add(U.Header("Command line"));
            TextBox cli = new TextBox(); cli.IsReadOnly = true; cli.Text = CliCommand(); cli.FontFamily = new FontFamily("Cascadia Mono, Consolas");
            cli.FontSize = 11; cli.ToolTip = "Repack and publish without opening the window — for build scripts and git hooks. Exit code 0 = OK.";
            Button cp = new Button(); cp.Content = "Copy"; cp.Padding = new Thickness(10, 2, 10, 2); cp.Margin = new Thickness(4, 0, 0, 0); cp.Click += delegate { CopyCli(); };
            DockPanel cd = new DockPanel(); DockPanel.SetDock(cp, Dock.Right); cd.Children.Add(cp); cd.Children.Add(cli);
            add(cd);
            TextBlock cn = new TextBlock(); cn.Text = "Save the project first. In a .bat or git hook it waits for the build; in an interactive Command Prompt use  start /wait."; cn.TextWrapping = TextWrapping.Wrap; cn.FontSize = 11; cn.Margin = new Thickness(0, 4, 0, 0);
            cn.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); add(cn);
            UpdateExportsText();
        }

        /// <summary>Every engine in picker order (popular, then generic).</summary>
        internal static readonly int[] AllEngines = Concat(Exporter.PopularEngines, Exporter.GenericEngines);
        static int[] Concat(int[] a, int[] b) { int[] r = new int[a.Length + b.Length]; a.CopyTo(r, 0); b.CopyTo(r, a.Length); return r; }
        static bool IsGenericEngine(int id) { return Exporter.IsGeneric(id); }

        string EngineFolderHint()
        {
            switch (P.S.Engine) { case 0: return "inside your Unity Assets folder"; case 1: return "inside your Godot project"; case 4: return "anywhere — drag the strips into GameMaker"; default: return "inside your game project"; }
        }

        /// <summary>Recommended settings for an engine (engine id from Exporter.EngineNames); also used by the command line.</summary>
        internal static void ProfileTo(Settings s, int id, int spriteCount)
        {
            s.Engine = id; s.AlphaBleed = true; s.Premultiply = false; s.AlphaMode = 2; s.BorderPadding = 0;
            if (id == 0)
            {   // Unity: sliced .meta, clips, controller, tight meshes
                s.Layout = 0; s.Trim = true; s.Extrude = 1; s.Padding = 2; s.SizeMode = 0; s.Aliases = true; s.AllowRotation = false;
                s.ExportMeta = true; s.ExportAnim = true; s.ExportController = true; s.ExportJson = false;
                s.MeshType = 1; s.OutlineMode = 1; s.OutlineVerts = 8; s.UnityCompression = 1;
            }
            else if (id == 9)
            {   // sheet only: an even grid any engine can cut by cell size
                s.Layout = 1; s.GridCols = 0; s.Extrude = 0; s.Padding = 0; s.SizeMode = 1; s.ForceSquare = false; s.AllowRotation = false;
            }
            else
            {   // trimmed, packed, shared by the other engines
                s.Layout = 0; s.Trim = true; s.Extrude = 0; s.Padding = 2; s.SizeMode = 0; s.Aliases = true;
                s.AllowRotation = Exporter.RotationOk(s);
                if (id == 1) { s.GodotFrames = true; s.Extrude = 1; }
                else if (id == 2) s.PhaserAnims = true;
                else if (id == 3) s.PixiAnims = true;
                else if (id == 4) { s.GmStrips = true; s.GmSheet = false; s.Aliases = false; }
                else if (Exporter.IsGeneric(id)) s.DataClips = true;
            }
            // texture: lossless RGBA8888 with alpha bleeding suits almost every engine
            s.TexFormat = 0; s.PixelFormat = 0; s.AlphaMode = 2; s.AlphaBleed = true; s.Premultiply = false; s.PixDither = true;
            if (s.PngMode == 2) s.PngMode = 0;
            if (id == 2 || id == 3 || id == 20 || id == 21 || id == 22 || id == 24 || id == 25 || id == 30) s.PngMode = 1;   // web: smaller lossless PNG for downloads
            if (id == 6 || id == 15)
            {   // cocos2d-x / Axmol: PVR + zlib (.pvr.ccz), premultiplied alpha — the setup cocos loads fastest
                s.TexFormat = 4; s.AlphaMode = 3; s.AlphaBleed = false; s.Premultiply = true;
            }
        }

        void ApplyProfile(int i)
        {
            ProfileTo(P.S, i, P.Sprites.Count);
            BuildSettings(); LoadClipPanel();
            Changed(false);
            SetStatus("Profile applied: " + Exporter.EngineName(i) + " (recommended)");
        }

        internal static string ProfileDir { get { return Path.Combine(AppDir, "Profiles"); } }
        internal static string ProfilePath(string name)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) name = name.Replace(c, '_');
            return Path.Combine(ProfileDir, name + ".json");
        }

        static List<string> SavedProfiles()
        {
            List<string> r = new List<string>();
            try { if (Directory.Exists(ProfileDir)) foreach (string f in Directory.GetFiles(ProfileDir, "*.json")) r.Add(Path.GetFileNameWithoutExtension(f)); } catch { }
            r.Sort(Project.Natural);
            return r;
        }

        void SaveUserProfile(string name)
        {
            try
            {
                Directory.CreateDirectory(ProfileDir);
                Dictionary<string, object> d = P.S.ToDict();
                d.Remove("OutputDir"); d.Remove("SheetName");
                File.WriteAllText(ProfilePath(name), new System.Web.Script.Serialization.JavaScriptSerializer().Serialize(d));
            }
            catch (Exception ex) { U.Info(this, "Save profile", "Could not save the profile:\n" + ex.Message); }
        }

        void LoadUserProfile(string name)
        {
            try
            {
                Dictionary<string, object> d = new System.Web.Script.Serialization.JavaScriptSerializer().Deserialize<Dictionary<string, object>>(File.ReadAllText(ProfilePath(name)));
                d.Remove("OutputDir"); d.Remove("SheetName");
                P.S.FromDict(d);
                BuildSettings(); Changed(true);
                SetStatus("Profile applied: " + name);
            }
            catch (Exception ex) { U.Info(this, "Profile", "Could not load the profile:\n" + ex.Message); }
        }

        string CliCommand()
        {
            string exe = System.Reflection.Assembly.GetExecutingAssembly().Location;
            return "\"" + exe + "\" --build \"" + (P.FilePath ?? "project.animsheet") + "\"";   // more: AnimSheet.exe --help
        }

        void CopyCli()
        {
            try { Clipboard.SetText(CliCommand()); SetStatus("Command copied" + (P.FilePath == null ? " — save the project first so the path is real" : "")); } catch { }
        }

        void UpdateExportsText()
        {
            stExports.Text = Exporter.EngineName(P.S.Engine) + ": " + Exporter.EngineFilesText(P.S);
            if (engineBtn != null)
            {
                StackPanel c = U.EngineLabel(P.S.Engine, 18, Exporter.EngineName(P.S.Engine));
                TextBlock ar = U.Glyph("\uE70D", 9); ar.Margin = new Thickness(8, 1, 0, 0); ar.VerticalAlignment = VerticalAlignment.Center; c.Children.Add(ar);
                engineBtn.Content = c;
                pubBtn.ToolTip = "Write the sheet and the " + Exporter.EngineName(P.S.Engine) + " files (" + Exporter.EngineFilesText(P.S) + ") to the output folder (Ctrl+P)";
            }
        }

        Button engineBtn, pubBtn;

        /// <summary>Engine list like TexturePacker's: search box, then popular, generic and all (A → Z) — every row with its icon.</summary>
        void EnginePicker(FrameworkElement anchor)
        {
            Popup pop = new Popup(); pop.PlacementTarget = anchor; pop.Placement = PlacementMode.Bottom; pop.StaysOpen = false; pop.AllowsTransparency = true;
            Border frame = new Border(); frame.CornerRadius = new CornerRadius(8); frame.Padding = new Thickness(6); frame.Width = 430; frame.BorderThickness = new Thickness(1);
            frame.SetResourceReference(Border.BackgroundProperty, "Panel"); frame.SetResourceReference(Border.BorderBrushProperty, "Line");
            DockPanel dp = new DockPanel();
            TextBox search = new TextBox(); search.Margin = new Thickness(2, 2, 2, 6); search.ToolTip = "Search engines and formats"; DockPanel.SetDock(search, Dock.Top);
            dp.Children.Add(search);
            StackPanel rows = new StackPanel();
            ScrollViewer sv = new ScrollViewer(); sv.MaxHeight = 520; sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto; sv.Content = rows;
            dp.Children.Add(sv); frame.Child = dp; pop.Child = frame;
            Action<string> head = delegate(string t)
            {
                TextBlock h = new TextBlock(); h.Text = t; h.FontSize = 10.5; h.FontWeight = FontWeights.SemiBold; h.Margin = new Thickness(8, 10, 0, 4);
                h.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); rows.Children.Add(h);
            };
            Action<int> row = delegate(int id)
            {   // flat list row: icon · name · files (left aligned, hover highlight, current engine marked)
                bool cur = id == P.S.Engine;
                Border x = new Border(); x.CornerRadius = new CornerRadius(5); x.Padding = new Thickness(6, 4, 8, 4); x.Margin = new Thickness(0, 0, 4, 1); x.Cursor = Cursors.Hand;
                x.Background = cur ? (Brush)FindResource("Line") : Brushes.Transparent;
                Grid g = new Grid();
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                g.ColumnDefinitions.Add(new ColumnDefinition());
                FrameworkElement ic = U.EngineIcon(id, 24); g.Children.Add(ic);
                TextBlock n = new TextBlock(); n.Text = Exporter.EngineName(id); n.VerticalAlignment = VerticalAlignment.Center; n.Margin = new Thickness(10, 0, 0, 0);
                if (cur) n.FontWeight = FontWeights.SemiBold;
                Grid.SetColumn(n, 1); g.Children.Add(n);
                TextBlock w = new TextBlock(); w.Text = Exporter.EngineFilesText(WithEngine(id)); w.FontSize = 10.5; w.Margin = new Thickness(10, 1, 0, 0);
                w.VerticalAlignment = VerticalAlignment.Center; w.HorizontalAlignment = HorizontalAlignment.Right; w.TextTrimming = TextTrimming.CharacterEllipsis;
                w.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); Grid.SetColumn(w, 2); g.Children.Add(w);
                x.Child = g; x.ToolTip = Exporter.EngineName(id) + " — writes " + Exporter.EngineFilesText(WithEngine(id));
                x.MouseEnter += delegate { if (!cur) x.Background = (Brush)FindResource("Line"); };
                x.MouseLeave += delegate { if (!cur) x.Background = Brushes.Transparent; };
                int k = id;
                x.MouseLeftButtonUp += delegate { pop.IsOpen = false; SetEngine(k); };
                rows.Children.Add(x);
            };
            Action fill = delegate
            {
                rows.Children.Clear();
                string q = search.Text.Trim().ToLowerInvariant();
                if (q.Length > 0)
                {
                    foreach (int id in Exporter.AllSorted()) if (Exporter.EngineName(id).ToLowerInvariant().Contains(q) || Exporter.EngineFilesText(WithEngine(id)).ToLowerInvariant().Contains(q)) row(id);
                    if (rows.Children.Count == 0) head("NOTHING FOUND");
                    return;
                }
                head("POPULAR"); foreach (int id in Exporter.PopularEngines) row(id);
                head("GENERIC"); foreach (int id in Exporter.GenericEngines) row(id);
                head("ALL"); foreach (int id in Exporter.AllSorted()) row(id);
            };
            search.TextChanged += delegate { fill(); };
            fill();
            pop.Opened += delegate { search.Focus(); };
            pop.IsOpen = true;
        }

        Settings WithEngine(int id) { Settings c = P.S.Clone(); c.Engine = id; return c; }

        /// <summary>Switches engine and applies its best settings (packing + export). Sprites, pivots, clips, folders, output and sheet name stay.</summary>
        void SetEngine(int id)
        {
            ProfileTo(P.S, id, P.Sprites.Count);
            BuildSettings(); LoadClipPanel();
            Changed(false);
            SetStatus("Engine: " + Exporter.EngineName(id) + " — best settings applied · Publish writes " + Exporter.EngineFilesText(P.S));
        }

        // ------------------------------------------------------------------ project

        void LoadProject(Project p)
        {
            P = p;
            P.Rescan();
            list.ItemsSource = P.Sprites;
            ICollectionView gv = CollectionViewSource.GetDefaultView(P.Sprites);
            gv.GroupDescriptions.Clear(); gv.GroupDescriptions.Add(new PropertyGroupDescription("Clip"));
            ApplyFilter();
            BuildSettings();
            RefreshSources();
            Watch();
            animView.ClearCache();
            dirty = false; publishPending = false; last = null;
            view.S = P.S;
            view.SetPage(null, true);
            pageBox.Items.Clear();
            UpdateTitle();
            UpdateAnimTimer();
            OnSelection();
            RequestPack();
        }

        void NewProject() { if (!ConfirmDiscard()) return; LoadProject(new Project()); }

        void OpenDialog()
        {
            if (!ConfirmDiscard()) return;
            Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog();
            d.Filter = "AnimSheet project (*.animsheet)|*.animsheet";
            if (d.ShowDialog(this) == true) OpenProject(d.FileName);
        }

        void OpenProject(string path)
        {
            try { LoadProject(Project.Load(path)); Remember(path); }
            catch (Exception ex) { U.Info(this, "AnimSheet", "Could not open the project:\n" + ex.Message); }
        }

        bool SaveProject(bool saveAs)
        {
            string path = P.FilePath;
            if (saveAs || path == null)
            {
                Microsoft.Win32.SaveFileDialog d = new Microsoft.Win32.SaveFileDialog();
                d.Filter = "AnimSheet project (*.animsheet)|*.animsheet"; d.FileName = P.S.SheetName + ".animsheet";
                if (d.ShowDialog(this) != true) return false;
                path = d.FileName;
            }
            try { P.Save(path); dirty = false; UpdateTitle(); Remember(path); SetStatus("Project saved"); return true; }
            catch (Exception ex) { U.Info(this, "AnimSheet", "Could not save:\n" + ex.Message); return false; }
        }

        static void Remember(string path)
        {
            try { Directory.CreateDirectory(AppDir); File.WriteAllText(Path.Combine(AppDir, "last.txt"), path); } catch { }
        }

        bool ConfirmDiscard()
        {
            if (!dirty || (P.Folders.Count == 0 && P.Files.Count == 0)) return true;
            int r = U.Ask(this, "AnimSheet", "Save changes to this project first?", "Save", "Don't save");
            if (r == 2) return false;
            if (r == 0) return SaveProject(false);
            return true;
        }

        void OnClosing(object s, CancelEventArgs e) { if (!ConfirmDiscard()) e.Cancel = true; }

        void UpdateTitle()
        {
            string n = P.FilePath != null ? Path.GetFileNameWithoutExtension(P.FilePath) : "Untitled";
            Title = n + (dirty ? " •" : "") + " — AnimSheet";
        }

        void Changed(bool rescan)
        {
            dirty = true; publishPending = true; UpdateTitle();
            if (rescan) { P.Rescan(); RefreshList(); Watch(); }
            RequestPack();
        }

        // ------------------------------------------------------------------ sources

        void AddPaths(IEnumerable<string> paths)
        {
            bool any = false;
            foreach (string raw in paths)
            {
                string p = raw;
                if (File.Exists(p) && (Media.IsVideo(p) || Media.IsAnimatedGif(p))) { ImportMedia(p); continue; }
                if (p.EndsWith(".animsheet", StringComparison.OrdinalIgnoreCase) && File.Exists(p))
                {
                    if (ConfirmDiscard()) OpenProject(p);
                    return;
                }
                if (Directory.Exists(p))
                {
                    p = Path.GetFullPath(p).TrimEnd('\\');
                    if (!P.Folders.Contains(p, StringComparer.OrdinalIgnoreCase)) { P.Folders.Add(p); any = true; }
                }
                else if (File.Exists(p) && Project.IsImage(p))
                {
                    if (!P.Files.Contains(p, StringComparer.OrdinalIgnoreCase)) { P.Files.Add(p); any = true; }
                    P.Excluded.Remove(p);
                }
            }
            if (!any) return;
            RefreshSources();
            view.Fit();
            Changed(true);
        }

        void RefreshSources() { countText.Text = P.Sprites.Count.ToString(); }

        void AddFolderDialog() { string d = PickFolder("Folder with sprite images", null); if (d != null) AddPaths(new[] { d }); }

        // ------------------------------------------------------------------ video / GIF

        string Ffmpeg()
        {
            string f = Media.FindFfmpeg();
            if (f != null) return f;
            if (U.Ask(this, "ffmpeg needed", "Video import and GIF / WebM export use ffmpeg.exe, which was not found next to AnimSheet, in GameAudioBalancer, Video Utilities or on the PATH.\n\nLocate ffmpeg.exe now?", "Locate…", null) != 0) return null;
            Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog(); d.Filter = "ffmpeg.exe|ffmpeg.exe"; d.Title = "Locate ffmpeg.exe";
            if (d.ShowDialog(this) != true) return null;
            Media.RememberFfmpeg(d.FileName);
            return d.FileName;
        }

        void ImportMediaDialog()
        {
            Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog();
            d.Filter = "Video or GIF|*.gif;*.mp4;*.webm;*.mov;*.avi;*.mkv;*.m4v";
            if (d.ShowDialog(this) == true) ImportMedia(d.FileName);
        }

        void ImportMedia(string file)
        {
            bool gif = file.EndsWith(".gif", StringComparison.OrdinalIgnoreCase);
            string stem = Path.GetFileNameWithoutExtension(file);
            Window w = new Window(); U.Style(w);
            w.Title = "Import " + Path.GetFileName(file); w.Owner = this; w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            w.Width = 480; w.SizeToContent = SizeToContent.Height; w.ResizeMode = ResizeMode.NoResize; w.ShowInTaskbar = false;
            StackPanel sp = new StackPanel(); sp.Margin = new Thickness(22);
            TextBlock t = new TextBlock(); t.TextWrapping = TextWrapping.Wrap; t.Margin = new Thickness(0, 0, 0, 10);
            t.Text = "The frames are saved as PNG files in a folder and added to the project as one clip.";
            sp.Children.Add(t);
            NumBox fps = new NumBox(gif ? 0 : 12, 0, 120, true, null);
            sp.Children.Add(U.Row("Frames per second", fps, "0 = keep every frame of the file. Lower values take fewer frames (a 60 fps video at 12 keeps every 5th frame)."));
            NumBox mw = new NumBox(0, 0, 8192, true, null);
            sp.Children.Add(U.Row("Max width", mw, "0 = original size. Larger frames are scaled down (Lanczos)."));
            TextBox outBox = new TextBox(); outBox.Text = Path.Combine(Path.GetDirectoryName(file), stem + "_frames");
            sp.Children.Add(U.Row("Save frames to", outBox, null));
            StackPanel btns = new StackPanel(); btns.Orientation = Orientation.Horizontal; btns.HorizontalAlignment = HorizontalAlignment.Right; btns.Margin = new Thickness(0, 16, 0, 0);
            bool go = false;
            Button ok = new Button(); ok.Content = "Extract frames"; ok.Style = (Style)FindResource("AccentBtn"); ok.IsDefault = true; ok.Click += delegate { go = true; w.Close(); };
            Button c = new Button(); c.Content = "Cancel"; c.IsCancel = true; c.Padding = new Thickness(14, 6, 14, 6); c.Click += delegate { w.Close(); };
            btns.Children.Add(ok); btns.Children.Add(c); sp.Children.Add(btns);
            w.Content = sp; w.ShowDialog();
            if (!go) return;
            double f = fps.Value; int maxW = (int)mw.Value; string dir = outBox.Text.Trim();
            string ff = null;
            if (!gif || f > 0 || maxW > 0) { ff = Ffmpeg(); if (ff == null) return; }
            SetStatus("Extracting frames from " + Path.GetFileName(file) + "…");
            Task.Factory.StartNew(delegate { return Media.Extract(file, dir, f, maxW, ff); }).ContinueWith(delegate(Task<int> tk)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (tk.IsFaulted) { Exception ex = tk.Exception.InnerException ?? tk.Exception; SetStatus("⚠ Import failed"); U.Info(this, "Import", "Could not extract the frames:\n" + ex.Message); return; }
                    SetStatus(tk.Result + " frames extracted from " + Path.GetFileName(file));
                    AddPaths(new[] { dir });
                }));
            });
        }

        void ExportPreview()
        {
            if (animFrames == null || animFrames.Count == 0) { U.Info(this, "Export preview", "There is no animation to export yet — add frames first."); return; }
            string ff = Ffmpeg(); if (ff == null) return;
            Microsoft.Win32.SaveFileDialog d = new Microsoft.Win32.SaveFileDialog();
            d.Filter = "Animated GIF (Discord, web)|*.gif|WebM with transparency|*.webm|MP4 (devlogs, social)|*.mp4";
            d.FileName = (animKey ?? P.S.SheetName) + "_preview";
            if (d.ShowDialog(this) != true) return;
            List<SpriteItem> frames = new List<SpriteItem>(animFrames);
            int big = 0; foreach (SpriteItem fr in frames) big = Math.Max(big, Math.Max(fr.W, fr.H));
            int scale = big <= 0 ? 1 : Math.Max(1, Math.Min(4, 256 / big));
            Color? back = null;
            if (animView.Backdrop is SolidColorBrush) back = ((SolidColorBrush)animView.Backdrop).Color;
            if (back == null && d.FileName.EndsWith(".mp4", StringComparison.OrdinalIgnoreCase)) back = AnimBgColors[2];
            Settings s = P.S.Clone(); double fps = ClipFps(); bool loop = animKey == null || P.Clip(animKey).Loop; string outFile = d.FileName;
            SetStatus("Rendering preview…");
            Task.Factory.StartNew(delegate { Media.ExportPreview(frames, s, fps, loop, back, scale, outFile, ff); }).ContinueWith(delegate(Task tk)
            {
                Dispatcher.BeginInvoke(new Action(delegate
                {
                    if (tk.IsFaulted) { Exception ex = tk.Exception.InnerException ?? tk.Exception; SetStatus("⚠ Preview export failed"); U.Info(this, "Export preview", ex.Message); return; }
                    SetStatus("Preview saved: " + outFile);
                    ShowInFolder(outFile);
                }));
            });
        }

        void AddFilesDialog()
        {
            Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog();
            d.Filter = "Images|*.png;*.tga;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff"; d.Multiselect = true;
            if (d.ShowDialog(this) == true) AddPaths(d.FileNames);
        }

        string PickFolder(string desc, string start)
        {
            using (WF.FolderBrowserDialog d = new WF.FolderBrowserDialog())
            {
                d.Description = desc; d.ShowNewFolderButton = true;
                if (!string.IsNullOrEmpty(start) && Directory.Exists(start)) d.SelectedPath = start;
                return d.ShowDialog() == WF.DialogResult.OK ? d.SelectedPath : null;
            }
        }

        void Watch()
        {
            foreach (FileSystemWatcher w in watchers) { w.EnableRaisingEvents = false; w.Dispose(); }
            watchers.Clear();
            List<string> dirs = new List<string>(P.Folders);
            foreach (string f in P.Files) { string d = Path.GetDirectoryName(f); if (!dirs.Contains(d, StringComparer.OrdinalIgnoreCase)) dirs.Add(d); }
            foreach (string d in dirs)
            {
                if (!Directory.Exists(d)) continue;
                try
                {
                    FileSystemWatcher w = new FileSystemWatcher(d);
                    w.IncludeSubdirectories = P.Folders.Contains(d, StringComparer.OrdinalIgnoreCase);
                    w.NotifyFilter = NotifyFilters.FileName | NotifyFilters.DirectoryName | NotifyFilters.LastWrite | NotifyFilters.Size;
                    FileSystemEventHandler h = delegate(object s, FileSystemEventArgs e)
                    {
                        string ext = Path.GetExtension(e.FullPath);
                        if (ext.Length > 0 && !Project.IsImage(e.FullPath)) return;
                        Dispatcher.BeginInvoke(new Action(delegate { scanTimer.Stop(); scanTimer.Start(); }));
                    };
                    w.Changed += h; w.Created += h; w.Deleted += h;
                    w.Renamed += delegate(object s, RenamedEventArgs e) { h(s, e); };
                    w.EnableRaisingEvents = true;
                    watchers.Add(w);
                }
                catch { }
            }
        }

        void RefreshList()
        {
            countText.Text = P.Sprites.Count.ToString();
            ApplyFilter();
        }

        void ApplyFilter()
        {
            ICollectionView cv = CollectionViewSource.GetDefaultView(P.Sprites);
            string q = search.Text.Trim();
            int f = listFilter;
            cv.Filter = q.Length == 0 && f == 0 ? null : (Predicate<object>)delegate(object o)
            {
                SpriteItem it = (SpriteItem)o;
                if (q.Length > 0 && it.Name.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0 && it.Clip.IndexOf(q, StringComparison.OrdinalIgnoreCase) < 0) return false;
                if (f == 1) return it.Events.Count > 0;
                if (f == 2) return it.TargetW > 0 || it.Filter >= 0;
                if (f == 3) return it.Clip == "Sprites (no clip)";
                return true;
            };
            countText.Text = P.Sprites.Count.ToString();
        }

        // ------------------------------------------------------------------ packing

        void RequestPack() { packTimer.Stop(); packTimer.Start(); }

        void StartPack()
        {
            if (packing) { packAgain = true; return; }
            packing = true; packAgain = false;
            ApplyFolderCfg();
            SpriteItem[] arr = P.Sprites.ToArray();
            Settings s = P.S.Clone();
            if (arr.Length > 0) SetStatus("Packing " + arr.Length + " sprites…");
            packWatch.Restart();
            Task.Factory.StartNew(delegate { return Job.Run(arr, s); }).ContinueWith(delegate(Task<PackResult> t)
            {
                Dispatcher.BeginInvoke(new Action(delegate { OnPacked(t.Result); }));
            });
        }

        void OnPacked(PackResult r)
        {
            packing = false;
            packWatch.Stop();
            last = r;
            foreach (SpriteItem it in P.Sprites)
            {
                if (it.Error != null) it.Info = "⚠ " + it.Error;
                else if (it.Raw == null) it.Info = "";
                else if (it.AliasOf != null) it.Info = "duplicate of " + it.AliasOf.Name;
                else
                {
                    string inf = it.W + "×" + it.H + (it.TargetW > 0 && (it.W != it.RawW || it.H != it.RawH) ? " (from " + it.RawW + "×" + it.RawH + ")" : "");
                    if (it.TW != it.W || it.TH != it.H) inf += "  →  " + it.TW + "×" + it.TH;
                    if (it.NPx != null) inf += "  · normal";
                    if (it.Rot) inf += "  · rotated";
                    if (it.Placed && r.Pages.Count > 1) inf += "  · page " + (it.Page + 1);
                    it.Info = inf;
                }
            }
            int keep = pageBox.SelectedIndex;
            pageBox.Items.Clear();
            for (int i = 0; i < r.Pages.Count; i++)
                pageBox.Items.Add((r.Pages[i].Name != null ? r.Pages[i].Name + "  ·  " : r.Pages.Count > 1 ? "Page " + (i + 1) + "  ·  " : "") + r.Pages[i].W + " × " + r.Pages[i].H);
            pageBox.SelectedIndex = r.Pages.Count == 0 ? -1 : Math.Max(0, Math.Min(keep, r.Pages.Count - 1));
            ShowPage(false);

            long used = 0, area = 0;
            foreach (Page p in r.Pages) { used += p.Used; area += (long)p.W * p.H; }
            stSprites.Text = r.Count + " sprites" + (r.AliasCount > 0 ? " (" + r.AliasCount + " shared)" : "");
            stSheet.Text = r.Pages.Count == 0 ? "no sheet" : r.Pages.Count == 1 ? "1 sheet " + r.Pages[0].W + "×" + r.Pages[0].H : r.Pages.Count + " sheets";
            stFill.Text = (area > 0 ? Math.Round(100.0 * used / area) : 0) + "% filled";
            stTime.Text = "Packed in " + packWatch.ElapsedMilliseconds + " ms";
            UpdateExportsText();
            if (r.Error != null) SetStatus("⚠ " + r.Error);
            else if (r.Count == 0) SetStatus(P.Sprites.Count == 0 ? "Drop folders, images, GIFs or videos here to start." : "No sprites could be loaded.");
            else if (r.Hints.Count > 0) { SetStatus("💡 " + r.Hints[0]); status.ToolTip = string.Join("\n", r.Hints); }
            else if (status.Text.StartsWith("Packing") || status.Text.StartsWith("⚠") || status.Text.StartsWith("💡")) SetStatus("");
            warnText.Text = r.Warnings.Count > 0 ? "⚠ " + r.Warnings.Count + " warning" + (r.Warnings.Count == 1 ? "" : "s") : "";
            warnText.ToolTip = r.Warnings.Count > 0 ? string.Join("\n", r.Warnings.Take(30)) : null;
            countText.Text = P.Sprites.Count.ToString();
            animView.ClearCache();
            UpdateClipInfo();
            RefreshFolders(false);
            LoadInspector();
            LoadAnim();
            RefreshClips();

            if (packAgain) { StartPack(); return; }
            if (publishAfterPack) { publishAfterPack = false; Publish(false); return; }
            if (publishPending && P.S.AutoPublish && r.Error == null && r.Pages.Count > 0 && !string.IsNullOrEmpty(P.S.OutputDir)) Publish(true);
        }

        void ShowPage(bool fit)
        {
            Page p = last != null && pageBox.SelectedIndex >= 0 && pageBox.SelectedIndex < last.Pages.Count ? last.Pages[pageBox.SelectedIndex] : null;
            view.S = last != null ? last.S : P.S;
            view.SetPage(p, fit);
        }

        void Publish(bool auto)
        {
            if (last == null || packing || packTimer.IsEnabled) { if (!auto) { RequestPack(); SetStatus("Still packing — try again in a moment."); } return; }
            if (last.Error != null || last.Pages.Count == 0) { if (!auto) U.Info(this, "Publish", last.Error ?? "There is nothing to publish yet — add sprites first."); return; }
            if (string.IsNullOrEmpty(P.S.OutputDir))
            {
                string d = PickFolder("Where should the sheet go? Pick a folder inside your Unity project's Assets folder.", null);
                if (d == null) return;
                P.S.OutputDir = d; BuildSettings();
                publishAfterPack = true;
                Changed(true);   // repack once with the new folder, then OnPacked publishes
                return;
            }
            try
            {
                List<string> files = Exporter.Publish(last, new Dictionary<string, ClipCfg>(P.Clips, StringComparer.OrdinalIgnoreCase));
                publishPending = false;
                openOut.Visibility = Visibility.Visible;
                int png = 0, anim = 0, ctl = 0, json = 0, other = 0;
                foreach (string f in files)
                {
                    string e = Path.GetExtension(f).ToLowerInvariant();
                    if (e == ".png") png++; else if (e == ".anim") anim++; else if (e == ".controller") ctl++; else if (e == ".json") json++; else if (e != ".meta") other++;
                }
                List<string> parts = new List<string>();
                parts.Add(png + " PNG" + (P.S.Engine == 0 && P.S.ExportMeta ? " + .meta" : ""));
                if (other > 0) parts.Add(other + " " + Exporter.EngineName(P.S.Engine) + " file" + (other == 1 ? "" : "s"));
                if (anim > 0) parts.Add(anim + " clip" + (anim == 1 ? "" : "s") + " (.anim)");
                if (ctl > 0) parts.Add("Animator Controller");
                if (json > 0) parts.Add("JSON");
                SetStatus((auto ? "Auto-published " : "Published ") + string.Join(", ", parts) + " → " + P.S.OutputDir + "  ·  " + DateTime.Now.ToString("HH:mm:ss"));
                if (P.S.Engine != 0) warnText.Text = "";
                else if (P.S.ExportAnim && !P.S.ExportMeta) warnText.Text = "⚠ Clips need the Unity .meta export turned on";
                else if (P.S.ExportAnim && anim == 0) warnText.Text = "⚠ No clips found — use a sub-folder per animation or names like run_01, run_02";
                else warnText.Text = "";
            }
            catch (Exception ex) { SetStatus("⚠ Publish failed: " + ex.Message); if (!auto) U.Info(this, "Publish", "Publish failed:\n" + ex.Message); }
        }

        void SetBackdrop(int i, bool save)
        {
            i = Math.Max(0, Math.Min(BgNames.Length - 1, i));
            Brush b = null;
            if (i > 0) { b = new SolidColorBrush(BgColors[i]); b.Freeze(); }
            view.Backdrop = b; view.InvalidateVisual();
            for (int k = 0; k < sheetSwatches.Count; k++) sheetSwatches[k].BorderBrush = k == i ? (Brush)FindResource("Accent") : (Brush)FindResource("Line");
            if (save) try { Directory.CreateDirectory(AppDir); File.WriteAllText(Path.Combine(AppDir, "background.txt"), i.ToString()); } catch { }
        }

        void SetStatus(string s) { status.Text = s; }

        // ------------------------------------------------------------------ selection, inspector, animation

        SpriteItem ItemAt(object source)
        {
            DependencyObject d = source as DependencyObject;
            while (d != null && !(d is ListBoxItem)) d = d is Visual || d is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetParent(d) : LogicalTreeHelper.GetParent(d);
            ListBoxItem it = d as ListBoxItem;
            return it == null ? null : it.DataContext as SpriteItem;
        }

        /// <summary>Manual order: moves sprites before / after a target, or by step (-1 up, +1 down, -2 top, +2 bottom). Switches Order to Manual.</summary>
        void MoveSprites(List<SpriteItem> moving, SpriteItem target, bool after, int step)
        {
            if (moving.Count == 0) return;
            if (P.S.Order != 5) { P.ManualOrder.Clear(); P.S.Order = 5; BuildSettings(); }
            List<string> order = new List<string>();
            foreach (SpriteItem it in P.Sprites) order.Add(it.Path);
            HashSet<string> mv = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            foreach (SpriteItem it in moving) mv.Add(it.Path);
            List<string> picked = order.FindAll(delegate(string x) { return mv.Contains(x); });
            int first = order.FindIndex(delegate(string x) { return mv.Contains(x); });
            int last = order.FindLastIndex(delegate(string x) { return mv.Contains(x); });
            order.RemoveAll(delegate(string x) { return mv.Contains(x); });
            int at;
            if (target != null)
            {
                at = order.FindIndex(delegate(string x) { return string.Equals(x, target.Path, StringComparison.OrdinalIgnoreCase); });
                if (at < 0) at = order.Count; else if (after) at++;
            }
            else if (step == -2) at = 0;
            else if (step == 2) at = order.Count;
            else if (step == -1) at = Math.Max(0, first - 1);
            else if (step == 1) at = Math.Min(order.Count, last - picked.Count + 2);
            else at = order.Count;
            order.InsertRange(Math.Max(0, Math.Min(order.Count, at)), picked);
            P.ManualOrder = order;
            Changed(true);
            list.SelectedItems.Clear();
            foreach (SpriteItem it in P.Sprites) if (mv.Contains(it.Path)) list.SelectedItems.Add(it);
            if (list.SelectedItem != null) list.ScrollIntoView(list.SelectedItem);
            SetStatus("Order: Manual — moved " + picked.Count + " sprite" + (picked.Count == 1 ? "" : "s"));
        }

        List<SpriteItem> SelectedSprites() { return list.SelectedItems.Cast<SpriteItem>().ToList(); }

        void OnSelection()
        {
            SpriteItem it = list.SelectedItem as SpriteItem;
            view.Selected = it;
            if (it != null && it.Placed && last != null && it.Page != pageBox.SelectedIndex && it.Page < pageBox.Items.Count) pageBox.SelectedIndex = it.Page;
            view.InvalidateVisual();
            LoadInspector();
            LoadAnim();
        }

        void LoadInspector()
        {
            List<SpriteItem> sel = SelectedSprites();
            SpriteItem it = list.SelectedItem as SpriteItem;
            insp.IsEnabled = it != null;
            inspLoading = true;
            if (it == null)
            {
                selName.Text = "Nothing selected"; selSize.Text = selOrig.Text = selTrim.Text = "—"; selPath.Text = "Click a sprite in the list, on the sheet or in the timeline.";
                pivBox.SelectedIndex = 0; pivRow.Visibility = Visibility.Collapsed;
            }
            else
            {
                selName.Text = sel.Count > 1 ? sel.Count + " sprites selected  (showing " + it.Name + ")" : it.Name;
                selName.ToolTip = it.Name;
                selSize.Text = it.W + " × " + it.H + " px" + (it.TargetW > 0 ? "   (resized)" : "") + (it.Rot ? "   rotated" : "");
                selOrig.Text = it.RawW + " × " + it.RawH + " px";
                selTrim.Text = it.TW != it.W || it.TH != it.H ? it.TW + " × " + it.TH + " px   offset " + it.TX + ", " + it.TY : "not trimmed";
                string info = it.Path;
                if (it.Placed) info += "\nSheet rect " + it.X + ", " + it.Y + (last != null && last.Pages.Count > 1 ? "  ·  page " + (it.Page + 1) : "");
                if (it.NormalPath != null) info += "\nNormal map: " + Path.GetFileName(it.NormalPath);
                selPath.Text = info;
                pivBox.SelectedIndex = it.PivotMode + 1;
                pivRow.Visibility = it.PivotMode == 9 ? Visibility.Visible : Visibility.Collapsed;
                pivX.Value = it.PivX; pivY.Value = it.PivY;
                filterBox.SelectedIndex = it.Filter + 1;
                holdBox.Value = it.Hold;
                int big = Math.Max(it.TargetW > 0 ? it.TargetW : it.RawW, it.TargetH > 0 ? it.TargetH : it.RawH), mi = 0;
                if (it.TargetW > 0) { int[] mx = { 16, 32, 64, 128, 256, 512, 1024, 2048, 4096 }; int ix = Array.IndexOf(mx, big); mi = ix >= 0 ? ix + 1 : -1; }
                maxBox.SelectedIndex = mi;
                sizeW.Value = it.TargetW > 0 ? it.TargetW : it.W; sizeH.Value = it.TargetH > 0 ? it.TargetH : it.H;
                bL.Value = it.BL; bB.Value = it.BB; bR.Value = it.BR; bT.Value = it.BT;
            }
            inspLoading = false;
        }

        void LoadAnim()
        {
            SpriteItem it = list.SelectedItem as SpriteItem;
            int keep = animIndex;
            List<SpriteItem> frames = null; string key = null;
            Dictionary<string, List<SpriteItem>> groups = Exporter.Groups(P.Sprites, P.S.ClipMode);
            if (it == null && P.Sprites.Count > 0)
            {
                int best = int.MaxValue;
                foreach (KeyValuePair<string, List<SpriteItem>> g in groups)
                {
                    int at = P.Sprites.IndexOf(g.Value[0]);
                    if (at >= 0 && at < best) { best = at; frames = g.Value; key = g.Key; }
                }
                if (frames == null) frames = new List<SpriteItem>(P.Sprites);
            }
            else if (it != null)
            {
                foreach (KeyValuePair<string, List<SpriteItem>> g in groups)
                    if (g.Value.Contains(it)) { frames = g.Value; key = g.Key; break; }
                if (frames == null) frames = new List<SpriteItem> { it };
            }
            animBase = frames; animKey = key;
            animFrameKeys = null;
            List<string> keys = new List<string>(groups.Keys); keys.Sort(Project.Natural);
            List<string> play = null;
            if (playScope == 2 && keys.Count > 1) play = keys;
            else if (playScope == 1)
            {
                HashSet<string> picked = new HashSet<string>();
                foreach (object o in list.SelectedItems) { SpriteItem si = o as SpriteItem; if (si == null) continue; foreach (KeyValuePair<string, List<SpriteItem>> g in groups) if (g.Value.Contains(si)) picked.Add(g.Key); }
                if (picked.Count > 1) play = keys.FindAll(delegate(string k) { return picked.Contains(k); });
            }
            if (play != null)
            {   // play across clips: each clip in turn (with its own FPS and ping-pong), then loop the whole sequence
                animFrames = new List<SpriteItem>(); animFrameKeys = new List<string>(); animBase = new List<SpriteItem>();
                foreach (string k in play)
                {
                    List<SpriteItem> g = groups[k]; animBase.AddRange(g);
                    List<SpriteItem> seq = new List<SpriteItem>(g);
                    if (P.S.PingPong && seq.Count > 2) for (int q = seq.Count - 2; q >= 1; q--) seq.Add(seq[q]);
                    foreach (SpriteItem f in seq) { animFrames.Add(f); animFrameKeys.Add(k); }
                }
                if (animKey == null) animKey = play[0];
            }
            else
            {
                animFrames = frames == null ? null : new List<SpriteItem>(frames);
                if (animFrames != null && P.S.PingPong && animFrames.Count > 2)
                    for (int k = animFrames.Count - 2; k >= 1; k--) animFrames.Add(animFrames[k]);
            }
            if (animFrames != null)
            {
                int i = it != null ? animFrames.IndexOf(it) : -1;
                animIndex = i >= 0 ? i : (keep < animFrames.Count ? keep : 0);
            }
            BuildTimeline();
            LoadClipPanel();
            holdLeft = 0;
            StepAnim(0);
            UpdateAnimTimer();
        }

        void BuildTimeline()
        {
            timeline.Children.Clear();
            tlTitle.Text = ("Timeline" + (animFrameKeys != null ? " – " + (playScope == 2 ? "all clips" : "selected clips") + " in turn" : animKey != null ? " – " + animKey : "")).ToUpperInvariant();
            if (animBase == null || animBase.Count == 0) return;
            int n = 0;
            foreach (SpriteItem f in animBase)
            {
                SpriteItem fr = f; n++;
                StackPanel col = new StackPanel(); col.Margin = new Thickness(0, 0, 4, 0);
                Grid g = new Grid(); g.Width = 52; g.Height = 52;
                Image im = new Image(); im.Source = f.Thumb as ImageSource; im.Margin = new Thickness(4); RenderOptions.SetBitmapScalingMode(im, BitmapScalingMode.HighQuality);
                g.Children.Add(im);
                if (f.Hold > 1)
                {
                    Border hb = new Border(); hb.Background = new SolidColorBrush(Color.FromArgb(230, 0x20, 0x20, 0x24)); hb.CornerRadius = new CornerRadius(3);
                    hb.HorizontalAlignment = HorizontalAlignment.Right; hb.VerticalAlignment = VerticalAlignment.Bottom; hb.Padding = new Thickness(3, 0, 3, 0); hb.Margin = new Thickness(2);
                    TextBlock ht = new TextBlock(); ht.Text = "×" + f.Hold; ht.FontSize = 10; ht.Foreground = Brushes.White; hb.Child = ht;
                    g.Children.Add(hb);
                }
                Border b = new Border(); b.Child = g; b.CornerRadius = new CornerRadius(5); b.BorderThickness = new Thickness(2);
                b.SetResourceReference(Border.BackgroundProperty, "Bg"); b.Tag = f; b.Cursor = Cursors.Hand;
                b.ToolTip = "Frame " + n + "  ·  " + f.Name + (f.Hold > 1 ? "\nHold " + f.Hold + " frames" : "") + (f.Events.Count > 0 ? "\nEvents: " + string.Join(", ", f.Events.Select(delegate(FrameEvent e) { return e.Name + "()"; })) : "") + "\nClick to select · hold in Sprite, events in the Events tab";
                b.MouseLeftButtonUp += delegate
                {
                    animPlaying = false; UpdatePlay();
                    list.SelectedItem = fr; list.ScrollIntoView(fr); ShowTab(0);
                };
                col.Children.Add(b);
                TextBlock pin = U.Glyph("\uE707", 12); pin.HorizontalAlignment = HorizontalAlignment.Center; pin.Height = 16;
                pin.Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xB9, 0x4A));
                pin.Visibility = f.Events.Count > 0 ? Visibility.Visible : Visibility.Hidden;
                col.Children.Add(pin);
                timeline.Children.Add(col);
            }
        }

        static readonly string[] EvTypes = { "No parameter", "Int", "Float", "String" };

        /// <summary>Events tab: the current clip's settings and every Unity Animation Event in it, fully editable.</summary>
        void LoadClipPanel()
        {
            tabEvents.Children.Clear();
            if (animKey == null || animBase == null)
            {
                tabEvents.Children.Add(U.Header("Events"));
                TextBlock t = new TextBlock(); t.Text = "Select a frame of an animation clip — events belong to clips (a sub-folder per animation, or frames named run_01, run_02 …)."; t.TextWrapping = TextWrapping.Wrap;
                t.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); tabEvents.Children.Add(t);
                return;
            }
            ClipCfg c = P.Clip(animKey);
            tabEvents.Children.Add(U.Header("Clip"));
            TextBlock cn = new TextBlock(); cn.Text = animKey + "  ·  " + animBase.Count + " frames"; cn.FontWeight = FontWeights.SemiBold; cn.Margin = new Thickness(0, 0, 0, 6);
            tabEvents.Children.Add(cn);
            if (P.S.Engine != 0 && !Exporter.IsGeneric(P.S.Engine))
            {
                TextBlock en = new TextBlock(); en.TextWrapping = TextWrapping.Wrap; en.FontSize = 11; en.Margin = new Thickness(0, 0, 0, 6);
                en.Text = "Frame events are exported for Unity (.anim) and the JSON / XML clips file — " + Exporter.EngineName(P.S.Engine) + " has no place for them. FPS, loop and frame holds are exported.";
                en.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); tabEvents.Children.Add(en);
            }
            CheckBox lp = Switch("Loop", c.Loop, delegate(bool v) { P.Clip(animKey).Loop = v; MarkDirty(); UpdateClipInfo(); StepAnim(0); }, "Not looping: the Animator plays it once, then returns to the default state");
            lp.HorizontalAlignment = HorizontalAlignment.Left;
            tabEvents.Children.Add(lp);
            tabEvents.Children.Add(U.Row("FPS", new NumBox(c.Fps > 0 ? c.Fps : P.S.AnimFps, 1, 120, true, delegate(double v) { P.Clip(animKey).Fps = (int)v; MarkDirty(); UpdateClipInfo(); UpdateAnimTimer(); StepAnim(0); LoadClipPanel(); }), "Frames per second of this clip"));
            double fps = ClipFps();

            DockPanel eh = new DockPanel();
            StackPanel btns = new StackPanel(); btns.Orientation = Orientation.Horizontal; btns.VerticalAlignment = VerticalAlignment.Bottom; btns.Margin = new Thickness(0, 12, 0, 4);
            Button stub = new Button(); stub.Content = "Copy C# receiver"; stub.Padding = new Thickness(8, 2, 8, 2); stub.Margin = new Thickness(0, 0, 4, 0);
            stub.ToolTip = "Copies a MonoBehaviour with one method per event. Add it to the GameObject that has the Animator.";
            stub.Click += delegate { CopyReceiver(); };
            Button ae = new Button(); ae.Padding = new Thickness(8, 2, 9, 2);
            StackPanel aec = new StackPanel(); aec.Orientation = Orientation.Horizontal; aec.Children.Add(U.Glyph("\uE710", 10));
            TextBlock aet = new TextBlock(); aet.Text = "Add Event"; aet.Margin = new Thickness(6, 0, 0, 0); aec.Children.Add(aet); ae.Content = aec;
            ae.ToolTip = "Adds an event on the frame shown in the preview"; ae.Click += delegate { AddEvent(); };
            btns.Children.Add(stub); btns.Children.Add(ae);
            DockPanel.SetDock(btns, Dock.Right); eh.Children.Add(btns);
            eh.Children.Add(U.Header("Events (Unity)"));
            tabEvents.Children.Add(eh);

            int count = 0; double t0 = 0;
            for (int n = 0; n < animBase.Count; n++)
            {
                SpriteItem f = animBase[n];
                double time = t0; t0 += Math.Max(1, f.Hold) / fps;
                for (int k = 0; k < f.Events.Count; k++)
                {
                    count++;
                    tabEvents.Children.Add(EventCard(f, f.Events[k], n, time));
                }
            }
            if (count == 0)
            {
                TextBlock t = new TextBlock(); t.Text = "No events in this clip yet. Pick a frame in the timeline or the preview and press Add Event."; t.FontSize = 12; t.TextWrapping = TextWrapping.Wrap;
                t.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); tabEvents.Children.Add(t);
            }
            else
            {
                Button clr = new Button(); clr.Content = "Remove all events in this clip"; clr.Padding = new Thickness(10, 3, 10, 3); clr.Margin = new Thickness(0, 8, 0, 0); clr.HorizontalAlignment = HorizontalAlignment.Left;
                clr.Click += delegate
                {
                    if (U.Ask(this, "Remove events", "Remove all " + count + " events from \"" + animKey + "\"?", "Remove", null) != 0) return;
                    foreach (SpriteItem f in animBase) f.Events.Clear();
                    EventsChanged();
                };
                tabEvents.Children.Add(clr);
            }
            TextBlock tip = new TextBlock(); tip.TextWrapping = TextWrapping.Wrap; tip.FontSize = 11; tip.Margin = new Thickness(0, 12, 0, 0);
            tip.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            tip.Text = "Unity calls the function on scripts attached to the same GameObject as the Animator. \"Require receiver\" logs an error when no script has that method; turn it off for optional events.";
            tabEvents.Children.Add(tip);
        }

        Border EventCard(SpriteItem f, FrameEvent e, int index, double time)
        {
            Border card = new Border(); card.CornerRadius = new CornerRadius(6); card.Padding = new Thickness(10, 8, 8, 8); card.Margin = new Thickness(0, 0, 0, 6);
            card.SetResourceReference(Border.BackgroundProperty, "Bg");
            StackPanel sp = new StackPanel();
            DockPanel top = new DockPanel();
            Button del = U.Tool("\uE74D", null, "Delete this event", delegate { f.Events.Remove(e); EventsChanged(); });
            del.Padding = new Thickness(6, 3, 6, 3); DockPanel.SetDock(del, Dock.Right); top.Children.Add(del);
            Button go = U.Tool("\uE8A7", null, "Show this frame", delegate { animPlaying = false; UpdatePlay(); list.SelectedItem = f; list.ScrollIntoView(f); });
            go.Padding = new Thickness(6, 3, 6, 3); DockPanel.SetDock(go, Dock.Right); top.Children.Add(go);
            Image im = new Image(); im.Source = f.Thumb as ImageSource; im.Width = 24; im.Height = 24; im.Margin = new Thickness(0, 0, 8, 0);
            DockPanel.SetDock(im, Dock.Left); top.Children.Add(im);
            TextBlock fl = new TextBlock(); fl.VerticalAlignment = VerticalAlignment.Center;
            fl.Text = "Frame " + (index + 1) + "  ·  " + time.ToString("0.###", System.Globalization.CultureInfo.InvariantCulture) + " s";
            fl.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); top.Children.Add(fl);
            sp.Children.Add(top);

            NumBox frame = new NumBox(index + 1, 1, animBase.Count, true, delegate(double v)
            {
                int ni = (int)v - 1;
                if (ni == index || ni < 0 || ni >= animBase.Count) return;
                f.Events.Remove(e); animBase[ni].Events.Add(e); EventsChanged();
            });
            sp.Children.Add(U.Row("Frame", frame, "Move this event to another frame of the clip"));
            TextBox name = new TextBox(); name.Text = e.Name;
            name.LostKeyboardFocus += delegate { string v = name.Text.Trim(); if (v != e.Name) { e.Name = v; EventsChanged(false); } };
            name.KeyDown += delegate(object o, KeyEventArgs k) { if (k.Key == Key.Enter) Keyboard.ClearFocus(); };
            sp.Children.Add(U.Row("Function", name, "Name of the method Unity calls, e.g. PlayFootstep, EnableHitbox"));
            TextBox val = new TextBox(); val.Text = e.Value;
            Grid valRow = U.Row("Value", val, null);
            valRow.Visibility = e.Type == 0 ? Visibility.Collapsed : Visibility.Visible;
            val.LostKeyboardFocus += delegate { string v = val.Text.Trim(); if (v != e.Value) { e.Value = v; EventsChanged(false); } };
            sp.Children.Add(U.Row("Parameter", U.Combo(EvTypes, e.Type, delegate(int i) { e.Type = i; valRow.Visibility = i == 0 ? Visibility.Collapsed : Visibility.Visible; EventsChanged(false); }),
                "What Unity passes to the method: nothing, an int, a float or a string"));
            sp.Children.Add(valRow);
            CheckBox req = U.Check("Require receiver", e.Require, delegate(bool v) { e.Require = v; EventsChanged(false); }, "On: Unity logs an error if no script has this method. Off: the event is silently ignored when nobody listens.");
            req.Margin = new Thickness(128, 2, 0, 0);
            sp.Children.Add(req);
            card.Child = sp;
            if (focusEvent == null && e.Name.StartsWith("OnFrame") && e == lastAdded) focusEvent = name;
            return card;
        }

        FrameEvent lastAdded;

        /// <summary>Events only change the exported .anim: no repack, just refresh the pins, the list and (optionally) the tab.</summary>
        void EventsChanged(bool rebuild = true)
        {
            MarkDirty();
            UpdateClipInfo();
            BuildTimeline(); StepAnim(0);
            if (rebuild) LoadClipPanel();
        }

        void AddEvent()
        {
            if (animFrames == null || animFrames.Count == 0 || animBase == null) { SetStatus("Add frames first"); return; }
            SpriteItem f = animFrames[animIndex]; if (f.CopyOf != null) f = f.CopyOf;
            animPlaying = false; UpdatePlay();
            FrameEvent e = new FrameEvent(); e.Name = "OnFrame" + (animBase.IndexOf(f) + 1);
            f.Events.Add(e); lastAdded = e; focusEvent = null;
            ShowTab(1);
            EventsChanged();
            if (focusEvent != null)
            {
                TextBox fb = focusEvent;
                Dispatcher.BeginInvoke(new Action(delegate { fb.BringIntoView(); fb.Focus(); fb.SelectAll(); }), DispatcherPriority.Background);
            }
        }

        void CopyReceiver()
        {
            if (animBase == null) return;
            Dictionary<string, int> methods = new Dictionary<string, int>();
            foreach (SpriteItem f in animBase) foreach (FrameEvent e in f.Events) if (e.Name.Trim().Length > 0 && !methods.ContainsKey(e.Name.Trim())) methods[e.Name.Trim()] = e.Type;
            if (methods.Count == 0) { SetStatus("No events to copy"); return; }
            string cls = System.Text.RegularExpressions.Regex.Replace(animKey ?? "Anim", @"[^A-Za-z0-9_]", "");
            if (cls.Length == 0 || char.IsDigit(cls[0])) cls = "Anim" + cls;
            System.Text.StringBuilder b = new System.Text.StringBuilder();
            b.Append("using UnityEngine;\n\n// Receives the Animation Events of the \"").Append(animKey).Append("\" clip (exported by AnimSheet).\n// Add this to the GameObject that has the Animator.\npublic class ").Append(cls).Append("Events : MonoBehaviour\n{\n");
            string[] ps = { "", "int value", "float value", "string value" };
            foreach (KeyValuePair<string, int> m in methods)
                b.Append("    public void ").Append(m.Key).Append("(").Append(ps[m.Value]).Append(")\n    {\n        // TODO\n    }\n\n");
            b.Length -= 1; b.Append("}\n");
            try { Clipboard.SetText(b.ToString()); SetStatus("C# receiver copied — paste it into " + cls + "Events.cs"); } catch { }
        }

        // ------------------------------------------------------------------ folders tab

        /// <summary>Copies each folder's options onto its sprites (folder name, own sheet, skip, pivot, scale, filter).</summary>
        void ApplyFolderCfg() { P.ResolveFolders(); }

        void RefreshFolders(bool force)
        {
            ApplyFolderCfg();
            List<string> keys = new List<string>(); Dictionary<string, List<SpriteItem>> of = new Dictionary<string, List<SpriteItem>>();
            foreach (SpriteItem it in P.Sprites)
            {
                if (it.FolderName == null) continue;
                List<SpriteItem> l;
                if (!of.TryGetValue(it.FolderName, out l)) { of[it.FolderName] = l = new List<SpriteItem>(); keys.Add(it.FolderName); }
                l.Add(it);
            }
            string sig = P.S.SheetPerFolder + "|" + P.S.AllOneSheet + "|"; foreach (string k in keys) sig += k + ":" + of[k].Count + ";";
            if (!force && sig == foldersSig) return;
            foldersSig = sig;
            tabFolders.Children.Clear();
            P.S.AllOneSheet = false;   // replaced by the "All folders" card
            tabFolders.Children.Add(U.Header("Folders"));
            if (keys.Count == 0)
            {
                TextBlock t = new TextBlock(); t.Text = "Drop folders on the window — each folder and sub-folder gets its own options here."; t.TextWrapping = TextWrapping.Wrap;
                t.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); tabFolders.Children.Add(t);
                return;
            }
            string[] piv = new string[10]; piv[0] = "Project default"; Array.Copy(Exporter.PivotNames, 0, piv, 1, 9);
            string[] flt = new string[Img.FilterNames.Length + 1]; flt[0] = "Project default"; Array.Copy(Img.FilterNames, 0, flt, 1, Img.FilterNames.Length);
            string[] sheets = { "Follow the Sheets setting (" + (P.S.SheetPerFolder ? "own sheet" : "shared") + ")", "Own sheet", "Shared main sheet" };

            // ---- "All folders": same options, applied to every folder at once
            {
                List<string> all = new List<string>(keys);
                FolderCfg f0 = P.Folder(all[0]); ClipCfg c0 = P.Clip(all[0]);
                Func<Func<FolderCfg, object>, bool> same = delegate(Func<FolderCfg, object> get) { foreach (string k in all) if (!Equals(get(P.Folder(k)), get(f0))) return false; return true; };
                Action<Action<FolderCfg>> setAll = delegate(Action<FolderCfg> a) { foreach (string k in all) a(P.Folder(k)); foldersSig = null; Changed(false); RefreshFolders(true); };
                Action<Action<ClipCfg>> setClips = delegate(Action<ClipCfg> a) { foreach (string k in all) a(P.Clip(k)); foldersSig = null; MarkDirty(); UpdateClipInfo(); UpdateAnimTimer(); StepAnim(0); RefreshFolders(true); };
                Border card = new Border(); card.CornerRadius = new CornerRadius(6); card.Padding = new Thickness(10, 8, 10, 8); card.Margin = new Thickness(0, 0, 0, 12);
                card.SetResourceReference(Border.BackgroundProperty, "Bg"); card.BorderThickness = new Thickness(1); card.BorderBrush = (Brush)FindResource("Accent");
                StackPanel sp = new StackPanel();
                DockPanel hd = new DockPanel();
                bool allInc = true; foreach (string k in all) if (!P.Folder(k).Include) allInc = false;
                CheckBox inc = Switch("", allInc, delegate(bool v) { setAll(delegate(FolderCfg c) { c.Include = v; }); }, "Include or leave out every folder");
                DockPanel.SetDock(inc, Dock.Right); hd.Children.Add(inc);
                TextBlock g = U.Glyph("\uE8F1", 16); g.Foreground = (Brush)FindResource("Accent"); g.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(g, Dock.Left); hd.Children.Add(g);
                StackPanel nm = new StackPanel();
                TextBlock n1 = new TextBlock(); n1.Text = "All folders"; n1.FontWeight = FontWeights.SemiBold; nm.Children.Add(n1);
                TextBlock n2 = new TextBlock(); n2.Text = "Changes here apply to all " + all.Count + " folders · customize single folders below"; n2.FontSize = 11; n2.TextWrapping = TextWrapping.Wrap; n2.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); nm.Children.Add(n2);
                hd.Children.Add(nm);
                sp.Children.Add(hd);
                StackPanel opts = new StackPanel(); opts.Margin = new Thickness(0, 6, 0, 0);
                Func<string[], bool, int, string[]> withMixed = delegate(string[] items, bool isSame, int cur) { if (isSame) return items; string[] r = new string[items.Length + 1]; Array.Copy(items, r, items.Length); r[items.Length] = "— mixed —"; return r; };
                bool sSheet = same(delegate(FolderCfg c) { return c.Sheet; }), sPiv = same(delegate(FolderCfg c) { return c.Pivot; }), sFlt = same(delegate(FolderCfg c) { return c.Filter; });
                opts.Children.Add(U.Row("Sheet", U.Combo(withMixed(sheets, sSheet, 0), sSheet ? f0.Sheet : sheets.Length, delegate(int i) { if (i < sheets.Length) setAll(delegate(FolderCfg c) { c.Sheet = i; }); }),
                    "Shared main sheet puts every folder on one sheet; Own sheet gives each folder its own"));
                opts.Children.Add(U.Row("Pivot", U.Combo(withMixed(piv, sPiv, 0), sPiv ? f0.Pivot + 1 : piv.Length, delegate(int i) { if (i < piv.Length) setAll(delegate(FolderCfg c) { c.Pivot = i - 1; }); }), null));
                Grid wh = new Grid(); wh.ColumnDefinitions.Add(new ColumnDefinition()); wh.ColumnDefinitions.Add(new ColumnDefinition());
                NumBox fw = new NumBox(same(delegate(FolderCfg c) { return c.W; }) ? f0.W : 0, 0, 16384, true, delegate(double v) { setAll(delegate(FolderCfg c) { c.W = (int)v; }); });
                NumBox fhh = new NumBox(same(delegate(FolderCfg c) { return c.H; }) ? f0.H : 0, 0, 16384, true, delegate(double v) { setAll(delegate(FolderCfg c) { c.H = (int)v; }); });
                fhh.Margin = new Thickness(4, 0, 0, 0); Grid.SetColumn(fhh, 1); wh.Children.Add(fw); wh.Children.Add(fhh);
                opts.Children.Add(U.Row("Size W × H", wh, "Size for the sprites of every folder. 0 = no limit."));
                CheckBox keep = U.Check("Keep aspect (fit inside)", f0.Keep, delegate(bool v) { setAll(delegate(FolderCfg c) { c.Keep = v; }); }, null);
                keep.Margin = new Thickness(128, 0, 0, 2); opts.Children.Add(keep);
                opts.Children.Add(U.Row("Scale %", new NumBox(same(delegate(FolderCfg c) { return c.Scale; }) ? f0.Scale : 0, 0, 400, true, delegate(double v) { setAll(delegate(FolderCfg c) { c.Scale = v; }); }), "0 = project Scale"));
                opts.Children.Add(U.Row("Resize filter", U.Combo(withMixed(flt, sFlt, 0), sFlt ? f0.Filter + 1 : flt.Length, delegate(int i) { if (i < flt.Length) setAll(delegate(FolderCfg c) { c.Filter = i - 1; }); }), null));
                Grid an = new Grid(); an.ColumnDefinitions.Add(new ColumnDefinition()); an.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                NumBox afps = new NumBox(c0.Fps > 0 ? c0.Fps : P.S.AnimFps, 1, 120, true, delegate(double v) { setClips(delegate(ClipCfg c) { c.Fps = (int)v; }); });
                CheckBox alp = Switch("Loop", c0.Loop, delegate(bool v) { setClips(delegate(ClipCfg c) { c.Loop = v; }); }, null);
                alp.Margin = new Thickness(10, 0, 0, 0); Grid.SetColumn(alp, 1); an.Children.Add(afps); an.Children.Add(alp);
                opts.Children.Add(U.Row("Clip FPS", an, "FPS and looping of every folder's clip"));
                sp.Children.Add(opts);
                card.Child = sp;
                tabFolders.Children.Add(card);
            }
            foreach (string k in keys)
            {
                string key = k; FolderCfg c = P.Folder(key); List<SpriteItem> l = of[k];
                Border card = new Border(); card.CornerRadius = new CornerRadius(6); card.Padding = new Thickness(10, 8, 10, 8); card.Margin = new Thickness(0, 0, 0, 8);
                card.SetResourceReference(Border.BackgroundProperty, "Bg");
                StackPanel sp = new StackPanel();
                DockPanel hd = new DockPanel();
                CheckBox inc = Switch("", c.Include, delegate(bool v) { P.Folder(key).Include = v; Changed(false); }, "Include this folder in the sheet");
                DockPanel.SetDock(inc, Dock.Right); hd.Children.Add(inc);
                TextBlock g = U.Glyph("\uE8B7", 16); g.Foreground = new SolidColorBrush(Color.FromRgb(0xE8, 0xB9, 0x4A)); g.Margin = new Thickness(0, 0, 8, 0); DockPanel.SetDock(g, Dock.Left); hd.Children.Add(g);
                StackPanel nm = new StackPanel();
                TextBlock n1 = new TextBlock(); n1.Text = key; n1.FontWeight = FontWeights.SemiBold; n1.TextTrimming = TextTrimming.CharacterEllipsis; nm.Children.Add(n1);
                TextBlock n2 = new TextBlock(); n2.Text = l.Count + " sprites"; n2.FontSize = 11; n2.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); nm.Children.Add(n2);
                hd.Children.Add(nm);
                sp.Children.Add(hd);
                StackPanel opts = new StackPanel(); opts.Margin = new Thickness(0, 6, 0, 0); opts.IsEnabled = c.Include;
                inc.Checked += delegate { opts.IsEnabled = true; }; inc.Unchecked += delegate { opts.IsEnabled = false; };
                ComboBox sheetBox = U.Combo(sheets, c.Sheet, delegate(int i) { P.Folder(key).Sheet = i; Changed(false); });
                sheetBox.IsEnabled = !P.S.AllOneSheet;
                Grid sheetRow = U.Row("Sheet", sheetBox, P.S.AllOneSheet ? "\"All folders on one sheet\" is on — every folder is on the shared sheet" : "Pack this folder on its own sheet (SpriteSheet_" + key + ".png) or on the shared main sheet");
                ToolTipService.SetShowOnDisabled(sheetRow, true);
                opts.Children.Add(sheetRow);
                opts.Children.Add(U.Row("Pivot", U.Combo(piv, c.Pivot + 1, delegate(int i) { P.Folder(key).Pivot = i - 1; Changed(false); }), "Pivot for every sprite in this folder (a sprite's own pivot still wins)"));
                Grid wh = new Grid(); wh.ColumnDefinitions.Add(new ColumnDefinition()); wh.ColumnDefinitions.Add(new ColumnDefinition());
                NumBox fw = new NumBox(c.W, 0, 16384, true, delegate(double v) { P.Folder(key).W = (int)v; Changed(false); });
                NumBox fh = new NumBox(c.H, 0, 16384, true, delegate(double v) { P.Folder(key).H = (int)v; Changed(false); });
                fh.Margin = new Thickness(4, 0, 0, 0); Grid.SetColumn(fh, 1); wh.Children.Add(fw); wh.Children.Add(fh);
                opts.Children.Add(U.Row("Size W × H", wh, "Size of every sprite in this folder. 0 = no limit. With Keep aspect each sprite is scaled to fit inside W × H; without, it is set to exactly W × H. A sprite's own size still wins."));
                CheckBox keep = U.Check("Keep aspect (fit inside)", c.Keep, delegate(bool v) { P.Folder(key).Keep = v; Changed(false); }, "On: fit inside W × H without stretching. Off: exact W × H.");
                keep.Margin = new Thickness(128, 0, 0, 2); opts.Children.Add(keep);
                opts.Children.Add(U.Row("Scale %", new NumBox(c.Scale, 0, 400, true, delegate(double v) { P.Folder(key).Scale = v; Changed(false); }), "0 = project Scale. Ignored when Size W × H is set. A sprite's own size still wins."));
                opts.Children.Add(U.Row("Resize filter", U.Combo(flt, c.Filter + 1, delegate(int i) { P.Folder(key).Filter = i - 1; Changed(false); }), "Filter used when this folder's sprites are scaled"));
                ClipCfg cc = P.Clip(key);
                Grid anim = new Grid(); anim.ColumnDefinitions.Add(new ColumnDefinition()); anim.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                NumBox fps = new NumBox(cc.Fps > 0 ? cc.Fps : P.S.AnimFps, 1, 120, true, delegate(double v) { P.Clip(key).Fps = (int)v; MarkDirty(); UpdateClipInfo(); UpdateAnimTimer(); StepAnim(0); });
                CheckBox lp = Switch("Loop", cc.Loop, delegate(bool v) { P.Clip(key).Loop = v; MarkDirty(); UpdateClipInfo(); StepAnim(0); }, "Loop this folder's clip");
                lp.Margin = new Thickness(10, 0, 0, 0); Grid.SetColumn(lp, 1);
                anim.Children.Add(fps); anim.Children.Add(lp);
                opts.Children.Add(U.Row("Clip FPS", anim, "Frames per second and looping of this folder's animation clip"));
                sp.Children.Add(opts);
                card.Child = sp;
                tabFolders.Children.Add(card);
            }
            Button reset = new Button(); reset.Content = "Reset all folder options"; reset.Padding = new Thickness(10, 3, 10, 3); reset.HorizontalAlignment = HorizontalAlignment.Left; reset.Margin = new Thickness(0, 4, 0, 0);
            reset.Click += delegate { P.FolderCfgs.Clear(); RefreshFolders(true); Changed(false); };
            tabFolders.Children.Add(reset);
        }

        /// <summary>Clip name / info on every sprite, used by the grouped list.</summary>
        void UpdateClipInfo()
        {
            Dictionary<string, List<SpriteItem>> groups = Exporter.Groups(P.Sprites, P.S.ClipMode);
            Dictionary<SpriteItem, string> of = new Dictionary<SpriteItem, string>();
            foreach (KeyValuePair<string, List<SpriteItem>> g in groups) foreach (SpriteItem it in g.Value) of[it] = g.Key;
            bool regroup = false;
            foreach (SpriteItem it in P.Sprites)
            {
                string key; bool inClip = of.TryGetValue(it, out key);
                string clip = inClip ? key : "Sprites (no clip)";
                if (it.Clip != clip) { it.Clip = clip; regroup = true; }
                if (inClip)
                {
                    ClipCfg c = P.Clip(key);
                    it.ClipInfo = groups[key].Count + " frames, " + (c.Fps > 0 ? c.Fps : P.S.AnimFps) + " fps";
                    it.ClipLoop = c.Loop;
                    string sh = it.Name.StartsWith(key, StringComparison.OrdinalIgnoreCase) ? it.Name.Substring(key.Length).TrimStart('_', '-', '.', ' ') : it.Name;
                    it.Short = sh.Length > 0 ? sh : it.Name;
                }
                else { it.ClipInfo = "single sprites"; it.ClipLoop = false; it.Short = it.Name; }
                it.SizeText = it.W > 0 ? "(" + it.W + "×" + it.H + ")" : "";
                it.HasEvent = it.Events.Count > 0;
            }
            if (regroup)
            {
                object selItem = list.SelectedItem;
                CollectionViewSource.GetDefaultView(P.Sprites).Refresh();
                if (selItem != null) list.SelectedItem = selItem;
            }
        }

        string CurKey()
        {
            if (animFrameKeys != null && animFrames != null && animIndex >= 0 && animIndex < animFrameKeys.Count) return animFrameKeys[animIndex];
            return animKey;
        }

        double ClipFps()
        {
            ClipCfg c; string k = CurKey();
            if (k != null && P.Clips.TryGetValue(k, out c) && c.Fps > 0) return c.Fps;
            return Math.Max(1, P.S.AnimFps);
        }

        void StepAnim(int d)
        {
            animView.S = P.S;
            if (animFrames == null || animFrames.Count == 0)
            {
                animView.Frames = null; animView.InvalidateVisual();
                animInfo.Text = "Add frames to preview"; tlFrame.Text = "No clip";
                return;
            }
            animIndex = ((animIndex + d) % animFrames.Count + animFrames.Count) % animFrames.Count;
            SpriteItem f = animFrames[animIndex];
            holdLeft = Math.Max(1, f.Hold);
            animView.Frames = animFrames; animView.Index = animIndex; animView.InvalidateVisual();
            bool multi = animFrameKeys != null;
            bool loop = multi || animKey == null || P.Clip(animKey).Loop;
            animInfo.Text = (multi ? CurKey() + "  •  " : "") + "Frame " + (animIndex + 1) + " / " + animFrames.Count + "  •  " + ClipFps() + " fps  •  " + (multi ? "All in turn" : loop ? "Looping" : "Once") + (f.Hold > 1 ? "  •  hold " + f.Hold : "");
            if (multi) UpdateAnimTimer();
            tlFrame.Text = "Frame " + (animIndex + 1) + " / " + animFrames.Count;
            if (tlFps != null && !tlFps.IsKeyboardFocusWithin) tlFps.Value = ClipFps();
            if (tlLoop != null) tlLoop.Foreground = loop ? (Brush)FindResource("Accent") : (Brush)FindResource("Dim");
            SpriteItem cur = f.CopyOf ?? f;
            foreach (UIElement e in timeline.Children)
            {
                StackPanel col = e as StackPanel; if (col == null) continue;
                Border b = col.Children[0] as Border;
                b.BorderBrush = b.Tag == cur ? (Brush)FindResource("Accent") : Brushes.Transparent;
                if (b.Tag == cur) b.BringIntoView();
            }
        }

        /// <summary>Large animation preview window (90% of the screen) that mirrors the small preview: same frames, playback, backdrop, onion skin and guides.</summary>
        void BigPreview()
        {
            Rect wa = SystemParameters.WorkArea;
            Window w = new Window(); w.Owner = this; w.Title = "Animation Preview — AnimSheet"; w.WindowStartupLocation = WindowStartupLocation.CenterOwner;
            w.Width = wa.Width * 0.9; w.Height = wa.Height * 0.9; w.Background = (Brush)FindResource("Bg"); w.ShowInTaskbar = false;
            DockPanel dp = new DockPanel(); dp.Margin = new Thickness(12);
            DockPanel bar = new DockPanel(); bar.Margin = new Thickness(0, 8, 0, 0); DockPanel.SetDock(bar, Dock.Bottom);
            StackPanel btns = new StackPanel(); btns.Orientation = Orientation.Horizontal; DockPanel.SetDock(btns, Dock.Right);
            btns.Children.Add(U.Tool("\uE892", null, "First frame", delegate { animPlaying = false; UpdatePlay(); animIndex = 0; StepAnim(0); }));
            btns.Children.Add(U.Tool("\uE76B", null, "Previous frame (Left)", delegate { animPlaying = false; UpdatePlay(); StepAnim(-1); }));
            btns.Children.Add(U.Tool("\uE768", null, "Play / pause (Space)", delegate { animPlaying = !animPlaying; UpdatePlay(); }));
            btns.Children.Add(U.Tool("\uE76C", null, "Next frame (Right)", delegate { animPlaying = false; UpdatePlay(); StepAnim(1); }));
            btns.Children.Add(U.Tool("\uE73F", null, "Close (Esc)", delegate { w.Close(); }));
            bar.Children.Add(btns);
            TextBlock info = new TextBlock(); info.VerticalAlignment = VerticalAlignment.Center; info.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); bar.Children.Add(info);
            dp.Children.Add(bar);
            AnimView big = new AnimView(); dp.Children.Add(big);
            w.Content = dp;
            DispatcherTimer sync = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
            sync.Tick += delegate
            {
                if (big.Frames != animView.Frames || big.Index != animView.Index || big.Backdrop != animView.Backdrop || big.Onion != animView.Onion || big.Guides != animView.Guides || info.Text != animInfo.Text)
                {
                    big.S = animView.S; big.Frames = animView.Frames; big.Index = animView.Index; big.Backdrop = animView.Backdrop; big.Onion = animView.Onion; big.Guides = animView.Guides;
                    big.InvalidateVisual(); info.Text = animInfo.Text;
                }
            };
            w.KeyDown += delegate(object o, KeyEventArgs e)
            {
                if (e.Key == Key.Escape) w.Close();
                else if (e.Key == Key.Space) { animPlaying = !animPlaying; UpdatePlay(); e.Handled = true; }
                else if (e.Key == Key.Left) { animPlaying = false; UpdatePlay(); StepAnim(-1); }
                else if (e.Key == Key.Right) { animPlaying = false; UpdatePlay(); StepAnim(1); }
            };
            big.MouseLeftButtonDown += delegate(object o, MouseButtonEventArgs e) { if (e.ClickCount == 2) w.Close(); };
            w.Closed += delegate { sync.Stop(); };
            sync.Start(); w.Show();
        }

        void UpdatePlay()
        {
            ((TextBlock)((StackPanel)playBtn.Content).Children[0]).Text = animPlaying ? "\uE769" : "\uE768";
            UpdateAnimTimer();
        }

        void UpdateAnimTimer()
        {
            animTimer.Interval = TimeSpan.FromMilliseconds(1000.0 / ClipFps());
            animTimer.IsEnabled = animPlaying && animFrames != null && animFrames.Count > 1;
        }

        void SetAnimBackdrop(int i, bool save)
        {
            i = Math.Max(0, Math.Min(AnimBgNames.Length - 1, i));
            Brush b = null;
            if (i > 0) { b = new SolidColorBrush(AnimBgColors[i]); b.Freeze(); }
            animView.Backdrop = b; animView.InvalidateVisual();
            for (int k = 0; k < animSwatches.Count; k++) animSwatches[k].BorderBrush = k == i ? (Brush)FindResource("Accent") : (Brush)FindResource("Line");
            if (save) try { Directory.CreateDirectory(AppDir); File.WriteAllText(Path.Combine(AppDir, "anim_background.txt"), i.ToString()); } catch { }
        }

        void RefreshClips()
        {
            Dictionary<string, List<SpriteItem>> groups = Exporter.Groups(P.Sprites, P.S.ClipMode);
            List<string> keys = new List<string>(groups.Keys); keys.Sort(Project.Natural);
            string sig = P.S.ClipMode + "|";
            foreach (string k in keys) sig += k + ":" + groups[k].Count + ";";
            if (sig == clipsSig) return;
            clipsSig = sig;
            clipsPanel.Children.Clear();
            if (keys.Count == 0)
            {
                TextBlock t = new TextBlock(); t.Text = "No clips found yet — put each animation in its own sub-folder (Idle, Run, Attack …) or name frames like run_01, run_02."; t.TextWrapping = TextWrapping.Wrap; t.FontSize = 12;
                t.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); clipsPanel.Children.Add(t); return;
            }
            Grid hdr = ClipRow(new TextBlock { Text = "Clip" }, new TextBlock { Text = "Loop" }, new TextBlock { Text = "FPS (0 = default)" });
            foreach (UIElement e in hdr.Children) { TextBlock tb = e as TextBlock; if (tb != null) { tb.FontSize = 11; tb.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); } }
            clipsPanel.Children.Add(hdr);
            foreach (string k in keys)
            {
                string key = k; ClipCfg cfg = P.Clip(key);
                TextBlock name = new TextBlock(); name.Text = key + "  (" + groups[k].Count + ")"; name.TextTrimming = TextTrimming.CharacterEllipsis; name.VerticalAlignment = VerticalAlignment.Center; name.ToolTip = key;
                CheckBox lp = U.Check("", cfg.Loop, delegate(bool v) { P.Clip(key).Loop = v; MarkDirty(); }, "Loop this clip. Not looping: the Animator plays it once, then returns to the default state.");
                NumBox fps = new NumBox(cfg.Fps, 0, 120, true, delegate(double v) { P.Clip(key).Fps = (int)v; MarkDirty(); UpdateAnimTimer(); StepAnim(0); });
                clipsPanel.Children.Add(ClipRow(name, lp, fps));
            }
        }

        static Grid ClipRow(FrameworkElement a, FrameworkElement b, FrameworkElement c)
        {
            Grid g = new Grid(); g.Margin = new Thickness(0, 2, 0, 2);
            g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(48) }); g.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(92) });
            b.VerticalAlignment = VerticalAlignment.Center; Grid.SetColumn(b, 1); Grid.SetColumn(c, 2);
            g.Children.Add(a); g.Children.Add(b); g.Children.Add(c);
            return g;
        }

        void MarkDirty()
        {
            dirty = true; publishPending = true; UpdateTitle();
            if (P.S.AutoPublish && last != null && last.Error == null && last.Pages.Count > 0 && !string.IsNullOrEmpty(P.S.OutputDir)) Publish(true);
        }

        ContextMenu SpriteMenu()
        {
            List<SpriteItem> sel = SelectedSprites();
            ContextMenu m = new ContextMenu();
            Action<string, Action> item = delegate(string text, Action a) { MenuItem mi = new MenuItem(); mi.Header = text; mi.Click += delegate { a(); }; m.Items.Add(mi); };
            if (sel.Count > 0)
            {
                item("Show in folder", delegate { ShowInFolder(sel[0].Path); });
                item((sel.Count > 1 ? "Remove " + sel.Count + " sprites from the sheet" : "Remove from the sheet") + "        Del", RemoveSelected);
                m.Items.Add(new Separator());
                foreach (int pv in new[] { 0, 7, 6, 8, 2 })
                {
                    int pp = pv;
                    item("Pivot: " + Exporter.PivotNames[pp], delegate { foreach (SpriteItem sp in sel) sp.PivotMode = pp; LoadInspector(); Changed(false); });
                }
                item("Move up            Alt+↑", delegate { MoveSprites(sel, null, false, -1); });
                item("Move down          Alt+↓", delegate { MoveSprites(sel, null, false, 1); });
                item("Move to top", delegate { MoveSprites(sel, null, false, -2); });
                item("Move to bottom", delegate { MoveSprites(sel, null, false, 2); });
                m.Items.Add(new Separator());
                item("Reset pivot and 9-slice", delegate { foreach (SpriteItem sp in sel) { sp.PivotMode = -1; sp.BL = sp.BB = sp.BR = sp.BT = 0; } LoadInspector(); Changed(false); });
                item("Reset size", delegate { foreach (SpriteItem sp in sel) { sp.TargetW = sp.TargetH = 0; } Changed(false); });
                item("Select whole animation", delegate
                {
                    foreach (List<SpriteItem> g in Exporter.Groups(P.Sprites, P.S.ClipMode).Values)
                        if (g.Contains(sel[0])) { list.SelectedItems.Clear(); foreach (SpriteItem x in g) list.SelectedItems.Add(x); break; }
                });
                m.Items.Add(new Separator());
            }
            if (P.Excluded.Count > 0)
                item("Restore " + P.Excluded.Count + " removed sprite" + (P.Excluded.Count == 1 ? "" : "s"), delegate { P.Excluded.Clear(); Changed(true); });
            if (P.Folders.Count + P.Files.Count > 0)
                item("Remove all sprites", delegate { P.Folders.Clear(); P.Files.Clear(); P.Excluded.Clear(); Changed(true); });
            return m.Items.Count == 0 ? null : m;
        }

        /// <summary>Takes the selected sprites out of the sheet (files on disk are never touched; Restore brings them back).</summary>
        void RemoveSelected()
        {
            List<SpriteItem> sel = SelectedSprites();
            if (sel.Count == 0) return;
            int idx = P.Sprites.IndexOf(sel[0]);
            foreach (SpriteItem sp in sel)
            {
                int fi = P.Files.FindIndex(delegate(string f) { return string.Equals(f, sp.Path, StringComparison.OrdinalIgnoreCase); });
                if (fi >= 0) P.Files.RemoveAt(fi); else P.Excluded.Add(sp.Path);
            }
            Changed(true);
            SetStatus("Removed " + sel.Count + " sprite" + (sel.Count == 1 ? "" : "s") + " from the sheet (files untouched — right-click → Restore to bring them back)");
            if (P.Sprites.Count > 0) { list.SelectedIndex = Math.Max(0, Math.Min(idx, P.Sprites.Count - 1)); list.Focus(); }
        }

        static void ShowInFolder(string path)
        {
            try { Process.Start("explorer.exe", File.Exists(path) ? "/select,\"" + path + "\"" : "\"" + path + "\""); } catch { }
        }


        void ShowGuide() { Help.Show(this); }

        void OnKey(object s, KeyEventArgs e)
        {
            bool ctrl = (Keyboard.Modifiers & ModifierKeys.Control) != 0, shift = (Keyboard.Modifiers & ModifierKeys.Shift) != 0;
            if (ctrl && e.Key == Key.S) { SaveProject(shift); e.Handled = true; }
            else if (ctrl && e.Key == Key.O) { OpenDialog(); e.Handled = true; }
            else if (ctrl && e.Key == Key.N) { NewProject(); e.Handled = true; }
            else if (ctrl && e.Key == Key.P) { Publish(false); e.Handled = true; }
            else if (e.Key == Key.F1) { ShowGuide(); e.Handled = true; }
            else if (e.Key == Key.System && (e.SystemKey == Key.Up || e.SystemKey == Key.Down) && !(Keyboard.FocusedElement is TextBox))
            {
                List<SpriteItem> sel = SelectedSprites();
                if (sel.Count > 0) { MoveSprites(sel, null, false, e.SystemKey == Key.Up ? -1 : 1); e.Handled = true; }
            }
            else if (!ctrl && !(Keyboard.FocusedElement is TextBox))
            {
                if (e.Key == Key.Delete) { RemoveSelected(); e.Handled = true; }
                else if (e.Key == Key.F) { view.Fit(); e.Handled = true; }
                else if (e.Key == Key.D1) { view.Actual(); e.Handled = true; }
                else if (e.Key == Key.Space) { animPlaying = !animPlaying; UpdatePlay(); e.Handled = true; }
            }
        }
    }
}
