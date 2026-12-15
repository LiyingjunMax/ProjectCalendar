using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using static ProjectCalendar.Native.WindowApi;

namespace ProjectCalendar.Native
{
    // Optional .\Run.ps1 -Clear or -Glass. A non-activating, opaque synthetic stripe
    // pattern briefly appears in a corner away from the mouse. No screenshots
    // are collected. Sample only owned test pixels; abort on any occlusion.
    internal static class GlassChecks
    {
        [DllImport("dwmapi.dll")] private static extern int DwmFlush();
        [DllImport("user32.dll")] private static extern IntPtr WindowFromPoint(PointPx point);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr dc);
        [DllImport("gdi32.dll")] private static extern uint GetPixel(IntPtr dc, int x, int y);

        private static Window Create(int x, int y, int w, int h, FrameworkElement content,
                                     bool passthrough, out IntPtr hwnd)
        {
            var window = new Window
            {
                AllowsTransparency = true, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
                Background = Brushes.Transparent, ShowInTaskbar = false, ShowActivated = false,
                WindowStartupLocation = WindowStartupLocation.Manual, Width = w, Height = h,
                Left = x, Top = y, Content = content
            };
            hwnd = new WindowInteropHelper(window).EnsureHandle();
            int style = GetWindowLong(hwnd, ExStyle) | ExToolWindow | ExNoActivate;
            SetWindowLong(hwnd, ExStyle, passthrough ? style | ExTransparent : style);
            window.Show();
            SetWindowPos(hwnd, Topmost, x, y, w, h, NoActivate);
            return window;
        }

        private static double Sample(IntPtr background, IntPtr glass, out double mean, bool edges = false)
        {
            var frame = new DispatcherFrame();
            var wait = new DispatcherTimer(DispatcherPriority.ContextIdle) { Interval=TimeSpan.FromMilliseconds(30) };
            wait.Tick += (s, e) => { wait.Stop(); frame.Continue=false; };
            wait.Start();
            Dispatcher.PushFrame(frame);
            if (DwmFlush() != 0 || !IsWindowVisible(background) || !IsWindowVisible(glass)
                || !GetWindowRect(background, out RectPx rect) || rect.Width != 128 || rect.Height != 76
                || !GetWindowRect(glass, out RectPx cover) || cover.Left != rect.Left + 8 || cover.Top != rect.Top + 8)
                throw new InvalidOperationException("Synthetic windows are not in position.");
            GetCursorPos(out PointPx cursor);
            if (cursor.X >= rect.Left - 50 && cursor.X <= rect.Right + 50 &&
                cursor.Y >= rect.Top - 50 && cursor.Y <= rect.Bottom + 50)
                throw new InvalidOperationException("Pointer approached the test patch.");
            double dark = 0, light = 0;
            var dc = GetDC(IntPtr.Zero);
            try
            {
                for (int i = 0; i < 12; i++)
                {
                    // Alternate the last dark pixel and first light pixel
                    // across each stripe boundary when checking sharpness.
                    int offset = edges ? 43 + 8 * (i / 2) + (i & 1) : 42 + 4 * i;
                    var pt = new PointPx(rect.Left + offset, rect.Top + 38);
                    var over = WindowFromPoint(pt);
                    if (over != background) throw new InvalidOperationException(over == glass ? "Overlay intercepted input." : "Test patch obscured.");
                    uint value = GetPixel(dc, pt.X, pt.Y);
                    if (value == 0xffffffff || WindowFromPoint(pt) != background)
                        throw new InvalidOperationException("Test patch unavailable.");
                    double green = (value >> 8) & 0xff;
                    if ((i & 1) == 0) dark += green / 6; else light += green / 6;
                }
            }
            finally { ReleaseDC(IntPtr.Zero, dc); }
            mean = (dark + light) / 2;
            return Math.Abs(light - dark);
        }

