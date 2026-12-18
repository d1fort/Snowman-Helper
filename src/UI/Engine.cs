using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Forms;
using System.Windows.Threading;

namespace SnowmanHelper
{
    public enum Sound { Sure, Final, Record, Lost, Mismatch }

    /// <summary>
    /// Watches the screen and keeps the state of the current card. It only looks at pixels:
    /// it never reads the game's memory and never sends input to it. Windows subscribe to <see cref="Changed"/>.
    /// </summary>
    public sealed class Engine : IDisposable
    {
        const int SearchDelay = 750, TrackDelay = 165;

        readonly DispatcherTimer timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(320) };
        readonly int self = Process.GetCurrentProcess().Id;

        // Used only by the single background scan.
        readonly FieldFinder finder = new FieldFinder();
        readonly Shot shot = new Shot(), badge = new Shot();

        bool busy, sleeping, disposed;
        int generation, stable, pendingMode;
        int[] pending, raw, undo;
        readonly int[] corrections = Enumerable.Repeat(-1, Field.Cells).ToArray();
        Rectangle region;
        int? lastCoins;
        DateTime nextCoins;
        int[] shownBoard;
        int shownMove = -1;
        string lastFeedback = "";
        Round rated;
        CancellationTokenSource prediction;

        public readonly Options Options;
        public readonly Library Library;
        public readonly Journal Journal, Snowman;
        public readonly SharedCards Shared;
        /// <summary>Null until the first analysis is ready.</summary>
        public Insight Insight { get; private set; }
        CancellationTokenSource study;

        public Tactic Active { get; private set; }
        /// <summary>Last confirmed field. It stays visible while the next frame is being verified.</summary>
        public int[] Board { get; private set; }
        /// <summary>Null while there is no reliable advice.</summary>
        public Solver Result { get; private set; }
        public int Mode { get; private set; }
        public int? Coins { get; private set; }
        public string Status { get; private set; } = "Ищу поле";
        public string Finish { get; private set; } = "";
        public string Medal { get; private set; } = "";
        public bool Paused { get; private set; }
        public Rectangle Manual { get; private set; }
        public Rectangle Region { get { return region; } }
        public IList<int> Picks { get; private set; } = new int[0];
        public int[] Forecast { get; private set; }
        public int Stable { get { return stable; } }
        public bool Corrected { get { return corrections.Any(v => v >= 0); } }
        public bool IsCorrected(int cell) { return corrections[cell] >= 0; }
        public bool CanUndo { get { return undo != null; } }

        /// <summary>Own windows in physical pixels, to explain why the field is covered.</summary>
        public Func<IEnumerable<Rectangle>> Windows = () => Enumerable.Empty<Rectangle>();

        public event Action Changed = delegate { };
        public event Action<Sound> Signal = delegate { };
        /// <summary>A closed Turbo card and the titles of new achievements.</summary>
        public event Action<Round, string[]> Closed = delegate { };
        /// <summary>Patterns were checked again.</summary>
        public event Action Studied = delegate { };

        public Engine(Options options, Library library, Journal journal, Journal snowman, SharedCards shared)
        {
            Snowman = snowman;
            Shared = shared;
            Options = options;
            Library = library;
            Journal = journal;
            Active = library.Current();
            var r = new Rectangle(options.X, options.Y, options.W, options.H);
            if (options.Remember && r.Width >= 270 && r.Height >= 220 && Screen.AllScreens.Any(s => s.Bounds.Contains(r))) Manual = r;
            if (journal.Runs.Current != null) journal.Runs.Current.Count(journal);
            timer.Tick += (s, e) => Scan();
        }

        public void Start() { timer.Start(); Task.Run(() => Book.Count); Study(); }

        public void Stop() { timer.Stop(); generation++; }
        public void Refresh() { Changed(); }

        public void Dispose()
        {
            disposed = true;
            timer.Stop();
            prediction?.Cancel();
            study?.Cancel();
        }

        public static Screen[] Screens() { return Screen.AllScreens.OrderByDescending(s => s.Primary).ToArray(); }

        // ---- Commands ----

        void Restart(string status)
        {
            Forget();
            generation++;
            pending = null;
            region = Rectangle.Empty;
            Clear(status, false);
        }

        public void TogglePause()
        {
            Paused = !Paused;
            Restart(Paused ? "Сканирование выключено" : "Ищу поле");
        }

