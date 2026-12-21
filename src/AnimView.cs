// AnimSheet - Designed by Nadhim Al.riyami
// Animation preview: frames aligned on their pivot, onion skin, floor line and crosshair guides.
using System;
using System.Collections.Generic;
using System.Globalization;
using System.Windows;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace AnimSheet
{
    class AnimView : FrameworkElement
    {
        public List<SpriteItem> Frames;
        public int Index;
        public Settings S;
        public bool Onion, Guides = true;
        public Brush Backdrop;
        Dictionary<SpriteItem, KeyValuePair<byte[], BitmapSource>> cache = new Dictionary<SpriteItem, KeyValuePair<byte[], BitmapSource>>();
        static readonly Pen Floor = MakePen(Color.FromArgb(200, 0x60, 0xCD, 0xFF), 1, false);
        static readonly Pen Cross = MakePen(Color.FromArgb(220, 0xE8, 0xB9, 0x4A), 1, false);
        static readonly Pen Mid = MakePen(Color.FromArgb(90, 0x60, 0xCD, 0xFF), 1, true);

        static Pen MakePen(Color c, double w, bool dash)
        {
            Pen p = new Pen(new SolidColorBrush(c), w);
            if (dash) p.DashStyle = new DashStyle(new double[] { 4, 4 }, 0);
            p.Freeze(); return p;
        }

        public AnimView() { ClipToBounds = true; RenderOptions.SetBitmapScalingMode(this, BitmapScalingMode.NearestNeighbor); }

        public void ClearCache() { cache.Clear(); }

        BitmapSource Bmp(SpriteItem f)
        {
            SpriteItem src = f.CopyOf ?? f;
            if (src.Px == null) return null;
            KeyValuePair<byte[], BitmapSource> c;
            if (!cache.TryGetValue(src, out c) || c.Key != src.Px)
            {
                c = new KeyValuePair<byte[], BitmapSource>(src.Px, Img.ToBitmap(src.Px, src.W, src.H));
                cache[src] = c;
            }
            return c.Value;
        }

        void Anchor(SpriteItem f, out double ax, out double ay)
        {
            double px = 0.5, py = 0;
            if (S != null) Exporter.Pivot(f, S, out px, out py);
            ax = px * f.W; ay = (1 - py) * f.H;
        }

        protected override void OnRender(DrawingContext dc)
        {
            Rect all = new Rect(RenderSize);
            dc.DrawRoundedRectangle(Backdrop ?? SheetView.Checker, null, all, 6, 6);
            if (Frames == null || Frames.Count == 0 || S == null)
            {
                FormattedText ft = new FormattedText("No frames", CultureInfo.CurrentUICulture, FlowDirection.LeftToRight, new Typeface("Segoe UI"), 12, Brushes.Gray, VisualTreeHelper.GetDpi(this).PixelsPerDip);
                dc.DrawText(ft, new Point((ActualWidth - ft.Width) / 2, (ActualHeight - ft.Height) / 2));
                return;
            }
            double l = 0, r = 0, u = 0, d = 0;
            foreach (SpriteItem f in Frames)
            {
                if (f.W <= 0) continue;
                double ax, ay; Anchor(f, out ax, out ay);
                l = Math.Max(l, ax); r = Math.Max(r, f.W - ax); u = Math.Max(u, ay); d = Math.Max(d, f.H - ay);
            }
            if (l + r <= 0 || u + d <= 0) return;
            double z = Math.Min((ActualWidth - 20) / (l + r), (ActualHeight - 20) / (u + d));
            if (z >= 1) z = Math.Floor(z);
            if (z <= 0) return;
            double cx = Math.Round((ActualWidth - (l + r) * z) / 2 + l * z), cy = Math.Round((ActualHeight - (u + d) * z) / 2 + u * z);

            int n = Frames.Count, i = ((Index % n) + n) % n;
            if (Onion && n > 1)
            {
                dc.PushOpacity(0.25);
                Draw(dc, Frames[(i - 1 + n) % n], cx, cy, z);
                if (n > 2) Draw(dc, Frames[(i + 1) % n], cx, cy, z);
                dc.Pop();
            }
            Draw(dc, Frames[i], cx, cy, z);
            if (Guides)
            {
                dc.DrawLine(Floor, new Point(0, cy + 0.5), new Point(ActualWidth, cy + 0.5));
                dc.DrawLine(Mid, new Point(cx + 0.5, 0), new Point(cx + 0.5, ActualHeight));
                dc.DrawLine(Cross, new Point(cx - 7, cy + 0.5), new Point(cx + 8, cy + 0.5));
                dc.DrawLine(Cross, new Point(cx + 0.5, cy - 7), new Point(cx + 0.5, cy + 8));
            }
        }

        void Draw(DrawingContext dc, SpriteItem f, double cx, double cy, double z)
        {
            BitmapSource b = Bmp(f);
            if (b == null) return;
            double ax, ay; Anchor(f, out ax, out ay);
            dc.DrawImage(b, new Rect(Math.Round(cx - ax * z), Math.Round(cy - ay * z), f.W * z, f.H * z));
        }
    }
}
