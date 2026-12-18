using System;
using System.IO;
using System.Linq;

namespace SnowmanHelper
{
    /// <summary>Settings file. Field names are shared with 2.x; version 2.x ignores the new ones.</summary>
    public sealed class Options
    {
        public int Opacity = 100, Scale = 100, View, Theme, Monitor, Sensitivity = 1;
        public int X, Y, W, H, Accent;
        public bool Guided, AutoPause, PanelHints, Expanded;
        public bool Top = true, Tray = true, Heat, Remember = true, Smooth = true;
        public int[] Keys = { 6, 7, 8, 9, 10, 11 };
        public bool[] Sounds = new bool[5];

        // Since 3.0
        public bool Overlay, Snow = true, Learn = true;
        /// <summary>Random code that joins the shared cards of one installation. It is not linked to any account.</summary>
        public string Player = "";

        public static string DefaultPath { get { return Path.Combine(Storage.Root, "settings.json"); } }

        /// <summary>Repairs wrong values one by one instead of dropping all settings.</summary>
        void Repair()
        {
            Func<int, int, int, int, int> fit = (v, min, max, otherwise) => v < min || v > max ? otherwise : v;
            Scale = fit(Scale, 75, 150, 100);
            Opacity = fit(Opacity, 30, 100, 100);
            View = fit(View, 0, 2, 0);
            Theme = fit(Theme, 0, 2, 0);
            Monitor = fit(Monitor, 0, 64, 0);
            Sensitivity = fit(Sensitivity, 0, 2, 1);
            if (Keys == null || Keys.Length != 6 || Keys.Any(k => k < 0 || k > 12)) Keys = new[] { 6, 7, 8, 9, 10, 11 };
            if (Player == null || Player.Length != 32 || !Player.All(c => c >= '0' && c <= '9' || c >= 'a' && c <= 'f')) Player = "";
            if (Sounds == null || Sounds.Length != 5) Sounds = new bool[5];
        }

        public static Options Load(string path, out string warning)
        {
            warning = "";
            if (!File.Exists(path)) return new Options();
            try
            {
                var o = Storage.Read<Options>(path);
                o.Repair();
                return o;
            }
            catch (Exception ex) when (ex is ArgumentException || ex is InvalidOperationException || ex is InvalidDataException)
            {
                Log.Error("settings", ex);
                warning = "Настройки повреждены. Исходник сохранён как " + Storage.Quarantine(path) + ".";
                return new Options();
            }
        }

        public void Save(string path = null) { Storage.Write(path ?? DefaultPath, this); }
    }
}
