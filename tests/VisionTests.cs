using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.Drawing;
using System.Drawing.Drawing2D;
using System.Drawing.Imaging;
using System.IO;
using System.Linq;

namespace SnowmanHelper
{
    /// <summary>
    /// Runs the recognizer on real screenshots from tests/fixtures. The file name holds the expected result:
    /// name_mode_balance_board.png, for example "turbo_2_2_320010030100000001101010000000.png".
    /// </summary>
    static class VisionTests
    {
        sealed class Variant
        {
            public string Name;
            public double Scale = 1;
            public int X, Y, Jpeg;
            public float Gain = 1;
        }

        static readonly Variant[] variants =
        {
            new Variant { Name = "original" },
            new Variant { Name = "1280 x 720", Scale = 1 / 1.5 },
            new Variant { Name = "window 0.75", Scale = .75, X = 200, Y = 90 },
            new Variant { Name = "1600 x 900", Scale = 1 / 1.2 },
            new Variant { Name = "window 0.9", Scale = .9, X = 77, Y = 33 },
            new Variant { Name = "2560 x 1440", Scale = 4 / 3.0 },
            new Variant { Name = "3840 x 2160", Scale = 2 },
            new Variant { Name = "dark 0.8", Gain = .8f },
            new Variant { Name = "dark 0.65", Gain = .65f },
            new Variant { Name = "bright 1.2", Gain = 1.2f },
            new Variant { Name = "bright 1.4", Gain = 1.4f },
            new Variant { Name = "jpeg 70", Jpeg = 70 },
            new Variant { Name = "jpeg 40", Jpeg = 40 }
        };

        static Bitmap Make(Bitmap source, Variant v)
        {
            var b = new Bitmap(v.Scale > 1 ? (int)(1920 * v.Scale) : 1920, v.Scale > 1 ? (int)(1080 * v.Scale) : 1080, PixelFormat.Format32bppArgb);
            using (var g = Graphics.FromImage(b))
            using (var a = new ImageAttributes())
            {
                g.Clear(Color.Black);
                g.InterpolationMode = InterpolationMode.HighQualityBicubic;
                var m = new ColorMatrix();
                m.Matrix00 = m.Matrix11 = m.Matrix22 = v.Gain;
                a.SetColorMatrix(m);
                g.DrawImage(source, new Rectangle(v.X, v.Y, (int)(source.Width * v.Scale), (int)(source.Height * v.Scale)),
                    0, 0, source.Width, source.Height, GraphicsUnit.Pixel, a);
            }
            if (v.Jpeg == 0) return b;
            using (b)
            using (var memory = new MemoryStream())
            using (var p = new EncoderParameters(1))
            {
                p.Param[0] = new EncoderParameter(System.Drawing.Imaging.Encoder.Quality, (long)v.Jpeg);
                b.Save(memory, ImageCodecInfo.GetImageEncoders().First(c => c.MimeType == "image/jpeg"), p);
                using (var t = new Bitmap(memory))
                {
                    var copy = new Bitmap(t.Width, t.Height, PixelFormat.Format32bppArgb);
                    using (var g = Graphics.FromImage(copy)) g.DrawImage(t, 0, 0, t.Width, t.Height);
                    return copy;
                }
            }
        }

        internal static void Run(string folder, Action<bool, string> check)
        {
            var files = Directory.Exists(folder) ? Directory.GetFiles(folder, "*.png") : new string[0];
            if (files.Length == 0) Console.WriteLine("SKIP  screenshots: no files in " + folder);
            foreach (var file in files)
            {
                var part = Path.GetFileNameWithoutExtension(file).Split('_');
                using (var source = new Bitmap(file))
                {
                    foreach (var v in variants)
                        using (var b = Make(source, v)) One(part, v.Name, Shot.FromBitmap(b), check);
                    foreach (var v in variants.Where(v => v.Jpeg == 0))
                        using (var b = Make(source, v)) Framed(part, v.Name, b, check);
                    if (part[0] == "turbo")
                        foreach (var v in variants.Where(v => v.Jpeg == 0 && v.Gain == 1))
                            using (var b = Make(source, v)) GreyBorder(v.Name, b, check);
                    Digits(part[0], Shot.FromBitmap(source), check);
                }
            }
            var blank = new Bitmap(1920, 1080);
            using (var g = Graphics.FromImage(blank)) g.Clear(Color.DarkBlue);
            check(new Vision(Shot.FromBitmap(blank)).Find().IsEmpty, "plain blue screen is not a field");
        }

