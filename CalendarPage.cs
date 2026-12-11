using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;

namespace Dayfold
{
    public sealed partial class MainWindow
    {
        sealed class CalendarItem
        {
            public Entry Deadline;
            public ScheduleEvent Event;
            public ScheduleSource Source;
            public string Title { get { return Event == null ? Deadline.Title : Event.Title; } }
            public DateTime Start { get { return Event == null ? Deadline.Due.Value : Event.Start; } }
            public bool AllDay { get { return Event == null ? !Deadline.Timed : Event.AllDay; } }
            public bool Done { get { return Deadline != null && Deadline.Done; } }
            public string Color { get { return Event == null ? Deadline.Color : Violet; } }
            public string Kind { get { return Event != null ? Source.Name : Deadline.Task == null ? "清单截止" : "任务截止"; } }
        }

        ScheduleSource[] shownSources;
        DateTime shownFrom, shownTo;
        Dictionary<DateTime, List<CalendarItem>> imported = new Dictionary<DateTime, List<CalendarItem>>();
        CancellationTokenSource expanding;
        readonly CancellationTokenSource scheduleLifetime = new CancellationTokenSource();
        bool readingCalendar, refreshRunning;
        string calendarWarning;
        readonly Dictionary<string, DateTimeOffset> refreshAttempts = new Dictionary<string, DateTimeOffset>();
        readonly HashSet<string> staleFailures = new HashSet<string>();

        static DateTime OffsetDay(DateTime value, int days)
        {
            DateTime shifted;
            return WorkspaceOptions.TryCalendarDay(value.Date, days, out shifted) ? shifted :
                days < 0 ? DateTime.MinValue : DateTime.MaxValue.Date;
        }

        DateTime WeekStart(DateTime day)
        {
            return OffsetDay(day, -(((int)day.DayOfWeek - (int)WorkspaceOptions.FirstWeekday(app.State.Options) + 7) % 7));
        }

        void CalendarRange(string mode, out DateTime from, out DateTime to)
        {
            from = mode == "month" ? WeekStart(month) : mode == "week" ? WeekStart(selected) : selected;
            DateTime last = mode == "month" ? month.AddDays(DateTime.DaysInMonth(month.Year, month.Month) - 1) : selected;
            last = mode == "day" ? last : OffsetDay(WeekStart(last), 6);
            to = last == DateTime.MaxValue.Date ? DateTime.MaxValue : last.AddDays(1);
        }

        List<CalendarItem> CalendarItems(DateTime day)
        {
            List<Entry> deadlines;
            List<CalendarItem> meetings;
            var result = new List<CalendarItem>();
            if (dated.TryGetValue(day, out deadlines)) result.AddRange(deadlines.Select(x => new CalendarItem { Deadline = x }));
            if (imported.TryGetValue(day, out meetings)) result.AddRange(meetings);
            return result.OrderBy(x => !x.AllDay).ThenBy(x => x.Start).ThenBy(x => x.Title).ToList();
        }

        async void ReadCalendar(DateTime from, DateTime to)
        {
            var sources = app.State.ScheduleSources.ToArray();
            if (shownSources != null && shownFrom == from && shownTo == to && shownSources.Length == sources.Length &&
                !sources.Where((s, i) => shownSources[i].Id != s.Id || shownSources[i].Name != s.Name || shownSources[i].Content != s.Content).Any()) return;
            if (expanding != null) expanding.Cancel();
            shownSources = sources; shownFrom = from; shownTo = to;
            imported = new Dictionary<DateTime, List<CalendarItem>>();
            calendarWarning = null; readingCalendar = sources.Length > 0;
            if (!readingCalendar) return;
            var job = new CancellationTokenSource();
            expanding = job;
            var result = new Dictionary<DateTime, List<CalendarItem>>();
            var failed = new List<string>();
            try {
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                await Task.Run(delegate {
                    foreach (var source in sources) {
                        job.Token.ThrowIfCancellationRequested();
                        List<ScheduleEvent> events;
                        try { events = CalendarEngine.Read(source.Content, from, to); }
                        catch (Exception) { failed.Add(source.Name); continue; }
                        foreach (var ev in events) {
                            job.Token.ThrowIfCancellationRequested();
                            var item = new CalendarItem { Source = source, Event = ev };
                            var last = ev.End > ev.Start ? ev.End.AddTicks(-1).Date : ev.Start.Date;
                            var day = ev.Start.Date < from ? from : ev.Start.Date;
                            for (; day <= last && day < to; day = day.AddDays(1)) {
                                List<CalendarItem> items;
                                if (!result.TryGetValue(day, out items)) result[day] = items = new List<CalendarItem>();
                                items.Add(item);
                                if (day == DateTime.MaxValue.Date) break;
                            }
                        }
                    }
                }, job.Token);
                if (!job.IsCancellationRequested) {
                    imported = result;
                    if (failed.Count != 0) calendarWarning = "无法显示部分日程，请检查来源：" + String.Join("、", failed);
                }
            }
            catch (OperationCanceledException) { }
            finally {
                if (expanding == job) {
                    expanding = null; readingCalendar = false;
                    if (!scheduleLifetime.IsCancellationRequested && view == "calendar") RefreshView();
                }
                job.Dispose();
            }
        }

