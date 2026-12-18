using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

namespace SnowmanHelper
{
    /// <summary>The small panel that stays next to the game.</summary>
    sealed class HudWindow : Window
    {
        const int KeyCount = 6;
        static readonly string PlacePath = System.IO.Path.Combine(Storage.Root, "window.txt");

        readonly Engine engine;
        readonly Options options;
        readonly bool[] registered = new bool[KeyCount];
        readonly ScaleTransform scale = new ScaleTransform(1, 1);
        readonly DispatcherTimer pulse = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(40) };
        readonly SnowView snow = new SnowView();
        double glow;
        int lastBest = -1;
        bool placed;

        readonly Ellipse state = new Ellipse { Width = 9, Height = 9, VerticalAlignment = VerticalAlignment.Center };
        readonly TextBlock best = Ui.Text("", 27, "OnAccent", true), headline = Ui.Text("", 15, "Ink", true), subline = Ui.Text("", 13, "Soft");
        readonly Border badge, track, bar;
        readonly BoardView board = new BoardView(43, 37);
        readonly TextBlock cases = Ui.Text("", 13, "Amber", true), coins = Ui.Text("", 13, "Amber", true), opened = Ui.Text("", 13, "Soft");
        readonly TextBlock tacticName = Ui.Text("", 13, "Ink", true), why = Ui.Text("", 13, "Soft"), odds = Ui.Text("", 14, "Ink", true);
        readonly TextBlock session = Ui.Text("", 13, "Amber", true), more = Ui.Text("", 13, "Accent", true);
        readonly Button pause, forecast, reset;
        readonly StackPanel picks = Ui.Line(), details, full, medium;
        readonly TextBlock mini = Ui.Text("", 14, "Accent", true);
        readonly TextBlock brand;
        readonly Button tactic;

        public event Action<string> OpenCenter = delegate { };
        public event Action OpenWizard = delegate { };
        public event Action SelectArea = delegate { };

        public HudWindow(Engine engine)
        {
            this.engine = engine;
            options = engine.Options;
            Title = "Snowman Helper";
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.CanMinimize;
            SizeToContent = SizeToContent.WidthAndHeight;
            ShowActivated = false;
            UseLayoutRounding = true;
            this.Themed(ForegroundProperty, "Ink");

            brand = new TextBlock { FontSize = 16, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(9, 0, 0, 0) };
            var helper = new System.Windows.Documents.Run(" Helper");
            helper.SetResourceReference(System.Windows.Documents.TextElement.ForegroundProperty, "Accent");
            brand.Inlines.Add("Snowman");
            brand.Inlines.Add(helper);
            mini.VerticalAlignment = VerticalAlignment.Center;
            mini.Margin = new Thickness(9, 0, 0, 0);
            mini.TextWrapping = TextWrapping.NoWrap;
            mini.TextTrimming = TextTrimming.CharacterEllipsis;

            var header = Ui.Columns("auto * auto auto auto", state, Overlay(brand, mini),
                Tool("⤢", "Размер окна", () => ChangeView((options.View + 1) % 3)), Tool("–", "Свернуть", Minimize), Tool("✕", "Закрыть", Close));
            header.Height = 40;
            header.Background = Brushes.Transparent;
            header.Cursor = Cursors.SizeAll;
            header.MouseLeftButtonDown += (s, e) => { if (e.ButtonState == MouseButtonState.Pressed) { DragMove(); SavePlace(); } };

            best.HorizontalAlignment = HorizontalAlignment.Center;
            best.VerticalAlignment = VerticalAlignment.Center;
            badge = new Border { Width = 62, Height = 56, CornerRadius = new CornerRadius(11), Child = best }.Themed(Border.BackgroundProperty, "Accent");
            bar = new Border { HorizontalAlignment = HorizontalAlignment.Left, CornerRadius = new CornerRadius(2) }.Themed(Border.BackgroundProperty, "Accent");
            track = new Border { Height = 4, CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 5, 0, 0), Child = bar }.Themed(Border.BackgroundProperty, "Line");
            headline.TextTrimming = subline.TextTrimming = TextTrimming.CharacterEllipsis;
            headline.TextWrapping = subline.TextWrapping = TextWrapping.NoWrap;
            var hero = Ui.Card(Ui.Columns("auto *", badge, Ui.Stack(headline, subline, track).Gap(12, 2)), 9);
            hero.Cursor = Cursors.Hand;
            hero.MouseLeftButtonUp += (s, e) => ToggleDetails();
            System.Windows.Automation.AutomationProperties.SetLiveSetting(headline, System.Windows.Automation.AutomationLiveSetting.Polite);

