using System;
using System.Diagnostics;
using System.Drawing;
using System.IO;

namespace SnowmanHelper
{
    /// <summary>
    /// Tests.exe [fixtures]                      run all tests, exit code 1 on any failure
    /// Tests.exe --build-book width nested file  rebuild the decision tree of the recommended tactic
    /// Tests.exe --vision fixtures               run only the recognizer
    /// Tests.exe --analyze files                 look for patterns in shared cards
    /// Tests.exe --power                         cards needed to notice a pattern
    /// Tests.exe --explain image                 print colour counts of every cell
    /// Tests.exe --learn image x y width height  print digit samples for Glyphs.cs
    /// </summary>
    static class Program
    {
        static int failed, passed;

        static void Check(bool ok, string name)
        {
            if (ok) passed++; else failed++;
            Console.WriteLine((ok ? "PASS  " : "FAIL  ") + name);
        }

        static int Main(string[] args)
        {
            Console.OutputEncoding = System.Text.Encoding.UTF8;
            if (args.Length == 4 && args[0] == "--build-book")
            {
                Process.GetCurrentProcess().PriorityClass = ProcessPriorityClass.BelowNormal;
                var sw = Stopwatch.StartNew();
                long moves;
                var data = Book.Create(int.Parse(args[1]), int.Parse(args[2]), out moves);
                File.WriteAllBytes(args[3], data);
                Console.WriteLine("{0:F3} coal per Turbo card, {1} positions, {2:F0} s",
                    10.0 * moves / Field.LayoutCount, data.Length, sw.Elapsed.TotalSeconds);
                return 0;
            }
            if (args.Length == 2 && args[0] == "--vision")
            {
                VisionTests.Run(args[1], Check);
                return failed == 0 ? 0 : 1;
            }
            if (args.Length > 1 && args[0] == "--analyze")
            {
                var cards = new System.Collections.Generic.List<Card>();
                for (int i = 1; i < args.Length; i++)
                {
                    int rejected;
                    cards.AddRange(CardFile.Load(args[i], out rejected));
                    Console.WriteLine("{0}: {1} cards, {2} rejected", Path.GetFileName(args[i]), cards.Count, rejected);
                }
                var x = Insight.Study(cards, System.Threading.CancellationToken.None);
                Console.WriteLine("Cards {0}, players {1}, evidence {2:G3} of {3}", x.Cards, x.Players, x.Evidence, Insight.Need);
                foreach (var c in x.Checks) Console.WriteLine("{0}  {1}  p = {2:G3}\n   {3}", c.Found ? "FOUND" : "     ", c.Name, c.Chance, c.Text);
                Console.WriteLine(x.Verdict());
                return 0;
            }
            if (args.Length == 1 && args[0] == "--power") { CoreTests.Power(); return 0; }
            if (args.Length == 2 && args[0] == "--explain")
            {
                using (var b = new Bitmap(args[1]))
                {
                    var vision = new Vision(Shot.FromBitmap(b));
                    var box = vision.Find();
                    for (int i = 0; i < Field.Cells && !box.IsEmpty; i++) Console.WriteLine(vision.Explain(box, i));
                }
                return 0;
            }
            if (args.Length == 6 && args[0] == "--learn")
            {
                using (var b = new Bitmap(args[1]))
                    foreach (var s in Balance.Learn(Shot.FromBitmap(b), new Rectangle(int.Parse(args[2]), int.Parse(args[3]), int.Parse(args[4]), int.Parse(args[5]))))
                        Console.WriteLine(s);
                return 0;
            }

            string temp = Path.Combine(Path.GetTempPath(), "snowman-tests-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(temp);
            Log.FilePath = Path.Combine(temp, "helper.log");
            try
            {
                VisionTests.Run(args.Length > 0 ? args[args.Length - 1] : "fixtures", Check);
                CoreTests.Run(temp, Check);
            }
            catch (Exception ex) { Check(false, "unexpected error: " + ex); }
            finally { Directory.Delete(temp, true); }
            Console.WriteLine("\n{0} passed, {1} failed", passed, failed);
            return failed == 0 ? 0 : 1;
        }
    }
}
