using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;

namespace SnowmanHelper
{
    /// <summary>Learned weights of the 27 405 layouts. The average weight is <see cref="Scale"/>.</summary>
    public sealed class Prior
    {
        public const int Scale = 1000;
        readonly Dictionary<int, int> weights;
        /// <summary>False keeps the decision tree for the first moves and uses the weights only at the end of a card.</summary>
        public readonly bool FromStart;

        public Prior(Dictionary<int, int> weights, bool fromStart) { this.weights = weights; FromStart = fromStart; }
        public Prior With(bool fromStart) { return new Prior(weights, fromStart); }
        public int Weight(int layout) { return weights[layout]; }
        public long Sum(IEnumerable<int> layouts) { return layouts.Sum(m => (long)weights[m]); }

        /// <summary>Average moves when layouts appear as often as the weights say.</summary>
        public double Mean(Dictionary<int, int> costs) { return costs.Sum(c => (double)c.Value * weights[c.Key]) / Sum(costs.Keys); }
    }

    /// <summary>
    /// Looks for patterns in finished cards and decides whether advice may rely on them.
    /// The evidence is a bet against "all layouts are equally likely": every model predicts each card from the
    /// previous ones only. If the field is really random, the capital ever exceeds 100 with a chance of at most 1%,
    /// so the result may be checked after every new card.
    /// </summary>
    public sealed class Insight
    {
        public sealed class Check { public string Name, Text; public double? Chance; public bool Found; }

        public const double Need = 100;
        const int Least = 30, Tests = 7;

        public int Cards { get; private set; }
        public int Players { get; private set; }
        public int Painted { get; private set; }
        public int[] Hits = new int[Field.Cells];
        public List<Check> Checks = new List<Check>();
        /// <summary>Capital of the bet. Values below one speak for a random field.</summary>
        public double Evidence { get; private set; }
        /// <summary>Null while nothing is proved or the weights would not save coal.</summary>
        public Prior Prior { get; private set; }
        /// <summary>Expected moves on the learned layouts without and with the weights.</summary>
        public double Before { get; private set; }
        public double After { get; private set; }

        static readonly int[] CellGroups = Enumerable.Range(0, Field.Cells).ToArray();
        static readonly int[] ZoneGroups = CellGroups.Select(i => 4 - Field.Bits((uint)Field.Around[i])).ToArray();
        /// <summary>Closed cells alternate between a question mark and a toy.</summary>
        static readonly int[] MarkGroups = CellGroups.Select(i => (i / 6 + i % 6) % 2).ToArray();
        static readonly Lazy<double[]> touching = new Lazy<double[]>(() =>
        {
            var pairs = Field.Layouts.Select(m => (double)Pairs(m)).ToArray();
            double mean = pairs.Average();
            // Mean, variance, then the number of layouts with 0, 1, 2… pairs.
            return new[] { mean, pairs.Average(p => (p - mean) * (p - mean)) }
                .Concat(Enumerable.Range(0, 5).Select(k => (double)pairs.Count(p => p == k))).ToArray();
        });

        /// <summary>Number of cases that touch each other by a side.</summary>
        public static int Pairs(int mask)
        {
            int n = 0;
            for (int i = 0; i < Field.Cells; i++) if ((mask >> i & 1) != 0) n += Field.Bits((uint)(mask & Field.Around[i]));
            return n / 2;
        }

        // ---- Learning ----

        /// <summary>A family of distributions over layouts. It starts uniform and moves slowly towards the data.</summary>
        abstract class Model
        {
            public double Log;
            protected int Seen;
            double norm = Field.LayoutCount;
            protected abstract double Raw(int mask);
            /// <summary>Sum of <see cref="Raw"/> over all layouts.</summary>
            protected abstract double Norm();
            protected abstract void Count(int mask);
            protected abstract void Fit();
            public void Add(int mask) { Seen++; Count(mask); Fit(); norm = Norm(); }
            /// <summary>How many times more likely the layout is than on a random field.</summary>
            public double Ratio(int mask) { return Raw(mask) / norm * Field.LayoutCount; }
        }

