using System;
using System.Collections;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;

namespace SnowmanHelper
{
    static class Theme
    {
        public static readonly string[] Names = { "Полярная", "Графит", "Сирень" };
        static readonly string[][] palettes =
        {
            //     Bg        Panel     Raised    Line      Accent
            new[] { "0C1626", "16263A", "20354F", "2C435F", "60E1CA" },
            new[] { "15171A", "212428", "30343A", "41464E", "FFD18F" },
            new[] { "1A142B", "281F40", "382C57", "4B3D70", "CEB0FF" }
        };

        public static Color Parse(string hex) { return (Color)ColorConverter.ConvertFromString("#" + hex); }
        public static Brush Brush(string key) { return (Brush)Application.Current.Resources[key]; }
        public static Color Color(string key) { return ((SolidColorBrush)Brush(key)).Color; }

        /// <summary>Dark or light text, whichever reads better on the background.</summary>
        public static Color Contrast(Color bg) { return bg.R * 299 + bg.G * 587 + bg.B * 114 > 140000 ? Parse("081526") : Colors.White; }

        static void Set(string key, Color c)
        {
            var b = new SolidColorBrush(c);
            b.Freeze();
            Application.Current.Resources[key] = b;
        }

        public static void Apply(Options o)
        {
            var p = palettes[o.Theme];
            string[] keys = { "Bg", "Panel", "Raised", "Line", "Accent" };
            for (int i = 0; i < keys.Length; i++) Set(keys[i], Parse(p[i]));
            if (o.Accent != 0)
            {
                var c = System.Drawing.Color.FromArgb(o.Accent);
                Set("Accent", System.Windows.Media.Color.FromRgb(c.R, c.G, c.B));
            }
            Set("OnAccent", Contrast(Color("Accent")));
        }

        public static Color Mix(Color a, Color b, double t)
        {
            Func<byte, byte, byte> m = (x, y) => (byte)Math.Round(x + (y - x) * t);
            return System.Windows.Media.Color.FromRgb(m(a.R, b.R), m(a.G, b.G), m(a.B, b.B));
        }

        public static Brush Solid(Color c) { var b = new SolidColorBrush(c); b.Freeze(); return b; }
    }

    /// <summary>Short constructors for pages that are built in code.</summary>
    static class Ui
    {
        public static T Themed<T>(this T e, DependencyProperty p, string key) where T : FrameworkElement
        {
            e.SetResourceReference(p, key);
            return e;
        }

        public static T At<T>(this T e, int column, int row = 0, int span = 1) where T : UIElement
        {
            Grid.SetColumn(e, column);
            Grid.SetRow(e, row);
            Grid.SetColumnSpan(e, span);
            return e;
        }

        public static T Gap<T>(this T e, double left, double top, double right = 0, double bottom = 0) where T : FrameworkElement
        {
            e.Margin = new Thickness(left, top, right, bottom);
            return e;
        }

        public static TextBlock Text(string s, double size = 13, string color = "Ink", bool bold = false)
        {
            var t = new TextBlock { Text = s, FontSize = size, FontWeight = bold ? FontWeights.SemiBold : FontWeights.Normal };
            return t.Themed(TextBlock.ForegroundProperty, color);
        }

        public static TextBlock Title(string s) { return Text(s, 15, "Accent", true).Gap(0, 0, 0, 8); }

        public static Button Button(string s, Action click, string style = null)
        {
            var b = new Button { Content = s };
            if (style != null) b.Style = (Style)Application.Current.Resources[style];
            b.Click += (o, e) => Dialog.Try(b, click);
            return b;
        }

        /// <summary>Button with background work. The button that must stay clickable handles its own second click.</summary>
        public static Button Async(string s, Func<System.Threading.Tasks.Task> work, string style = null)
        {
            var b = Button(s, () => { }, style);
            b.Click += async (o, e) =>
            {
                try { await work(); }
                catch (Exception ex) when (!(ex is OutOfMemoryException)) { Log.Error("action", ex); Dialog.Show(b, ex.Message, "Не получилось"); }
            };
            return b;
        }

