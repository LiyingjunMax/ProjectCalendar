using System;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;
using static ProjectCalendar.Native.WindowApi;

namespace ProjectCalendar.Native
{
    /// <summary>
    /// Keeps the transparent WPF window at desktop level. No Explorer window is
    /// reparented, moved, hidden or modified, so restarting Explorer is safe.
    /// All methods run on the window's dispatcher.
    /// </summary>
    internal sealed partial class DesktopHost : IDisposable
    {
        private readonly Window window;
        private readonly HwndSource source;
        private readonly IntPtr handle;
        private readonly GlassBackdrop backdrop;
        private readonly HwndSource marker;
        private readonly string markerClass;
        private readonly DispatcherTimer timer;
        private readonly int taskbarMessage = RegisterWindowMessage("TaskbarCreated");
        private IntPtr icons;
        private int? savedX, savedY;
        private bool disposed, queued, moving, unlocked, raised, backdropDirty;

        public event EventHandler TaskbarCreated;

        public DesktopHost(Window desktop, int? savedX, int? savedY)
        {
            window = desktop ?? throw new ArgumentNullException(nameof(desktop));
            this.savedX = savedX;
            this.savedY = savedY;
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.ShowInTaskbar = false;
            window.ShowActivated = false;
            handle = new WindowInteropHelper(window).EnsureHandle();
            source = HwndSource.FromHwnd(handle);
            backdrop = new GlassBackdrop(handle);

            // Win+D can raise the desktop icon host above otherwise normal
            // windows. A hidden, unowned window at the bottom of the ordinary
            // Z band provides a stable reference even when focus changes.
            marker = new HwndSource(new HwndSourceParameters("Calendar.DesktopMarker", 1, 1)
            {
                WindowStyle = WsPopup,
                ExtendedWindowStyle = ExToolWindow | ExNoActivate
            });
            var name = new StringBuilder(256);
            GetClassName(marker.Handle, name, name.Capacity);
            markerClass = name.ToString();
            SetWindowPos(marker.Handle, Bottom, 0, 0, 0, 0, OrderOnly);

            timer = new DispatcherTimer(DispatcherPriority.Background, window.Dispatcher)
            {
                Interval = TimeSpan.FromMilliseconds(500)
            };
            timer.Tick += CheckLayer;
            source.AddHook(WindowMessage);
            window.IsVisibleChanged += VisibilityChanged;
            window.SizeChanged += SizeChanged;
            window.Closed += Closed;
            ApplyStyles();
            PositionDesktop();
            if (window.IsVisible) Start();
        }

        private void ApplyStyles()
        {
            // WPF supplies WS_EX_LAYERED for AllowsTransparency windows.
            // WS_EX_TRANSPARENT on such a window also passes clicks through
            // to windows on other threads, including the desktop icon view.
            int old = GetWindowLong(handle, ExStyle);
            int style = (old | ExToolWindow) & ~ExAppWindow;
            style = unlocked ? style & ~ExNoActivate : style | ExNoActivate;
            style = unlocked || acceptsPointer ? style & ~ExTransparent : style | ExTransparent;
            if (old == style) return;
            SetWindowLong(handle, ExStyle, style);
            SetWindowPos(handle, Top, 0, 0, 0, 0, OrderOnly | NoZOrder | FrameChanged);
        }

        public bool IsFrosted => backdrop.Enabled;

        public void SetFrosted(bool value)
        {
            if (!disposed) backdrop.SetFrosted(value);
        }

        public void SetUnlocked(bool value)
        {
            if (disposed || value == unlocked) return;
            if (value) StopPointer();
            if (unlocked && window.IsVisible) RememberPosition();
            unlocked = value;
            ApplyStyles();
            Refresh();
            if (!value) StartPointer();
        }

        public void GetPosition(out int x, out int y)
        {
            if (!disposed && !IsIconic(handle) && GetWindowRect(handle, out RectPx rect))
            {
                x = rect.Left;
                y = rect.Top;
                return;
            }
            x = savedX ?? 0;
            y = savedY ?? 0;
        }

        public void ResetPosition()
        {
            savedX = savedY = null;
            Refresh();
        }

        private void RememberPosition()
        {
            GetPosition(out int x, out int y);
            savedX = x;
            savedY = y;
        }

        private void Start()
        {
            ApplyStyles();
            backdrop.Refresh();
            Refresh();
            QueueRefresh();
            timer.Start();
            StartPointer();
        }

        private void VisibilityChanged(object sender, DependencyPropertyChangedEventArgs e)
        {
            if (window.IsVisible) Start();
            else
            {
                timer.Stop();
                StopPointer();
            }
        }

