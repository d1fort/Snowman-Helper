using System;
using System.Collections.Generic;
using System.Linq;

namespace SnowmanHelper
{
    /// <summary>Cell codes: 0 hidden, 1 item, 2 item + amber border, 3 case, 4 case + amber border.</summary>
    public static class Field
    {
        public const int Cells = 30, Cases = 4, LayoutCount = 27405;

        /// <summary>Bit mask of the orthogonal neighbours of every cell.</summary>
        public static readonly int[] Around = new int[Cells];

        /// <summary>All ways to place four cases on thirty cells.</summary>
        public static readonly List<int> Layouts = new List<int>(LayoutCount);

        static Field()
        {
            for (int i = 0; i < Cells; i++)
                for (int j = 0; j < Cells; j++)
                    if (Math.Abs(i / 6 - j / 6) + Math.Abs(i % 6 - j % 6) == 1) Around[i] |= 1 << j;
            for (int a = 0; a < 27; a++)
                for (int b = a + 1; b < 28; b++)
                    for (int c = b + 1; c < 29; c++)
                        for (int d = c + 1; d < 30; d++)
                            Layouts.Add(1 << a | 1 << b | 1 << c | 1 << d);
        }

        public static string Name(int cell) { return "" + (char)('A' + cell % 6) + (1 + cell / 6); }
        public static bool IsCase(int code) { return code >= 3; }
        public static bool HasBorder(int code) { return code > 0 && code % 2 == 0; }

        /// <summary>0 item, 1 item + border, 2 case, 3 case + border. Cell code is this value plus one.</summary>
        public static int Outcome(int layout, int cell)
        {
            return (layout >> cell & 1) * 2 + ((layout & Around[cell]) == 0 ? 0 : 1);
        }

        public static int Bits(uint set)
        {
            int n = 0;
            while (set != 0) { set &= set - 1; n++; }
            return n;
        }

        /// <summary>Layouts that agree with everything opened so far.</summary>
        public static List<int> Compatible(int[] board)
        {
            return Layouts.FindAll(m =>
            {
                for (int i = 0; i < Cells; i++)
                    if (board[i] != 0 && Outcome(m, i) + 1 != board[i]) return false;
                return true;
            });
        }
    }

    /// <summary>Chooses the next cell for a board and a tactic.</summary>
    public sealed class Solver
    {
        static readonly int[] Order = new[] { 9, 20, 1, 12, 17, 28 }.Concat(Enumerable.Range(0, Field.Cells)).Distinct().ToArray();

        public readonly int[] Hits = new int[Field.Cells];
        public readonly int[,] Outcomes = new int[Field.Cells, 4];
        /// <summary>Sum of the weights of the remaining layouts. Without learned weights it is their number.</summary>
        public int Total { get; private set; }
        public int Count { get; private set; }
        public int Found { get; private set; }
        public int Best { get; private set; } = -1;
        public string Reason { get; private set; } = "";

        public double Share(int cell) { return Total == 0 ? 0 : (double)Hits[cell] / Total; }

        public string Chance(int cell)
        {
            if (Hits[cell] == 0) return "0%";
            if (Hits[cell] == Total) return "100%";
            return Math.Max(1, Math.Min(99, Math.Round(Hits[cell] * 100.0 / Total))) + "%";
        }

        void Choose(int cell, string reason) { Best = cell; Reason = reason; }

        public Solver(int[] board, Tactic plan, List<int> pool = null, int exclude = 0, Prior prior = null)
        {
            int open = 0, cases = 0, forbidden = 0;
            var amber = new List<int>();
            for (int i = 0; i < Field.Cells; i++)
            {
                if (board[i] == 0) continue;
                open |= 1 << i;
                if (Field.IsCase(board[i])) { cases |= 1 << i; Found++; }
                if (Field.HasBorder(board[i])) amber.Add(Field.Around[i]);
                else forbidden |= Field.Around[i];
            }

            bool advanced = plan.Policy >= 4 && !plan.Probability;
            var remaining = new List<int>();
            foreach (int m in pool ?? Field.Layouts)
            {
                if ((m & open) != cases || (m & forbidden) != 0) continue;
                bool valid = true;
                foreach (int mask in amber) if ((m & mask) == 0) { valid = false; break; }
                if (!valid) continue;
                int weight = prior == null ? 1 : prior.Weight(m);
                Total += weight;
                Count++;
                if (advanced || Count <= 9) remaining.Add(m);
                for (int i = 0; i < Field.Cells; i++)
                    if (board[i] == 0) Outcomes[i, Field.Outcome(m, i)] += weight;
            }
            for (int i = 0; i < Field.Cells; i++) Hits[i] = Outcomes[i, 2] + Outcomes[i, 3];
            if (Total == 0 || Found == Field.Cases) return;

            var order = Order.Where(i => board[i] == 0 && (exclude & 1 << i) == 0).ToArray();
            if (order.Length == 0) return;

            int sure = -1;
            foreach (int i in order) if (Hits[i] == Total) { sure = i; break; }
            if (plan.Sure && sure >= 0) { Choose(sure, "Кейс во всех вариантах"); return; }

            if (plan.Immediate && SearchBorder(board, order, cases)) return;

            if (plan.Threshold > 0)
            {
                int top = order.OrderByDescending(i => Hits[i]).First();
                if (100 * Hits[top] >= plan.Threshold * Total) { Choose(top, "Шанс от " + plan.Threshold + "%"); return; }
            }

            if (FollowStages(board, plan, exclude)) return;

            if (advanced && Count > 1)
            {
                bool book = plan.Policy == Tactic.BookPolicy;
                if (exclude == 0 && book && (prior == null || !prior.FromStart))
                {
                    int move = Book.Find(board);
                    if (move >= 0) { Choose(move, "Дерево решений"); return; }
                }
                if (exclude == 0 && plan.Deep && Count <= (book ? Book.ExactLimit : 18))
                {
                    Choose(Planning.Exact(remaining, order, prior), "Расчёт до конца");
                    return;
                }
                if (Count <= (plan.Policy == 5 ? 300 : 1500))
                {
                    int move = Planning.Two(remaining, order, Outcomes, prior);
                    if (move >= 0) { Choose(move, "На два хода вперёд"); return; }
                }
            }
            if (exclude == 0 && plan.Deep && !plan.Probability && Count > 1 && Count <= 9)
            {
                Choose(Planning.Exact(remaining, order, prior), "Расчёт до конца");
                return;
            }
            PickByScore(plan, order, sure);
        }

