using System;
using System.Windows;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using static ProjectCalendar.Native.WindowApi;

namespace ProjectCalendar.Native
{
    internal sealed partial class DesktopHost
    {
        // Buttons are detected automatically. These two flags also cover
        // custom controls and the one grip that may move the widget.
        private static readonly DependencyProperty MoveHandleProperty =
            DependencyProperty.RegisterAttached("MoveHandle", typeof(bool), typeof(DesktopHost), new PropertyMetadata(false));
        private static readonly DependencyProperty InteractiveProperty =
            DependencyProperty.RegisterAttached("Interactive", typeof(bool), typeof(DesktopHost), new PropertyMetadata(false));
        public static void SetMoveHandle(UIElement element, bool value) => element.SetValue(MoveHandleProperty, value);
        public static void SetInteractive(UIElement element, bool value) => element.SetValue(InteractiveProperty, value);

        public event Action<double> ScaleChanged;
        public event Action PlacementChanged;

        [Flags]
        private enum Hit { None = 0, Left = 1, Right = 2, Top = 4, Bottom = 8, Move = 16, Button = 32 }

        private const int HoldMilliseconds = 300;
        private DispatcherTimer pointerTimer;
        private bool acceptsPointer, hitDirty;
        private double baseWidth, baseHeight, cornerRadius;
        private PointPx lastPoint;
        private Hit hover;
        private Drag drag;

        private sealed class Drag
        {
            public Hit Target;
            public PointPx Start;
            public RectPx Original, Area;
            public double Dpi, Scale;
            public int Started;
            public bool Changed;
        }

        public void EnableInteractions(double width, double height, double corner = 22)
        {
            if (disposed) return;
            if (width <= 0 || height <= 0) throw new ArgumentOutOfRangeException(nameof(width));
            bool changed = width != baseWidth || height != baseHeight || corner != cornerRadius;
            if (changed) FinishDrag();
            baseWidth = width;
            baseHeight = height;
            cornerRadius = Math.Max(0, corner);
            if (pointerTimer == null)
            {
                pointerTimer = new DispatcherTimer(DispatcherPriority.Input, window.Dispatcher);
                pointerTimer.Tick += TrackPointer;
                window.LayoutUpdated += InvalidateHit;
                window.AddHandler(Mouse.QueryCursorEvent, new QueryCursorEventHandler(QueryCursor), true);
            }
            StartPointer();
            if (changed) QueueRefresh();
        }

        private void StartPointer()
        {
            if (pointerTimer == null || disposed || unlocked || !window.IsVisible) return;
            hitDirty = true;
            pointerTimer.Interval = TimeSpan.FromMilliseconds(16);
            pointerTimer.Start();
        }

        private void StopPointer()
        {
            SetWheelCapture(false);
            wheelTarget = null;
            if (pointerTimer == null) return;
            pointerTimer.Stop();
            FinishDrag();
            SetHover(Hit.None);
        }

        private void DisposePointer()
        {
            if (pointerTimer == null) return;
            StopPointer();
            pointerTimer.Tick -= TrackPointer;
            window.LayoutUpdated -= InvalidateHit;
            window.RemoveHandler(Mouse.QueryCursorEvent, new QueryCursorEventHandler(QueryCursor));
        }

        private void InvalidateHit(object sender, EventArgs args) => hitDirty = true;

        private void SetHover(Hit target)
        {
            hover = target;
            bool receive = target != Hit.None;
            if (acceptsPointer == receive) return;
            acceptsPointer = receive;
            if (!disposed) ApplyStyles();
        }

        private void TrackPointer(object sender, EventArgs args)
        {
            if (disposed || !GetCursorPos(out PointPx p))
            {
                SetWheelCapture(false);
                return;
            }
            if (drag != null)
            {
                SetWheelCapture(false);
                // Background windows can lose capture when the pointer leaves
                // the HWND. Observe only the mouse button for our own gesture.
                UpdateDrag(p);
                if (GetAsyncKeyState(SystemParameters.SwapButtons ? 2 : 1) >= 0) FinishDrag();
                return;
            }
            if (window.IsMouseCaptureWithin)
            {
                SetWheelCapture(false);
                return;
            }
            UpdatePointer(p);
            // Occlusion can change even while the pointer stays still.
            SetWheelCapture(wheelTarget != null && WindowFromPoint(p) == handle);
        }

