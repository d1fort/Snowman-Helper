using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace SnowmanHelper
{
    sealed class AnalyticsPage : Page
    {
        readonly ComboBox days;
        readonly TextBlock summary = Ui.Text("", 14), report = Ui.Text("", 13);
        readonly BoardView heat = new BoardView(52, 42);
        readonly ChartView series = new ChartView { Height = 228 };
        readonly Button own;
        Round[] sample = new Round[0];
        CancellationTokenSource stop;

        public AnalyticsPage(CenterWindow c) : base(c)
        {
            days = Ui.Pick(new[] { "Всё время", "Сегодня", "7 дней", "30 дней" }, 0, i => Enter());
            days.Width = 140;
            own = Ui.Async("Тактики на моих полях", Own);
            heat.Tip = i => sample.Length == 0 ? null : Field.Name(i) + ": кейс в " + Hits(i) + " из " + sample.Length + " карточек. Ожидаемая частота 13,3%.";
            var tools = Ui.Wrap(days.Gap(0, 0, 8, 8), Ui.Button("Рекорды", () => Text(Stats.Records(sample))).Gap(0, 0, 8, 8),
                Ui.Button("Закономерности", () => Text(Stats.Patterns(sample))).Gap(0, 0, 8, 8), own.Gap(0, 0, 8, 8),
                Ui.Button("CSV", Export).Gap(0, 0, 8, 8), Ui.Button("Новый журнал", Archive).Gap(0, 0, 8, 8));
            var charts = Ui.Columns("auto 14 *",
                Ui.Card(Ui.Stack(Ui.Title("Где были кейсы"), heat)), null,
                Ui.Card(Ui.Stack(Ui.Title("Ходы в последних 30 картах"), series, Ui.Text("Линия — среднее с начала графика", 12, "Soft").Gap(0, 8))));
            Children.Add(new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false,
                Content = Ui.Stack(tools, summary.Gap(0, 4, 0, 14), charts.Gap(0, 0, 10), Ui.Card(report).Gap(0, 14, 10))
            });
        }

        int Hits(int i) { return sample.Count(r => Field.IsCase(r.Last()[i])); }
        void Text(string s) { stop?.Cancel(); report.Text = s; }
        public override void Leave() { stop?.Cancel(); }

        public override void Enter()
        {
            int span = new[] { 0, 1, 7, 30 }[days.SelectedIndex];
            sample = Engine.Chronicle().Where(r => span == 0 || r.Time.Date >= DateTime.Today.AddDays(1 - span)).ToArray();
            summary.Text = Stats.Describe(sample);
            heat.Set(i =>
            {
                double p = sample.Length == 0 ? 0 : Hits(i) / (double)sample.Length;
                return new CellLook { Text = sample.Length == 0 ? "" : p.ToString("P0"), Ink = Theme.Color("Ink"), Fill = Theme.Mix(Theme.Color("Bg"), Theme.Color("Accent"), Math.Min(.6, p * 2)) };
            });
            series.Series(sample.Skip(Math.Max(0, sample.Length - 30)).Select(r => r.Moves()).ToArray());
            Text(Stats.Records(sample));
        }

        async Task Own()
        {
            if (stop != null) { stop.Cancel(); return; }
            if (sample.Length == 0) throw new InvalidOperationException("За этот период нет закрытых карточек.");
            var masks = sample.Select(r => r.Mask()).Where(m => Field.Bits((uint)m) == Field.Cases).ToArray();
            double fact = sample.Average(r => 10 * r.Moves());
            var plans = Library.All();
            var data = new List<Tuple<string, double>>();
            using (stop = new CancellationTokenSource())
            {
                var token = stop.Token;
                own.Content = "Остановить";
                try
                {
                    foreach (var t in plans)
                    {
                        report.Text = "Проверяю «" + t.Title + "»   " + (data.Count + 1) + " из " + plans.Count;
                        double mean = await Task.Run(() =>
                        {
                            var known = new Dictionary<int, int>();
                            return masks.Average(m =>
                            {
                                token.ThrowIfCancellationRequested();
                                int moves;
                                if (!known.TryGetValue(m, out moves)) known[m] = moves = Simulation.Replay(m, t);
                                return 10.0 * moves;
                            });
                        }, token);
                        token.ThrowIfCancellationRequested();
                        data.Add(Tuple.Create(t.Title, mean));
                    }
                    report.Text = "Сколько угольков за карту потратила бы каждая тактика на твоих полях. Фактически вышло " + fact.ToString("F1") + ".\n\n" +
                        string.Join("\n", data.OrderBy(x => x.Item2).Select(x => x.Item2.ToString("F1") + "   " + x.Item1)) +
                        "\n\nНа других полях лидер может измениться. Полное сравнение есть в разделе «Сравнение».";
                }
                catch (OperationCanceledException) { if (report.Text.StartsWith("Проверяю")) report.Text = "Остановлено"; }
                finally { stop = null; own.Content = "Тактики на моих полях"; }
            }
        }

        void Export()
        {
            if (sample.Length == 0) throw new InvalidOperationException("Пока нет результатов.");
            var f = new Microsoft.Win32.SaveFileDialog { FileName = "Turbo-" + DateTime.Today.ToString("yyyy-MM-dd") + ".csv", Filter = "CSV|*.csv" };
            if (f.ShowDialog() == true) Stats.ExportCsv(f.FileName, sample);
        }

        void Archive()
        {
            if (Journal.Items.Count == 0 || !Dialog.Ask(this, "Новый журнал",
                "Все записи и сессии Турбовика уйдут в архив на этом компьютере, статистика начнётся с нуля.", "Начать новый")) return;
            Journal.Archive();
            Enter();
        }
    }

    sealed class CoalPage : Page
    {
        readonly TextBlock answer = Ui.Text("Укажи запас и цель. Считаются только полностью закрытые карточки.", 15);
        readonly ComboBox tactic = new ComboBox();

        public CoalPage(CenterWindow c) : base(c)
        {
            var mode = Ui.Pick(new[] { "Турбовик, 10 уг. за ход", "Снеговик, 1 уг. за ход" }, 0);
            var budget = new NumberBox(0, 1000000, Engine.Coins ?? 10000, 100);
            var target = new NumberBox(1, 300, 50);
            var pace = new NumberBox(1, 120, 3);
            var go = Ui.Async("Рассчитать", async () =>
            {
                var t = (Tactic)tactic.SelectedItem;
                int price = mode.SelectedIndex == 0 ? 10 : 1, coins = budget.Read(), goal = target.Read(), sec = pace.Read();
                answer.Text = "Считаю 27 405 раскладок…";
                var a = await Task.Run(() => Coal.Estimate(Simulation.Run(t, Field.LayoutCount, CancellationToken.None), coins, price, goal));
                answer.Text = string.Format("На {0:N0} угольков выйдет в среднем {1:F1} карточки, это {2:F0} кейсов.\nОдна карточка стоит {3:F2} уг.\n\n" +
                    "Цель {4} карточек: шанс {5:P1}. В среднем нужно {6:N0} уг., для шанса 90% — {7:N0} уг.\nПо времени около {8:F0} мин. без пауз.",
                    coins, a[0], 4 * a[0], a[1], goal, a[3], a[2], a[4], a[2] * sec / price / 60);
            }, "Primary");
            Children.Add(Ui.Stack(
                Ui.Columns("* 12 *", Ui.Labeled("Режим", mode), null, Ui.Labeled("Тактика", tactic)),
                Ui.Columns("* 12 * 12 *", Ui.Labeled("Угольков в запасе", budget), null, Ui.Labeled("Цель, карточек", target), null, Ui.Labeled("Секунд на ход", pace)).Gap(0, 14, 0, 16),
                go, Ui.Card(answer, 18).Gap(0, 16, 0, 14),
                Ui.Text("Модель: все раскладки равновероятны и не зависят друг от друга, ходы делаются по подсказкам.", 12, "Soft")));
            ((StackPanel)Children[0]).MaxWidth = 700;
            ((StackPanel)Children[0]).HorizontalAlignment = HorizontalAlignment.Left;
            go.HorizontalAlignment = HorizontalAlignment.Left;
        }

        public override void Enter()
        {
            string old = tactic.SelectedItem == null ? Library.Active : ((Tactic)tactic.SelectedItem).Title;
            tactic.Items.Clear();
            foreach (var t in Library.Sorted()) tactic.Items.Add(t);
            tactic.SelectedIndex = Math.Max(0, Library.Sorted().FindIndex(t => t.Title == old));
        }
    }

    sealed class SessionsPage : Page
    {
        readonly StackPanel top = new StackPanel();
        readonly ListBox list = new ListBox();
        readonly TextBlock details = Ui.Text("", 13, "Soft");

        public SessionsPage(CenterWindow c) : base(c)
        {
            list.SelectionChanged += (s, e) =>
            {
                var x = list.SelectedItem as RunInfo;
                details.Text = x == null ? "" : "Карточек " + x.Cards + " из " + x.Goal + "   ·   потрачено " + x.Spent + " уг.   ·   в среднем " +
                    (x.Cards == 0 ? "—" : (x.ClosedCost / (double)x.Cards).ToString("F1")) + " уг. за карту" +
                    "\nБаланс в начале " + (x.Initial.HasValue ? x.Initial.Value.ToString("N0") : "неизвестен") + "   ·   лимит " + (x.Limit == 0 ? "не задан" : x.Limit.ToString("N0")) +
                    (x.LimitReached() ? ", достигнут" : "") + (x.Pending > 0 ? "   ·   ждут проверки " + x.Pending : "");
            };
            Children.Add(Ui.Rows("auto * auto", top, list, details.Gap(4, 12)));
        }

        public override void Enter()
        {
            var runs = Journal.Runs;
            foreach (var x in runs.List) x.Count(Journal);
            var r = runs.Current;
            var goal = new NumberBox(1, 300, r == null ? 10 : r.Goal);
            var limit = new NumberBox(0, 1000000, r == null ? Engine.Coins ?? 0 : r.Limit, 100);
            Action<Action> save = change => { change(); runs.Save(r); Enter(); Engine.Refresh(); };
            var odds = Ui.Text("", 13, "Soft");
            var buttons = new WrapPanel();
            if (r == null)
                buttons.Children.Add(Ui.Button("Начать сессию", () =>
                {
                    r = new RunInfo { Goal = goal.Read(), Limit = limit.Read(), Initial = Engine.Coins };
                    save(() => { });
                }, "Primary").Gap(0, 0, 8));
            else
            {
                buttons.Children.Add(Ui.Button("Применить", () => save(() => { r.Goal = goal.Read(); r.Limit = limit.Read(); }), "Primary").Gap(0, 0, 8));
                buttons.Children.Add(Ui.Button(r.Paused ? "Продолжить" : "Пауза", () => save(() => r.Paused = !r.Paused)).Gap(0, 0, 8));
                buttons.Children.Add(Ui.Button("Завершить", () => save(() => r.Ended = true)).Gap(0, 0, 8));
            }
            buttons.Children.Add(Ui.Async("Шанс успеть", async () =>
            {
                int target = Math.Max(0, goal.Read() - (r == null ? 0 : r.Cards));
                int cap = limit.Read() == 0 ? Engine.Coins ?? 0 : Math.Max(0, limit.Read() - (r == null ? 0 : r.Spent));
                if (Engine.Coins.HasValue) cap = Math.Min(cap, Engine.Coins.Value);
                if (target == 0) { odds.Text = "Цель уже достигнута."; return; }
                if (cap == 0) { odds.Text = "Баланс не виден, а лимит не задан. Открой Турбовик или укажи лимит."; return; }
                var t = Library.Current();
                odds.Text = "Считаю по тактике «" + t.Title + "»…";
                var a = await Task.Run(() => Coal.Estimate(Simulation.Run(t, Field.LayoutCount, CancellationToken.None), cap, 10, target));
                odds.Text = "На " + cap.ToString("N0") + " уг. выйдет около " + a[0].ToString("F1") + " новых карт. Шанс закрыть ещё " + target + ": " + a[3].ToString("P1") + ".";
            }));
            top.Children.Clear();
            top.Children.Add(Ui.Card(Ui.Stack(
                Ui.Title(r == null ? "Новая сессия" : r.Paused ? "Сессия на паузе" : "Сессия идёт"),
                Ui.Columns("160 12 200 *", Ui.Labeled("Цель, карточек", goal), null, Ui.Labeled("Лимит угольков (0 — без лимита)", limit)),
                buttons.Gap(0, 14), odds.Gap(0, 10),
                Ui.Text("Лимит только предупреждает, помощник ничего не нажимает за тебя." + (r == null ? " Начинай сессию перед новой карточкой." : ""), 12, "Soft").Gap(0, 6))).Gap(0, 0, 0, 14));
            var old = list.SelectedItem;
            list.Items.Clear();
            foreach (var x in runs.List) list.Items.Add(x);
            list.SelectedItem = old != null && runs.List.Contains(old) ? old : runs.List.FirstOrDefault();
            list.Visibility = runs.List.Count == 0 ? Visibility.Hidden : Visibility.Visible;
        }
    }

    sealed class SettingsPage : Page
    {
        readonly ListBox copies = new ListBox { Height = 130 };
        readonly TextBlock taken = Ui.Text("", 12, "Amber");
        readonly ComboBox[] keys = new ComboBox[6];

        public SettingsPage(CenterWindow c) : base(c)
        {
            var o = Engine.Options;
            Func<Action<int>, Action<int>> apply = set => v => { set(v); Apply(); };
            Func<string, bool, Action<bool>, CheckBox> flag = (name, value, set) => Ui.Switch(name, value, v => { set(v); Apply(); });

            var scale = new NumberBox(75, 150, o.Scale, 5);
            scale.Changed += apply(v => o.Scale = v);
            var opacity = new NumberBox(30, 100, o.Opacity, 5);
            opacity.Changed += apply(v => o.Opacity = v);
            var window = Ui.Card(Ui.Stack(Ui.Title("Окно"),
                Ui.Labeled("Размер", Ui.Pick(new[] { "Обычный", "Компактный", "Минимальный" }, o.View, apply(v => o.View = v))),
                Ui.Labeled("Тема", Ui.Pick(Theme.Names, o.Theme, apply(v => o.Theme = v))).Gap(0, 10),
                Ui.Columns("* 8 *", Ui.Button("Свой акцент", Accent), null, Ui.Button("Как в теме", () => { o.Accent = 0; Apply(); })).Gap(0, 10),
                Ui.Columns("* 8 *", Ui.Labeled("Масштаб, %", scale), null, Ui.Labeled("Видимость, %", opacity)).Gap(0, 10, 0, 6),
                flag("Поверх других окон", o.Top, v => o.Top = v),
                flag("Сворачивать в трей", o.Tray, v => o.Tray = v),
                flag("Анимация подсказки", o.Smooth, v => o.Smooth = v),
                flag("Снегопад после закрытой карточки", o.Snow, v => o.Snow = v)));

            var monitors = new[] { "Все мониторы" }.Concat(Engine.Screens().Select((s, i) => "Монитор " + (i + 1) + "  ·  " + s.Bounds.Width + " × " + s.Bounds.Height)).ToArray();
            var field = Ui.Card(Ui.Stack(Ui.Title("Поле и подсказки"),
                Ui.Labeled("Где искать игру", Ui.Pick(monitors, o.Monitor, v => { o.Monitor = v; Engine.ResetArea(); })),
                Ui.Labeled("Распознавание", Ui.Pick(new[] { "Строгое", "Обычное", "Мягкое" }, o.Sensitivity, v => { o.Sensitivity = v; Apply(); Engine.Rescan(); })).Gap(0, 10, 0, 6),
                flag("Карта вероятностей", o.Heat, v => o.Heat = v),
                flag("Топ-3 списком, а не на клетках", o.PanelHints, v => { o.PanelHints = v; if (v) o.Expanded = true; }),
                flag("Запоминать выделенную область", o.Remember, v => o.Remember = v),
                flag("Пауза, когда STALZONE не на переднем плане", o.AutoPause, v => o.AutoPause = v),
                flag("Подсветка лучшей клетки поверх игры", o.Overlay, v => { o.Overlay = v; Engine.Rescan(); }),
                Ui.Text("Подсветка — обычное прозрачное окно, как у оверлеев: игру она не меняет и клики пропускает. Разрешены ли такие окна правилами STALZONE, проверь сам, поэтому по умолчанию она выключена.", 12, "Soft").Gap(46, 2),
                Ui.Button("Мастер настройки", () => Center.OpenWizard()).Gap(0, 14)));

            var hot = Ui.Stack(Ui.Title("Клавиши"));
            string[] actions = { "Скрыть / вернуть", "Размер окна", "Пауза", "Найти поле", "Следующая тактика", "Мой центр" };
            for (int i = 0; i < actions.Length; i++)
            {
                int k = i;
                keys[k] = Ui.Pick(new[] { "Выкл." }.Concat(Enumerable.Range(1, 12).Select(v => "F" + v)), o.Keys[k], v =>
                {
                    int old = Array.IndexOf(o.Keys, v);
                    o.Keys[k] = v;
                    if (v != 0 && old >= 0 && old != k) keys[old].SelectedIndex = 0;
                    Apply();
                });
                System.Windows.Automation.AutomationProperties.SetName(keys[k], actions[k]);
                var label = Ui.Text(actions[k]);
                label.VerticalAlignment = VerticalAlignment.Center;
                hot.Children.Add(Ui.Columns("* 84", label, keys[k]).Gap(0, 0, 0, 6));
            }
            hot.Children.Add(taken);
            hot.Children.Add(Ui.Title("Звуки").Gap(0, 12, 0, 2));
            string[] sounds = { "Кейс гарантирован", "Карточка закрыта", "Новый рекорд", "Поле потеряно", "Рамки не сходятся" };
            for (int i = 0; i < sounds.Length; i++) { int k = i; hot.Children.Add(flag(sounds[k], o.Sounds[k], v => o.Sounds[k] = v)); }

            var backup = Ui.Card(Ui.Stack(Ui.Title("Резервные копии"),
                Ui.Text(Center.BackupError != "" ? Center.BackupError : "Тактики, настройки, журнал и сессии. Копия создаётся сама раз в день.", 13, Center.BackupError != "" ? "Danger" : "Soft").Gap(0, 0, 0, 10),
                copies, Ui.Wrap(Ui.Button("Создать копию", () => { Engine.SaveOptions(); Center.Backups.Create("Вручную"); Enter(); }).Gap(0, 0, 8),
                    Ui.Button("Открыть папку", () =>
                    {
                        System.IO.Directory.CreateDirectory(Center.Backups.Folder);
                        System.Diagnostics.Process.Start("explorer.exe", "\"" + Center.Backups.Folder + "\"");
                    }).Gap(0, 0, 8), Ui.Button("Восстановить", Restore)).Gap(0, 10)));

            Children.Add(new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false,
                Content = Ui.Stack(Ui.Columns("* 12 * 12 *", window, null, field, null, Ui.Card(hot)).Gap(0, 0, 10), backup.Gap(0, 12, 10))
            });
        }

        public override void Enter()
        {
            copies.Items.Clear();
            foreach (var name in Center.Backups.All()) copies.Items.Add(name);
            if (copies.Items.Count > 0) copies.SelectedIndex = 0;
            Taken();
        }

        void Taken() { string t = Center.Hud.TakenKeys(); taken.Text = t == "" ? "" : "Заняты другой программой: " + t; }

        void Apply()
        {
            Theme.Apply(Engine.Options);
            Center.Hud.ApplyOptions();
            Engine.SaveOptions();
            Taken();
        }

        void Accent()
        {
            using (var d = new System.Windows.Forms.ColorDialog { FullOpen = true })
            {
                if (d.ShowDialog() != System.Windows.Forms.DialogResult.OK) return;
                if (d.Color.GetBrightness() < .45f) throw new InvalidOperationException("На тёмном фоне этот цвет не видно. Выбери светлее.");
                Engine.Options.Accent = d.Color.ToArgb();
                Apply();
            }
        }

        void Restore()
        {
            var name = copies.SelectedItem as string;
            if (name == null || !Dialog.Ask(this, "Восстановить копию", "Заменить текущие данные копией «" + name +
                "»? Нынешние файлы сохранятся отдельно, помощник перезапустится.", "Восстановить")) return;
            Engine.Stop();
            try { Center.Backups.Restore(name); }
            catch { Engine.Start(); throw; }
            Center.Restart();
        }
    }
}
