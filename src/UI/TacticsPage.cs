using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;

namespace SnowmanHelper
{
    /// <summary>Tactics editor. Everything is changed in a draft and reaches the library only with «Сохранить».</summary>
    sealed class TacticsPage : Page
    {
        readonly ListBox list = new ListBox();
        readonly TextBox title = new TextBox { MaxLength = 24 };
        readonly ComboBox stages = new ComboBox();
        readonly BoardView board = new BoardView(54, 44) { DragSwap = true };
        readonly TextBlock cover = Ui.Text("", 13, "Accent", true), report = Ui.Text("", 13, "Soft");
        readonly StackPanel rules = new StackPanel();
        readonly Button remove, simulate, back;
        readonly Stack<Tactic> undo = new Stack<Tactic>();
        Tactic draft, original;
        bool loading;
        CancellationTokenSource running;

        public TacticsPage(CenterWindow c) : base(c)
        {
            remove = Ui.Button("Удалить", Delete);
            back = Ui.Button("Отменить", Undo);
            simulate = Ui.Async("Проверить на всех полях", Simulate);
            title.TextChanged += (s, e) => { if (!loading) draft.Title = title.Text; };
            list.SelectionChanged += (s, e) =>
            {
                if (loading || list.SelectedItem == null) return;
                var next = (Tactic)list.SelectedItem;
                if (next == original) return;
                if (CanLeave()) Open(next.Copy(), next);
                else { loading = true; list.SelectedItem = original; loading = false; }
            };
            stages.SelectionChanged += (s, e) => { if (!loading) Draw(); };
            board.Click += (i, button) =>
            {
                bool add = button == MouseButton.Left, used = draft.Stages.Any(s => s.Contains(i));
                if (add ? used : !draft.Stages[stages.SelectedIndex].Contains(i)) return;
                Remember();
                if (add) draft.Stages[stages.SelectedIndex].Add(i);
                else draft.Stages[stages.SelectedIndex].Remove(i);
                Draw();
            };
            board.Swap += (a, b) => { if (draft.Stages.Any(s => s.Contains(a))) Map(i => i == a ? b : i == b ? a : i); };
            PreviewKeyDown += (s, e) =>
            {
                if (e.Key != Key.Z || Keyboard.Modifiers != ModifierKeys.Control || Keyboard.FocusedElement is TextBox) return;
                Undo();
                e.Handled = true;
            };

            var more = Ui.Button("Файл  ▾", () => { });
            more.Click += (s, e) =>
            {
                var menu = new ContextMenu();
                menu.Items.Add(Ui.Item("Скопировать код схемы", () => { Clipboard.SetText(Read().Pack()); report.Text = "Код SH2 скопирован. В нём есть название, автор и описание схемы."; }));
                menu.Items.Add(Ui.Item("Вставить код из буфера", () => Import(Tactic.Unpack(Clipboard.GetText().Trim()))));
                menu.Items.Add(Ui.Item("Открыть файл…", () =>
                {
                    var f = new Microsoft.Win32.OpenFileDialog { Filter = "Тактика (*.json)|*.json" };
                    if (f.ShowDialog() == true) Import(Storage.Read<Tactic>(f.FileName));
                }));
                menu.Items.Add(Ui.Item("Сохранить в файл…", () =>
                {
                    var t = Read();
                    var f = new Microsoft.Win32.SaveFileDialog { Filter = "Тактика (*.json)|*.json", FileName = "Snowman-tactic.json" };
                    if (f.ShowDialog() == true) Storage.Write(f.FileName, t);
                }));
                Ui.Open(menu, more);
            };

            var left = Ui.Rows("* auto auto", list,
                Ui.Columns("* 8 *", Ui.Button("Новая", () => { if (CanLeave()) Open(new Tactic { Title = Library.Unique("Моя тактика") }, null); }), null,
                    Ui.Button("Копия", () => { var d = Read(); d.Title = Library.Unique(d.Title); Open(d, null); })).Gap(0, 8),
                Ui.Columns("* 8 *", more, null, remove).Gap(0, 8));
            var middle = Ui.Stack(Ui.Labeled("Название", title), Ui.Columns("* 8 auto 8 auto", stages, null, Ui.Button("+ Этап", AddStage), null, Ui.Button("−", RemoveStage)).Gap(0, 10, 0, 10),
                board, cover.Gap(20, 10), Ui.Text("Левая кнопка добавляет ход, правая убирает. Ход можно перетащить на другую клетку.", 12, "Soft").Gap(20, 4, 0, 10),
                Ui.Wrap(back.Gap(0, 0, 8, 8), Ui.Button("Зеркало", () => Map(i => i / 6 * 6 + 5 - i % 6)).Gap(0, 0, 8, 8), Ui.Button("180°", () => Map(i => 29 - i)).Gap(0, 0, 8, 8),
                    Ui.Button("Очистить этап", () => { Remember(); draft.Stages[stages.SelectedIndex].Clear(); Draw(); })).Gap(20, 0));
            middle.Width = 364;
            var right = Ui.Rows("* auto", new ScrollViewer { Content = rules, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false },
                Ui.Stack(report.Gap(0, 10), simulate.Gap(0, 8), Ui.Button("Сравнить со всеми", () => Center.Page<ComparePage>("Сравнение").With(Read(), Changed()), null).Gap(0, 8),
                    Ui.Button("Сохранить и выбрать", Save, "Primary").Gap(0, 8)));
            Children.Add(Ui.Columns("196 20 364 20 *", left, null,
                new ScrollViewer { Content = middle, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, null, right));
            Reload();
        }

        public override void Leave() { running?.Cancel(); }

        public override bool CanLeave()
        {
            if (draft == null || !Changed()) return true;
            if (!Dialog.Ask(this, "Черновик не сохранён", "Изменения в «" + draft.Title + "» пропадут.", "Не сохранять")) return false;
            if (original != null) Open(original.Copy(), original);
            else Reload();
            return true;
        }

        bool Changed()
        {
            if (original == null) return true;
            return !Clean(draft).SameAs(original);
        }

        static Tactic Clean(Tactic source)
        {
            var d = source.Copy();
            d.Title = (d.Title ?? "").Trim();
            d.Stages.RemoveAll(s => s.Count == 0);
            if (d.Stages.Count == 0) d.Stages.Add(new List<int>());
            return d;
        }

        Tactic Read()
        {
            var d = Clean(draft);
            if (d.JumpCases > 0 && d.JumpStage > d.Stages.Count) throw new InvalidOperationException("Сначала создай этап, на который нужно перейти.");
            d.Validate();
            return d;
        }

        void Reload()
        {
            loading = true;
            list.Items.Clear();
            foreach (var t in Library.Sorted()) list.Items.Add(t);
            var current = list.Items.Cast<Tactic>().FirstOrDefault(t => t.Title == Library.Active) ?? (Tactic)list.Items[0];
            list.SelectedItem = current;
            loading = false;
            Open(current.Copy(), current);
        }

        void Open(Tactic d, Tactic source)
        {
            loading = true;
            undo.Clear();
            draft = d;
            original = source;
            title.Text = d.Title;
            if (source == null) list.SelectedIndex = -1;
            else list.SelectedItem = source;
            remove.IsEnabled = source != null && !Library.IsBuiltIn(source.Title);
            report.Text = source == null ? "Новый черновик." : Library.Tip(source);
            loading = false;
            FillStages(0);
            FillRules();
        }

        void Import(Tactic t)
        {
            t.Validate();
            if (!CanLeave()) return;
            if (Library.All().Any(x => Library.Same(x.Title, t.Title))) t.Title = Library.Unique(t.Title);
            Open(t, null);
        }

        // ---- Draft ----

        void Remember() { undo.Push(draft.Copy()); back.IsEnabled = true; }

        void Undo()
        {
            if (undo.Count == 0) return;
            int p = stages.SelectedIndex;
            string name = draft.Title;
            draft = undo.Pop();
            draft.Title = name;
            FillStages(Math.Min(p, draft.Stages.Count - 1));
            FillRules();
        }

        void Map(Func<int, int> map) { Remember(); draft.Transform(map); Draw(); }

        void AddStage()
        {
            if (draft.Stages.Count == 30 || draft.Stages.Last().Count == 0) return;
            Remember();
            draft.Stages.Add(new List<int>());
            FillStages(draft.Stages.Count - 1);
        }

        void RemoveStage()
        {
            int p = stages.SelectedIndex;
            Remember();
            draft.Stages.RemoveAt(p);
            if (draft.Stages.Count == 0) draft.Stages.Add(new List<int>());
            FillStages(Math.Max(0, p - 1));
        }

        void FillStages(int selected)
        {
            loading = true;
            stages.Items.Clear();
            for (int i = 1; i <= draft.Stages.Count; i++) stages.Items.Add("Этап " + i);
            stages.SelectedIndex = selected;
            loading = false;
            Draw();
        }

        void Draw()
        {
            int covered = 0, overlap = 0;
            var order = draft.Stages.SelectMany(s => s).ToList();
            foreach (int i in order)
            {
                int zone = Field.Around[i] | 1 << i;
                overlap |= covered & zone;
                covered |= zone;
            }
            var stage = draft.Stages[stages.SelectedIndex];
            var panel = Theme.Color("Panel");
            board.Set(i =>
            {
                int k = order.IndexOf(i);
                if (k >= 0) return new CellLook { Text = (k + 1).ToString(), Fill = Theme.Color(stage.Contains(i) ? "Accent" : "Amber"), Ink = Theme.Color("OnAccent"), Size = 16 };
                return new CellLook { Text = (overlap & 1 << i) != 0 ? "×" : "", Fill = (covered & 1 << i) != 0 ? Theme.Color("Raised") : panel, Ink = Theme.Color("Soft") };
            });
            cover.Text = order.Count == 0 ? "Без своей схемы: ходы выбирает алгоритм" :
                "Охват " + Field.Bits((uint)covered) + " из 30   ·   пересечений " + Field.Bits((uint)overlap);
            back.IsEnabled = undo.Count > 0;
        }

        void FillRules()
        {
            rules.Children.Clear();
            Action<Action> set = change => { Remember(); change(); };
            Action<string, bool, Action<bool>> flag = (name, value, change) => rules.Children.Add(Ui.Switch(name, value, v => set(() => change(v))));
            Action<string, int, int, Action<int>> number = (name, max, value, change) =>
            {
                var box = new NumberBox(0, max, value);
                box.Changed += v => set(() => change(v));
                System.Windows.Automation.AutomationProperties.SetName(box, name);
                var label = Ui.Text(name, 13);
                label.VerticalAlignment = VerticalAlignment.Center;
                rules.Children.Add(Ui.Columns("* 10 84", label, null, box).Gap(0, 4, 8, 4));
            };
            Action<string, string, int, Action<string>> text = (name, value, max, change) =>
            {
                var box = new TextBox { Text = value ?? "", MaxLength = max };
                box.TextChanged += (s, e) => change(box.Text);
                rules.Children.Add(Ui.Labeled(name, box).Gap(0, 8, 8));
            };

            rules.Children.Add(Ui.Title("Правила хода"));
            flag("Сразу искать кейс по оранжевой рамке", draft.Immediate, v => draft.Immediate = v);
            flag("Сначала брать гарантированные кейсы", draft.Sure, v => draft.Sure = v);
            flag("Пропускать ходы без новой информации", draft.Skip, v => draft.Skip = v);
            flag("После этапов выбирать по вероятности", draft.Probability, v => draft.Probability = v);
            rules.Children.Add(Ui.Labeled("Алгоритм после этапов", Ui.Pick(Tactic.Policies, draft.Policy, i => set(() => draft.Policy = i))).Gap(0, 10, 8, 8));
            flag("Просчитывать концовку до конца", draft.Deep, v => draft.Deep = v);
            rules.Children.Add(Ui.Title("Условия").Gap(0, 14, 0, 4));
            number("Брать ход с шансом от, %  (0 — выкл.)", 100, draft.Threshold, v => draft.Threshold = v);
            number("Перейти после кейсов  (0 — выкл.)", 3, draft.JumpCases, v => draft.JumpCases = v);
            number("К этапу  (0 — сразу к алгоритму)", 30, draft.JumpStage, v => draft.JumpStage = v);
            number("Вес информации, %  (0 — обычный)", 150, draft.Weight, v => draft.Weight = v);
            rules.Children.Add(Ui.Title("Описание").Gap(0, 14, 0, 0));
            flag("В избранное", draft.Favorite, v => draft.Favorite = v);
            text("Папка", draft.Folder, 25, v => draft.Folder = v);
            text("Автор", draft.Author, 32, v => draft.Author = v);
            text("Заметка", draft.Notes, 240, v => draft.Notes = v);
        }

        // ---- Library ----

        void Save()
        {
            var d = Read();
            bool builtIn = original != null && Library.IsBuiltIn(original.Title);
            if (builtIn && Library.Same(d.Title, original.Title))
            {
                if (d.SameAs(original)) { Engine.Select(original); report.Text = "Выбрана тактика «" + d.Title + "»."; return; }
                d.Title = Library.Unique(d.Title);
            }
            if (Library.All().Any(t => !(original != null && t.Title == original.Title) && Library.Same(t.Title, d.Title)) ||
                Library.IsBuiltIn(d.Title)) throw new InvalidOperationException("Такое название уже есть. Выбери другое.");
            var before = Library.Custom.ToList();
            string active = Library.Active;
            int at = original == null || builtIn ? -1 : Library.Custom.FindIndex(t => t.Title == original.Title);
            if (at < 0) Library.Custom.Add(d);
            else Library.Custom[at] = d;
            Library.Active = d.Title;
            try { Library.Save(); }
            catch { Library.Custom = before; Library.Active = active; throw; }
            Engine.ReloadTactic();
            Reload();
            report.Text = "Сохранено и выбрано: «" + d.Title + "».";
        }

        void Delete()
        {
            if (!Dialog.Ask(this, "Удалить тактику", "Удалить «" + original.Title + "»? Вернуть её можно будет только из резервной копии.", "Удалить")) return;
            var before = Library.Custom.ToList();
            string active = Library.Active;
            Library.Custom.RemoveAll(t => t.Title == original.Title);
            if (Library.Active == original.Title) Library.Active = Library.Recommended;
            try { Library.Save(); }
            catch { Library.Custom = before; Library.Active = active; throw; }
            Engine.ReloadTactic();
            Reload();
        }

        async Task Simulate()
        {
            if (running != null) { running.Cancel(); return; }
            var d = Read();
            var first = new int[31];
            using (running = new CancellationTokenSource())
            {
                var token = running.Token;
                simulate.Content = "Остановить";
                report.Text = "Считаю 27 405 раскладок…";
                try
                {
                    var h = await Task.Run(() => Simulation.Run(d, Field.LayoutCount, token, first), token);
                    double mean = Simulation.Mean(h);
                    report.Text = "В среднем " + (mean * 10).ToString("F2") + " уг. в Турбовике, " + mean.ToString("F2") + " в Снеговике.";
                    new ForecastWindow(d.Title, h, first, 10, Center).Show();
                }
                catch (OperationCanceledException) { report.Text = "Остановлено."; }
                finally { running = null; simulate.Content = "Проверить на всех полях"; }
            }
        }
    }

