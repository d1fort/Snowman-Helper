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

        /// <summary>Total moves over all 27 405 layouts. All values except the first come from version 2.2.0.</summary>
        static readonly Dictionary<string, int> totals = new Dictionary<string, int>
        {
            // Changes only together with book.bin.
            { "Умная", 304353 },
            { "Адаптивная", 309486 }, { "Экономная", 310210 }, { "Схема · A3 → B1", 322019 },
            // Not offered any more, but own tactics of the users may rely on these rules.
            { "Сначала 6 точек", 327675 }, { "Умная 1.0", 311986 }, { "По вероятности", 326650 },
            { "Умная 2.0", 310291 }, { "Агрессивная", 311986 }, { "Сбалансированная", 310759 }, { "Умная 3.0", 309253 }
        };

        internal static void Run(string temp, Action<bool, string> check)
        {
            Strategy(check);
            Money(check);
            Files(temp, check);
            History(temp, check);
            Copies(temp, check);
            Sharing(temp, check);
            Learning(check);
        }

        static Tactic Scheme() { return Library.Defaults().Last(); }

        static Tactic[] Old()
        {
            var strict = Scheme();
            strict.Title = "Сначала 6 точек";
            strict.Sure = strict.Immediate = strict.Skip = false;
            return new[]
            {
                strict, new Tactic { Title = "Умная 1.0", Immediate = false }, new Tactic { Title = "По вероятности", Immediate = false, Probability = true },
                new Tactic { Title = "Умная 2.0", Immediate = false, Deep = true, Weight = 145 }, new Tactic { Title = "Агрессивная", Immediate = false, Policy = 2, Weight = 12 },
                new Tactic { Title = "Сбалансированная", Immediate = false, Policy = 3, Weight = 100, Deep = true }, new Tactic { Title = "Умная 3.0", Immediate = false, Policy = 4, Deep = true }
            };
        }

        static void Strategy(Action<bool, string> check)
        {
            var plans = Library.Defaults().Concat(Old()).ToArray();
            check(Library.Defaults().Length == 4 && plans.Length == totals.Count, "four tactics are offered");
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

            var classic = Scheme();
            var board = new int[30];
            foreach (int k in new[] { 12, 1, 9, 17, 20, 28 })
            {
                check(new Solver(board, classic).Best == k, "scheme order " + Field.Name(k));
                board[k] = 1;
            }
            board = new int[30];
            board[12] = 2;
            check((Field.Around[12] & 1 << new Solver(board, classic).Best) != 0, "search next to a border");
            check(new Solver(board, Old()[0]).Best == 1, "strict order ignores the border");
            check(new Solver(new int[30], classic, null, 1 << 12).Best == 1, "second best move");
            var almost = "010000000300103003002010000020".Select(c => c - '0').ToArray();
            var rest = Simulation.Forecast(almost, classic, none);
            check(rest.Sum() == 2 && rest[1] == 1 && rest[2] == 1, "forecast from the middle of a card");

            // The book answers mirrored boards with a mirrored move.
            var best = Library.Best();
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

            lib = new Library { Active = "Умная 3.0" };
            lib.Save(path);
            check(Library.Load(path, out warning).Current().Policy == Tactic.BookPolicy, "removed tactic becomes the smart one");
            lib = new Library { Active = "Тест" };
            lib.Custom.Add(custom);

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
            var plan = Scheme();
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
            check(Stats.Streak(journal.Items, m => m <= 10) == 1, "records");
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
            check(journal.Items.Count == 0, "Snowman cards stay out of the Turbo journal");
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

        // ---- Shared cards ----

        static readonly string player = new string('a', 32), friend = new string('b', 32);

        /// <summary>Plays a card the way the live engine reports it, including the final reveal.</summary>
        static Round Play(Journal journal, int mode, int layout, Tactic t, bool reveal)
        {
            var b = new int[30];
            var tones = new int[30];
            journal.Observe(b, mode, t, -1);
            for (int hits = 0; hits < 4;)
            {
                int k = new Solver(b, t).Best;
                b = (int[])b.Clone();
                b[k] = 1 + Field.Outcome(layout, k);
                if (Field.IsCase(b[k])) hits++;
                journal.Observe(b, mode, t, k, true);
            }
            if (reveal)
            {
                for (int i = 0; i < 30; i++) b[i] = 1 + Field.Outcome(layout, i);
                for (int i = 0; i < 30; i++) tones[i] = Field.IsCase(b[i]) ? 6 : i % 5 == 0 ? 3 : 0;
                for (int i = 0; i < 30; i++) tones[i] += Enumerable.Range(0, 30).Where(j => (Field.Around[i] >> j & 1) != 0).Max(j => tones[j] / 3);
                journal.Observe(b, 0, t, -1);
                journal.Paint(b, tones);
            }
            return journal.Current;
        }

        static void Sharing(string temp, Action<bool, string> check)
        {
            string folder = Path.Combine(temp, "share"), file = Path.Combine(folder, "shared.txt");
            var snow = new Journal(Path.Combine(folder, "Snowman"), 1);
            var round = Play(snow, 1, Field.Layouts[12345], Library.Best(), true);
            check(round.Complete && round.Price() == 1 && round.Steps.All(f => f.Paid == 1) && new Journal(Path.Combine(folder, "Snowman"), 1).Items.Single().Tones == round.Tones, "Snowman card is recorded");
            var card = Card.From(round, player);
            check(card != null && card.Mask() == Field.Layouts[12345] && Insight.Full(card) != null, "colours of the whole field");
            var again = card.ToRound();
            check(again.Moves() == round.Moves() && again.Mask() == round.Mask() && again.Steps.Select(f => f.Move).SequenceEqual(round.Steps.Select(f => f.Move)) &&
                Storage.Serialize(Card.From(again, player)) == Storage.Serialize(card), "card survives the exchange");

            int bad;
            var copy = CardFile.Unpack(CardFile.Pack(new[] { card }), out bad).Single();
            check(bad == 0 && Storage.Serialize(copy) == Storage.Serialize(card), "code of one card");
            var own = new Round { Rules = null, Steps = round.Steps.Select(f => new Frame { Cells = f.Cells, Plan = "Тактика Ивана", Move = f.Move }).ToList(), Complete = true, Time = round.Time };
            check(!Storage.Serialize(Card.From(own, player)).Contains("Иван"), "names of own tactics are not shared");

            var other = Card.From(Play(snow, 1, Field.Layouts[777], Library.Best(), false), friend);
            string text = CardFile.Write(new[] { card, other });
            File.WriteAllText(file, text + "{ oops\r\n" + Storage.Serialize(other).Replace(":1", ":2") + "\r\n" + new string('x', 5000) + "\r\n");
            var cards = CardFile.Load(file, out bad);
            check(cards.Count == 2 && bad == 3, "damaged and impossible cards are rejected");
            var shared = new SharedCards(file);
            check(shared.Items.Count == 2 && shared.Error != "" && Directory.GetFiles(folder, "shared.txt.broken-*").Length == 1, "damaged base is set aside");
            shared.Archive();
            check(shared.Add(cards, new[] { card }) == 1 && shared.Add(cards, new[] { card }) == 0 && new SharedCards(file).Items.Single().Id == other.Id, "own and repeated cards are skipped");
            other.Id = new string('c', 32);
            check(shared.Add(new[] { other }, new Card[0]) == 0, "same game under another number");
            check(Throws<InvalidDataException>(() => CardFile.Unpack("SHC1-abc", out bad)) && Throws<InvalidDataException>(() => CardFile.Unpack("hello", out bad)), "wrong code is explained");
        }

        static Card[] Cards(int seed, int n, Func<int, double> weight)
        {
            var random = new Random(seed);
            double top = Field.Layouts.Max(weight);
            return Enumerable.Range(0, n).Select(i =>
            {
                int m;
                do m = Field.Layouts[random.Next(Field.LayoutCount)]; while (random.NextDouble() * top > weight(m));
                return new Card
                {
                    Id = i.ToString("x32"), Player = player, Mode = 2, Time = new DateTime(2026, 12, 1).AddMinutes(i).ToString("yyyy-MM-ddTHH:mm"), Plan = "Умная",
                    Moves = string.Join(" ", Enumerable.Range(0, 30).Where(c => (m >> c & 1) != 0).Select(c => Field.Name(c) + ":" + (1 + Field.Outcome(m, c)))), Exact = true
                };
            }).ToArray();
        }

        /// <summary>How many cards are needed to prove that some cells hold cases more often.</summary>
        internal static void Power()
        {
            int corners = 1 | 1 << 5 | 1 << 24 | 1 << 29;
            foreach (double factor in new[] { 1.25, 1.5, 2, 3 })
                foreach (int n in new[] { 50, 100, 200, 400, 800, 1600, 3200 })
                {
                    int proved = 0, used = 0;
                    System.Threading.Tasks.Parallel.For(0, 20, seed =>
                    {
                        var x = Insight.Study(Cards(1000 + seed, n, m => Math.Pow(factor, Field.Bits((uint)(m & corners)))), none);
                        if (x.Evidence >= Insight.Need) Interlocked.Increment(ref proved);
                        if (x.Prior != null) Interlocked.Increment(ref used);
                    });
                    Console.WriteLine("corners x{0}, {1} cards: proved {2} of 20, advice changed {3} of 20", factor, n, proved, used);
                    if (proved == 20) break;
                }
        }

        static void Learning(Action<bool, string> check)
        {
            check(Math.Abs(Insight.ChiTail(42.557, 29) - .05) < .002 && Math.Abs(Insight.ChiTail(5.991, 2) - .05) < .004 && Math.Abs(Insight.Normal(1.96) - .975) < 1e-4, "tables of chi-square and normal");
            // Equal weights must repeat the ordinary decisions exactly.
            var flat = new Prior(Field.Layouts.ToDictionary(m => m, m => 1), true);
            var smart3 = Old().Last();
            check(Simulation.Run(smart3, 27405, none, null, null, flat).SequenceEqual(Simulation.Run(smart3, 27405, none)), "equal weights change nothing");

            int alarms = 0, flags = 0;
            for (int seed = 0; seed < 100; seed++)
            {
                var x = Insight.Study(Cards(seed, 400, m => 1), none);
                if (x.Evidence >= Insight.Need) alarms++;
                if (x.Checks.Any(c => c.Found)) flags++;
            }
            check(alarms <= 2 && flags <= 4, "random cards are not taken for a pattern: " + alarms + " and " + flags + " of 100");

            int corners = 1 | 1 << 5 | 1 << 24 | 1 << 29;
            Func<int, double> biased = m => Math.Pow(4, Field.Bits((uint)(m & corners)));
            var found = Insight.Study(Cards(1, 1500, biased), none);
            check(found.Prior != null && found.After < found.Before && found.Checks.Any(c => c.Found), string.Format("real pattern is used: {0:F2} instead of {1:F2} moves", found.After, found.Before));
            // The saving is measured on the true distribution, not on the learned one.
            Func<Prior, double> real = p =>
            {
                var costs = new Dictionary<int, int>();
                Simulation.Run(Library.Best(), Field.LayoutCount, none, null, costs, p);
                return costs.Sum(c => c.Value * biased(c.Key)) / costs.Sum(c => biased(c.Key));
            };
            check(real(found.Prior) < real(null), string.Format("learned advice is cheaper: {0:F2} instead of {1:F2} moves", real(found.Prior), real(null)));
            check(Insight.Study(new Card[0], none).Verdict().Contains("мало"), "no cards");
        }

        static bool Throws<T>(Action action) where T : Exception
        {
            try { action(); return false; }
            catch (T) { return true; }
        }
    }
}