        public static CheckBox Switch(string s, bool value, Action<bool> set)
        {
            var c = new CheckBox { Content = new TextBlock { Text = s }, IsChecked = value };
            c.Click += (o, e) => set(c.IsChecked == true);
            return c;
        }

        public static ComboBox Pick(IEnumerable items, int selected, Action<int> set = null)
        {
            var c = new ComboBox();
            foreach (var i in items) c.Items.Add(i);
            c.SelectedIndex = Math.Max(0, Math.Min(selected, c.Items.Count - 1));
            if (set != null) c.SelectionChanged += (o, e) => { if (c.SelectedIndex >= 0) set(c.SelectedIndex); };
            return c;
        }

        public static Border Card(UIElement child, double padding = 14)
        {
            return new Border { CornerRadius = new CornerRadius(12), Padding = new Thickness(padding), Child = child }
                .Themed(Border.BackgroundProperty, "Panel");
        }

        public static StackPanel Stack(params UIElement[] items) { return Fill(new StackPanel(), items); }
        public static StackPanel Line(params UIElement[] items) { return Fill(new StackPanel { Orientation = Orientation.Horizontal }, items); }
        public static WrapPanel Wrap(params UIElement[] items) { return Fill(new WrapPanel(), items); }
        static T Fill<T>(T p, UIElement[] items) where T : Panel { foreach (var i in items) p.Children.Add(i); return p; }

        /// <summary>Widths like "2*", "120" or "auto", separated by spaces.</summary>
        public static Grid Columns(string widths, params UIElement[] items)
        {
            var g = new Grid();
            foreach (var w in widths.Split(' ')) g.ColumnDefinitions.Add(new ColumnDefinition { Width = Length(w) });
            for (int i = 0; i < items.Length; i++) { if (items[i] == null) continue; g.Children.Add(items[i].At(i)); }
            return g;
        }

        public static Grid Rows(string heights, params UIElement[] items)
        {
            var g = new Grid();
            foreach (var h in heights.Split(' ')) g.RowDefinitions.Add(new RowDefinition { Height = Length(h) });
            for (int i = 0; i < items.Length; i++) g.Children.Add(items[i].At(0, i));
            return g;
        }

        static GridLength Length(string s) { return (GridLength)new GridLengthConverter().ConvertFromInvariantString(s); }

        public static StackPanel Labeled(string label, FrameworkElement e, double width = double.NaN)
        {
            e.Width = width;
            e.HorizontalAlignment = double.IsNaN(width) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
            System.Windows.Automation.AutomationProperties.SetName(e, label);
            return Stack(Text(label, 12, "Soft").Gap(0, 0, 0, 4), e);
        }

        public static MenuItem Item(string s, Action click, bool check = false)
        {
            var m = new MenuItem { Header = s, IsChecked = check };
            m.Click += (o, e) => Dialog.Try(m, click);
            return m;
        }

        public static void Open(ContextMenu menu, UIElement target)
        {
            menu.PlacementTarget = target;
            menu.Placement = target == null ? PlacementMode.MousePoint : PlacementMode.Bottom;
            menu.IsOpen = true;
        }
    }

    /// <summary>Whole number with buttons, wheel and arrow keys.</summary>
    sealed class NumberBox : Grid
    {
        readonly TextBox box = new TextBox();
        readonly int min, max, step;
        int value;
        public event Action<int> Changed = delegate { };

