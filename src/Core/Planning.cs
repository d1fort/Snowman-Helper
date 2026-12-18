using System;
using System.Collections.Generic;
using System.Linq;

namespace SnowmanHelper
{
    /// <summary>
    /// Every strategy pays for the same four cases, so the objective is the number of misses.
    /// Only reachable subsets are memoized: an opened cell can never split its subset again.
    /// </summary>
    public sealed class Planning
    {
        public const int MaxPool = 32;

        readonly int[] order;
        readonly uint[,] parts = new uint[Field.Cells, 4];
        readonly Dictionary<uint, int> costs = new Dictionary<uint, int>();
        int choice = -1;

        Planning(List<int> pool, int[] cells)
        {
            order = cells;
            foreach (int i in cells)
                for (int j = 0; j < pool.Count; j++) parts[i, Field.Outcome(pool[j], i)] |= 1u << j;
        }

        int Cost(uint set)
        {
            if ((set & set - 1) == 0) return 0;
            int saved;
            if (costs.TryGetValue(set, out saved)) return saved;
            int low = int.MaxValue, move = -1;
            foreach (int i in order)
            {
                uint a = parts[i, 0] & set, b = parts[i, 1] & set, c = parts[i, 2] & set, d = parts[i, 3] & set;
                if (a == set || b == set || c == set || d == set) continue;
                int score = Field.Bits(a | b);
                if (score >= low) continue;
                score += Cost(a) + Cost(b) + Cost(c) + Cost(d);
                if (score < low) { low = score; move = i; }
            }
            choice = move;
            costs[set] = low;
            return low;
        }

        /// <summary>Optimal move when at most 32 layouts remain.</summary>
        public static int Exact(List<int> pool, int[] cells)
        {
            int misses;
            return Exact(pool, cells, out misses);
        }

        /// <param name="misses">Total misses over all layouts of the pool.</param>
        public static int Exact(List<int> pool, int[] cells, out int misses)
        {
            var plan = new Planning(pool, cells);
            misses = plan.Cost(uint.MaxValue >> MaxPool - pool.Count);
            return plan.choice;
        }

        // Value of the next observation in bits, with a separate reward for a case.
        static double Value(int a, int b, int c, int d, int n, double[] logs)
        {
            return n == 0 ? 0 : c + d + .8 * (logs[n] - logs[a] - logs[b] - logs[c] - logs[d]);
        }

        static double[] Logs(int n)
        {
            var logs = new double[n + 1];
            for (int j = 1; j <= n; j++) logs[j] = j * Math.Log(j, 2);
            return logs;
        }

        /// <summary>Cells ordered by the value of opening them next.</summary>
        public static int[] Promising(int[] cells, int[,] outcomes, int total)
        {
            var logs = Logs(total);
            return cells.OrderByDescending(i =>
                Value(outcomes[i, 0], outcomes[i, 1], outcomes[i, 2], outcomes[i, 3], total, logs)).ToArray();
        }

        /// <summary>Compares the five most promising cells together with the best reply to every outcome.</summary>
        public static int Two(List<int> pool, int[] cells, int[,] outcomes)
        {
            int n = pool.Count, move = -1;
            var logs = Logs(n);
            Func<int, double> now = i => Value(outcomes[i, 0], outcomes[i, 1], outcomes[i, 2], outcomes[i, 3], n, logs);
            double high = -1;
            var counts = new int[480];
            foreach (int i in cells.OrderByDescending(now).Take(5))
            {
                double score = now(i);
                if (score <= 0) continue;
                Array.Clear(counts, 0, counts.Length);
                foreach (int m in pool)
                {
                    int offset = Field.Outcome(m, i) * 120;
                    foreach (int k in cells) if (k != i) counts[offset + 4 * k + Field.Outcome(m, k)]++;
                }
                for (int r = 0; r < 4; r++)
                {
                    double next = 0;
                    foreach (int k in cells)
                    {
                        if (k == i) continue;
                        int p = r * 120 + k * 4;
                        next = Math.Max(next, Value(counts[p], counts[p + 1], counts[p + 2], counts[p + 3], outcomes[i, r], logs));
                    }
                    score += .85 * next;
                }
                if (score > high + 1e-8) { high = score; move = i; }
            }
            return move;
        }
    }
}
