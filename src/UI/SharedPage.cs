using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace SnowmanHelper
{
    /// <summary>Exchange of cards, search for patterns and the switch of the learned advice.</summary>
    sealed class SharedPage : Page
    {
        const string FileFilter = "Партии Snowman Helper (*.txt)|*.txt";
        readonly TextBlock counts = Ui.Text("", 14), verdict = Ui.Text("", 14), proof = Ui.Text("", 12, "Soft"), error = Ui.Text("", 12, "Danger");
        readonly BoardView heat = new BoardView(46, 38);
        readonly StackPanel checks = new StackPanel();

        public SharedPage(CenterWindow c) : base(c)
        {
            heat.Tip = i => Engine.Insight == null || Engine.Insight.Cards == 0 ? null : Field.Name(i) + ": кейс в " + Engine.Insight.Hits[i] + " из " + Engine.Insight.Cards + " карточек. При случайности 13,3%.";
            var exchange = Ui.Card(Ui.Stack(Ui.Title("Партии"), counts,
                Ui.Wrap(Ui.Button("Поделиться моими партиями", ShareOwn, "Primary").Gap(0, 0, 8, 8), Ui.Button("Добавить чужие из файла", AddFiles).Gap(0, 0, 8, 8),
                    Ui.Button("Вставить код партии", () => Accept(new[] { Read(Clipboard.GetText()) }.ToList())).Gap(0, 0, 8, 8),
                    Ui.Button("Выгрузить всё", ShareAll).Gap(0, 0, 8, 8), Ui.Button("Очистить общую базу", Clear).Gap(0, 0, 8, 8)).Gap(0, 12, 0, 2),
                Ui.Text("В файле только ходы, цвета клеток, время, тактика и случайный номер установки. Имени, ника и снимков экрана там нет. Помощник сам ничего не отправляет: файл передаёшь ты.", 12, "Soft"), error));
            var learn = Ui.Card(Ui.Stack(Ui.Title("Подстройка подсказок"), verdict, proof.Gap(0, 8, 0, 6),
                Ui.Switch("Учитывать доказанные закономерности в тактике «" + Library.Recommended + "»", Engine.Options.Learn, v => { Engine.Options.Learn = v; Engine.SaveOptions(); Engine.Rescan(); })));
            var analysis = Ui.Columns("auto 14 *", Ui.Card(Ui.Stack(Ui.Title("Где были кейсы"), heat)), null, Ui.Card(Ui.Stack(Ui.Title("Проверки"), checks)));
            Children.Add(new ScrollViewer
            {
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, Focusable = false,
                Content = Ui.Stack(exchange.Gap(0, 0, 10), learn.Gap(0, 14, 10), analysis.Gap(0, 14, 10))
            });
            Engine.Studied += Enter;
        }

        public override void Leave() { Engine.Studied -= Enter; }

        public override void Enter()
        {
            var own = Engine.OwnCards();
            int shared = Engine.Shared.Items.Count;
            counts.Text = "Мои: Турбовик " + own.Count(c => c.Mode == 2) + ", Снеговик " + own.Count(c => c.Mode == 1) + "   ·   от других игроков " + shared +
                (shared == 0 ? "" : " (игроков " + Engine.Shared.Items.Select(c => c.Player).Distinct().Count() + ")");
            error.Text = Engine.Shared.Error;
            error.Visibility = error.Text == "" ? Visibility.Collapsed : Visibility.Visible;
            var x = Engine.Insight;
            verdict.Text = x == null ? "Проверяю партии…" : x.Verdict();
            proof.Text = x == null ? "" : "Сила доказательства " + (x.Evidence >= 1e6 ? "больше миллиона" : x.Evidence.ToString(x.Evidence < 10 ? "0.##" : "N0")) + " из " + Insight.Need +
                ". На случайном поле порог проходит не чаще 1 раза из 100, поэтому совпадения подсказки не испортят.";
            heat.Set(i =>
            {
                double p = x == null || x.Cards == 0 ? 0 : x.Hits[i] / (double)x.Cards;
                return new CellLook { Text = x == null || x.Cards == 0 ? "" : p.ToString("P0"), Ink = Theme.Color("Ink"), Fill = Theme.Mix(Theme.Color("Bg"), Theme.Color("Accent"), Math.Min(.6, p * 2)) };
            });
            checks.Children.Clear();
            if (x == null) return;
            foreach (var c in x.Checks)
            {
                var state = Ui.Text(c.Chance == null ? "мало данных" : c.Found ? "зацепка" : "случайно", 13, c.Found ? "Amber" : "Soft", c.Found);
                if (c.Chance != null) state.ToolTip = "Вероятность такого или большего отклонения на случайном поле: " + c.Chance.Value.ToString("P2");
                checks.Children.Add(Ui.Columns("* auto", Ui.Stack(Ui.Text(c.Name, 13, "Ink", true), Ui.Text(c.Text, 12, "Soft")), state.Gap(12, 0)).Gap(0, 0, 0, 9));
            }
        }

        static List<Card> Read(string code)
        {
            int rejected;
            var cards = CardFile.Unpack(code, out rejected);
            if (cards.Count == 0) throw new InvalidOperationException("В коде нет правильных партий.");
            return cards;
        }

        void ShareOwn() { Save(Engine.OwnCards(), "Мои партии"); }
        void ShareAll() { Save(Engine.OwnCards().Concat(Engine.Shared.Items).ToArray(), "Все партии"); }

        void Save(Card[] cards, string title)
        {
            if (cards.Length == 0) throw new InvalidOperationException("Пока нет закрытых карточек.");
            var f = new Microsoft.Win32.SaveFileDialog { Title = title, FileName = "Snowman-cards-" + DateTime.Today.ToString("yyyy-MM-dd") + "-" + cards.Length + ".txt", Filter = FileFilter };
            if (f.ShowDialog() != true) return;
            CardFile.Save(f.FileName, cards);
            System.Diagnostics.Process.Start("explorer.exe", "/select,\"" + f.FileName + "\"");
        }

        void AddFiles()
        {
            var f = new Microsoft.Win32.OpenFileDialog { Multiselect = true, Filter = FileFilter };
            if (f.ShowDialog() != true) return;
            int rejected = 0;
            var packs = new List<List<Card>>();
            foreach (var name in f.FileNames)
            {
                int bad;
                try { packs.Add(CardFile.Load(name, out bad)); }
                catch (InvalidDataException ex) { throw new InvalidDataException(Path.GetFileName(name) + ": " + ex.Message); }
                rejected += bad;
            }
            Accept(packs, rejected);
        }

        void Accept(List<List<Card>> packs, int rejected = 0)
        {
            int total = packs.Sum(p => p.Count), added = Engine.AddShared(packs.SelectMany(p => p));
            Enter();
            Dialog.Show(this, "Новых партий: " + added + "." + (total > added ? "\nУже были в базе: " + (total - added) + "." : "") +
                (rejected > 0 ? "\nПовреждены или невозможны: " + rejected + "." : ""), "Общая база");
        }

        void Clear()
        {
            if (Engine.Shared.Items.Count == 0 || !Dialog.Ask(this, "Очистить общую базу",
                "Чужие партии перестанут учитываться. Старый файл останется в папке данных, твои партии не изменятся.", "Очистить")) return;
            Engine.Shared.Archive();
            Engine.Study();
            Enter();
        }
    }
}
