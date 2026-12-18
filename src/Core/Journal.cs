using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace SnowmanHelper
{
    public sealed class Frame
    {
        public int[] Cells { get; set; }
        public string Plan { get; set; }
        public bool Displayed { get; set; }
        public string SessionId { get; set; }
        public int Paid { get; set; }
        public int Advice { get; set; }
        public int Move { get; set; }
        public DateTime Seen { get; set; }
    }

    public sealed class Round
    {
        public Tactic Rules { get; set; }
        public string Id { get; set; }
        public DateTime Time { get; set; }
        public List<Frame> Steps { get; set; }
        public bool Complete { get; set; }
        public bool Estimated { get; set; }
        /// <summary>1 Snowman, 0 and 2 Turbo. Records of older versions have no mode.</summary>
        public int Mode { get; set; }
        /// <summary>
        /// Colours of thirty cells: background * 3 + border, where 0 is grey, 1 red and 2 gold. A dot means a closed cell.
        /// The game opens the whole field after the fourth case, so a finished card usually has all of them.
        /// </summary>
        public string Tones { get; set; }

        public Round() { Steps = new List<Frame>(); Id = Guid.NewGuid().ToString("N"); }

        // Methods instead of properties keep the saved JSON identical to 2.x.
        public int[] Last() { return Steps[Steps.Count - 1].Cells; }
        public int Moves() { return Last().Count(x => x != 0); }
        public int Mask() { return Enumerable.Range(0, Field.Cells).Where(i => Field.IsCase(Last()[i])).Sum(i => 1 << i); }
        public string Strategy()
        {
            var a = Steps.Select(x => x.Plan).Distinct().ToArray();
            if (a.Length != 1) return "Разные тактики";
            // Version 2 had another tactic with the same name.
            if (a[0] == Library.Recommended && Rules != null && Rules.Policy != Tactic.BookPolicy) return "Умная 1.0";
            return a[0] == "Умная 4.0" ? Library.Recommended : a[0];
        }
        public int Price() { return Mode == 1 ? 1 : 10; }

        public override string ToString()
        {
            return Time.ToString("dd.MM HH:mm") + "   ·   " + Moves() + " ход.   ·   " +
                (Complete ? "✓" : Estimated ? "проверить" : "фрагмент");
        }
    }

    public sealed class RunInfo
    {
        public string Id = Guid.NewGuid().ToString("N");
        public DateTime Start = DateTime.Now;
        public bool Paused, Ended;
        public int Limit, Goal;
        public int? Initial;
        internal int Spent, Cards, Pending, ClosedCost;

        public void Count(Journal journal)
        {
            Spent = Cards = Pending = ClosedCost = 0;
            foreach (var r in journal.Items)
                foreach (var f in r.Steps)
                {
                    if (f.SessionId != Id) continue;
                    bool last = f == r.Steps[r.Steps.Count - 1];
                    if (r.Estimated && last) { Pending++; continue; }
                    Spent += f.Paid;
                    if (r.Complete && last) { Cards++; ClosedCost += 10 * r.Moves(); }
                }
        }

        public bool LimitReached() { return Limit > 0 && Spent >= Limit; }
        public bool GoalReached() { return Cards >= Goal; }

        public override string ToString()
        {
            return Start.ToString("dd.MM.yy HH:mm") + "   ·   " + Cards + " / " + Goal + " карт   ·   " + Spent + " уг.   ·   " +
                (Ended ? "завершена" : Paused ? "пауза" : "активна");
        }
    }

    public sealed class Sessions
    {
        readonly string path;
        public List<RunInfo> List = new List<RunInfo>();
        public string Error = "";
        public RunInfo Current { get { return List.FirstOrDefault(x => !x.Ended); } }
        public string ActiveId { get { return Current == null || Current.Paused ? null : Current.Id; } }

        public Sessions(string folder)
        {
            path = folder;
            if (path == null || !Directory.Exists(path)) return;
            foreach (var file in Directory.GetFiles(path, "*.json"))
            {
                try
                {
                    var x = Storage.Read<RunInfo>(file);
                    if (x.Id == Path.GetFileNameWithoutExtension(file)) List.Add(x);
                }
                catch (Exception ex) { Error = "Ошибка чтения сессий"; Log.Error("session", ex); }
            }
            List = List.OrderByDescending(x => x.Start).ToList();
        }

        public void Archive(string suffix)
        {
            if (path != null && Directory.Exists(path)) Directory.Move(path, path + suffix);
            List.Clear();
        }

        public void Save(RunInfo x)
        {
            if (path != null) Storage.Write(Path.Combine(path, x.Id + ".json"), x);
            if (!List.Contains(x)) List.Insert(0, x);
        }
    }

    /// <summary>History of one lottery mode: 1 Snowman, 2 Turbo.</summary>
    public sealed class Journal
    {
        readonly string path;
        readonly int kind;
        public List<Round> Items = new List<Round>();
        public Round Current;
        public readonly Sessions Runs;
        public string Error = "";

        public static string DefaultPath { get { return Path.Combine(Storage.Root, "Turbo"); } }
        public static string SnowmanPath { get { return Path.Combine(Storage.Root, "Snowman"); } }

        public Journal(string folder, int mode = 2)
        {
            path = folder;
            kind = mode;
            Runs = new Sessions(folder == null ? null : folder + "Sessions");
            Error = Runs.Error;
            if (path == null) return;
            try
            {
                if (Directory.Exists(path))
                    foreach (string file in Directory.GetFiles(path, "*.json"))
                    {
                        try
                        {
                            var r = Storage.Read<Round>(file);
                            if (r.Id != Path.GetFileNameWithoutExtension(file) || r.Steps == null || r.Steps.Count == 0 ||
                                r.Steps.Any(f => f == null || f.Cells == null || f.Cells.Length != Field.Cells || f.Cells.Any(c => c < 0 || c > 4)))
                                throw new InvalidDataException("Неверная запись партии.");
                            Items.Add(r);
                        }
                        catch (Exception ex) { Error = "Ошибка чтения истории"; Log.Error("round", ex); }
                    }
                Items = Items.OrderByDescending(x => x.Time).ToList();
                Current = Items.FirstOrDefault();
            }
            catch (Exception ex) { Error = "История недоступна"; Log.Error("journal", ex); }
        }

        public Round[] Closed() { return Items.Where(r => r.Complete).ToArray(); }

        public void Archive()
        {
            string suffix = "-archive-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            if (path != null && Directory.Exists(path)) Directory.Move(path, path + suffix);
            try { Runs.Archive(suffix); }
            catch
            {
                if (path != null && Directory.Exists(path + suffix)) Directory.Move(path + suffix, path);
                throw;
            }
            Items.Clear();
            Current = null;
            Error = "";
        }

        public void Store(Round r)
        {
            if (path == null) return;
            try { Storage.Write(Path.Combine(path, r.Id + ".json"), r); }
            catch (Exception ex) { Error = "Ошибка записи истории"; Log.Error("store", ex); }
        }

        /// <param name="mode">1 Snowman, 2 Turbo, 0 unknown (the whole field is open).</param>
        public void Observe(int[] b, int mode, Tactic t, int advice, bool displayed = false)
        {
            int opened = b.Count(x => x != 0), found = b.Count(Field.IsCase);
            if (mode != 0 && mode != kind || opened == 0) { Current = null; return; }
            if (Current != null && Current.Last().SequenceEqual(b)) return;
            if (mode == 0 && (Current == null || opened < 28)) return;

            // After the fourth case the game reveals every remaining cell at once.
            bool flood = opened == Field.Cells;
            if (Current != null && (Current.Complete || Current.Estimated) && flood) return;
            if (Current != null && Current.Last().Where((v, i) => v != 0 && v != b[i]).Any())
            {
                if (flood) return;
                Current = null;
            }
            if (Current == null)
            {
                if (flood || mode != kind || found >= Field.Cases) return;
                Current = new Round { Rules = t.Copy(), Mode = kind };
                Items.Insert(0, Current);
            }

            var r = Current;
            if (r.Complete || r.Estimated) return;
            var before = r.Steps.Count == 0 ? new int[Field.Cells] : r.Last();
            var changed = Enumerable.Range(0, Field.Cells).Where(i => before[i] == 0 && b[i] != 0).ToList();
            if (changed.Count == 0) return;
            if (found == Field.Cases && changed.Count > 1)
            {
                // The last move is known only approximately, the user confirms it later.
                if (before.Count(Field.IsCase) != 3) return;
                int k = changed.First(i => Field.IsCase(b[i]));
                int value = b[k];
                b = (int[])before.Clone();
                b[k] = value;
                changed = new List<int> { k };
                r.Estimated = true;
            }
            bool single = changed.Count == 1;
            r.Complete = found == Field.Cases && !r.Estimated;
            r.Time = DateTime.Now;
            if (r.Rules != null && !t.SameAs(r.Rules)) r.Rules = null;
            r.Steps.Add(new Frame
            {
                SessionId = Runs.ActiveId,
                Paid = changed.Count * r.Price(),
                Displayed = displayed && single && !r.Estimated && advice >= 0,
                Seen = r.Time,
                Cells = (int[])b.Clone(),
                Plan = t.Title,
                Move = single ? changed[0] : -1,
                Advice = single && (r.Steps.Count > 0 || opened == 1) ? advice : -1
            });
            Store(r);
        }

        /// <summary>Adds the colours seen on the screen to the current card, also after it was closed.</summary>
        public void Paint(int[] board, int[] tones)
        {
            var r = Current;
            if (r == null || r.Steps.Count == 0 || r.Last().Where((v, i) => v != 0 && v != board[i]).Any()) return;
            var old = r.Tones ?? new string('.', Field.Cells);
            var now = new string(Enumerable.Range(0, Field.Cells).Select(i => board[i] == 0 ? old[i] : (char)('0' + tones[i])).ToArray());
            if (now == r.Tones) return;
            r.Tones = now;
            Store(r);
        }
    }
}
