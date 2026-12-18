using System;
using System.ComponentModel;
using System.Drawing;
using System.Drawing.Imaging;
using System.Runtime.InteropServices;

namespace SnowmanHelper
{
    /// <summary>A BGRA picture in physical pixels. The buffer is reused between captures.</summary>
    public sealed class Shot
    {
        public int Width { get; private set; }
        public int Height { get; private set; }
        public byte[] Data { get; private set; } = new byte[0];

        void Resize(int width, int height)
        {
            Width = width;
            Height = height;
            if (Data.Length < width * height * 4) Data = new byte[width * height * 4];
        }

        public static Shot FromBitmap(Bitmap source)
        {
            var shot = new Shot();
            shot.Resize(source.Width, source.Height);
            var d = source.LockBits(new Rectangle(0, 0, source.Width, source.Height), ImageLockMode.ReadOnly, PixelFormat.Format32bppArgb);
            try { Marshal.Copy(d.Scan0, shot.Data, 0, shot.Width * shot.Height * 4); }
            finally { source.UnlockBits(d); }
            return shot;
        }

        public Bitmap ToBitmap()
        {
            var b = new Bitmap(Width, Height, PixelFormat.Format32bppRgb);
            var d = b.LockBits(new Rectangle(0, 0, Width, Height), ImageLockMode.WriteOnly, PixelFormat.Format32bppRgb);
            try { Marshal.Copy(Data, 0, d.Scan0, Width * Height * 4); }
            finally { b.UnlockBits(d); }
            return b;
        }

        public Shot Crop(Rectangle area)
        {
            var copy = new Shot();
            copy.Resize(area.Width, area.Height);
            for (int y = 0; y < area.Height; y++)
                Buffer.BlockCopy(Data, ((area.Y + y) * Width + area.X) * 4, copy.Data, y * area.Width * 4, area.Width * 4);
            return copy;
        }

        /// <summary>Copy with every channel multiplied, for very dark or very bright game settings.</summary>
        public Shot WithGain(double gain)
        {
            var table = new byte[256];
            for (int i = 0; i < 256; i++) table[i] = (byte)Math.Min(255, Math.Round(i * gain));
            var copy = new Shot();
            copy.Resize(Width, Height);
            for (int i = 0, n = Width * Height * 4; i < n; i++) copy.Data[i] = table[Data[i]];
            return copy;
        }

        /// <summary>Copies a part of the desktop. Throws when Windows refuses, for example on the lock screen.</summary>
        public void Capture(Rectangle area)
        {
            Resize(area.Width, area.Height);
            IntPtr screen = GetDC(IntPtr.Zero), memory = IntPtr.Zero, bitmap = IntPtr.Zero, old = IntPtr.Zero;
            if (screen == IntPtr.Zero) throw new Win32Exception("Экран недоступен.");
            try
            {
                memory = CreateCompatibleDC(screen);
                var info = new BitmapInfo
                {
                    Size = Marshal.SizeOf(typeof(BitmapInfo)), Width = area.Width, Height = -area.Height, Planes = 1, BitCount = 32
                };
                IntPtr bits;
                bitmap = CreateDIBSection(screen, ref info, 0, out bits, IntPtr.Zero, 0);
                if (memory == IntPtr.Zero || bitmap == IntPtr.Zero) throw new Win32Exception();
                old = SelectObject(memory, bitmap);
                if (!BitBlt(memory, 0, 0, area.Width, area.Height, screen, area.X, area.Y, 0x00CC0020)) throw new Win32Exception();
                GdiFlush();
                Marshal.Copy(bits, Data, 0, area.Width * area.Height * 4);
            }
            finally
            {
                if (old != IntPtr.Zero) SelectObject(memory, old);
                if (bitmap != IntPtr.Zero) DeleteObject(bitmap);
                if (memory != IntPtr.Zero) DeleteDC(memory);
                ReleaseDC(IntPtr.Zero, screen);
            }
        }

        [StructLayout(LayoutKind.Sequential)]
        struct BitmapInfo
        {
            public int Size, Width, Height;
            public short Planes, BitCount;
            public int Compression, SizeImage, XPels, YPels, Used, Important, Colors;
        }

        [DllImport("user32.dll")] static extern IntPtr GetDC(IntPtr window);
        [DllImport("user32.dll")] static extern int ReleaseDC(IntPtr window, IntPtr dc);
        [DllImport("gdi32.dll")] static extern IntPtr CreateCompatibleDC(IntPtr dc);
        [DllImport("gdi32.dll", SetLastError = true)]
        static extern IntPtr CreateDIBSection(IntPtr dc, ref BitmapInfo info, uint usage, out IntPtr bits, IntPtr section, uint offset);
        [DllImport("gdi32.dll")] static extern IntPtr SelectObject(IntPtr dc, IntPtr item);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr item);
        [DllImport("gdi32.dll")] static extern bool DeleteDC(IntPtr dc);
        [DllImport("gdi32.dll")] static extern bool GdiFlush();
        [DllImport("gdi32.dll", SetLastError = true)]
        static extern bool BitBlt(IntPtr target, int x, int y, int w, int h, IntPtr source, int sx, int sy, int operation);
    }
}