        /// <summary>The only red item on the screenshot has a red border. Here the same border becomes grey.</summary>
        static void GreyBorder(string name, Bitmap image, Action<bool, string> check)
        {
            var field = new FieldFinder().Search(Shot.FromBitmap(image), 1);
            if (field == null) return;
            double pitch = field.Box.Width / 782.0 * 132;
            int left = field.Box.X + (int)(2 * pitch), top = field.Box.Y + (int)(3 * pitch), size = (int)(pitch * 122 / 132);
            using (var b = (Bitmap)image.Clone())
            {
                for (int y = 0; y < size; y++)
                    for (int x = 0; x < size; x++)
                    {
                        if (Math.Min(Math.Min(x, size - 1 - x), Math.Min(y, size - 1 - y)) > size / 17) continue;
                        var c = b.GetPixel(left + x, top + y);
                        if (c.R > 160 && c.G < 130) b.SetPixel(left + x, top + y, Color.FromArgb(150, 150, 150));
                    }
                var again = new FieldFinder().Search(Shot.FromBitmap(b), 1);
                string got = again == null ? "-" : again.Tones[20].ToString();
                check(got == "3", "turbo, grey border on red, " + name + ": " + got);
            }
        }

        static void One(string[] part, string name, Shot shot, Action<bool, string> check)
        {
            var finder = new FieldFinder();
            var times = new List<double>();
            FieldReading read = null;
            for (int i = 0; i < 5; i++)
            {
                var sw = Stopwatch.StartNew();
                // The finder tries another brightness after every failure, like the live scanner does.
                read = finder.Search(shot, 1);
                times.Add(sw.Elapsed.TotalMilliseconds);
                if (read == null) continue;
            }
            string board = read == null ? "-" : string.Concat(read.Cells);
            int? coins = null;
            if (read != null)
            {
                var area = Balance.Area(read.Box, new Rectangle(0, 0, shot.Width, shot.Height));
                coins = Balance.Read(shot.Crop(area), read.Box.Width / 782.0);
            }
            string want = part[1] + " " + part[2] + " " + part[3], got = (read == null ? 0 : read.Mode) + " " + coins + " " + board;
            if (part[0] == "turbo")
            {
                string tones = read == null ? "-" : string.Concat(read.Tones);
                check(tones == "620000070100000000104010000000", part[0] + ", colours, " + name + ": " + tones);
            }
            check(got == want, string.Format("{0}, {1}: {2:F0} ms{3}", part[0], name, times.OrderBy(t => t).ElementAt(2), got == want ? "" : "   got " + got));
        }

        /// <summary>The optional frame over the game must not change what the recognizer reads, wherever it is drawn.</summary>
        static void Framed(string[] part, string name, Bitmap image, Action<bool, string> check)
        {
            var clean = new FieldFinder();
            FieldReading field = null;
            for (int i = 0; i < 5 && field == null; i++) field = clean.Search(Shot.FromBitmap(image), 1);
            if (field == null) { check(false, part[0] + ", frame, " + name + ": no field"); return; }
            var hidden = Enumerable.Range(0, Field.Cells).Where(i => field.Cells[i] == 0).ToArray();
            var lost = new List<string>();
            foreach (int cell in hidden)
                using (var b = (Bitmap)image.Clone())
                {
                    using (var g = Graphics.FromImage(b))
                    {
                        g.SmoothingMode = SmoothingMode.AntiAlias;
                        foreach (int k in new[] { hidden[(Array.IndexOf(hidden, cell) + 1) % hidden.Length], cell })
                        {
                            float width;
                            var r = Rings.Place(field.Box, k, k == cell, out width);
                            r.Offset(field.Box.Location);
                            using (var pen = new Pen(k == cell ? Color.FromArgb(96, 225, 202) : Color.FromArgb(241, 246, 255), width))
                                g.DrawRectangle(pen, r.X, r.Y, r.Width, r.Height);
                        }
                    }
                    var shot = Shot.FromBitmap(b);
                    var track = clean.Track(shot.Crop(field.Box), new Rectangle(Point.Empty, field.Box.Size), 1);
                    FieldReading again = null;
                    var finder = new FieldFinder();
                    for (int i = 0; i < 5 && again == null; i++) again = finder.Search(shot, 1);
                    if (track == null || track.Mode != field.Mode || !track.Cells.SequenceEqual(field.Cells)) lost.Add("track " + Field.Name(cell));
                    if (again == null || again.Mode != field.Mode || !again.Cells.SequenceEqual(field.Cells)) lost.Add("search " + Field.Name(cell));
                }
            check(lost.Count == 0, part[0] + ", frame, " + name + (lost.Count == 0 ? "" : ": " + string.Join(", ", lost)));
        }

