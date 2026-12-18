using System;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Rectangle = System.Drawing.Rectangle;

namespace SnowmanHelper
{
    /// <summary>
    /// Optional frame around the recommended cell, drawn over the game by an ordinary transparent window.
    /// It uses only the gaps between the cells, which the recognizer does not read, and lets every click through.
    /// </summary>
    sealed class OverlayWindow : Window
    {
        sealed class RingView : FrameworkElement
        {
            public Engine Engine;
            public Rectangle Box;

            protected override void OnRender(DrawingContext dc)
            {
                var r = Engine.Result;
                if (r == null || r.Best < 0 || Box.IsEmpty) return;
                double dpi = VisualTreeHelper.GetDpi(this).DpiScaleX, z = Box.Width / 782.0;
                int space = Space(z);
                foreach (int k in Engine.Picks.Reverse())
                {
                    bool best = k == r.Best;
                    float thick;
                    var place = Rings.Place(Box, k, best, out thick);
                    var cell = new Rect(space + place.X, space + place.Y, place.Width, place.Height);
                    cell.Scale(1 / dpi, 1 / dpi);
                    var pen = new Pen(best ? Theme.Brush("Accent") : Theme.Brush("Ink"), thick / dpi);
                    dc.DrawRoundedRectangle(null, pen, cell, 3 * z / dpi, 3 * z / dpi);
                }
            }
        }

        readonly RingView rings;
        readonly Engine engine;

        static int Space(double z) { return (int)Math.Ceiling(6 * z); }

        public OverlayWindow(Engine engine)
        {
            this.engine = engine;
            Title = "Snowman Helper — подсветка";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ShowInTaskbar = ShowActivated = false;
            Topmost = true;
            IsHitTestVisible = false;
            Content = rings = new RingView { Engine = engine };
            SourceInitialized += (s, e) => Native.ClickThrough(this);
            engine.Changed += Refresh;
            Closed += (s, e) => engine.Changed -= Refresh;
        }

        void Refresh()
        {
            var r = engine.Result;
            if (!engine.Options.Overlay || r == null || r.Best < 0 || engine.Region.IsEmpty) { if (IsVisible) Hide(); return; }
            rings.Box = engine.Region;
            rings.InvalidateVisual();
            int m = Space(engine.Region.Width / 782.0);
            if (!IsVisible) Show();
            Native.Place(this, Rectangle.Inflate(engine.Region, m, m));
        }
    }

    /// <summary>Lets the user outline the field by hand.</summary>
    sealed class SelectorWindow : Window
    {
        readonly Canvas canvas = new Canvas();
        readonly System.Windows.Shapes.Rectangle frame = new System.Windows.Shapes.Rectangle
        {
            Stroke = Brushes.Aqua, StrokeThickness = 3, Fill = new SolidColorBrush(Color.FromArgb(40, 120, 255, 240)), Visibility = Visibility.Collapsed
        };
        Point start;

        /// <summary>Selected area in physical pixels.</summary>
        public Rectangle Area { get; private set; }

        public SelectorWindow(Rectangle screen)
        {
            Title = "Выдели поле";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = new SolidColorBrush(Color.FromArgb(120, 0, 0, 0));
            Topmost = true;
            ShowInTaskbar = false;
            ResizeMode = ResizeMode.NoResize;
            Cursor = Cursors.Cross;
            canvas.Children.Add(frame);
            var hint = Ui.Card(Ui.Text("Обведи по внешним краям все 30 клеток.   Esc — отмена", 16, "Ink", true));
            Canvas.SetLeft(hint, 24);
            Canvas.SetTop(hint, 24);
            canvas.Children.Add(hint);
            Content = canvas;
            SourceInitialized += (s, e) => Native.Place(this, screen);
            Loaded += (s, e) => { Native.Place(this, screen); Activate(); };
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
            MouseLeftButtonDown += (s, e) => { start = e.GetPosition(canvas); CaptureMouse(); };
            MouseMove += (s, e) =>
            {
                if (!IsMouseCaptured) return;
                var r = new Rect(start, e.GetPosition(canvas));
                Canvas.SetLeft(frame, r.X);
                Canvas.SetTop(frame, r.Y);
                frame.Width = r.Width;
                frame.Height = r.Height;
                frame.Visibility = Visibility.Visible;
            };
            MouseLeftButtonUp += (s, e) =>
            {
                if (!IsMouseCaptured) return;
                ReleaseMouseCapture();
                var m = PresentationSource.FromVisual(this).CompositionTarget.TransformToDevice;
                var r = new Rect(m.Transform(start), m.Transform(e.GetPosition(canvas)));
                var area = new Rectangle(screen.X + (int)r.X, screen.Y + (int)r.Y, (int)r.Width, (int)r.Height);
                if (area.Width < 270 || area.Height < 220) return;
                Area = Rectangle.Intersect(area, screen);
                DialogResult = true;
            };
        }
    }