        void StopScheduleWork()
        {
            scheduleLifetime.Cancel();
            if (expanding != null) expanding.Cancel();
        }

        int MonthMeetings()
        {
            return imported.Where(pair => pair.Key.Year == month.Year && pair.Key.Month == month.Month)
                .SelectMany(pair => pair.Value).Distinct().Count();
        }

        void BuildCalendarPage()
        {
            string mode = app.State.Options.CalendarView;
            DateTime from, to; CalendarRange(mode, out from, out to);
            ReadCalendar(from, to);
            if (IsVisible) RefreshStaleSources();
            var panel = new StackPanel { Margin = new Thickness(compact ? 18 : 26, 20, compact ? 18 : 26, 22) };
            contentScroll = Scroll(panel); page.Children.Add(contentScroll);
            var title = Columns(-1, -2); panel.Children.Add(title);
            title.Children.Add(Text("日历", 30, Ink, true));
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            var import = ActionButton("import", "导入课表", ImportFromCalendar);
            import.Margin = new Thickness(0, 0, 6, 0); import.IsEnabled = !importingFile;
            actions.Children.Add(import); actions.Children.Add(ActionButton("settings", "日程来源", OpenScheduleManager));
            Put(title, actions, 0, 1);
            var tools = new WrapPanel { Margin = new Thickness(0, 14, 0, 15) }; panel.Children.Add(tools);
            var selector = Surface("#E9E3F1", 8); selector.Padding = new Thickness(3);
            var modes = new StackPanel { Orientation = Orientation.Horizontal }; selector.Child = modes; tools.Children.Add(selector);
            var labels = new[] { "月", "周", "日" };
            var values = new[] { "month", "week", "day" };
            for (int i = 0; i < labels.Length; i++) {
                string choice = values[i], label = labels[i];
                var button = Btn(Text(label, 13, mode == choice ? Link : Soft, mode == choice), delegate {
                    if (mode != choice) app.UpdateOptions(o => o.CalendarView = choice);
                }, label + "视图");
                button.Width = 47; button.Height = 30; button.HorizontalContentAlignment = HorizontalAlignment.Center;
                button.Background = B(mode == choice ? White : "#00000000");
                System.Windows.Automation.AutomationProperties.SetItemStatus(button, mode == choice ? "已选择" : "");
                modes.Children.Add(button);
            }
            if (mode == "month") {
                int deadlines; monthCounts.TryGetValue(month, out deadlines);
                var count = Text("本月 " + deadlines + " 项截止 · " + (readingCalendar ? "…" : MonthMeetings().ToString()) + " 项日程", 12, Soft);
                count.Margin = new Thickness(12, 5, 0, 5); tools.Children.Add(count);
            }
            var bar = mode == "month" ? MonthBar(false) : AgendaBar(mode, from, to);
            bar.Margin = new Thickness(0, 0, 0, 11); panel.Children.Add(bar);
            string notice = calendarWarning ?? (readingCalendar ? "正在读取日程…" :
                app.State.ScheduleSources.Any(s => staleFailures.Contains(s.Id)) ? "订阅未能更新，正在显示上次保存的日程。可在「日程来源」重试。" : importNotice);
            if (notice != null) {
                var status = Wrapped(notice, 12, Muted); status.Margin = new Thickness(0, 0, 0, 8); panel.Children.Add(status);
            }
            if (mode == "week") {
                for (var day = from; day < to; day = day.AddDays(1)) {
                    AddDayAgenda(panel, day, true);
                    if (day == DateTime.MaxValue.Date) break;
                }
                return;
            }
            Panel agenda = panel;
            if (mode == "month") {
                var frame = Surface(White, 8, Rule, new Thickness(1)); frame.Padding = new Thickness(4); frame.Child = MonthGrid(false); panel.Children.Add(ShadowBox(frame, 2));
                if (!compact) {
                    var side = Surface(Rail, 0, Rule, new Thickness(1, 0, 0, 0));
                    agenda = new StackPanel { Margin = new Thickness(15, 23, 15, 20) }; side.Child = Scroll(agenda); Put(page, side, 0, 1);
                    agenda.Children.Add(Text("当日安排", 17, Ink, true));
                }
            }
            AddDayAgenda(agenda, selected, false);
        }

