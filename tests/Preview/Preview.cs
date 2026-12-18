using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;

namespace SnowmanHelper
{
    /// <summary>Usage: Preview.exe folder. Exit code 1 means that a screen or an action failed.</summary>
    static class Preview
    {
        static string folder;
        static int failed;

        [STAThread]
        static int Main(string[] args)
        {
            folder = Path.GetFullPath(args.Length > 0 ? args[0] : "preview");
            string data = Path.Combine(Path.GetTempPath(), "SnowmanPreview-" + Guid.NewGuid().ToString("N"));
            Environment.SetEnvironmentVariable("SNOWMAN_HELPER_DATA", data);
            return Start(data);
        }

        // A separate method: the JIT may create Storage while it compiles Main, before the variable is set.
        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        static int Start(string data)
        {
            if (Storage.Root != data) { Console.WriteLine("FAIL the preview would use real data: " + Storage.Root); return 1; }
            Directory.CreateDirectory(folder);
            Directory.CreateDirectory(data);
            try { Run(data); }
            catch (Exception ex) { Console.WriteLine("FAIL " + ex); failed++; }
            if (File.Exists(Log.FilePath)) { Console.WriteLine("FAIL errors were logged:\n" + File.ReadAllText(Log.FilePath)); failed++; }
            Directory.Delete(data, true);
            Console.WriteLine(failed == 0 ? "Preview OK" : "Preview FAILED");
            return failed == 0 ? 0 : 1;
        }

        static void Check(string name, bool ok) { Console.WriteLine((ok ? "PASS " : "FAIL ") + name); if (!ok) failed++; }

        static void Run(string data)
        {
            var app = Shell.CreateApplication();
            app.ShutdownMode = ShutdownMode.OnExplicitShutdown;
            System.Threading.SynchronizationContext.SetSynchronizationContext(new DispatcherSynchronizationContext());
            var options = new Options { Guided = true, Expanded = true };
            Theme.Apply(options);
            var library = new Library();
            var journal = new Journal(Journal.DefaultPath);
            Fill(journal, library.Current(), 46);
            var snowman = new Journal(Journal.SnowmanPath, 1);
            Fill(snowman, library.Current(), 14, 1, 21);
            var engine = new Engine(options, library, journal, snowman, new SharedCards(SharedCards.DefaultPath));
            var friend = new Journal(null);
            Fill(friend, library.Current(), 120, 2, 9);
            Check("friend's cards are added", engine.AddShared(friend.Items.Select(r => Card.From(r, new string('f', 32)))) == 120);
            Wait(() => engine.Insight != null && engine.Insight.Cards == 180);

            // ---- Panel ----
            var hud = new HudWindow(engine);
            Action<string, int[], int> panel = (name, board, mode) =>
            {
                engine.Show(board, mode);
                Wait(() => engine.Result.Best < 0 || engine.Forecast != null);
                hud.Refresh();
                Render((FrameworkElement)hud.Content, name, 326, double.PositiveInfinity);
            };
            hud.Refresh();
            Render((FrameworkElement)hud.Content, "panel-search", 326, double.PositiveInfinity);
            panel("panel-start", new int[30], 2);
            var started = new int[30];
            started[7] = 1; started[16] = 2; started[17] = 3;
            panel("panel-progress", started, 2);
            options.Heat = true;
            panel("panel-heat", started, 2);
            options.Heat = false;
            options.PanelHints = true;
            panel("panel-top3", started, 2);
            options.PanelHints = false;
            for (int t = 1; t < 3; t++) { options.Theme = t; Theme.Apply(options); panel("panel-theme" + t, started, 2); }
            options.Theme = 0;
            Theme.Apply(options);
            options.View = 1;
            panel("panel-compact", started, 2);
            options.View = 2;
            panel("panel-mini", started, 2);
            options.View = 0;
            var closed = (int[])started.Clone();
            closed[10] = 3; closed[0] = 3; closed[29] = 3; closed[17] = 3;
            closed = Cells(new[] { 0, 10, 17, 29 }, new[] { 7, 16, 0, 10, 17, 29, 3 });
            panel("panel-closed", closed, 2);

            // ---- Center ----
            var center = new CenterWindow(engine, hud, new Backups(data));
            foreach (string name in new[] { "Статистика", "Повторы", "Аналитика", "Общая база", "Тактики", "Сравнение", "Сессии", "Угольки", "Настройки" })
            {
                center.Open(name);
                Shot(center, "center-" + name);
            }

            center.Open("Повторы");
            Press(center, "Разбор и удача");
            Wait(() => Texts(center).Any(s => s.Contains("удачнее")));
            Check("replay review", true);
            Press(center, "Другие тактики");
            Wait(() => Texts(center).Any(s => s.Contains("На этом же поле")));
            Shot(center, "center-Повторы-разбор");

            foreach (int i in new[] { 1, 2 })
            {
                All<ComboBox>(center).First(x => x.Items.Contains("Общая база")).SelectedIndex = i;
                Pump();
                Check("replays, source " + i, All<ListBox>(center).First(x => !(x.Parent is ComboBox)).Items.Count == (i == 1 ? 14 : 120));
            }
            Shot(center, "center-Повторы-общие");

            center.Open("Аналитика");
            Press(center, "Тактики на моих полях");
            Wait(() => Texts(center).Any(s => s.StartsWith("Сколько угольков")));
            Check("own fields", true);

            center.Open("Тактики");
            Press(center, "Копия");
            Press(center, "Зеркало");
            Press(center, "Сохранить и выбрать");
            Check("editor saves a copy", library.Custom.Count == 1 && engine.Active.Title == library.Custom[0].Title && File.Exists(Library.DefaultPath));
            string warning;
            Check("saved library opens", Library.Load(Library.DefaultPath, out warning).Custom.Count == 1 && warning == "");
            library.Active = library.Custom[0].Title;
            Shot(center, "center-Тактики-своя");

            center.Open("Сравнение");
            Press(center, "Сравнить");
            Wait(() => Texts(center).Any(s => s.StartsWith("Готово")));
            Shot(center, "center-Сравнение-итог");

            center.Open("Сессии");
            Press(center, "Начать сессию");
            Check("session starts", journal.Runs.Current != null && engine.SessionLine().StartsWith("0/10"));
            Press(center, "Пауза");
            Check("session pauses", journal.Runs.Current.Paused);
            Press(center, "Завершить");
            Check("session ends", journal.Runs.Current == null && journal.Runs.List.Count == 1);

            center.Open("Угольки");
            Press(center, "Рассчитать");
            Wait(() => Texts(center).Any(s => s.Contains("выйдет в среднем")));
            Shot(center, "center-Угольки-итог");

            center.Open("Настройки");
            Press(center, "Создать копию");
            Check("backup is created", new Backups(data).All().Length == 1);

            var h = Simulation.Run(library.Current(), Field.LayoutCount, System.Threading.CancellationToken.None);
            Shot(new ForecastWindow("Прогноз", h, null, 10, null), "forecast");
            Shot(new WizardWindow(engine, null), "wizard");
        }

