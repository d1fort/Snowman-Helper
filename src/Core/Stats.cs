using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;

namespace SnowmanHelper
{
    public sealed class Achievement
    {
        public string Icon, Title, Text;
        public int Have, Need;
        public bool Done { get { return Have >= Need; } }
    }

    /// <summary>Everything that is calculated from closed Turbo cards.</summary>
    public static class Stats
    {
        static readonly int Corners = 1 << 0 | 1 << 5 | 1 << 24 | 1 << 29;

        public static bool Adjacent(int mask)
        {
            for (int i = 0; i < Field.Cells; i++)
                if ((mask & 1 << i) != 0 && (mask & Field.Around[i]) != 0) return true;
            return false;
        }

        public static int Streak(IEnumerable<Round> rounds, Func<int, bool> match)
        {
            int best = 0, run = 0;
            foreach (var r in rounds) { run = match(r.Moves()) ? run + 1 : 0; best = Math.Max(best, run); }
            return best;
        }

        public static string Follow(IEnumerable<Round> source)
        {
            var frames = source.SelectMany(r => r.Steps).Where(f => f.Displayed && f.Move >= 0 && f.Advice >= 0).ToArray();
            if (frames.Length == 0) return "Нет подтверждённых подсказок";
            int same = frames.Count(f => f.Move == f.Advice);
            return "По совету  " + same + " из " + frames.Length + "  (" + ((double)same / frames.Length).ToString("P0") + ")";
        }

        public static string Describe(Round[] a)
        {
            if (a.Length == 0) return "За этот период нет завершённых карточек Турбовика.";
            double tracked = 0;
            foreach (var round in a)
                for (int i = 1; i < round.Steps.Count; i++)
                {
                    double d = (round.Steps[i].Seen - round.Steps[i - 1].Seen).TotalSeconds;
                    if (d > 0 && d <= 120) tracked += d;
                }
            var masks = a.Select(r => r.Mask()).ToArray();
            return string.Format("Карточек  {0}   ·   угольков  {1:N0}   ·   среднее  {2:F2}   ·   рекорд  {3} ход.   ·   {4:F1} мин.\n" +
                "С соседними кейсами  {5:P1}   ·   с кейсом в углу  {6:P1}   ·   повторных полей  {7}",
                a.Length, a.Sum(r => 10 * r.Moves()), a.Average(r => 10 * r.Moves()), a.Min(r => r.Moves()), tracked / 60,
                masks.Count(Adjacent) / (double)a.Length, masks.Count(m => (m & Corners) != 0) / (double)a.Length,
                masks.Length - masks.Distinct().Count());
        }

        public static string Records(Round[] a)
        {
            if (a.Length == 0) return "Заверши карточку Турбовика для первого отчёта.";
            var best = a.OrderBy(r => r.Moves()).First();
            var times = a.Select(FullTime).Where(t => t.HasValue).Select(t => t.Value).ToArray();
            var first = a.Where(r => r.Steps.Count == r.Moves()).Select(r => r.Steps.FindIndex(f => f.Cells.Any(Field.IsCase)) + 1)
                .Where(i => i > 0).ToArray();
            return "Лучшая карточка  " + best.Moves() * 10 + " уг.  ·  " + best.Time.ToString("dd.MM.yyyy HH:mm") + "  ·  " + best.Strategy() +
                "\nСамая дорогая  " + a.Max(r => r.Moves()) * 10 + " уг.\nИдеальных за 4 хода  " + a.Count(r => r.Moves() == 4) +
                "\n\nСерия до 10 ходов включительно  " + Streak(a, x => x <= 10) + "\nСерия от 15 ходов  " + Streak(a, x => x >= 15) +
                "\nПервый кейс в среднем на ходу  " + (first.Length == 0 ? "—" : first.Average().ToString("F2")) +
                "\n\nОт первого до последнего хода  " + (times.Length == 0 ? "нет полных записей" :
                    times.Average().ToString("F1") + " с  ·  рекорд " + times.Min().ToString("F1") + " с  ·  карт " + times.Length) +
                "\n" + Follow(a);
        }

