using System;
using System.Runtime.InteropServices;
using System.Text;

namespace ProjectCalendar.Native
{
    // All coordinates crossing this boundary are virtual desktop pixels, including negative origins.
    internal static class WindowApi
    {
        internal static readonly IntPtr Top = IntPtr.Zero;
        internal static readonly IntPtr Bottom = new IntPtr(1);
        internal static readonly IntPtr Topmost = new IntPtr(-1);
        internal const int ExStyle = -20;
        internal const int ExTopmost = 0x00000008;
        internal const int ExTransparent = 0x00000020;
        internal const int ExToolWindow = 0x00000080;
        internal const int ExAppWindow = 0x00040000;
        internal const int ExNoActivate = 0x08000000;
        internal const int WsPopup = unchecked((int)0x80000000);
        internal const uint NoSize = 1, NoMove = 2, NoZOrder = 4, NoActivate = 0x10, FrameChanged = 0x20;
        internal const uint NoOwnerZOrder = 0x200;
        internal const uint OrderOnly = NoMove | NoSize | NoActivate;
        internal const uint MoveOnly = NoSize | NoZOrder | NoActivate | NoOwnerZOrder;
        internal const uint GwPrevious = 3;
        internal const uint MonitorDefaultToNearest = 2;

        [StructLayout(LayoutKind.Sequential)]
        internal struct PointPx
        {
            public int X, Y;
            public PointPx(int x, int y) { X = x; Y = y; }
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct RectPx
        {
            public int Left, Top, Right, Bottom;
            public int Width => Right - Left;
            public int Height => Bottom - Top;
        }

        [StructLayout(LayoutKind.Sequential)]
        internal struct MonitorInfo
        {
            public int Size;
            public RectPx Bounds, Work;
            public uint Flags;
        }

        [DllImport("user32.dll")] internal static extern bool GetCursorPos(out PointPx point);
        [DllImport("user32.dll")] internal static extern short GetAsyncKeyState(int key);
        [DllImport("user32.dll")] internal static extern IntPtr GetCapture();
        [DllImport("user32.dll")] internal static extern IntPtr SetCapture(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool ReleaseCapture();
        [DllImport("user32.dll")] internal static extern IntPtr MonitorFromPoint(PointPx pt, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("shcore.dll")] internal static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
        [DllImport("user32.dll")] internal static extern bool GetWindowRect(IntPtr hwnd, out RectPx rect);
        [DllImport("user32.dll")] internal static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int w, int h, uint flags);
        [DllImport("user32.dll")] internal static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern IntPtr GetShellWindow();
        [DllImport("user32.dll")] internal static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] internal static extern bool ShowWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")] internal static extern IntPtr GetWindow(IntPtr hwnd, uint cmd);
        [DllImport("user32.dll")] internal static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint pid);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string className, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern int GetClassName(IntPtr hwnd, StringBuilder name, int count);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        internal static extern int RegisterWindowMessage(string name);
        // GWL_EXSTYLE is a 32-bit field on both 32-bit and 64-bit Windows.
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] internal static extern int SetWindowLong(IntPtr hwnd, int index, int value);
    }
}
