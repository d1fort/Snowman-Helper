using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;

namespace SnowmanHelper
{
    /// <summary>
    /// One finished card in the form that players exchange. It has no names and no screenshots:
    /// only the moves, the colours and a random code of the installation.
    /// </summary>
    public sealed class Card
    {
        public string Id { get; set; }
        public string Player { get; set; }
        /// <summary>1 Snowman, 2 Turbo.</summary>
        public int Mode { get; set; }
        /// <summary>UTC, minutes.</summary>
        public string Time { get; set; }
        public string Plan { get; set; }
        /// <summary>"A3:1 B1:4": cell and its code. Cells that appeared in one frame are joined by a plus.</summary>
        public string Moves { get; set; }
        /// <summary>See <see cref="Round.Tones"/>.</summary>
        public string Tones { get; set; }
        /// <summary>False when the last move was restored from the opened field.</summary>
        public bool Exact { get; set; }

        const string TimeFormat = "yyyy-MM-ddTHH:mm";

        public DateTime When() { return DateTime.ParseExact(Time, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal); }

        /// <summary>Cells opened frame by frame.</summary>
        public List<List<KeyValuePair<int, int>>> Frames()
        {
            return Moves.Split(' ').Select(f => f.Split('+').Select(m =>
            {
                if (m.Length != 4 || m[0] < 'A' || m[0] > 'F' || m[1] < '1' || m[1] > '5' || m[2] != ':' || m[3] < '1' || m[3] > '4')
                    throw new InvalidDataException("Неверная запись хода.");
                return new KeyValuePair<int, int>(m[0] - 'A' + 6 * (m[1] - '1'), m[3] - '0');
            }).ToList()).ToList();
        }

        public int[] Board()
        {
            var b = new int[Field.Cells];
            foreach (var m in Frames().SelectMany(f => f))
            {
                if (b[m.Key] != 0) throw new InvalidDataException("Клетка открыта дважды.");
                b[m.Key] = m.Value;
            }
            return b;
        }

        public int Mask()
        {
            var b = Board();
            return Enumerable.Range(0, Field.Cells).Where(i => Field.IsCase(b[i])).Sum(i => 1 << i);
        }

        /// <summary>Rejects everything that could not have happened in the game.</summary>
        public void Validate()
        {
            Func<string, bool> code = s => s != null && s.Length == 32 && s.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f');
            if (!code(Id) || !code(Player) || Mode < 1 || Mode > 2 || Moves == null || Moves.Length > 160 || Time == null || Plan == null ||
                Plan.Length > 24 || Plan.Any(char.IsControl) || Tones != null && (Tones.Length != Field.Cells || Tones.Any(c => c != '.' && (c < '0' || c > '8'))))
                throw new InvalidDataException("Неверная запись партии.");
            DateTime time;
            if (!DateTime.TryParseExact(Time, TimeFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out time) ||
                time.Year < 2024 || time > DateTime.UtcNow.AddDays(2)) throw new InvalidDataException("Неверное время партии.");
            var b = Board();
            int mask = Mask();
            if (Field.Bits((uint)mask) != Field.Cases) throw new InvalidDataException("В партии не четыре кейса.");
            for (int i = 0; i < Field.Cells; i++)
                if (b[i] != 0 && Field.Outcome(mask, i) + 1 != b[i]) throw new InvalidDataException("Рамки в партии не сходятся с кейсами.");
        }

        /// <summary>Same game under another number.</summary>
        public string Content() { return Player + Mode + Time + Moves; }

        /// <summary>Null when the positions of all four cases are not known.</summary>
        public static Card From(Round r, string player)
        {
            if (!r.Complete && !r.Estimated || Field.Bits((uint)r.Mask()) != Field.Cases) return null;
            var before = new int[Field.Cells];
            var frames = new List<string>();
            foreach (var f in r.Steps)
            {
                frames.Add(string.Join("+", Enumerable.Range(0, Field.Cells).Where(i => before[i] == 0 && f.Cells[i] != 0).Select(i => Field.Name(i) + ":" + f.Cells[i])));
                before = f.Cells;
            }
            var card = new Card
            {
                Id = r.Id, Player = player, Mode = r.Price() == 1 ? 1 : 2, Exact = r.Complete, Tones = r.Tones,
                Time = r.Time.ToUniversalTime().ToString(TimeFormat, CultureInfo.InvariantCulture),
                // The title of an own tactic may hold a name.
                Plan = r.Steps.Select(f => f.Plan).Distinct().Count() == 1 && Library.IsKnown(r.Strategy()) ? r.Strategy() : "Своя тактика",
                Moves = string.Join(" ", frames.Where(f => f != ""))
            };
            try { card.Validate(); }
            catch (InvalidDataException ex) { Log.Error("card", ex); return null; }
            return card;
        }

        public Round ToRound()
        {
            var r = new Round { Id = Id, Mode = Mode, Time = When().ToLocalTime(), Tones = Tones, Complete = Exact, Estimated = !Exact };
            var b = new int[Field.Cells];
            foreach (var f in Frames())
            {
                b = (int[])b.Clone();
                foreach (var m in f) b[m.Key] = m.Value;
                r.Steps.Add(new Frame { Cells = b, Plan = Plan, Move = f.Count == 1 ? f[0].Key : -1, Advice = -1, Paid = f.Count * r.Price() });
            }
            return r;
        }
    }