    /// <summary>Ranks the whole library, a draft and generated schemes on the same layouts.</summary>
    sealed class ComparePage : Page
    {
        readonly StackPanel rows = new StackPanel();
        readonly TextBlock state = Ui.Text("", 13, "Soft"), about = Ui.Text("Выбери строку, чтобы увидеть ходы и разброс.", 13);
        readonly ChartView chart = new ChartView { Height = 170 };
        readonly ComboBox extra;
        readonly Button run, save;
        static readonly int[] Counts = { 0, 8, 24, 48, 96 };
        Tactic draft;
        Standing chosen;
        CancellationTokenSource stop;

        public ComparePage(CenterWindow c) : base(c)
        {
            extra = Ui.Pick(new[] { "Только мои и встроенные", "+ 8 новых схем", "+ 24 новые схемы", "+ 48 новых схем", "+ 96 новых схем" }, 0);
            extra.Width = 220;
            run = Ui.Async("Сравнить", Run, "Primary");
            save = Ui.Button("Сохранить в мои тактики", Store);
            save.Visibility = Visibility.Collapsed;
            state.VerticalAlignment = VerticalAlignment.Center;
            var side = Ui.Stack(Ui.Card(Ui.Stack(about, chart.Gap(0, 12), save.Gap(0, 12))));
            Children.Add(Ui.Rows("auto auto *",
                Ui.Text("Каждая тактика играет все 27 405 раскладок с первого хода. Чем меньше средний расход, тем лучше.", 13, "Soft"),
                Ui.Columns("auto 8 auto 14 *", extra, null, run, null, state).Gap(0, 12, 0, 14),
                Ui.Columns("3* 16 2*", new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false }, null, side)));
        }