        sealed class Places : Model
        {
            readonly int[] group, size, hits;
            readonly double[] weight;
            readonly double caution;
            public Places(int[] group, double caution)
            {
                this.group = group;
                this.caution = caution;
                size = new int[group.Max() + 1];
                foreach (int g in group) size[g]++;
                hits = new int[size.Length];
                weight = size.Select(s => 1.0).ToArray();
            }
            protected override void Count(int mask) { for (int i = 0; i < Field.Cells; i++) if ((mask >> i & 1) != 0) hits[group[i]]++; }
            protected override void Fit()
            {
                for (int g = 0; g < size.Length; g++)
                {
                    double share = size[g] * Field.Cases / (double)Field.Cells;
                    weight[g] = (hits[g] + caution * share) / ((Seen + caution) * share);
                }
            }
            protected override double Raw(int mask)
            {
                double p = 1;
                for (int i = 0; i < Field.Cells; i++) if ((mask >> i & 1) != 0) p *= weight[group[i]];
                return p;
            }
            // Elementary symmetric polynomial: products of every four different cells.
            protected override double Norm()
            {
                var e = new double[Field.Cases + 1];
                e[0] = 1;
                foreach (int g in group) for (int k = Field.Cases; k > 0; k--) e[k] += e[k - 1] * weight[g];
                return e[Field.Cases];
            }
        }

        sealed class Touch : Model
        {
            int pairs;
            double factor = 1;
            protected override void Count(int mask) { pairs += Pairs(mask); }
            protected override void Fit() { factor = (pairs + 50 * touching.Value[0]) / ((Seen + 50) * touching.Value[0]); }
            protected override double Raw(int mask) { return Math.Pow(factor, Pairs(mask)); }
            protected override double Norm() { return touching.Value.Skip(2).Select((count, k) => count * Math.Pow(factor, k)).Sum(); }
        }

        void Learn(int[] masks, CancellationToken token)
        {
            var models = new Model[] { new Places(CellGroups, 150), new Places(ZoneGroups, 50), new Places(MarkGroups, 50), new Touch() };
            foreach (int mask in masks)
            {
                token.ThrowIfCancellationRequested();
                foreach (var m in models) { m.Log += Math.Log(m.Ratio(mask)); m.Add(mask); }
            }
            Evidence = models.Average(m => Math.Exp(Math.Min(300, m.Log)));
            if (Evidence < Need) return;

            // Every model counts as much as it has earned, the random field keeps its own share.
            double top = models.Max(m => m.Log);
            var parts = models.Select(m => Math.Exp(m.Log - top)).ToArray();
            double total = parts.Sum() + Math.Exp(-top);
            var weights = new Dictionary<int, int>(Field.LayoutCount);
            foreach (int layout in Field.Layouts)
            {
                double p = Math.Exp(-top);
                for (int k = 0; k < models.Length; k++) p += parts[k] * models[k].Ratio(layout);
                weights[layout] = Math.Max(1, (int)Math.Round(Prior.Scale * p / total));
            }

            // A real pattern can still be too weak to be worth other moves.
            var prior = new Prior(weights, false);
            var tactic = Library.Best();
            Func<Prior, double> price = use =>
            {
                var costs = new Dictionary<int, int>();
                Simulation.Run(tactic, Field.LayoutCount, token, null, costs, use);
                return prior.Mean(costs);
            };
            Before = After = price(null);
            foreach (bool start in new[] { false, true })
            {
                var candidate = prior.With(start);
                double cost = price(candidate);
                if (cost < After - 1e-9) { After = cost; Prior = candidate; }
            }
            if (After > Before * .998) { Prior = null; After = Before; }
        }

        // ---- Tests ----

