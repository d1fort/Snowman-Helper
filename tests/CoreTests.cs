using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading;

namespace SnowmanHelper
{
    static class CoreTests
    {
        static readonly CancellationToken none = CancellationToken.None;

        /// <summary>Total moves over all 27 405 layouts. The first ten values come from version 2.2.0.</summary>
        static readonly Dictionary<string, int> totals = new Dictionary<string, int>
        {
            { "Схема · A3 → B1", 322019 }, { "Сначала 6 точек", 327675 }, { "Умная", 311986 }, { "По вероятности", 326650 },
            { "Умная 2.0", 310291 }, { "Экономная", 310210 }, { "Агрессивная", 311986 }, { "Сбалансированная", 310759 },
            { "Умная 3.0", 309253 }, { "Адаптивная", 309486 },
            // Changes only together with book.bin.
            { "Умная 4.0", 304353 }
        };

        internal static void Run(string temp, Action<bool, string> check)
        {
            Strategy(check);
            Money(check);
            Files(temp, check);
            History(temp, check);
            Copies(temp, check);
        }

        static void Strategy(Action<bool, string> check)
        {
            var plans = Library.Defaults();
            var ranking = Standing.Calculate(plans, Field.LayoutCount, none, null);
            foreach (var r in ranking)
            {
                int want;
                bool known = totals.TryGetValue(r.Name, out want);
                check((!known || r.Moves == want) && r.Hist.Sum() == Field.LayoutCount && r.First.Sum() == Field.LayoutCount,
                    string.Format("{0,2}. {1,-18} {2:F3}, {3} moves", r.Rank, r.Name, r.Turbo, r.Moves));
            }
            check(ranking[0].Name == Library.Recommended && ranking[0].Rank == 1, "recommended tactic is the best one");
            check(Book.Count > 1000, "decision tree is embedded: " + Book.Count + " positions");

            var classic = plans[0];
            var board = new int[30];
            foreach (int k in new[] { 12, 1, 9, 17, 20, 28 })
            {
                check(new Solver(board, classic).Best == k, "scheme order " + Field.Name(k));
                board[k] = 1;
            }
            board = new int[30];
            board[12] = 2;
            check((Field.Around[12] & 1 << new Solver(board, classic).Best) != 0, "search next to a border");
            check(new Solver(board, plans[1]).Best == 1, "strict order ignores the border");
            check(new Solver(new int[30], classic, null, 1 << 12).Best == 1, "second best move");
            var almost = "010000000300103003002010000020".Select(c => c - '0').ToArray();
            var rest = Simulation.Forecast(almost, classic, none);
            check(rest.Sum() == 2 && rest[1] == 1 && rest[2] == 1, "forecast from the middle of a card");

            // The book answers mirrored boards with a mirrored move.
            var best = Library.Defaults().Last();
            int first = new Solver(new int[30], best).Best;
            foreach (int i in Enumerable.Range(0, 30))
            {
                board = new int[30];
                board[i] = 1;
                var solver = new Solver(board, best);
                check(solver.Best >= 0 && board[solver.Best] == 0, "any first cell works: " + Field.Name(i));
            }
            foreach (int index in new[] { 0, 300, 5000, 17405, 27404 })
            {
                var costs = new Dictionary<int, int>();
                Simulation.Run(classic, Field.LayoutCount, none, null, costs);
                check(costs[Field.Layouts[index]] == Simulation.Replay(Field.Layouts[index], classic), "replay of layout " + index);
            }
            var found = Standing.Search(plans, 8, none, null);
            check(found.Count == plans.Length + 8 && found[0].Moves <= ranking[0].Moves, "search keeps the best tactic");
            var cancel = new CancellationTokenSource();
            cancel.Cancel();
            check(Throws<OperationCanceledException>(() => Standing.Calculate(plans, 300, cancel.Token, null)), "calculation can be stopped");
        }

        static void Money(Action<bool, string> check)
        {
            var cost = new int[31];
            cost[5] = 1;
            var a = Coal.Estimate(cost, 149, 10, 3);
            check(a[0] == 2 && a[3] == 0 && a[4] == 150, "budget for fixed price");
            cost[4] = 1;
            a = Coal.Estimate(cost, 90, 10, 2);
            check(a[3] == .75 && a[4] == 100 && a[0] == 1.75, "budget for two prices");
            check(Math.Abs(Stats.Tail(10, 10, .5) - 2.0 / 1024) < 1e-9 && Stats.Tail(300, 40, 4.0 / 30) > .99, "binomial tail");
        }