        private static void CheckClear(IntPtr background, IntPtr glass, Border panel, GlassBackdrop effect)
        {
            const byte alpha = 26; // 10.2% dark tint
            const double transmission = 1 - alpha / 255.0;
            effect.SetFrosted(false);
            panel.Background = Brushes.Transparent;
            double reference = Sample(background, glass, out double uniformMean, true);
            panel.Background = new SolidColorBrush(Color.FromArgb(alpha, 20, 28, 41));
            double center = Sample(background, glass, out double tintedMean);
            double edge = Sample(background, glass, out _, true);
            Console.WriteLine("Clear: original={0:F1}, tinted center={1:F1}, adjacent edge={2:F1}, contrast retained={3:P1}",
                reference, center, edge, edge / reference);
            double expectedMean = uniformMean * transmission + 28 * (1 - transmission);
            if (effect.Enabled || Math.Abs(reference - 66) > 2 || Math.Abs(center - reference * transmission) > 2 ||
                Math.Abs(edge - center) > 1 || Math.Abs(tintedMean - expectedMean) > 2)
                throw new InvalidOperationException("Clear-mode tint or one-pixel edge contrast did not match alpha blending.");
        }

        internal static void Run(bool checkClear, bool checkBlur)
        {
            var monitor = MonitorFromPoint(new PointPx(0, 0), MonitorDefaultToNearest);
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (!GetMonitorInfo(monitor, ref info) || GetDpiForMonitor(monitor, 0, out uint dpi, out _) != 0 || dpi != 96)
                throw new InvalidOperationException("The optional 4-pixel test pattern requires 100% primary-screen scaling.");
            GetCursorPos(out PointPx cursor);
            int x = cursor.X > info.Work.Width / 2 ? info.Work.Left + 2 : info.Work.Right - 130;
            int y = info.Work.Bottom - 78;
            var dark = new SolidColorBrush(Color.FromRgb(41, 70, 105));
            var light = new SolidColorBrush(Color.FromRgb(82, 136, 182));
            var bands = new Canvas { Background = dark, SnapsToDevicePixels = true };
            for (int i = 4; i < 128; i += 8)
            {
                var stripe = new Border { Width = 4, Height = 76, Background = light };
                Canvas.SetLeft(stripe, i);
                bands.Children.Add(stripe);
            }
            var panel = new Border { CornerRadius = new CornerRadius(12),
                Background = new SolidColorBrush(Color.FromArgb(46, 20, 28, 41)) };
            Window back = null, front = null;
            try
            {
                back = Create(x, y, 128, 76, bands, false, out IntPtr background);
                front = Create(x + 8, y + 8, 112, 60, panel, true, out IntPtr glass);
                var effect = new GlassBackdrop(glass);
                if (checkClear) CheckClear(background, glass, panel, effect);
                if (!checkBlur) return;
                panel.Background = new SolidColorBrush(Color.FromArgb(46, 20, 28, 41));
                double plain = Sample(background, glass, out _);
                effect.SetFrosted(true);
                if (!effect.Enabled) throw new InvalidOperationException("Enable transparency on Windows 10 for the optical test.");
                double blur = Sample(background, glass, out double original);
                dark.Color = Color.FromRgb(81, 110, 145);
                light.Color = Color.FromRgb(122, 176, 222);
                double shifted = Sample(background, glass, out double brighter);
                effect.SetFrosted(false);
                double clear = Sample(background, glass, out _);
                Console.WriteLine("Stripe contrast plain={0:F1}, blur={1:F1}, shifted={2:F1}, clear={3:F1}; brightness change={4:F1}",
                    plain, blur, shifted, clear, brighter - original);
                if (plain < 35 || blur > 5 || shifted > 5 || clear < 35 || brighter - original < 20)
                    throw new InvalidOperationException("Real-time blur or clear restoration failed.");
            }
            finally
            {
                front?.Close();
                back?.Close();
            }
        }
    }
}