        /// <summary>Upper tail of chi-square, Wilson and Hilferty.</summary>
        public static double ChiTail(double x, int k)
        {
            double v = 2.0 / (9 * k);
            return 1 - Normal((Math.Pow(Math.Max(0, x) / k, 1.0 / 3) - 1 + v) / Math.Sqrt(v));
        }

        /// <summary>Standard normal distribution function.</summary>
        public static double Normal(double z)
        {
            double t = 1 / (1 + .2316419 * Math.Abs(z));
            double tail = Math.Exp(-z * z / 2) / Math.Sqrt(2 * Math.PI) *
                t * (.319381530 + t * (-.356563782 + t * (1.781477937 + t * (-1.821255978 + t * 1.330274429))));
            return z > 0 ? 1 - tail : tail;
        }

        static double Both(double z) { return Math.Min(1, 2 * Normal(-Math.Abs(z))); }

        void Report(string name, string text, int sample, Func<double> chance)
        {
            var c = new Check { Name = name, Text = text };
            if (sample >= Least) { c.Chance = chance(); c.Found = c.Chance * Tests < .01; }
            Checks.Add(c);
        }

        double Chi(int[] group)
        {
            double sum = 0;
            for (int g = 0; g <= group.Max(); g++)
            {
                double expected = Cards * Field.Cases / (double)Field.Cells * group.Count(x => x == g);
                double d = CellGroups.Where(i => group[i] == g).Sum(i => Hits[i]) - expected;
                sum += d * d / expected;
            }
            // Four cases never share a cell, which makes the counts a little more even.
            return ChiTail(sum * 29 / 26, group.Max());
        }

        void Examine(Card[] cards, int[] masks)
        {
            int n = Cards;
            Func<Func<int, bool>, string> share = f => (CellGroups.Where(f).Sum(i => Hits[i]) / (4.0 * Math.Max(1, n))).ToString("P1");
            var order = CellGroups.OrderByDescending(i => Hits[i]).ToArray();
            Report("Отдельные клетки", "Чаще всего " + Field.Name(order[0]) + " (" + Hits[order[0]] + "), реже всего " + Field.Name(order[29]) + " (" + Hits[order[29]] +
                "), в среднем " + (n * 4 / 30.0).ToString("F1"), n, () => Chi(CellGroups));
            Report("Углы, края, середина", "Кейсов: углы " + share(i => ZoneGroups[i] == 2) + ", края " + share(i => ZoneGroups[i] == 1) + ", середина " +
                share(i => ZoneGroups[i] == 0) + ". При случайности 13,3%, 46,7%, 40%", n, () => Chi(ZoneGroups));
            Report("Значок на закрытой клетке", "Под «?» " + share(i => MarkGroups[i] == 0) + " кейсов, под игрушками " + share(i => MarkGroups[i] == 1) + ". При случайности поровну", n, () => Chi(MarkGroups));

            double pairs = masks.Sum(Pairs), mean = touching.Value[0];
            Report("Кейсы рядом друг с другом", "Соседних пар на карточку " + (pairs / Math.Max(1, n)).ToString("F2") + ", при случайности " + mean.ToString("F2"),
                n, () => Both((pairs - n * mean) / Math.Sqrt(n * touching.Value[1])));

            int links = 0, same = 0;
            foreach (var g in cards.Select((c, i) => new { c.Player, c.Mode, Mask = masks[i] }).GroupBy(x => x.Player + x.Mode))
            {
                var line = g.ToArray();
                for (int i = 1; i < line.Length; i++) { links++; same += Field.Bits((uint)(line[i].Mask & line[i - 1].Mask)); }
            }
            Report("Связь с прошлой карточкой", "На тех же местах " + ((double)same / Math.Max(1, links)).ToString("F2") + " кейса, при случайности 0,53",
                links, () => Both((same - links * 16 / 30.0) / Math.Sqrt(links * 4 * (4 / 30.0) * (26 / 30.0) * (26 / 29.0))));

            double twins = masks.GroupBy(m => m).Sum(g => g.Count() * (g.Count() - 1) / 2.0), expect = n * (n - 1) / 2.0 / Field.LayoutCount;
            Report("Повтор всей раскладки", "Одинаковых пар " + twins + ", при случайности около " + expect.ToString("F1"), n, () =>
            {
                double p = Math.Exp(-expect), sum = 0;
                for (int k = 0; k < twins; k++) { sum += p; p *= expect / (k + 1); }
                return Math.Max(0, 1 - sum);
            });

            // Within a card the number of red items next to a case is hypergeometric.
            double near = 0, want = 0, spread = 0;
            for (int c = 0; c < cards.Length; c++)
            {
                var tones = Full(cards[c]);
                if (tones == null) continue;
                Painted++;
                var items = CellGroups.Where(i => (masks[c] >> i & 1) == 0).ToArray();
                int red = items.Count(i => tones[i] / 3 == 1), around = items.Count(i => (Field.Around[i] & masks[c]) != 0);
                near += items.Count(i => tones[i] / 3 == 1 && (Field.Around[i] & masks[c]) != 0);
                want += red * around / 26.0;
                spread += red * (around / 26.0) * (1 - around / 26.0) * (26 - red) / 25.0;
            }
            Report("Красные предметы у кейсов", "Рядом с кейсами красных " + near + ", при случайности " + want.ToString("F1") + ". Полных полей с цветами: " + Painted,
                spread > 0 ? Painted : 0, () => Both((near - want) / Math.Sqrt(spread)));
        }

