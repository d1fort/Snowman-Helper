using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;

namespace SnowmanHelper
{
    /// <summary>Verified copies of the user's data folder. Restoring keeps the replaced files.</summary>
    public sealed class Backups
    {
        static readonly string[] Names = { "settings.json", "tactics.json", "window.txt", "Turbo", "TurboSessions", "Snowman", "shared.txt" };
        public readonly string Root, Folder;

        public Backups(string root) { Root = root; Folder = Path.Combine(root, "Backups"); }

        static void Regular(string path)
        {
            if ((File.GetAttributes(path) & FileAttributes.ReparsePoint) != 0)
                throw new IOException("Ссылки в папке данных не поддерживаются.");
        }

        static IEnumerable<string> Files(string root)
        {
            Regular(root);
            foreach (var name in Names)
            {
                string p = Path.Combine(root, name);
                if (Directory.Exists(p))
                {
                    Regular(p);
                    foreach (var file in Directory.GetFiles(p, "*.json").OrderBy(x => x, StringComparer.Ordinal))
                    {
                        Regular(file);
                        yield return Path.Combine(name, Path.GetFileName(file));
                    }
                }
                else if (File.Exists(p)) { Regular(p); yield return name; }
            }
        }

        static string CopyData(string from, string to)
        {
            var hashes = new List<string>();
            using (var sha = SHA256.Create())
                foreach (var name in Files(from))
                {
                    string src = Path.Combine(from, name);
                    if (to != null)
                    {
                        string target = Path.Combine(to, name);
                        Directory.CreateDirectory(Path.GetDirectoryName(target));
                        File.Copy(src, target);
                        src = target;
                    }
                    using (var input = File.OpenRead(src)) hashes.Add(name + " " + Convert.ToBase64String(sha.ComputeHash(input)));
                }
            return string.Join("\n", hashes);
        }

        static string Stamp() { return DateTime.Now.ToString("yyyy-MM-dd HH-mm-ss-fff"); }

        public string[] All()
        {
            if (!Directory.Exists(Folder)) return new string[0];
            Regular(Folder);
            return Directory.GetDirectories(Folder).Where(x => File.Exists(Path.Combine(x, "manifest.txt")))
                .Select(Path.GetFileName).OrderByDescending(x => x).ToArray();
        }

        public string Create(string type)
        {
            Directory.CreateDirectory(Folder);
            Regular(Folder);
            string name = Stamp() + "  " + type, path = Path.Combine(Folder, name);
            Directory.CreateDirectory(path);
            var manifest = CopyData(Root, path);
            if (manifest == "") { Directory.Delete(path); throw new IOException("Пока нет данных для копирования."); }
            File.WriteAllText(Path.Combine(path, "manifest.txt"), manifest);
            return name;
        }

        public void Daily()
        {
            if (!Directory.Exists(Root) || !Files(Root).Any()) return;
            string day = DateTime.Now.ToString("yyyy-MM-dd");
            if (!All().Any(n => n.StartsWith(day) && n.EndsWith("Авто"))) Create("Авто");
        }

        public void Restore(string name)
        {
            if (!All().Contains(name)) throw new IOException("Копия не найдена.");
            var source = Path.Combine(Folder, name);
            Regular(source);
            string stage = Path.Combine(Folder, "stage-" + Guid.NewGuid().ToString("N"));
            var hash = CopyData(source, stage);
            if (hash == "" || hash != File.ReadAllText(Path.Combine(source, "manifest.txt")))
                throw new IOException("Копия повреждена. Данные сохранены без изменений.");

            string old = Path.Combine(Folder, Stamp() + "  До восстановления");
            Directory.CreateDirectory(old);
            var undo = new Stack<Action>();
            Action<string, string> move = (a, b) =>
            {
                if (Directory.Exists(a)) { Directory.Move(a, b); undo.Push(() => Directory.Move(b, a)); }
                else if (File.Exists(a)) { File.Move(a, b); undo.Push(() => File.Move(b, a)); }
            };
            try
            {
                var previous = CopyData(Root, null);
                foreach (string part in Names)
                {
                    string p = Path.Combine(Root, part);
                    move(p, Path.Combine(old, part));
                    move(Path.Combine(stage, part), p);
                }
                if (previous != "") File.WriteAllText(Path.Combine(old, "manifest.txt"), previous);
            }
            catch
            {
                while (undo.Count > 0) undo.Pop()();
                throw;
            }
            try { Directory.Delete(stage); } catch (IOException ex) { Log.Error("backup stage", ex); }
        }
    }
}
