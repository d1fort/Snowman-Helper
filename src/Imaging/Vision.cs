using System;
using System.Collections.Generic;
using System.Drawing;
using System.Linq;

namespace SnowmanHelper
{
    /// <summary>
    /// Finds the 6 × 5 grid by its vertical and horizontal edges and reads every cell.
    /// The reference size is 782 × 650 pixels: cells of 122 with a pitch of 132.
    /// </summary>
    public sealed class Vision
    {
        const double MinPitch = 58, MaxPitch = 300;
        static readonly double[] CellEdges = { 0, 6.0 / 132, 116.0 / 132, 122.0 / 132 };

        readonly int w, h;
        readonly byte[] px;

        /// <summary>0 strict, 1 normal, 2 soft.</summary>
        public int Sensitivity = 1;
        /// <summary>1 Snowman, 2 Turbo, 0 unknown. Set by <see cref="Read"/>.</summary>
        public int Mode { get; private set; }
        /// <summary>Number of cells accepted by the last or the best failed attempt.</summary>
        public int Partial { get; private set; }
        public Rectangle Candidate { get; private set; }
        /// <summary>Colours of the opened cells, see Round.Tones. Set by <see cref="Read"/>.</summary>
        public int[] Tones { get; private set; }
        int accepted;

        public Vision(Shot shot) { w = shot.Width; h = shot.Height; px = shot.Data; }

        sealed class Guess { public double Pitch, Score; public int X, Y; }

        // ---- Grid search ----

        static void Smooth(int[] a)
        {
            int before = a[0];
            for (int i = 1; i < a.Length - 1; i++)
            {
                int now = a[i];
                a[i] = 2 * now + before + a[i + 1];
                before = now;
            }
        }

        /// <summary>Sums of colour steps over the bluish pixels. Sampling every third line keeps the peaks.</summary>
        void Project(int[] x, int[] y)
        {
            int step = Math.Max(1, h / 360);
            for (int j = 1; j < h; j++)
            {
                bool row = j % step == 0;
                int k = (j * w + 1) * 4;
                for (int i = 1; i < w; i++, k += 4)
                {
                    bool column = i % step == 0;
                    if (!row && !column) continue;
                    int b = px[k], g = px[k + 1], r = px[k + 2];
                    if (b < 52 || b < r + 12 || b < g + 8) continue;
                    if (row) x[i] += Math.Min(100, Math.Abs(b - px[k - 4]) + Math.Abs(g - px[k - 3]) + Math.Abs(r - px[k - 2]));
                    if (column)
                    {
                        int up = k - w * 4;
                        y[j] += Math.Min(100, Math.Abs(b - px[up]) + Math.Abs(g - px[up + 1]) + Math.Abs(r - px[up + 2]));
                    }
                }
            }
            Smooth(x);
            Smooth(y);
        }

        static int[] Offsets(double pitch, int cells)
        {
            var offsets = new int[cells * 4];
            for (int i = 0; i < cells; i++)
                for (int j = 0; j < 4; j++) offsets[i * 4 + j] = (int)Math.Round(pitch * (i + CellEdges[j]));
            return offsets;
        }

        static int Locate(int[] edge, int[] offsets, int from, int to, int step, out double score)
        {
            int best = 0, high = 0;
            to = Math.Min(to, edge.Length - offsets[offsets.Length - 1] - 1);
            for (int x = Math.Max(0, from); x <= to; x += step)
            {
                int sum = 0;
                for (int k = 0; k < offsets.Length; k++) sum += edge[x + offsets[k]];
                if (sum > high) { best = x; high = sum; }
            }
            score = high;
            return best;
        }

        /// <summary>Maximum inside a window, so a slightly wrong size or position still meets the peak.</summary>
        static int[] Widen(int[] a, int radius)
        {
            var wide = new int[a.Length];
            for (int i = 0; i < a.Length; i++)
            {
                if (a[i] == 0) continue;
                for (int j = Math.Max(0, i - radius); j <= Math.Min(a.Length - 1, i + radius); j++) wide[j] = Math.Max(wide[j], a[i]);
            }
            return wide;
        }