        public void ResetArea()
        {
            Manual = Rectangle.Empty;
            SaveOptions();
            Paused = false;
            ResetCorrections();
            Restart("Ищу поле");
        }

        public void SetArea(Rectangle area)
        {
            Manual = area;
            ResetCorrections();
            SaveOptions();
            Restart(Paused ? "Сканирование выключено" : "Ищу поле");
        }

        public void Rescan() { Restart(Paused ? "Сканирование выключено" : "Ищу поле"); }

        public void Select(Tactic t)
        {
            Forget();
            Active = t;
            Library.Active = t.Title;
            Library.Save();
            if (Board != null && Result != null) Show(Board);
            Changed();
        }

        /// <summary>Call after the library was edited.</summary>
        public void ReloadTactic() { Select(Library.Current()); }

        public void SaveOptions()
        {
            Options.X = Manual.X; Options.Y = Manual.Y; Options.W = Manual.Width; Options.H = Manual.Height;
            try { Options.Save(); }
            catch (Exception ex) { Log.Error("save settings", ex); }
        }

        public void Correct(int cell, int value)
        {
            if (raw == null || Board == null) return;
            Forget();
            undo = (int[])corrections.Clone();
            corrections[cell] = value;
            Show(Merge(raw));
            Changed();
        }

        public void UndoCorrection()
        {
            if (raw == null || undo == null) return;
            Forget();
            undo.CopyTo(corrections, 0);
            undo = null;
            Show(Merge(raw));
            Changed();
        }

        public void DropCorrections() { ResetCorrections(); pending = null; Clear("Проверяю поле…", false); }

        void ResetCorrections()
        {
            raw = undo = null;
            for (int i = 0; i < corrections.Length; i++) corrections[i] = -1;
        }

        int[] Merge(int[] data)
        {
            if (raw != null && raw.Where((v, i) => v > 0 && data[i] == 0).Any()) ResetCorrections();
            var b = (int[])data.Clone();
            for (int i = 0; i < b.Length; i++)
            {
                if (raw != null && raw[i] != data[i]) { corrections[i] = -1; undo = null; }
                if (corrections[i] >= 0) b[i] = corrections[i];
            }
            raw = (int[])data.Clone();
            return b;
        }

        // ---- Scanning ----

        sealed class Look { public FieldReading Read; public bool CoinsRead; public int? Coins; public int Partial; public Rectangle Candidate; }

        async void Scan()
        {
            if (busy || Paused || disposed || Asleep()) return;
            busy = true;
            int version = generation;
            var last = region;
            try
            {
                var manual = Manual;
                var screens = Screens().Select(s => s.Bounds).ToArray();
                if (Options.Monitor > 0 && Options.Monitor <= screens.Length) screens = new[] { screens[Options.Monitor - 1] };
                int sensitivity = Options.Sensitivity;
                bool coins = DateTime.UtcNow >= nextCoins;
                var look = await Task.Run(() => Observe(last, manual, screens, sensitivity, coins));
                if (!disposed && version == generation && !Asleep()) Handle(look, last);
            }
            catch (Exception ex)
            {
                Log.Error("scan", ex);
                region = Rectangle.Empty;
                pending = null;
                Forget();
                if (!disposed && version == generation) Clear("Экран недоступен", false);
            }
            finally { busy = false; }
        }

        Look Observe(Rectangle last, Rectangle manual, Rectangle[] screens, int sensitivity, bool coins)
        {
            var look = new Look();
            if (!last.IsEmpty) look.Read = Exact(last, sensitivity);
            else if (!manual.IsEmpty)
            {
                var screen = Screen.FromRectangle(manual).Bounds;
                look.Read = Search(Rectangle.Intersect(Rectangle.Inflate(manual, 22, 22), screen), sensitivity, look) ?? Exact(manual, sensitivity);
            }
            else
                foreach (var screen in screens)
                {
                    look.Read = Search(screen, sensitivity, look);
                    if (look.Read != null) break;
                }

            if (look.Read != null && look.Read.Mode == 2 && coins)
            {
                var box = look.Read.Box;
                var area = Balance.Area(box, Screen.FromRectangle(box).Bounds);
                if (area.Width > 0 && area.Height > 0)
                {
                    badge.Capture(area);
                    look.Coins = Balance.Read(badge, box.Width / 782.0);
                }
                look.CoinsRead = true;
            }
            return look;
        }

