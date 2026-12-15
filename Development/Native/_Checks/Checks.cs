using System;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using static ProjectCalendar.Native.WindowApi;

namespace ProjectCalendar.Native
{
    // Run independently via .\Run.ps1 in a normal Windows desktop session.
    // All test windows are hidden or fully transparent and non-activating.
    // No simulated input, Explorer restart, display changes, or tray icons.
    internal static partial class Checks
    {
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll", CharSet = CharSet.Unicode)]
        private static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wp, IntPtr lp);

        private const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        private const int LockedStyle = ExTransparent | ExNoActivate | ExToolWindow | 0x80000; // WS_EX_LAYERED
        private static int passed;

        // Inspect private state in this standalone harness without test-only
        // branches in the shipped program.
        private static T Read<T>(DesktopHost host, string field) =>
            (T)typeof(DesktopHost).GetField(field, Private).GetValue(host);
        private static void Write(DesktopHost host, string field, object value) =>
            typeof(DesktopHost).GetField(field, Private).SetValue(host, value);
        private static void Call(DesktopHost host, string method, params object[] args) =>
            typeof(DesktopHost).GetMethod(method, Private).Invoke(host, args);

        private static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException(message);
            passed++;
        }

        private static Window NewWidget(int size) => new Window
        {
            AllowsTransparency = true, WindowStyle = WindowStyle.None, ResizeMode = ResizeMode.NoResize,
            Width = size, Height = size, Opacity = 0, Background = Brushes.Transparent,
            ShowActivated = false, ShowInTaskbar = false
        };

        private static void DrainDispatcher()
        {
            var frame = new DispatcherFrame();
            Dispatcher.CurrentDispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle,
                new Action(() => frame.Continue = false));
            Dispatcher.PushFrame(frame);
        }

        private static void CheckRealLayer(Window window, DesktopHost host, IntPtr hwnd, string phase)
        {
            var icons = Read<IntPtr>(host, "icons");
            Check(icons != IntPtr.Zero, "Explorer desktop unavailable; run from a Windows desktop session.");
            Check(!Read<bool>(host, "raised"), "Leave Show Desktop mode before running these checks.");
            int distance = 0;
            var previous = GetWindow(icons, GwPrevious);
            while (previous != IntPtr.Zero && previous != hwnd && distance < 4096)
            {
                distance++;
                previous = GetWindow(previous, GwPrevious);
            }
            Check(previous == hwnd, phase + ": widget is behind desktop icons.");
            Check(distance < 20, phase + ": widget is not near the bottom of the Z order.");
            int style = GetWindowLong(hwnd, ExStyle);
            Check((style & (LockedStyle | ExTopmost | ExAppWindow)) == LockedStyle, phase + ": unexpected extended styles.");
            Check(!window.Topmost && GetForegroundWindow() != hwnd, phase + ": window activated or promoted.");
            Console.WriteLine("OK  {0}  (intervening HWNDs {1}, style 0x{2:X})", phase, distance, style);
        }

        private static void CheckExplorer()
        {
            var window = NewWidget(4);
            using (var host = new DesktopHost(window, 0, 0))
            {
                var hwnd = new WindowInteropHelper(window).Handle;
                window.Show();
                DrainDispatcher();
                Check(IsWindowVisible(hwnd) && window.Opacity == 0, "Unexpected test window visibility.");
                CheckRealLayer(window, host, hwnd, "initial show");
                Check(!host.IsFrosted, "Desktop backdrop should start clear.");
                host.SetFrosted(true);
                bool supported = host.IsFrosted;
                CheckRealLayer(window, host, hwnd, supported ? "frosted" : "frosted fallback");
                host.SetUnlocked(true);
                int unlocked = GetWindowLong(hwnd, ExStyle);
                host.SetUnlocked(false);
                DrainDispatcher();
                Check((unlocked & (ExTransparent | ExNoActivate | ExTopmost)) == ExTopmost, "Unlock failed.");
                CheckRealLayer(window, host, hwnd, "lock after unlock");
                window.Hide();
                DrainDispatcher();
                window.Show();
                DrainDispatcher();
                CheckRealLayer(window, host, hwnd, "hide and show");
                window.Width = 9;
                window.Height = 7;
                DrainDispatcher();
                CheckRealLayer(window, host, hwnd, "resize");
                Call(host, "UpdateLayer", false);
                CheckRealLayer(window, host, hwnd, "layer check");
                bool gotRestart = false;
                host.TaskbarCreated += (s, e) => gotRestart = true;
                // Messages only reach our own HWND, never another app or the shell.
                SendMessage(hwnd, RegisterWindowMessage("TaskbarCreated"), IntPtr.Zero, IntPtr.Zero);
                DrainDispatcher();
                Check(gotRestart, "TaskbarCreated ignored.");
                CheckRealLayer(window, host, hwnd, "local TaskbarCreated");
                SendMessage(hwnd, 0x007e, IntPtr.Zero, IntPtr.Zero);
                DrainDispatcher();
                CheckRealLayer(window, host, hwnd, "local WM_DISPLAYCHANGE");
                Check(supported == host.IsFrosted, "Lost backdrop state during layer changes.");
                host.SetFrosted(false);
                Check(!host.IsFrosted, "Could not return to clear mode.");
                window.Close();
            }
        }

        private static void CheckShowDesktop(DesktopHost host, IntPtr hwnd)
        {
            var marker = Read<HwndSource>(host, "marker");
            var markerName = Read<string>(host, "markerClass");
            Check(!IsWindowVisible(marker.Handle), "Marker should be hidden.");
            Check(FindWindowEx(IntPtr.Zero, IntPtr.Zero, markerName, null) == marker.Handle, "Marker class is ambiguous.");
            // Substitute a hidden window for the shell instead of invoking Win+D.
            using (var fake = new HwndSource(new HwndSourceParameters("CalendarTest.Shell", 1, 1)
                { WindowStyle = WsPopup, ExtendedWindowStyle = ExToolWindow | ExNoActivate }))
            {
                Write(host, "icons", fake.Handle);
                foreach (var order in new[] { Top, Topmost })
                {
                    SetWindowPos(fake.Handle, order, 0, 0, 0, 0, OrderOnly);
                    Call(host, "PlaceInDesktopLayer", false);
                    Check(Read<bool>(host, "raised"), "Simulated Show Desktop not detected.");
                    Check(GetWindow(fake.Handle, GwPrevious) == hwnd, "Widget should be immediately above raised desktop.");
                    Check(((GetWindowLong(hwnd, ExStyle) & ExTopmost) != 0) == (order == Topmost), "Unexpected Z band.");
                    SetWindowPos(fake.Handle, Bottom, 0, 0, 0, 0, OrderOnly);
                    Call(host, "PlaceInDesktopLayer", false);
                    Check(!Read<bool>(host, "raised"), "Simulated desktop did not return to bottom.");
                    Check((GetWindowLong(hwnd, ExStyle) & ExTopmost) == 0, "Widget remains topmost.");
                }
            }
            Console.WriteLine("OK  simulated Show Desktop and return, ordinary and topmost bands");
        }

        private static void CheckGeometry()
        {
            var window = NewWidget(280);
            using (var host = new DesktopHost(window, null, null))
            {
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                Check(!IsWindowVisible(hwnd), "Geometry checks must stay hidden.");
                var monitor = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                var primary = MonitorFromPoint(new PointPx(0, 0), MonitorDefaultToNearest);
                GetMonitorInfo(primary, ref monitor);
                GetDpiForMonitor(primary, 0, out uint dpi, out _);
                int gap = (int)Math.Round(24 * dpi / 96.0);
                host.GetPosition(out int x, out int y);
                GetWindowRect(hwnd, out RectPx rect);
                Check(x == monitor.Work.Right - gap - rect.Width && y == monitor.Work.Top + gap, "Default inset on primary screen.");
                Write(host, "savedX", 30000);
                Write(host, "savedY", 30000);
                Call(host, "PositionDesktop");
                host.GetPosition(out x, out y);
                GetWindowRect(hwnd, out rect);
                GetMonitorInfo(MonitorFromPoint(new PointPx(30000, 30000), MonitorDefaultToNearest), ref monitor);
                Check(x == monitor.Work.Right - rect.Width && y == monitor.Work.Bottom - rect.Height, "Failed to clamp off-screen point.");
                Write(host, "savedX", 200);
                Write(host, "savedY", 111);
                Call(host, "PositionDesktop");
                host.GetPosition(out x, out y);
                Check(x == 200 && y == 111, "Saved screen point changed.");
                CheckShowDesktop(host, hwnd);

                var move = typeof(DesktopHost).GetMethod("PlacePopup", BindingFlags.NonPublic | BindingFlags.Static);
                var second = new MonitorInfo
                {
                    Bounds = new RectPx { Left = -1920, Top = -80, Right = 0, Bottom = 1000 },
                    Work = new RectPx { Left = -1920, Top = -80, Right = 0, Bottom = 952 }
                };
                move.Invoke(null, new object[] { hwnd, second, 8 });
                host.GetPosition(out x, out y);
                GetWindowRect(hwnd, out rect);
                Check(x == -8 - rect.Width && y == 952 - rect.Height - 8, "Bottom taskbar and negative origin.");
                second.Work = new RectPx { Left = -1870, Top = -80, Right = 0, Bottom = 1000 };
                move.Invoke(null, new object[] { hwnd, second, 8 });
                host.GetPosition(out x, out y);
                Check(x == -1870 + 8 && y == 1000 - rect.Height - 8, "Left taskbar.");
                second.Work = new RectPx { Left = -1920, Top = -20, Right = 0, Bottom = 1000 };
                move.Invoke(null, new object[] { hwnd, second, 8 });
                host.GetPosition(out x, out y);
                Check(x == -8 - rect.Width && y == -20 + 8, "Top taskbar.");
                Console.WriteLine("OK  primary inset, saved positions, off-screen recovery, synthetic taskbar geometries");
                var marker = Read<HwndSource>(host, "marker");
                window.Close();
                Check(marker.IsDisposed, "Marker did not close.");
            }
        }

        [STAThread]
        private static int Main(string[] args)
        {
            try
            {
                bool clear = Array.IndexOf(args, "--clear") >= 0;
                bool glass = Array.IndexOf(args, "--glass") >= 0;
                // -Clear alone never turns on blur, even for the layer tests.
                if (!clear || glass)
                {
                    CheckGeometry();
                    CheckExplorer();
                    CheckInteractions();
                    Console.WriteLine("{0} native desktop checks passed.", passed);
                }
                if (clear || glass) GlassChecks.Run(clear, glass);
                return 0;
            }
            catch (Exception e)
            {
                Console.Error.WriteLine(e);
                return 1;
            }
        }
    }
}