        public Rectangle Find()
        {
            Partial = 0;
            Candidate = Rectangle.Empty;
            double limit = Math.Min(MaxPitch, Math.Min(w / 5.92, h / 4.92));
            if (limit < MinPitch) return Rectangle.Empty;
            int[] x = new int[w], y = new int[h];
            Project(x, y);

            // Coarse pass over every size with a tolerance proportional to the cell.
            int[] wx = null, wy = null;
            int ready = 0;
            var coarse = new List<Guess>();
            for (double p = MinPitch; p <= limit; p *= 1.004)
            {
                int radius = Math.Max(1, (int)Math.Round(p * 3 / 132));
                if (radius != ready) { wx = Widen(x, radius); wy = Widen(y, radius); ready = radius; }
                double a, b;
                var g = new Guess { Pitch = p };
                g.X = Locate(wx, Offsets(p, 6), 0, w, radius, out a);
                g.Y = Locate(wy, Offsets(p, 5), 0, h, radius, out b);
                g.Score = a * b / Math.Pow(p, 1.14);
                coarse.Add(g);
            }

            // Precise pass around every size. It is cheap because the position is already known.
            var fine = new List<Guess>();
            foreach (var g in coarse)
            {
                int reach = 2 * Math.Max(1, (int)Math.Round(g.Pitch * 3 / 132)) + 2;
                Guess top = null;
                for (double p = Math.Max(MinPitch, g.Pitch - .5); p <= Math.Min(limit, g.Pitch + .5); p += .25)
                {
                    double a, b;
                    var f = new Guess { Pitch = p };
                    f.X = Locate(x, Offsets(p, 6), g.X - reach, g.X + reach, 1, out a);
                    f.Y = Locate(y, Offsets(p, 5), g.Y - reach, g.Y + reach, 1, out b);
                    f.Score = a * b / Math.Pow(p, 1.14);
                    if (top == null || f.Score > top.Score) top = f;
                }
                if (top != null) fine.Add(top);
            }
            foreach (var g in fine.OrderByDescending(f => f.Score))
            {
                var box = new Rectangle(g.X, g.Y, (int)Math.Round(g.Pitch * 5.92424), (int)Math.Round(g.Pitch * 4.92424));
                if (box.Right > w || box.Bottom > h) continue;
                if (Read(box) != null) return box;
                if (accepted > Partial) { Partial = accepted; Candidate = box; }
            }
            return Rectangle.Empty;
        }

        // ---- Cells ----

        struct Counts
        {
            public int Violet, Light, Blue, Gold, Brown, Tag, Frame, Red, Inner, RedBack, RedRim, RedLight;
            public int Rim, RimPixels, Base, BasePixels, GoldInside;
        }

        readonly int[] rim = new int[256];

        /// <summary>A red background shows through the gaps of a dashed border, so only brighter pixels belong to the border.</summary>
        int Dashes(Counts c)
        {
            if (c.RedBack <= 1250) return c.RedRim;
            int sum = 0;
            for (int r = Math.Min(250, c.RedLight * 27 / (c.RedBack * 20)); r < 256; r++) sum += rim[r];
            return sum;
        }