        FieldReading Exact(Rectangle area, int sensitivity)
        {
            shot.Capture(area);
            var read = finder.Track(shot, new Rectangle(0, 0, area.Width, area.Height), sensitivity);
            if (read != null) read.Box = area;
            return read;
        }

        FieldReading Search(Rectangle area, int sensitivity, Look look)
        {
            shot.Capture(area);
            var read = finder.Search(shot, sensitivity);
            if (read != null) read.Box.Offset(area.Location);
            else if (finder.Partial > look.Partial)
            {
                look.Partial = finder.Partial;
                var c = finder.Candidate;
                c.Offset(area.Location);
                look.Candidate = c;
            }
            return read;
        }

        void Handle(Look look, Rectangle last)
        {
            var read = look.Read;
            region = read == null ? Rectangle.Empty : read.Box;
            timer.Interval = TimeSpan.FromMilliseconds(read == null ? SearchDelay : TrackDelay);
            if (read == null)
            {
                Forget();
                if (Board != null) Signal(Sound.Lost);
                stable = 0;
                pending = null;
                Clear(Diagnose(look, last), false);
                return;
            }
            if (Windows().Any(w => w.IntersectsWith(region)))
            {
                Forget();
                pending = null;
                Clear("Окно закрывает сетку", false);
                return;
            }
            // Two identical frames in a row skip the opening animation.
            if (pending == null || pendingMode != read.Mode || !pending.SequenceEqual(read.Cells))
            {
                stable = 1;
                pendingMode = read.Mode;
                pending = read.Cells;
                Clear("Проверяю поле…", true);
                return;
            }
            stable = Math.Min(99, stable + 1);
            if (Options.Sensitivity == 0 && stable < 3) return;

            int mode = read.Mode;
            // With fewer than three closed cells the colour says nothing, but the card is still the same.
            if (mode == 0 && Mode != 0 && raw != null && !raw.Where((v, i) => v != 0 && v != read.Cells[i]).Any()) mode = Mode;
            if (raw != null && Mode != mode && mode != 0) ResetCorrections();
            var data = Merge(read.Cells);
            bool changed = false;
            if (mode != 2) { changed = Coins.HasValue; Coins = lastCoins = null; }
            else if (look.CoinsRead)
            {
                nextCoins = DateTime.UtcNow.AddMilliseconds(550);
                int? coins = look.Coins == lastCoins ? look.Coins : null;
                lastCoins = look.Coins;
                changed = coins != Coins;
                Coins = coins;
            }
            if (Board == null || Result == null || Mode != mode || !Board.SequenceEqual(data))
            {
                Mode = mode;
                Show(data);
                if (Result.Total > 0 && !Corrected) Record(data, read.Tones);
                else Forget();
                Feedback();
                changed = true;
            }
            if (changed) Changed();
        }