        /// <summary>An amber border without a neighbouring open case still needs its case.</summary>
        bool SearchBorder(int[] board, int[] order, int cases)
        {
            int nearby = 0;
            for (int j = 0; j < Field.Cells; j++)
                if (Field.HasBorder(board[j]) && (Field.Around[j] & cases) == 0) nearby |= Field.Around[j];
            if (nearby == 0) return false;
            int best = order.Where(i => (nearby & 1 << i) != 0 && Hits[i] > 0)
                .OrderByDescending(i => Hits[i]).DefaultIfEmpty(-1).First();
            if (best < 0) return false;
            int clue = Enumerable.Range(0, Field.Cells).First(j => Field.HasBorder(board[j]) &&
                (Field.Around[j] & cases) == 0 && (Field.Around[j] & 1 << best) != 0);
            Choose(best, "Поиск рядом с " + Field.Name(clue));
            return true;
        }

        bool FollowStages(int[] board, Tactic plan, int exclude)
        {
            int first = plan.JumpCases > 0 && Found >= plan.JumpCases
                ? (plan.JumpStage == 0 ? plan.Stages.Count : plan.JumpStage - 1) : 0;
            for (int p = first; p < plan.Stages.Count; p++)
            {
                var stage = plan.Stages[p];
                for (int j = 0; j < stage.Count; j++)
                {
                    int i = stage[j];
                    if (board[i] != 0 || (exclude & 1 << i) != 0) continue;
                    // A zero-chance cell can still reveal useful information.
                    if (plan.Skip && Hits[i] == 0 && (Outcomes[i, 0] == Total || Outcomes[i, 1] == Total)) continue;
                    Choose(i, "Этап " + (p + 1) + "  ·  ход " + (j + 1) + " из " + stage.Count);
                    return true;
                }
            }
            return false;
        }

        void PickByScore(Tactic plan, int[] order, int sure)
        {
            bool informed = plan.Policy == 1 || plan.Policy == 4 || plan.Policy == Tactic.BookPolicy || plan.Policy == 5 && Found > 0;
            double maximum = -1;
            foreach (int i in order)
            {
                if (Hits[i] == 0 && (plan.Policy != 1 || plan.Probability)) continue;
                double gain = 1, worst = 0, entropy = 0;
                for (int k = 0; k < 4; k++)
                {
                    double p = (double)Outcomes[i, k] / Total;
                    gain -= p * p;
                    worst = Math.Max(worst, p);
                    if (p > 0) entropy -= p * Math.Log(p, 2);
                }
                double hit = (double)Hits[i] / Total, score;
                if (Hits[i] == Total) score = 2;
                else if (plan.Probability) score = hit;
                else if (informed) score = hit + entropy * .5;
                else if (plan.Policy == 2) score = hit + .000001 * gain;
                else if (plan.Policy == 3 || plan.Policy == 5) score = hit + .65 * gain + .35 * (1 - worst);
                else score = hit + (plan.Weight == 0 ? .18 : plan.Weight / 100.0) * gain;
                if (score > maximum + 1e-9) { maximum = score; Best = i; }
            }
            if (Best < 0) return;
            Reason = Best == sure ? "Кейс во всех вариантах" : plan.Probability ? "Максимальный шанс" :
                plan.Policy == 5 ? (Found == 0 ? "Баланс на старте" : "Поиск информации") :
                plan.Policy == 4 || plan.Policy == Tactic.BookPolicy ? "Поиск информации" : "Умный выбор";
        }
    }
}
