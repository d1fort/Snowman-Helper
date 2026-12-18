using System;
using System.IO;
using System.Web.Script.Serialization;

namespace SnowmanHelper
{
    /// <summary>JSON files in the user's profile. The format is shared with versions 1.x and 2.x.</summary>
    public static class Storage
    {
        const int Limit = 512000;

        // The variable lets tests and previews work without touching the user's data.
        public static readonly string Root = Environment.GetEnvironmentVariable("SNOWMAN_HELPER_DATA") ?? Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "SnowmanHelper");

        public static string Serialize(object value) { return new JavaScriptSerializer().Serialize(value); }
        public static T Deserialize<T>(string json) { return new JavaScriptSerializer().Deserialize<T>(json); }

        public static T Read<T>(string file) where T : class
        {
            if (new FileInfo(file).Length > Limit) throw new InvalidDataException("Слишком большой JSON.");
            var value = Deserialize<T>(File.ReadAllText(file));
            if (value == null) throw new InvalidDataException("Файл пуст.");
            return value;
        }

        public static void Write(string path, object value) { WriteText(path, Serialize(value)); }

        public static void WriteText(string path, string text)
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temp, text);
                if (File.Exists(path)) File.Replace(temp, path, null); else File.Move(temp, path);
            }
            finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        /// <summary>Copies a damaged file aside so a later save cannot destroy it. Returns the name of the copy.</summary>
        public static string Quarantine(string path)
        {
            string target = path + ".broken-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff");
            File.Copy(path, target);
            return Path.GetFileName(target);
        }
    }

    /// <summary>Small local error log. It holds no screenshots and is never sent anywhere.</summary>
    public static class Log
    {
        static readonly object gate = new object();
        static string last;
        public static string FilePath = Path.Combine(Storage.Root, "helper.log");

        public static void Error(string where, Exception ex)
        {
            lock (gate)
            {
                // The scanner can repeat the same failure several times per second.
                string text = where + ": " + ex.GetType().Name + ": " + ex.Message;
                if (text == last) return;
                last = text;
                try
                {
                    Directory.CreateDirectory(Path.GetDirectoryName(FilePath));
                    if (File.Exists(FilePath) && new FileInfo(FilePath).Length > 256 * 1024) File.Delete(FilePath);
                    File.AppendAllText(FilePath, DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss") + "  " + text +
                        Environment.NewLine + ex.StackTrace + Environment.NewLine);
                }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }
    }
}
