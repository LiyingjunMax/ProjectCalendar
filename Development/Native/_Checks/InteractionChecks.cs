using System;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;
using static ProjectCalendar.Native.WindowApi;

namespace ProjectCalendar.Native
{
    internal static partial class Checks
    {
        // Use a half-size Viewbox and a transparent window. Feed coordinates
        // straight to the host; never move the user's mouse or send clicks.
        private static void CheckInteractions()
        {
            var window = NewWidget(216);
            window.Height = 319;
            var canvas = new Canvas { Width = 432, Height = 638, Background = Brushes.Transparent };
            var check = new Border { Width=19, Height=19, Background=Brushes.Navy, CornerRadius=new CornerRadius(4),
                Child=new TextBlock { Text="✓", Foreground=Brushes.White } };
            var button = new Button { Width = 80, Height = 48, Background = Brushes.Black, Content = check, Focusable = false };
            var handle = new Border { Width = 80, Height = 48, Background = Brushes.Black };
            var other = new Border { Width = 80, Height = 48, Background = Brushes.Black };
            DesktopHost.SetMoveHandle(handle, true);
            DesktopHost.SetWheelAction(other, (delta, fine, timestamp) => { });
            foreach (var item in new UIElement[] { button, handle, other })
            {
                Canvas.SetLeft(item, item == button ? 50 : item == handle ? 300 : 175);
                Canvas.SetTop(item, 50);
                canvas.Children.Add(item);
            }
            window.Content = new Viewbox { Child = canvas };
            using (var host = new DesktopHost(window, 150, 140))
            {
                host.EnableInteractions(216, 319);
                IntPtr hwnd = new WindowInteropHelper(window).Handle;
                window.Show();
                Read<DispatcherTimer>(host, "pointerTimer").Stop();
                DrainDispatcher();
                Check(window.Opacity == 0 && GetForegroundWindow() != hwnd, "Use a non-activating invisible window.");
                PointPx At(double u, double v)
                {
                    var p = window.PointToScreen(new Point(u, v));
                    return new PointPx((int)Math.Round(p.X), (int)Math.Round(p.Y));
                }
                object Pick(PointPx p) => typeof(DesktopHost).GetMethod("Pick", Private).Invoke(host, new object[] { p });
                void Verify(PointPx p, int expected)
                {
                    Check(Convert.ToInt32(Pick(p)) == expected, "Wrong hit target for " + expected);
                    Call(host, "UpdatePointer", p);
                    int flags = GetWindowLong(hwnd, ExStyle);
                    Check((flags & (ExNoActivate | ExTopmost)) == ExNoActivate, "Hover activated or promoted the widget.");
                    Check(((flags & ExTransparent) == 0) == (expected != 0), "Incorrect cross-thread passthrough.");
                    IntPtr coords = new IntPtr((p.X & 0xffff) | (p.Y << 16));
                    Check(SendMessage(hwnd, 0x0084, IntPtr.Zero, coords).ToInt32() == (expected == 0 ? -1 : 1),
                        "WM_NCHITTEST disagrees with hit target.");
                }
                Verify(At(108, 160), 0);
                Verify(At(45, 37), 32);
                Verify(At(170, 37), 16);
                Verify(At(107, 37), 32);
                Verify(At(0, 0), 0);
                Verify(At(2, 120), 1);
                Verify(At(214, 120), 2);
                Verify(At(100, 2), 4);
                Verify(At(100, 317), 8);
                Verify(At(9, 9), 1 | 4);
                Verify(At(207, 9), 2 | 4);
                Verify(At(9, 310), 1 | 8);
                Verify(At(207, 310), 2 | 8);
                Verify(At(250, 100), 0);
                Call(host, "UpdatePointer", At(107, 37));
                Check(Read<UIElement>(host, "wheelTarget") == other, "Missing hover target over month grid.");
                Call(host, "UpdatePointer", At(45, 37));
                Check(Read<UIElement>(host, "wheelTarget") == null, "Wheel target leaked onto unrelated button.");
                DesktopHost.SetWheelAction(button, (delta, fine, timestamp) => { });
                Call(host, "UpdatePointer", At(50, 38));
                Check(Read<UIElement>(host, "wheelTarget") == button, "Calendar button hid its wheel target.");
                DesktopHost.SetWheelAction(button, null);
                Call(host, "UpdatePointer", At(108, 160));
                Check(Read<UIElement>(host, "wheelTarget") == null, "Wheel target retained outside the month grid.");
                Check(SendMessage(hwnd, 0x0021, IntPtr.Zero, IntPtr.Zero).ToInt32() == 3, "Expected MA_NOACTIVATE.");
                // Route the wheel to the hovered calendar area even though the
                // desktop window never has keyboard focus. Do not move the cursor.
                int wheelDelta = 0;
                other.PreviewMouseWheel += (s, e) => { wheelDelta += e.Delta; e.Handled = true; };
                void Wheel(PointPx p, int delta)
                {
                    Call(host, "UpdatePointer", p);
                    IntPtr coords = new IntPtr((p.X & 0xffff) | (p.Y << 16));
                    SendMessage(hwnd, 0x020a, new IntPtr(delta << 16), coords);
                    DrainDispatcher();
                }
                Wheel(At(107, 37), -120);
                Check(wheelDelta == -120, "Inactive calendar missed or duplicated the wheel step.");
                Wheel(At(45, 37), 120);
                Check(wheelDelta == -120, "Scrolling outside the calendar changed its zoom.");
                Wheel(At(107, 37), 120);
                Check(wheelDelta == 0 && GetForegroundWindow() != hwnd, "Wheel zoom must not activate the desktop.");
                int commits = 0;
                double scale = 1;
                host.PlacementChanged += () => commits++;
                host.ScaleChanged += s => scale = s;
                PointPx grip = At(170, 37);
                host.GetPosition(out int left, out int top);
                Call(host, "BeginDrag", Pick(grip), grip);
                Call(host, "UpdateDrag", new PointPx(grip.X + 30, grip.Y + 20));
                Call(host, "FinishDrag");
                host.GetPosition(out int x, out int y);
                Check(x == left && y == top && commits == 0, "A short press should not move or save.");
                Call(host, "BeginDrag", Pick(grip), grip);
                object drag = Read<object>(host, "drag");
                drag.GetType().GetField("Started").SetValue(drag, Environment.TickCount - 400);
                Call(host, "UpdateDrag", new PointPx(grip.X + 30, grip.Y + 20));
                Call(host, "FinishDrag");
                DrainDispatcher();
                host.GetPosition(out x, out y);
                Check(x == left + 30 && y == top + 20 && commits == 1, "Long press should move and save once.");
                var edge = At(214, 120);
                Call(host, "BeginDrag", Pick(edge), edge);
                Call(host, "UpdateDrag", new PointPx(edge.X + 1000, edge.Y));
                Check(scale == 1.5 && window.Width == 324 && window.Height == 478, "150% limit and proportions.");
                Call(host, "UpdateDrag", new PointPx(edge.X - 1000, edge.Y));
                Check(scale == 0.7 && window.Width == 151 && window.Height == 223, "70% limit and proportions.");
                Call(host, "FinishDrag");
                DrainDispatcher();
                host.GetPosition(out x, out y);
                Check(commits == 2 && x == left + 30, "Keep opposite edge fixed and save one resize.");
                int widths = 0;
                foreach (int rows in new[]{ 0, 1, 2, 3, 0 })
                {
                    int height = 674 + (rows == 0 ? 0 : 36 + 31 * rows);
                    int corner = rows == 0 ? 18 : rows == 1 ? 4 : 9;
                    Canvas.SetTop(button, height - 72);
                    // Exercise both the 100% and the maximum zoom cases.
                    double factor = rows == 3 ? 1.5 : 1;
                    canvas.Height = height;
                    window.Width = Math.Round(432 * factor);
                    window.Height = Math.Round(height * factor);
                    host.EnableInteractions(432, height, corner);
                    Read<DispatcherTimer>(host, "pointerTimer").Stop();
                    host.Refresh();
                    DrainDispatcher();
                    Check(Math.Abs(window.MaxWidth / 432 - window.MaxHeight / height) < 0.005,
                        "Work-area limits lost the dynamic proportions.");
                    Check(Math.Abs(window.ActualWidth / 432 - window.ActualHeight / height) < 0.005,
                        "Additional task rows broke the actual aspect ratio.");
                    Check(window.ActualHeight <= window.MaxHeight + 1 && window.ActualWidth <= window.MaxWidth + 1,
                        "Desktop overflowed the available work area.");
                    Point glyph = check.PointToScreen(new Point(9, 9));
                    Verify(new PointPx((int)glyph.X, (int)glyph.Y), 32);
                    if (rows == 0)
                    {
                        Check(widths == 0 || widths == (int)window.ActualWidth, "Removing tasks did not restore the width.");
                        widths = (int)window.ActualWidth;
                    }
                    else if (rows == 1) Verify(At(2, 2), 1 | 4);
                }
                Check(GetForegroundWindow() != hwnd, "Widget took focus during placement.");
                window.Close();
                Console.WriteLine("OK  selective passthrough, move delay, eight grips, dynamic rows, checkbox and persistence");
            }
        }
    }
}
