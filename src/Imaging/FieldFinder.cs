using System.Drawing;

namespace SnowmanHelper
{
    public sealed class FieldReading
    {
        public Rectangle Box;
        public int[] Cells;
        /// <summary>Colours of the opened cells, see Round.Tones.</summary>
        public int[] Tones;
        public int Mode;
    }

    /// <summary>
    /// Remembers the brightness that worked last time. After a failure the next call tries another one,
    /// so an unusual gamma costs a few extra scans instead of slowing down every scan.
    /// </summary>
    public sealed class FieldFinder
    {
        static readonly double[] Gains = { 1, 1.4, .78 };
        int gain;

        /// <summary>Cells accepted by the best failed attempt of the last search and its place.</summary>
        public int Partial { get; private set; }
        public Rectangle Candidate { get; private set; }

        Shot Prepare(Shot shot) { return gain == 0 ? shot : shot.WithGain(Gains[gain]); }

        public FieldReading Search(Shot shot, int sensitivity)
        {
            var vision = new Vision(Prepare(shot)) { Sensitivity = sensitivity };
            var box = vision.Find();
            Partial = vision.Partial;
            Candidate = vision.Candidate;
            if (!box.IsEmpty) return Read(vision, box);
            gain = (gain + 1) % Gains.Length;
            return null;
        }

        /// <summary>Reads a field whose place is already known.</summary>
        public FieldReading Track(Shot shot, Rectangle box, int sensitivity)
        {
            return Read(new Vision(Prepare(shot)) { Sensitivity = sensitivity }, box);
        }

        static FieldReading Read(Vision vision, Rectangle box)
        {
            var cells = vision.Read(box);
            return cells == null ? null : new FieldReading { Box = box, Cells = cells, Tones = vision.Tones, Mode = vision.Mode };
        }
    }
}
