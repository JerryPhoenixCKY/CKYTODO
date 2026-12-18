using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dayfold.Tests
{
    // Run as a separate STA process. Only this test process's widget HWND is
    // destroyed. Do not restart Explorer or activate any existing application.
    internal static class WidgetChecks
    {
        static readonly Assembly AppAssembly = typeof(Planner).Assembly;
        static readonly Type WidgetType = AppAssembly.GetType("Dayfold.DesktopWidget", true);
        static object widget;

        [STAThread]
        static int Main(string[] args)
        {
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var isolated = new Store(Path.Combine(Path.GetTempPath(), "CKYTODO-WidgetChecks-" + Guid.NewGuid().ToString("N")));
            try
            {
                using (var planner = new Planner(isolated))
                {
                    widget = Activator.CreateInstance(WidgetType, new object[] { planner });
                    for (int i = 0; i < 20; i++)
                    {
                        Run("SetVisible", true);
                        HwndSource source = FindWidget();
                        Check(source != null && IsWindowVisible(source.Handle), "visible desktop surface");
                        Check(GetForegroundWindow() != source.Handle && (GetWindowLong(source.Handle, -20) & 0x08000008) == 0x08000000,
                            "nonactivating non-topmost widget");
                        string owner = ClassOf(GetParent(source.Handle));
                        Check(owner == "Progman" || owner == "WorkerW", "Explorer owns the widget");
                        IntPtr handle = source.Handle;
                        Run("SetVisible", false);
                        Check(!IsWindow(handle), "hide releases the native handle");
                    }
                    Run("SetVisible", true);
                    var empty = FindWidget();
                    Check(TextIn(empty).Contains("暂无待办"), "empty agenda");
                    Check(planner.UpdateOptions(o => o.Language = "en"), "set widget language");
                    Run("RefreshView");
                    Check(FindWidget().Handle == empty.Handle && TextIn(empty).Contains("No tasks") && TextIn(empty).Contains("My tasks"),
                        "existing widget switches to English without changing its desktop host");
                    VerifyRendering(empty, null, true);
                    Check(planner.UpdateOptions(o => o.Language = "zh"), "restore widget language");
                    Run("RefreshView");
                    Check(TextIn(empty).Contains("暂无待办"), "widget returns to Chinese");
                    // Destroy only an independently verified HWND of this process.
                    uint pid;
                    GetWindowThreadProcessId(empty.Handle, out pid);
                    Check(pid == Process.GetCurrentProcess().Id && DestroyWindow(empty.Handle), "simulate source loss");
                    Run("RefreshView");
                    Run("SetVisible", true);
                    Check(FindWidget() != null, "recreates the widget after native destruction");
                    VerifyDragRefresh(planner);
                    VerifyRowSelection(planner);
                    VerifyWidgetOptions(planner);
                    VerifyManualSize(planner);

                    var firstDay = DateTime.Today.AddDays(-1);
                    planner.State.Lists[0].Due = firstDay.AddHours(7);
                    for (int i = 19999; i >= 0; i--)
                        planner.State.Tasks.Add(new TodoItem {
                            Id = "widget-" + i, ListId = "inbox", Title = "测试 " + i,
                            Due = firstDay.AddDays(2 + i % 25), Priority = i % 3,
                            Created = firstDay.AddSeconds(i), Done = i % 10 == 0
                        });
                    for (int i = 0; i < 5; i++) Run("RefreshView");
                    HwndSource full = FindWidget();
                    var labels = TextIn(full);
                    Check(labels.Contains("18001") && labels.Contains(planner.State.Lists[0].Title), "count and list deadline");
                    var displayed = labels.Where(t => t.StartsWith("测试 ", StringComparison.Ordinal)).ToArray();
                    var expected = planner.State.Tasks.Where(t => !t.Done).OrderBy(t => t.Due)
                        .ThenByDescending(t => t.Priority).ThenBy(t => t.Created).ThenBy(t => t.Title).Take(3).Select(t => t.Title);
                    Check(displayed.SequenceEqual(expected), "first four entries match the full ordering");
                    VerifyRendering(full, args.Length == 0 ? null : args[0], false);
                    VerifyIdleRefresh(planner);
                    VerifyDeadlineTransitions(planner);

                    planner.State.WidgetX = double.PositiveInfinity;
                    planner.State.WidgetY = double.NaN;
                    Run("RestorePosition");
                    RectPx bounds;
                    Check(GetWindowRect(full.Handle, out bounds) && bounds.Right > bounds.Left && bounds.Bottom > bounds.Top, "recover invalid position");
                    Run("ShutdownWidget");
                    Run("ShutdownWidget");
                    Run("SetVisible", true);
                    Run("RefreshView");
                    Run("RevealOnCurrentDisplay");
                    Check(FindWidget() == null, "shutdown cannot resurrect a window");
                    var closed = new Window();
                    closed.Close();
                    AppAssembly.GetType("Dayfold.WindowActivation", true).GetMethod("Restore", BindingFlags.Static | BindingFlags.NonPublic)
                        .Invoke(null, new object[] { closed, true });
                    Check(!closed.IsVisible, "late activation of a closed window");
                }
                Console.WriteLine("PASS  Explorer host recovery, cross-monitor native DPI, drag and resize, agenda filters, clock boundaries and idle refresh, 20,000 tasks, rendered typeface and logo, and shutdown.");
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
            finally
            {
                if (widget != null) Run("ShutdownWidget");
                application.Shutdown();
                if (Directory.Exists(isolated.DirectoryPath))
                {
                    foreach (var file in Directory.GetFiles(isolated.DirectoryPath)) File.Delete(file);
                    Directory.Delete(isolated.DirectoryPath);
                }
            }
        }

        static void VerifyRowSelection(Planner planner)
        {
            var state = planner.State;
            var list = state.Lists.First(l => l.Id == "study");
            var oldDue = list.Due;
            bool oldSundayFirst = state.Options.SundayFirst;
            var task = new TodoItem { Id = list.Id, ListId = list.Id, Title = "测试小组件选中任务", Due = DateTime.Today };
            // Exercise the real widget title actions without opening another editor over the desktop.
            var editing = typeof(Planner).GetField("editing", BindingFlags.Instance | BindingFlags.NonPublic);
            editing.SetValue(planner, true);
            try
            {
                state.Tasks.Add(task);
                list.Due = DateTime.Today.AddDays(DateTime.Today.Day == 1 ? 1 : -1);
                Run("RefreshView");
                Func<string, Button> rowButton = title => Visuals(FindWidget().RootVisual).OfType<Button>()
                    .Single(b => AutomationProperties.GetName(b) == title);
                var tooltip = (ToolTip)rowButton(task.Title).ToolTip;
                string detail = ((TextBlock)tooltip.Content).Text;
                Check(detail.Contains(task.Title) && detail.Contains(list.Title) && detail.Contains("全天") &&
                    detail.Contains(DateTime.Today.ToString("yyyy-MM-dd")), "full title, date and list are readable from the widget");
                Action<string> pick = title => rowButton(title).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Func<string[]> selected = () => Visuals(FindWidget().RootVisual).OfType<Border>()
                    .Where(b => AutomationProperties.GetAutomationId(b) == "WidgetAgendaRow" && AutomationProperties.GetItemStatus(b) == "已选")
                    .Select(b => AutomationProperties.GetName(b)).ToArray();
                pick(list.Title);
                Check(selected().SequenceEqual(new[] { list.Title }), "selected list is distinct from a task with the same ID");
                pick(task.Title);
                task.Priority = 1;
                state.Options.SundayFirst = false;
                Run("RefreshView");
                Check(selected().SequenceEqual(new[] { task.Title }), "selected task survives an agenda redraw");
                double mondayLayout = TodayPixelX();
                VerifyMonthTargets(DayOfWeek.Monday, list.Due.Value);
                state.Options.SundayFirst = true;
                Run("RefreshView");
                double sundayLayout = TodayPixelX();
                VerifyMonthTargets(DayOfWeek.Sunday, list.Due.Value);
                Check(DateTime.Today.DayOfWeek == DayOfWeek.Sunday ? sundayLayout < mondayLayout : sundayLayout > mondayLayout,
                    "today's highlighted cell moves when the first weekday changes without any agenda changes");
                Check(selected().SequenceEqual(new[] { task.Title }), "changing the mini calendar preserves the selected task");
                task.Done = true;
                Run("RefreshView");
                task.Done = false;
                Run("RefreshView");
                Check(selected().Length == 0, "completed task clears selection even when later reopened");
            }
            finally
            {
                editing.SetValue(planner, false);
                state.Options.SundayFirst = oldSundayFirst;
                list.Due = oldDue;
                state.Tasks.Remove(task);
                Run("RefreshView");
            }
        }

        static double TodayPixelX()
        {
            var plot = Visuals(FindWidget().RootVisual).OfType<Canvas>().Single(c => c.ToolTip is string && ((string)c.ToolTip).StartsWith("本月"));
            var today = plot.Children.OfType<Border>().Single(cell => cell.Background is SolidColorBrush &&
                ((SolidColorBrush)cell.Background).Color == Color.FromRgb(168, 130, 255));
            return Canvas.GetLeft(today);
        }

        static void VerifyMonthTargets(DayOfWeek firstWeekday, DateTime listDue)
        {
            var today = DateTime.Today;
            var first = new DateTime(today.Year, today.Month, 1);
            var last = DateTime.DaysInMonth(today.Year, today.Month);
            int lead = (7 + (int)first.DayOfWeek - (int)firstWeekday) % 7;
            var plot = Visuals(FindWidget().RootVisual).OfType<Canvas>().Single(c => c.ToolTip is string && ((string)c.ToolTip).StartsWith("本月"));
            Check(plot.Children.OfType<Button>().Count() == last, "each real date has one accessible button");
            double pitch = plot.ActualWidth / 7;
            var marks = plot.Children.OfType<Border>().ToArray();
            Check(pitch >= 12 && marks.Length == last, "expanded month has seven full columns");
            int slots = ((lead + last + 6) / 7) * 7;
            for (int slot = 0; slot < slots; slot++)
            {
                // Sample the inter-dot space near the edge of each cell.
                var hit = plot.InputHitTest(new Point((slot % 7 + 1) * pitch - 0.5,
                    (slot / 7 + 1) * pitch - 0.5)) as DependencyObject;
                while (hit != null && hit != plot && !(hit is Button)) hit = VisualTreeHelper.GetParent(hit);
                var button = hit as Button;
                int day = slot - lead + 1;
                if (day < 1 || day > last) { Check(button == null, "blank month slots are inert"); continue; }
                var date = new DateTime(first.Year, first.Month, day);
                Check(button != null && AutomationProperties.GetAutomationId(button) == "WidgetCalendarDay-" + date.ToString("yyyy-MM-dd"),
                    "month slot opens its local date");
                if (date == today)
                {
                    var stripe = marks[day - 1].Child as Border;
                    Check(AutomationProperties.GetName(button).Contains("有截止待办") &&
                        marks[day - 1].Background.ToString() == "#FFA882FF" && stripe != null &&
                        stripe.Background.ToString() == "#FFB7E875", "today displays both its violet tile and its green task stripe");
                }
                else if (date == listDue)
                    Check(marks[day - 1].Background.ToString() == "#FFB7E875" &&
                        AutomationProperties.GetName(button).Contains("有截止待办"), "a list deadline has a green tile and a deadline hint");
            }
        }

        static Button VerifyDateRow(FrameworkElement root, bool compact)
        {
            var today = DateTime.Today;
            var culture = System.Globalization.CultureInfo.GetCultureInfo("zh-CN");
            string id = compact ? "WidgetOpenTodayCompact" : "WidgetOpenToday";
            var link = Visuals(root).OfType<Button>().Single(b => AutomationProperties.GetAutomationId(b) == id);
            var labels = Visuals(link).OfType<TextBlock>().ToArray();
            var number = ScreenBounds(labels.Single(t => t.Text == today.ToString("dd", culture)));
            var caption = ScreenBounds(labels.Single(t => t.Text == today.ToString("yyyy / MM", culture)));
            caption.Union(ScreenBounds(labels.Single(t => t.Text == today.ToString("dddd", culture))));
            var plot = Visuals(root).OfType<Canvas>().Single(c => c.ToolTip is string && ((string)c.ToolTip).StartsWith("本月"));
            var calendar = ScreenBounds(plot);
            var bounds = ScreenBounds(root);
            Check(link.IsVisible && plot.IsVisible && bounds.Contains(number) && bounds.Contains(caption) && bounds.Contains(calendar) &&
                number.Right <= caption.Left + 1 && caption.Right < calendar.Left &&
                Math.Max(number.Top, caption.Top) < calendar.Bottom && Math.Min(number.Bottom, caption.Bottom) > calendar.Top,
                "date, caption and complete month stay adjacent in one row");
            var days = plot.Children.OfType<Button>().ToArray();
            foreach (var day in new[] { days.First(), days.Last() })
            {
                var center = day.TranslatePoint(new Point(day.ActualWidth / 2, day.ActualHeight / 2), root);
                var target = root.InputHitTest(center) as DependencyObject;
                while (target != null && target != day) target = VisualTreeHelper.GetParent(target);
                Check(target == day, "the displayed month reaches both end dates through the root hit test");
            }
            return link;
        }

        static void VerifyManualSize(Planner planner)
        {
            var originalOptions = planner.State.Options.Copy();
            double originalX = planner.State.WidgetX, originalY = planner.State.WidgetY;
            int publications = 0;
            Action publish = delegate { publications++; Run("RefreshView"); };
            planner.Changed += publish;
            var work = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            IntPtr monitor = MonitorFromWindow(FindWidget().Handle, 2);
            uint dpiX, dpiY;
            Check(GetMonitorInfo(monitor, ref work), "resize work area available");
            Check(GetDpiForMonitor(monitor, 0, out dpiX, out dpiY) == 0, "resize monitor DPI available");
            double dx = dpiX / 96.0, dy = dpiY / 96.0;
            var firstTask = new TodoItem { Id = "size-check", ListId = "inbox", Title = "首项", Due = DateTime.Today };
            try
            {
                planner.State.Tasks.Add(firstTask);
                planner.State.WidgetX = work.Work.Left + 8;
                planner.State.WidgetY = work.Work.Top + 8;
                Run("RestorePosition");
                Check(planner.UpdateOptions(o => { o.WidgetWidthDip = 300; o.WidgetHeightDip = 250; o.FontScalePercent = 100; }),
                    "save two explicit axes");
                RectPx start = NativeBounds();
                Check(Math.Abs(start.Right - start.Left - 300 * dx) <= 1 && Math.Abs(start.Bottom - start.Top - 250 * dy) <= 1,
                    "custom size in actual monitor DIPs");
                double gripWidth = ScreenWidth(Grip());
                planner.UpdateOptions(o => o.FontScalePercent = 150);
                RectPx zoomed = NativeBounds();
                Check(start.Right - start.Left == zoomed.Right - zoomed.Left && start.Bottom - start.Top == zoomed.Bottom - zoomed.Top &&
                    Math.Abs(ScreenWidth(Grip()) - gripWidth * 1.5) <= 3, "custom frame stays fixed while the grip and content scale");

                planner.UpdateOptions(o => { o.WidgetWidthDip = 270; o.WidgetHeightDip = 430; o.FontScalePercent = 115; });
                NativeBounds();
                VerifyDateRow((FrameworkElement)FindWidget().RootVisual, false);
                planner.UpdateOptions(o => { o.WidgetWidthDip = 220; o.WidgetHeightDip = 160; o.FontScalePercent = 150; });
                var grip = Grip();
                var root = (FrameworkElement)FindWidget().RootVisual;
                var hit = grip.PointToScreen(new Point(grip.ActualWidth / 2, grip.ActualHeight / 2));
                var tiny = NativeBounds();
                Check(hit.X > tiny.Left && hit.X < tiny.Right && hit.Y > tiny.Top && hit.Y < tiny.Bottom &&
                    grip.InputHitTest(new Point(grip.ActualWidth / 2, grip.ActualHeight / 2)) != null, "minimum-size grip is reachable at 150%");
                var scroll = Visuals(root).OfType<ScrollViewer>().Single();
                var viewport = Visuals(scroll).OfType<ScrollContentPresenter>().Single();
                var title = Visuals(viewport).OfType<TextBlock>().Single(t => t.Text == firstTask.Title);
                var date = VerifyDateRow(root, true);
                var hide = Visuals(root).OfType<Button>().Single(b => Object.Equals(b.Content, "收起"));
                var frame = new Rect(new Point(tiny.Left, tiny.Top), new Point(tiny.Right, tiny.Bottom));
                Rect footerButton = ScreenBounds(hide);
                Check(hide.IsVisible && frame.Contains(footerButton) && footerButton.Height > 1, "minimum-size footer stays on screen");
                var aboveFooter = new Rect(frame.Left, frame.Top, frame.Width, footerButton.Top - frame.Top);
                Rect dateBounds = ScreenBounds(date), titleBounds = ScreenBounds(title);
                Rect visibleAgenda = Rect.Intersect(aboveFooter, ScreenBounds(viewport));
                Check(date.IsVisible && dateBounds.Width > 1 && dateBounds.Height > 1 &&
                    aboveFooter.Contains(dateBounds), "today's date is readable in the initial minimum-size frame");
                Check(scroll.VerticalOffset == 0 && title.IsVisible && titleBounds.Width > 1 && titleBounds.Height > 1 &&
                    visibleAgenda.Contains(titleBounds), "first task title fits in the initial viewport above the footer at 150%");

                ResizeCall("BeginResize", tiny.Right, tiny.Bottom);
                ResizeCall("PreviewResize", tiny.Right + (int)Math.Round(180 * dx), tiny.Bottom + (int)Math.Round(260 * dy));
                NativeBounds();
                var expandedHeader = Visuals(root).OfType<Border>().Single(b => AutomationProperties.GetAutomationId(b) == "WidgetDateBand");
                VerifyDateRow(root, false);
                Check(expandedHeader.IsVisible && ScreenBounds(expandedHeader).Height > dateBounds.Height,
                    "growing the live resize preview restores the full calendar header");
                CompleteGrip(true);
                planner.UpdateOptions(o => { o.WidgetWidthDip = 300; o.WidgetHeightDip = 250; o.FontScalePercent = 115; });
                start = NativeBounds();
                byte[] initialFile = File.ReadAllBytes(planner.Storage.DataFile);
                int prior = publications;
                ResizeCall("BeginResize", start.Right, start.Bottom);
                ResizeCall("PreviewResize", start.Right + (int)Math.Round(20 * dx), start.Bottom + (int)Math.Round(10 * dy));
                ResizeCall("PreviewResize", start.Right + (int)Math.Round(60 * dx), start.Bottom + (int)Math.Round(40 * dy));
                RectPx preview = NativeBounds();
                Check(preview.Left == start.Left && preview.Top == start.Top &&
                    Math.Abs(preview.Right - start.Right - 60 * dx) <= 1 && Math.Abs(preview.Bottom - start.Bottom - 40 * dy) <= 1,
                    "continuous native preview with fixed origin");
                Check(publications == prior && initialFile.SequenceEqual(File.ReadAllBytes(planner.Storage.DataFile)),
                    "preview never writes settings");
                CompleteGrip(false);
                var loaded = planner.Storage.Load().Options;
                Check(publications == prior + 1 && loaded.WidgetWidthDip == 360 && loaded.WidgetHeightDip == 290 &&
                    loaded.FontScalePercent == 115, "release persists both axes exactly once");

                start = NativeBounds();
                prior = publications;
                ResizeCall("BeginResize", start.Right, start.Bottom);
                ResizeCall("PreviewResize", start.Right - 30, start.Bottom + 50);
                CompleteGrip(true);
                Check(NativeBounds().Equals(start) && publications == prior, "canceled capture restores the saved frame");
                ResizeCall("BeginResize", start.Right, start.Bottom);
                ResizeCall("PreviewResize", start.Right - 30, start.Bottom + 50);
                // Exercise the controller's actual rejected-transaction path
                // without opening a native error dialog over the user's work.
                var exiting = typeof(Planner).GetField("exiting", BindingFlags.NonPublic | BindingFlags.Instance);
                exiting.SetValue(planner, true);
                try { CompleteGrip(false); } finally { exiting.SetValue(planner, false); }
                Check(NativeBounds().Equals(start) && publications == prior, "rejected save rolls native geometry back");
                ResizeCall("BeginResize", start.Right, start.Bottom);
                ResizeCall("PreviewResize", start.Right - 30, start.Bottom + 50);
                Run("SetVisible", false);
                Run("SetVisible", true);
                Check(NativeBounds().Equals(start) && publications == prior, "hiding cancels the uncommitted resize");

                planner.UpdateOptions(o => { o.WidgetWidthDip = 0; o.WidgetHeightDip = 200; });
                start = NativeBounds();
                ResizeCall("BeginResize", start.Right, start.Bottom);
                ResizeCall("PreviewResize", start.Right, start.Bottom + (int)Math.Round(30 * dy));
                CompleteGrip(false);
                Check(planner.State.Options.WidgetWidthDip == 0 && planner.State.Options.WidgetHeightDip == 230,
                    "vertical drag preserves automatic width");
                planner.UpdateOptions(o => { o.WidgetWidthDip = 280; o.WidgetHeightDip = 0; });
                start = NativeBounds();
                ResizeCall("BeginResize", start.Right, start.Bottom);
                ResizeCall("PreviewResize", start.Right + (int)Math.Round(20 * dx), start.Bottom);
                CompleteGrip(false);
                Check(planner.State.Options.WidgetWidthDip == 300 && planner.State.Options.WidgetHeightDip == 0,
                    "horizontal drag preserves automatic height");
                // Expanding a preference near the edge may move the card inwards;
                // dragging at that same edge must not move the original corner.
                planner.State.WidgetX = work.Work.Right - 3;
                planner.State.WidgetY = work.Work.Bottom - 3;
                Run("RestorePosition");
                start = NativeBounds();
                ResizeCall("BeginResize", start.Right, start.Bottom);
                ResizeCall("PreviewResize", start.Right + 500, start.Bottom + 500);
                ResizeCall("PreviewResize", start.Right + 900, start.Bottom + 900);
                preview = NativeBounds();
                Check(preview.Left == start.Left && preview.Top == start.Top && preview.Right <= work.Work.Right && preview.Bottom <= work.Work.Bottom,
                    "drag at the work-area edge stays anchored");
                CompleteGrip(true);
                planner.UpdateOptions(o => { o.WidgetWidthDip = 640; o.WidgetHeightDip = 420; });
                var expanded = NativeBounds();
                Check(expanded.Left < start.Left && expanded.Right <= work.Work.Right && expanded.Bottom <= work.Work.Bottom,
                    "settings can expand inward from a screen edge");
                Check(planner.Storage.Load().Options.WidgetWidthDip == 640, "saved size survives reload");
            }
            finally
            {
                planner.State.Tasks.RemoveAll(t => t.Id == firstTask.Id);
                planner.State.WidgetX = originalX; planner.State.WidgetY = originalY;
                planner.UpdateOptions(o => { o.WidgetWidthDip = originalOptions.WidgetWidthDip;
                    o.WidgetHeightDip = originalOptions.WidgetHeightDip; o.FontScalePercent = originalOptions.FontScalePercent; });
                Run("RestorePosition");
                planner.Changed -= publish;
            }
        }

        static RectPx NativeBounds()
        {
            var source = FindWidget();
            ((FrameworkElement)source.RootVisual).UpdateLayout();
            RectPx rect;
            Check(GetWindowRect(source.Handle, out rect), "read widget bounds");
            return rect;
        }

        static Thumb Grip()
        {
            var root = (FrameworkElement)FindWidget().RootVisual;
            root.UpdateLayout();
            return Visuals(root).OfType<Thumb>().Single(t => System.Windows.Automation.AutomationProperties.GetName(t) == "调整小组件大小");
        }

        static void CompleteGrip(bool canceled)
        {
            Grip().RaiseEvent(new DragCompletedEventArgs(0, 0, canceled) { RoutedEvent = Thumb.DragCompletedEvent });
        }

        static void ResizeCall(string name, int x, int y)
        {
            WidgetType.GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance).Invoke(widget, new object[] { x, y });
        }

        static void VerifyWidgetOptions(Planner planner)
        {
            var state = planner.State;
            var originalOptions = state.Options;
            var originalTasks = state.Tasks;
            var originalLists = state.Lists;
            var today = DateTime.Today;
            try
            {
                var options = state.Options = new AppOptions();
                Check(options.WidgetRows == 4 && options.WidgetScope == "all" && !options.WidgetImportantOnly &&
                    options.WidgetListDeadlines, "backward-compatible widget defaults");
                options.WidgetRows = 10;
                state.Lists = new List<TodoList> {
                    new TodoList { Id = "inbox", Title = "收集箱", Color = "#A882FF" },
                    new TodoList { Id = "l0", Title = "W#list0", Due = today, Color = "#A882FF" },
                    new TodoList { Id = "l6", Title = "W#list6", Due = today.AddDays(6).AddHours(15), Color = "#A882FF" }
                };
                state.Tasks = new List<TodoItem>();
                Action<string, DateTime?, int> add = (name, due, priority) => state.Tasks.Add(
                    new TodoItem { Id = name, ListId = "inbox", Title = "W#" + name, Due = due, Priority = priority });
                add("old", today.AddDays(-1), 1); add("midnight", today, 2); add("tonight", today.AddHours(23), 0);
                add("tomorrow", today.AddDays(1), 0); add("six", today.AddDays(6).AddHours(23), 1);
                add("seven", today.AddDays(7), 2); add("undated", null, 1); add("done", today, 2);
                state.Tasks.Last().Done = true;

                ExpectItems(9, "old", "midnight", "tonight", "tomorrow", "six", "seven", "undated", "list0", "list6");
                options.WidgetScope = "today";
                ExpectItems(3, "midnight", "tonight", "list0");
                options.WidgetScope = "week";
                ExpectItems(6, "midnight", "tonight", "tomorrow", "six", "list0", "list6");
                options.WidgetImportantOnly = true;
                ExpectItems(2, "midnight", "six");
                options.WidgetScope = "all";
                options.WidgetRows = 1;
                ExpectItems(5, "old");
                options.WidgetRows = 10;
                options.WidgetListDeadlines = false;
                options.WidgetImportantOnly = false;
                ExpectItems(7, "old", "midnight", "tonight", "tomorrow", "six", "seven", "undated");
                for (int i = 0; i < 6; i++) add("extra" + i, today.AddDays(2 + i), 0);
                Run("RefreshView");
                Check(TextIn(FindWidget()).Count(t => t.StartsWith("W#", StringComparison.Ordinal)) == 10,
                    "ten-row cap");
                VerifyScaleOnDisplays(planner);
            }
            finally
            {
                state.Options = originalOptions;
                state.Tasks = originalTasks;
                state.Lists = originalLists;
                Run("RefreshView");
            }
        }

        static void VerifyScaleOnDisplays(Planner planner)
        {
            var state = planner.State;
            double savedX = state.WidgetX, savedY = state.WidgetY;
            var displays = new List<RectPx>();
            EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr monitor, IntPtr dc, ref RectPx bounds, IntPtr data) {
                var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                if (GetMonitorInfo(monitor, ref info)) displays.Add(info.Work);
                return true;
            }, IntPtr.Zero);
            Check(displays.Count > 0, "an active display is available");
            try
            {
                foreach (var work in displays)
                {
                    state.WidgetX = work.Left + 8;
                    state.WidgetY = work.Top + 8;
                    Run("RestorePosition");
                    // Inspect the first frame, before a subsequent layout or desktop poll can repair it.
                    var source = FindWidget();
                    var root = (FrameworkElement)source.RootVisual;
                    var frame = NativeBounds();
                    uint dpiX, dpiY;
                    Check(GetDpiForMonitor(MonitorFromWindow(source.Handle, 2), 0, out dpiX, out dpiY) == 0, "destination monitor DPI");
                    int expected = Math.Min(work.Right - work.Left, (int)Math.Round(326 * dpiX / 96.0));
                    Check(frame.Left == work.Left + 8 && Math.Abs(frame.Right - frame.Left - expected) <= 1 &&
                        Math.Abs(ScreenWidth(root) - expected) <= 1 && frame.Top >= work.Top && frame.Bottom <= work.Bottom,
                        "native and rendered bounds immediately match after crossing a display");
                    var region = CreateRectRgn(0, 0, 0, 0);
                    try
                    {
                        RectPx clip;
                        Check(region != IntPtr.Zero && GetWindowRgn(source.Handle, region) > 1 && GetRgnBox(region, out clip) > 1 &&
                            clip.Left == 0 && clip.Top == 0 && Math.Abs(clip.Right - expected) <= 1 &&
                            Math.Abs(clip.Bottom - (frame.Bottom - frame.Top)) <= 1, "rounded native region follows the very first frame");
                    }
                    finally { if (region != IntPtr.Zero) DeleteObject(region); }
                    Check(Math.Abs(source.CompositionTarget.TransformToDevice.M11 * 96 - GetDpiForWindow(source.Handle)) <= 1 &&
                        Visuals(root).OfType<UIElement>().All(v => v.CacheMode == null && v.Effect == null),
                        "native DPI and live WPF visual tree with no bitmap-cached card or shadow");
                    var title = Visuals(root).OfType<TextBlock>().First(t => t.Text == "CKYTODO");
                    var glyphs = Glyphs(VisualTreeHelper.GetDrawing(title)).ToList();
                    Check(glyphs.Count > 0 && glyphs.All(g => Math.Abs(g.PixelsPerDip - VisualTreeHelper.GetDpi(title).PixelsPerDip) < 0.01),
                        "title glyph runs use the current WPF device DPI");
                    Console.WriteLine("After move to {0} DPI: native {1} px, rendered {2:F0} px, glyph pixels/DIP {3:F2}.",
                        dpiX, frame.Right - frame.Left, ScreenWidth(root), glyphs[0].PixelsPerDip);
                    VerifyScale(state.Options);
                }
            }
            finally
            {
                state.WidgetX = savedX;
                state.WidgetY = savedY;
                Run("RestorePosition");
            }
            Console.WriteLine("Verified widget zoom on " + displays.Count + " display(s).");
        }

        static void VerifyScale(AppOptions options)
        {
            Check(options.FontScalePercent == 100, "original widget defaults to 100 percent");
            var dimensions = new Dictionary<int, Size>();
            double baselineText = 0, baselineIcon = 0;
            foreach (int percent in new[] { 100, 85, 115, 130, 150, 150, 85, 100 })
            {
                options.FontScalePercent = percent;
                Run("RefreshView");
                var source = FindWidget();
                var root = (FrameworkElement)source.RootVisual;
                root.UpdateLayout();
                RectPx rect;
                Check(GetWindowRect(source.Handle, out rect), "native bounds available");
                var work = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                IntPtr monitor = MonitorFromWindow(source.Handle, 2);
                uint dpiX = 0, dpiY = 0;
                Check(GetMonitorInfo(monitor, ref work) && GetDpiForMonitor(monitor, 0, out dpiX, out dpiY) == 0, "monitor metrics available");
                double zoom = percent / 100.0, factor = dpiX / 96.0 * zoom;
                int expectedWidth = (int)Math.Ceiling(Math.Min(326, Math.Floor((work.Work.Right - work.Work.Left) / factor)) * factor);
                var size = new Size(rect.Right - rect.Left, rect.Bottom - rect.Top);
                Check(Math.Abs(size.Width - expectedWidth) <= 1 && rect.Left >= work.Work.Left && rect.Right <= work.Work.Right &&
                    rect.Top >= work.Work.Top && rect.Bottom <= work.Work.Bottom, "native widget dimensions fit its monitor at " + percent);
                if (dimensions.ContainsKey(percent)) Check(size == dimensions[percent], "zoom does not accumulate at " + percent);
                dimensions[percent] = size;
                var title = Visuals(root).OfType<TextBlock>().First(t => t.Text == "CKYTODO");
                var logo = Visuals(root).OfType<Image>().First();
                double textPx = ScreenWidth(title), logoPx = ScreenWidth(logo);
                if (baselineText == 0) { baselineText = textPx; baselineIcon = logoPx; }
                Check(Math.Abs(textPx - baselineText * zoom) <= 3 && Math.Abs(logoPx - baselineIcon * zoom) <= 3,
                    "actual glyph run area and logo scale together at " + percent);
                var footer = Visuals(root).OfType<Button>().First(b => Object.Equals(b.Content, "收起"));
                var center = footer.PointToScreen(new Point(footer.ActualWidth / 2, footer.ActualHeight / 2));
                Check(center.X >= rect.Left && center.X < rect.Right && center.Y >= rect.Top && center.Y < rect.Bottom &&
                    footer.InputHitTest(new Point(footer.ActualWidth / 2, footer.ActualHeight / 2)) != null,
                    "footer has a visible and hittable button at " + percent);
                if (percent == 150 || percent == 100) VerifyConstrainedLayout(root, zoom);
            }
        }

        static double ScreenWidth(FrameworkElement element)
        {
            return element.PointToScreen(new Point(element.ActualWidth, 0)).X - element.PointToScreen(new Point(0, 0)).X;
        }

        static Rect ScreenBounds(FrameworkElement element)
        {
            return new Rect(element.PointToScreen(new Point()), element.PointToScreen(new Point(element.ActualWidth, element.ActualHeight)));
        }

        static void VerifyIdleRefresh(Planner planner)
        {
            var tick = WidgetType.GetMethod("MaintainDesktop", BindingFlags.NonPublic | BindingFlags.Instance);
            var now = DateTime.Today.AddHours(8);
            var source = FindWidget();
            var original = source.RootVisual;
            // Unpublished model changes let us distinguish a clock check from a data refresh.
            var unpublished = new TodoItem { Id = "idle-probe", ListId = "inbox", Title = "未发布的测试任务", Due = now.AddYears(-1) };
            planner.State.Tasks.Add(unpublished);
            try
            {
                var watch = Stopwatch.StartNew();
                for (int minute = 0; minute < 60; minute++)
                    tick.Invoke(widget, new object[] { now.AddMinutes(minute) });
                watch.Stop();
                Check(ReferenceEquals(original, source.RootVisual) && !TextIn(source).Contains(unpublished.Title),
                    "sixty idle minutes retain the tree and do not scan unpublished changes");
                Console.WriteLine("60 idle minute boundaries with {0:N0} tasks on a live desktop host: {1:F2} ms.",
                    planner.State.Tasks.Count - 1, watch.Elapsed.TotalMilliseconds);
                Run("RefreshView");
                Check(TextIn(source).Contains(unpublished.Title), "published agenda changes become visible");
                var refreshed = source.RootVisual;
                Run("RefreshView");
                Check(ReferenceEquals(refreshed, source.RootVisual), "unchanged published preview keeps controls and scroll state");
            }
            finally { planner.State.Tasks.Remove(unpublished); Run("RefreshView"); }
        }

        static void VerifyDeadlineTransitions(Planner planner)
        {
            var tasks = planner.State.Tasks;
            var lists = planner.State.Lists;
            var options = planner.State.Options;
            var day = new DateTime(2031, 12, 31);
            var due = day.AddHours(12);
            var source = FindWidget();
            var tick = WidgetType.GetMethod("MaintainDesktop", BindingFlags.NonPublic | BindingFlags.Instance);
            Action<DateTime> setClock = t => tick.Invoke(widget, new object[] { t });
            try
            {
                planner.State.Options = new AppOptions { WidgetScope = "today" };
                planner.State.Lists = new List<TodoList> { new TodoList { Id = "inbox", Title = "收集箱", Due = due, HasDueTime = true } };
                planner.State.Tasks = new List<TodoItem> {
                    new TodoItem { Id = "timed", ListId = "inbox", Title = "计时", Due = due, HasDueTime = true },
                    new TodoItem { Id = "day", ListId = "inbox", Title = "全天", Due = day },
                    new TodoItem { Id = "next", ListId = "inbox", Title = "新年", Due = day.AddDays(1), HasDueTime = true }
                };
                setClock(due.AddMinutes(-1));
                var original = source.RootVisual;
                TextIn(source);
                var timed = Visuals(original).OfType<TextBlock>().Where(t => t.Text == "今天 12:00").ToList();
                Check(timed.Count == 2, "both task and list deadline labels present");
                setClock(due);
                Check(timed.All(t => t.Text == "今天 12:00"), "the precise cutoff retains the existing strict overdue rule");
                setClock(due.AddTicks(1));
                Check(ReferenceEquals(original, source.RootVisual) && timed.All(t => t.Text == "已逾期 今天 12:00" &&
                    t.FontWeight == FontWeights.Bold) && TextIn(source).Contains("今天 全天"), "only due timed labels update in place");
                setClock(due.AddMinutes(-1));
                Check(timed.All(t => t.Text == "今天 12:00" && t.FontWeight == FontWeights.Normal),
                    "clock adjustment restores future deadlines in the same controls");
                var tomorrow = day.AddDays(1);
                setClock(tomorrow);
                Check(!ReferenceEquals(original, source.RootVisual) && TextIn(source).Contains("2032 / 01") &&
                    TextIn(source).Contains("新年") && !TextIn(source).Contains("计时") &&
                    TextIn(source).Contains("今天 00:00"), "midnight advances heading, filter and all-day semantics");
                setClock(tomorrow.AddSeconds(1));
                Check(TextIn(source).Contains("已逾期 今天 00:00"), "midnight timed deadline changes after the exact boundary");
            }
            finally
            {
                planner.State.Tasks = tasks; planner.State.Lists = lists; planner.State.Options = options;
                Run("RefreshView");
            }
        }

        static void VerifyConstrainedLayout(FrameworkElement root, double zoom)
        {
            // Exercise the production layout path with a 286 x 260 logical
            // work area; leave all physical displays and the user's windows alone.
            double width = Math.Floor(286 / zoom), height = Math.Floor(260 / zoom);
            WidgetType.GetMethod("FitToWorkArea", BindingFlags.Instance | BindingFlags.NonPublic)
                .Invoke(widget, new object[] { width, height });
            var transform = root.LayoutTransform.Value;
            var available = new Size(width * transform.M11, height * transform.M22);
            root.Measure(available);
            root.Arrange(new Rect(new Point(), available));
            root.UpdateLayout();
            var scroll = Visuals(root).OfType<ScrollViewer>().Single();
            Check(scroll.ScrollableHeight > 0 && scroll.ViewportHeight > 0, "small display scrolls the agenda");
            var footer = Visuals(root).OfType<Button>().First(b => Object.Equals(b.Content, "收起"));
            Check(footer.TranslatePoint(new Point(0, 0), root).Y + footer.ActualHeight <= root.ActualHeight + 1,
                "footer stays inside the work area");
            scroll.ScrollToEnd();
            root.UpdateLayout();
            Check(scroll.VerticalOffset >= scroll.ScrollableHeight - 1 && footer.IsVisible, "last rows remain reachable");
            scroll.ScrollToTop();
            root.UpdateLayout();
            var add = Visuals(root).OfType<Button>().First(b => Object.Equals(b.Content, "+"));
            Rect addBounds = add.TransformToAncestor(root).TransformBounds(new Rect(add.RenderSize));
            Check(addBounds.Left >= -1 && addBounds.Right <= root.ActualWidth + 1 &&
                addBounds.Top >= -1 && addBounds.Bottom < root.ActualHeight, "header action remains accessible at the top");
            var month = Visuals(root).OfType<Canvas>().First(c => c.ToolTip is string && ((string)c.ToolTip).StartsWith("本月"));
            Check(month.IsVisible && month.ActualWidth > 0, "the monthly deadline map remains present on narrow displays");
        }

        static void ExpectItems(int count, params string[] names)
        {
            Run("RefreshView");
            var labels = TextIn(FindWidget());
            var found = labels.Where(t => t.StartsWith("W#", StringComparison.Ordinal)).Select(t => t.Substring(2));
            Check(labels.Contains(count.ToString("D2")) && found.OrderBy(s => s).SequenceEqual(names.OrderBy(s => s)), "filtered preview and total");
        }

        static void VerifyDragRefresh(Planner planner)
        {
            var original = FindWidget().RootVisual;
            var header = Visuals(original).OfType<Border>().First(b => b.Cursor == Cursors.SizeAll);
            // Simulate capture loss in-process without taking control of the user's mouse.
            var dragging = WidgetType.GetField("dragging", BindingFlags.NonPublic | BindingFlags.Instance);
            Visual published = null;
            Action publish = delegate { Run("RefreshView"); published = FindWidget().RootVisual; };
            planner.Changed += publish;
            try
            {
                dragging.SetValue(widget, true);
                planner.State.Tasks.Add(new TodoItem { Id = "drag", ListId = "inbox", Title = "拖动中更新" });
                Run("RefreshView");
                Check(ReferenceEquals(original, FindWidget().RootVisual), "preserve the captured header during drag");
                header.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.LostMouseCaptureEvent });
                Check(published != null && ReferenceEquals(published, FindWidget().RootVisual) &&
                    TextIn(FindWidget()).Contains("拖动中更新"), "one refresh publishes the latest state after drag");
            }
            finally
            {
                planner.Changed -= publish;
                dragging.SetValue(widget, false);
                planner.State.Tasks.Clear();
            }
        }

        static void VerifyRendering(HwndSource source, string previewPath, bool english)
        {
            var root = (FrameworkElement)source.RootVisual;
            root.UpdateLayout();
            Matrix device = source.CompositionTarget.TransformToDevice;
            var image = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * device.M11),
                (int)Math.Ceiling(root.ActualHeight * device.M22), 96 * device.M11, 96 * device.M22, PixelFormats.Pbgra32);
            image.Render(root);
            var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
            image.CopyPixels(pixels, image.PixelWidth * 4, 0);
            int purple = 0;
            for (int p = 0; p < pixels.Length; p += 4)
                if (pixels[p] == 255 && pixels[p + 1] == 130 && pixels[p + 2] == 168 && pixels[p + 3] == 255) purple++;
            Check(purple > 40, "rasterized primary purple");
            Check(((Border)root).Background.ToString() == "#FFFFFCF7" &&
                Visuals(root).OfType<Border>().Any(b => b.Background != null && b.Background.ToString() == "#FFD4ADFF"),
                "cream widget with a lilac date header");
            var add = Visuals(root).OfType<Button>().Single(b => Equals(b.Content, "+"));
            Check(add.Background.ToString() == "#FFA882FF" && add.Foreground.ToString() == "#FF281735",
                "widget add action uses ink on brand purple");
            var title = Visuals(root).OfType<TextBlock>().First(t => t.Text == "CKYTODO");
            Check(RenderedFaces(title).All(f => f.FontUri.Scheme == "pack" &&
                f.FamilyNames.Values.Any(n => n.StartsWith("Space Grotesk", StringComparison.OrdinalIgnoreCase))),
                "widget wordmark uses bundled Space Grotesk");
            var day = Visuals(root).OfType<TextBlock>().Single(t =>
                AutomationProperties.GetName(t).StartsWith(english ? "Today " : "今天 ", StringComparison.Ordinal));
            var digits = RenderedFaces(day);
            if (english)
                Check(digits.All(f => f.FontUri.Scheme == "pack" &&
                    f.FamilyNames.Values.Any(n => n.StartsWith("Space Mono", StringComparison.OrdinalIgnoreCase))),
                    "English widget date uses bundled Space Mono");
            else
            {
                string localFont = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                    "CKYTODO", "Fonts", "LemiPixel.ttf");
                bool lemiAvailable = File.Exists(localFont) ||
                    Fonts.SystemFontFamilies.Any(f => f.FamilyNames.Values.Any(IsLemi));
                var weekday = Visuals(root).OfType<TextBlock>().Single(t => t.Text.StartsWith("星期", StringComparison.Ordinal));
                var dateFaces = digits.Concat(RenderedFaces(weekday));
                bool lemiRendered = dateFaces.All(f => IsLemi(f.FontUri.ToString()) || f.FamilyNames.Values.Any(IsLemi));
                Check(lemiAvailable == lemiRendered, lemiAvailable ? "uses the local pixel typeface" : "uses a readable system fallback");
            }
            Console.WriteLine("Rendered widget date: " + string.Join(", ", digits.Select(f => f.FamilyNames.Values.First()).Distinct()));
            Check(Visuals(root).OfType<Image>().Any(i => i.Source is BitmapSource && ((BitmapSource)i.Source).PixelWidth > 0), "decoded logo resource");
            if (previewPath != null)
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using (var file = File.Create(previewPath)) encoder.Save(file);
            }
        }

        static List<GlyphTypeface> RenderedFaces(TextBlock label)
        {
            var runs = Glyphs(VisualTreeHelper.GetDrawing(label)).ToList();
            Check(runs.Count != 0 && runs.All(g => g.GlyphIndices.Count > 0 && g.GlyphIndices.All(index => index != 0)),
                "all glyphs are readable for " + label.Text);
            return runs.Select(g => g.GlyphTypeface).ToList();
        }

        static bool IsLemi(string name)
        {
            return name.IndexOf("Lemi", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("乐米", StringComparison.Ordinal) >= 0;
        }

        static IEnumerable<GlyphRun> Glyphs(Drawing drawing)
        {
            var run = drawing as GlyphRunDrawing;
            if (run != null) yield return run.GlyphRun;
            var group = drawing as DrawingGroup;
            if (group != null)
                foreach (Drawing child in group.Children)
                    foreach (var nested in Glyphs(child)) yield return nested;
        }

        static List<string> TextIn(HwndSource source)
        {
            var root = (FrameworkElement)source.RootVisual;
            root.UpdateLayout();
            return Visuals(root).OfType<TextBlock>().Select(t => t.Text).ToList();
        }

        static IEnumerable<DependencyObject> Visuals(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                yield return child;
                foreach (var item in Visuals(child)) yield return item;
            }
        }

        static HwndSource FindWidget()
        {
            return PresentationSource.CurrentSources.OfType<HwndSource>().SingleOrDefault(s => {
                if (s.IsDisposed || s.Handle == IntPtr.Zero) return false;
                var text = new StringBuilder(128);
                GetWindowText(s.Handle, text, text.Capacity);
                return text.ToString() == "CKYTODO 小组件";
            });
        }

        static void Run(string name, params object[] args) { WidgetType.GetMethod(name).Invoke(widget, args); }
        static void Check(bool pass, string name) { if (!pass) throw new InvalidOperationException(name); }
        static string ClassOf(IntPtr handle)
        {
            var name = new StringBuilder(128);
            GetClassName(handle, name, name.Capacity);
            return name.ToString();
        }
        [StructLayout(LayoutKind.Sequential)] struct RectPx { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public RectPx Bounds, Work; public int Flags; }
        delegate bool MonitorVisitor(IntPtr monitor, IntPtr dc, ref RectPx bounds, IntPtr data);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, MonitorVisitor visitor, IntPtr data);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr handle, uint flags);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr handle);
        [DllImport("user32.dll")] static extern int GetWindowRgn(IntPtr handle, IntPtr region);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRectRgn(int left, int top, int right, int bottom);
        [DllImport("gdi32.dll")] static extern int GetRgnBox(IntPtr region, out RectPx rect);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr handle, out RectPx rect);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr handle);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr handle);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr handle);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle, out uint process);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr handle, int option);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr handle, StringBuilder text, int capacity);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr handle, StringBuilder text, int capacity);
    }
}