        /// <summary>Puts other numbers on the real badge, using digits from the same screenshot.</summary>
        static void Digits(string name, Shot shot, Action<bool, string> check)
        {
            if (name != "turbo") return;
            // Left, top, width, height of the glyphs 0–8 on the Turbo screenshot.
            int[][] glyph =
            {
                new[] { 1028, 220, 8, 9 }, new[] { 435, 500, 4, 11 }, new[] { 1745, 43, 9, 12 }, new[] { 418, 535, 8, 11 },
                new[] { 423, 500, 9, 11 }, new[] { 427, 688, 7, 11 }, new[] { 450, 535, 8, 11 }, new[] { 428, 535, 7, 11 }, new[] { 440, 733, 7, 9 }
            };
            foreach (string number in new[] { "0", "7", "10", "148", "2350", "6807", "50318", "999", "69" })
            {
                using (var full = shot.ToBitmap())
                using (var badge = new Bitmap(150, 60))
                {
                    using (var g = Graphics.FromImage(badge))
                    {
                        g.Clear(Color.FromArgb(106, 88, 85));
                        g.DrawImage(full, new Rectangle(0, 8, 48, 42), new Rectangle(1695, 28, 48, 42), GraphicsUnit.Pixel);
                        int x = 50;
                        foreach (char c in number)
                        {
                            int d = c == '9' ? 6 : c - '0';
                            var r = glyph[d];
                            int tall = 12, wide = d == 1 ? 4 : 9;
                            using (var cut = full.Clone(new Rectangle(r[0], r[1], r[2], r[3]), PixelFormat.Format32bppArgb))
                            {
                                if (c == '9') cut.RotateFlip(RotateFlipType.Rotate180FlipNone);
                                Recolor(cut);
                                g.DrawImage(cut, new Rectangle(x, 23, wide, tall), 0, 0, cut.Width, cut.Height, GraphicsUnit.Pixel);
                            }
                            x += wide + 2;
                        }
                    }
                    int? read = Balance.Read(Shot.FromBitmap(badge), 1);
                    check(read == int.Parse(number), "balance " + number + (read == int.Parse(number) ? "" : "   got " + read));
                }
            }
        }

        /// <summary>Maps the glyph brightness to the colours of the badge.</summary>
        static void Recolor(Bitmap b)
        {
            int low = 255, high = 0;
            Func<int, int, int> light = (x, y) => { var c = b.GetPixel(x, y); return (c.R * 30 + c.G * 59 + c.B * 11) / 100; };
            for (int x = 0; x < b.Width; x++) for (int y = 0; y < b.Height; y++) { low = Math.Min(low, light(x, y)); high = Math.Max(high, light(x, y)); }
            for (int x = 0; x < b.Width; x++)
                for (int y = 0; y < b.Height; y++)
                {
                    double a = (light(x, y) - low) / (double)Math.Max(1, high - low);
                    b.SetPixel(x, y, Color.FromArgb((int)(106 + 130 * a), (int)(88 + 117 * a), (int)(85 + 89 * a)));
                }
        }
    }
}