    /// <summary>First run: choose the monitor and confirm the detected field.</summary>
    sealed class WizardWindow : Window
    {
        readonly Image preview = new Image { Stretch = Stretch.Uniform };
        readonly TextBlock hint = Ui.Text("", 14), empty = Ui.Text("Здесь появится твоё поле", 14, "Soft");
        readonly Button yes;

        public WizardWindow(Engine engine, Window owner)
        {
            Title = "Snowman Helper  ·  Быстрый старт";
            SizeToContent = SizeToContent.Height;
            Width = 420;
            ResizeMode = ResizeMode.NoResize;
            Topmost = true;
            Owner = owner;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            SourceInitialized += (s, e) => Native.Dark(this);
            this.Themed(BackgroundProperty, "Bg");
            const string look = "2.  Открой лотерею и нажми «Проверить».";
            this.Themed(ForegroundProperty, "Ink");
            hint.Text = look;

            var screens = Engine.Screens();
            var names = new[] { "Все мониторы" }.Concat(screens.Select((s, i) => "Монитор " + (i + 1) + "  ·  " + s.Bounds.Width + " × " + s.Bounds.Height)).ToArray();
            yes = Ui.Button("Всё верно", () => { }, "Primary");
            yes.IsEnabled = false;
            ComboBox choose = null;
            choose = Ui.Pick(names, engine.Options.Monitor, i => { preview.Source = null; yes.IsEnabled = false; empty.Visibility = Visibility.Visible; hint.Text = look; });
            yes.Click += (s, e) => { engine.Options.Monitor = choose.SelectedIndex; engine.ResetArea(); Close(); };
            Button check = null;
            check = Ui.Button("Проверить", async () =>
            {
                check.IsEnabled = yes.IsEnabled = false;
                try { await Check(engine, choose.SelectedIndex, screens.Select(s => s.Bounds).ToArray(), owner); }
                catch (Exception ex) { Log.Error("wizard", ex); hint.Text = "Экран недоступен. Попробуй оконный режим."; }
                finally { check.IsEnabled = true; }
            });

            empty.HorizontalAlignment = HorizontalAlignment.Center;
            empty.VerticalAlignment = VerticalAlignment.Center;
            var view = new Grid { Height = 300 };
            view.Children.Add(empty);
            view.Children.Add(preview);
            Content = Ui.Stack(Ui.Text("1.  Где открыта игра?", 14, "Accent", true), choose.Gap(0, 8, 0, 14), hint, Ui.Card(view, 8).Gap(0, 10),
                Ui.Columns("* 8 * 8 *", check, null, yes, null, Ui.Button("Пропустить", Close, "Ghost")).Gap(0, 14)).Gap(20, 18, 20, 18);
            Closed += (s, e) => { engine.Options.Guided = true; engine.SaveOptions(); };
        }

        async Task Check(Engine engine, int index, Rectangle[] screens, Window owner)
        {
            preview.Source = null;
            empty.Visibility = Visibility.Visible;
            double mine = Opacity;
            Visibility panel = owner.Visibility;
            // The own windows must not cover the field.
            owner.Visibility = Visibility.Hidden;
            WindowState = WindowState.Minimized;
            Shot found = null;
            try
            {
                await Task.Delay(350);
                int sensitivity = engine.Options.Sensitivity;
                found = await Task.Run(() =>
                {
                    foreach (var screen in index == 0 ? screens : new[] { screens[index - 1] })
                    {
                        var shot = new Shot();
                        var finder = new FieldFinder();
                        for (int i = 0; i < 3; i++)
                        {
                            shot.Capture(screen);
                            var read = finder.Search(shot, sensitivity);
                            if (read != null) return shot.Crop(read.Box);
                        }
                    }
                    return null;
                });
            }
            finally
            {
                WindowState = WindowState.Normal;
                owner.Visibility = panel;
                Activate();
            }
            if (found == null) { hint.Text = "2.  Поле не найдено. Покажи всю сетку в окне без рамки или выбери другой монитор."; return; }
            preview.Source = Picture(found);
            empty.Visibility = Visibility.Collapsed;
            yes.IsEnabled = true;
            hint.Text = "3.  На снимке ровно 30 клеток? Подтверди, если всё совпадает.";
        }

        static BitmapSource Picture(Shot s)
        {
            var b = BitmapSource.Create(s.Width, s.Height, 96, 96, PixelFormats.Bgr32, null, s.Data, s.Width * 4);
            b.Freeze();
            return b;
        }
    }
}
