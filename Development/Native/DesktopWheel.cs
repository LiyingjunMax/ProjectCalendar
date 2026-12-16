using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Threading;
using static ProjectCalendar.Native.WindowApi;

namespace ProjectCalendar.Native
{
    internal sealed partial class DesktopHost
    {
        // Some Windows configurations route wheel input to the focused application.
        // Listen only while our non-activating calendar is actually under the pointer.
        private static readonly DependencyProperty WheelActionProperty = DependencyProperty.RegisterAttached(
            "WheelAction", typeof(Action<int, bool, int>), typeof(DesktopHost), new PropertyMetadata(null));

        internal static void SetWheelAction(UIElement area, Action<int, bool, int> action)
        {
            area.SetValue(WheelActionProperty, action);
            SetInteractive(area, action != null);
        }

        private UIElement wheelTarget;
        private WheelProc wheelProc;
        private IntPtr wheelHook;
        private bool wheelRequested;
        private const int WhMouseLl = 14, MouseWheelMessage = 0x020a;

        private delegate IntPtr WheelProc(int code, IntPtr message, IntPtr data);

        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(PointPx point);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SetWindowsHookEx(int type, WheelProc callback, IntPtr module, uint thread);
        [DllImport("user32.dll")] private static extern bool UnhookWindowsHookEx(IntPtr hook);
        [DllImport("user32.dll")] private static extern IntPtr CallNextHookEx(IntPtr hook, int code, IntPtr message, IntPtr data);
        [DllImport("kernel32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr GetModuleHandle(string name);

        private void SetWheelCapture(bool enable)
        {
            if (wheelRequested == enable) return;
            wheelRequested = enable;
            if (enable)
            {
                if (wheelProc == null) wheelProc = OnWheelInput;
                // If unavailable, ordinary WM_MOUSEWHEEL and WPF routing still work.
                wheelHook = SetWindowsHookEx(WhMouseLl, wheelProc, GetModuleHandle(null), 0);
            }
            else if (wheelHook != IntPtr.Zero)
            {
                UnhookWindowsHookEx(wheelHook);
                wheelHook = IntPtr.Zero;
            }
        }

        private IntPtr OnWheelInput(int code, IntPtr message, IntPtr data)
        {
            if (code == 0 && message == (IntPtr)MouseWheelMessage && !disposed && wheelRequested && drag == null)
            {
                var point = Marshal.PtrToStructure<PointPx>(data);
                int delta = (short)(Marshal.ReadInt32(data, 8) >> 16);
                // Preserve the input time even when a layout pass delays dispatch.
                int timestamp = Marshal.ReadInt32(data, 16); // MSLLHOOKSTRUCT.time
                if (TryQueueZoom(point, delta, timestamp)) return (IntPtr)1; // no second WM_MOUSEWHEEL
            }
            return CallNextHookEx(wheelHook, code, message, data);
        }

        private bool TryQueueZoom(PointPx point, int delta, int timestamp)
        {
            if (delta == 0 || !window.IsVisible || window.IsMouseCaptureWithin ||
                WindowFromPoint(point) != handle || GetAsyncKeyState(1) < 0 || GetAsyncKeyState(2) < 0 ||
                GetAsyncKeyState(0x10) < 0 || GetAsyncKeyState(0x12) < 0) return false;

            // Recheck the hit at event time. A fast move can beat the hover timer.
            HitAt(point, out UIElement area);
            var change = area?.GetValue(WheelActionProperty) as Action<int, bool, int>;
            if (change == null) return false;
            bool fine = GetAsyncKeyState(0x11) < 0;
            // Never build the month grids or write preferences in the input callback.
            window.Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(() =>
            {
                if (!disposed && !unlocked && window.IsVisible && drag == null) change(delta, fine, timestamp);
            }));
            return true;
        }
    }
}