        Grid AgendaBar(string mode, DateTime from, DateTime to)
        {
            bool weekly = mode == "week";
            var bar = Columns(-1, 30, 30, 55);
            string range = weekly ? from.ToString("yyyy年M月d日") + " – " + to.AddTicks(-1).ToString(from.Year == to.AddTicks(-1).Year ? "M月d日" : "yyyy年M月d日") :
                selected.ToString("yyyy年M月d日");
            bar.Children.Add(JumpDateHeading(range, 19));
            for (int i = 0; i < 2; i++) {
                int step = (i == 0 ? -1 : 1) * (weekly ? 7 : 1);
                var button = Btn(Glyph(i == 0 ? "left" : "right", Ink, 14), delegate { SelectDate(OffsetDay(selected, step)); },
                    (i == 0 ? "上" : "下") + (weekly ? "一周" : "一天"));
                button.Height = 30; button.Background = B(White); button.BorderBrush = B(Rule); button.BorderThickness = new Thickness(1);
                button.IsEnabled = OffsetDay(selected, step) != selected; button.Margin = new Thickness(1, 0, 1, 0); Put(bar, button, 0, i + 1);
            }
            var today = Btn(Text("今天", 12, Ink, true), delegate { SelectDate(DateTime.Today); }, "回到今天");
            today.HorizontalContentAlignment = HorizontalAlignment.Center; today.Background = B(Lavender); today.Height = 29;
            today.Margin = new Thickness(4, 0, 0, 0); Put(bar, today, 0, 3);
            return bar;
        }

        void AddDayAgenda(Panel parent, DateTime day, bool week)
        {
            var rows = CalendarItems(day);
            var heading = Columns(-1, -2); heading.Margin = new Thickness(0, week ? 10 : 14, 0, 7); parent.Children.Add(heading);
            if (week) {
                var open = Btn(Text(day.ToString("M月d日") + "  " + Weekday(day) + "  ›", 16, day == DateTime.Today ? Link : Ink, true), delegate {
                    selected = day; month = FirstOfMonth(day); app.UpdateOptions(o => o.CalendarView = "day");
                }, "查看" + day.ToString("M月d日") + "的日程");
                open.HorizontalAlignment = HorizontalAlignment.Left; heading.Children.Add(open);
                Put(heading, Text(rows.Count + " 项", 12, Muted), 0, 1);
            } else {
                bool side = !compact && app.State.Options.CalendarView == "month";
                var title = new StackPanel(); heading.Children.Add(title);
                if (app.State.Options.CalendarView == "month") title.Children.Add(Text(day.ToString("M月d日"), side ? 24 : 17, Ink, true));
                title.Children.Add(Text(Weekday(day), 13, Soft));
                var add = side ? Btn(Glyph("plus", Link, 15), delegate { app.EditTask(null, null, day); }, "在这一天添加任务") :
                    ActionButton("plus", "当天任务", delegate { app.EditTask(null, null, day); });
                if (side) { add.Width = add.Height = 30; add.Background = B(Lavender); }
                Put(heading, add, 0, 1); agendaHeading = heading;
            }
            if (rows.Count == 0) {
                var empty = Text("当天没有安排", 13, Soft); empty.Margin = new Thickness(0, 2, 0, 8); parent.Children.Add(empty);
            } else Paged(parent, rows.Count, week ? day.ToString("yyyyMMdd") : "当日安排", 24, delegate(Panel container, int start, int end) {
                for (int i = start; i < end; i++) container.Children.Add(CalendarCard(rows[i]));
            });
            if (week) parent.Children.Add(Line(new Thickness(0, 1, 0, 1)));
        }

