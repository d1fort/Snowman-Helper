using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace SnowmanHelper
{
    /// <summary>One section of the center. Pages are created on first use and kept while the window lives.</summary>
    abstract class Page : Grid
    {
        protected readonly CenterWindow Center;
        protected Engine Engine { get { return Center.Engine; } }
        protected Library Library { get { return Center.Engine.Library; } }
        protected Journal Journal { get { return Center.Engine.Journal; } }

        protected Page(CenterWindow center) { Center = center; }

        /// <summary>The page became visible or the journal changed.</summary>
        public virtual void Enter() { }
        /// <summary>The window is closing: stop background work.</summary>
        public virtual void Leave() { }
        /// <summary>False keeps the user on the page, for example because of an unsaved draft.</summary>
        public virtual bool CanLeave() { return true; }
    }

    sealed class CenterWindow : Window
    {
        readonly Dictionary<string, Func<Page>> factory;
        readonly Dictionary<string, Page> pages = new Dictionary<string, Page>();
        readonly Dictionary<string, RadioButton> tabs = new Dictionary<string, RadioButton>();
        readonly ContentControl body = new ContentControl { Focusable = false };
        readonly TextBlock title = Ui.Text("", 24, "Ink", true);
        string current = "";

        public readonly Engine Engine;
        public readonly HudWindow Hud;
        public readonly Backups Backups;
        public string BackupError = "";
        public Action OpenWizard = delegate { }, Restart = delegate { };

        public CenterWindow(Engine engine, HudWindow hud, Backups backups)
        {
            Engine = engine;
            Hud = hud;
            Backups = backups;
            Title = "Snowman Helper  ·  Мой центр";
            Width = 1060;
            Height = 720;
            MinWidth = 960;
            MinHeight = 600;
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            UseLayoutRounding = true;
            this.Themed(BackgroundProperty, "Bg").Themed(ForegroundProperty, "Ink");
            SourceInitialized += (s, e) => Native.Dark(this);

            factory = new Dictionary<string, Func<Page>>
            {
                { "Статистика", () => new StatsPage(this) },
                { "Повторы", () => new ReplayPage(this) },
                { "Аналитика", () => new AnalyticsPage(this) },
                { "Общая база", () => new SharedPage(this) },
                { "Тактики", () => new TacticsPage(this) },
                { "Сравнение", () => new ComparePage(this) },
                { "Сессии", () => new SessionsPage(this) },
                { "Угольки", () => new CoalPage(this) },
                { "Настройки", () => new SettingsPage(this) }
            };
            var nav = Ui.Stack(Ui.Text("Snowman", 20, "Ink", true).Gap(14, 4), Ui.Text("Мой центр", 13, "Accent").Gap(14, 0, 0, 20));
            foreach (var name in factory.Keys)
            {
                string page = name;
                var b = tabs[name] = new RadioButton { Content = name, Style = (Style)Application.Current.Resources["Nav"] };
                b.Click += (s, e) => Open(page);
                nav.Children.Add(b);
            }
            var rail = new DockPanel { Margin = new Thickness(14, 16, 14, 14) };
            var version = Ui.Text("Версия " + typeof(CenterWindow).Assembly.GetName().Version.ToString(3) + "\nDiscord  d1fort", 12, "Soft").Gap(14, 0);
            DockPanel.SetDock(version, Dock.Bottom);
            rail.Children.Add(version);
            rail.Children.Add(nav);
            Content = Ui.Columns("196 *", rail, Ui.Rows("auto *", title.Gap(0, 0, 0, 14), body).Gap(10, 18, 22, 18));

            engine.Closed += OnCard;
            Closing += (s, e) => { if (!Current().CanLeave()) e.Cancel = true; };
            Closed += (s, e) => { engine.Closed -= OnCard; foreach (var p in pages.Values) p.Leave(); };
            Open("Статистика");
        }

        Page Current() { return pages[current]; }

        void OnCard(Round r, string[] fresh) { if (current != "Тактики" && current != "Настройки") Current().Enter(); }

        public T Page<T>(string name) where T : Page
        {
            Page p;
            if (!pages.TryGetValue(name, out p)) p = pages[name] = factory[name]();
            return (T)p;
        }

        /// <summary>Next visit builds the page again.</summary>
        public void Forget(string name) { pages.Remove(name); }

        public void Open(string name)
        {
            if (name == "") name = "Статистика";
            if (current != "" && name != current && !Current().CanLeave()) { tabs[current].IsChecked = true; return; }
            Show(Page<Page>(name), name);
        }

        public void Show(Page page, string name)
        {
            current = name;
            tabs[name].IsChecked = true;
            title.Text = name;
            body.Content = page;
            Dialog.Try(this, page.Enter);
        }
    }

    // ------------------------------------------------------------------ Statistics

    sealed class StatsPage : Page
    {
        public StatsPage(CenterWindow c) : base(c) { }

        static Border Figure(string value, string caption)
        {
            return Ui.Card(Ui.Stack(Ui.Text(value, 26, "Ink", true), Ui.Text(caption, 13, "Soft"))).Gap(0, 0, 10);
        }

        static UIElement Award(Achievement a)
        {
            var icon = Ui.Text(a.Icon, 22, a.Done ? "Accent" : "Soft");
            icon.FontFamily = new System.Windows.Media.FontFamily("Segoe UI Symbol");
            icon.VerticalAlignment = VerticalAlignment.Center;
            var text = Ui.Stack(Ui.Text(a.Title, 13, a.Done ? "Ink" : "Soft", true), Ui.Text(a.Done ? "Получено" : a.Have + " из " + a.Need, 12, a.Done ? "Accent" : "Soft"));
            var card = Ui.Card(Ui.Columns("36 *", icon, text), 11).Gap(0, 0, 10, 10);
            card.ToolTip = a.Text;
            return card;
        }

        public override void Enter()
        {
            Children.Clear();
            var a = Engine.Chronicle();
            var root = new StackPanel();
            if (a.Length == 0)
                root.Children.Add(Ui.Card(Ui.Text("Здесь появятся твои карточки Турбовика. Открой новую карточку в игре: помощник запишет её сам. Карточки обычного Снеговика тоже пишутся, они видны в «Повторах».", 14)).Gap(0, 0, 10, 12));
            root.Children.Add(Ui.Columns("* * * *",
                Figure(a.Length.ToString("N0"), "карточек"), Figure((a.Length * 4).ToString("N0"), "кейсов"),
                Figure((a.Sum(r => r.Moves()) * 10).ToString("N0"), "угольков"),
                Figure(a.Length == 0 ? "—" : a.Average(r => r.Moves() * 10).ToString("F1"), "угольков за карточку")));
            if (a.Length > 0)
                root.Children.Add(Ui.Text("Сегодня " + a.Count(r => r.Time.Date == DateTime.Today) + "   ·   лучшая " + a.Min(r => r.Moves()) +
                    " ход.   ·   худшая " + a.Max(r => r.Moves()) + " ход.   ·   " + Stats.Follow(a), 13, "Soft").Gap(2, 12));

            var awards = Stats.Achievements(a);
            root.Children.Add(Ui.Title("Награды   " + awards.Count(x => x.Done) + " из " + awards.Length).Gap(0, 22, 0, 10));
            var grid = new System.Windows.Controls.Primitives.UniformGrid { Columns = 4 };
            foreach (var x in awards) grid.Children.Add(Award(x));
            root.Children.Add(grid);

            if (a.Length > 0)
            {
                root.Children.Add(Ui.Title("По тактикам").Gap(0, 12, 0, 10));
                var rows = new StackPanel();
                foreach (var g in a.GroupBy(r => r.Strategy()).OrderBy(g => g.Average(r => r.Moves())))
                    rows.Children.Add(Ui.Columns("2* * * *", Ui.Text(g.Key, 13, "Ink", true), Ui.Text("карточек " + g.Count(), 13, "Soft"),
                        Ui.Text(g.Average(r => r.Moves()).ToString("F2") + " хода", 13, "Soft"),
                        Ui.Text(g.Average(r => 10 * r.Moves()).ToString("F1") + " уг.", 13)).Gap(0, 5, 0, 5));
                root.Children.Add(Ui.Card(rows).Gap(0, 0, 10));
            }
            var snow = Engine.Snowman.Closed();
            if (snow.Length > 0)
                root.Children.Add(Ui.Text("Обычный Снеговик:  карточек " + snow.Length + "   ·   в среднем " + snow.Average(r => r.Moves()).ToString("F1") + " уг.   ·   лучшая " + snow.Min(r => r.Moves()) + " ход.", 13, "Soft").Gap(2, 14));
            int waiting = Journal.Items.Count(r => !r.Complete && r.Estimated), parts = Journal.Items.Count(r => !r.Complete && !r.Estimated);
            if (waiting + parts > 0)
                root.Children.Add(Ui.Text("Ждут проверки: " + waiting + "   ·   незаконченных записей: " + parts, 13, "Amber").Gap(2, 14));
            if (Journal.Error != "") root.Children.Add(Ui.Text(Journal.Error + ". Подробности в helper.log рядом с настройками.", 13, "Danger").Gap(2, 8));
            Children.Add(new ScrollViewer { Content = root, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false });
        }
    }

    // ------------------------------------------------------------------ Replays

    sealed class ReplayPage : Page
    {
        readonly ListBox rounds = new ListBox();
        readonly BoardView board = new BoardView(66, 50, 5);
        readonly TextBlock info = Ui.Text("", 14), result = Ui.Text("", 13, "Soft");
        readonly Slider line = new Slider { IsSnapToTickEnabled = true, TickFrequency = 1, SmallChange = 1, LargeChange = 1 };
        readonly Button play, confirm, review, others, share;
        readonly ComboBox source;
        readonly System.Windows.Threading.DispatcherTimer timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(700) };

        public ReplayPage(CenterWindow c) : base(c)
        {
            play = Ui.Button("Проиграть", Play, "Primary");
            confirm = Ui.Button("Проверить итог", Confirm);
            review = Ui.Async("Разбор и удача", Review);
            others = Ui.Async("Другие тактики", Others);
            share = Ui.Button("Поделиться", Share);
            share.ToolTip = "Скопировать код этой партии";
            source = Ui.Pick(new[] { "Мой Турбовик", "Мой Снеговик", "Общая база" }, 0, i => Enter());
            line.ValueChanged += (s, e) => Draw();
            rounds.SelectionChanged += (s, e) => Load();
            timer.Tick += (s, e) => { if (line.Value < line.Maximum) line.Value++; else Stop(); };
            var right = Ui.Stack(board, info.Gap(20, 14), line.Gap(20, 10, 0, 10),
                Ui.Line(Ui.Button("◀", () => line.Value--), play.Gap(8, 0), Ui.Button("▶", () => line.Value++).Gap(8, 0), confirm.Gap(8, 0)).Gap(20, 0),
                Ui.Line(review, others.Gap(8, 0), share.Gap(8, 0)).Gap(20, 10), result.Gap(20, 12));
            right.Width = 470;
            right.HorizontalAlignment = HorizontalAlignment.Left;
            Children.Add(Ui.Columns("250 24 *", Ui.Rows("auto *", source.Gap(0, 0, 0, 8), rounds), null,
                new ScrollViewer { Content = right, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }));
        }

        Round Selected { get { return rounds.SelectedItem as Round; } }

        public override void Enter()
        {
            var old = Selected;
            rounds.Items.Clear();
            var items = source.SelectedIndex == 0 ? Journal.Items : source.SelectedIndex == 1 ? Engine.Snowman.Items :
                Engine.Shared.Items.OrderByDescending(c => c.Time, StringComparer.Ordinal).Select(c => c.ToRound()).ToList();
            foreach (var r in items) rounds.Items.Add(r);
            rounds.SelectedItem = items.FirstOrDefault(r => old != null && r.Id == old.Id) ?? items.FirstOrDefault();
            if (rounds.Items.Count == 0) Load();
        }

        public override void Leave() { timer.Stop(); }

        void Load()
        {
            Stop();
            var r = Selected;
            result.Text = "";
            line.Maximum = r == null ? 0 : r.Steps.Count - 1;
            line.Value = r == null ? 0 : line.Maximum;
            line.IsEnabled = play.IsEnabled = r != null && r.Steps.Count > 1;
            review.IsEnabled = others.IsEnabled = r != null && r.Complete;
            share.IsEnabled = r != null && (r.Complete || r.Estimated);
            confirm.Visibility = source.SelectedIndex != 2 && r != null && !r.Complete && (r.Estimated || r.Last().Count(Field.IsCase) == 3) ? Visibility.Visible : Visibility.Collapsed;
            Draw();
        }

        void Play()
        {
            if (timer.IsEnabled) { Stop(); return; }
            if (line.Value >= line.Maximum) line.Value = 0;
            play.Content = "Стоп";
            timer.Start();
        }

        void Stop() { timer.Stop(); play.Content = "Проиграть"; }

        void Draw()
        {
            var r = Selected;
            var f = r == null ? null : r.Steps[Math.Min((int)line.Value, r.Steps.Count - 1)];
            var panel = Theme.Color("Panel");
            board.Set(i =>
            {
                int v = f == null ? 0 : f.Cells[i];
                bool move = f != null && i == f.Move;
                var look = new CellLook { Text = v == 0 ? "" : "✓", Case = Field.IsCase(v), Fill = panel, Ink = Theme.Color("Soft"), Size = 15 };
                if (look.Case) { look.Fill = Theme.Mix(panel, Theme.Color("Amber"), .24); look.Ink = Theme.Color("Amber"); }
                if (Field.HasBorder(v)) { look.Edge = Theme.Color("Amber"); look.EdgeWidth = 2; }
                if (move) { look.Fill = Theme.Color("Accent"); look.Ink = Theme.Color("OnAccent"); }
                else if (f != null && i == f.Advice) { look.Edge = Theme.Color("Accent"); look.EdgeWidth = 2; }
                return look;
            });
            if (f == null) { info.Text = "Здесь пока нет партий."; return; }
            int opened = f.Cells.Count(x => x != 0);
            info.Text = "Кадр " + ((int)line.Value + 1) + " из " + r.Steps.Count + "   ·   открыто " + opened + "   ·   " + opened * r.Price() + " уг.   ·   " + f.Plan +
                "\nХод " + (f.Move < 0 ? "неизвестен" : Field.Name(f.Move)) + "   ·   совет " + (f.Advice < 0 ? "—" : Field.Name(f.Advice));
        }

        void Confirm()
        {
            var r = Selected;
            if (r.Estimated)
            {
                if (Dialog.Ask(this, "Проверка итога", "Последним был ход " + Field.Name(r.Steps.Last().Move) + "? Всего " + r.Moves() + " ходов, " +
                    r.Moves() * r.Price() + " угольков. Карточка попадёт в статистику.", "Верно")) Finish(r);
                return;
            }
            var s = new Solver(r.Last(), Library.Current());
            var menu = new ContextMenu();
            foreach (int i in Enumerable.Range(0, Field.Cells).Where(i => r.Last()[i] == 0 && s.Hits[i] > 0))
            {
                int k = i;
                menu.Items.Add(Ui.Item("Последний кейс  " + Field.Name(k), () =>
                {
                    if (!Dialog.Ask(this, "Проверка итога", "Последний ход " + Field.Name(k) + ", итог " + (r.Moves() + 1) * r.Price() + " угольков, других ходов не было?", "Верно")) return;
                    var cells = (int[])r.Last().Clone();
                    cells[k] = Enumerable.Range(0, Field.Cells).Any(j => Field.IsCase(cells[j]) && (Field.Around[k] & 1 << j) != 0) ? 4 : 3;
                    var last = r.Steps.Last();
                    r.Steps.Add(new Frame { Seen = DateTime.MinValue, Cells = cells, Plan = last.Plan, SessionId = last.SessionId, Paid = r.Price(), Advice = -1, Move = k });
                    Finish(r);
                }));
            }
            Ui.Open(menu, confirm);
        }

        void Finish(Round r)
        {
            r.Complete = true;
            r.Estimated = false;
            (r.Mode == 1 ? Engine.Snowman : Journal).Store(r);
            Engine.Study();
            Enter();
            Load();
            if (Journal.Error != "") Dialog.Show(this, Journal.Error);
        }

        void Share()
        {
            var r = Selected;
            var card = source.SelectedIndex == 2 ? Engine.Shared.Items.First(c => c.Id == r.Id) : Card.From(r, Engine.Options.Player);
            if (card == null) throw new InvalidOperationException("В этой записи видны не все четыре кейса.");
            Clipboard.SetText(CardFile.Pack(new[] { card }));
            result.Text = "Код партии скопирован. Вставь его в сообщение другу: он добавит партию в разделе «Общая база».";
        }

        async System.Threading.Tasks.Task Review()
        {
            var r = Selected;
            var t = r.Rules ?? Library.All().FirstOrDefault(x => x.Title == r.Strategy());
            if (t == null) { result.Text = Stats.Follow(new[] { r }) + "\nДля сравнения нужна одна доступная тактика."; return; }
            result.Text = "Считаю все раскладки…";
            int[] h = null;
            int replay = 0;
            await System.Threading.Tasks.Task.Run(() =>
            {
                h = Simulation.Run(t, Field.LayoutCount, System.Threading.CancellationToken.None);
                replay = Simulation.Replay(r.Mask(), t) * r.Price();
            });
            if (Selected != r) return;
            result.Text = Stats.Medal(r.Moves()) + ": удачнее " + Stats.Luck(h, r.Moves()).ToString("P1") + " партий по тактике «" + t.Title + "».\n" +
                "Потрачено " + r.Moves() * r.Price() + " уг., та же тактика с первого хода на этом поле: " + replay + " уг.\n" + Stats.Follow(new[] { r }) +
                "\nМодель: 27 405 равновероятных полей. На итог влияют и раскладка, и решения.";
        }

        async System.Threading.Tasks.Task Others()
        {
            var r = Selected;
            if (Field.Bits((uint)r.Mask()) != Field.Cases) throw new InvalidOperationException("В этой записи видны не все четыре кейса.");
            result.Text = "Проигрываю поле каждой тактикой…";
            var plans = Library.All();
            var rows = await System.Threading.Tasks.Task.Run(() => plans.Select(t => new { t.Title, Moves = Simulation.Replay(r.Mask(), t) }).OrderBy(x => x.Moves).ToArray());
            if (Selected == r)
                result.Text = "Фактически " + r.Moves() + " ходов. На этом же поле:\n" + string.Join("\n", rows.Select(x => x.Moves + " ход.   " + x.Title)) +
                    "\nОдно поле не показывает, какая тактика лучше: для этого есть «Сравнение».";
        }
    }
}