        public NumberBox(int min, int max, int value, int step = 1)
        {
            this.min = min; this.max = max; this.step = step;
            ColumnDefinitions.Add(new ColumnDefinition());
            ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            Children.Add(box);
            var buttons = new StackPanel { Width = 22, Margin = new Thickness(0, 2, 2, 2) };
            foreach (int sign in new[] { 1, -1 })
            {
                int d = sign;
                var b = new RepeatButton
                {
                    Content = new System.Windows.Shapes.Path
                    {
                        Data = Geometry.Parse(d > 0 ? "M0,4 L4,0 L8,4" : "M0,0 L4,4 L8,0"), StrokeThickness = 1.6
                    }.Themed(System.Windows.Shapes.Shape.StrokeProperty, "Accent"),
                    Height = 15, Background = Brushes.Transparent, BorderThickness = new Thickness(0), Focusable = false, Cursor = Cursors.Hand,
                    Style = (Style)Application.Current.Resources["Step"]
                };
                b.Click += (o, e) => Value = this.value + d * this.step;
                buttons.Children.Add(b);
            }
            Children.Add(buttons.At(1));
            SetColumnSpan(box, 2);
            SetZIndex(buttons, 1);
            this.value = Math.Max(min, Math.Min(max, value));
            Print();
            box.LostFocus += (o, e) => Commit();
            box.PreviewKeyDown += (o, e) =>
            {
                if (e.Key == Key.Enter) Commit();
                else if (e.Key == Key.Up) Value = this.value + this.step;
                else if (e.Key == Key.Down) Value = this.value - this.step;
                else return;
                e.Handled = true;
            };
            box.PreviewMouseWheel += (o, e) =>
            {
                if (!box.IsKeyboardFocused) return;
                Value = this.value + Math.Sign(e.Delta) * this.step;
                e.Handled = true;
            };
        }

        void Print() { box.Text = value.ToString("N0"); }

        void Commit()
        {
            int v;
            string digits = new string(box.Text.Where(char.IsDigit).ToArray());
            Value = int.TryParse(digits, out v) ? v : value;
        }

        public int Value
        {
            get { return value; }
            set
            {
                value = Math.Max(min, Math.Min(max, value));
                bool changed = value != this.value;
                this.value = value;
                Print();
                if (changed) Changed(value);
            }
        }

        /// <summary>Takes a number that is still being typed.</summary>
        public int Read() { Commit(); return value; }
    }

    /// <summary>Themed replacement of MessageBox.</summary>
    static class Dialog
    {
        static bool? Run(DependencyObject owner, string title, string text, string yes, string no)
        {
            var host = owner == null ? null : Window.GetWindow(owner);
            var w = new Window
            {
                Title = title, SizeToContent = SizeToContent.WidthAndHeight, WindowStyle = WindowStyle.None, AllowsTransparency = true,
                Background = Brushes.Transparent, ResizeMode = ResizeMode.NoResize, ShowInTaskbar = host == null, Topmost = true,
                WindowStartupLocation = host != null && host.IsVisible ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen
            };
            if (host != null && host.IsVisible) w.Owner = host;
            var buttons = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 18, 0, 0) };
            if (no != null) buttons.Children.Add(Cancel(w, no));
            var ok = Ui.Button(yes, () => w.DialogResult = true, "Primary").Gap(8, 0);
            ok.IsDefault = true;
            buttons.Children.Add(ok);
            var body = Ui.Stack(Ui.Title(title), Ui.Text(text, 14), buttons);
            body.MinWidth = 300;
            body.MaxWidth = 460;
            w.Content = new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1), Padding = new Thickness(20), Child = body }
                .Themed(Border.BackgroundProperty, "Bg").Themed(Border.BorderBrushProperty, "Line");
            w.PreviewKeyDown += (o, e) => { if (e.Key == Key.Escape) w.Close(); };
            return w.ShowDialog();
        }

        static Button Cancel(Window w, string text)
        {
            var b = Ui.Button(text, w.Close);
            b.IsCancel = true;
            return b;
        }

        public static void Show(DependencyObject owner, string text, string title = "Snowman Helper") { Run(owner, title, text, "Понятно", null); }
        public static bool Ask(DependencyObject owner, string title, string text, string yes) { return Run(owner, title, text, yes, "Отмена") == true; }

        /// <summary>Runs a user action. Expected problems become a message, everything is logged.</summary>
        public static void Try(DependencyObject owner, Action action)
        {
            try { action(); }
            catch (Exception ex) when (!(ex is OutOfMemoryException))
            {
                Log.Error("action", ex);
                Show(owner, ex.Message, "Не получилось");
            }
        }
    }
}
