// AnimSheet - Designed by Nadhim Al.riyami
// Zoom/pan preview of a packed sheet with sprite outlines, selection and pivot markers.
using System;
using System.Globalization;
using System.Windows;
using System.Windows.Input;
using System.Windows.Media;

namespace AnimSheet
{
    class SheetView : FrameworkElement
    {
        public Page Page;
        public Settings S;
        public SpriteItem Selected;
        public bool ShowOutlines = true, ShowPivots = false;
        public Brush Backdrop;   // null = transparency checkerboard (view only, never exported)
        public string EmptyText = "Drop sprite folders or images here";
        static ImageSource mascot; static bool mascotTried;
        /// <summary>The AnimSheet mascot shown while nothing is loaded.</summary>
        static ImageSource Mascot
        {
            get
            {
                if (mascotTried) return mascot; mascotTried = true;
                try
                {
                    System.Windows.Media.Imaging.BitmapImage b = new System.Windows.Media.Imaging.BitmapImage();
                    b.BeginInit(); b.CacheOption = System.Windows.Media.Imaging.BitmapCacheOption.OnLoad;
                    b.StreamSource = System.Reflection.Assembly.GetExecutingAssembly().GetManifestResourceStream("mascot.png"); b.EndInit(); b.Freeze();
                    mascot = b;
                }
                catch { }
                return mascot;
            }
        }
        public event Action<SpriteItem> Picked;
        public event Action<SpriteItem, double, double> PivotPicked;
        public event Action ZoomChanged;
        public bool EditSlice;
        public event Action<SpriteItem> SliceChanged;
        int dragEdge = -1;   // 0 left, 1 bottom, 2 right, 3 top
        static readonly Pen SlicePen = FrozenPen(Color.FromRgb(0x4C, 0xD9, 0x64), 1.5);

        double zoom = 1, ox, oy;
        bool fitPending = true, dragging, moved;
        Point down, startOff;
        static readonly Brush Bg = Frozen(new SolidColorBrush(Color.FromRgb(0x14, 0x14, 0x16)));
        public static readonly Brush Checker = MakeChecker();
        static readonly Pen PhysPen = FrozenPen(Color.FromArgb(220, 0x5E, 0xE0, 0x7A), 1.2);
        static readonly Pen Outline = FrozenPen(Color.FromArgb(110, 0x60, 0xCD, 0xFF), 1);
        static readonly Pen SelPen = FrozenPen(Color.FromRgb(0xE8, 0xB9, 0x4A), 2);
        static readonly Pen Frame = FrozenPen(Color.FromRgb(0x50, 0x50, 0x58), 1);