            board.Tip = WhatIf;
            board.Click += (i, button) => { if (button == MouseButton.Right) CellMenu(i); };
            board.HorizontalAlignment = HorizontalAlignment.Center;

            coins.HorizontalAlignment = HorizontalAlignment.Center;
            opened.HorizontalAlignment = HorizontalAlignment.Right;
            var counters = Ui.Columns("* * *", cases, coins, opened).Gap(4, 8, 4, 10);

            tacticName.TextTrimming = TextTrimming.CharacterEllipsis;
            tacticName.TextWrapping = TextWrapping.NoWrap;
            tactic = Ui.Button("", TacticMenu);
            tactic.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            tactic.Content = Ui.Columns("* auto", tacticName, Ui.Text("▾", 13, "Accent", true));
            pause = Ui.Button("", engine.TogglePause);
            reset = Ui.Button("Сбросить правки", engine.DropCorrections);
            var actions = Ui.Rows("auto auto auto",
                Ui.Columns("* 8 112", tactic, null, Ui.Button("Тактики", () => OpenCenter("Тактики"))),
                Ui.Columns("* 8 112", pause, null, Ui.Button("Найти поле", engine.ResetArea)).Gap(0, 8),
                Ui.Columns("* 8 112", Ui.Button("Мой центр", () => OpenCenter(""), "Primary"), null, Ui.Button("Выделить", () => SelectArea())).Gap(0, 8));

            more.Cursor = session.Cursor = Cursors.Hand;
            more.MouseLeftButtonUp += (s, e) => ToggleDetails();
            session.MouseLeftButtonUp += (s, e) => OpenCenter("Сессии");
            session.HorizontalAlignment = HorizontalAlignment.Right;
            session.TextWrapping = TextWrapping.NoWrap;
            forecast = Ui.Button("", () => { if (engine.Forecast != null) new ForecastWindow(engine, this).Show(); }, "Ghost");
            forecast.HorizontalContentAlignment = HorizontalAlignment.Left;
            forecast.Padding = new Thickness(0);
            forecast.SetResourceReference(ForegroundProperty, "Accent");
            details = Ui.Stack(picks, odds.Gap(0, 10), why.Gap(0, 2), forecast);

            full = Ui.Stack(hero, board.Gap(0, 8), counters, actions, reset.Gap(0, 8),
                Ui.Columns("auto *", more, session).Gap(4, 12, 4, 2), details.Gap(4, 8, 4));
            medium = Ui.Stack();
            var root = new Grid { Width = 326 };
            var layout = Ui.Stack(header, full, medium).Gap(14, 2, 14, 12);
            root.Children.Add(new Border { CornerRadius = new CornerRadius(14), BorderThickness = new Thickness(1) }
                .Themed(Border.BackgroundProperty, "Bg").Themed(Border.BorderBrushProperty, "Line"));
            root.Children.Add(layout);
            root.Children.Add(snow);
            root.LayoutTransform = scale;
            Content = root;