    /// <summary>Text file with one card per line, and a short code for the clipboard.</summary>
    public static class CardFile
    {
        const string Header = "SNOWMAN-CARDS 1", Prefix = "SHC1-";
        const int MaxCards = 200000, MaxLine = 2000, MaxText = 64 * 1024 * 1024;

        public static string Write(IEnumerable<Card> cards)
        {
            var text = new StringBuilder(Header).Append("\r\n");
            foreach (var c in cards) text.Append(Storage.Serialize(c)).Append("\r\n");
            return text.ToString();
        }

        /// <param name="rejected">Damaged lines do not hide the good ones.</param>
        public static List<Card> Read(TextReader reader, out int rejected)
        {
            rejected = 0;
            if ((reader.ReadLine() ?? "").Trim('\uFEFF', ' ') != Header) throw new InvalidDataException("Это не файл с партиями Snowman Helper.");
            var cards = new List<Card>();
            string line;
            while ((line = reader.ReadLine()) != null)
            {
                if (line.Trim() == "") continue;
                if (cards.Count + rejected >= MaxCards) throw new InvalidDataException("В файле слишком много партий.");
                try
                {
                    if (line.Length > MaxLine) throw new InvalidDataException("Слишком длинная запись.");
                    var card = Storage.Deserialize<Card>(line);
                    if (card == null) throw new InvalidDataException("Пустая запись.");
                    card.Validate();
                    cards.Add(card);
                }
                catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is InvalidDataException || ex is FormatException) { rejected++; }
            }
            return cards;
        }

        public static List<Card> Load(string path, out int rejected)
        {
            if (new FileInfo(path).Length > MaxText) throw new InvalidDataException("Файл слишком большой.");
            using (var reader = new StreamReader(path, Encoding.UTF8)) return Read(reader, out rejected);
        }

        public static void Save(string path, IEnumerable<Card> cards) { Storage.WriteText(path, Write(cards)); }

        public static string Pack(IEnumerable<Card> cards)
        {
            using (var m = new MemoryStream())
            {
                using (var zip = new DeflateStream(m, CompressionMode.Compress, true))
                {
                    var b = Encoding.UTF8.GetBytes(Write(cards));
                    zip.Write(b, 0, b.Length);
                }
                return Prefix + Convert.ToBase64String(m.ToArray());
            }
        }

        public static List<Card> Unpack(string code, out int rejected)
        {
            code = (code ?? "").Trim();
            if (!code.StartsWith(Prefix) || code.Length > 65536) throw new InvalidDataException("В буфере нет кода партии. Он начинается с SHC1-.");
            try
            {
                using (var m = new MemoryStream(Convert.FromBase64String(code.Substring(Prefix.Length))))
                using (var zip = new DeflateStream(m, CompressionMode.Decompress))
                using (var data = new MemoryStream())
                {
                    var buffer = new byte[4096];
                    int n;
                    while ((n = zip.Read(buffer, 0, buffer.Length)) > 0)
                    {
                        if (data.Length + n > 1024 * 1024) throw new InvalidDataException("Код слишком длинный.");
                        data.Write(buffer, 0, n);
                    }
                    return Read(new StringReader(Encoding.UTF8.GetString(data.ToArray())), out rejected);
                }
            }
            catch (FormatException) { throw new InvalidDataException("Код скопирован не полностью."); }
        }
    }

    /// <summary>Cards received from other players. They never mix with the user's own statistics.</summary>
    public sealed class SharedCards
    {
        readonly string path;
        public List<Card> Items = new List<Card>();
        public string Error = "";

        public static string DefaultPath { get { return Path.Combine(Storage.Root, "shared.txt"); } }

        public SharedCards(string file)
        {
            path = file;
            if (path == null || !File.Exists(path)) return;
            try
            {
                int rejected;
                Items = CardFile.Load(path, out rejected);
                if (rejected > 0) Error = "В общей базе повреждено записей: " + rejected + ". Исходник сохранён как " + Storage.Quarantine(path);
            }
            catch (Exception ex)
            {
                Log.Error("shared cards", ex);
                try { Error = "Общая база повреждена. Исходник сохранён как " + Storage.Quarantine(path); }
                catch (Exception copy) when (copy is IOException || copy is UnauthorizedAccessException) { Error = "Общая база недоступна"; path = null; }
            }
        }

        /// <summary>Returns the number of new cards. Own cards and repeated ones are skipped.</summary>
        public int Add(IEnumerable<Card> cards, IEnumerable<Card> own)
        {
            var ids = new HashSet<string>(Items.Concat(own).Select(c => c.Id));
            var content = new HashSet<string>(Items.Concat(own).Select(c => c.Content()));
            var fresh = new List<Card>();
            foreach (var c in cards) if (!ids.Contains(c.Id) && !content.Contains(c.Content())) { ids.Add(c.Id); content.Add(c.Content()); fresh.Add(c); }
            if (fresh.Count == 0) return 0;
            var all = Items.Concat(fresh).ToList();
            if (path != null) CardFile.Save(path, all);
            Items = all;
            return fresh.Count;
        }

        /// <summary>Starts again. The old file stays next to the new one.</summary>
        public void Archive()
        {
            if (path != null && File.Exists(path)) File.Move(path, path + "-archive-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff"));
            Items = new List<Card>();
            Error = "";
        }
    }
}
