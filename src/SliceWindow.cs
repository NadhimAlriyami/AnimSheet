// AnimSheet - Designed by Nadhim Al.riyami
// "Slice Sheet" tab: the opposite of packing. Cuts sprite sheets into frame files — from a Unity .meta or TexturePacker
// JSON, a grid (count / cell size / auto-found), or auto-detect — with hand editing, preview, rows as clips, naming
// patterns, frame size options and batch slicing.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Text.RegularExpressions;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace AnimSheet
{
    class Cut
    {
        public Int32Rect R; public string Name; public bool Rot, Off; public int SrcW, SrcH, OffX, OffY, Row, Col;
        public Cut Copy() { return (Cut)MemberwiseClone(); }
    }

    class Sheet
    {
        public byte[] Px; public int W, H; public string Path; public List<Cut> Data; public string DataSource;
    }

    // ====================================================================== canvas

    /// <summary>Zoom / pan view of the sheet with editable cut boxes.</summary>
    class SliceCanvas : FrameworkElement
    {
        public Sheet S; public BitmapSource Bmp; public List<Cut> Cuts = new List<Cut>(); public Cut Sel;
        public bool ShowNumbers = true; public Func<Cut, int> NumberOf;
        public event Action Edited, SelectionChanged;
        double zoom = 1, ox, oy; bool fitPending = true;
        int drag;   // 0 none, 1 pan, 2 move, 3 resize, 4 new box
        int edges;  // resize edges: 1 L, 2 R, 4 T, 8 B
        Point down; Int32Rect startR; Point startOff; Cut newCut;
        static readonly Pen Norm = P(Color.FromRgb(0x60, 0xCD, 0xFF), 1), SelPen = P(Color.FromRgb(0xE8, 0xB9, 0x4A), 2), OffPen = P(Color.FromRgb(0xE0, 0x55, 0x55), 1);
        static readonly Brush OffFill = Fz(new SolidColorBrush(Color.FromArgb(90, 0xE0, 0x40, 0x40))), Tag = Fz(new SolidColorBrush(Color.FromArgb(200, 0x10, 0x10, 0x14)));
        static Pen P(Color c, double w) { Pen p = new Pen(new SolidColorBrush(c), w); p.Freeze(); return p; }
        static Brush Fz(Brush b) { b.Freeze(); return b; }

        public SliceCanvas() { ClipToBounds = true; Focusable = true; }

        public void Fit() { fitPending = true; InvalidateVisual(); }
        public double Zoom { get { return zoom; } }

        void DoFit()
        {
            if (S == null || ActualWidth < 10) return;
            fitPending = false;
            double z = Math.Min((ActualWidth - 30) / S.W, (ActualHeight - 30) / S.H);
            if (z > 1) z = Math.Floor(z);
            zoom = Math.Max(0.02, z);
            ox = Math.Round((ActualWidth - S.W * zoom) / 2); oy = Math.Round((ActualHeight - S.H * zoom) / 2);
            RenderOptions.SetBitmapScalingMode(this, zoom >= 1 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.Linear);
        }

        Rect Scr(Int32Rect r) { return new Rect(ox + r.X * zoom, oy + r.Y * zoom, r.Width * zoom, r.Height * zoom); }
        Point Img(Point p) { return new Point((p.X - ox) / zoom, (p.Y - oy) / zoom); }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle((Brush)FindResource("Panel"), null, new Rect(RenderSize));
            if (S == null || Bmp == null) return;
            if (fitPending) DoFit();
            Rect ir = new Rect(ox, oy, S.W * zoom, S.H * zoom);
            dc.DrawRectangle(SheetView.Checker, null, ir);
            dc.DrawImage(Bmp, ir);
            Typeface tf = new Typeface("Segoe UI");
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            foreach (Cut c in Cuts)
            {
                Rect r = Scr(c.R);
                if (c.Off) { dc.DrawRectangle(OffFill, OffPen, r); continue; }
                dc.DrawRectangle(null, c == Sel ? SelPen : Norm, r);
                if (ShowNumbers && NumberOf != null && r.Width > 18 && r.Height > 14)
                {
                    FormattedText ft = new FormattedText((NumberOf(c) + 1).ToString(), CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, 11, Brushes.White, dpi);
                    dc.DrawRectangle(Tag, null, new Rect(r.X + 1, r.Y + 1, ft.Width + 6, ft.Height + 1));
                    dc.DrawText(ft, new Point(r.X + 4, r.Y + 1));
                }
            }
            if (Sel != null && Cuts.Contains(Sel))
            {
                Rect r = Scr(Sel.R);
                Brush h = SelPen.Brush;
                foreach (Point p in new[] { r.TopLeft, r.TopRight, r.BottomLeft, r.BottomRight, new Point(r.X + r.Width / 2, r.Y), new Point(r.X + r.Width / 2, r.Bottom), new Point(r.X, r.Y + r.Height / 2), new Point(r.Right, r.Y + r.Height / 2) })
                    dc.DrawRectangle(h, null, new Rect(p.X - 3, p.Y - 3, 6, 6));
                FormattedText sz = new FormattedText(Sel.R.Width + " × " + Sel.R.Height + "  @ " + Sel.R.X + ", " + Sel.R.Y, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, tf, 11, Brushes.Black, dpi);
                double ly = r.Y - sz.Height - 6; if (ly < 2) ly = r.Bottom + 4;
                dc.DrawRoundedRectangle(h, null, new Rect(r.X, ly, sz.Width + 8, sz.Height + 2), 3, 3);
                dc.DrawText(sz, new Point(r.X + 4, ly + 1));
            }
            if (newCut != null) dc.DrawRectangle(null, SelPen, Scr(newCut.R));
        }

        Cut HitCut(Point p)
        {
            for (int i = Cuts.Count - 1; i >= 0; i--) if (Scr(Cuts[i].R).Contains(p)) return Cuts[i];
            return null;
        }

        int HitEdges(Point p)
        {
            if (Sel == null) return 0;
            Rect r = Scr(Sel.R); const double t = 6;
            Rect outer = r; outer.Inflate(t, t);
            if (!outer.Contains(p)) return 0;
            int e = 0;
            if (Math.Abs(p.X - r.Left) <= t) e |= 1; else if (Math.Abs(p.X - r.Right) <= t) e |= 2;
            if (Math.Abs(p.Y - r.Top) <= t) e |= 4; else if (Math.Abs(p.Y - r.Bottom) <= t) e |= 8;
            return e;
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (S == null) return;
            Point at = e.GetPosition(this); Point ip = Img(at);
            zoom = Math.Max(0.02, Math.Min(64, zoom * (e.Delta > 0 ? 1.25 : 0.8)));
            ox = Math.Round(at.X - ip.X * zoom); oy = Math.Round(at.Y - ip.Y * zoom); fitPending = false;
            RenderOptions.SetBitmapScalingMode(this, zoom >= 1 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.Linear);
            InvalidateVisual(); e.Handled = true;
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            Focus();
            if (S == null) return;
            Point p = e.GetPosition(this); down = p;
            if (e.ChangedButton == MouseButton.Middle || (e.ChangedButton == MouseButton.Left && Keyboard.IsKeyDown(Key.Space)))
            { drag = 1; startOff = new Point(ox, oy); CaptureMouse(); return; }
            if (e.ChangedButton != MouseButton.Left) return;
            if (e.ClickCount == 2) { Cut c = HitCut(p); if (c != null) { c.Off = !c.Off; Raise(); } return; }
            int ed = HitEdges(p);
            if (ed != 0) { drag = 3; edges = ed; startR = Sel.R; CaptureMouse(); return; }
            Cut hit = HitCut(p);
            if (hit != null)
            {
                Sel = hit; drag = 2; startR = hit.R; CaptureMouse();
                if (SelectionChanged != null) SelectionChanged();
                InvalidateVisual(); return;
            }
            Sel = null; drag = 4; newCut = null; CaptureMouse();
            if (SelectionChanged != null) SelectionChanged();
            InvalidateVisual();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            Point p = e.GetPosition(this);
            if (drag == 0)
            {
                int ed = HitEdges(p);
                Cursor = (ed & 3) != 0 && (ed & 12) != 0 ? ((ed == 5 || ed == 10) ? Cursors.SizeNWSE : Cursors.SizeNESW)
                       : (ed & 3) != 0 ? Cursors.SizeWE : (ed & 12) != 0 ? Cursors.SizeNS : (HitCut(p) != null ? Cursors.SizeAll : Cursors.Cross);
                return;
            }
            double dx = (p.X - down.X) / zoom, dy = (p.Y - down.Y) / zoom;
            if (drag == 1) { ox = startOff.X + p.X - down.X; oy = startOff.Y + p.Y - down.Y; fitPending = false; InvalidateVisual(); return; }
            if (drag == 2 && Sel != null)
            {
                int nx = Clamp((int)Math.Round(startR.X + dx), 0, S.W - startR.Width), ny = Clamp((int)Math.Round(startR.Y + dy), 0, S.H - startR.Height);
                Sel.R = new Int32Rect(nx, ny, startR.Width, startR.Height); InvalidateVisual(); return;
            }
            if (drag == 3 && Sel != null)
            {
                int l = startR.X, t = startR.Y, r = startR.X + startR.Width, b = startR.Y + startR.Height;
                if ((edges & 1) != 0) l = Clamp((int)Math.Round(startR.X + dx), 0, r - 1);
                if ((edges & 2) != 0) r = Clamp((int)Math.Round(startR.X + startR.Width + dx), l + 1, S.W);
                if ((edges & 4) != 0) t = Clamp((int)Math.Round(startR.Y + dy), 0, b - 1);
                if ((edges & 8) != 0) b = Clamp((int)Math.Round(startR.Y + startR.Height + dy), t + 1, S.H);
                Sel.R = new Int32Rect(l, t, r - l, b - t); InvalidateVisual(); return;
            }
            if (drag == 4 && (Math.Abs(p.X - down.X) > 3 || Math.Abs(p.Y - down.Y) > 3))
            {
                Point a = Img(down), c = Img(p);
                int x0 = Clamp((int)Math.Floor(Math.Min(a.X, c.X)), 0, S.W - 1), y0 = Clamp((int)Math.Floor(Math.Min(a.Y, c.Y)), 0, S.H - 1);
                int x1 = Clamp((int)Math.Ceiling(Math.Max(a.X, c.X)), x0 + 1, S.W), y1 = Clamp((int)Math.Ceiling(Math.Max(a.Y, c.Y)), y0 + 1, S.H);
                if (newCut == null) newCut = new Cut();
                newCut.R = new Int32Rect(x0, y0, x1 - x0, y1 - y0); InvalidateVisual();
            }
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (drag == 0) return;
            int d = drag; drag = 0; ReleaseMouseCapture();
            if (d == 4 && newCut != null)
            {
                if (newCut.R.Width >= 2 && newCut.R.Height >= 2) { Cuts.Add(newCut); Sel = newCut; if (SelectionChanged != null) SelectionChanged(); Raise(); }
                newCut = null; InvalidateVisual(); return;
            }
            if ((d == 2 || d == 3) && Sel != null && !Sel.R.Equals(startR)) Raise();
        }

        protected override void OnKeyDown(KeyEventArgs e)
        {
            if (Sel == null) return;
            if (e.Key == Key.Delete || e.Key == Key.Back) { Cuts.Remove(Sel); Sel = null; if (SelectionChanged != null) SelectionChanged(); Raise(); e.Handled = true; }
            else if (e.Key == Key.E) { Sel.Off = !Sel.Off; Raise(); e.Handled = true; }
            else if (e.Key == Key.Left || e.Key == Key.Right || e.Key == Key.Up || e.Key == Key.Down)
            {
                int step = Keyboard.Modifiers == ModifierKeys.Shift ? 10 : 1;
                int dx = e.Key == Key.Left ? -step : e.Key == Key.Right ? step : 0, dy = e.Key == Key.Up ? -step : e.Key == Key.Down ? step : 0;
                Sel.R = new Int32Rect(Clamp(Sel.R.X + dx, 0, S.W - Sel.R.Width), Clamp(Sel.R.Y + dy, 0, S.H - Sel.R.Height), Sel.R.Width, Sel.R.Height);
                Raise(); e.Handled = true;
            }
        }

        void Raise() { InvalidateVisual(); if (Edited != null) Edited(); }
        static int Clamp(int v, int lo, int hi) { return v < lo ? lo : v > hi ? hi : v; }
        protected override void OnRenderSizeChanged(SizeChangedInfo i) { base.OnRenderSizeChanged(i); if (fitPending) InvalidateVisual(); }
    }

    // ====================================================================== tab

    class SliceView : Grid
    {
        /// <summary>Raised with the output folders after a successful slice.</summary>
        public event Action<string[]> Done;

        Sheet sheet;
        SliceCanvas canvas = new SliceCanvas();
        int mode;
        // grid
        int cols = 4, rows = 4, cw = 64, ch = 64, offX, offY, spX, spY; bool skipEmpty = true;
        // auto-detect / background
        int alphaThr = 0, minSize = 4, mergeDist = 0, keyTol = 10; bool keyBg, keyAuto = true, removeBg = true; int keyColor = 0xFF00FF;
        // data
        bool restore = true;
        // frames
        bool trim, sameSize, skipDupes = true; int anchor = 0, pad = 0;
        // rows / naming
        bool rowsAsClips; List<string> rowNames = new List<string>();
        string pattern = "{name}_{index}"; int startIndex = 0, digits = 0;
        bool edited;
        HashSet<string> offKeys = new HashSet<string>();

        TextBlock info = new TextBlock(), hint = new TextBlock(), cutInfo = new TextBlock(), editNote = new TextBlock();
        TextBox nameBox = new TextBox(), outBox = new TextBox(), patternBox = new TextBox();
        ComboBox modeBox;
        StackPanel gridOpts = new StackPanel(), countOpts = new StackPanel(), sizeOpts = new StackPanel(), autoOpts = new StackPanel(), dataOpts = new StackPanel(),
                   rowNamesPanel = new StackPanel(), keyOpts = new StackPanel();
        Border editBar = new Border();
        Button go;
        NumBox nCols, nRows, nCw, nCh, nOffX, nOffY, nSpX, nSpY;
        DispatcherTimer redetect;

        // preview
        Image prevImg = new Image(); TextBlock prevInfo = new TextBlock(); DispatcherTimer prevTimer = new DispatcherTimer();
        List<BitmapSource> prevFrames = new List<BitmapSource>(); int prevIndex; bool prevPlay = true; int prevFps = 12; Button prevPlayBtn;

        static readonly string[] Modes = { "Grid — columns × rows", "Grid — cell size", "Auto-detect (transparency / background)", "From Unity .meta / JSON" };
        static readonly string[] Anchors = { "Bottom centre", "Centre", "Top centre", "Bottom left", "Bottom right", "Top left" };
        static readonly double[,] AnchorXY = { { .5, 1 }, { .5, .5 }, { .5, 0 }, { 0, 1 }, { 1, 1 }, { 0, 0 } };

        public SliceView()
        {
            Margin = new Thickness(8, 0, 8, 0);
            ColumnDefinitions.Add(new ColumnDefinition());
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(4) });
            ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(390) });

            // ---- left: canvas
            Border pb = new Border(); pb.CornerRadius = new CornerRadius(8); pb.SetResourceReference(Border.BackgroundProperty, "Panel"); pb.ClipToBounds = true;
            DockPanel left = new DockPanel();
            DockPanel bar = new DockPanel(); bar.Margin = new Thickness(12, 8, 10, 8); DockPanel.SetDock(bar, Dock.Top);
            TextBlock title = U.Header("Slice Sheet"); title.Margin = new Thickness(0); title.VerticalAlignment = VerticalAlignment.Center; bar.Children.Add(title);
            StackPanel tools = new StackPanel(); tools.Orientation = Orientation.Horizontal; tools.HorizontalAlignment = HorizontalAlignment.Right;
            Button fit = new Button(); fit.Content = "Fit"; fit.Padding = new Thickness(10, 3, 10, 3); fit.Click += delegate { canvas.Fit(); }; tools.Children.Add(fit);
            CheckBox nums = U.Check("Numbers", true, delegate(bool v) { canvas.ShowNumbers = v; canvas.InvalidateVisual(); }, "Show the output order on every frame");
            nums.Style = (Style)Application.Current.FindResource("Switch"); nums.Margin = new Thickness(14, 0, 0, 0); nums.VerticalAlignment = VerticalAlignment.Center; tools.Children.Add(nums);
            bar.Children.Add(tools);
            left.Children.Add(bar);
            TextBlock help = new TextBlock(); help.FontSize = 11; help.Margin = new Thickness(12, 4, 12, 8); help.TextWrapping = TextWrapping.Wrap; help.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            help.Text = "Wheel: zoom · Middle-drag or Space+drag: pan · Drag on empty: new box · Drag a box: move · Drag its edges: resize · Arrows: nudge (Shift ×10) · Double-click or E: exclude / include · Del: delete";
            DockPanel.SetDock(help, Dock.Bottom); left.Children.Add(help);
            Grid cg = new Grid(); cg.Margin = new Thickness(8, 0, 8, 0);
            hint.Text = "Drop a sprite sheet here, press Choose sheet…, or Batch slice… for many sheets.\nIf a Unity .meta or TexturePacker .json sits next to a sheet, its frames are cut exactly as packed, with their names.";
            hint.TextAlignment = TextAlignment.Center; hint.HorizontalAlignment = HorizontalAlignment.Center; hint.VerticalAlignment = VerticalAlignment.Center;
            hint.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); hint.TextWrapping = TextWrapping.Wrap; hint.Margin = new Thickness(40); hint.IsHitTestVisible = false;
            cg.Children.Add(canvas); cg.Children.Add(hint);
            left.Children.Add(cg);
            pb.Child = left;
            Children.Add(pb);
            canvas.NumberOf = delegate(Cut c) { return OutputIndex(c); };
            canvas.Edited += delegate { edited = true; SyncEdited(); RememberOff(); Refresh(false); };
            canvas.SelectionChanged += delegate { Refresh(false); };

            // ---- right: settings
            Border rb = new Border(); rb.CornerRadius = new CornerRadius(8); rb.SetResourceReference(Border.BackgroundProperty, "Panel"); Grid.SetColumn(rb, 2);
            StackPanel sp = new StackPanel(); sp.Margin = new Thickness(14, 0, 14, 16);
            ScrollViewer sv = new ScrollViewer(); sv.Content = sp; sv.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            rb.Child = sv; Children.Add(rb);
            Action<UIElement> add = delegate(UIElement e) { sp.Children.Add(e); };

            // preview
            add(U.Header("Preview"));
            Border prevBox = new Border(); prevBox.Height = 150; prevBox.CornerRadius = new CornerRadius(6); prevBox.Background = SheetView.Checker; prevBox.ClipToBounds = true;
            prevImg.Stretch = Stretch.Uniform; prevImg.StretchDirection = StretchDirection.Both; prevImg.Margin = new Thickness(8);
            RenderOptions.SetBitmapScalingMode(prevImg, BitmapScalingMode.NearestNeighbor);
            prevBox.Child = prevImg; add(prevBox);
            DockPanel pc = new DockPanel(); pc.Margin = new Thickness(0, 4, 0, 0);
            StackPanel pcb = new StackPanel(); pcb.Orientation = Orientation.Horizontal; DockPanel.SetDock(pcb, Dock.Right);
            pcb.Children.Add(U.Tool("\uE76B", null, "Previous frame", delegate { prevPlay = false; SyncPlay(); StepPrev(-1); }));
            prevPlayBtn = U.Tool("\uE769", null, "Play / pause", delegate { prevPlay = !prevPlay; SyncPlay(); });
            pcb.Children.Add(prevPlayBtn);
            pcb.Children.Add(U.Tool("\uE76C", null, "Next frame", delegate { prevPlay = false; SyncPlay(); StepPrev(1); }));
            NumBox fpsBox = new NumBox(prevFps, 1, 60, true, delegate(double v) { prevFps = (int)v; prevTimer.Interval = TimeSpan.FromMilliseconds(1000.0 / prevFps); });
            fpsBox.Width = 64; fpsBox.Margin = new Thickness(6, 0, 0, 0); fpsBox.ToolTip = "Preview frames per second"; pcb.Children.Add(fpsBox);
            pc.Children.Add(pcb);
            prevInfo.VerticalAlignment = VerticalAlignment.Center; prevInfo.FontSize = 12; prevInfo.TextTrimming = TextTrimming.CharacterEllipsis; prevInfo.SetResourceReference(TextBlock.ForegroundProperty, "Dim");
            pc.Children.Add(prevInfo); add(pc);
            prevTimer.Interval = TimeSpan.FromMilliseconds(1000.0 / prevFps);
            prevTimer.Tick += delegate { StepPrev(1); };

            // sheet
            add(U.Header("Sheet"));
            StackPanel sb = new StackPanel(); sb.Orientation = Orientation.Horizontal;
            Button open = new Button(); open.Content = "Choose sheet…"; open.Padding = new Thickness(12, 5, 12, 5); open.Click += delegate { Choose(); };
            Button batch = new Button(); batch.Content = "Batch slice…"; batch.Padding = new Thickness(12, 5, 12, 5); batch.Margin = new Thickness(6, 0, 0, 0);
            batch.ToolTip = "Slice many sheets in one go with the settings below (hand edits are not used)"; batch.Click += delegate { Batch(); };
            sb.Children.Add(open); sb.Children.Add(batch); add(sb);
            info.Margin = new Thickness(0, 6, 0, 0); info.TextWrapping = TextWrapping.Wrap; info.SetResourceReference(TextBlock.ForegroundProperty, "Dim"); add(info);

            // slice by
            add(U.Header("Slice by"));
            modeBox = U.Combo(Modes, 0, delegate(int i) { mode = i; Sync(); Detect(); });
            add(modeBox);
            nCols = new NumBox(cols, 1, 512, true, delegate(double v) { cols = (int)v; Detect(); });
            nRows = new NumBox(rows, 1, 512, true, delegate(double v) { rows = (int)v; Detect(); });
            countOpts.Children.Add(U.Row("Columns", nCols, null)); countOpts.Children.Add(U.Row("Rows", nRows, null));
            nCw = new NumBox(cw, 1, 8192, true, delegate(double v) { cw = (int)v; Detect(); });
            nCh = new NumBox(ch, 1, 8192, true, delegate(double v) { ch = (int)v; Detect(); });
            sizeOpts.Children.Add(U.Row("Cell width", nCw, null)); sizeOpts.Children.Add(U.Row("Cell height", nCh, null));
            gridOpts.Children.Add(countOpts); gridOpts.Children.Add(sizeOpts);
            nOffX = new NumBox(0, 0, 8192, true, delegate(double v) { offX = (int)v; Detect(); });
            nOffY = new NumBox(0, 0, 8192, true, delegate(double v) { offY = (int)v; Detect(); });
            nSpX = new NumBox(0, 0, 1024, true, delegate(double v) { spX = (int)v; Detect(); });
            nSpY = new NumBox(0, 0, 1024, true, delegate(double v) { spY = (int)v; Detect(); });
            gridOpts.Children.Add(U.Row("Offset X / Y", Pair(nOffX, nOffY), "Empty margin before the first cell"));
            gridOpts.Children.Add(U.Row("Spacing X / Y", Pair(nSpX, nSpY), "Gap between cells"));
            gridOpts.Children.Add(U.Check("Skip empty cells", skipEmpty, delegate(bool v) { skipEmpty = v; Detect(); }, null));
            Button find = new Button(); find.Content = "Auto-find the grid"; find.Padding = new Thickness(10, 3, 10, 3); find.HorizontalAlignment = HorizontalAlignment.Left; find.Margin = new Thickness(0, 4, 0, 0);
            find.ToolTip = "Measures the empty gaps between frames and fills in cell size, offset, spacing, columns and rows";
            find.Click += delegate { FindGrid(); };
            gridOpts.Children.Add(find);
            add(gridOpts);
            autoOpts.Children.Add(U.SliderRow("Ignore pieces under", minSize, 0, 128, " px", delegate(double v) { minSize = (int)v; Detect(); }, "Specks and loose pixels smaller than this (in both directions) are not frames"));
            autoOpts.Children.Add(U.SliderRow("Merge within", mergeDist, 0, 64, " px", delegate(double v) { mergeDist = (int)v; Detect(); }, "Pieces closer than this become one frame (a sword, a shadow, sparks next to a character)"));
            add(autoOpts);
            dataOpts.Children.Add(U.Check("Restore original size (JSON trim data)", restore, delegate(bool v) { restore = v; Refresh(true); }, "TexturePacker-style JSON keeps each frame's untrimmed size and offset. A Unity .meta has no such data."));
            add(dataOpts);

            // background
            add(U.Header("Background"));
            add(U.SliderRow("Alpha threshold", alphaThr, 0, 254, "", delegate(double v) { alphaThr = (int)v; Detect(); }, "Pixels with alpha at or below this count as empty (detection, empty cells and trim)"));
            add(U.Check("Key out a solid background colour", keyBg, delegate(bool v) { keyBg = v; keyOpts.Visibility = v ? Visibility.Visible : Visibility.Collapsed; Detect(); }, "For sheets without transparency (magenta, green, black …)"));
            TextBox hex = new TextBox(); hex.Width = 80; hex.Text = "#" + keyColor.ToString("X6");
            hex.LostKeyboardFocus += delegate
            {
                int c; string t = hex.Text.Trim().TrimStart('#');
                if (t.Length == 6 && int.TryParse(t, NumberStyles.HexNumber, null, out c)) { keyColor = c; keyAuto = false; Detect(); } else hex.Text = "#" + keyColor.ToString("X6");
            };
            CheckBox autoKey = U.Check("Pick from the top-left pixel", keyAuto, delegate(bool v) { keyAuto = v; hex.IsEnabled = !v; Detect(); }, null);
            hex.IsEnabled = !keyAuto;
            keyOpts.Children.Add(autoKey);
            keyOpts.Children.Add(U.Row("Colour", hex, null));
            keyOpts.Children.Add(U.SliderRow("Tolerance", keyTol, 0, 100, "%", delegate(double v) { keyTol = (int)v; Detect(); }, null));
            keyOpts.Children.Add(U.Check("Make it transparent in the frames", removeBg, delegate(bool v) { removeBg = v; Refresh(true); }, null));
            keyOpts.Visibility = Visibility.Collapsed;
            add(keyOpts);

            // cuts
            add(U.Header("Frames"));
            cutInfo.TextWrapping = TextWrapping.Wrap; add(cutInfo);
            editBar.CornerRadius = new CornerRadius(5); editBar.Padding = new Thickness(8, 5, 8, 5); editBar.Margin = new Thickness(0, 4, 0, 4);
            editBar.Background = new SolidColorBrush(Color.FromArgb(60, 0xE8, 0xB9, 0x4A));
            DockPanel eb = new DockPanel();
            Button redo = new Button(); redo.Content = "Re-detect"; redo.Padding = new Thickness(8, 1, 8, 1); DockPanel.SetDock(redo, Dock.Right);
            redo.Click += delegate { edited = false; offKeys.Clear(); SyncEdited(); Detect(); };
            eb.Children.Add(redo);
            editNote.Text = "Hand edits — settings changes won't re-detect"; editNote.TextWrapping = TextWrapping.Wrap; editNote.VerticalAlignment = VerticalAlignment.Center; eb.Children.Add(editNote);
            editBar.Child = eb; editBar.Visibility = Visibility.Collapsed; add(editBar);
            add(U.Check("Skip duplicate frames (identical pixels)", skipDupes, delegate(bool v) { skipDupes = v; Refresh(true); }, "Leaves out pixel-for-pixel copies — e.g. the reversed half of a ping-pong sheet"));
            add(U.Check("Trim transparent edges", trim, delegate(bool v) { trim = v; Refresh(true); }, "Cut every frame down to its visible pixels"));
            Grid anchorRow = U.Row("Anchor", U.Combo(Anchors, anchor, delegate(int i) { anchor = i; Refresh(true); }), "Where each frame sits inside the shared size — bottom centre keeps feet on one line");
            anchorRow.Visibility = sameSize ? Visibility.Visible : Visibility.Collapsed;
            add(U.Check("Same size for all frames", sameSize, delegate(bool v) { sameSize = v; anchorRow.Visibility = v ? Visibility.Visible : Visibility.Collapsed; Refresh(true); }, "Every frame gets the size of the largest one, placed by the anchor — keeps animations from jittering"));
            add(anchorRow);
            add(U.Row("Extra padding", new NumBox(pad, 0, 512, true, delegate(double v) { pad = (int)v; Refresh(true); }), "Transparent pixels added around every frame"));

            // rows
            add(U.Header("Rows"));
            add(U.Check("Each row becomes a clip", rowsAsClips, delegate(bool v) { rowsAsClips = v; rowNamesPanel.Visibility = v ? Visibility.Visible : Visibility.Collapsed; BuildRowNames(); Refresh(false); },
                "Each row of frames goes into its own sub-folder (idle, run, attack …) — AnimSheet then makes one clip per row"));
            rowNamesPanel.Visibility = Visibility.Collapsed; add(rowNamesPanel);

            // naming
            add(U.Header("Naming"));
            nameBox.Text = "frame"; nameBox.LostKeyboardFocus += delegate { Refresh(false); };
            add(U.Row("Name", nameBox, "{name} in the pattern"));
            patternBox.Text = pattern;
            patternBox.LostKeyboardFocus += delegate { string v = patternBox.Text.Trim(); if (v.Length == 0) v = "{name}_{index}"; pattern = v; patternBox.Text = v; Refresh(false); };
            add(U.Row("Pattern", patternBox, "{name} the name above · {index} frame number · {row} row name · {col} position in the row · {sprite} the sprite's own name (from .meta / JSON)"));
            add(U.Row("Start number", new NumBox(startIndex, 0, 100000, true, delegate(double v) { startIndex = (int)v; Refresh(false); }), "First {index}"));
            add(U.Row("Digits", new NumBox(digits, 0, 8, true, delegate(double v) { digits = (int)v; Refresh(false); }), "Zero padding of {index}; 0 = automatic"));

            // output
            add(U.Header("Output"));
            DockPanel od = new DockPanel();
            Button br = new Button(); br.Content = "…"; br.Padding = new Thickness(8, 2, 8, 2); br.Margin = new Thickness(4, 0, 0, 0); DockPanel.SetDock(br, Dock.Right);
            br.Click += delegate
            {
                using (System.Windows.Forms.FolderBrowserDialog d = new System.Windows.Forms.FolderBrowserDialog())
                    if (d.ShowDialog() == System.Windows.Forms.DialogResult.OK) outBox.Text = d.SelectedPath;
            };
            od.Children.Add(br); od.Children.Add(outBox);
            add(U.Row("Folder", od, "A new folder is fine — it is created and then added to the project"));
            go = new Button(); go.Content = "Slice and add to project"; go.Style = (Style)Application.Current.FindResource("AccentBtn"); go.IsEnabled = false;
            go.HorizontalAlignment = HorizontalAlignment.Right; go.Margin = new Thickness(0, 18, 0, 0);
            go.Click += delegate { Slice(); };
            add(go);

            redetect = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(120) };
            redetect.Tick += delegate { redetect.Stop(); DetectNow(); };
            IsVisibleChanged += delegate { SyncPlay(); };
            Sync();
        }

        Window Owner { get { return Window.GetWindow(this); } }

        static Grid Pair(FrameworkElement a, FrameworkElement b)
        {
            Grid g = new Grid(); g.ColumnDefinitions.Add(new ColumnDefinition()); g.ColumnDefinitions.Add(new ColumnDefinition());
            b.Margin = new Thickness(4, 0, 0, 0); Grid.SetColumn(b, 1); g.Children.Add(a); g.Children.Add(b);
            return g;
        }

        void Sync()
        {
            gridOpts.Visibility = mode < 2 ? Visibility.Visible : Visibility.Collapsed;
            countOpts.Visibility = mode == 0 ? Visibility.Visible : Visibility.Collapsed;
            sizeOpts.Visibility = mode == 1 ? Visibility.Visible : Visibility.Collapsed;
            autoOpts.Visibility = mode == 2 ? Visibility.Visible : Visibility.Collapsed;
            dataOpts.Visibility = mode == 3 ? Visibility.Visible : Visibility.Collapsed;
        }

        void SyncEdited() { editBar.Visibility = edited ? Visibility.Visible : Visibility.Collapsed; }

        void SyncPlay()
        {
            ((TextBlock)((StackPanel)prevPlayBtn.Content).Children[0]).Text = prevPlay ? "\uE769" : "\uE768";
            prevTimer.IsEnabled = prevPlay && IsVisible && prevFrames.Count > 1;
        }

        // ------------------------------------------------------------------ loading

        void Choose()
        {
            Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog();
            d.Filter = "Images|*.png;*.tga;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff";
            if (d.ShowDialog(Owner) != true) return;
            Load(d.FileName);
        }

        static Sheet Open(string file)
        {
            Sheet s = new Sheet(); s.Path = file;
            s.Px = Img.Load(file, out s.W, out s.H);
            s.Data = ReadData(s, out s.DataSource);
            return s;
        }

        /// <summary>Loads a sheet; picks the .meta / JSON slicing automatically when one sits next to it.</summary>
        public void Load(string file)
        {
            try { sheet = Open(file); }
            catch (Exception ex) { U.Info(Owner, "Slice sheet", "Could not load the image:\n" + ex.Message); return; }
            canvas.S = sheet; canvas.Bmp = Img.ToBitmap(sheet.Px, sheet.W, sheet.H); canvas.Sel = null; canvas.Fit();
            hint.Visibility = Visibility.Collapsed;
            string stem = Path.GetFileNameWithoutExtension(file);
            nameBox.Text = stem;
            outBox.Text = Path.Combine(Path.GetDirectoryName(file), stem + "_frames");
            edited = false; offKeys.Clear(); SyncEdited();
            go.IsEnabled = true;
            if (sheet.Data != null && sheet.Data.Count > 0)
            {
                mode = 3; modeBox.SelectedIndex = 3;
                if (pattern == "{name}_{index}") { pattern = "{sprite}"; patternBox.Text = pattern; }
            }
            else
            {
                if (mode == 3) { mode = 0; modeBox.SelectedIndex = 0; }
                if (pattern == "{sprite}") { pattern = "{name}_{index}"; patternBox.Text = pattern; }
            }
            Sync();
            DetectNow();
        }

        // ------------------------------------------------------------------ .meta / JSON

        static List<Cut> ReadData(Sheet s, out string source)
        {
            source = null;
            try
            {
                string meta = s.Path + ".meta";
                if (File.Exists(meta)) { List<Cut> m = ReadMeta(meta, s); if (m.Count > 0) { source = Path.GetFileName(meta); return m; } }
                string json = Path.ChangeExtension(s.Path, ".json");
                if (File.Exists(json)) { List<Cut> j = ReadJson(json, s); if (j.Count > 0) { source = Path.GetFileName(json); return j; } }
            }
            catch { }
            return null;
        }

        static string Unq(string v)
        {
            v = v.Trim();
            if (v.Length >= 2 && v[0] == '\'' && v[v.Length - 1] == '\'') return v.Substring(1, v.Length - 2).Replace("''", "'");
            if (v.Length >= 2 && v[0] == '"' && v[v.Length - 1] == '"') return v.Substring(1, v.Length - 2);
            return v;
        }

        /// <summary>Unity TextureImporter: spriteSheet.sprites[].name + rect (y measured from the bottom).</summary>
        static List<Cut> ReadMeta(string file, Sheet s)
        {
            List<Cut> r = new List<Cut>();
            string[] lines = File.ReadAllLines(file);
            bool inSprites = false;
            for (int i = 0; i < lines.Length; i++)
            {
                string t = lines[i].Trim();
                if (t == "sprites:") { inSprites = true; continue; }
                if (!inSprites) continue;
                if (t.StartsWith("outline:") && lines[i].Length - lines[i].TrimStart().Length <= 4) break;
                if (!t.StartsWith("name:")) continue;
                Cut c = new Cut(); c.Name = Unq(t.Substring(5));
                int x = -1, y = -1, w = -1, h = -1;
                for (int k = i + 1; k < Math.Min(lines.Length, i + 8); k++)
                {
                    Match m = Regex.Match(lines[k].Trim(), @"^(x|y|width|height):\s*([-\d.]+)");
                    if (!m.Success) continue;
                    int v = (int)Math.Round(double.Parse(m.Groups[2].Value, CultureInfo.InvariantCulture));
                    if (m.Groups[1].Value == "x") x = v; else if (m.Groups[1].Value == "y") y = v; else if (m.Groups[1].Value == "width") w = v; else h = v;
                }
                if (x < 0 || y < 0 || w <= 0 || h <= 0) continue;
                c.R = new Int32Rect(x, s.H - y - h, w, h);
                if (c.R.Y < 0 || c.R.X + w > s.W || c.R.Y + h > s.H) continue;
                r.Add(c);
            }
            return r;
        }

        /// <summary>TexturePacker JSON (hash or array): frame, rotated, spriteSourceSize, sourceSize.</summary>
        static List<Cut> ReadJson(string file, Sheet s)
        {
            List<Cut> r = new List<Cut>();
            object root = new System.Web.Script.Serialization.JavaScriptSerializer { MaxJsonLength = int.MaxValue }.DeserializeObject(File.ReadAllText(file));
            Dictionary<string, object> d = root as Dictionary<string, object>;
            if (d == null || !d.ContainsKey("frames")) return r;
            List<KeyValuePair<string, Dictionary<string, object>>> frames = new List<KeyValuePair<string, Dictionary<string, object>>>();
            if (d["frames"] is Dictionary<string, object>)
                foreach (KeyValuePair<string, object> kv in (Dictionary<string, object>)d["frames"]) frames.Add(new KeyValuePair<string, Dictionary<string, object>>(kv.Key, kv.Value as Dictionary<string, object>));
            else if (d["frames"] is object[])
                foreach (object o in (object[])d["frames"]) { Dictionary<string, object> f = o as Dictionary<string, object>; if (f != null) frames.Add(new KeyValuePair<string, Dictionary<string, object>>(Convert.ToString(f.ContainsKey("filename") ? f["filename"] : ""), f)); }
            foreach (KeyValuePair<string, Dictionary<string, object>> kv in frames)
            {
                Dictionary<string, object> f = kv.Value; if (f == null || !f.ContainsKey("frame")) continue;
                Dictionary<string, object> fr = (Dictionary<string, object>)f["frame"];
                Cut c = new Cut(); c.Name = Path.GetFileNameWithoutExtension(kv.Key);
                c.Rot = f.ContainsKey("rotated") && Convert.ToBoolean(f["rotated"]);
                int w = I(fr, "w"), h = I(fr, "h");
                c.R = new Int32Rect(I(fr, "x"), I(fr, "y"), c.Rot ? h : w, c.Rot ? w : h);
                c.SrcW = w; c.SrcH = h;
                if (f.ContainsKey("sourceSize")) { Dictionary<string, object> ss = (Dictionary<string, object>)f["sourceSize"]; c.SrcW = I(ss, "w"); c.SrcH = I(ss, "h"); }
                if (f.ContainsKey("spriteSourceSize")) { Dictionary<string, object> so = (Dictionary<string, object>)f["spriteSourceSize"]; c.OffX = I(so, "x"); c.OffY = I(so, "y"); }
                if (c.R.X < 0 || c.R.Y < 0 || c.R.X + c.R.Width > s.W || c.R.Y + c.R.Height > s.H) continue;
                r.Add(c);
            }
            return r;
        }

        static int I(Dictionary<string, object> d, string k) { return d.ContainsKey(k) ? Convert.ToInt32(d[k], CultureInfo.InvariantCulture) : 0; }

        // ------------------------------------------------------------------ detection

        int KeyColorFor(Sheet s)
        {
            if (!keyAuto) return keyColor;
            return (s.Px[2] << 16) | (s.Px[1] << 8) | s.Px[0];
        }

        /// <summary>Per-pixel "empty" mask: alpha at or below the threshold, or close to the keyed background colour.</summary>
        bool[] EmptyMask(Sheet s)
        {
            int n = s.W * s.H; bool[] e = new bool[n];
            int k = KeyColorFor(s), kr = (k >> 16) & 255, kg = (k >> 8) & 255, kb = k & 255;
            double tol = keyTol / 100.0 * 441.673;
            for (int i = 0; i < n; i++)
            {
                int o = i * 4;
                if (s.Px[o + 3] <= alphaThr) { e[i] = true; continue; }
                if (keyBg)
                {
                    int dr = s.Px[o + 2] - kr, dg = s.Px[o + 1] - kg, db = s.Px[o] - kb;
                    if (Math.Sqrt(dr * dr + dg * dg + db * db) <= tol) e[i] = true;
                }
            }
            return e;
        }

        void Detect() { if (!edited) { redetect.Stop(); redetect.Start(); } else Refresh(true); }

        void DetectNow()
        {
            if (sheet == null) { Refresh(true); return; }
            canvas.Cuts = Run(sheet);
            foreach (Cut c in canvas.Cuts) if (offKeys.Contains(Key(c))) c.Off = true;
            canvas.Sel = null;
            Refresh(true);
        }

        static string Key(Cut c) { return c.R.X + "," + c.R.Y + "," + c.R.Width + "," + c.R.Height; }
        void RememberOff() { offKeys.Clear(); foreach (Cut c in canvas.Cuts) if (c.Off) offKeys.Add(Key(c)); }

        /// <summary>Cuts for a sheet with the current settings (also used by batch).</summary>
        List<Cut> Run(Sheet s)
        {
            List<Cut> r = new List<Cut>();
            if (mode == 3)
            {
                if (s.Data != null) foreach (Cut c in s.Data) r.Add(c.Copy());
                AssignRows(r, false);
                return r;
            }
            bool[] empty = EmptyMask(s);
            if (mode == 2) { foreach (Int32Rect R in Islands(s, empty)) { Cut c = new Cut(); c.R = R; r.Add(c); } AssignRows(r, false); return r; }
            int w, h, cc, ro;
            if (mode == 0) { cc = cols; ro = rows; w = (s.W - offX - spX * (cc - 1)) / cc; h = (s.H - offY - spY * (ro - 1)) / ro; }
            else { w = cw; h = ch; cc = Math.Max(0, (s.W - offX + spX) / (cw + spX)); ro = Math.Max(0, (s.H - offY + spY) / (ch + spY)); }
            if (w < 1 || h < 1) return r;
            for (int y = 0; y < ro; y++)
                for (int x = 0; x < cc; x++)
                {
                    Int32Rect cell = new Int32Rect(offX + x * (w + spX), offY + y * (h + spY), w, h);
                    if (cell.X + w > s.W || cell.Y + h > s.H) continue;
                    if (skipEmpty && AllEmpty(s, empty, cell)) continue;
                    Cut c = new Cut(); c.R = cell; c.Row = y; r.Add(c);
                }
            AssignRows(r, true);
            return r;
        }

        static bool AllEmpty(Sheet s, bool[] e, Int32Rect c)
        {
            for (int y = c.Y; y < c.Y + c.Height; y++)
                for (int x = c.X; x < c.X + c.Width; x++)
                    if (!e[y * s.W + x]) return false;
            return true;
        }

        List<Int32Rect> Islands(Sheet s, bool[] empty)
        {
            int W = s.W, H = s.H;
            bool[] seen = new bool[W * H];
            List<Int32Rect> boxes = new List<Int32Rect>();
            Stack<int> st = new Stack<int>();
            for (int i = 0; i < seen.Length; i++)
            {
                if (seen[i] || empty[i]) continue;
                int minX = W, minY = H, maxX = -1, maxY = -1;
                seen[i] = true; st.Push(i);
                while (st.Count > 0)
                {
                    int p = st.Pop(), x = p % W, y = p / W;
                    if (x < minX) minX = x; if (x > maxX) maxX = x; if (y < minY) minY = y; if (y > maxY) maxY = y;
                    for (int dy = -1; dy <= 1; dy++)
                        for (int dx = -1; dx <= 1; dx++)
                        {
                            int xx = x + dx, yy = y + dy;
                            if (xx < 0 || yy < 0 || xx >= W || yy >= H) continue;
                            int q = yy * W + xx;
                            if (!seen[q] && !empty[q]) { seen[q] = true; st.Push(q); }
                        }
                }
                boxes.Add(new Int32Rect(minX, minY, maxX - minX + 1, maxY - minY + 1));
            }
            // merge pieces that overlap or sit within the merge distance
            bool merged = true;
            while (merged)
            {
                merged = false;
                for (int a = 0; a < boxes.Count && !merged; a++)
                    for (int b = a + 1; b < boxes.Count && !merged; b++)
                    {
                        Int32Rect A = boxes[a], B = boxes[b]; int m = mergeDist;
                        if (A.X - m <= B.X + B.Width && B.X - m <= A.X + A.Width && A.Y - m <= B.Y + B.Height && B.Y - m <= A.Y + A.Height)
                        {
                            int x0 = Math.Min(A.X, B.X), y0 = Math.Min(A.Y, B.Y), x1 = Math.Max(A.X + A.Width, B.X + B.Width), y1 = Math.Max(A.Y + A.Height, B.Y + B.Height);
                            boxes[a] = new Int32Rect(x0, y0, x1 - x0, y1 - y0); boxes.RemoveAt(b); merged = true;
                        }
                    }
            }
            boxes.RemoveAll(delegate(Int32Rect b) { return b.Width < minSize && b.Height < minSize; });
            return boxes;
        }

        /// <summary>Groups cuts into rows (by vertical centre) and sorts them in reading order.</summary>
        static void AssignRows(List<Cut> cuts, bool keepGridRows)
        {
            if (keepGridRows)
            {
                cuts.Sort(delegate(Cut a, Cut b) { int c = a.Row.CompareTo(b.Row); return c != 0 ? c : a.R.X.CompareTo(b.R.X); });
                int idx = -1, last = int.MinValue, col = 0;
                foreach (Cut c in cuts) { if (c.Row != last) { idx++; last = c.Row; col = 0; } c.Row = idx; c.Col = col++; }
                return;
            }
            List<Cut> byY = new List<Cut>(cuts);
            byY.Sort(delegate(Cut a, Cut b) { return (a.R.Y + a.R.Height / 2).CompareTo(b.R.Y + b.R.Height / 2); });
            List<Cut> ordered = new List<Cut>();
            int start = 0, row = 0;
            while (start < byY.Count)
            {
                int end = start + 1;
                double bottom = byY[start].R.Y + byY[start].R.Height;
                while (end < byY.Count && byY[end].R.Y + byY[end].R.Height / 2.0 < bottom) { bottom = Math.Max(bottom, byY[end].R.Y + byY[end].R.Height); end++; }
                List<Cut> r = byY.GetRange(start, end - start);
                r.Sort(delegate(Cut a, Cut b) { return a.R.X.CompareTo(b.R.X); });
                for (int i = 0; i < r.Count; i++) { r[i].Row = row; r[i].Col = i; }
                ordered.AddRange(r);
                row++; start = end;
            }
            bool fromData = false; foreach (Cut c in cuts) if (c.Name != null) { fromData = true; break; }
            if (!fromData) { cuts.Clear(); cuts.AddRange(ordered); }   // .meta / JSON keep their own order
        }

        /// <summary>Measures the empty gaps between frames and fills in the grid settings.</summary>
        void FindGrid()
        {
            if (sheet == null) return;
            bool[] e = EmptyMask(sheet);
            int W = sheet.W, H = sheet.H;
            bool[] colUsed = new bool[W], rowUsed = new bool[H];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (!e[y * W + x]) { colUsed[x] = true; rowUsed[y] = true; }
            List<int[]> xs = Runs(colUsed), ys = Runs(rowUsed);
            if (xs.Count < 1 || ys.Count < 1) { U.Info(Owner, "Auto-find the grid", "The sheet looks empty with the current alpha threshold / background settings."); return; }
            int pw, ph, ox0, oy0;
            if (!Pitch(xs, W, out pw, out ox0) | !Pitch(ys, H, out ph, out oy0))
            {
                U.Info(Owner, "Auto-find the grid", "No clear gaps between the frames, so the grid can't be measured. Enter the columns × rows instead.");
                return;
            }
            mode = 1; modeBox.SelectedIndex = 1;
            cw = pw; ch = ph; offX = ox0; offY = oy0; spX = 0; spY = 0;
            cols = Math.Max(1, (W - ox0) / pw); rows = Math.Max(1, (H - oy0) / ph);
            nCw.Value = cw; nCh.Value = ch; nOffX.Value = offX; nOffY.Value = offY; nSpX.Value = 0; nSpY.Value = 0; nCols.Value = cols; nRows.Value = rows;
            edited = false; offKeys.Clear(); SyncEdited();
            Sync(); DetectNow();
        }

        static List<int[]> Runs(bool[] used)
        {
            List<int[]> r = new List<int[]>(); int s = -1;
            for (int i = 0; i <= used.Length; i++)
            {
                bool u = i < used.Length && used[i];
                if (u && s < 0) s = i;
                if (!u && s >= 0) { r.Add(new[] { s, i }); s = -1; }
            }
            return r;
        }

        /// <summary>Cell pitch = median distance between run starts; content centred in each cell.</summary>
        static bool Pitch(List<int[]> runs, int size, out int pitch, out int offset)
        {
            pitch = size; offset = 0;
            if (runs.Count == 1) { pitch = size; offset = 0; return true; }
            List<int> d = new List<int>(), w = new List<int>();
            for (int i = 1; i < runs.Count; i++) d.Add(runs[i][0] - runs[i - 1][0]);
            foreach (int[] r in runs) w.Add(r[1] - r[0]);
            d.Sort(); w.Sort();
            pitch = d[d.Count / 2];
            int width = w[w.Count / 2];
            if (pitch <= 1) return false;
            // snap to an even split of the sheet when it is close (sheets are usually exact multiples)
            int n = (int)Math.Round((double)size / pitch);
            if (n > 0 && Math.Abs(size / (double)n - pitch) <= Math.Max(2, pitch * 0.03) && size % n == 0) pitch = size / n;
            offset = Math.Max(0, runs[0][0] - Math.Max(0, (pitch - width) / 2));
            if (size % pitch == 0) offset = 0;   // frames tile the whole sheet
            return true;
        }

        // ------------------------------------------------------------------ frames (shared by preview, slice and batch)

        class Piece { public Cut C; public byte[] Px; public int W, H, TX, TY, TW, TH; public ulong Hash; }

        List<Piece> Pieces(Sheet s, List<Cut> cuts)
        {
            List<Piece> list = new List<Piece>();
            int k = KeyColorFor(s), kr = (k >> 16) & 255, kg = (k >> 8) & 255, kb = k & 255; double tol = keyTol / 100.0 * 441.673;
            HashSet<ulong> seen = new HashSet<ulong>();
            foreach (Cut c in cuts)
            {
                if (c.Off) continue;
                Int32Rect r = c.R;
                int w = r.Width, h = r.Height;
                byte[] px = new byte[w * h * 4];
                for (int y = 0; y < h; y++) Buffer.BlockCopy(s.Px, ((r.Y + y) * s.W + r.X) * 4, px, y * w * 4, w * 4);
                if (keyBg && removeBg)
                    for (int i = 0; i < px.Length; i += 4)
                    {
                        int dr = px[i + 2] - kr, dg = px[i + 1] - kg, db = px[i] - kb;
                        if (Math.Sqrt(dr * dr + dg * dg + db * db) <= tol) { px[i] = px[i + 1] = px[i + 2] = px[i + 3] = 0; }
                    }
                if (c.Rot) { px = RotateCCW(px, w, h); int t = w; w = h; h = t; }
                if (mode == 3 && restore && c.SrcW >= w && c.SrcH >= h && (c.SrcW != w || c.SrcH != h))
                {
                    byte[] o = new byte[c.SrcW * c.SrcH * 4];
                    for (int y = 0; y < h; y++) if (c.OffY + y < c.SrcH) Buffer.BlockCopy(px, y * w * 4, o, ((c.OffY + y) * c.SrcW + c.OffX) * 4, Math.Min(w, c.SrcW - c.OffX) * 4);
                    px = o; w = c.SrcW; h = c.SrcH;
                }
                Piece p = new Piece(); p.C = c; p.Px = px; p.W = w; p.H = h;
                if (trim) Img.TrimRect(px, w, h, alphaThr, 0, out p.TX, out p.TY, out p.TW, out p.TH);
                else { p.TX = 0; p.TY = 0; p.TW = w; p.TH = h; }
                p.Hash = Img.Hash(px, w, p.TX, p.TY, p.TW, p.TH, (ulong)(p.TW * 65536 + p.TH));
                if (skipDupes && !seen.Add(p.Hash)) continue;
                list.Add(p);
            }
            return list;
        }

        /// <summary>Final frame pixels: trimmed area placed into its own or the shared size, with padding and anchor.</summary>
        byte[] Compose(Piece p, int sw, int sh, out int W, out int H)
        {
            int cwid = sameSize ? sw : p.TW, chei = sameSize ? sh : p.TH;
            W = cwid + 2 * pad; H = chei + 2 * pad;
            byte[] o = new byte[W * H * 4];
            double ax = AnchorXY[anchor, 0], ay = AnchorXY[anchor, 1];
            int dx = pad + (int)Math.Round((cwid - p.TW) * ax), dy = pad + (int)Math.Round((chei - p.TH) * ay);
            for (int y = 0; y < p.TH; y++) Buffer.BlockCopy(p.Px, ((p.TY + y) * p.W + p.TX) * 4, o, ((dy + y) * W + dx) * 4, p.TW * 4);
            return o;
        }

        static byte[] RotateCCW(byte[] src, int w, int h)
        {
            byte[] r = new byte[w * h * 4];
            for (int y = 0; y < h; y++) for (int x = 0; x < w; x++) Buffer.BlockCopy(src, (y * w + x) * 4, r, ((w - 1 - x) * h + y) * 4, 4);
            return r;
        }

        /// <summary>Cuts in output order: by row first when rows become clips.</summary>
        List<Cut> Ordered(List<Cut> cuts)
        {
            List<Cut> r = new List<Cut>(cuts);
            if (rowsAsClips) { List<Cut> s = new List<Cut>(r); r.Sort(delegate(Cut a, Cut b) { int c = a.Row.CompareTo(b.Row); return c != 0 ? c : s.IndexOf(a).CompareTo(s.IndexOf(b)); }); }
            return r;
        }

        int OutputIndex(Cut c)
        {
            int i = 0;
            foreach (Cut x in Ordered(canvas.Cuts)) { if (x.Off) continue; if (x == c) return i; i++; }
            return -1;
        }

        // ------------------------------------------------------------------ rows, naming

        int RowCount(List<Cut> cuts) { int m = -1; foreach (Cut c in cuts) if (!c.Off && c.Row > m) m = c.Row; return m + 1; }

        string RowName(int r)
        {
            while (rowNames.Count <= r) rowNames.Add("row_" + (rowNames.Count + 1));
            string n = rowNames[r].Trim();
            return n.Length == 0 ? "row_" + (r + 1) : n;
        }

        void BuildRowNames()
        {
            rowNamesPanel.Children.Clear();
            if (!rowsAsClips) return;
            int n = RowCount(canvas.Cuts);
            for (int r = 0; r < n; r++)
            {
                int ri = r; RowName(r);
                int count = 0; foreach (Cut c in canvas.Cuts) if (!c.Off && c.Row == r) count++;
                TextBox tb = new TextBox(); tb.Text = rowNames[r];
                tb.LostKeyboardFocus += delegate { rowNames[ri] = tb.Text.Trim(); Refresh(false); };
                rowNamesPanel.Children.Add(U.Row("Row " + (r + 1) + " (" + count + ")", tb, "Folder / clip name for this row"));
            }
        }

        static string Safe(string n)
        {
            foreach (char c in Path.GetInvalidFileNameChars()) n = n.Replace(c, '_');
            n = n.Trim();
            return n.Length == 0 ? "frame" : n;
        }

        string FileName(Cut c, string baseName, int index, int count)
        {
            int dg = digits > 0 ? digits : (count + startIndex > 100 ? 3 : 2);
            string s = pattern;
            s = s.Replace("{name}", baseName).Replace("{index}", (index + startIndex).ToString(new string('0', dg)))
                 .Replace("{row}", RowName(c.Row)).Replace("{col}", (c.Col + startIndex).ToString(new string('0', dg)))
                 .Replace("{sprite}", c.Name ?? (baseName + "_" + (index + startIndex).ToString(new string('0', dg))));
            return Safe(s);
        }

        // ------------------------------------------------------------------ refresh / preview

        void Refresh(bool rebuildPreview)
        {
            canvas.InvalidateVisual();
            if (sheet == null) { info.Text = "No sheet loaded."; cutInfo.Text = ""; prevFrames.Clear(); prevImg.Source = null; prevInfo.Text = ""; SyncPlay(); return; }
            info.Text = Path.GetFileName(sheet.Path) + "  ·  " + sheet.W + "×" + sheet.H + (sheet.DataSource != null ? "  ·  " + sheet.DataSource + " found" : "");
            if (mode == 3 && (sheet.Data == null || sheet.Data.Count == 0)) info.Text += "\nNo .meta or .json with sprite data next to this sheet — use a grid or auto-detect.";
            int on = 0, off = 0; foreach (Cut c in canvas.Cuts) if (c.Off) off++; else on++;
            string t = on + " frames" + (off > 0 ? "  ·  " + off + " excluded" : "");
            if (rowsAsClips) t += "  ·  " + RowCount(canvas.Cuts) + " rows";
            if (canvas.Sel != null) t += "\nSelected: frame " + (OutputIndex(canvas.Sel) + 1) + ", row " + (canvas.Sel.Row + 1) + "  ·  " + canvas.Sel.R.Width + "×" + canvas.Sel.R.Height;
            cutInfo.Text = t;
            if (rowsAsClips && rowNamesPanel.Children.Count != RowCount(canvas.Cuts)) BuildRowNames();
            if (rebuildPreview) BuildPreview(); else UpdatePrevInfo();
        }

        void BuildPreview()
        {
            prevFrames.Clear();
            if (sheet != null)
            {
                List<Piece> ps = Pieces(sheet, Ordered(canvas.Cuts));
                int sw = 0, sh = 0; foreach (Piece p in ps) { sw = Math.Max(sw, p.TW); sh = Math.Max(sh, p.TH); }
                foreach (Piece p in ps)
                {
                    int W, H; byte[] o = Compose(p, sw, sh, out W, out H);
                    prevFrames.Add(Img.ToBitmap(o, W, H));
                    if (prevFrames.Count >= 400) break;
                }
            }
            if (prevIndex >= prevFrames.Count) prevIndex = 0;
            StepPrev(0);
            SyncPlay();
        }

        void StepPrev(int d)
        {
            if (prevFrames.Count == 0) { prevImg.Source = null; prevInfo.Text = "No frames"; return; }
            prevIndex = ((prevIndex + d) % prevFrames.Count + prevFrames.Count) % prevFrames.Count;
            prevImg.Source = prevFrames[prevIndex];
            BitmapSource b = prevFrames[prevIndex];
            prevImg.MaxWidth = b.PixelWidth * Math.Max(1, Math.Floor(Math.Min(340.0 / b.PixelWidth, 134.0 / b.PixelHeight)));
            prevImg.MaxHeight = b.PixelHeight * Math.Max(1, Math.Floor(Math.Min(340.0 / b.PixelWidth, 134.0 / b.PixelHeight)));
            UpdatePrevInfo();
        }

        void UpdatePrevInfo()
        {
            if (prevFrames.Count == 0) { prevInfo.Text = "No frames"; return; }
            BitmapSource b = prevFrames[Math.Min(prevIndex, prevFrames.Count - 1)];
            prevInfo.Text = "Frame " + (prevIndex + 1) + " / " + prevFrames.Count + "  ·  " + b.PixelWidth + "×" + b.PixelHeight;
        }

        // ------------------------------------------------------------------ slicing

        /// <summary>Writes the frames of one sheet. Returns the folder written.</summary>
        string Write(Sheet s, List<Cut> cuts, string dir, string baseName)
        {
            List<Piece> ps = Pieces(s, Ordered(cuts));
            if (ps.Count == 0) throw new InvalidOperationException("No frames found with these settings.");
            int sw = 0, sh = 0; foreach (Piece p in ps) { sw = Math.Max(sw, p.TW); sh = Math.Max(sh, p.TH); }
            Directory.CreateDirectory(dir);
            HashSet<string> used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            Dictionary<int, int> perRow = new Dictionary<int, int>(), rowCount = new Dictionary<int, int>();
            foreach (Piece p in ps) { int n; rowCount.TryGetValue(p.C.Row, out n); rowCount[p.C.Row] = n + 1; }
            for (int i = 0; i < ps.Count; i++)
            {
                Piece p = ps[i];
                int W, H; byte[] o = Compose(p, sw, sh, out W, out H);
                string folder = dir; int idx = i, cnt = ps.Count;
                if (rowsAsClips)
                {
                    folder = Path.Combine(dir, Safe(RowName(p.C.Row)));
                    Directory.CreateDirectory(folder);
                    int k; perRow.TryGetValue(p.C.Row, out k); perRow[p.C.Row] = k + 1; idx = k; cnt = rowCount[p.C.Row];
                }
                string fn = FileName(p.C, baseName, idx, cnt), u = fn; int dup = 2;
                while (!used.Add(Path.Combine(folder, u))) u = fn + "_" + (dup++);
                Img.SavePng(Path.Combine(folder, u + ".png"), o, W, H);
            }
            return dir;
        }

        void Slice()
        {
            if (sheet == null) return;
            string dir = outBox.Text.Trim(), name = nameBox.Text.Trim();
            if (dir.Length == 0) return;
            if (name.Length == 0) name = Path.GetFileNameWithoutExtension(sheet.Path);
            try { Write(sheet, canvas.Cuts, dir, name); if (Done != null) Done(new[] { dir }); }
            catch (Exception ex) { U.Info(Owner, "Slice sheet", ex.Message); }
        }

        /// <summary>Command line: slice one sheet with options (--mode, --cols, --cell, --pattern …). Returns the frames written.</summary>
        public int CliSlice(string file, Dictionary<string, string> o, string outDir)
        {
            Func<string, string> G = delegate(string k) { string v; return o.TryGetValue(k, out v) ? v : null; };
            Func<string, int, int> N = delegate(string k, int d) { int v; return G(k) != null && int.TryParse(G(k), out v) ? v : d; };
            sheet = Open(file);
            string m = (G("mode") ?? "").ToLowerInvariant();
            mode = m == "meta" || m == "json" ? 3 : m == "auto" ? 2 : m == "cells" || m == "cell" ? 1 : m == "grid" ? 0 : (sheet.Data != null && sheet.Data.Count > 0 ? 3 : 2);
            if (mode == 3 && (sheet.Data == null || sheet.Data.Count == 0)) throw new InvalidOperationException("no .meta / .json with sprite data next to the sheet");
            cols = N("cols", cols); rows = N("rows", rows);
            string cell = G("cell"); if (cell != null) { string[] p = cell.ToLowerInvariant().Split('x'); int a, b; if (p.Length == 2 && int.TryParse(p[0], out a) && int.TryParse(p[1], out b)) { cw = a; ch = b; if (G("mode") == null) mode = 1; } }
            offX = N("offset-x", 0); offY = N("offset-y", 0); spX = N("spacing-x", 0); spY = N("spacing-y", 0);
            alphaThr = N("alpha", 0); minSize = N("min-size", minSize); mergeDist = N("merge", 0);
            if (G("key") != null) { keyBg = true; string k = G("key").TrimStart('#'); int c; if (k.ToLowerInvariant() != "auto" && int.TryParse(k, NumberStyles.HexNumber, null, out c)) { keyColor = c; keyAuto = false; } }
            keyTol = N("key-tolerance", keyTol);
            trim = o.ContainsKey("trim"); sameSize = o.ContainsKey("same-size"); pad = N("padding", 0);
            string an = (G("anchor") ?? "").ToLowerInvariant();
            anchor = an == "center" || an == "centre" ? 1 : an == "top" ? 2 : an == "bottom-left" ? 3 : an == "bottom-right" ? 4 : an == "top-left" ? 5 : 0;
            skipDupes = !o.ContainsKey("keep-duplicates"); skipEmpty = !o.ContainsKey("keep-empty"); restore = !o.ContainsKey("no-restore");
            rowsAsClips = o.ContainsKey("rows-as-clips");
            rowNames.Clear(); if (G("row-names") != null) rowNames.AddRange(G("row-names").Split(','));
            pattern = G("pattern") ?? (mode == 3 ? "{sprite}" : "{name}_{index}"); startIndex = N("start", 0); digits = N("digits", 0);
            if (mode < 2 && o.ContainsKey("find-grid")) FindGridSilent();
            List<Cut> cuts = Run(sheet);
            string stem = G("name") ?? Path.GetFileNameWithoutExtension(file);
            Write(sheet, cuts, outDir, stem);
            return Pieces(sheet, Ordered(cuts)).Count;
        }

        void FindGridSilent()
        {
            bool[] e = EmptyMask(sheet); int W = sheet.W, H = sheet.H;
            bool[] cu = new bool[W], ru = new bool[H];
            for (int y = 0; y < H; y++) for (int x = 0; x < W; x++) if (!e[y * W + x]) { cu[x] = true; ru[y] = true; }
            int pw, ph, a, b;
            if (Pitch(Runs(cu), W, out pw, out a) & Pitch(Runs(ru), H, out ph, out b)) { mode = 1; cw = pw; ch = ph; offX = a; offY = b; spX = spY = 0; }
        }

        void Batch()
        {
            Microsoft.Win32.OpenFileDialog d = new Microsoft.Win32.OpenFileDialog();
            d.Filter = "Images|*.png;*.tga;*.jpg;*.jpeg;*.bmp;*.gif;*.tif;*.tiff"; d.Multiselect = true; d.Title = "Batch slice — pick the sheets";
            if (d.ShowDialog(Owner) != true || d.FileNames.Length == 0) return;
            if (U.Ask(Owner, "Batch slice", d.FileNames.Length + " sheets will be sliced with the current settings (" + Modes[mode] + ").\n" +
                "Sheets with a .meta / JSON next to them use it when 'From Unity .meta / JSON' is selected.\nEach sheet's frames go into <sheet name>_frames next to it.", "Slice all", null) != 0) return;
            List<string> dirs = new List<string>(), failed = new List<string>();
            Mouse.OverrideCursor = Cursors.Wait;
            try
            {
                foreach (string f in d.FileNames)
                {
                    try
                    {
                        Sheet s = Open(f);
                        if (mode == 3 && (s.Data == null || s.Data.Count == 0)) { failed.Add(Path.GetFileName(f) + " — no .meta / JSON"); continue; }
                        string stem = Path.GetFileNameWithoutExtension(f);
                        dirs.Add(Write(s, Run(s), Path.Combine(Path.GetDirectoryName(f), stem + "_frames"), stem));
                    }
                    catch (Exception ex) { failed.Add(Path.GetFileName(f) + " — " + ex.Message); }
                }
            }
            finally { Mouse.OverrideCursor = null; }
            if (failed.Count > 0) U.Info(Owner, "Batch slice", dirs.Count + " sheets sliced.\n\nSkipped:\n" + string.Join("\n", failed));
            if (dirs.Count > 0 && Done != null) Done(dirs.ToArray());
        }
    }
}