        /// <summary>Seconds between the first and the last move, or null when a step was missed or a pause was too long.</summary>
        static double? FullTime(Round r)
        {
            if (r.Steps.Count != r.Moves() || r.Steps.Count < 2 || r.Steps.Any(f => f.Seen == DateTime.MinValue)) return null;
            double sum = 0;
            for (int i = 1; i < r.Steps.Count; i++)
            {
                double d = (r.Steps[i].Seen - r.Steps[i - 1].Seen).TotalSeconds;
                if (d < 0 || d > 120) return null;
                sum += d;
            }
            return sum;
        }

        /// <summary>Share of the model's cards that cost more moves than this one.</summary>
        public static double Luck(int[] hist, int moves) { return hist.Skip(moves + 1).Sum() / (double)hist.Sum(); }

        public static string Medal(int moves)
        {
            return moves <= 4 ? "Идеально" : moves <= 7 ? "Золото" : moves <= 10 ? "Серебро" : moves <= 13 ? "Бронза" : "Закрыто";
        }

        /// <param name="closed">Closed cards in chronological order.</param>
        public static Achievement[] Achievements(Round[] closed)
        {
            Func<Func<Round, bool>, int> count = f => closed.Count(f);
            Func<string, string, string, int, int, Achievement> make = (icon, title, text, have, need) =>
                new Achievement { Icon = icon, Title = title, Text = text, Have = Math.Min(have, need), Need = need };
            int best = closed.GroupBy(r => r.Time.Date).Select(g => g.Count()).DefaultIfEmpty(0).Max();
            int trust = closed.Count(r => r.Steps.Count == r.Moves() && r.Steps.All(f => f.Displayed && f.Move == f.Advice));
            return new[]
            {
                make("❄", "Первый снег", "Закрыть карточку Турбовика", closed.Length, 1),
                make("⛄", "Снежная лавина", "Закрыть 50 карточек", closed.Length, 50),
                make("♛", "Повелитель зимы", "Закрыть 250 карточек", closed.Length, 250),
                make("◆", "Чистая работа", "Карточка за 7 ходов или меньше", count(r => r.Moves() <= 7), 1),
                make("★", "Рентген", "Четыре кейса за четыре хода", count(r => r.Moves() == 4), 1),
                make("♨", "Горячая серия", "5 карточек подряд до 10 ходов", Streak(closed, m => m <= 10), 5),
                make("⚡", "Блиц", "Карточка быстрее 25 секунд", count(r => FullTime(r) <= 25), 1),
                make("♟", "Верный план", "10 карточек точно по советам", trust, 10),
                make("☾", "Марафон", "20 карточек за один день", best, 20),
                make("▦", "Угловой", "Карточка с тремя кейсами в углах", count(r => Field.Bits((uint)(r.Mask() & Corners)) >= 3), 1),
                make("∞", "Везёт же", "Четыре кейса вплотную друг к другу", count(r => Connected(r.Mask())), 1),
                make("☄", "Не сдался", "Закрыть карточку за 20 ходов и больше", count(r => r.Moves() >= 20), 1)
            };
        }

        static bool Connected(int mask)
        {
            int seen = mask & -mask;
            for (int step = 0; step < Field.Cases; step++)
                for (int i = 0; i < Field.Cells; i++)
                    if ((seen & 1 << i) != 0) seen |= Field.Around[i] & mask;
            return seen == mask;
        }

        public static void ExportCsv(string path, IEnumerable<Round> source)
        {
            // The leading space stops spreadsheets from treating a tactic name as a formula.
            Func<string, string> quote = s => "\"" + (" " + s).Replace("\"", "\"\"").Replace("\n", " ").Replace("\r", " ") + "\"";
            using (var w = new StreamWriter(path, false, new UTF8Encoding(true)))
            {
                w.WriteLine("Дата;Тактика;Ходы;Угольки;Кейсы;Ходы по кадрам");
                foreach (var r in source)
                    w.WriteLine("{0:yyyy-MM-dd HH:mm:ss};{1};{2};{3};{4};{5}", r.Time, quote(r.Strategy()), r.Moves(), 10 * r.Moves(),
                        quote(string.Join(" ", Enumerable.Range(0, Field.Cells).Where(i => Field.IsCase(r.Last()[i])).Select(Field.Name))),
                        quote(string.Join(" ", r.Steps.Select(f => f.Move < 0 ? "?" : Field.Name(f.Move)))));
            }
        }
    }
}