        Counts Measure(int left, int top, double dx, double dy)
        {
            var c = new Counts();
            Array.Clear(rim, 0, rim.Length);
            for (int y = 0; y < 122; y++)
            {
                int yy = top + (int)(y * dy);
                if (yy >= h) break;
                for (int x = 0; x < 122; x++)
                {
                    int d = Math.Min(Math.Min(x, 121 - x), Math.Min(y, 121 - y));
                    if (d > 22 && y < 94) { x = 98; continue; }
                    int xx = left + (int)(x * dx);
                    if (xx >= w) break;
                    int k = (yy * w + xx) * 4, b = px[k], g = px[k + 1], r = px[k + 2];
                    bool gold = r > 184 && g > 96 && g < 215 && r > g + 34 && g > b + 50;
                    if (d >= 2 && d <= 4)
                    {
                        if (b - r > 65 && b - g > 60 && r < 70) c.Violet++;
                        if (b - r > 24 && b - r < 59 && r >= 51) c.Light++;
                    }
                    if (d >= 4 && d <= 9) { c.Rim += b; c.RimPixels++; }
                    if (d >= 13 && d <= 18) { c.Base += b; c.BasePixels++; }
                    if (d >= 5 && d <= 8 && b > 96 && b > r + 19 && b > g + 14) c.Inner++;
                    if (d < 6)
                    {
                        if (r > 174 && g < 116 && b < 142) c.Red++;
                        if (gold) c.Gold++;
                        if (r > 120 && r > g * 1.45 && r > b * 1.25 && g < b * 1.25) { c.RedRim++; rim[r]++; }
                        if (r > 145 && g < 128 && b < 145 || r > 130 && Math.Abs(r - g) < 22 && Math.Abs(g - b) < 22) c.Frame++;
                    }
                    if (d >= 7 && d <= 12 && gold) c.GoldInside++;
                    if (d >= 11 && d <= 22)
                    {
                        if (b > r + 19 && b > g + 14 && b > 55) c.Blue++;
                        if (r > g + 22 && g > b + 10 && r > 68) c.Brown++;
                        if (r > g * 1.45 && r > b * 1.3 && r > 45 && g < b * 1.25) { c.RedBack++; c.RedLight += r; }
                    }
                    if (y >= 94 && y <= 114 && x > 86 && x <= 115 && r > 180 && g > 180 && b > 180) c.Tag++;
                }
            }
            return c;
        }

        /// <summary>Returns thirty cell codes or null when the area does not look like the lottery.</summary>
        public int[] Read(Rectangle box)
        {
            accepted = 0;
            Mode = 0;
            if (box.Left < 0 || box.Top < 0 || box.Right > w || box.Bottom > h || box.Width < 270 || box.Height < 220) return null;
            int turbo = 0, normal = 0;
            double dx = box.Width / 782.0, dy = box.Height / 650.0;
            int blueNeed = Sensitivity == 0 ? 2670 : Sensitivity == 2 ? 2060 : 2420, tagNeed = Sensitivity == 0 ? 74 : Sensitivity == 2 ? 40 : 55;
            var s = new int[Field.Cells];
            Tones = new int[Field.Cells];
            for (int i = 0; i < Field.Cells; i++)
            {
                accepted = i;
                var c = Measure(box.Left + (int)Math.Round(i % 6 * 132 * dx), box.Top + (int)Math.Round(i / 6 * 132 * dy), dx, dy);
                if (c.Blue > blueNeed && c.Tag < 100)
                {
                    // A closed cell has a bright rim around a darker base.
                    if ((double)c.Rim / c.RimPixels - (double)c.Base / c.BasePixels < 4 || c.Inner < 65 || c.Gold > 60 || c.Red > 60) return null;
                    if (c.Violet > 650) turbo++;
                    else if (c.Light > 650) normal++;
                    continue;
                }
                if (c.Tag < tagNeed || c.Gold < 35 && c.Frame < 55) return null;
                // A glowing case background is gold as well; a real border is gold only at the edge.
                bool border = c.Gold >= 35 && !(c.GoldInside > c.Gold && c.Frame >= 55);
                s[i] = (c.Brown > 1250 ? 3 : 1) + (border ? 1 : 0);
                Tones[i] = (c.Brown > 1250 ? 6 : c.RedBack > 1250 ? 3 : 0) + (border ? 2 : Dashes(c) > 350 ? 1 : 0);
            }
            accepted = Field.Cells;
            Mode = turbo >= 3 && turbo > normal * 3 ? 2 : normal >= 3 && normal > turbo * 3 ? 1 : 0;
            return s;
        }

        /// <summary>Debug line with the raw colour counts of one cell.</summary>
        public string Explain(Rectangle box, int i)
        {
            double dx = box.Width / 782.0, dy = box.Height / 650.0;
            var c = Measure(box.Left + (int)Math.Round(i % 6 * 132 * dx), box.Top + (int)Math.Round(i / 6 * 132 * dy), dx, dy);
            return string.Format("{0} blue {1} brown {2} tag {3} gold {4} inside {5} frame {6} red {7} inner {8} redback {9} redrim {10}",
                Field.Name(i), c.Blue, c.Brown, c.Tag, c.Gold, c.GoldInside, c.Frame, c.Red, c.Inner, c.RedBack, Dashes(c));
        }
    }
}
