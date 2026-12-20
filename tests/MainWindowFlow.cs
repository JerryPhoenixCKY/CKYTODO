using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net;
using System.Net.Cache;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Dayfold.Tests
{
    internal static class MainWindowFlow
    {
        const BindingFlags Private = BindingFlags.Instance | BindingFlags.NonPublic;
        const string LongTitle = "在月度 QA 评审开始之前完成全部样机与复核清单的归档，确认第二轮变更记录、附件及截止日期均已核对";
        static MainWindow window;

        [STAThread]
        static int Main()
        {
            var ui = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var store = new Store(Path.Combine(Path.GetTempPath(), "CKYTODO-Workspace-" + Guid.NewGuid().ToString("N")));
            try {
                var seed = AppState.Fresh();
                var today = DateTime.Today;
                CheckPersonalization(store, today);
                var deadline = today.AddHours(12);
                seed.Lists.First(l => l.Id == "work").Due = today;
                seed.Lists.First(l => l.Id == "life").Title = "LAB";
                seed.Tasks.Add(new TodoItem { ListId = "life", Title = "TOEFL", Due = today.AddDays(1) });
                seed.Tasks.Add(new TodoItem { Id = "long", ListId = "inbox", Title = LongTitle, Notes = "working-needle", Due = deadline, HasDueTime = true, Priority = 2,
                    Steps = { new TodoStep { Title = "准备文献", Done = true }, new TodoStep { Title = "核对图表 📚" } } });
                for (int i = 0; i < 380; i++) seed.Tasks.Add(new TodoItem { Title = "样例 " + i, ListId = "study", Tags = "#sample" });
                store.Save(seed);
                using (var planner = new Planner(store)) {
                    window = new MainWindow(planner) {
                        Width = 1180, Height = 760, Left = SystemParameters.VirtualScreenLeft - 1800,
                        Top = SystemParameters.VirtualScreenTop - 1200, WindowStartupLocation = WindowStartupLocation.Manual,
                        ShowActivated = false, ShowInTaskbar = false
                    };
                    window.Show(); Layout();
                    CheckTaskFonts("今日待办");
                    Check(planner.UpdateOptions(o => o.Language = "zh-Hant"), "switch directly to Traditional Chinese");
                    Layout();
                    ButtonNamed("新增任務"); ButtonNamed("設定"); ButtonNamed("日曆"); ButtonNamed("學習");
                    Check(HasText("今日進度") && HasText(LongTitle), "translate shell without rewriting titles");
                    CheckTraditionalFont(CheckTitleFits(ButtonNamed("今日待辦"), "今日待辦"));
                    CheckTraditionalFont(Walk(window).OfType<TextBlock>().First(t => t.Text == "今日進度"));
                    CheckTraditionalFont((TextBlock)Field("hint"));
                    CheckTraditionalFont(Element("TodayProgressValues"));
                    Check(((TextBox)Field("search")).FontFamily == window.FontFamily, "search uses the current Traditional font");
                    Click("日曆");
                    ButtonNamed("匯入課表");
                    Click("今日待辦");
                    Check(planner.UpdateOptions(o => o.Language = "en"), "enable English");
                    Layout();
                    ButtonNamed("New Task"); ButtonNamed("Settings"); ButtonNamed("Inbox");
                    Check(HasText("Today’s progress") && HasText(LongTitle), "English UI with an unchanged task title");
                    CheckTaskFonts("Today");
                    window.Width = 790; window.Height = 580; Layout();
                    foreach (var caption in new[] { "Next 7 Days", "Important", "All Tasks", "Completed" })
                        CheckTitleFits(ButtonNamed(caption), caption);
                    window.Width = 1180; window.Height = 760; Layout();
                    CheckFont(Walk(window).OfType<TextBlock>().Where(t => t.Text == "Today").OrderByDescending(t => t.FontSize).First(),
                        'T', "Space Grotesk", "page title");
                    CheckFont(Element("TodayProgressValues"), '0', "Space Mono", "progress count");
                    CheckFont(Walk(window).OfType<TextBlock>().First(t => t.Text.Contains("12:00")), '2', "Space Mono", "deadline");
                    var queryBox = Walk(window).OfType<TextBox>().Single(x => AutomationProperties.GetName(x) == "Search tasks, lists or tags");
                    queryBox.Text = "study"; Layout();
                    CheckFont(queryBox, 's', "Space Mono", "typed search query");
                    Check(HasText("Study") && HasText("样例 0"), "localized list name also finds its tasks");
                    queryBox.Text = "  INBOX   图表   working-needle  "; Layout();
                    Check(HasText(LongTitle) && HasText("Step · 核对图表 📚") && HasText("Steps 1/2"), "localized list, step and note search");
                    Click("Calendar");
                    Check(HasText("Sun") && HasText("Work"), "English calendar and list names");
                    Click("Today");
                    Check(planner.UpdateOptions(o => o.Language = "zh"), "return to Chinese");
                    Layout();
                    Check(HasText("今日进度") && HasText("收集箱"), "restore original language in existing window");
                    CheckTaskFonts("今日待办");
                    var sidebar = Field("listScroll");
                    var preview = Field("aside");
                    CheckDateStamp(today, true);
                    Click("全部任务"); Click("重要任务");
                    Check(ReferenceEquals(preview, Field("aside")) && ReferenceEquals(sidebar, Field("listScroll")), "stable preview and sidebar");
                    Click("日历"); Click("下个月"); Click("回到今天");
                    Check(ReferenceEquals(sidebar, Field("listScroll")), "month navigation reuses sidebar");
                    ButtonNamed(today.ToString("yyyy年M月d日") + " · 2 项截止");
                    Check(HasText(LongTitle) && HasText("工作"), "task and list in day details");

                    var search = Walk(window).OfType<TextBox>().Single(x => AutomationProperties.GetName(x) == "搜索任务、清单或标签");
                    foreach (string query in new[] { "#sample", "unfinished", "working-needle" }) search.Text = query;
                    Layout();
                    Check(ResultsHaveText(LongTitle) && ResultsHaveText("“working-needle”  ·  1 项结果"), "latest queued query and notes search");
                    Check(HasText("备注 · working-needle") && HasText("子步骤 1/2"), "search context and step progress");
                    search.Text = "图表   文献"; Layout();
                    Check(ResultsHaveText(LongTitle) && ResultsHaveText("子步骤 · 核对图表 📚"), "two terms may match different steps");
                    search.Text = "图表 #sample"; Layout();
                    Check(!ResultsHaveText(LongTitle) && ResultsHaveText("没有找到匹配的条目") &&
                        ResultsHaveText("“图表 #sample”  ·  0 项结果"), "all terms must belong to the same task");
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
                    CheckCalendarLayout(planner);
                    CheckTodayProgress(planner);
                    CheckCompletionUndo(planner, store);
                    window.Close();
                }
                Console.WriteLine("PASS  Custom task layout and accent, hidden tag search, weekend tint, workspace indexes, navigation, calendar filters and active deadline stamps, month/week/day grids, overlap and midnight, Today progress counts and illustration, 150% layouts");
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

        static void CheckMonoAndArcade(Planner planner)
        {
            foreach (string theme in new[] { "mono", "arcade" }) {
                Check(planner.UpdateOptions(o => o.Appearance = theme), "switch to " + theme);
                Layout();
                bool mono = theme == "mono";
                string accent = mono ? "#FF171717" : "#FFFFD600";
                string foreground = mono ? "#FFFFFFFF" : "#FF0A0A0A";
                var active = ButtonNamed("今日待办");
                var add = (Button)Field("addTask");
                Check(active.Background.ToString() == accent && add.Background.ToString() == accent &&
                    Walk(active).OfType<TextBlock>().Single(t => t.Text == "今日待办").Foreground.ToString() == foreground &&
                    Walk(add).OfType<TextBlock>().Single(t => t.Text == "新建任务").Foreground.ToString() == foreground,
                    theme + " updates both selected navigation and the new task action");
                Check(((Grid)window.Content).Background.ToString() == (mono ? "#FFFAFAFA" : "#FFFFFBF0") &&
                    ((Border)Field("sideFrame")).Background.ToString() == (mono ? "#FFE7E7E7" : "#FFFFE88C") &&
                    ((TextBox)Field("search")).Foreground.ToString() == (mono ? "#FF111111" : "#FF0A0A0A") &&
                    Walk(Element("TodayProgressCard")).OfType<Border>().Any(b => b.Background != null &&
                        b.Background.ToString() == (mono ? "#FFE2E2E2" : "#FFFFCA28")),
                    theme + " updates the canvas, sidebar, text and progress card");
                var sidebar = Walk(ButtonNamed("工作")).OfType<Border>().Single(b => b.Width == 11 && b.Height == 11);
                var chip = Walk(ButtonNamed("编辑 待办 0")).OfType<Border>().Single(b => b.Width == 8 && b.Height == 8);
                Check(planner.State.Lists.First(l => l.Id == "work").Color == "#A882FF", theme + " preserves the custom list color");
                Check(sidebar.Background.ToString() == "#FFA882FF" && chip.Background.ToString() == "#FFA882FF",
                    theme + " uses the saved list color on both small markers");
                var fills = Walk(Element("TodayProgressArt")).OfType<System.Windows.Shapes.Shape>()
                    .Where(s => s.Fill != null).Select(s => s.Fill.ToString()).Distinct().ToArray();
                Check(fills.Contains(mono ? "#FF52DCAD" : "#FF00CC70") &&
                    ((Border)Element("TodayProgressFill")).Background.ToString() == (mono ? "#FF26BD96" : "#FF14BEA5"),
                    theme + " accents the check and the progress bar");
                if (!mono) Check(fills.Contains("#FF3BD7C3") && fills.Contains("#FFFF6B00"),
                    "Arcade notebook has a teal spine and orange header");
                var today = (Border)Element("DateStamp" + DateTime.Today.ToString("yyyyMMdd"));
                Check(today.Background.ToString() == (mono ? "#FFB9EFDA" : "#FF97EBAD"),
                    theme + " highlights active deadlines");
            }
        }

        static void CheckLiveThemes(Planner planner)
        {
            var backgrounds = new Dictionary<string, HashSet<string>>();
            var marks = new HashSet<ImageSource>();
            foreach (string theme in new[] { "lilac", "orange", "dusk", "blue" }) {
                Check(planner.UpdateOptions(o => o.Appearance = theme), "switch to " + theme);
                Layout();
                var active = ButtonNamed("今日待办");
                var add = (Button)Field("addTask");
                Check(marks.Add(Walk((Border)Field("sideFrame")).OfType<Image>().First().Source),
                    theme + " updates the sidebar mark");
                var layers = new Dictionary<string, Brush> {
                    { "workspace", ((Grid)window.Content).Background },
                    { "left panel", ((Border)Field("sideFrame")).Background },
                    { "unselected sidebar row", ButtonNamed("全部任务").Background },
                    { "right panel", ((Border)Field("aside")).Background },
                    { "search text", ((TextBox)Field("search")).Foreground },
                    { "progress track", ((Border)Element("TodayProgressTrack")).Background },
                    { "toolbar shadow", ((Border)add.Template.FindName("Shadow", add)).Background }
                };
                foreach (var layer in layers) {
                    if (!backgrounds.ContainsKey(layer.Key)) backgrounds[layer.Key] = new HashSet<string>();
                    Check(backgrounds[layer.Key].Add(layer.Value.ToString()), theme + " updates " + layer.Key + " in the open main window");
                }
                var label = Walk(active).OfType<TextBlock>().Single(t => t.Text == "今日待办");
                Check(Contrast(active.Background, label.Foreground) >= 4.5,
                    theme + " has readable selected navigation");
                var task = Walk((DependencyObject)Field("contentScroll")).OfType<TextBlock>().First(t => t.Text == "待办 0");
                var taskSurface = SurfaceBehind(task);
                var search = (TextBox)Field("search");
                Check(Contrast(task.Foreground, taskSurface) >= 4.5 &&
                    Contrast(search.Foreground, SurfaceBehind(search)) >= 4.5, theme + " has readable task and search text");
                string meter = ((Border)Element("TodayProgressFill")).Background.ToString();
                if (theme == "orange")
                    Check(active.Background.ToString() == "#FFFF6900" && layers["left panel"].ToString() == "#FFFFD7B5" &&
                        layers["right panel"].ToString() == "#FFFFF1E3" && meter == "#FF913600",
                        "orange navigation, warm panels and deep amber progress");
                if (theme == "dusk")
                    Check(active.Background.ToString() == "#FF35569B" && layers["workspace"].ToString() == "#FF0D1C3D" &&
                        layers["left panel"].ToString() == "#FF112852" && layers["right panel"].ToString() == "#FF102349" &&
                        taskSurface.ToString() == "#FF152D59" && task.Foreground.ToString() == "#FFF1F3FF" && meter == "#FFEAB7C0",
                        "dusk covers both panels, task cards and workspace with rose progress");
                if (theme != "lilac") {
                    var lilacArt = new[] { "#FF7041CB", "#FF9B71D9", "#FFA77FD6", "#FFE4D7FC" };
                    Check(!Walk(Element("TodayProgressArt")).OfType<System.Windows.Shapes.Shape>()
                        .Any(s => s.Fill != null && lilacArt.Contains(s.Fill.ToString())), theme + " recolors the calendar illustration");
                }
            }
            Check(Walk(Element("TodayProgressCard")).OfType<Border>().Any(b => b.Background != null &&
                b.Background.ToString() == "#FFAEDAFF") && ((Border)Element("TodayProgressFill")).Background.ToString() == "#FF125795",
                "blue progress card and deep blue meter");
        }

        static void CheckPersonalization(Store store, DateTime today)
        {
            var seed = AppState.Fresh();
            seed.Lists.First(l => l.Id == "work").Color = "#A882FF";
            for (int i = 0; i < 12; i++)
                seed.Tasks.Add(new TodoItem { Title = "待办 " + i, Tags = "#keep", ListId = "work", Due = today.AddDays(i) });
            store.Save(seed);
            using (var planner = new Planner(store)) {
                window = new MainWindow(planner) { Width = 1180, Height = 760, Left = -16000, Top = -16000,
                    WindowStartupLocation = WindowStartupLocation.Manual, ShowActivated = false, ShowInTaskbar = false };
                window.Show(); Layout();
                Func<int> previewCount = () => Walk((DependencyObject)Field("aside")).OfType<Button>()
                    .Count(b => AutomationProperties.GetName(b).StartsWith("编辑 待办 "));
                Func<bool> badge = () => Walk(ButtonNamed("今日待办")).OfType<TextBlock>().Any(t => t.Text == "1");
                Func<bool> chip = () => Walk(ButtonNamed("编辑 待办 0")).OfType<TextBlock>().Any(t => t.Text == "工作");
                Check(previewCount() == 5 && badge() && chip() && HasText("#keep"), "default row details");
                CheckMonoAndArcade(planner);
                CheckLiveThemes(planner);
                Check(planner.UpdateOptions(o => {
                    o.UpcomingRows = 10; o.HighlightWeekends = true;
                    o.ShowTaskTags = o.ShowTaskList = o.SidebarCounts = false;
                }), "customize task page");
                Layout();
                Check(previewCount() == 10 && !badge() && !chip() && !HasText("#keep"), "customized row details and preview size");
                Check(ButtonNamed("今日待办").Background.ToString() == "#FF69B5FF" &&
                    ((Button)Field("addTask")).Background.ToString() == "#FF69B5FF" &&
                    Walk(ButtonNamed("工作")).OfType<Border>().Any(b => b.Background != null && b.Background.ToString() == "#FFA882FF") &&
                    planner.State.Lists.First(l => l.Id == "work").Color == "#A882FF", "accent preserves list colors");
                Check(planner.UpdateOptions(o => o.ShowTodayProgress = o.ShowTaskAside = false), "focus mode");
                Layout();
                Check(Field("aside") == null && ((Grid)Field("page")).ColumnDefinitions.Count == 1 &&
                    !HasText("今日进度") && HasText("待办 0"), "hidden panes release space");
                var search = Walk(window).OfType<TextBox>().First(b => AutomationProperties.GetName(b) == "搜索任务、清单或标签");
                search.Text = "keep";
                var pending = Field("searchRefresh");
                search.Text = "#keep";
                Check(pending != null && ReferenceEquals(pending, Field("searchRefresh")), "even small lists batch search edits before rendering");
                Layout();
                Check(HasText("待办 7") && !HasText("#keep"), "hidden tags remain searchable");
                Click("日历");
                Check(((Grid)Field("page")).ColumnDefinitions.Count == 2 &&
                    Walk(Element("MonthGrid")).OfType<Border>().Count(b => b.Background != null && b.Background.ToString() == "#FFEAF5FF") >= 7,
                    "month agenda remains visible, both weekend days tinted");
                Click("今日待办");
                Check(planner.UpdateOptions(o => o.ResetPersonalization()), "reset task layout");
                Layout();
                Check(previewCount() == 5 && badge() && chip() && HasText("#keep") && HasText("今日进度"), "default layout restored");
                window.Close();
            }
        }

        static void CheckSchedules(Planner planner, string directory, DateTime today)
        {
            var transfer = typeof(MainWindow).Assembly.GetType("Dayfold.ScheduleTransfer");
            const BindingFlags utility = BindingFlags.Static | BindingFlags.NonPublic;
            var address = transfer.GetMethod("Address", utility);
            var feed = (Uri)address.Invoke(null, new object[] { "webcal://calendar.example.test/class.ics?term=1#week" });
            Check(feed.AbsoluteUri == "https://calendar.example.test/class.ics?term=1", "webcal normalization preserves query and drops fragment");
            var redirect = transfer.GetMethod("RedirectAddress", utility);
            var target = (Uri)redirect.Invoke(null, new object[] { feed, "https://cdn.example.test/class.ics" });
            var relative = (Uri)redirect.Invoke(null, new object[] { target, "next.ics" });
            Check(relative.AbsoluteUri == "https://cdn.example.test/next.ics", "HTTPS CDN and relative redirect");
            var request = (HttpWebRequest)transfer.GetMethod("SubscriptionRequest", utility).Invoke(null, new object[] {target});
            Check(request.CachePolicy.Level == RequestCacheLevel.NoCacheNoStore && request.Headers[HttpRequestHeader.CacheControl].Contains("no-store") &&
                !request.AllowAutoRedirect && !request.UseDefaultCredentials && request.CookieContainer == null &&
                String.IsNullOrEmpty(request.Referer) && request.Headers[HttpRequestHeader.Authorization] == null, "anonymous private subscription request");
            try {
                redirect.Invoke(null, new object[] { feed, "http://cdn.example.test/class.ics" });
                throw new InvalidOperationException("Expected HTTPS downgrade to be rejected");
            } catch (TargetInvocationException e) { Check(e.InnerException is InvalidDataException, "invalid scheme status"); }
            foreach (string invalid in new[] { "http://calendar.example.test/class.ics", "https://name:password@calendar.example.test/class.ics",
                "https://calendar.example.test/" + new String('a', 8192) }) {
                try {
                    address.Invoke(null, new object[] { invalid });
                    throw new InvalidOperationException("Expected invalid subscription address to be rejected");
                } catch (TargetInvocationException e) { Check(e.InnerException is InvalidDataException, "invalid subscription address"); }
            }
            string fixture = Path.Combine(directory, "课表.zip");
            string title = "信号与系统 · 课程实验";
            string raw = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//CKYTODO//Calendar Test//EN\r\nBEGIN:VEVENT\r\nUID:cke1\r\n" +
                "DTSTAMP:20260101T000000Z\r\nDTSTART:" + today.ToString("yyyyMMdd") + "T090000\r\nDTEND:" + today.ToString("yyyyMMdd") +
                "T101500\r\nRRULE:FREQ=DAILY;COUNT=2\r\nSUMMARY:" + title + "\r\nLOCATION:教学楼 301\r\nDESCRIPTION:带上实验记录\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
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
            CheckTimelineClock(today);
            Click("查看" + today.ToString("M月d日") + "的日程"); WaitForCalendar();
            CheckTimelineClock(today);
            Check(planner.State.Options.CalendarView == "day" && HasText("09:00 – 10:15  ·  日程"), "weekly drill-down to timed agenda");
            bool detailsChecked = false;
            window.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate {
                var dialog = window.OwnedWindows.Cast<Window>().Single(w => w.IsVisible);
                try {
                    dialog.UpdateLayout();
                    var lines = Walk(dialog).OfType<TextBlock>().Select(t => t.Text).ToList();
                    detailsChecked = lines.Contains(title) && lines.Contains("教学楼 301") && lines.Contains("带上实验记录") &&
                        lines.Any(t => t.Contains("09:00 – 10:15")) && !lines.Any(t => t.Contains(persisted.Name) || t.StartsWith("来源"));
                } finally { dialog.Close(); }
            }));
            Click("查看日程 " + title);
            Check(detailsChecked, "event details show the event fields without the source name");
            Click("下一天"); WaitForCalendar();
            Check(HasText(title) && !HasText(LongTitle), "recurring course follows day navigation");
            Check(Field("timelineClock") == null, "other days have no live time marker");
            Click("下一天"); WaitForCalendar();
            Check(!HasText(title), "recurrence count respected");
            CheckDateJump(planner);
            Click("回到今天"); Click("月视图"); WaitForCalendar();
        }

        static void CheckTimelineClock(DateTime today)
        {
            var now = typeof(MainWindow).GetMethod("UpdateClock", Private);
            var scroll = (ScrollViewer)Field("contentScroll");
            scroll.ScrollToBottom(); Layout();
            double bottom = scroll.VerticalOffset;
            var hours = (Grid)Element("TimelineHours");
            now.Invoke(window, new object[] { today.AddHours(9).AddMinutes(18) }); Layout();
            var tag = Element("TimelineClock");
            var line = Element("TimelineNowLine");
            var nine = Element("TimelineHour09");
            Check(!tag.IsHitTestVisible && !line.IsHitTestVisible && HasText("09:18") && nine.Opacity == 0,
                "clock label hides overlapping hour and marker passes pointer input to the slot");
            var before = Bounds(line,hours);
            var stamp = Bounds(Element("DateStamp" + today.ToString("yyyyMMdd")),hours);
            Check(stamp.Left >= before.Left - 2 && stamp.Right <= before.Right + 2, "line spans only today's column");
            now.Invoke(window, new object[] { today.AddHours(9).AddMinutes(48) }); Layout();
            var after = Bounds(line,hours);
            Check(HasText("09:48") && nine.Opacity == 1 && Math.Abs(after.Y - before.Y - hours.ActualHeight / hours.RowDefinitions.Count / 2) < 2,
                "time moves half an hour and reveals the hour label again");
            Check(ReferenceEquals(scroll, Field("contentScroll")) && scroll.VerticalOffset == bottom,
                "clock ticks preserve manual scrolling and the existing timetable");
            Click("回到今天"); WaitForCalendar();
            var current = Element("TimelineNowLine");
            Check(Inside(Element("TimelineClock"), (ScrollViewer)Field("contentScroll")) &&
                Bounds(current, Element("CalendarTable")).Left >= -1 && Bounds(current, Element("CalendarTable")).Right <= Element("CalendarTable").ActualWidth + 1,
                "today brings the current time and the correct day column into view");

            if (hours.ColumnDefinitions.Count > 2) return;
            var build = typeof(MainWindow).GetMethod("TimeTable", Private);
            foreach (var instant in new[] { today, today.AddMinutes(1439) }) {
                var board = (FrameworkElement)build.Invoke(window, new object[] { today, today.AddDays(1), false, instant });
                board.Measure(new Size(600, 500)); board.Arrange(new Rect(0, 0, 600, 500)); board.UpdateLayout();
                var elements = Walk(board).OfType<FrameworkElement>().ToArray();
                var axis = elements.Single(e => AutomationProperties.GetAutomationId(e) == "TimelineHours");
                var label = elements.Single(e => AutomationProperties.GetAutomationId(e) == "TimelineClock");
                var bar = elements.Single(e => AutomationProperties.GetAutomationId(e) == "TimelineNowLine");
                double edge = instant == today ? Bounds(bar,axis).Top : axis.ActualHeight - Bounds(bar,axis).Bottom;
                Check(Inside(label,axis) && Math.Abs(edge) < 2 && AutomationProperties.GetName(label).Contains(instant.ToString("HH:mm")),
                    "timetable expands to include midnight and late-night clock labels");
            }
            window.RefreshView(); WaitForCalendar();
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
            var select = typeof(MainWindow).GetMethod("SelectDate", Private);
            foreach (int year in new[] { 2027, 2028 }) {
                select.Invoke(window, new object[] { new DateTime(year - 1, 12, 31) });
                WaitForCalendar();
                Click("下个月"); Click("下个月"); WaitForCalendar();
                DateTime february = new DateTime(year, 2, DateTime.DaysInMonth(year, 2));
                Check((DateTime)Field("selected") == february, "month navigation stops at February's last date");
                Click("下个月"); WaitForCalendar();
                Check((DateTime)Field("selected") == new DateTime(year, 3, 31), "restore day 31 after February");
                Click("上个月"); Click("上个月"); WaitForCalendar();
                Check((DateTime)Field("selected") == new DateTime(year, 1, 31), "month navigation is reversible");
                Click("下个月"); WaitForCalendar();
                select.Invoke(window, new object[] { february }); WaitForCalendar();
                Click("下个月"); WaitForCalendar();
                Check((DateTime)Field("selected") == february.AddMonths(1), "choosing the clamped date resets the preferred day");
            }
        }

        static void CheckDateStamp(DateTime day, bool active)
        {
            var stamp = (Border)Element("DateStamp" + day.ToString("yyyyMMdd"));
            var color = ((SolidColorBrush)stamp.Background).Color;
            Check((color == Color.FromRgb(183, 232, 117)) == active &&
                AutomationProperties.GetItemStatus(stamp).Contains("有待办截止") == active, "active deadline marker for " + day);
            if (day == DateTime.Today) Check(stamp.BorderThickness.Bottom > stamp.BorderThickness.Top &&
                AutomationProperties.GetItemStatus(stamp).Contains("今天"), "today remains marked on task days");
        }

        static void CheckCalendarLayout(Planner planner)
        {
            DateTime monday = new DateTime(2027, 2, 22);
            var state = AppState.Fresh();
            state.Tasks.Add(new TodoItem { ListId = "study", Title = "归档的前期草图", Due = monday, Done = true });
            state.Tasks.Add(new TodoItem { ListId = "study", Title = "分组登记", Due = monday });
            state.Tasks.Add(new TodoItem { ListId = "study", Title = "提交草图", Due = monday.AddHours(14), HasDueTime = true });
            state.Tasks.Add(new TodoItem { ListId = "study", Title = "已归档", Due = monday.AddDays(2), Done = true });
            state.Lists.Single(l => l.Id == "study").Due = monday.AddDays(3);
            var list = state.Lists.Single(l => l.Id == "work"); list.Due = monday.AddHours(18); list.HasDueTime = true;
            string meetings = "BEGIN:VCALENDAR\r\nVERSION:2.0\r\n" +
                TestEvent("晨间研讨", "DTSTART:20270222T090000", "DTEND:20270222T110000") +
                TestEvent("小组答疑", "DTSTART:20270222T100000", "DTEND:20270222T113000") +
                TestEvent("报名日", "DTSTART;VALUE=DATE:20270222", "DTEND;VALUE=DATE:20270223") +
                TestEvent("夜间观测", "DTSTART:20270222T230000", "DTEND:20270223T013000") +
                "END:VCALENDAR\r\n";
            state.ScheduleSources.Add(new ScheduleSource { Id = "example", Name = "测试课表", Url = "", Content = meetings, UpdatedUtc = "2026-12-01T00:00:00Z" });
            typeof(Planner).GetMethod("Restore", Private).Invoke(planner, new object[] { state });
            typeof(MainWindow).GetMethod("SelectDate", Private).Invoke(window, new object[] { monday });
            foreach (var view in new[] { "月", "周", "日" })
            {
                window.Width = 1110; window.Height = 680; Layout(); Click(view + "视图"); WaitForCalendar();
                var first = Element("CalendarTable").RenderSize;
                window.Width = 1390; window.Height = 880; Layout(); WaitForCalendar();
                var table = Element("CalendarTable"); var page = (Grid)Field("page");
                CheckDateStamp(monday, true);
                if (view != "日") {
                    CheckDateStamp(monday.AddDays(1), false); // overnight schedule only
                    CheckDateStamp(monday.AddDays(2), false); // completed task only
                    CheckDateStamp(monday.AddDays(3), true);  // list deadline only
                    if (view == "月") {
                        Click("今日待办");
                        CheckDateStamp(monday, true);
                        string mondayLabel = monday.ToString("yyyy年M月d日") + " · 4 项截止";
                        string thursdayLabel = monday.AddDays(3).ToString("yyyy年M月d日") + " · 1 项截止";
                        Check(AutomationProperties.GetItemStatus(ButtonNamed(mondayLabel)).Contains("已选择"), "sidebar calendar retains its selected active day");
                        Click(thursdayLabel); Click("今日待办");
                        Check(!AutomationProperties.GetItemStatus(ButtonNamed(mondayLabel)).Contains("已选择") &&
                            AutomationProperties.GetItemStatus(ButtonNamed(thursdayLabel)).Contains("已选择"), "changing day in the same month refreshes sidebar selection");
                        Click(mondayLabel); WaitForCalendar();
                    }
                    planner.UpdateOptions(o => o.CalendarListDeadlines = false); WaitForCalendar();
                    CheckDateStamp(monday.AddDays(3), false);
                    planner.UpdateOptions(o => o.CalendarListDeadlines = true); WaitForCalendar();
                    table = Element("CalendarTable");
                }
                Check(table.ActualHeight > first.Height + 160 && table.ActualWidth > first.Width + 240,
                    view + " table expands horizontally and vertically with the window");
                var region = Bounds(table, page);
                double rightGutter = page.ColumnDefinitions[0].ActualWidth - region.Right;
                Check(region.Left >= 0 && region.Left <= 36 && rightGutter >= -2 && rightGutter <= 36 &&
                    page.ActualHeight - region.Bottom <= 36 && region.Bottom <= page.ActualHeight + 2, view + " table fills its central area");
                if (view == "月") {
                    var grid = (Grid)Element("MonthGrid");
                    Check(grid.ColumnDefinitions.Count == 7 && grid.RowDefinitions.Count == 5, "four-week February grid");
                    var last = ButtonNamed("2027年2月28日 · 无截止事项");
                    Check(Math.Abs(Bounds(last, table).Bottom - table.ActualHeight) <= 12, "last date row fills the month frame");
                    for (int i = 0; i < 3; i++) Click("下个月");
                    WaitForCalendar();
                    grid = (Grid)Element("MonthGrid"); table = Element("CalendarTable");
                    Check(grid.RowDefinitions.Count == 7 &&
                        Math.Abs(Bounds(ButtonNamed("2027年6月6日 · 无截止事项"), table).Bottom - table.ActualHeight) <= 12,
                        "six-week May fills the same viewport");
                    for (int i = 0; i < 3; i++) Click("上个月");
                    WaitForCalendar();
                    continue;
                }
                var headers = Element("TimelineDates");
                if (view == "周") {
                    var dayButtons = Walk(headers).OfType<Button>().Where(b => AutomationProperties.GetName(b).StartsWith("查看")).ToArray();
                    Check(dayButtons.Length == 7 && dayButtons.Select(b => Bounds(b, headers).Left).Distinct().Count() == 7,
                        "seven separate date columns in the weekly timetable");
                }
                var allDay = Element("TimelineAllDay");
                Check(Walk(allDay).Contains(ButtonNamed("编辑 分组登记")) && Walk(allDay).Contains(ButtonNamed("查看日程 报名日")),
                    view + " date-only task and all-day course are in the all-day row");
                var hours = Element("TimelineHours");
                var seminar = Bounds(ButtonNamed("查看日程 晨间研讨"), hours);
                var office = Bounds(ButtonNamed("查看日程 小组答疑"), hours);
                var task = Bounds(ButtonNamed("编辑 提交草图"), hours);
                var deadline = Bounds(ButtonNamed("编辑 工作"), hours);
                CheckTitleFits(ButtonNamed("查看日程 晨间研讨"), "晨间研讨");
                CheckTitleFits(ButtonNamed("编辑 提交草图"), "提交草图");
                Check(!seminar.IntersectsWith(office) && seminar.Top < office.Top && office.Top < seminar.Bottom,
                    view + " simultaneous courses occupy side-by-side lanes");
                Check(seminar.Height > office.Height && office.Bottom <= task.Top && task.Top < deadline.Top,
                    view + " duration, task and list deadline positions follow the clock");
                Check(Walk(hours).OfType<Button>().Count(b => AutomationProperties.GetName(b) == "查看日程 夜间观测") == (view == "周" ? 2 : 1),
                    view + " overnight event is clipped per calendar day");
                if (view == "周") {
                    planner.UpdateOptions(o => o.SundayFirst = true); WaitForCalendar();
                    var firstHeader = Walk(Element("TimelineDates")).OfType<Button>().OrderBy(b => Bounds(b, Element("TimelineDates")).Left).First();
                    Check(AutomationProperties.GetName(firstHeader) == "查看2月21日的日程", "Sunday-first preference changes weekly columns");
                    planner.UpdateOptions(o => o.SundayFirst = false); WaitForCalendar();
                }
            }
            window.Width = 680; window.Height = 510; planner.UpdateOptions(o => o.FontScalePercent = 150); Layout();
            foreach (var view in new[] { "月", "周", "日" }) {
                Click(view + "视图"); WaitForCalendar();
                var board = Element("CalendarTable");
                Check(board.ActualWidth > 140 && board.ActualHeight > 50 &&
                    ButtonNamed("跳转到日期").IsEnabled && ButtonNamed("导入课表").IsEnabled,
                    view + " grid and navigation remain available in the minimum window at 150 percent");
                if (view == "月") {
                    for (int i = 0; i < 3; i++) Click("下个月");
                    WaitForCalendar();
                    var last = ButtonNamed("2027年6月6日 · 无截止事项");
                    last.BringIntoView(); Layout();
                    Check(Inside(last, (FrameworkElement)Field("contentScroll")), "last week reachable at 150 percent");
                    Click(AutomationProperties.GetName(last)); WaitForCalendar();
                    Check((DateTime)Field("selected") == new DateTime(2027,6,6), "last week can be selected in the compact month");
                    typeof(MainWindow).GetMethod("SelectDate", Private).Invoke(window, new object[] { monday });
                    WaitForCalendar();
                } else {
                    var scroller = (ScrollViewer)Field("contentScroll");
                    Check(scroller.ViewportHeight >= 44, view + " provides at least an hour of scrolling space at 150 percent");
                    var task = ButtonNamed("编辑 提交草图");
                    task.BringIntoView(); Layout();
                    Check(Inside(task, scroller), view + " scrolled task is fully reachable at 150 percent");
                    if (view == "周") {
                        var select = typeof(MainWindow).GetMethod("SelectDate", Private);
                        select.Invoke(window, new object[] { monday.AddDays(6) }); WaitForCalendar();
                        var horizontal = (ScrollViewer)Field("timelineHorizontal");
                        Check(horizontal.ScrollableWidth > 0 && Inside(ButtonNamed("查看2月28日的日程"), horizontal),
                            "selecting Sunday reveals its column in a narrow week");
                        foreach (var axis in new[] { Walk(Element("TimelineDates")).OfType<TextBlock>().Single(t => t.Text == "时间"),
                            Walk(Element("TimelineAllDay")).OfType<TextBlock>().Single(t => t.Text == "全天"),
                            Element("TimelineHour09") })
                            Check(Math.Abs(Bounds(axis, horizontal).Left + axis.ActualWidth/2 - 25) < 2,
                                "the hour scale stays pinned while viewing the last weekday");
                        horizontal.ScrollToLeftEnd(); Layout(); window.RefreshView(); WaitForCalendar();
                        Check(((ScrollViewer)Field("timelineHorizontal")).HorizontalOffset == 0,
                            "a background refresh respects manual horizontal scrolling");
                        Click("下一周"); WaitForCalendar();
                        Check(Inside(ButtonNamed("查看3月7日的日程"), (ScrollViewer)Field("timelineHorizontal")),
                            "week navigation follows the selected weekday");
                        Click("回到今天"); WaitForCalendar();
                        horizontal = (ScrollViewer)Field("timelineHorizontal");
                        horizontal.ScrollToRightEnd(); Layout();
                        Check(Math.Abs(Bounds(Element("TimelineClock"),horizontal).Left - 2) < 2, "the current time stays on the pinned scale");
                        select.Invoke(window, new object[] { monday }); WaitForCalendar();
                    }
                }
            }
        }

        static string TestEvent(string title, string start, string end)
        {
            return "BEGIN:VEVENT\r\nUID:" + title + "@example.invalid\r\n" + start + "\r\n" + end +
                "\r\nSUMMARY:" + title + "\r\nEND:VEVENT\r\n";
        }

        // Read the face WPF actually painted. A FontFamily declaration alone
        // cannot detect a missing embedded resource or a broken fallback chain.
        static IEnumerable<GlyphRun> Glyphs(Drawing drawing)
        {
            var run = drawing as GlyphRunDrawing;
            if (run != null) yield return run.GlyphRun;
            var group = drawing as DrawingGroup;
            if (group != null)
                foreach (Drawing child in group.Children)
                    foreach (var nested in Glyphs(child)) yield return nested;
        }

        static void CheckTraditionalFont(DependencyObject element)
        {
            var runs = Walk(element).OfType<Visual>().SelectMany(v => Glyphs(VisualTreeHelper.GetDrawing(v))).ToList();
            Check(runs.Count > 0 && runs.All(r => r.GlyphIndices.All(index => index != 0)),
                "Traditional text renders without missing glyphs");
            if (Fonts.SystemFontFamilies.Any(f => f.Source == "Microsoft JhengHei UI"))
                Check(runs.All(r => r.GlyphTypeface.FamilyNames.Values.Any(n => n.StartsWith("Microsoft JhengHei", StringComparison.Ordinal))),
                    "Traditional text uses one system family, got " + string.Join(", ", runs.Select(r => r.GlyphTypeface.FamilyNames.Values.First())));
        }

        static void CheckFont(Visual element, char sample, string expected, string context)
        {
            var faces = Walk(element).OfType<Visual>()
                .SelectMany(v => Glyphs(VisualTreeHelper.GetDrawing(v)))
                .Where(run => {
                    ushort glyph;
                    return run.GlyphTypeface.CharacterToGlyphMap.TryGetValue(sample, out glyph)
                        && glyph != 0 && run.GlyphIndices.Contains(glyph);
                }).Select(run => run.GlyphTypeface).ToList();
            Check(faces.Count > 0, context + " renders " + sample);
            if (expected == null) return;
            Check(faces.All(f => f.FontUri.Scheme == "pack" &&
                f.FamilyNames.Values.Any(name => name.StartsWith(expected, StringComparison.OrdinalIgnoreCase))),
                context + " expected bundled " + expected + ", got " +
                string.Join(", ", faces.Select(f => f.FamilyNames.Values.First() + " [" + f.FontUri.Scheme + "]")));
            int minimum = expected == "Space Mono" ? 700 : 500;
            Check(faces.All(f => f.Weight.ToOpenTypeWeight() >= minimum),
                context + " expected weight >= " + minimum + ", got " + string.Join(", ", faces.Select(f => f.Weight)));
        }

        static double Luminance(Brush brush)
        {
            var c = ((SolidColorBrush)brush).Color;
            return .2126 * c.ScR + .7152 * c.ScG + .0722 * c.ScB;
        }

        static double Contrast(Brush first, Brush second)
        {
            double a = Luminance(first), b = Luminance(second);
            return (Math.Max(a, b) + .05) / (Math.Min(a, b) + .05);
        }

        static SolidColorBrush SurfaceBehind(DependencyObject child)
        {
            for (var item = child; item != null; item = VisualTreeHelper.GetParent(item)) {
                Brush brush = item is Control ? ((Control)item).Background :
                    item is Panel ? ((Panel)item).Background : item is Border ? ((Border)item).Background : null;
                var solid = brush as SolidColorBrush;
                if (solid != null && solid.Color.A == 255 && solid.Opacity == 1) return solid;
            }
            throw new InvalidOperationException("No opaque surface behind " + child);
        }

        static void CheckTaskFonts(string selected)
        {
            Check(((Border)Field("sideFrame")).Background.ToString() == "#FFEEE0FF" &&
                ButtonNamed("LAB").Background.ToString() == "#FFF4EBFF", "light lilac sidebar and list rows");
            var add = (Button)Field("addTask");
            Check(add.Background.ToString() == "#FFA882FF" &&
                Walk(add).OfType<TextBlock>().Any(t => t.Foreground.ToString() == "#FF281735"),
                "new task uses ink on brand purple");
            Check(ButtonNamed(selected).Background.ToString() == "#FFA882FF", "selected navigation uses brand purple");
            foreach (var name in new[] { selected, "LAB" }) {
                var button = ButtonNamed(name);
                var label = CheckTitleFits(button, name);
                if (name == "LAB") CheckFont(label, 'L', "Space Grotesk", "custom list name");
                Check(Contrast(label.Foreground, button.Background) >= 4.5, "sidebar text contrast for " + name);
            }
            var upcoming = Walk((DependencyObject)Field("aside")).OfType<TextBlock>().Single(t => t.Text == "TOEFL");
            CheckFont(upcoming, 'T', "Space Grotesk", "upcoming task");
            var task = Walk(window).OfType<TextBlock>().First(t => t.Text == LongTitle && t.TextWrapping == TextWrapping.Wrap);
            CheckFont(task, 'Q', "Space Grotesk", "mixed-language task");
            CheckFont(task, '月', null, "Chinese fallback in the same task");
        }

        static void CheckTodayProgress(Planner planner)
        {
            var state = AppState.Fresh();
            var today = DateTime.Today;
            state.Tasks.Add(new TodoItem { Id = "later", Title = "明天的任务", Due = today.AddDays(1) });
            state.Lists.Single(l => l.Id == "study").Due = today;
            var restore = typeof(Planner).GetMethod("Restore", Private);
            restore.Invoke(planner, new object[] { state });
            window.Width = 1180; window.Height = 760; Layout(); Click("今日待办");
            CheckProgress(0, 0);

            state = state.Copy();
            for (int i = 0; i < 3; i++)
                state.Tasks.Add(new TodoItem { Id = "progress-" + i, Title = "今日事项 " + i, Due = today });
            restore.Invoke(planner, new object[] { state });
            planner.ToggleTask("progress-0"); Layout();
            CheckProgress(1, 3);
            window.Width = 680; window.Height = 510;
            planner.UpdateOptions(o => o.FontScalePercent = 150); Layout();
            CheckProgress(1, 3);
            planner.ToggleTask("progress-1"); planner.ToggleTask("progress-2"); Layout();
            CheckProgress(3, 3);

            state = state.Copy();
            for (int i = 3; i < 8; i++)
                state.Tasks.Add(new TodoItem { Id = "progress-" + i, Title = "今日事项 " + i, Due = today });
            restore.Invoke(planner, new object[] { state });
            planner.ToggleTask("progress-0"); Layout();
            CheckProgress(1, 8);
        }

        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool GetKeyboardState(byte[] keys);
        [System.Runtime.InteropServices.DllImport("user32.dll")] static extern bool SetKeyboardState(byte[] keys);

        static bool UndoKey(UIElement target)
        {
            // Thread-local keyboard state, only routed to the isolated test window.
            var prior = new byte[256];
            Check(GetKeyboardState(prior), "read keyboard state");
            try {
                var keys = new byte[256];
                keys[0x11] = keys[0xa2] = 128;
                Check(SetKeyboardState(keys), "hold control");
                var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(window),
                    Environment.TickCount, Key.Z) { RoutedEvent = Keyboard.PreviewKeyDownEvent };
                target.RaiseEvent(key);
                return key.Handled;
            } finally { SetKeyboardState(prior); }
        }

        static void CheckCompletionUndo(Planner planner, Store store)
        {
            var state = AppState.Fresh();
            state.Options.FontScalePercent = 150;
            state.Options.WidgetOrder = new[] { "task:lecture", "task:report" };
            state.Tasks.Add(new TodoItem { Id = "lecture", Title = "复习课堂笔记", ListId = "study", Due = DateTime.Today, Repeat = "daily",
                Steps = { new TodoStep { Title = "核对实验数据", Done = true }, new TodoStep { Title = "整理课堂笔记" } } });
            state.Tasks.Add(new TodoItem { Id = "report", Title = "交报告", ListId = "study", Due = DateTime.Today });
            typeof(Planner).GetMethod("Restore", Private).Invoke(planner, new object[] { state });
            window.Width = 680; window.Height = 510; Layout();
            var undo = (Button)Field("undoButton");
            var search = (TextBox)Field("search");
            var add = (Button)Field("addTask");
            Click("完成 复习课堂笔记");
            Check(planner.State.Tasks.Count == 3 && planner.State.Options.WidgetOrder.Length == 1, "repeat and widget order updated");
            Check(undo.IsVisible && search.ActualWidth > 35 && Inside(undo, (FrameworkElement)window.Content) &&
                Bounds(search, window).Right < Bounds(undo, window).Left && Bounds(undo, window).Right < Bounds(add, window).Left,
                "narrow toolbar keeps search, undo and new task separate");
            window.Width = 1180; window.Height = 760; Layout();
            CheckTitleFits(undo, "撤销");
            Click("撤销");
            var restored = store.Load();
            var task = restored.Tasks.Single(t => t.Id == "lecture");
            Check(!undo.IsVisible && !task.Done && task.Completed == null && task.Steps[0].Done && restored.Tasks.Count == 2 &&
                restored.Options.WidgetOrder.SequenceEqual(new[] { "task:lecture", "task:report" }),
                "undo restores task, steps and widget order without leaving a repeat");
            Click("完成 交报告");
            var stamp = planner.State.Tasks.Single(t => t.Id == "report").Completed;
            Click("重新打开 交报告");
            UndoKey(search);
            Check(undo.IsVisible && !planner.State.Tasks.Single(t => t.Id == "report").Done, "typing undo does not change a task");
            Check(UndoKey(window), "Ctrl+Z reverses the last row toggle");
            Layout();
            Check(stamp.HasValue && store.Load().Tasks.Single(t => t.Id == "report").Completed == stamp, "undo reopen preserves the completion time");
            Click("完成 复习课堂笔记");
            var stale = (Func<bool>)Field("undoToggle");
            planner.ToggleImportant("report"); Layout();
            Check(!undo.IsVisible && !stale() && store.Load().Tasks.Single(t => t.Id == "report").Priority == 1,
                "stale undo cannot overwrite another write");
            Click("重新打开 交报告"); Click("全部任务");
            Check(!undo.IsVisible && !((DispatcherTimer)Field("undoTimer")).IsEnabled, "navigation dismisses undo");
            Click("完成 交报告");
            var timer = (DispatcherTimer)Field("undoTimer");
            Check(timer.IsEnabled && timer.Interval == TimeSpan.FromSeconds(8), "undo has an eight second lifetime");
            timer.Interval = TimeSpan.FromMilliseconds(1);
            System.Threading.Thread.Sleep(20);
            Layout();
            Check(!undo.IsVisible && !timer.IsEnabled && planner.State.Tasks.Single(t => t.Id == "report").Done,
                "undo expiry does not revert the saved change");
            Console.WriteLine("PASS  Multi-field search, step context, narrow undo, recurrence rollback and stale-action protection");
        }

        static void CheckProgress(int done, int total)
        {
            var card = Element("TodayProgressCard");
            var values = Element("TodayProgressValues");
            var art = Element("TodayProgressArt");
            var track = (Border)Element("TodayProgressTrack");
            var fill = Element("TodayProgressFill");
            Check(Walk(card).OfType<Border>().Any(b => b.Background != null && b.Background.ToString() == "#FFD4ADFF") &&
                ((Border)fill).Background.ToString() == "#FF7333B8", "lilac progress card and deep purple meter");
            var ratio = total == 0 ? 0.0 : (double)done / total;
            string pct = Math.Round(ratio * 100, MidpointRounding.AwayFromZero) + "%";
            var percent = Walk(card).OfType<TextBlock>().Single(t => t.Text == pct);
            string count = string.Concat(Walk(values).OfType<TextBlock>().Select(t => t.Text));
            Check(count == done + "/" + total + "项完成", "Today's completed and total counts");
            Check(Math.Abs(fill.ActualWidth - ((FrameworkElement)track.Child).ActualWidth * ratio) < 1.5,
                "Today's progress fill matches its percentage");
            var artBounds = Bounds(art, card);
            Check(art.IsVisible && artBounds.Width > 65 && Inside(art, card), "Today's illustration fits inside the card");
            Check(new FrameworkElement[]{values, track, percent}.All(el =>
                Inside(el, card) && !Bounds(el, card).IntersectsWith(artBounds)),
                "Today's numbers, progress and percentage stay clear of the illustration");
        }
        static FrameworkElement Element(string id)
        {
            var element = Walk(window).OfType<FrameworkElement>().SingleOrDefault(e => AutomationProperties.GetAutomationId(e) == id);
            Check(element != null, "window contains " + id); return element;
        }
        static Rect Bounds(FrameworkElement element, FrameworkElement relativeTo)
        {
            return element.TransformToVisual(relativeTo).TransformBounds(new Rect(element.RenderSize));
        }

        static TextBlock CheckTitleFits(Button button, string title)
        {
            var label = Walk(button).OfType<TextBlock>().Single(t => t.Text == title);
            var natural = new TextBlock { Text = title, FontFamily = label.FontFamily, FontWeight = label.FontWeight, FontSize = label.FontSize };
            natural.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            Check(label.ActualWidth + 2 >= natural.DesiredSize.Width && label.ActualHeight + 2 >= natural.DesiredSize.Height,
                "button has room to render its short title: " + title);
            return label;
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
        // Before noon the same fixture also appears in the independent Upcoming sidebar.
        static bool ResultsHaveText(string text) { return Walk((DependencyObject)Field("contentScroll")).OfType<TextBlock>().Any(t => t.Text == text); }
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