        bool Asleep()
        {
            bool away = false;
            if (Options.AutoPause)
            {
                int pid;
                Native.GetWindowThreadProcessId(Native.GetForegroundWindow(), out pid);
                try
                {
                    using (var p = Process.GetProcessById(pid))
                        away = pid != self && !p.ProcessName.StartsWith("stalzone", StringComparison.OrdinalIgnoreCase);
                }
                catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException) { away = true; }
            }
            if (away != sleeping)
            {
                sleeping = away;
                Restart(away ? "Автопауза" : "Ищу поле");
            }
            return away;
        }

        string Diagnose(Look look, Rectangle last)
        {
            if (Windows().Any(w => !last.IsEmpty && last.IntersectsWith(w) || !Manual.IsEmpty && Manual.IntersectsWith(w) ||
                look.Partial >= 9 && look.Candidate.IntersectsWith(w))) return "Окно закрывает сетку";
            if (!Manual.IsEmpty) return "Проверь выделение";
            if (look.Partial >= 9) return "Вижу часть сетки";
            return Options.Monitor > 0 ? "Проверь монитор " + Options.Monitor : "Не вижу поле 6 × 5";
        }

        public string Guidance()
        {
            if (Paused) return "Нажми «Продолжить»";
            if (Result != null && Result.Found == Field.Cases) return "Жду следующую карточку";
            if (sleeping) return "Вернись в STALZONE";
            if (Status.Contains("закрывает")) return "Передвинь помощника в сторону";
            if (Status.Contains("выделение")) return "Выдели заново или нажми «Найти поле»";
            if (Status.Contains("Рамки")) return "Исправь клетку правой кнопкой";
            if (Status.Contains("часть")) return "Убери окна и покажи всю сетку";
            if (Status.Contains("недоступен")) return "Попробуй окно без рамки";
            if (Status.Contains("Проверяю")) return "Ещё мгновение";
            return "Открой лотерею целиком или выдели её";
        }

        // ---- State ----

        void Clear(string status, bool keepBoard)
        {
            bool same = Status == status && Result == null && (keepBoard || Board == null);
            Status = status;
            Result = null;
            Forecast = null;
            Picks = new int[0];
            prediction?.Cancel();
            if (!keepBoard) { Board = null; Coins = lastCoins = null; }
            if (!same) Changed();
        }

        /// <summary>Shows a field. Also used to render examples without scanning.</summary>
        public void Show(int[] data, int mode = -1)
        {
            if (mode >= 0) Mode = mode;
            Board = data;
            var prior = Prior();
            Result = new Solver(data, Active, null, 0, prior);
            Status = Result.Found == Field.Cases ? "Карточка закрыта" : Result.Total == 0 ? "Рамки не сходятся" : "Поле найдено";
            Predict(prior);
        }

        async void Predict(Prior prior)
        {
            prediction?.Cancel();
            Forecast = null;
            Picks = new int[0];
            if (Result == null || Result.Best < 0) return;
            Picks = new[] { Result.Best };
            var source = prediction = new CancellationTokenSource();
            var token = source.Token;
            var board = Board;
            var best = Result.Best;
            var tactic = Active.Copy();
            try
            {
                var picks = await Task.Run(() =>
                {
                    var list = new List<int> { best };
                    for (int excluded = 1 << best; list.Count < 3; excluded |= 1 << list[list.Count - 1])
                    {
                        var next = new Solver(board, tactic, null, excluded, prior);
                        if (next.Best < 0) break;
                        list.Add(next.Best);
                    }
                    return list;
                }, token);
                if (token.IsCancellationRequested) return;
                Picks = picks;
                Changed();
                var hist = await Task.Run(() => Simulation.Forecast(board, tactic, token, null, prior), token);
                if (token.IsCancellationRequested) return;
                Forecast = hist;
                Changed();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Log.Error("forecast", ex); }
            finally
            {
                if (prediction == source) prediction = null;
                source.Dispose();
            }
        }

        // ---- History ----

        /// <summary>The window calls this after the current advice has really been drawn.</summary>
        public void MarkShown()
        {
            if (Board == null || Mode == 0 || Result == null || Result.Best < 0 || Corrected) return;
            shownBoard = Board;
            shownMove = Result.Best;
        }

        void Forget() { shownBoard = null; shownMove = -1; }

        Journal Pages { get { return Mode == 1 ? Snowman : Journal; } }

        void Record(int[] data, int[] tones)
        {
            var r = Pages.Current;
            bool valid = shownBoard != null &&
                (shownBoard.All(x => x == 0) || r != null && !r.Complete && !r.Estimated && shownBoard.SequenceEqual(r.Last())) &&
                shownBoard.Where((v, i) => v != data[i]).Count() == 1;
            foreach (var journal in new[] { Journal, Snowman })
            {
                journal.Observe(data, Mode, Active, valid ? shownMove : -1, valid);
                journal.Paint(data, tones);
            }
            Forget();
            Journal.Runs.Current?.Count(Journal);
            if (Result.Found == Field.Cases) Rate();
        }

        public Round[] Chronicle() { return Journal.Closed().OrderBy(r => r.Time).ToArray(); }

        // ---- Shared cards and patterns ----

        public Card[] OwnCards()
        {
            if (Options.Player == "")
            {
                Options.Player = Guid.NewGuid().ToString("N");
                SaveOptions();
            }
            return Journal.Items.Concat(Snowman.Items).Select(r => Card.From(r, Options.Player)).Where(c => c != null).OrderBy(c => c.Time, StringComparer.Ordinal).ToArray();
        }

        public int AddShared(IEnumerable<Card> cards)
        {
            int added = Shared.Add(cards, OwnCards());
            if (added > 0) Study();
            return added;
        }

        /// <summary>Learned weights for the current tactic, or null.</summary>
        Prior Prior() { return Options.Learn && Active.Policy == Tactic.BookPolicy && Insight != null ? Insight.Prior : null; }
        public bool Learned { get { return Prior() != null; } }

        /// <summary>Checks all cards again in the background.</summary>
        public async void Study()
        {
            study?.Cancel();
            var source = study = new CancellationTokenSource();
            var token = source.Token;
            try
            {
                var cards = OwnCards().Concat(Shared.Items).ToArray();
                var result = await Task.Run(() => Insight.Study(cards, token), token);
                if (token.IsCancellationRequested) return;
                Insight = result;
                Studied();
            }
            catch (OperationCanceledException) { }
            catch (Exception ex) { Log.Error("study", ex); }
            finally
            {
                if (study == source) study = null;
                source.Dispose();
            }
        }

        async void Rate()
        {
            var r = Pages.Current;
            Medal = Finish = "";
            if (r == null || !r.Complete)
            {
                Finish = r != null && r.Estimated ? "Подтверди итог в «Повторах»" : "Жду следующую карточку";
                return;
            }
            Medal = Stats.Medal(r.Moves());
            Finish = r.Moves() * r.Price() + " уг.  ·  " + r.Moves() + " ходов";
            if (rated == r) return;
            rated = r;
            Study();
            // Achievements and records belong to Turbo.
            if (Mode == 1) return;
            var all = Chronicle();
            var before = Stats.Achievements(all.Where(x => x != r).ToArray());
            var fresh = Stats.Achievements(all).Where((a, i) => a.Done && !before[i].Done).Select(a => a.Title).ToArray();
            Closed(r, fresh);
            if (r.Rules == null) return;
            try
            {
                var h = await Task.Run(() => Simulation.Run(r.Rules, Field.LayoutCount, CancellationToken.None));
                if (disposed || rated != r || Result == null || Result.Found != Field.Cases) return;
                Finish = r.Moves() * 10 + " уг.  ·  удачнее " + Stats.Luck(h, r.Moves()).ToString("P0") + " партий";
                Changed();
            }
            catch (Exception ex) { Log.Error("rate", ex); }
        }

        void Feedback()
        {
            string key = string.Concat(Board);
            if (lastFeedback == key) return;
            lastFeedback = key;
            if (Result.Total == 0) Signal(Sound.Mismatch);
            else if (Result.Found == Field.Cases)
            {
                Signal(Sound.Final);
                var r = Mode == 1 ? null : Journal.Current;
                if (r != null && r.Complete && !Journal.Items.Any(x => x != r && x.Complete && x.Moves() <= r.Moves())) Signal(Sound.Record);
            }
            else if (Result.Best >= 0 && Result.Hits[Result.Best] == Result.Total) Signal(Sound.Sure);
        }

        // ---- Texts ----

        public string Why()
        {
            if (Result == null || Result.Best < 0) return "";
            string r = Result.Reason;
            if (Learned) return "С учётом закономерности из собранных партий";
            if (Result.Hits[Result.Best] == Result.Total) return "Кейс при любом расположении";
            if (r.StartsWith("Этап")) return "Очередная точка выбранной схемы";
            if (r.StartsWith("Поиск рядом")) return "Рамке ещё нужен соседний кейс";
            if (r == "Дерево решений") return "Ход из заранее просчитанного дерева партий";
            if (r == "Расчёт до конца") return "Минимум промахов до конца карточки";
            if (r == "На два хода вперёд") return "Сравнили пять ходов и их продолжения";
            return Active.Probability || Active.Policy == 2 ? "Наибольший шанс найти кейс" : "Учитываем шанс и сведения от рамки";
        }

        public string SessionLine()
        {
            var r = Journal.Runs.Current;
            if (r == null) return Coins.HasValue ? (Coins < 10 ? "На ход нужно ещё " + (10 - Coins) + " уг." : "Баланс  " + Coins + " уг.") : "Сессия не начата";
            if (r.Paused) return "Сессия на паузе";
            return (r.LimitReached() ? "Лимит  ·  " : r.GoalReached() ? "Цель  ·  " : "") + r.Cards + "/" + r.Goal + " карт  ·  " +
                r.Spent + (r.Limit > 0 ? " / " + r.Limit : "") + " уг.";
        }
    }
}
