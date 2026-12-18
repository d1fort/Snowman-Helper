using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace SnowmanHelper
{
    /// <summary>
    /// Reads the number of coals above the right side of the board. The amber coal icon is the anchor,
    /// the digits next to it are compared with samples of the game font.
    /// </summary>
    public static class Balance
    {
        const int GridX = 8, GridY = 12;

        
        static readonly double[][] samples = Glyphs.Samples.Select(s => Blur(Parse(s))).ToArray();

        static double[] Parse(string text) { return text.Select(c => (c - (double)'0') / 9).ToArray(); }

        public static Rectangle Area(Rectangle box, Rectangle screen)
        {
            double z = box.Width / 782.0;
            return Rectangle.Intersect(screen,
                new Rectangle(box.Right + (int)(30 * z), box.Top - (int)(249 * z), (int)(720 * z), (int)(108 * z)));
        }

        static int Light(Shot s, int x, int y)
        {
            int k = (y * s.Width + x) * 4;
            return (s.Data[k] * 11 + s.Data[k + 1] * 59 + s.Data[k + 2] * 30) / 100;
        }

        /// <param name="z">Size of the interface relative to 1920 × 1080.</param>
        public static int? Read(Shot shot, double z)
        {
            int w = shot.Width, h = shot.Height;
            var icon = new bool[w, h];
            for (int y = 0; y < h; y++)
                for (int x = 0; x < w; x++)
                {
                    int k = (y * w + x) * 4, b = shot.Data[k], g = shot.Data[k + 1], r = shot.Data[k + 2];
                    icon[x, y] = r >= 120 && r > g + 28 && g > b + 35 && b < r * .62;
                }
            var queue = new Queue<Point>();
            for (int i = w - 1; i >= 0; i--)
                for (int j = 0; j < h; j++)
                {
                    if (!icon[i, j]) continue;
                    icon[i, j] = false;
                    queue.Enqueue(new Point(i, j));
                    int l = i, r = i, t = j, b = j, count = 0;
                    while (queue.Count > 0)
                    {
                        var a = queue.Dequeue();
                        count++;
                        l = Math.Min(l, a.X); r = Math.Max(r, a.X);
                        t = Math.Min(t, a.Y); b = Math.Max(b, a.Y);
                        for (int x = Math.Max(0, a.X - 1); x <= Math.Min(w - 1, a.X + 1); x++)
                            for (int y = Math.Max(0, a.Y - 1); y <= Math.Min(h - 1, a.Y + 1); y++)
                                if (icon[x, y]) { icon[x, y] = false; queue.Enqueue(new Point(x, y)); }
                    }
                    int iw = r - l + 1, ih = b - t + 1;
                    if (count < 50 * z * z || iw < 10 * z || iw > 26 * z || ih < 6 * z || ih > 26 * z) continue;
                    int? value = Number(shot, r, (t + b) / 2, z);
                    if (value.HasValue) return value;
                }
            return null;
        }

        static int? Number(Shot shot, int right, int middle, double z)
        {
            int x0 = right + (int)Math.Max(2, 5 * z), x1 = Math.Min(shot.Width, right + (int)(120 * z));
            int y0 = Math.Max(0, middle - (int)(10 * z)), y1 = Math.Min(shot.Height, middle + (int)(11 * z));
            if (x1 - x0 < 12 * z || y1 - y0 < 12 * z) return null;

            // The badge is translucent, so both levels are measured near the icon.
            var near = new List<int>();
            for (int y = y0; y < y1; y++) for (int x = x0; x < Math.Min(x1, x0 + (int)(30 * z)); x++) near.Add(Light(shot, x, y));
            near.Sort();
            int back = near[near.Count / 2], peak = near[near.Count - 1 - near.Count / 60];
            if (peak - back < 45) return null;
            double cut = back + .42 * (peak - back);

            int start = -1, last = right, value = 0, digits = 0;
            for (int x = x0; x < x1; x++)
            {
                bool ink = false;
                for (int y = y0; y < y1 && !ink; y++) ink = Light(shot, x, y) > cut;
                if (ink)
                {
                    if (start < 0) start = x;
                    if (x - start > 16 * z) return null;
                    continue;
                }
                if (start < 0)
                {
                    if (x - last > (digits == 0 ? 20 : 8) * z) break;
                    continue;
                }
                int digit = Digit(shot, start, x, y0, y1, back, peak, cut, z);
                if (digit < 0 || ++digits > 7) return null;
                value = value * 10 + digit;
                last = x;
                start = -1;
            }
            // An unfinished digit means that the number is cut off or covered.
            return digits > 0 && start < 0 && value <= 1000000 ? value : (int?)null;
        }

        static int Digit(Shot shot, int x0, int x1, int y0, int y1, int back, int peak, double cut, double z)
        {
            var box = Bounds(shot, x0, x1, y0, y1, cut);
            if (box.Height < 8 * z || box.Height > 16 * z) return -1;
            if (box.Width < .5 * box.Height) return 1;
            int best = -1;
            double high = 0, second = 0;
            // Smoothing moves the visible edge by about half a pixel.
            var looks = Trims.Select(t => Blur(Normalize(shot,
                RectangleF.FromLTRB(box.Left, box.Top + t[0], box.Right, box.Bottom - t[1]), back, peak))).ToArray();
            for (int d = 0; d < 10; d++)
            {
                if (d == 1) continue;
                double score = looks.Max(g => Likeness(g, samples[d]));
                if (score > high) { second = high; high = score; best = d; }
                else second = Math.Max(second, score);
            }
            return high >= .72 && high - second >= .04 ? best : -1;
        }

        internal static Rectangle Bounds(Shot shot, int x0, int x1, int y0, int y1, double cut)
        {
            int top = y1, low = y0;
            for (int y = y0; y < y1; y++)
                for (int x = x0; x < x1; x++)
                    if (Light(shot, x, y) > cut) { top = Math.Min(top, y); low = Math.Max(low, y); }
            return Rectangle.FromLTRB(x0, top, x1, Math.Max(top, low + 1));
        }

        static readonly float[][] Trims = { new[] { 0f, 0f }, new[] { .6f, 0f }, new[] { 0f, .6f }, new[] { .6f, .6f } };

        static double[] Blur(double[] a)
        {
            var b = new double[a.Length];
            if (a.Length == 0) return b;
            for (int y = 0; y < GridY; y++)
                for (int x = 0; x < GridX; x++)
                {
                    double sum = 0, weight = 0;
                    for (int j = Math.Max(0, y - 1); j <= Math.Min(GridY - 1, y + 1); j++)
                        for (int i = Math.Max(0, x - 1); i <= Math.Min(GridX - 1, x + 1); i++)
                        {
                            double k = (i == x ? 2 : 1) * (j == y ? 2 : 1);
                            sum += k * a[j * GridX + i];
                            weight += k;
                        }
                    b[y * GridX + x] = sum / weight;
                }
            return b;
        }

        /// <summary>Average brightness of the glyph on a fixed grid.</summary>
        internal static double[] Normalize(Shot shot, RectangleF box, int back, int peak)
        {
            const int fine = 4;
            var cells = new double[GridX * GridY];
            for (int y = 0; y < GridY * fine; y++)
                for (int x = 0; x < GridX * fine; x++)
                {
                    double fx = box.Left + (x + .5) * box.Width / (GridX * fine) - .5, fy = box.Top + (y + .5) * box.Height / (GridY * fine) - .5;
                    int ix = (int)Math.Floor(fx), iy = (int)Math.Floor(fy);
                    double ax = fx - ix, ay = fy - iy, sum = 0;
                    for (int q = 0; q < 4; q++)
                    {
                        int px = Math.Max(0, Math.Min(shot.Width - 1, ix + q % 2)), py = Math.Max(0, Math.Min(shot.Height - 1, iy + q / 2));
                        sum += Light(shot, px, py) * (q % 2 == 0 ? 1 - ax : ax) * (q / 2 == 0 ? 1 - ay : ay);
                    }
                    cells[y / fine * GridX + x / fine] += Math.Max(0, Math.Min(1, (sum - back) / (peak - back))) / (fine * fine);
                }
            return cells;
        }

        /// <summary>Correlation of two glyphs.</summary>
        static double Likeness(double[] a, double[] b)
        {
            double ma = a.Average(), mb = b.Average(), ab = 0, aa = 0, bb = 0;
            for (int i = 0; i < a.Length; i++)
            {
                ab += (a[i] - ma) * (b[i] - mb);
                aa += (a[i] - ma) * (a[i] - ma);
                bb += (b[i] - mb) * (b[i] - mb);
            }
            return aa == 0 || bb == 0 ? 0 : ab / Math.Sqrt(aa * bb);
        }

        /// <summary>Prints every glyph of a text line in the format of <see cref="Glyphs.Samples"/>.</summary>
        public static IEnumerable<string> Learn(Shot shot, Rectangle line)
        {
            var all = new List<int>();
            for (int y = line.Top; y < line.Bottom; y++) for (int x = line.Left; x < line.Right; x++) all.Add(Light(shot, x, y));
            all.Sort();
            int back = all[all.Count / 2], peak = all[all.Count - 1 - all.Count / 60];
            double cut = back + .42 * (peak - back);
            for (int x = line.Left, start = -1; x <= line.Right; x++)
            {
                bool ink = false;
                for (int y = line.Top; x < line.Right && y < line.Bottom && !ink; y++) ink = Light(shot, x, y) > cut;
                if (ink && start < 0) start = x;
                if (ink || start < 0) continue;
                var box = Bounds(shot, start, x, line.Top, line.Bottom, cut);
                yield return box + " " + string.Concat(Normalize(shot, box, back, peak).Select(v => (char)('0' + (int)Math.Round(v * 9))));
                start = -1;
            }
        }
    }
}