        static void Files(string temp, Action<bool, string> check)
        {
            string warning, path = Path.Combine(temp, "tactics.json");
            var custom = new Tactic { Title = "Тест" };
            custom.Stages[0].Add(12);
            custom.Stages.Add(new List<int> { 28 });
            var copy = Tactic.Unpack(custom.Pack());
            check(copy.SameAs(custom), "tactic code");
            copy.Transform(i => 29 - i);
            check(copy.Stages[1][0] == 1, "turn by 180 degrees");

            var lib = new Library { Active = "Тест" };
            lib.Custom.Add(custom);
            lib.Save(path);
            check(Library.Load(path, out warning).Current().Title == "Тест" && warning == "", "library round trip");

            // One broken tactic must not take the others with it.
            lib.Custom.Add(new Tactic { Title = "Сломана", Weight = 999 });
            lib.Save(path);
            var loaded = Library.Load(path, out warning);
            check(loaded.Custom.Count == 1 && warning != "" && Directory.GetFiles(temp, "tactics.json.broken-*").Length == 1, "broken tactic is set aside");
            File.WriteAllText(path, "{ \"Custom\": [ oops");
            loaded = Library.Load(path, out warning);
            check(loaded.Custom.Count == 0 && warning != "" && Directory.GetFiles(temp, "tactics.json.broken-*").Length == 2 &&
                Directory.GetFiles(temp, "tactics.json.broken-*").Any(f => File.ReadAllText(f).Contains("oops")), "broken file is kept");

            path = Path.Combine(temp, "settings.json");
            File.WriteAllText(path, "{\"Scale\":125,\"Opacity\":5,\"Keys\":[1,2],\"Heat\":true}");
            var o = Options.Load(path, out warning);
            check(o.Scale == 125 && o.Heat && o.Opacity == 100 && o.Keys.Length == 6, "settings are repaired one by one");
            File.WriteAllText(path, "not json");
            o = Options.Load(path, out warning);
            check(o.Scale == 100 && warning != "", "broken settings are reported");
        }

        static void History(string temp, Action<bool, string> check)
        {
            string folder = Path.Combine(temp, "Turbo");
            var plan = Library.Defaults()[0];
            var journal = new Journal(folder);
            var run = new RunInfo { Limit = 150, Goal = 2, Initial = 325 };
            journal.Runs.Save(run);
            journal = new Journal(folder);
            var cells = new int[30];
            cells[0] = 3; journal.Observe(cells, 2, plan, 0, true);
            journal.Runs.Current.Paused = true;
            cells[5] = 3; journal.Observe(cells, 2, plan, 5, true);
            journal.Runs.Current.Paused = false;
            cells[24] = 3; journal.Observe(cells, 2, plan, 1, true);
            cells[29] = 3; journal.Observe(cells, 2, plan, 29, true);
            journal = new Journal(folder);
            run = journal.Runs.Current;
            run.Count(journal);
            check(run.Spent == 30 && run.ClosedCost == 40 && run.Cards == 1 && journal.Current.Rules != null &&
                journal.Current.Steps.All(f => f.Displayed), "session with a pause");
            check(Stats.Streak(journal.Items, m => m <= 10) == 1 && Stats.Patterns(journal.Closed()).Contains("1/1"), "records");
            var medals = Stats.Achievements(journal.Closed()).Where(x => x.Done).Select(x => x.Title).ToArray();
            check(medals.Contains("Рентген") && medals.Contains("Угловой") && !medals.Contains("Верный план"), "achievements");
            check(Stats.Describe(journal.Closed()).Contains("40"), "summary");

            journal.Archive();
            check(new Journal(folder).Items.Count == 0 && new Journal(folder).Runs.Current == null, "archive");

            var field = new int[30];
            int[] targets = { 0, 5, 24, 29 };
            field[0] = 3;
            journal = new Journal(folder);
            journal.Observe(field, 1, plan, 0);
            check(journal.Items.Count == 0, "Snowman mode is not recorded");
            foreach (int k in targets)
            {
                field[k] = 3;
                journal.Observe(field, 2, plan, k);
                journal.Observe(field, 2, plan, k);
            }
            journal = new Journal(folder);
            check(journal.Items.Count == 1 && journal.Current.Steps.Count == 4 && journal.Current.Complete && journal.Current.Moves() == 4, "repeated frames");
            journal.Observe(new int[30], 2, plan, -1);
            field[29] = 0;
            journal.Observe(field, 2, plan, -1);
            for (int i = 0; i < 30; i++) field[i] = targets.Contains(i) ? 3 : 1;
            journal.Observe(field, 0, plan, 29);
            journal.Observe(field, 0, plan, 29);
            check(!journal.Current.Complete && journal.Current.Estimated && journal.Current.Moves() == 4 && journal.Items.Count == 2, "automatic reveal");

            File.WriteAllText(Path.Combine(folder, "bad.json"), "{}");
            journal = new Journal(folder);
            check(journal.Items.Count == 2 && journal.Error != "", "broken record does not hide the others");
            string csv = Path.Combine(temp, "stats.csv");
            Stats.ExportCsv(csv, journal.Closed());
            check(File.ReadAllLines(csv).Length == 2, "CSV");
        }

        static void Copies(string temp, Action<bool, string> check)
        {
            string root = Path.Combine(temp, "data"), settings = Path.Combine(root, "settings.json"), warning;
            new Options { Scale = 125 }.Save(settings);
            var journal = new Journal(Path.Combine(root, "Turbo"));
            journal.Runs.Save(new RunInfo { Initial = 325, Goal = 1 });
            var copies = new Backups(root);
            copies.Daily();
            copies.Daily();
            check(copies.All().Length == 1, "one automatic copy per day");
            new Options { Scale = 80 }.Save(settings);
            copies.Restore(copies.All()[0]);
            check(Options.Load(settings, out warning).Scale == 125 && new Journal(Path.Combine(root, "Turbo")).Runs.Current.Initial == 325 &&
                copies.All().Length == 2, "restore keeps the replaced files");
            string manual = copies.Create("Вручную");
            File.AppendAllText(Path.Combine(copies.Folder, manual, "settings.json"), "!");
            check(Throws<IOException>(() => copies.Restore(manual)) && Options.Load(settings, out warning).Scale == 125, "damaged copy is rejected");
        }

        static bool Throws<T>(Action action) where T : Exception
        {
            try { action(); return false; }
            catch (T) { return true; }
        }
    }
}