        /// <summary>Colours of a completely opened field, or null. Every border must match the best neighbour.</summary>
        public static int[] Full(Card card)
        {
            if (card.Tones == null || card.Tones.Contains('.')) return null;
            var t = card.Tones.Select(c => c - '0').ToArray();
            int mask = card.Mask();
            for (int i = 0; i < Field.Cells; i++)
            {
                int best = CellGroups.Where(j => (Field.Around[i] >> j & 1) != 0).Max(j => t[j] / 3);
                if (t[i] % 3 != best || t[i] / 3 == 2 != ((mask >> i & 1) != 0)) return null;
            }
            return t;
        }

        public static Insight Study(IEnumerable<Card> source, CancellationToken token)
        {
            var cards = source.GroupBy(c => c.Id).Select(g => g.First()).OrderBy(c => c.Time, StringComparer.Ordinal).ThenBy(c => c.Id, StringComparer.Ordinal).ToArray();
            var masks = cards.Select(c => c.Mask()).ToArray();
            var x = new Insight { Cards = cards.Length, Players = cards.Select(c => c.Player).Distinct().Count(), Evidence = 1 };
            foreach (int m in masks) for (int i = 0; i < Field.Cells; i++) x.Hits[i] += m >> i & 1;
            x.Examine(cards, masks);
            if (cards.Length > 0) x.Learn(masks, token);
            return x;
        }

        /// <summary>What the cards mean for the advice, in plain words.</summary>
        public string Verdict()
        {
            if (Cards < Least) return "Пока карточек мало, для проверок нужно хотя бы " + Least + ", а для надёжного вывода — сотни. Подсказки считаются как обычно.";
            string gain = "с " + (Before * 10).ToString("F1") + " до " + (After * 10).ToString("F1") + " уголька за карточку Турбовика";
            if (Prior != null) return "Найдена закономерность, и она помогает: «" + Library.Recommended + "» учитывает её, ожидаемый расход снижается " + gain + ".";
            if (Evidence >= Need) return "Кейсы лежат не совсем случайно, но разница слишком мала, чтобы экономить угольки. Подсказки не меняются.";
            return Checks.Any(c => c.Found)
                ? "Есть зацепка, но для подсказок её пока мало. Собери ещё карточки и пришли файл автору."
                : "Закономерности не видно: кейсы лежат как при случайной раскладке. Подсказки не меняются, и это правильно.";
        }
    }
}
