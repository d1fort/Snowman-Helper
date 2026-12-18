using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Linq;
using System.Media;
using System.Threading;
using System.Windows;
using Forms = System.Windows.Forms;

namespace SnowmanHelper
{
    static class Program
    {
        [STAThread]
        static void Main()
        {
            bool first, restart;
            // Data folders are independent, so a test copy may run next to the real one.
            string id = "SnowmanHelper-" + Storage.Root.ToLowerInvariant().GetHashCode().ToString("x");
            using (var show = new EventWaitHandle(false, EventResetMode.AutoReset, id, out first))
            {
                if (!first) { show.Set(); return; }
                restart = new Shell(show).Run();
            }
            if (restart) Process.Start(Process.GetCurrentProcess().MainModule.FileName);
        }
    }

    /// <summary>Creates the windows and connects them to the engine.</summary>
    sealed class Shell
    {
        readonly EventWaitHandle show;
        Application app;
        Engine engine;
        HudWindow hud;
        CenterWindow center;
        Backups backups;
        string backupError = "";
        bool restart;

        public Shell(EventWaitHandle show) { this.show = show; }

        public static Application CreateApplication()
        {
            return new Application
            {
                ShutdownMode = ShutdownMode.OnMainWindowClose,
                Resources = (ResourceDictionary)Application.LoadComponent(new Uri("UI/Theme.xaml", UriKind.Relative))
            };
        }

        public bool Run()
        {
            app = CreateApplication();
            app.DispatcherUnhandledException += (s, e) =>
            {
                Log.Error("unhandled", e.Exception);
                e.Handled = true;
                Dialog.Show(null, "Что-то пошло не так: " + e.Exception.Message + "\nПодробности в helper.log.");
            };

            backups = new Backups(Storage.Root);
            try { backups.Daily(); }
            catch (Exception ex) { Log.Error("daily backup", ex); backupError = "Не удалось создать копию: " + ex.Message; }

            string optionsWarning, libraryWarning;
            var options = Options.Load(Options.DefaultPath, out optionsWarning);
            var library = Library.Load(Library.DefaultPath, out libraryWarning);
            Theme.Apply(options);
            engine = new Engine(options, library, new Journal(Journal.DefaultPath), new Journal(Journal.SnowmanPath, 1), new SharedCards(SharedCards.DefaultPath));
            hud = new HudWindow(engine);
            app.MainWindow = hud;
            var overlay = new OverlayWindow(engine);

            engine.Windows = Covering;
            engine.Signal += s => { if (options.Sounds[(int)s]) Play(s); };
            hud.OpenCenter += OpenCenter;
            hud.OpenWizard += Wizard;
            hud.SelectArea += SelectArea;

            using (var tray = Tray())
            {
                hud.Toast = text => tray.ShowBalloonTip(4000, "Snowman Helper", text, Forms.ToolTipIcon.Info);
                var wait = ThreadPool.RegisterWaitForSingleObject(show, (s, timedOut) => app.Dispatcher.BeginInvoke((Action)hud.Restore), null, -1, false);
                hud.Loaded += (s, e) => app.Dispatcher.BeginInvoke((Action)(() =>
                {
                    string taken = hud.TakenKeys();
                    if (taken != "") hud.Toast("Клавиши заняты другой программой: " + taken);
                    string warning = (optionsWarning + "\n" + libraryWarning).Trim();
                    if (warning != "") Dialog.Show(hud, warning, "Проверь данные");
                    engine.Start();
                    if (!options.Guided) Wizard();
                }), System.Windows.Threading.DispatcherPriority.ApplicationIdle);
                app.Run(hud);
                wait.Unregister(null);
                tray.Visible = false;
            }
            engine.Dispose();
            GC.KeepAlive(overlay);
            return restart;
        }

        static void Play(Sound s)
        {
            new[] { SystemSounds.Asterisk, SystemSounds.Exclamation, SystemSounds.Question, SystemSounds.Beep, SystemSounds.Hand }[(int)s].Play();
        }

        IEnumerable<Rectangle> Covering()
        {
            if (hud.IsVisible && hud.WindowState != WindowState.Minimized && (hud.Topmost || hud.IsActive)) yield return Native.Bounds(hud);
            // The center is an ordinary window and may lie behind the game, so it counts only while it is in front.
            if (center != null && center.IsActive) yield return Native.Bounds(center);
        }

        Forms.NotifyIcon Tray()
        {
            var menu = new Forms.ContextMenuStrip();
            menu.Items.Add("Открыть", null, (s, e) => hud.Restore());
            menu.Items.Add("Мой центр", null, (s, e) => OpenCenter(""));
            menu.Items.Add("Пауза / продолжить", null, (s, e) => engine.TogglePause());
            menu.Items.Add("Закрыть", null, (s, e) => hud.Close());
            var tray = new Forms.NotifyIcon
            {
                Icon = Icon.ExtractAssociatedIcon(Process.GetCurrentProcess().MainModule.FileName), Text = "Snowman Helper", Visible = true, ContextMenuStrip = menu
            };
            tray.DoubleClick += (s, e) => hud.Restore();
            return tray;
        }

        void OpenCenter(string page)
        {
            if (center == null)
            {
                center = new CenterWindow(engine, hud, backups)
                {
                    BackupError = backupError, OpenWizard = Wizard,
                    Restart = () => { restart = true; app.Shutdown(); }
                };
                center.Closed += (s, e) => center = null;
                center.Show();
            }
            if (center.WindowState == WindowState.Minimized) center.WindowState = WindowState.Normal;
            center.Activate();
            if (page != "") center.Open(page);
        }

        void Wizard()
        {
            hud.Restore();
            new WizardWindow(engine, hud).ShowDialog();
        }

        void SelectArea()
        {
            var screens = Engine.Screens();
            int monitor = engine.Options.Monitor;
            var screen = !engine.Region.IsEmpty ? Forms.Screen.FromRectangle(engine.Region) :
                monitor > 0 && monitor <= screens.Length ? screens[monitor - 1] : screens[0];
            hud.Hide();
            var selector = new SelectorWindow(screen.Bounds);
            bool done = selector.ShowDialog() == true;
            hud.Restore();
            if (done) engine.SetArea(selector.Area);
        }
    }
}