        private void UpdatePointer(PointPx p)
        {
            // WS_EX_TRANSPARENT suppresses WM_MOUSEMOVE, even over the buttons.
            // Check position while visible, doing a visual hit test only after
            // movement/layout changes, and only within the physical rectangle.
            if (hitDirty || lastPoint.X != p.X || lastPoint.Y != p.Y)
            {
                hitDirty = false;
                lastPoint = p;
                SetHover(HitAt(p, out wheelTarget));
            }
        }

        private Hit Pick(PointPx point) => HitAt(point, out _);

        private Hit HitAt(PointPx point, out UIElement wheelArea)
        {
            wheelArea = null;
            if (!GetWindowRect(handle, out RectPx r) || point.X < r.Left || point.X >= r.Right ||
                point.Y < r.Top || point.Y >= r.Bottom) return Hit.None;
            Point local = window.PointFromScreen(new Point(point.X, point.Y));
            Hit edge = PickEdge(local.X, local.Y, window.ActualWidth, window.ActualHeight);
            if (edge != Hit.None) return edge;
            DependencyObject target = window.InputHitTest(local) as DependencyObject;
            Hit hit = Hit.None;
            while (target != null && target != window)
            {
                if ((bool)target.GetValue(MoveHandleProperty)) return Hit.Move;
                if (target is ButtonBase) hit = Hit.Button;
                if ((bool)target.GetValue(InteractiveProperty))
                {
                    if (target.GetValue(WheelActionProperty) != null) wheelArea = target as UIElement;
                    return Hit.Button;
                }
                target = target is Visual ? VisualTreeHelper.GetParent(target) : LogicalTreeHelper.GetParent(target);
            }
            return hit;
        }

        private Hit PickEdge(double x, double y, double w, double h)
        {
            const double grip = 7;
            double dx = Math.Min(x, w - x), dy = Math.Min(y, h - y);
            if (dx < 0 || dy < 0) return Hit.None;
            double radius = cornerRadius * Math.Min(w / baseWidth, h / baseHeight);
            double end = Math.Max(14, radius);
            var horizontal = x < w / 2 ? Hit.Left : Hit.Right;
            var vertical = y < h / 2 ? Hit.Top : Hit.Bottom;
            if (dx < end && dy < end)
            {
                double a = Math.Max(0, radius - dx), b = Math.Max(0, radius - dy);
                double inset = a == 0 && b == 0 ? Math.Min(dx, dy) : radius - Math.Sqrt(a * a + b * b);
                return inset >= 0 && inset <= grip ? horizontal | vertical : Hit.None;
            }
            return dx < grip ? horizontal : dy < grip ? vertical : Hit.None;
        }

        private void QueryCursor(object sender, QueryCursorEventArgs e)
        {
            switch (drag?.Target ?? hover)
            {
                case Hit.Left: case Hit.Right: e.Cursor = Cursors.SizeWE; break;
                case Hit.Top: case Hit.Bottom: e.Cursor = Cursors.SizeNS; break;
                case Hit.Left | Hit.Top: case Hit.Right | Hit.Bottom: e.Cursor = Cursors.SizeNWSE; break;
                case Hit.Left | Hit.Bottom: case Hit.Right | Hit.Top: e.Cursor = Cursors.SizeNESW; break;
                case Hit.Move: e.Cursor = Cursors.SizeAll; break;
                default: return;
            }
            e.Handled = true;
        }

        private static PointPx MessagePosition(IntPtr value)
        {
            int packed = unchecked((int)value.ToInt64());
            return new PointPx((short)packed, (short)(packed >> 16));
        }

