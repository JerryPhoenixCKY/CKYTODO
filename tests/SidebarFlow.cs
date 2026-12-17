using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Dayfold.Tests
{
    // The window receives routed input and performs its own hit testing. Only the drag's
    // local pointer coordinates are injected, so this test can run on an occupied desktop.
    internal static class SidebarFlow
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        static MainWindow window;
        static object drag;

        [STAThread]
        static int Main()
        {
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var store = new Store(Path.Combine(Path.GetTempPath(), "CKYTODO-Sidebar-" + Guid.NewGuid().ToString("N")));
            try {
                var initial = AppState.Fresh();
                for (int i = 0; i < 36; i++)
                    initial.Lists.Add(new TodoList { Id = "sample" + i, Title = "示例清单 " + i, Color = "#A882FF" });
                store.Save(initial);
                using (var planner = new Planner(store)) {
                    window = new MainWindow(planner) {
                        WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false,
                        Left = SystemParameters.VirtualScreenLeft - 1800, Top = SystemParameters.VirtualScreenTop - 1300,
                        Width = 1060, Height = 720
                    };
                    window.Show();
                    Layout();
                    drag = Field(window, "sidebarDrag");
                    CheckNavigationControls(store);
                    CheckWidths(planner, store);
                    int changes = 0;
                    planner.Changed += delegate { changes++; };

                    Start("日历");
                    Drop("今日待办", false);
                    Check(store.Load().Options.WorkspaceOrder.First() == "calendar" && changes == 1, "upward drop persisted once");
                    Start("日历");
                    Drop("全部任务", true);
                    var expected = "today,upcoming,important,all,calendar,completed";
                    Check(string.Join(",", store.Load().Options.WorkspaceOrder) == expected && changes == 2, "downward drop after target");
                    Check((string)Field(window, "view") == "today", "drag did not navigate");

                    Start("日历");
                    Drop("工作", true);
                    Start("日历");
                    Track(new Point(Scroll.ActualWidth + 12, 10), false, true);
                    End();
                    Start("日历");
                    Track(Position(ButtonNamed("重要任务"), false), false, false);
                    var escape = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), Environment.TickCount, Key.Escape)
                        { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                    window.RaiseEvent(escape);
                    Check(escape.Handled && Field(drag, "pressed") == null, "Escape canceled the gesture");
                    Check(changes == 2 && string.Join(",", store.Load().Options.WorkspaceOrder) == expected, "cross-group, outside and canceled drops did not write");

                    var nextWeek = ButtonNamed("未来七天");
                    MouseRoute(nextWeek, Mouse.PreviewMouseDownEvent);
                    var up = MouseRoute(nextWeek, Mouse.PreviewMouseUpEvent);
                    Check(!up.Handled && Field(drag, "pressed") == null, "ordinary release is available to the navigation button");
                    nextWeek.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    Layout();
                    Check((string)Field(window, "view") == "upcoming" && changes == 2, "ordinary click navigates without an order change");

                    Start("收集箱");
                    Scroll.ScrollToVerticalOffset(150);
                    Layout();
                    double offset = Scroll.VerticalOffset;
                    Track(new Point(18, Scroll.ActualHeight - 2), true, false);
                    Layout();
                    Check(Scroll.VerticalOffset > offset, "scroll at the bottom edge");
                    HoverPage("清单导航下一页");
                    Drop("示例清单 35", true);
                    Check(changes == 3 && store.Load().Lists.Last().Id == "inbox", "inbox moved across pages and persisted");
                    Start("收集箱");
                    HoverPage("清单导航上一页");
                    var firstList = planner.State.Lists.First().Title;
                    Drop(firstList, false);
                    Check(changes == 4 && store.Load().Lists.First().Id == "inbox", "last page back to first");
                }
                Console.WriteLine("PASS  Isolated sidebar drag hit-testing, navigation, insertion, cancellation, scrolling, cross-page inbox moves and persistence");
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
            finally {
                if (window != null) window.Close();
                application.Shutdown();
                if (Directory.Exists(store.DirectoryPath)) {
                    foreach (var file in Directory.GetFiles(store.DirectoryPath)) File.Delete(file);
                    Directory.Delete(store.DirectoryPath);
                }
            }
        }

        static void CheckWidths(Planner planner, Store store)
        {
            var shell = (Grid)Field(window, "shell");
            var page = (Grid)Field(window, "page");
            var left = (Grid)Field(window, "leftHandle");
            var right = (Grid)Field(window, "rightHandle");
            Func<double> nav = () => shell.ColumnDefinitions[0].ActualWidth;
            Func<double> rail = () => page.ColumnDefinitions[1].ActualWidth;
            Func<Grid, bool> target = h => {
                Point pt = h.TranslatePoint(new Point(h.ActualWidth / 2, h.ActualHeight / 2), shell);
                var line = h.Children.Count == 1 ? h.Children[0] as Border : null;
                return line != null && line.Child == null && line.Width <= 3 && line.ActualHeight == h.ActualHeight &&
                    h.IsVisible && h.Cursor == Cursors.SizeWE && shell.InputHitTest(pt) == h &&
                    Math.Abs(pt.X - (h == left ? nav() : shell.ActualWidth - rail())) < 4;
            };
            int saves = 0;
            Action changed = delegate { saves++; };
            planner.Changed += changed;
            Check(target(left) && target(right) && nav() == 204 && rail() == 258, "both divider hit targets on the column edges");

            var originalRows = Scroll;
            var originalAside = Field(window, "aside");
            DragHandle(left, 38, delegate {
                Check(Field(drag, "pressed") == null, "divider gesture does not arm navigation sorting");
                Check(nav() == 242 && rail() == 258 && target(left) && saves == 0 && store.Load().Options.SidebarWidthDip == 0,
                    "live left drag without intermediate writes");
                Check(Scroll == originalRows && Field(window, "aside") == originalAside, "no subtree rebuild during live resize");
            });
            Check(saves == 1 && !left.IsMouseCaptured && store.Load().Options.SidebarWidthDip == 242, "release saves left width once");
            DragHandle(right, -32, delegate {
                Check(nav() == 242 && rail() == 290 && target(right), "right rail grows toward the left");
                ResizeKey(window, Key.Escape, Keyboard.PreviewKeyDownEvent);
            });
            Check(rail() == 258 && !right.IsMouseCaptured && saves == 1, "escape restores the old width");
            DragHandle(right, -600, delegate {
                Check(page.ColumnDefinitions[0].ActualWidth >= 427 && nav() == 242, "center width protected at the drag limit");
                right.ReleaseMouseCapture();
            });
            Check(rail() == 258 && saves == 1, "lost capture cancels safely");
            DragHandle(right, -16);
            Check(rail() == 274 && store.Load().Options.AsideWidthDip == 274 && saves == 2, "right drag saves once");
            ResizeKey(right, Key.Right, Keyboard.KeyDownEvent);
            Check(rail() == 266 && store.Load().Options.AsideWidthDip == 266 && saves == 3, "keyboard moves right divider and saves");
            DragHandle(left, 0);
            Check(!left.IsMouseCaptured && saves == 3, "plain click never writes");

            window.Width = 845; Layout();
            Check(target(left) && right.Visibility == Visibility.Collapsed && page.ColumnDefinitions.Count == 1,
                "compact mode hides only the right divider");
            planner.UpdateOptions(o => o.FontScalePercent = 150); Layout();
            Check(left.Visibility == Visibility.Collapsed && right.Visibility == Visibility.Collapsed, "drawer mode has no dead targets");
            window.Width = 1060; Layout();
            DragHandle(left, 18);
            Check(store.Load().Options.SidebarWidthDip == 254, "150% zoom handles 18 window units as 12 logical units");
            DragHandle(left, -18);
            planner.UpdateOptions(o => o.FontScalePercent = 100); Layout();
            Check(nav() == 242 && rail() == 266 && target(right), "widths return after unshrinking");
            ButtonNamed("日历").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout();
            Check(target(right) && rail() == 266, "month agenda shares the right width");
            planner.UpdateOptions(o => o.CalendarView = "week"); Layout();
            Check(right.Visibility == Visibility.Collapsed && page.ColumnDefinitions.Count == 1, "no overlay on week view");
            planner.UpdateOptions(o => { o.CalendarView = "month"; o.ShowTaskAside = false; }); Layout();
            ButtonNamed("今日待办").RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout();
            Check(!right.IsVisible && target(left), "hidden task panel leaves no resize target");
            planner.UpdateOptions(o => o.ShowTaskAside = true); Layout();
            DragHandle(left, 0, null, true);
            Check(nav() == 204 && rail() == 266 && store.Load().Options.SidebarWidthDip == 0, "reset only the left side");
            ResizeKey(right, Key.Home, Keyboard.KeyDownEvent);
            Check(rail() == 258 && store.Load().Options.AsideWidthDip == 0, "reset automatic right size");
            planner.Changed -= changed;
            Console.WriteLine("PASS  Live sidebar resizing, independent saves, escape, capture loss, reset, limits and calendar/drawer visibility");
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SetCapture(IntPtr hwnd);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool ReleaseCapture();
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern IntPtr SendMessage(IntPtr hwnd, int msg, IntPtr wParam, IntPtr lParam);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] state);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] state);
        static int gesture;

        // Route native client messages only to this offscreen window. SetKeyboardState
        // changes the calling thread's button state without moving the system pointer.
        static void DragHandle(Grid handle, int delta, Action preview = null, bool doubleClick = false)
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            var scale = PresentationSource.FromVisual(window).CompositionTarget.TransformToDevice;
            var origin = handle.TranslatePoint(new Point(4, 36 + 28 * gesture++), window);
            byte[] original = new byte[256];
            Check(GetKeyboardState(original), "read test thread input state");
            var state = (byte[])original.Clone();
            Action<int, int, bool> send = (message, dx, held) => {
                Point point = scale.Transform(new Point(origin.X + dx, origin.Y));
                state[1] = (byte)(held ? 128 : 0);
                Check(SetKeyboardState(state), "set test thread input state");
                int pos = ((int)Math.Round(point.X) & 65535) | ((int)Math.Round(point.Y) << 16);
                SendMessage(hwnd, message, (IntPtr)(held ? 1 : 0), (IntPtr)pos);
            };
            try {
                SetCapture(hwnd);
                send(0x200, 0, false); // WM_MOUSEMOVE
                Check(Mouse.DirectlyOver == handle, "native pointer is over splitter");
                send(0x201, 0, true); // WM_LBUTTONDOWN
                Check(handle.IsMouseCaptured, "splitter captured pointer");
                send(0x200, delta / 2, true); window.UpdateLayout();
                send(0x200, delta, true); window.UpdateLayout();
                if (preview != null) preview();
                send(0x202, delta, false); // WM_LBUTTONUP
                if (doubleClick) {
                    SetCapture(hwnd);
                    send(0x200, 0, false);
                    send(0x203, 0, true); // WM_LBUTTONDBLCLK
                    send(0x202, 0, false);
                }
            } finally {
                SetKeyboardState(original);
                ReleaseCapture();
            }
            Layout();
        }

        static void ResizeKey(UIElement target, Key key, RoutedEvent route)
        {
            var e = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window), Environment.TickCount, key)
                { RoutedEvent = route };
            target.RaiseEvent(e);
            Check(e.Handled, "divider key " + key);
            Layout();
        }

        static object Field(object instance, string name)
        {
            return instance.GetType().GetField(name, Private).GetValue(instance);
        }

        static ScrollViewer Scroll { get { return (ScrollViewer)Field(window, "listScroll"); } }

        static void CheckNavigationControls(Store store)
        {
            Check(Scroll.ScrollableHeight > 0 && Scroll.ComputedVerticalScrollBarVisibility == Visibility.Collapsed,
                "overflowing navigation hides its scrollbar");
            ButtonNamed("今日待办").RaiseEvent(new MouseWheelEventArgs(Mouse.PrimaryDevice, Environment.TickCount, -120) {
                RoutedEvent = Mouse.MouseWheelEvent
            });
            Layout();
            double offset = Scroll.VerticalOffset;
            Check(offset > 0, "wheel still scrolls navigation");
            foreach (bool visible in new[] { true, false })
            {
                var button = ButtonNamed(visible ? "隐藏桌面小组件" : "显示桌面小组件");
                var track = ((Grid)button.Content).Children.OfType<Border>().Single(b => b.Child is Border);
                var thumb = (Border)track.Child;
                Check(track.BorderThickness == new Thickness(0), "widget switch has no outline");
                Check(track.CornerRadius == new CornerRadius(0) && thumb.CornerRadius == new CornerRadius(0) &&
                    thumb.ActualWidth > 0 && thumb.ActualWidth == thumb.ActualHeight, "square widget switch");
                double center = thumb.TranslatePoint(new Point(thumb.ActualWidth / 2, 0), track).X;
                Check(visible ? center > track.ActualWidth / 2 : center < track.ActualWidth / 2, "widget switch position");
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Layout();
                Check(store.Load().WidgetVisible != visible && Scroll.VerticalOffset == offset, "toggle persists without losing scroll");
            }
            Scroll.ScrollToTop();
            Layout();
        }

        static void Start(string name)
        {
            var button = ButtonNamed(name);
            Position(button, false);
            MouseRoute(button, Mouse.PreviewMouseDownEvent);
            Check(ReferenceEquals(Field(drag, "pressed"), button.Tag), "routed press armed " + name);
            // Skip the OS threshold/capture and its timer. Track, End and the model commit
            // below are the same handlers used after a real drag has acquired capture.
            drag.GetType().GetField("dragging", Private).SetValue(drag, true);
        }

        static MouseButtonEventArgs MouseRoute(Button button, RoutedEvent route)
        {
            var args = new MouseButtonEventArgs(Mouse.PrimaryDevice, Environment.TickCount, MouseButton.Left) { RoutedEvent = route };
            button.RaiseEvent(args);
            return args;
        }

        static void Drop(string name, bool after)
        {
            Track(Position(ButtonNamed(name), after), false, true);
            End();
        }

        static void Track(Point point, bool timerTick, bool dropping)
        {
            drag.GetType().GetMethod("Track", Private).Invoke(drag, new object[] { point, timerTick, dropping });
        }

        static void End()
        {
            drag.GetType().GetMethod("End", Private).Invoke(drag, new object[] { true });
            Layout();
        }

        static void HoverPage(string name)
        {
            var point = Position(ButtonNamed(name), false);
            Track(point, false, false);
            // Mimic a stationary pointer for longer than the 540 ms pager dwell.
            Thread.Sleep(600);
            Track(point, true, false);
            Layout();
        }

        static Point Position(Button button, bool bottomHalf)
        {
            var scroll = Scroll;
            double top = scroll.VerticalOffset + button.TranslatePoint(new Point(), scroll).Y;
            scroll.ScrollToVerticalOffset(top - 45);
            Layout();
            var point = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight * (bottomHalf ? .75 : .25)), scroll);
            Check(new Rect(scroll.RenderSize).Contains(point), "target is inside its viewport");
            return point;
        }

        static Button ButtonNamed(string name)
        {
            return Descendants(window).OfType<Button>().Single(b => AutomationProperties.GetName(b) == name);
        }

        static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) {
                var child = VisualTreeHelper.GetChild(root, i);
                yield return child;
                foreach (var other in Descendants(child)) yield return other;
            }
        }

        static void Layout()
        {
            window.UpdateLayout();
            // The test injects drag coordinates without holding the physical mouse.
            // Pumping real mouse moves here can cancel that synthetic press between points.
            if (drag != null && (bool)Field(drag, "dragging")) return;
            var frame = new DispatcherFrame();
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate { frame.Continue = false; }));
            Dispatcher.PushFrame(frame);
            window.UpdateLayout();
        }

        static void Check(bool ok, string why)
        {
            if (!ok) throw new InvalidOperationException("Sidebar test: " + why);
        }
    }
}
