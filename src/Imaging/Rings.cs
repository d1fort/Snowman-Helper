using System.Drawing;

namespace SnowmanHelper
{
    /// <summary>
    /// Geometry of the frame around a recommended cell. It lies in the gap between the cells,
    /// so the recognizer, which sees the screen together with the frame, still reads the field.
    /// </summary>
    public static class Rings
    {
        /// <summary>Centre line of the frame relative to the top left corner of the field, in physical pixels.</summary>
        public static RectangleF Place(Rectangle field, int cell, bool best, out float width)
        {
            float z = field.Width / 782f, away;
            width = (best ? 3.4f : 1.4f) * z;
            away = (best ? .8f : 1.6f) * z + width / 2;
            return new RectangleF(cell % 6 * 132 * z - away, cell / 6 * 132 * z - away, 122 * z + 2 * away, 122 * z + 2 * away);
        }
    }
}