        /// <summary>A field where the given cells are open.</summary>
        static int[] Cells(int[] cases, int[] open)
        {
            int mask = cases.Sum(i => 1 << i);
            var b = new int[30];
            foreach (int i in open) b[i] = 1 + Field.Outcome(mask, i);
            return b;
        }

        static void Fill(Journal journal, Tactic tactic, int cards, int mode = 2, int seed = 5)
        {
            var random = new Random(seed);
            for (int n = 0; n < cards; n++)
            {
                int layout = Field.Layouts[random.Next(Field.Layouts.Count)];
                var b = new int[30];
                journal.Observe(b, mode, tactic, -1);
                int found = 0;
                while (found < 4)
                {
                    int best = new Solver(b, tactic).Best;
                    b = (int[])b.Clone();
                    b[best] = 1 + Field.Outcome(layout, best);
                    if (Field.IsCase(b[best])) found++;
                    journal.Observe(b, mode, tactic, best, true);
                }
                journal.Current.Time = DateTime.Now.AddHours(-9 * (cards - n));
            }
        }

        static void Pump()
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.Background, (Action)(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
        }

        static void Wait(Func<bool> ready)
        {
            var end = DateTime.Now.AddSeconds(90);
            while (!ready())
            {
                if (DateTime.Now > end) throw new TimeoutException("The screen did not finish its work.");
                Pump();
                System.Threading.Thread.Sleep(5);
            }
        }

        static IEnumerable<T> All<T>(DependencyObject root) where T : DependencyObject
        {
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
            {
                if (child is T) yield return (T)child;
                foreach (var x in All<T>(child)) yield return x;
            }
        }

        static string[] Texts(Window w) { return All<TextBlock>(w).Select(t => t.Text).ToArray(); }

        static void Press(Window w, string text)
        {
            var b = All<Button>(w).FirstOrDefault(x => x.Content as string == text);
            if (b == null) throw new InvalidOperationException("No button: " + text);
            b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));
            Pump();
        }

        static void Shot(Window w, string name)
        {
            var content = (FrameworkElement)w.Content;
            bool fits = w.SizeToContent != SizeToContent.Manual;
            Render(content, name, w.Width - 16, fits ? double.PositiveInfinity : w.Height - 39);
        }

        static void Render(FrameworkElement e, string name, double width, double height)
        {
            e.InvalidateMeasure();
            e.Measure(new Size(width, height));
            e.Arrange(new Rect(0, 0, width, double.IsInfinity(height) ? e.DesiredSize.Height : height));
            e.UpdateLayout();
            Pump();
            e.UpdateLayout();
            double h = e.RenderSize.Height + e.Margin.Top + e.Margin.Bottom;
            var target = new RenderTargetBitmap((int)(width * 1.5), (int)(h * 1.5), 144, 144, PixelFormats.Pbgra32);
            var back = new DrawingVisual();
            using (var dc = back.RenderOpen())
                dc.DrawRectangle(Theme.Brush("Bg"), null, new Rect(0, 0, width, h));
            target.Render(back);
            target.Render(e);
            var png = new PngBitmapEncoder();
            png.Frames.Add(BitmapFrame.Create(target));
            using (var file = File.Create(Path.Combine(folder, name + ".png"))) png.Save(file);
            Console.WriteLine("image " + name + " " + target.PixelWidth + "x" + target.PixelHeight);
        }
    }
}
