using System;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace SnowmanHelper
{
    public sealed class Tactic
    {
        public const int BookPolicy = 6;
        public static readonly string[] Policies =
        {
            "Стандартный расчёт с весом информации", "Экономная · ценность информации", "Агрессивная · шанс кейса",
            "Сбалансированная · учёт худшего исхода", "Два хода вперёд", "Адаптивная · смена алгоритма",
            "Умная · дерево решений"
        };

        public string Title { get; set; }
        public List<List<int>> Stages { get; set; }
        public bool Immediate { get; set; }
        public bool Sure { get; set; }
        public bool Skip { get; set; }
        public bool Deep { get; set; }
        public int Weight { get; set; }
        public string Folder { get; set; }
        public string Author { get; set; }
        public string Notes { get; set; }
        public bool Favorite { get; set; }
        public int Policy { get; set; }
        public int Threshold { get; set; }
        public int JumpCases { get; set; }
        public int JumpStage { get; set; }
        public bool Probability { get; set; }

        public Tactic()
        {
            Stages = new List<List<int>> { new List<int>() };
            Immediate = Sure = Skip = true;
        }

        public Tactic Copy()
        {
            var t = (Tactic)MemberwiseClone();
            t.Stages = Stages.Select(s => s.ToList()).ToList();
            return t;
        }

        public bool SameAs(Tactic other) { return other != null && Storage.Serialize(this) == Storage.Serialize(other); }

        public void Validate()
        {
            if (Policy < 0 || Policy > BookPolicy || Threshold < 0 || Threshold > 100 || JumpCases < 0 || JumpCases > 3 ||
                JumpStage < 0 || JumpStage > 30 || (Folder ?? "").Length > 25 || (Author ?? "").Length > 32 || (Notes ?? "").Length > 240)
                throw new InvalidDataException("Проверь правила и описание.");
            if (Weight < 0 || Weight > 150 || string.IsNullOrWhiteSpace(Title) || Title.Length > 24 || Title.Any(char.IsControl) ||
                Stages == null || Stages.Count < 1 || Stages.Count > 30 || Stages.Any(s => s == null || s.Count > 30))
                throw new InvalidDataException("Проверь название (1–24 символа) и этапы.");
            var cells = Stages.SelectMany(s => s).ToArray();
            if (cells.Any(i => i < 0 || i >= 30) || cells.Distinct().Count() != cells.Length)
                throw new InvalidDataException("Клетки вне поля или повторяются.");
        }

        public void Transform(Func<int, int> map)
        {
            foreach (var stage in Stages) for (int i = 0; i < stage.Count; i++) stage[i] = map(stage[i]);
        }

        public string Pack()
        {
            Validate();
            using (var m = new MemoryStream())
            {
                using (var zip = new DeflateStream(m, CompressionMode.Compress, true))
                {
                    var b = Encoding.UTF8.GetBytes(Storage.Serialize(this));
                    zip.Write(b, 0, b.Length);
                }
                return "SH2-" + Convert.ToBase64String(m.ToArray());
            }
        }

        public static Tactic Unpack(string code)
        {
            if (code == null || code.Length > 8192 || !code.StartsWith("SH2-")) throw new InvalidDataException("Нужен код SH2.");
            using (var m = new MemoryStream(Convert.FromBase64String(code.Substring(4))))
            using (var zip = new DeflateStream(m, CompressionMode.Decompress))
            using (var data = new MemoryStream())
            {
                var buffer = new byte[1024];
                int n;
                while ((n = zip.Read(buffer, 0, buffer.Length)) > 0)
                {
                    if (data.Length + n > 16384) throw new InvalidDataException("Код слишком длинный.");
                    data.Write(buffer, 0, n);
                }
                var t = Storage.Deserialize<Tactic>(Encoding.UTF8.GetString(data.ToArray()));
                if (t == null) throw new InvalidDataException("Код повреждён.");
                t.Validate();
                return t;
            }
        }

        public override string ToString()
        {
            return (Favorite ? "★ " : "") + (string.IsNullOrWhiteSpace(Folder) ? "" : Folder + " / ") + Title;
        }
    }

    public sealed class Library
    {
        public const string Recommended = "Умная";
        /// <summary>Tactics of older versions and what replaces them.</summary>
        static readonly Dictionary<string, string> renamed = new Dictionary<string, string>
        {
            { "Сначала 6 точек", "Схема · A3 → B1" }, { "По вероятности", Recommended }, { "Умная 2.0", Recommended }, { "Агрессивная", Recommended },
            { "Сбалансированная", Recommended }, { "Умная 3.0", Recommended }, { "Умная 4.0", Recommended }
        };
        static readonly Tactic[] builtIn;
        static readonly string[] tips =
        {
            "Рекомендуем: самый низкий расход угольков", "Меняет расчёт по ситуации", "Оценивает полезность рамки",
            "Шесть точек по порядку, быстрый первый кейс"
        };

        public List<Tactic> Custom { get; set; }
        public string Active { get; set; }

        static Library()
        {
            var classic = new Tactic { Title = "Схема · A3 → B1" };
            classic.Stages[0].AddRange(new[] { 12, 1, 9, 17, 20, 28 });
            builtIn = new[]
            {
                new Tactic { Title = Recommended, Immediate = false, Policy = Tactic.BookPolicy, Deep = true },
                new Tactic { Title = "Адаптивная", Immediate = false, Policy = 5, Deep = true },
                new Tactic { Title = "Экономная", Immediate = false, Policy = 1, Weight = 150, Deep = true },
                classic
            };
        }

        public Library() { Custom = new List<Tactic>(); Active = Recommended; }

        public static Tactic[] Defaults() { return builtIn.Select(t => t.Copy()).ToArray(); }
        public static Tactic Best() { return builtIn[0].Copy(); }
        /// <summary>Built in now or in an older version.</summary>
        public static bool IsKnown(string title) { return IsBuiltIn(title) || renamed.ContainsKey(title) || title == "Умная 1.0"; }
        public static bool IsBuiltIn(string title) { return builtIn.Any(t => Same(t.Title, title)); }
        public static bool Same(string a, string b) { return string.Equals(a, b, StringComparison.OrdinalIgnoreCase); }
        public static string DefaultPath { get { return Path.Combine(Storage.Root, "tactics.json"); } }

        public static string Tip(Tactic t)
        {
            int i = Array.FindIndex(builtIn, p => p.Title == t.Title);
            return i >= 0 ? tips[i] : string.IsNullOrWhiteSpace(t.Notes) ? "Своя схема" : t.Notes;
        }

        public List<Tactic> All() { return Defaults().Concat(Custom).ToList(); }
        public Tactic Current() { return All().FirstOrDefault(t => t.Title == Active) ?? Best(); }

        /// <summary>Favourites first, then the recommended tactic, then folders.</summary>
        public List<Tactic> Sorted()
        {
            return All().OrderByDescending(t => t.Favorite).ThenByDescending(t => t.Title == Recommended).ThenBy(t => t.Folder).ToList();
        }

        public string Unique(string name)
        {
            var stem = name.Substring(0, Math.Min(19, name.Length));
            for (int i = 1; ; i++)
            {
                string s = stem + " " + i;
                if (!All().Any(t => Same(t.Title, s))) return s;
            }
        }

        /// <summary>
        /// Reads tactics one by one. Damaged data is skipped and the original file is copied aside,
        /// so the next save never destroys the user's work.
        /// </summary>
        public static Library Load(string path, out string warning)
        {
            warning = "";
            if (!File.Exists(path)) return new Library();
            Library lib;
            try { lib = Storage.Read<Library>(path); }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is InvalidDataException)
            {
                Log.Error("tactics", ex);
                warning = "Файл тактик повреждён. Исходник сохранён как " + Storage.Quarantine(path) + ".";
                return new Library();
            }
            var source = (lib.Custom ?? new List<Tactic>()).ToList();
            var good = new List<Tactic>();
            foreach (var t in source)
            {
                try
                {
                    if (t == null) throw new InvalidDataException("Пустая тактика.");
                    t.Validate();
                }
                catch (InvalidDataException ex) { Log.Error("tactic", ex); continue; }
                if (IsBuiltIn(t.Title) || good.Any(d => Same(d.Title, t.Title)))
                {
                    string old = t.Title;
                    int k = 0;
                    do t.Title = old.Substring(0, Math.Min(old.Length, 18)) + " " + ++k;
                    while (IsBuiltIn(t.Title) || source.Any(d => d != null && d != t && Same(d.Title, t.Title)));
                    if (lib.Active == old) lib.Active = t.Title;
                }
                good.Add(t);
            }
            lib.Custom = good;
            string now;
            if (lib.Active != null && !good.Any(t => t.Title == lib.Active) && renamed.TryGetValue(lib.Active, out now)) lib.Active = now;
            if (good.Count < source.Count)
                warning = "Не удалось прочитать тактик: " + (source.Count - good.Count) + ". Исходник сохранён как " + Storage.Quarantine(path) + ".";
            return lib;
        }

        public void Save(string path = null) { Storage.Write(path ?? DefaultPath, this); }
    }
}
