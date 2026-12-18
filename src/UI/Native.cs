using System;
using System.Drawing;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace SnowmanHelper
{
    static class Native
    {
        [StructLayout(LayoutKind.Sequential)] struct Rect { public int Left, Top, Right, Bottom; }

        [DllImport("user32.dll")] internal static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr window, out int id);
        [DllImport("user32.dll")] internal static extern bool RegisterHotKey(IntPtr window, int id, uint modifiers, uint key);
        [DllImport("user32.dll")] internal static extern bool UnregisterHotKey(IntPtr window, int id);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr window, out Rect r);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] static extern int GetWindowLong(IntPtr window, int index);
        [DllImport("user32.dll")] static extern int SetWindowLong(IntPtr window, int index, int value);
        [DllImport("dwmapi.dll")] static extern int DwmSetWindowAttribute(IntPtr window, int attribute, ref int value, int size);

        internal const int HotKeyMessage = 0x312;

        static IntPtr Handle(Window w) { return new WindowInteropHelper(w).EnsureHandle(); }

        /// <summary>Window bounds in physical pixels.</summary>
        internal static Rectangle Bounds(Window w)
        {
            Rect r;
            return GetWindowRect(Handle(w), out r) ? Rectangle.FromLTRB(r.Left, r.Top, r.Right, r.Bottom) : Rectangle.Empty;
        }

        internal static void Move(Window w, int x, int y) { SetWindowPos(Handle(w), IntPtr.Zero, x, y, 0, 0, 0x15); } // no size, z-order, activation

        internal static void Place(Window w, Rectangle r) { SetWindowPos(Handle(w), new IntPtr(-1), r.X, r.Y, r.Width, r.Height, 0x10); } // topmost, no activation

        /// <summary>Mouse clicks pass through to the window below; the window never takes focus.</summary>
        internal static void ClickThrough(Window w)
        {
            const int style = -20, transparent = 0x20, tool = 0x80, noActivate = 0x8000000;
            var h = Handle(w);
            SetWindowLong(h, style, GetWindowLong(h, style) | transparent | tool | noActivate);
        }

        /// <summary>Dark title bar; older versions ignore the attribute.</summary>
        internal static void Dark(Window w)
        {
            int value = 1;
            DwmSetWindowAttribute(Handle(w), 20, ref value, 4);
        }
    }
}