            MouseRightButtonUp += (s, e) => { if (!e.Handled) QuickMenu(); };
            pulse.Tick += (s, e) =>
            {
                glow -= .06;
                if (glow <= 0) { glow = 0; pulse.Stop(); }
                board.Pulse = Math.Sin(glow * Math.PI * 3) * .5 + .5 * glow;
            };
            engine.Changed += Refresh;
            engine.Closed += OnClosed;
            SourceInitialized += (s, e) =>
            {
                HwndSource.FromHwnd(new WindowInteropHelper(this).Handle).AddHook(Hook);
                ApplyOptions();
            };
            ContentRendered += (s, e) => { if (!placed) { placed = true; LoadPlace(); } };
            StateChanged += (s, e) => { if (WindowState == WindowState.Minimized && options.Tray) Hide(); };
            SizeChanged += (s, e) => { if (placed) KeepVisible(); };
        }

        static Grid Overlay(params UIElement[] items) { var g = new Grid(); foreach (var i in items) g.Children.Add(i); return g; }

        static Button Tool(string icon, string name, Action act)
        {
            var b = Ui.Button(icon, act, "Ghost");
            b.Width = 34;
            b.Height = 32;
            b.Padding = new Thickness(0);
            b.FontSize = 15;
            b.ToolTip = name;
            System.Windows.Automation.AutomationProperties.SetName(b, name);
            return b;
        }

        // ---- Window ----

        void Minimize() { WindowState = WindowState.Minimized; }

        public void Restore()
        {
            Show();
            WindowState = WindowState.Normal;
            Activate();
            Refresh();
        }

        void LoadPlace()
        {
            var area = Forms.Screen.PrimaryScreen.WorkingArea;
            var size = Native.Bounds(this).Size;
            int x = area.Right - size.Width - 20, y = area.Top + (area.Height - size.Height) / 2;
            try
            {
                if (File.Exists(PlacePath))
                {
                    var v = File.ReadAllLines(PlacePath);
                    int px, py;
                    if (v.Length >= 2 && int.TryParse(v[0], out px) && int.TryParse(v[1], out py) &&
                        Forms.Screen.AllScreens.Any(s => s.WorkingArea.Contains(px + 20, py + 20))) { x = px; y = py; }
                }
            }
            catch (IOException ex) { Log.Error("window place", ex); }
            Native.Move(this, x, y);
            KeepVisible();
        }

        void SavePlace()
        {
            try
            {
                var r = Native.Bounds(this);
                Directory.CreateDirectory(Storage.Root);
                File.WriteAllLines(PlacePath, new[] { r.X.ToString(), r.Y.ToString() });
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException) { Log.Error("window place", ex); }
        }

        void KeepVisible()
        {
            if (WindowState == WindowState.Minimized) return;
            var r = Native.Bounds(this);
            var area = Forms.Screen.FromRectangle(r).WorkingArea;
            int x = Math.Max(area.Left, Math.Min(r.X, area.Right - r.Width)), y = Math.Max(area.Top, Math.Min(r.Y, area.Bottom - r.Height));
            if (x != r.X || y != r.Y) Native.Move(this, x, y);
        }

        public void ApplyOptions()
        {
            Topmost = options.Top;
            Opacity = options.Opacity / 100.0;
            scale.ScaleX = scale.ScaleY = options.Scale / 100.0;
            FreeKeys();
            var handle = new WindowInteropHelper(this).Handle;
            if (handle != IntPtr.Zero)
                for (int i = 0; i < KeyCount; i++)
                    if (options.Keys[i] > 0) registered[i] = Native.RegisterHotKey(handle, i + 1, 0x4000, (uint)(0x70 + options.Keys[i] - 1));
            Refresh();
        }

        /// <summary>Keys that another program has already taken.</summary>
        public string TakenKeys()
        {
            return string.Join(", ", Enumerable.Range(0, KeyCount).Where(i => options.Keys[i] > 0 && !registered[i]).Select(i => "F" + options.Keys[i]));
        }

        void FreeKeys()
        {
            var handle = new WindowInteropHelper(this).Handle;
            for (int i = 0; i < KeyCount; i++)
                if (registered[i]) { Native.UnregisterHotKey(handle, i + 1); registered[i] = false; }
        }

        protected override void OnClosed(EventArgs e)
        {
            FreeKeys();
            pulse.Stop();
            engine.Changed -= Refresh;
            engine.Closed -= OnClosed;
            base.OnClosed(e);
        }

        IntPtr Hook(IntPtr window, int message, IntPtr w, IntPtr l, ref bool handled)
        {
            if (message != Native.HotKeyMessage) return IntPtr.Zero;
            handled = true;
            switch (w.ToInt32() - 1)
            {
                case 0: if (IsVisible && WindowState != WindowState.Minimized) Hide(); else Restore(); break;
                case 1: ChangeView((options.View + 1) % 3); break;
                case 2: engine.TogglePause(); break;
                case 3: engine.ResetArea(); break;
                case 4:
                    var plans = engine.Library.Sorted();
                    Dialog.Try(this, () => engine.Select(plans[(plans.FindIndex(p => p.Title == engine.Active.Title) + 1) % plans.Count]));
                    break;
                case 5: OpenCenter(""); break;
            }
            return IntPtr.Zero;
        }

        void ChangeView(int view) { options.View = view; engine.SaveOptions(); Refresh(); }
        void ToggleDetails() { options.Expanded = !options.Expanded; engine.SaveOptions(); Refresh(); }

        // ---- Menus ----

        void TacticMenu()
        {
            var menu = new ContextMenu();
            foreach (var t in engine.Library.Sorted())
            {
                var choice = t;
                var item = Ui.Item("", () => engine.Select(choice), t.Title == engine.Active.Title);
                string tip = Library.Tip(t);
                item.Header = Ui.Stack(Ui.Text(t.ToString(), 13, "Ink", true), Ui.Text(tip.Length > 60 ? tip.Substring(0, 60) + "…" : tip, 12, "Soft"));
                menu.Items.Add(item);
            }
            Ui.Open(menu, tactic);
        }

        void CellMenu(int cell)
        {
            if (engine.Board == null) return;
            var menu = new ContextMenu();
            string[] labels = { "Как на экране", "Закрыто", "Предмет", "Предмет + рамка", "Кейс", "Кейс + рамка" };
            for (int i = 0; i < labels.Length; i++)
            {
                int value = i - 1;
                menu.Items.Add(Ui.Item(Field.Name(cell) + "  ·  " + labels[i], () => engine.Correct(cell, value)));
            }
            if (engine.CanUndo) menu.Items.Add(Ui.Item("Отменить последнюю правку", engine.UndoCorrection));
            Ui.Open(menu, null);
        }

        void QuickMenu()
        {
            var menu = new ContextMenu();
            menu.Items.Add(Ui.Item("Мой центр", () => OpenCenter("")));
            menu.Items.Add(Ui.Item("Мастер настройки", () => OpenWizard()));
            menu.Items.Add(Ui.Item("Сменить размер окна", () => ChangeView((options.View + 1) % 3)));
            menu.Items.Add(Ui.Item("Карта вероятностей", () => { options.Heat = !options.Heat; engine.SaveOptions(); Refresh(); }, options.Heat));
            menu.Items.Add(Ui.Item("Подсветка поверх игры", () => { options.Overlay = !options.Overlay; engine.SaveOptions(); engine.Rescan(); }, options.Overlay));
            menu.Items.Add(Ui.Item("Пауза / продолжить", engine.TogglePause));
            menu.Items.Add(Ui.Item("Найти поле", engine.ResetArea));
            menu.Items.Add(Ui.Item("Состояние распознавания", () => Dialog.Show(this,
                "Поле: " + (engine.Region.IsEmpty ? "не найдено" : engine.Region.Width + " × " + engine.Region.Height + ", слева " + engine.Region.X + ", сверху " + engine.Region.Y) +
                "\nСовпавших кадров: " + engine.Stable + "\nРежим: " + ModeName() + "\nВариантов: " + (engine.Result == null ? "—" : engine.Result.Count.ToString("N0")),
                "Распознавание")));
            Ui.Open(menu, null);
        }

        string ModeName() { return engine.Mode == 2 ? "Турбовик" : engine.Mode == 1 ? "Снеговик" : "не определён"; }

        // ---- Content ----

        /// <summary>Tooltip of a closed cell: what each result would tell us.</summary>
        string WhatIf(int i)
        {
            var r = engine.Result;
            if (r == null || engine.Board == null || engine.Board[i] != 0 || r.Total == 0 || r.Found == Field.Cases) return null;
            string[] names = { "Предмет", "Предмет с рамкой", "Кейс", "Кейс с рамкой" };
            var rows = Enumerable.Range(0, 4).Where(k => r.Outcomes[i, k] > 0).OrderByDescending(k => r.Outcomes[i, k])
                .Select(k => names[k] + "  ·  " + ((double)r.Outcomes[i, k] / r.Total).ToString("P0") + (engine.Learned ? "" : "  ·  останется " + r.Outcomes[i, k].ToString("N0")));
            return "Что если открыть " + Field.Name(i) + "?  Сейчас вариантов " + r.Count.ToString("N0") + "\n" + string.Join("\n", rows);
        }

        CellLook Look(int i)
        {
            Color panel = Theme.Color("Panel"), accent = Theme.Color("Accent"), amber = Theme.Color("Amber"), soft = Theme.Color("Soft"), ink = Theme.Color("Ink");
            int v = engine.Board == null ? 0 : engine.Board[i];
            var c = new CellLook { Fill = panel, Ink = soft, Text = "·", Dot = engine.IsCorrected(i) };
            if (v != 0)
            {
                c.Case = Field.IsCase(v);
                c.Text = "✓";
                c.Fill = c.Case ? Theme.Mix(panel, amber, .24) : Theme.Mix(panel, Theme.Color("Bg"), .55);
                c.Ink = c.Case ? amber : soft;
                if (Field.HasBorder(v)) { c.Edge = amber; c.EdgeWidth = 2; }
                return c;
            }
            var r = engine.Result;
            if (r == null || r.Best < 0) return c;
            c.Text = r.Hits[i] == 0 ? "–" : r.Chance(i);
            c.Ink = r.Hits[i] == 0 ? Theme.Mix(soft, panel, .45) : r.Hits[i] == r.Total ? accent : ink;
            bool start = r.Count == Field.LayoutCount, pick = !options.PanelHints && engine.Picks.Contains(i);
            if (start && !pick && i != r.Best && !options.Heat) { c.Text = "·"; c.Ink = soft; }
            if (options.Heat && r.Hits[i] > 0)
            {
                double p = r.Share(i);
                c.Fill = Theme.Parse(p >= .65 ? "933D50" : p >= .35 ? "8B522B" : p >= .2 ? "216259" : "254D7C");
                c.Ink = Colors.White;
            }
            if (i == r.Best) { c.Fill = accent; c.Ink = Theme.Contrast(accent); c.Glow = true; }
            else if (pick) { c.Edge = accent; c.EdgeWidth = 1.5; }
            return c;
        }

        public void Refresh()
        {
            var r = engine.Result;
            bool advice = r != null && r.Best >= 0, finished = r != null && r.Found == Field.Cases;
            state.SetResourceReference(Shape.FillProperty, engine.Paused ? "Amber" : r != null && r.Total > 0 ? "Accent" : "Soft");

            badge.Visibility = advice || finished && engine.Medal != "" ? Visibility.Visible : Visibility.Collapsed;
            badge.SetResourceReference(Border.BackgroundProperty, finished ? "Amber" : "Accent");
            track.Visibility = advice ? Visibility.Visible : Visibility.Collapsed;
            if (advice)
            {
                best.Text = Field.Name(r.Best);
                headline.Text = r.Reason;
                subline.Text = "Шанс кейса  " + r.Chance(r.Best);
                bar.Width = 196 * r.Share(r.Best);
            }
            else if (finished)
            {
                best.Text = "★";
                headline.Text = engine.Medal == "" ? "Карточка закрыта" : engine.Medal;
                subline.Text = engine.Finish;
            }
            else
            {
                headline.Text = engine.Paused ? "Пауза" : engine.Status;
                subline.Text = engine.Guidance();
            }
            headline.ToolTip = headline.Text;
            subline.ToolTip = subline.Text;

            board.Set(Look);
            board.Opacity = engine.Board != null && r == null ? .6 : 1;
            cases.Text = "Кейсы  " + (r == null ? "–" : r.Found.ToString()) + " / 4";
            opened.Text = engine.Board == null ? "Открыто  –" : "Открыто  " + engine.Board.Count(x => x != 0) + " / 30";
            coins.Text = engine.Mode == 2 && engine.Board != null ? (engine.Coins.HasValue ? engine.Coins.Value.ToString("N0") : "—") + " уг." : "";
            coins.SetResourceReference(TextBlock.ForegroundProperty, engine.Coins < 10 ? "Danger" : "Amber");

            tacticName.Text = engine.Active.Title;
            pause.Content = (engine.Paused ? "Продолжить" : "Пауза") + (registered[2] ? "   F" + options.Keys[2] : "");
            pause.SetResourceReference(BackgroundProperty, engine.Paused ? "Accent" : "Raised");
            pause.SetResourceReference(ForegroundProperty, engine.Paused ? "OnAccent" : "Ink");
            reset.Visibility = engine.Corrected ? Visibility.Visible : Visibility.Collapsed;

            more.Text = options.Expanded ? "Свернуть  ▴" : "Почему сюда?  ▾";
            session.Text = engine.SessionLine();
            details.Visibility = options.Expanded ? Visibility.Visible : Visibility.Collapsed;
            if (options.Expanded) FillDetails(r, advice);

            full.Visibility = options.View == 0 ? Visibility.Visible : Visibility.Collapsed;
            medium.Visibility = options.View == 1 ? Visibility.Visible : Visibility.Collapsed;
            brand.Visibility = options.View == 0 ? Visibility.Visible : Visibility.Collapsed;
            mini.Visibility = options.View == 0 ? Visibility.Collapsed : Visibility.Visible;
            mini.Text = advice ? Field.Name(r.Best) + "   " + r.Chance(r.Best) + "   ·   " + r.Found + "/4" : engine.Paused ? "Пауза" : engine.Status;
            if (options.View == 1) FillMedium(r, advice);

            if (options.Smooth && advice && r.Best != lastBest) { glow = 1; pulse.Start(); }
            lastBest = advice ? r.Best : -1;
            if (IsVisible && WindowState != WindowState.Minimized)
                Dispatcher.BeginInvoke((Action)engine.MarkShown, DispatcherPriority.Loaded);
        }

        void FillDetails(Solver r, bool advice)
        {
            picks.Children.Clear();
            picks.Visibility = options.PanelHints && advice ? Visibility.Visible : Visibility.Collapsed;
            if (options.PanelHints && advice)
                foreach (int k in engine.Picks)
                {
                    var t = Ui.Text(Field.Name(k) + "   " + r.Chance(k), 13, k == r.Best ? "Accent" : "Ink", true);
                    t.HorizontalAlignment = HorizontalAlignment.Center;
                    var card = Ui.Card(t, 8);
                    card.Width = 91;
                    picks.Children.Add(card.Gap(0, 0, 6));
                }
            odds.Text = advice && engine.Learned ? "Осталось раскладок: " + r.Count.ToString("N0") : advice ? "Кейс в " + r.Hits[r.Best].ToString("N0") + " из " + r.Total.ToString("N0") + " раскладок" : engine.Status;
            why.Text = advice ? engine.Why() : engine.Guidance();
            forecast.Visibility = advice ? Visibility.Visible : Visibility.Collapsed;
            if (!advice) return;
            if (engine.Forecast == null) { forecast.Content = "Считаю прогноз…"; return; }
            double mean = Simulation.Mean(engine.Forecast);
            forecast.Content = "Ещё ≈ " + mean.ToString("F1") + " хода" +
                (engine.Mode == 0 ? "" : "  ·  " + (mean * (engine.Mode == 2 ? 10 : 1)).ToString("F0") + " уг.") + "   ›";
        }

        void FillMedium(Solver r, bool advice)
        {
            medium.Children.Clear();
            medium.Children.Add(Ui.Card(Ui.Stack(Ui.Text(advice ? r.Reason : engine.Status, 14, "Ink", true),
                Ui.Text(advice ? engine.Active.Title : engine.Guidance(), 13, "Soft")), 11));
            medium.Children.Add(Ui.Columns("* 8 *", Ui.Button("Мой центр", () => OpenCenter("")), null,
                Ui.Button(engine.Paused ? "Продолжить" : "Пауза", engine.TogglePause)).Gap(0, 8));
        }

        void OnClosed(Round r, string[] fresh)
        {
            if (options.Snow && options.Smooth && IsVisible) snow.Start();
            if (fresh.Length > 0) Toast("Новая награда: " + string.Join(", ", fresh));
        }

        public Action<string> Toast = delegate { };
    }

    /// <summary>Distribution of the moves left for the current field.</summary>
    sealed class ForecastWindow : Window
    {
        public ForecastWindow(Engine engine, Window owner)
            : this("Прогноз  ·  " + engine.Active.Title, engine.Forecast, null, engine.Mode == 1 ? 1 : 10, owner) { }

        public ForecastWindow(string title, int[] h, int[] first, int price, Window owner)
        {
            Title = title;
            Owner = owner;
            Width = 660;
            Height = 440;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            SourceInitialized += (s, e) => Native.Dark(this);
            ResizeMode = ResizeMode.NoResize;
            Topmost = owner != null && owner.Topmost;
            this.Themed(BackgroundProperty, "Bg");
            double n = h.Sum(), mean = Simulation.Mean(h), sd = Math.Sqrt(h.Select((v, i) => v * (i - mean) * (i - mean)).Sum() / n);
            var chart = new ChartView { Height = 190 };
            chart.Histogram(h);
            Content = Ui.Stack(Ui.Text(title, 18, "Accent", true),
                Ui.Text(string.Format("В среднем {0:F2} хода, {1:F1} уголька.  Разброс ±{2:F1} хода.{3}", mean, mean * price, sd,
                    first == null ? "" : "  Первый кейс на ходу " + Simulation.Mean(first).ToString("F2") + "."), 14).Gap(0, 6, 0, 14),
                Ui.Card(chart),
                Ui.Text("Закончить за   " + string.Join("     ", new[] { 6, 8, 10, 12, 15 }.Select(i => i + "\u00a0ходов\u00a0" + (h.Take(i + 1).Sum() / n).ToString("P0"))), 13).Gap(0, 14, 0, 6),
                Ui.Text("Внизу ходы, над столбцами доля в процентах. Яркий столбец — медиана. Раскладок: " + n.ToString("N0") + ".", 12, "Soft")).Gap(20, 18, 20, 18);
            PreviewKeyDown += (s, e) => { if (e.Key == Key.Escape) Close(); };
        }
    }
}
