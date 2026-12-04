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

        static object Field(object instance, string name)
        {
            return instance.GetType().GetField(name, Private).GetValue(instance);
        }

        static ScrollViewer Scroll { get { return (ScrollViewer)Field(window, "listScroll"); } }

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