        /// <summary>Opens the page with the unsaved draft of the editor.</summary>
        public void With(Tactic t, bool changed)
        {
            draft = null;
            if (changed)
            {
                draft = t.Copy();
                draft.Title = "Черновик " + t.Title;
            }
            // The editor keeps its draft, so its leave question is not needed here.
            Center.Show(this, "Сравнение");
            if (stop == null) run.RaiseEvent(new RoutedEventArgs(System.Windows.Controls.Primitives.ButtonBase.ClickEvent));
        }

        public override void Leave() { stop?.Cancel(); }

        async Task Run()
        {
            if (stop != null) { stop.Cancel(); return; }
            var plans = Library.All();
            if (draft != null) plans.Add(draft);
            int more = Counts[extra.SelectedIndex], total = plans.Count + more;
            using (stop = new CancellationTokenSource())
            {
                var token = stop.Token;
                run.Content = "Остановить";
                extra.IsEnabled = false;
                state.Text = "Проверено 0 из " + total;
                IProgress<int> progress = new Progress<int>(i => { if (stop != null && !token.IsCancellationRequested) state.Text = "Проверено " + i + " из " + total; });
                try
                {
                    var table = await Task.Run(() => Standing.Search(plans, more, token, progress.Report), token);
                    Fill(table);
                    state.Text = "Готово, тактик: " + total;
                }
                catch (OperationCanceledException) { state.Text = "Остановлено"; }
                finally { stop = null; extra.IsEnabled = true; run.Content = "Сравнить"; }
            }
        }