        private void SizeChanged(object sender, SizeChangedEventArgs e) => QueueRefresh();
        private void Closed(object sender, EventArgs e) => Dispose();

        private void QueueRefresh()
        {
            if (queued || disposed) return;
            queued = true;
            window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(() =>
            {
                queued = false;
                if (backdropDirty && !disposed)
                {
                    backdropDirty = false;
                    backdrop.Refresh();
                }
                Refresh();
            }));
        }

        public void Refresh()
        {
            if (disposed || moving || !window.IsVisible) return;
            PositionDesktop();
            if (unlocked)
                SetWindowPos(handle, Topmost, 0, 0, 0, 0, OrderOnly);
            else
                UpdateLayer(true);
        }

        private IntPtr WindowMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (disposed) return IntPtr.Zero;
            if (!unlocked && pointerTimer != null && HandlePointerMessage(msg, wParam, lParam, out var result))
            {
                handled = true;
                return result;
            }
            if (msg == taskbarMessage && msg != 0)
            {
                icons = IntPtr.Zero;
                backdropDirty = true;
                QueueRefresh();
                TaskbarCreated?.Invoke(this, EventArgs.Empty);
            }
            switch (msg)
            {
                case 0x0084: // WM_NCHITTEST
                    if (!unlocked) { handled = true; return new IntPtr(-1); } // HTTRANSPARENT
                    break;
                case 0x0112: // WM_SYSCOMMAND / SC_MINIMIZE
                    if (!unlocked && (wParam.ToInt64() & 0xfff0) == 0xf020) handled = true;
                    break;
                case 0x0231: // WM_ENTERSIZEMOVE
                    moving = true;
                    break;
                case 0x0232: // WM_EXITSIZEMOVE
                    moving = false;
                    RememberPosition();
                    QueueRefresh();
                    break;
                case 0x007e: // WM_DISPLAYCHANGE
                case 0x001a: // WM_SETTINGCHANGE (also sent when the taskbar moves)
                case 0x031a: // WM_THEMECHANGED
                case 0x031e: // WM_DWMCOMPOSITIONCHANGED
                    backdropDirty = true;
                    QueueRefresh();
                    break;
                case 0x02e0: // WM_DPICHANGED
                    QueueRefresh();
                    break;
            }
            return IntPtr.Zero;
        }

        private static bool HasIcons(IntPtr h) =>
            h != IntPtr.Zero && IsWindowVisible(h) &&
            FindWindowEx(h, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero;

        private static IntPtr FindIcons()
        {
            var shell = GetShellWindow();
            if (shell == IntPtr.Zero || HasIcons(shell)) return shell;
            GetWindowThreadProcessId(shell, out uint explorer);
            var candidate = IntPtr.Zero;
            while ((candidate = FindWindowEx(IntPtr.Zero, candidate, "WorkerW", null)) != IntPtr.Zero)
            {
                GetWindowThreadProcessId(candidate, out uint pid);
                if (pid == explorer && HasIcons(candidate)) return candidate;
            }
            return IntPtr.Zero;
        }

        private void CheckLayer(object sender, EventArgs e)
        {
            if (!unlocked && !moving && !disposed) UpdateLayer(false);
        }

        private void UpdateLayer(bool force)
        {
            if (IsIconic(handle))
            {
                ShowWindow(handle, 4); // SW_SHOWNOACTIVATE
                force = true;
            }
            if (!HasIcons(icons))
            {
                icons = FindIcons();
                force |= icons != IntPtr.Zero;
            }
            PlaceInDesktopLayer(force);
        }

        private void PlaceInDesktopLayer(bool force)
        {
            bool onDesktop = icons != IntPtr.Zero &&
                FindWindowEx(IntPtr.Zero, icons, markerClass, null) == marker.Handle;
            if (!force && raised == onDesktop) return;
            raised = onDesktop;
            timer.Interval = TimeSpan.FromMilliseconds(onDesktop ? 150 : 500);
            if (!onDesktop)
            {
                SetWindowPos(handle, Bottom, 0, 0, 0, 0, OrderOnly);
                return;
            }

            // Place immediately above the icon host while Show Desktop is
            // active. Avoid inheriting topmost from an unrelated tray window.
            bool topBand = (GetWindowLong(icons, ExStyle) & ExTopmost) != 0;
            if (!topBand && (GetWindowLong(handle, ExStyle) & ExTopmost) != 0)
                SetWindowPos(handle, Bottom, 0, 0, 0, 0, OrderOnly);
            IntPtr before = GetWindow(icons, GwPrevious);
            if (before == handle) return;
            if (before == IntPtr.Zero || ((GetWindowLong(before, ExStyle) & ExTopmost) != 0) != topBand)
                before = topBand ? Topmost : Top;
            SetWindowPos(handle, before, 0, 0, 0, 0, OrderOnly | NoOwnerZOrder);
        }

        private static bool MonitorAt(PointPx point, out MonitorInfo info, out double scale)
        {
            IntPtr monitor = MonitorFromPoint(point, MonitorDefaultToNearest);
            info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            scale = 1;
            if (!GetMonitorInfo(monitor, ref info)) return false;
            if (GetDpiForMonitor(monitor, 0, out uint dpi, out _) == 0 && dpi > 0)
                scale = dpi / 96.0;
            return true;
        }

        private static int Clamp(int value, int start, int end) => Math.Max(start, Math.Min(end, value));

        private static void LimitSize(Window target, RectPx area, double scale, int inset)
        {
            target.MaxWidth = Math.Max(1, Math.Floor((area.Width - 2 * inset) / scale));
            target.MaxHeight = Math.Max(1, Math.Floor((area.Height - 2 * inset) / scale));
        }

        private void PositionDesktop()
        {
            // The origin always belongs to the primary screen. Preserve saved
            // negative coordinates on monitors to its left or above it.
            var point = new PointPx(savedX ?? 0, savedY ?? 0);
            if (!MonitorAt(point, out MonitorInfo monitor, out double scale)) return;
            var area = monitor.Work;
            if (pointerTimer == null) LimitSize(window, area, scale, 0);
            else
            {
                // A week with tasks may add rows and exceed the work area.
                // Fit the whole design uniformly without changing its saved zoom.
                double fit = Math.Min(area.Width / baseWidth, area.Height / baseHeight) / scale;
                window.MaxWidth = Math.Max(1, Math.Floor(baseWidth * fit));
                window.MaxHeight = Math.Max(1, Math.Floor(baseHeight * fit));
            }
            if (!GetWindowRect(handle, out RectPx r) || IsIconic(handle)) return;
            int inset = (int)Math.Round(24 * scale);
            int x = Clamp(savedX ?? area.Right - inset - r.Width, area.Left, area.Right - r.Width);
            int y = Clamp(savedY ?? area.Top + inset, area.Top, area.Bottom - r.Height);
            if (x != r.Left || y != r.Top)
                SetWindowPos(handle, Top, x, y, 0, 0, MoveOnly);
        }

        public static void ShowPopup(Window popup)
        {
            GetCursorPos(out PointPx cursor);
            popup.ShowInTaskbar = false;
            popup.ShowActivated = true;
            popup.Topmost = true;
            popup.WindowStartupLocation = WindowStartupLocation.Manual;
            IntPtr h = new WindowInteropHelper(popup).EnsureHandle();
            if (MonitorAt(cursor, out MonitorInfo monitor, out double scale))
            {
                int gap = (int)Math.Round(8 * scale);
                LimitSize(popup, monitor.Work, scale, gap);
                // Move to the target monitor before showing. WPF may resize
                // on receiving WM_DPICHANGED or measuring SizeToContent.
                PlacePopup(h, monitor, gap);
                popup.Show();
                popup.UpdateLayout();
                PlacePopup(h, monitor, gap);
            }
            else popup.Show();
            SetForegroundWindow(h);
            popup.Activate();
        }

        private static void PlacePopup(IntPtr h, MonitorInfo monitor, int gap)
        {
            if (!GetWindowRect(h, out RectPx r)) return;
            var work = monitor.Work;
            // Windows places the notification area at the right end of a
            // horizontal taskbar and the bottom end of a vertical one.
            int x = work.Left > monitor.Bounds.Left ? work.Left + gap : work.Right - gap - r.Width;
            int y = work.Top > monitor.Bounds.Top ? work.Top + gap : work.Bottom - gap - r.Height;
            SetWindowPos(h, Top, Math.Max(x, work.Left), Math.Max(y, work.Top), 0, 0, MoveOnly);
        }

        public void Dispose()
        {
            if (disposed) return;
            RememberPosition();
            disposed = true;
            DisposePointer();
            timer.Stop();
            timer.Tick -= CheckLayer;
            window.IsVisibleChanged -= VisibilityChanged;
            window.SizeChanged -= SizeChanged;
            window.Closed -= Closed;
            if (!source.IsDisposed)
            {
                source.RemoveHook(WindowMessage);
                backdrop.SetFrosted(false);
            }
            marker.Dispose();
        }
    }
}
