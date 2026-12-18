using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace SnowmanHelper
{
    /// <summary>What one cell looks like.</summary>
    struct CellLook
    {
        public string Text;
        public Color Fill, Ink;
        public Color? Edge;
        public double EdgeWidth;
        public bool Dot, Glow, Case;
        public double Size;
    }

    /// <summary>The 6 × 5 field, shared by the panel, replays, analytics and the editor.</summary>
    sealed class BoardView : FrameworkElement
    {
        readonly CellLook[] cells = new CellLook[Field.Cells];
        readonly double cellWidth, cellHeight, gap, head, side;
        readonly Typeface face = new Typeface(new FontFamily("Segoe UI Variable Text, Segoe UI"), FontStyles.Normal, FontWeights.SemiBold, FontStretches.Normal);
        double pulse;
        int hover = -1;

        public event Action<int, MouseButton> Click = delegate { };
        public Func<int, string> Tip;
        public bool DragSwap;
        public event Action<int, int> Swap = delegate { };
        int pressed = -1;
        Point pressedAt;

        public BoardView(double width, double height, double gap = 4, bool headers = true)
        {
            cellWidth = width; cellHeight = height; this.gap = gap;
            head = headers ? 22 : 0;
            side = headers ? 20 : 0;
            Width = side + 6 * width + 5 * gap;
            Height = head + 5 * height + 4 * gap;
            HorizontalAlignment = HorizontalAlignment.Left;
            VerticalAlignment = VerticalAlignment.Top;
            ToolTipService.SetInitialShowDelay(this, 250);
            ToolTipService.SetBetweenShowDelay(this, 0);
            ToolTipService.SetShowDuration(this, 60000);
        }

        public void Set(Func<int, CellLook> look)
        {
            for (int i = 0; i < cells.Length; i++) cells[i] = look(i);
            if (hover >= 0) RefreshTip();
            InvalidateVisual();
        }

        /// <summary>0–1, brightness of the glow around the recommended cell.</summary>
        public double Pulse { set { pulse = value; InvalidateVisual(); } }

        Rect Place(int i) { return new Rect(side + i % 6 * (cellWidth + gap), head + i / 6 * (cellHeight + gap), cellWidth, cellHeight); }

        int Hit(Point p)
        {
            for (int i = 0; i < cells.Length; i++) if (Place(i).Contains(p)) return i;
            return -1;
        }

        void Write(DrawingContext dc, string s, double size, Color color, Rect r, double dpi)
        {
            if (string.IsNullOrEmpty(s)) return;
            var t = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, size, Theme.Solid(color), dpi);
            dc.DrawText(t, new Point(r.X + (r.Width - t.Width) / 2, r.Y + (r.Height - t.Height) / 2));
        }

        protected override void OnRender(DrawingContext dc)
        {
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip;
            dc.DrawRectangle(Brushes.Transparent, null, new Rect(0, 0, Width, Height));
            var soft = Theme.Color("Soft");
            if (head > 0)
            {
                for (int i = 0; i < 6; i++) Write(dc, ((char)('A' + i)).ToString(), 12, soft, new Rect(Place(i).X, 0, cellWidth, head - 3), dpi);
                for (int i = 0; i < 5; i++) Write(dc, (i + 1).ToString(), 12, soft, new Rect(0, Place(i * 6).Y, side - 5, cellHeight), dpi);
            }
            for (int i = 0; i < cells.Length; i++)
            {
                var c = cells[i];
                var r = Place(i);
                if (c.Glow && pulse > 0)
                    for (int k = 3; k >= 1; k--)
                    {
                        var halo = r;
                        halo.Inflate(k * 1.5, k * 1.5);
                        var color = c.Fill;
                        color.A = (byte)(60 * pulse);
                        dc.DrawRoundedRectangle(Theme.Solid(color), null, halo, 8 + k, 8 + k);
                    }
                var fill = i == hover ? Theme.Mix(c.Fill, Colors.White, .1) : c.Fill;
                Pen pen = null;
                if (c.Edge.HasValue)
                {
                    pen = new Pen(Theme.Solid(c.Edge.Value), c.EdgeWidth);
                    r.Inflate(-c.EdgeWidth / 2, -c.EdgeWidth / 2);
                }
                dc.DrawRoundedRectangle(Theme.Solid(fill), pen, r, 7, 7);
                if (c.Case) DrawCase(dc, r, c.Ink);
                else Write(dc, c.Text, c.Size > 0 ? c.Size : 13, c.Ink, r, dpi);
                if (c.Dot) dc.DrawEllipse(Brushes.HotPink, null, new Point(r.Right - 7, r.Top + 7), 3.5, 3.5);
            }
        }

        static void DrawCase(DrawingContext dc, Rect r, Color ink)
        {
            double w = Math.Min(r.Width, r.Height) * .62, h = w * .68;
            var box = new Rect(r.X + (r.Width - w) / 2, r.Y + (r.Height - h) / 2 + 1, w, h);
            var brush = Theme.Solid(ink);
            dc.DrawRoundedRectangle(null, new Pen(brush, 1.8), box, 2.5, 2.5);
            dc.DrawLine(new Pen(brush, 1.8), new Point(box.Left, box.Top + h * .38), new Point(box.Right, box.Top + h * .38));
            dc.DrawRectangle(brush, null, new Rect(box.X + w / 2 - 2, box.Top + h * .38 - 2, 4, 5));
        }

        void RefreshTip()
        {
            string tip = hover < 0 || Tip == null ? null : Tip(hover);
            ToolTip = string.IsNullOrEmpty(tip) ? null : tip;
        }

        void SetHover(int i)
        {
            if (hover == i) return;
            hover = i;
            // A new tooltip object makes WPF show the next cell immediately.
            ToolTip = null;
            RefreshTip();
            InvalidateVisual();
        }

        protected override void OnMouseMove(MouseEventArgs e)
        {
            var p = e.GetPosition(this);
            SetHover(Hit(p));
            if (!DragSwap || pressed < 0 || e.LeftButton != MouseButtonState.Pressed) return;
            Cursor = (p - pressedAt).Length > 6 && cells[pressed].Text != "" ? Cursors.SizeAll : null;
        }

        protected override void OnMouseLeave(MouseEventArgs e) { SetHover(-1); }

        protected override void OnMouseDown(MouseButtonEventArgs e)
        {
            pressed = Hit(e.GetPosition(this));
            pressedAt = e.GetPosition(this);
            if (pressed < 0) return;
            if (DragSwap) CaptureMouse();
            e.Handled = true;
        }

        protected override void OnMouseUp(MouseButtonEventArgs e)
        {
            int from = pressed, to = Hit(e.GetPosition(this));
            pressed = -1;
            Cursor = null;
            if (IsMouseCaptured) ReleaseMouseCapture();
            if (from < 0 || to < 0) return;
            e.Handled = true;
            if (from == to) Click(to, e.ChangedButton);
            else if (DragSwap && e.ChangedButton == MouseButton.Left) Swap(from, to);
        }
    }

    /// <summary>Bars with captions, used by forecasts and analytics.</summary>
    sealed class ChartView : FrameworkElement
    {
        sealed class Bar { public double Value; public string Top, Bottom; public bool Strong; }
        readonly List<Bar> bars = new List<Bar>();
        double[] line;

        public void Histogram(int[] h)
        {
            bars.Clear();
            line = null;
            double n = h.Sum();
            int lo = Array.FindIndex(h, v => v > 0), hi = Array.FindLastIndex(h, v => v > 0);
            int median = Enumerable.Range(0, h.Length).First(i => h.Take(i + 1).Sum() * 2 >= n);
            for (int i = lo; i <= hi && lo >= 0; i++)
            {
                double p = 100 * h[i] / n;
                bars.Add(new Bar { Value = h[i], Top = h[i] == 0 ? "" : p < 1 ? "<1" : p.ToString("F0"), Bottom = i.ToString(), Strong = i == median });
            }
            InvalidateVisual();
        }

        /// <summary>Moves of the latest cards with the running average.</summary>
        public void Series(IList<int> moves)
        {
            bars.Clear();
            double mean = moves.Count == 0 ? 0 : moves.Average();
            foreach (int m in moves) bars.Add(new Bar { Value = m, Top = m.ToString(), Bottom = "", Strong = m <= mean });
            line = moves.Select((v, i) => moves.Take(i + 1).Average()).ToArray();
            InvalidateVisual();
        }

        protected override void OnRender(DrawingContext dc)
        {
            if (bars.Count == 0 || ActualWidth < 20) return;
            double dpi = VisualTreeHelper.GetDpi(this).PixelsPerDip, high = Math.Max(1, bars.Max(b => b.Value));
            double step = Math.Min(54, ActualWidth / bars.Count), bottom = ActualHeight - (line == null ? 20 : 4), room = bottom - 20;
            var face = new Typeface("Segoe UI");
            Action<string, double, double, string> write = (s, x, y, color) =>
            {
                if (s == "" || step < 14) return;
                var t = new FormattedText(s, CultureInfo.CurrentCulture, FlowDirection.LeftToRight, face, 11, Theme.Brush(color), dpi);
                dc.DrawText(t, new Point(x + (step - t.Width) / 2, y));
            };
            for (int i = 0; i < bars.Count; i++)
            {
                var b = bars[i];
                double h = b.Value > 0 ? Math.Max(2, room * b.Value / high) : 0, x = i * step;
                dc.DrawRoundedRectangle(b.Strong ? Theme.Brush("Accent") : Theme.Brush(line == null ? "Line" : "Amber"), null,
                    new Rect(x + step * .12, bottom - h, step * .76, h), 3, 3);
                write(b.Top, x, bottom - h - 16, "Soft");
                write(b.Bottom, x, bottom + 3, "Soft");
            }
            if (line == null || line.Length < 2) return;
            var g = new StreamGeometry();
            using (var c = g.Open())
            {
                c.BeginFigure(new Point(step / 2, bottom - room * line[0] / high), false, false);
                for (int i = 1; i < line.Length; i++) c.LineTo(new Point(step * (i + .5), bottom - room * line[i] / high), true, true);
            }
            dc.DrawGeometry(null, new Pen(Theme.Brush("Ink"), 2), g);
        }
    }

    /// <summary>A short snowfall when a card is closed. It stops by itself and costs nothing the rest of the time.</summary>
    sealed class SnowView : FrameworkElement
    {
        sealed class Flake { public double X, Y, Size, Speed, Sway, Phase; }
        readonly List<Flake> flakes = new List<Flake>();
        readonly System.Windows.Threading.DispatcherTimer timer =
            new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(33) };
        readonly Random random = new Random();

        public SnowView()
        {
            IsHitTestVisible = false;
            timer.Tick += (s, e) =>
            {
                foreach (var f in flakes) { f.Y += f.Speed; f.Phase += .08; }
                flakes.RemoveAll(f => f.Y > ActualHeight + 8);
                if (flakes.Count == 0) timer.Stop();
                InvalidateVisual();
            };
            Unloaded += (s, e) => timer.Stop();
        }

        public void Start()
        {
            flakes.Clear();
            for (int i = 0; i < 70; i++)
                flakes.Add(new Flake
                {
                    X = random.NextDouble() * ActualWidth, Y = -random.NextDouble() * ActualHeight * .9, Size = 1.2 + random.NextDouble() * 2.6,
                    Speed = 2 + random.NextDouble() * 3.4, Sway = 3 + random.NextDouble() * 8, Phase = random.NextDouble() * 6
                });
            timer.Start();
        }

        protected override void OnRender(DrawingContext dc)
        {
            foreach (var f in flakes)
                dc.DrawEllipse(Brushes.White, null, new Point(f.X + Math.Sin(f.Phase) * f.Sway, f.Y), f.Size, f.Size);
        }
    }
}