        private bool HandlePointerMessage(int msg, IntPtr wParam, IntPtr lParam, out IntPtr result)
        {
            result = IntPtr.Zero;
            switch (msg)
            {
                case 0x0021: // WM_MOUSEACTIVATE: deliver the click without taking focus.
                    result = new IntPtr(3);
                    return true;
                case 0x0084: // WM_NCHITTEST, signed screen coordinates
                    var p = MessagePosition(lParam);
                    var hit = drag?.Target ?? (window.IsMouseCaptureWithin ? Hit.Button : Pick(p));
                    result = new IntPtr(hit == Hit.None ? -1 : 1); // HTTRANSPARENT or HTCLIENT
                    return true;
                case 0x020a: // WM_MOUSEWHEEL, screen coordinates even on a non-activating window
                    if (drag != null || !window.IsVisible) return false;
                    var point = MessagePosition(lParam);
                    var local = window.PointFromScreen(new Point(point.X, point.Y));
                    var hovered = window.InputHitTest(local) as UIElement;
                    if (hovered == null) return false;
                    var wheel = new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount,
                        (short)(wParam.ToInt64() >> 16)) { RoutedEvent = Mouse.PreviewMouseWheelEvent };
                    hovered.RaiseEvent(wheel);
                    return wheel.Handled;
                case 0x0201: // WM_LBUTTONDOWN
                case 0x0203: // WM_LBUTTONDBLCLK
                    if (!GetCursorPos(out PointPx down)) return false;
                    Hit target = Pick(down);
                    if (target == Hit.Button || target == Hit.None) return false;
                    if (!BeginDrag(target, down)) return false;
                    SetCapture(handle);
                    return true;
                case 0x0202: // WM_LBUTTONUP
                    if (drag == null) return false;
                    if (GetCursorPos(out PointPx up)) UpdateDrag(up);
                    FinishDrag();
                    return true;
                case 0x001f: // WM_CANCELMODE
                case 0x0215: // WM_CAPTURECHANGED
                    FinishDrag();
                    break;
            }
            return false;
        }

        private bool BeginDrag(Hit target, PointPx point)
        {
            if (drag != null || target == Hit.None || target == Hit.Button ||
                !GetWindowRect(handle, out RectPx r) ||
                !MonitorAt(point, out MonitorInfo monitor, out double dpi)) return false;
            drag = new Drag
            {
                Target = target, Start = point, Original = r, Area = monitor.Work, Dpi = dpi,
                Started = Environment.TickCount, Scale = Math.Min(r.Width / baseWidth, r.Height / baseHeight) / dpi
            };
            moving = true;
            SetHover(target);
            return true;
        }

        private void UpdateDrag(PointPx point)
        {
            Drag d = drag;
            if (d == null) return;
            int dx = point.X - d.Start.X, dy = point.Y - d.Start.Y;
            if (!d.Changed && dx == 0 && dy == 0) return;
            var r = d.Original;
            if (d.Target == Hit.Move)
            {
                if (unchecked(Environment.TickCount - d.Started) < HoldMilliseconds) return;
                SetWindowPos(handle, Top, r.Left + dx, r.Top + dy, 0, 0, MoveOnly);
            }
            else
            {
                // Project a corner drag onto the original aspect ratio. On a
                // straight edge keep the opposite edge's midpoint stationary.
                int sx = (d.Target & Hit.Left) != 0 ? -1 : (d.Target & Hit.Right) != 0 ? 1 : 0;
                int sy = (d.Target & Hit.Top) != 0 ? -1 : (d.Target & Hit.Bottom) != 0 ? 1 : 0;
                double vx = sx * baseWidth * d.Dpi, vy = sy * baseHeight * d.Dpi;
                double scale = d.Scale + (dx * vx + dy * vy) / (vx * vx + vy * vy);
                double limit = Math.Min(d.Area.Width / baseWidth, d.Area.Height / baseHeight) / d.Dpi;
                scale = Math.Round(Math.Max(0.7, Math.Min(Math.Min(1.5, limit), scale)), 3);
                double width = Math.Round(baseWidth * scale), height = Math.Round(baseHeight * scale);
                if (window.Width == width && window.Height == height) return;
                window.Width = width;
                window.Height = height;
                int w = (int)Math.Round(width * d.Dpi), h = (int)Math.Round(height * d.Dpi);
                int x = r.Left + (1 - sx) * (r.Width - w) / 2;
                int y = r.Top + (1 - sy) * (r.Height - h) / 2;
                x = Clamp(x, d.Area.Left, d.Area.Right - w);
                y = Clamp(y, d.Area.Top, d.Area.Bottom - h);
                SetWindowPos(handle, Top, x, y, w, h, NoZOrder | NoActivate | NoOwnerZOrder);
                ScaleChanged?.Invoke(scale);
            }
            d.Changed = true;
        }

        private void FinishDrag()
        {
            if (drag == null) return;
            var d = drag;
            drag = null;
            moving = false;
            hitDirty = true;
            if (GetCapture() == handle) ReleaseCapture();
            if (!disposed && d.Changed)
            {
                RememberPosition();
                PositionDesktop();
                RememberPosition();
                PlacementChanged?.Invoke();
            }
        }
    }
}
