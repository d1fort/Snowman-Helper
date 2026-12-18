using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace SnowmanHelper
{
    /// <summary>
    /// Plays a tactic on many layouts at once. Games with the same observations share a node,
    /// and the solver only ever sees the compatible layouts, never the actual answer.
    /// </summary>
    public static class Simulation
    {
        public static int[] Run(Tactic tactic, int n, CancellationToken token, int[] first = null, Dictionary<int, int> costs = null, Prior prior = null)
        {
            var random = new Random(39);
            var games = n == Field.LayoutCount ? Field.Layouts :
                Enumerable.Range(0, n).Select(i => Field.Layouts[random.Next(Field.LayoutCount)]).ToList();
            var hist = new int[31];
            Play(tactic, new int[30], games, Field.Layouts, 0, hist, token, first, costs, prior);
            return hist;
        }

        /// <summary>Histogram of the moves left until the card is closed.</summary>
        public static int[] Forecast(int[] board, Tactic t, CancellationToken token, List<int> pool = null, Prior prior = null)
        {
            pool = pool ?? Field.Compatible(board);
            var hist = new int[31];
            if (pool.Count > 0) Play(t, (int[])board.Clone(), pool, pool, 0, hist, token, null, null, prior);
            return hist;
        }

        static void Play(Tactic t, int[] b, List<int> games, List<int> possible, int depth, int[] hist,
            CancellationToken token, int[] first, Dictionary<int, int> costs, Prior prior)
        {
            token.ThrowIfCancellationRequested();
            if (b.Count(Field.IsCase) == Field.Cases)
            {
                hist[depth] += prior == null ? games.Count : (int)prior.Sum(games);
                if (costs != null) foreach (int m in games) costs[m] = depth;
                return;
            }
            int k = new Solver(b, t, possible, 0, prior).Best;
            if (k < 0 || b[k] != 0) throw new InvalidOperationException("Нет допустимого хода.");
            foreach (var group in games.GroupBy(m => Field.Outcome(m, k) + 1))
            {
                b[k] = group.Key;
                bool hit = Field.IsCase(group.Key);
                if (first != null && hit) first[depth + 1] += group.Count();
                Play(t, b, group.ToList(), possible.FindAll(m => Field.Outcome(m, k) + 1 == group.Key),
                    depth + 1, hist, token, hit ? null : first, costs, prior);
                b[k] = 0;
            }
        }

        /// <summary>Moves the tactic needs on one known layout.</summary>
        public static int Replay(int mask, Tactic t)
        {
            var b = new int[30];
            for (int i = 1, hits = 0; i <= 30; i++)
            {
                int k = new Solver(b, t).Best;
                if (k < 0 || b[k] != 0) break;
                b[k] = Field.Outcome(mask, k) + 1;
                if (Field.IsCase(b[k]) && ++hits == Field.Cases) return i;
            }
            throw new InvalidOperationException("Невозможно воспроизвести поле.");
        }

        public static double Mean(int[] hist) { return hist.Select((v, i) => (double)v * i).Sum() / hist.Sum(); }
    }

    public static class Coal
    {
        /// <summary>
        /// Renewal recurrence over fully paid cards. Returns: expected cards, mean price, mean price of the goal,
        /// chance to reach the goal, budget for a 90% chance.
        /// </summary>
        public static double[] Estimate(int[] hist, int budget, int price, int goal)
        {
            double total = hist.Sum();
            int max = Array.FindLastIndex(hist, x => x > 0), cap = budget / price;
            var p = hist.Select(x => x / total).ToArray();
            double mean = p.Select((x, i) => x * i).Sum();

            var expected = new double[cap + 1];
            for (int i = 1; i <= cap; i++)
                for (int j = 4; j <= max && j <= i; j++) expected[i] += p[j] * (1 + expected[i - j]);

            var dist = new double[goal * max + 1];
            dist[0] = 1;
            for (int k = 0; k < goal; k++)
                for (int i = (k + 1) * max; i >= 0; i--)
                {
                    double sum = 0;
                    for (int j = 4; j <= max && j <= i; j++) sum += dist[i - j] * p[j];
                    dist[i] = sum;
                }

            double prob = 0, cumulative = 0;
            int q = 0;
            for (int i = 0; i < dist.Length; i++)
            {
                if (i <= cap) prob += dist[i];
                cumulative += dist[i];
                if (q == 0 && cumulative >= .9) q = i;
            }
            return new[] { expected[cap], mean * price, mean * price * goal, prob, q * price };
        }
    }

    public sealed class Standing
    {
        public Tactic Plan { get; private set; }
        public string Name { get { return Plan.Title; } }
        public int[] Hist { get; private set; }
        public int[] First { get; private set; }
        public int Moves { get; private set; }
        public int Rank { get; private set; }
        public int Min { get; private set; }
        public int Max { get; private set; }
        public double Normal { get; private set; }
        public double Turbo { get { return Normal * 10; } }

        /// <summary>Compares tactics on the same layouts. Uses half of the cores so the game stays smooth.</summary>
        public static List<Standing> Calculate(IList<Tactic> plans, int n, CancellationToken token, Action<int> progress)
        {
            var results = new Standing[plans.Count];
            int done = 0;
            var options = new ParallelOptions { CancellationToken = token, MaxDegreeOfParallelism = Math.Max(1, Environment.ProcessorCount / 2) };
            try
            {
                Parallel.For(0, plans.Count, options, k =>
                {
                    var first = new int[31];
                    var hist = Simulation.Run(plans[k], n, token, first);
                    int moves = hist.Select((freq, i) => freq * i).Sum();
                    results[k] = new Standing
                    {
                        Plan = plans[k], Hist = hist, First = first, Moves = moves, Normal = moves / (double)n,
                        Min = Array.FindIndex(hist, x => x > 0), Max = Array.FindLastIndex(hist, x => x > 0)
                    };
                    int count = Interlocked.Increment(ref done);
                    if (progress != null) progress(count);
                });
            }
            catch (AggregateException ex) when (token.IsCancellationRequested) { throw new OperationCanceledException("Остановлено", ex, token); }
            var sorted = results.OrderBy(r => r.Moves).ToList();
            for (int i = 0; i < sorted.Count; i++)
                sorted[i].Rank = i > 0 && sorted[i].Moves == sorted[i - 1].Moves ? sorted[i - 1].Rank : i + 1;
            return sorted;
        }

        /// <summary>Adds generated schemes to the library and ranks everything together.</summary>
        public static List<Standing> Search(IEnumerable<Tactic> library, int extra, CancellationToken token, Action<int> progress)
        {
            var plans = library.ToList();
            var random = new Random(1741);
            for (int k = 0; k < extra; k++)
            {
                var t = new Tactic { Title = "Поиск " + (k + 1), Deep = true, Weight = new[] { 18, 30, 45, 65, 80, 100, 120, 150 }[k % 8], Immediate = false };
                if (k >= 8)
                {
                    t.Immediate = k % 2 == 0;
                    if (k >= 24) t.Policy = 1 + k % 3;
                    int used = 0;
                    foreach (int i in Enumerable.Range(0, 30).OrderBy(i => random.Next()))
                    {
                        int zone = Field.Around[i] | 1 << i;
                        if ((zone & used) != 0) continue;
                        t.Stages[0].Add(i);
                        used |= zone;
                        if (t.Stages[0].Count == 1 + k % 6) break;
                    }
                }
                string stem = t.Title;
                for (int s = 2; plans.Any(p => Library.Same(p.Title, t.Title)); s++) t.Title = stem + "-" + s;
                plans.Add(t);
            }
            return Calculate(plans, Field.LayoutCount, token, progress);
        }
    }
}