        static TextBlock Wrapped(string value, double size, string color, bool bold = false)
        {
            var text = Text(value, size, color, bold);
            text.TextWrapping = TextWrapping.Wrap; text.TextTrimming = TextTrimming.None;
            return text;
        }

        static string MeetingTime(ScheduleEvent ev)
        {
            DateTime lastDay = ev.End > ev.Start ? ev.End.AddTicks(-1).Date : ev.Start.Date;
            if (ev.AllDay) return lastDay == ev.Start.Date ? "全天" : ev.Start.ToString("M月d日") + " – " + lastDay.ToString("M月d日") + " · 全天";
            if (ev.End <= ev.Start) return ev.Start.ToString("HH:mm");
            return ev.Start.Date == ev.End.Date ? ev.Start.ToString("HH:mm") + " – " + ev.End.ToString("HH:mm") :
                ev.Start.ToString("M/d HH:mm") + " – " + ev.End.ToString("M/d HH:mm");
        }

        Button CalendarCard(CalendarItem row)
        {
            var grid = Columns(5, -1);
            var stripe = Surface(row.Color, 2); stripe.Margin = new Thickness(0, 4, 1, 4); grid.Children.Add(stripe);
            var copy = new StackPanel { Margin = new Thickness(8, 5, 3, 5) }; Put(grid, copy, 0, 1);
            string when = row.Event != null ? MeetingTime(row.Event) : row.AllDay ? "全天" : row.Start.ToString("HH:mm");
            copy.Children.Add(Wrapped(when + "  ·  " + row.Kind, 11, Link, true));
            var title = Wrapped(row.Title, 14, row.Done ? Muted : Ink, true); copy.Children.Add(title);
            if (row.Done) title.TextDecorations = TextDecorations.Strikethrough;
            string location = row.Event == null ? (row.Deadline.Task != null && row.Deadline.List != null ? row.Deadline.List.Title : null) : row.Event.Location;
            if (!String.IsNullOrWhiteSpace(location)) copy.Children.Add(Wrapped(location, 12, Soft));
            var button = Btn(grid, delegate { if (row.Event != null) ShowMeeting(row); else OpenEntry(row.Deadline); },
                (row.Event == null ? "编辑 " : "查看日程 ") + row.Title);
            button.Background = B(White); button.BorderBrush = B(Rule); button.BorderThickness = new Thickness(1);
            button.Padding = new Thickness(8, 3, 7, 3); button.Margin = new Thickness(0, 1, 1, 6); return button;
        }

        void ShowMeeting(CalendarItem row)
        {
            var dialog = ScheduleDialog("日程详情", 470, 365);
            var content = new StackPanel { Margin = new Thickness(18) };
            content.Children.Add(Wrapped(row.Title, 21, Ink, true));
            content.Children.Add(Wrapped(row.Event.Start.ToString("yyyy年M月d日") + "  ·  " + MeetingTime(row.Event), 14, Link, true));
            foreach (string value in new[] { row.Event.Location, "来源 · " + row.Source.Name, row.Event.Description }) {
                if (String.IsNullOrWhiteSpace(value)) continue;
                var line = Wrapped(value, 14, Soft); line.Margin = new Thickness(0, 9, 0, 0); content.Children.Add(line);
            }
            var close = DialogTheme.Button("关闭", DialogTheme.Lavender, DialogTheme.Ink); close.IsCancel = true;
            close.HorizontalAlignment = HorizontalAlignment.Right; close.Margin = new Thickness(0, 15, 0, 0); content.Children.Add(close);
            dialog.Content = Scroll(content);
            TextScale.Apply(content, app.State.Options.FontScalePercent); dialog.ShowDialog();
        }
    }
}