        void Fill(List<Standing> table)
        {
            rows.Children.Clear();
            double best = table.First().Turbo, worst = Math.Max(best + 1, table.Last().Turbo);
            foreach (var row in table)
            {
                var item = row;
                var bar = new Border { Height = 5, CornerRadius = new CornerRadius(2.5), HorizontalAlignment = HorizontalAlignment.Left, Width = 60 + 180 * (row.Turbo - best) / (worst - best) }
                    .Themed(Border.BackgroundProperty, row.Rank == 1 ? "Accent" : "Line");
                var b = Ui.Button("", () => Choose(item));
                b.Height = 50;
                b.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                b.SetResourceReference(BackgroundProperty, "Panel");
                b.Content = Ui.Columns("34 * auto", Ui.Text(row.Rank.ToString(), 14, row.Rank == 1 ? "Accent" : "Soft", true),
                    Ui.Stack(Ui.Text(row.Name, 13, "Ink", true), bar.Gap(0, 5)), Ui.Text(row.Turbo.ToString("F2") + " уг.", 14, "Ink", true));
                rows.Children.Add(b.Gap(0, 0, 10, 6));
            }
            Choose(table.First());
        }

        void Choose(Standing s)
        {
            chosen = s;
            var t = s.Plan;
            string moves = string.Join(" → ", t.Stages.SelectMany(x => x).Select(Field.Name));
            about.Text = t.Title + "\n\nВ среднем " + s.Turbo.ToString("F2") + " уг., от " + s.Min + " до " + s.Max + " ходов.\nПервый кейс на ходу " +
                Simulation.Mean(s.First).ToString("F2") + ".\n" + (t.Probability ? "По вероятности" : Tactic.Policies[t.Policy]) + ".\n" + (moves == "" ? "Без своей схемы." : "Схема: " + moves);
            chart.Histogram(s.Hist);
            save.Visibility = t != draft && !Library.All().Any(x => x.Title == t.Title) ? Visibility.Visible : Visibility.Collapsed;
        }

        void Store()
        {
            var t = chosen.Plan.Copy();
            t.Validate();
            Library.Custom.Add(t);
            try { Library.Save(); }
            catch { Library.Custom.Remove(t); throw; }
            save.Visibility = Visibility.Collapsed;
            state.Text = "«" + t.Title + "» теперь в твоих тактиках";
            Center.Forget("Тактики");
        }
    }
}