        static Brush Frozen(Brush b) { b.Freeze(); return b; }
        static Pen FrozenPen(Color c, double w) { Pen p = new Pen(new SolidColorBrush(c), w); p.Freeze(); return p; }
        static Brush MakeChecker()
        {
            DrawingGroup g = new DrawingGroup();
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x3A, 0x3A, 0x3F)), null, new RectangleGeometry(new Rect(0, 0, 16, 16))));
            GeometryGroup dark = new GeometryGroup();
            dark.Children.Add(new RectangleGeometry(new Rect(0, 0, 8, 8)));
            dark.Children.Add(new RectangleGeometry(new Rect(8, 8, 8, 8)));
            g.Children.Add(new GeometryDrawing(new SolidColorBrush(Color.FromRgb(0x2C, 0x2C, 0x30)), null, dark));
            DrawingBrush b = new DrawingBrush(g);
            b.TileMode = TileMode.Tile; b.Viewport = new Rect(0, 0, 16, 16); b.ViewportUnits = BrushMappingMode.Absolute;
            b.Freeze();
            return b;
        }

        public SheetView() { ClipToBounds = true; Focusable = true; }

        public double Zoom { get { return zoom; } }

        public void SetPage(Page p, bool fit)
        {
            bool sizeChanged = Page == null || p == null || Page.W != p.W || Page.H != p.H;
            Page = p;
            if (fit || (sizeChanged && fitPending)) fitPending = true;
            InvalidateVisual();
        }

        public void ZoomTo(double z) { if (Page != null) SetZoom(z, new Point(ActualWidth / 2, ActualHeight / 2)); }

        public void Fit() { fitPending = true; InvalidateVisual(); }

        public void Actual()
        {
            if (Page == null) return;
            SetZoom(1, new Point(ActualWidth / 2, ActualHeight / 2));
        }

        void DoFit()
        {
            if (Page == null) return;
            fitPending = false;
            if (ActualWidth < 10 || ActualHeight < 10) { fitPending = true; return; }
            double z = Math.Min((ActualWidth - 40) / Page.W, (ActualHeight - 40) / Page.H);
            if (z > 1) z = Math.Max(1, Math.Floor(z));
            zoom = Math.Max(0.02, Math.Min(64, z));
            ox = Math.Round((ActualWidth - Page.W * zoom) / 2); oy = Math.Round((ActualHeight - Page.H * zoom) / 2);
            UpdateScaling();
            if (ZoomChanged != null) ZoomChanged();
        }

        void UpdateScaling() { RenderOptions.SetBitmapScalingMode(this, zoom >= 1 ? BitmapScalingMode.NearestNeighbor : BitmapScalingMode.Linear); }

        void SetZoom(double z, Point at)
        {
            z = Math.Max(0.02, Math.Min(64, z));
            double sx = (at.X - ox) / zoom, sy = (at.Y - oy) / zoom;
            zoom = z; ox = Math.Round(at.X - sx * zoom); oy = Math.Round(at.Y - sy * zoom);
            fitPending = false;
            UpdateScaling(); InvalidateVisual();
            if (ZoomChanged != null) ZoomChanged();
        }

        protected override void OnRenderSizeChanged(SizeChangedInfo info) { base.OnRenderSizeChanged(info); if (fitPending) InvalidateVisual(); }

        protected override void OnRender(DrawingContext dc)
        {
            dc.DrawRectangle(Bg, null, new Rect(RenderSize));
            if (Page == null || Page.Bmp == null)
            {
                FormattedText ft = new FormattedText(EmptyText, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 15, Brushes.Gray, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                ImageSource m = Mascot;
                double ms = m == null ? 0 : Math.Max(0, Math.Min(300, ActualHeight * 0.5 - 30));
                double top = (ActualHeight - ms - 14 - ft.Height) / 2;
                if (ms > 40) dc.DrawImage(m, new Rect((ActualWidth - ms * m.Width / m.Height) / 2, top, ms * m.Width / m.Height, ms));
                else top = (ActualHeight - ft.Height) / 2 - 14;
                dc.DrawText(ft, new Point((ActualWidth - ft.Width) / 2, top + (ms > 40 ? ms : 0) + 14));
                return;
            }
            if (fitPending) DoFit();
            Rect r = new Rect(ox, oy, Page.W * zoom, Page.H * zoom);
            dc.DrawRectangle(Backdrop ?? Checker, null, r);
            dc.DrawImage((ImageSource)Page.Bmp, r);
            dc.DrawRectangle(null, Frame, new Rect(r.X - 0.5, r.Y - 0.5, r.Width + 1, r.Height + 1));
            if (ShowOutlines)
                foreach (SpriteItem it in Page.Items)
                    if (it.AliasOf == null)
                    {
                        dc.DrawRectangle(null, Outline, Box(it));
                        if (it.Physics != null && !it.Rot)
                            foreach (double[] pth in it.Physics)
                            {
                                StreamGeometry g = new StreamGeometry();
                                using (StreamGeometryContext c = g.Open())
                                {
                                    c.BeginFigure(new Point(ox + (it.X + pth[0]) * zoom, oy + (it.Y + pth[1]) * zoom), false, true);
                                    for (int i = 2; i < pth.Length; i += 2) c.LineTo(new Point(ox + (it.X + pth[i]) * zoom, oy + (it.Y + pth[i + 1]) * zoom), true, false);
                                }
                                g.Freeze(); dc.DrawGeometry(null, PhysPen, g);
                            }
                    }
            if (Selected != null && Selected.Placed && Page.Items.Contains(Selected))
            {
                Rect sb = Box(Selected);
                dc.DrawRectangle(null, SelPen, sb);
                DrawPivot(dc, Selected, true);
                string lab = Selected.W + " × " + Selected.H + (Selected.TW != Selected.W || Selected.TH != Selected.H ? "  (trimmed " + Selected.TW + " × " + Selected.TH + ")" : "");
                FormattedText ft = new FormattedText(lab, CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 11, Brushes.Black, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                double lx = Math.Max(2, Math.Min(sb.X, ActualWidth - ft.Width - 10)), ly = sb.Y - ft.Height - 6;
                if (ly < 2) ly = sb.Bottom + 4;
                dc.DrawRoundedRectangle(SelPen.Brush, null, new Rect(lx, ly, ft.Width + 8, ft.Height + 2), 3, 3);
                dc.DrawText(ft, new Point(lx + 4, ly + 1));
            }
            if (EditSlice) DrawSlice(dc);
            if (ShowPivots && S != null)
                foreach (SpriteItem it in Page.Items) if (it.AliasOf == null && it != Selected) DrawPivot(dc, it, false);
        }

        bool SliceTarget(out SpriteItem it)
        {
            it = Selected;
            return EditSlice && it != null && it.Placed && !it.Rot && it.RawW > 0 && it.RawH > 0 && Page != null && Page.Items.Contains(it);
        }

        /// <summary>Screen positions of the 4 border lines: left, bottom, right, top (+ the untrimmed sprite rect).</summary>
        void SliceLines(SpriteItem it, out double xl, out double yb, out double xr, out double yt, out Rect full)
        {
            double kx = (double)it.W / it.RawW, ky = (double)it.H / it.RawH;
            double x0 = ox + (it.X - it.TX) * zoom, y0 = oy + (it.Y - it.TY) * zoom;
            full = new Rect(x0, y0, it.W * zoom, it.H * zoom);
            xl = x0 + it.BL * kx * zoom; xr = x0 + (it.W - it.BR * kx) * zoom;
            yt = y0 + it.BT * ky * zoom; yb = y0 + (it.H - it.BB * ky) * zoom;
        }

        void DrawSlice(DrawingContext dc)
        {
            SpriteItem it;
            if (!SliceTarget(out it)) return;
            double xl, yb, xr, yt; Rect f; SliceLines(it, out xl, out yb, out xr, out yt, out f);
            dc.DrawLine(SlicePen, new Point(xl, f.Top), new Point(xl, f.Bottom));
            dc.DrawLine(SlicePen, new Point(xr, f.Top), new Point(xr, f.Bottom));
            dc.DrawLine(SlicePen, new Point(f.Left, yt), new Point(f.Right, yt));
            dc.DrawLine(SlicePen, new Point(f.Left, yb), new Point(f.Right, yb));
            Brush h = SlicePen.Brush;
            dc.DrawRectangle(h, null, new Rect(xl - 3, f.Top + f.Height / 2 - 6, 6, 12));
            dc.DrawRectangle(h, null, new Rect(xr - 3, f.Top + f.Height / 2 - 6, 6, 12));
            dc.DrawRectangle(h, null, new Rect(f.Left + f.Width / 2 - 6, yt - 3, 12, 6));
            dc.DrawRectangle(h, null, new Rect(f.Left + f.Width / 2 - 6, yb - 3, 12, 6));
        }

        int SliceHit(Point p)
        {
            SpriteItem it;
            if (!SliceTarget(out it)) return -1;
            double xl, yb, xr, yt; Rect f; SliceLines(it, out xl, out yb, out xr, out yt, out f);
            Rect pad = f; pad.Inflate(6, 6);
            if (!pad.Contains(p)) return -1;
            const double tol = 6;
            if (Math.Abs(p.X - xl) <= tol) return 0;
            if (Math.Abs(p.X - xr) <= tol) return 2;
            if (Math.Abs(p.Y - yt) <= tol) return 3;
            if (Math.Abs(p.Y - yb) <= tol) return 1;
            return -1;
        }

        void SliceDrag(Point p)
        {
            SpriteItem it = Selected;
            double kx = (double)it.W / it.RawW, ky = (double)it.H / it.RawH;
            double x0 = ox + (it.X - it.TX) * zoom, y0 = oy + (it.Y - it.TY) * zoom;
            double sx = (p.X - x0) / zoom / kx, sy = (p.Y - y0) / zoom / ky;   // source pixels from the top-left
            int v;
            if (dragEdge == 0) { v = (int)Math.Round(sx); it.BL = Math.Max(0, Math.Min(it.RawW - it.BR - 1, v)); }
            else if (dragEdge == 2) { v = (int)Math.Round(it.RawW - sx); it.BR = Math.Max(0, Math.Min(it.RawW - it.BL - 1, v)); }
            else if (dragEdge == 3) { v = (int)Math.Round(sy); it.BT = Math.Max(0, Math.Min(it.RawH - it.BB - 1, v)); }
            else { v = (int)Math.Round(it.RawH - sy); it.BB = Math.Max(0, Math.Min(it.RawH - it.BT - 1, v)); }
            InvalidateVisual();
        }

        Rect Box(SpriteItem it) { return new Rect(ox + it.X * zoom + 0.5, oy + it.Y * zoom + 0.5, Math.Max(1, it.SW * zoom - 1), Math.Max(1, it.SH * zoom - 1)); }

        void DrawPivot(DrawingContext dc, SpriteItem it, bool big)
        {
            if (S == null || it.Rot) return;
            double px, py; Exporter.Pivot(it, S, out px, out py);
            double x = ox + (it.X - it.TX + px * it.W) * zoom, y = oy + (it.Y - it.TY + (1 - py) * it.H) * zoom;
            double rr = big ? 5 : 3;
            dc.DrawEllipse(Brushes.Black, null, new Point(x, y), rr + 1.5, rr + 1.5);
            dc.DrawEllipse(big ? new SolidColorBrush(Color.FromRgb(0xE8, 0xB9, 0x4A)) : Brushes.White, null, new Point(x, y), rr, rr);
        }

        SpriteItem HitTest(Point p)
        {
            if (Page == null) return null;
            double sx = (p.X - ox) / zoom, sy = (p.Y - oy) / zoom;
            SpriteItem alias = null;
            foreach (SpriteItem it in Page.Items)
                if (sx >= it.X && sy >= it.Y && sx < it.X + it.SW && sy < it.Y + it.SH)
                {
                    if (it.AliasOf == null) return it;
                    if (alias == null) alias = it;
                }
            return alias;
        }

        protected override void OnMouseWheel(MouseWheelEventArgs e)
        {
            if (Page == null) return;
            double f = e.Delta > 0 ? 1.25 : 0.8;
            SetZoom(zoom * f, e.GetPosition(this));
            e.Handled = true;
        }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            Focus();
            if (e.ChangedButton == MouseButton.Left)
            {
                int edge = SliceHit(e.GetPosition(this));
                if (edge >= 0) { dragEdge = edge; CaptureMouse(); return; }
            }
            if (e.ChangedButton == MouseButton.Left || e.ChangedButton == MouseButton.Middle)
            {
                down = e.GetPosition(this); startOff = new Point(ox, oy); dragging = true; moved = e.ChangedButton == MouseButton.Middle;
                CaptureMouse();
            }
            else if (e.ChangedButton == MouseButton.Right)
            {
                SpriteItem it = HitTest(e.GetPosition(this));
                if (it != null && Picked != null) Picked(it);
            }
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            if (dragEdge >= 0) { SliceDrag(e.GetPosition(this)); return; }
            if (!dragging)
            {
                int h = SliceHit(e.GetPosition(this));
                Cursor = h == 0 || h == 2 ? Cursors.SizeWE : h == 1 || h == 3 ? Cursors.SizeNS : null;
                return;
            }
            Point p = e.GetPosition(this);
            if (!moved && (Math.Abs(p.X - down.X) > 3 || Math.Abs(p.Y - down.Y) > 3)) moved = true;
            if (moved) { ox = startOff.X + p.X - down.X; oy = startOff.Y + p.Y - down.Y; fitPending = false; Cursor = Cursors.SizeAll; InvalidateVisual(); }
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            if (dragEdge >= 0)
            {
                dragEdge = -1; ReleaseMouseCapture();
                if (SliceChanged != null && Selected != null) SliceChanged(Selected);
                return;
            }
            if (!dragging) return;
            dragging = false; ReleaseMouseCapture(); Cursor = null;
            if (moved || e.ChangedButton != MouseButton.Left) return;
            Point p = e.GetPosition(this);
            if ((Keyboard.Modifiers & ModifierKeys.Control) != 0 && Selected != null && Selected.Placed && !Selected.Rot && Page != null && Page.Items.Contains(Selected))
            {
                SpriteItem it = Selected;
                double sx = (p.X - ox) / zoom, sy = (p.Y - oy) / zoom;
                double px = (sx - it.X + it.TX) / it.W, py = 1 - (sy - it.Y + it.TY) / it.H;
                if (PivotPicked != null) PivotPicked(it, Math.Round(px, 4), Math.Round(py, 4));
                return;
            }
            SpriteItem hit = HitTest(p);
            if (Picked != null) Picked(hit);
        }
    }
}
