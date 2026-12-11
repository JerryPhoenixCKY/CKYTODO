using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Dayfold.Tests
{
    internal static class MainWindowFlow
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        const string LongTitle = "在月度评审开始之前完成全部样机与复核清单的归档，确认第二轮变更记录、附件及截止日期均已核对";
        static MainWindow window;

        [STAThread]
        static int Main()
        {
            var ui = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var store = new Store(Path.Combine(Path.GetTempPath(), "CKYTODO-Workspace-" + Guid.NewGuid().ToString("N")));
            try {
                var seed = AppState.Fresh();
                var today = DateTime.Today;
                var deadline = today.AddHours(12);
                seed.Lists.First(l => l.Id == "work").Due = today;
                seed.Tasks.Add(new TodoItem { Id = "long", ListId = "inbox", Title = LongTitle, Notes = "working-needle", Due = deadline, HasDueTime = true, Priority = 2 });
                for (int i = 0; i < 380; i++) seed.Tasks.Add(new TodoItem { Title = "样例 " + i, ListId = "study", Tags = "#sample" });
                store.Save(seed);
                using (var planner = new Planner(store)) {
                    window = new MainWindow(planner) {
                        Width = 1180, Height = 760, Left = SystemParameters.VirtualScreenLeft - 1800,
                        Top = SystemParameters.VirtualScreenTop - 1200, WindowStartupLocation = WindowStartupLocation.Manual,
                        ShowActivated = false, ShowInTaskbar = false
                    };
                    window.Show(); Layout();
                    var sidebar = Field("listScroll");
                    var preview = Field("aside");
                    Click("全部任务"); Click("重要任务");
                    Check(ReferenceEquals(preview, Field("aside")) && ReferenceEquals(sidebar, Field("listScroll")), "stable preview and sidebar");
                    Click("日历"); Click("下个月"); Click("回到今天");
                    Check(ReferenceEquals(sidebar, Field("listScroll")), "month navigation reuses sidebar");
                    ButtonNamed(today.ToString("yyyy年M月d日") + " · 2 项截止");
                    Check(HasText(LongTitle) && HasText("工作"), "task and list in day details");

                    var search = Walk(window).OfType<TextBox>().Single(x => AutomationProperties.GetName(x) == "搜索任务、清单或标签");
                    foreach (string query in new[] { "#sample", "unfinished", "working-needle" }) search.Text = query;
                    Layout();
                    Check(HasText(LongTitle) && HasText("“working-needle”  ·  1 项结果"), "latest queued query and notes search");
                    search.Text = "#sample";
                    Click("今日待办");
                    Check(search.Text == "" && HasText("今日进度"), "navigation supersedes pending search");
                    planner.ToggleTask("long"); Layout();
                    Click("已完成"); Check(HasText(LongTitle), "new state invalidates task groups");
                    planner.UpdateOptions(o => { o.CalendarCompleted = false; o.CalendarListDeadlines = false; });
                    Click("日历"); ButtonNamed(today.ToString("yyyy年M月d日") + " · 无截止事项");
                    Check(!HasText(LongTitle), "new calendar preferences invalidate day index");
                    planner.ToggleTask("long"); Layout();
                    planner.UpdateOptions(o => { o.FontScalePercent = 150; o.CalendarCompleted = true; o.CalendarListDeadlines = true; });
                    window.Width = 680; window.Height = 510; Layout();
                    var add = ButtonNamed("新建任务");
                    Check(Inside(add, (FrameworkElement)window.Content), "add task in narrow toolbar");
                    Click("打开导航与清单");
                    var important = ButtonNamed("重要任务"); important.BringIntoView(); Layout();
                    Check(Inside(important, (FrameworkElement)Field("listScroll")), "drawer navigation reachable by scrolling");
                    Click("重要任务");
                    var title = Walk(window).OfType<TextBlock>().Single(x => x.Text == LongTitle);
                    var pageScroll = (ScrollViewer)Field("contentScroll");
                    title.BringIntoView(); Layout();
                    Check(title.TextWrapping == TextWrapping.Wrap && title.ActualHeight > 1.6 * title.FontSize && Inside(title, pageScroll),
                        "full multiline task title in narrow view at 150 percent");
                    Check(Walk(window).OfType<TextBlock>().Any(x => x.Text.Contains("12:00")), "task deadline remains available");
                    Click("打开导航与清单"); Click("日历");
                    Click("下个月"); Click("回到今天");
                    var onDay = ButtonNamed(today.ToString("yyyy年M月d日") + " · 2 项截止");
                    onDay.BringIntoView(); Layout(); Click(AutomationProperties.GetName(onDay));
                    var dayAdd = ButtonNamed("当天任务"); dayAdd.BringIntoView(); Layout();
                    Check(Inside(dayAdd, (FrameworkElement)Field("contentScroll")) && HasText(LongTitle), "narrow day agenda and its add button");
                    CheckTimeBoundaries(deadline);
                    CheckSchedules(planner, store.DirectoryPath, today);
                    window.Close();
                }
                Console.WriteLine("PASS  Workspace indexes, latest search, navigation, state replacement, calendar filters, exact deadlines/midnight, 150% drawer/task/calendar");
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
            finally {
                if (window != null && window.IsVisible) window.Close();
                ui.Shutdown();
                if (Directory.Exists(store.DirectoryPath)) {
                    foreach (var file in Directory.GetFiles(store.DirectoryPath)) File.Delete(file);
                    Directory.Delete(store.DirectoryPath);
                }
            }
        }

        static void CheckSchedules(Planner planner, string directory, DateTime today)
        {
            var transfer = typeof(MainWindow).Assembly.GetType("Dayfold.ScheduleTransfer");
            const BindingFlags utility = BindingFlags.Static | BindingFlags.NonPublic;
            var address = transfer.GetMethod("Address", utility);
            Check(((Uri)address.Invoke(null, new object[] { "webcal://example.org/class.ics" })).Scheme == "https", "webcal becomes HTTPS");
            try {
                address.Invoke(null, new object[] { "http://example.org/class.ics" });
                throw new InvalidOperationException("Expected insecure URL to be rejected");
            } catch (TargetInvocationException e) { Check(e.InnerException is InvalidDataException, "invalid scheme status"); }
            string fixture = Path.Combine(directory, "课表.zip");
            string title = "信号与系统 · 课程实验";
            string raw = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//CKYTODO//Calendar Test//EN\r\nBEGIN:VEVENT\r\nUID:cke1\r\n" +
                "DTSTAMP:20260101T000000Z\r\nDTSTART:" + today.ToString("yyyyMMdd") + "T090000\r\nDTEND:" + today.ToString("yyyyMMdd") +
                "T101500\r\nRRULE:FREQ=DAILY;COUNT=2\r\nSUMMARY:" + title + "\r\nLOCATION:教学楼 301\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
            using (var stream = File.Create(fixture))
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Create))
            using (var writer = new StreamWriter(archive.CreateEntry("term/COURSE.ICS").Open()))
                writer.Write(raw.Replace("\r\n", "\r"));
            var read = transfer.GetMethod("FromFile", utility);
            var args = new object[] { fixture, System.Threading.CancellationToken.None };
            string content = (string)read.Invoke(null, args);
            var save = typeof(MainWindow).GetMethod("SaveCalendarFile", Private);
            object[] values = { window, fixture, content };
            Check((bool)save.Invoke(window, values), "imported calendar persisted");
            string sourceId = planner.State.ScheduleSources.Single().Id;
            Check((bool)save.Invoke(window, values) && planner.State.ScheduleSources.Single().Id == sourceId,
                "repeat ZIP import keeps one source with a stable ID");
            var persisted = new Store(directory).Load().ScheduleSources.Single();
            Check(persisted.Name == "课表" && persisted.Content == content, "ZIP calendar survives reload");
            File.WriteAllText(fixture, "This is a login page.");
            try {
                read.Invoke(null, args);
                throw new InvalidOperationException("Expected malformed ZIP to fail");
            } catch (TargetInvocationException) { Check(planner.State.ScheduleSources[0].Content == content, "old snapshot survives malformed file"); }
            WaitForCalendar();
            ButtonNamed(today.ToString("yyyy年M月d日") + " · 2 项截止 · 1 项日程");
            Check(HasText(title) && HasText("教学楼 301") && HasText(LongTitle), "month mixes course and deadlines");
            Click("周视图"); WaitForCalendar();
            ButtonNamed("下一周");
            Click("查看" + today.ToString("M月d日") + "的日程"); WaitForCalendar();
            Check(planner.State.Options.CalendarView == "day" && HasText("09:00 – 10:15  ·  课表"), "weekly drill-down to timed agenda");
            Click("下一天"); WaitForCalendar();
            Check(HasText(title) && !HasText(LongTitle), "recurring course follows day navigation");
            Click("下一天"); WaitForCalendar();
            Check(!HasText(title), "recurrence count respected");
            CheckDateJump(planner);
            Click("回到今天"); Click("月视图"); WaitForCalendar();
        }

        static void CheckDateJump(Planner planner)
        {
            DateTime target = new DateTime(2032, 2, 29);
            foreach (var mode in new[] { "日", "周", "月" })
            {
                Click(mode + "视图"); WaitForCalendar();
                Click("跳转到日期");
                var popup = (System.Windows.Controls.Primitives.Popup)Field("dateJump");
                var input = Walk(popup.Child).OfType<TextBox>().Single();
                var go = Walk(popup.Child).OfType<Button>().Single(b => AutomationProperties.GetName(b) == "前往目标日期");
                input.Text = "2032-02-30";
                go.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(popup.IsOpen, "invalid jump keeps the date field editable");
                window.RefreshView();
                Check(input.Text == "2032-02-30" && popup.IsOpen, "background refresh preserves the jump in progress");
                input.Text = target.ToString("yyyy-MM-dd");
                go.RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(); WaitForCalendar();
                Check(!popup.IsOpen && (DateTime)Field("selected") == target &&
                    planner.State.Options.CalendarView == (mode == "日" ? "day" : mode == "周" ? "week" : "month"),
                    "date jump keeps the selected calendar view");
                target = target.AddMonths(3);
            }
        }

        static void WaitForCalendar()
        {
            var end = DateTime.UtcNow.AddSeconds(6);
            do { Layout(); if (!(bool)Field("readingCalendar")) return; System.Threading.Thread.Sleep(5); }
            while (DateTime.UtcNow < end);
            throw new TimeoutException("Calendar expansion did not settle");
        }

        static void CheckTimeBoundaries(DateTime deadline)
        {
            var update = typeof(MainWindow).GetMethod("UpdateIndex", Private);
            update.Invoke(window, new object[] { deadline.AddSeconds(-1) });
            Check(!ClockEntryOverdue(), "before exact deadline");
            update.Invoke(window, new object[] { deadline });
            Check(ClockEntryOverdue(), "at exact deadline");
            Check((bool)update.Invoke(window, new object[] { deadline.Date.AddDays(1) }), "midnight invalidates the date-based views");
            window.RefreshView();
        }

        static bool ClockEntryOverdue()
        {
            var row = ((IEnumerable)Field("entries")).Cast<object>().First(entry => {
                var task = (TodoItem)entry.GetType().GetField("Task").GetValue(entry);
                return task != null && task.Id == "long";
            });
            return (bool)row.GetType().GetField("Overdue").GetValue(row);
        }

        static object Field(string name) { return typeof(MainWindow).GetField(name, Private).GetValue(window); }

        static bool Inside(FrameworkElement element, FrameworkElement viewport)
        {
            var rect = element.TransformToAncestor(viewport).TransformBounds(new Rect(element.RenderSize));
            return rect.Width > 3 && rect.Height > 3 && rect.Left >= -2 && rect.Right <= viewport.ActualWidth + 2 &&
                rect.Top >= -2 && rect.Bottom <= viewport.ActualHeight + 2;
        }

        static bool HasText(string text) { return Walk(window).OfType<TextBlock>().Any(t => t.Text == text); }
        static Button ButtonNamed(string name)
        {
            window.UpdateLayout();
            var button = Walk(window).OfType<Button>().FirstOrDefault(b => AutomationProperties.GetName(b) == name);
            Check(button != null, "visible control tree contains " + name);
            return button;
        }
        static void Click(string name) { ButtonNamed(name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent)); Layout(); }

        static IEnumerable<DependencyObject> Walk(DependencyObject root)
        {
            yield return root;
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
                foreach (var child in Walk(VisualTreeHelper.GetChild(root, i))) yield return child;
        }

        static void Layout()
        {
            window.UpdateLayout();
            var frame = new DispatcherFrame();
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate { frame.Continue = false; }));
            Dispatcher.PushFrame(frame); window.UpdateLayout();
        }

        static void Check(bool value, string description)
        {
            if (!value) throw new InvalidOperationException("Workspace test: " + description);
        }
    }
}
