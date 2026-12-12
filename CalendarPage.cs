using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Dayfold
{
    public sealed partial class MainWindow
    {
        sealed class CalendarItem
        {
            public Entry Deadline;
            public ScheduleEvent Event;
            public string Title { get { return Event == null ? Deadline.Title : Event.Title; } }
            public DateTime Start { get { return Event == null ? Deadline.Due.Value : Event.Start; } }
            public bool AllDay { get { return Event == null ? !Deadline.Timed : Event.AllDay; } }
            public bool Done { get { return Deadline != null && Deadline.Done; } }
            public string Color { get { return Event == null ? Deadline.Color : Violet; } }
            public string Kind { get { return Event != null ? "日程" : Deadline.Task == null ? "清单截止" : "任务截止"; } }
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
                            var item = new CalendarItem { Event = ev };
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
            var layout = new Grid { Margin = new Thickness(compact ? 14 : 26, compact ? 12 : 20, compact ? 14 : 26, compact ? 12 : 18) };
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition());
            page.Children.Add(layout);
            var panel = new StackPanel(); layout.Children.Add(panel);
            var title = Columns(-1, -2); panel.Children.Add(title);
            var headline = new StackPanel { Orientation = Orientation.Horizontal }; title.Children.Add(headline);
            headline.Children.Add(Text("日历", narrow ? 23 : 30, Ink, true));
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            var import = ActionButton("import", "导入课表", ImportFromCalendar);
            import.Margin = new Thickness(0, 0, 6, 0); import.IsEnabled = !importingFile;
            actions.Children.Add(import); actions.Children.Add(ActionButton("settings", "日程来源", OpenScheduleManager));
            Put(title, actions, 0, 1);
            var tools = new WrapPanel { Margin = new Thickness(0, compact ? 7 : 14, 0, compact ? 7 : 15) };
            if (!narrow) panel.Children.Add(tools);
            var selector = Surface(CardPaper, 1, Ink, new Thickness(1)); selector.Padding = new Thickness(2);
            var modes = new StackPanel { Orientation = Orientation.Horizontal }; selector.Child = modes;
            if (narrow) {
                selector.Margin = new Thickness(6,0,0,0); selector.VerticalAlignment = VerticalAlignment.Center;
                headline.Children.Add(selector); title.Margin = new Thickness(0,0,0,5);
                foreach (Button action in actions.Children) action.Padding = new Thickness(5,5,5,5);
            } else tools.Children.Add(selector);
            var labels = new[] { "月", "周", "日" };
            var values = new[] { "month", "week", "day" };
            for (int i = 0; i < labels.Length; i++) {
                string choice = values[i], label = labels[i];
                var button = Btn(Text(label, 13, mode == choice ? Ink : Soft, mode == choice), delegate {
                    if (mode != choice) app.UpdateOptions(o => o.CalendarView = choice);
                }, label + "视图");
                button.Width = narrow ? 23 : 47; button.Height = narrow ? 24 : 30; button.HorizontalContentAlignment = HorizontalAlignment.Center;
                button.Background = mode == choice ? B(Violet) : Brushes.Transparent;
                button.BorderBrush = mode == choice ? B(Link) : Brushes.Transparent;
                button.BorderThickness = new Thickness(1);
                System.Windows.Automation.AutomationProperties.SetItemStatus(button, mode == choice ? "已选择" : "");
                modes.Children.Add(button);
            }
            if (mode == "month") {
                int deadlines; monthCounts.TryGetValue(month, out deadlines);
                var count = Text("本月 " + deadlines + " 项截止 · " + (readingCalendar ? "…" : MonthMeetings().ToString()) + " 项日程", 12, Soft);
                if (narrow) headline.ToolTip = count.Text;
                else { count.Margin = new Thickness(12, 5, 0, 5); tools.Children.Add(count); }
            }
            var bar = mode == "month" ? MonthBar(false) : AgendaBar(mode, from, to);
            bar.Margin = new Thickness(0, 0, 0, narrow ? 4 : 11); panel.Children.Add(bar);
            string notice = calendarWarning ?? (readingCalendar ? "正在读取日程…" :
                app.State.ScheduleSources.Any(s => staleFailures.Contains(s.Id)) ? "订阅未能更新，正在显示上次保存的日程。可在「日程来源」重试。" : importNotice);
            if (notice != null) {
                var status = Wrapped(notice, 12, Muted); status.Margin = new Thickness(0, 0, 0, 8); panel.Children.Add(status);
            }
            if (mode != "month") {
                Put(layout,TimeTable(from,to,mode == "week",DateTime.Now),1,0);
                return;
            }
            var monthBody = new StackPanel();
            contentScroll = Scroll(monthBody); Put(layout,contentScroll,1,0);
            var calendar = (Grid)MonthGrid(false);
            var frame = Surface(CardPaper, 1, Ink, new Thickness(1)); frame.Padding = new Thickness(4); frame.Child = calendar;
            var table = ShadowBox(frame, 2); AutomationProperties.SetAutomationId(table,"CalendarTable");
            // Reserve the whole viewport for the month; compact day details follow it.
            table.MinHeight = 39 + (calendar.RowDefinitions.Count - 1) * 31;
            table.SetBinding(HeightProperty,new Binding("ViewportHeight") { Source = contentScroll });
            monthBody.Children.Add(table);
            var agenda = monthBody;
            if (!compact) {
                var side = Surface(Rail, 0, ControlLine, new Thickness(1, 0, 0, 0));
                agenda = new StackPanel { Margin = new Thickness(15, 23, 15, 20) }; side.Child = Scroll(agenda); Put(page, side, 0, 1);
                agenda.Children.Add(SectionHeading("当日安排"));
            }
            AddDayAgenda(agenda, selected);
        }

        void AddMonthPreview(Grid content,List<CalendarItem> items)
        {
            const int lineHeight = 15;
            var detail = new StackPanel { ClipToBounds = true }; Put(content,detail,1,0);
            var lines = new List<FrameworkElement>();
            foreach (var entry in items.Take(3)) {
                var line = Columns(4,-1); line.Height = lineHeight;
                var mark = Surface(entry.Color,1); mark.Width = 3; mark.Height = 10; line.Children.Add(mark);
                var title = Text(entry.Title,11,entry.Done ? Muted : Ink); title.Margin = new Thickness(3,0,0,0);
                Put(line,title,0,1); detail.Children.Add(line); lines.Add(line);
            }
            var more = Text("",10,Soft); more.Height = lineHeight; detail.Children.Add(more);
            var count = Text(items.Count.ToString(),10,Link,true); count.HorizontalAlignment = HorizontalAlignment.Right;
            count.ToolTip = items.Count + " 项安排"; content.Children.Add(count);
            Action fit = delegate {
                int available = (int)(detail.ActualHeight / lineHeight);
                int visible = Math.Min(lines.Count,available);
                if (items.Count > visible && visible > 1) visible--;
                int remaining = items.Count-visible;
                bool showMore = remaining != 0 && available > visible;
                for (int i=0; i<lines.Count; i++) lines[i].Visibility = i<visible ? Visibility.Visible : Visibility.Collapsed;
                more.Text = "+" + remaining + " 项"; more.Visibility = showMore ? Visibility.Visible : Visibility.Collapsed;
                count.Text = visible == 0 ? items.Count.ToString() : "+" + remaining;
                count.Visibility = remaining > 0 && !showMore ? Visibility.Visible : Visibility.Collapsed;
            };
            detail.SizeChanged += delegate { fit(); }; fit();
        }

        Grid AgendaBar(string mode, DateTime from, DateTime to)
        {
            bool weekly = mode == "week";
            var bar = Columns(-1, 30, 30, 55);
            string range = weekly ? from.ToString("yyyy年M月d日") + " – " + to.AddTicks(-1).ToString(from.Year == to.AddTicks(-1).Year ? "M月d日" : "yyyy年M月d日") :
                selected.ToString("yyyy年M月d日");
            var heading = JumpDateHeading(narrow && weekly ? from.ToString("M/d")+" – "+to.AddTicks(-1).ToString("M/d") : range,narrow ? 16 : 19);
            heading.ToolTip = range + " · 跳转到日期"; bar.Children.Add(heading);
            for (int i = 0; i < 2; i++) {
                int step = (i == 0 ? -1 : 1) * (weekly ? 7 : 1);
                var button = Btn(Glyph(i == 0 ? "left" : "right", Ink, 14), delegate { SelectDate(OffsetDay(selected, step)); },
                    (i == 0 ? "上" : "下") + (weekly ? "一周" : "一天"));
                button.Height = 30; button.Background = B(White); button.BorderBrush = B(ControlLine); button.BorderThickness = new Thickness(1);
                button.IsEnabled = OffsetDay(selected, step) != selected; button.Margin = new Thickness(1, 0, 1, 0); Put(bar, button, 0, i + 1);
            }
            var today = Btn(Text("今天", 12, Ink, true), delegate {
                locateCurrentTime = true;
                SelectDate(DateTime.Today);
            }, "回到今天");
            today.ToolTip = "回到今天并定位到当前时间";
            today.HorizontalContentAlignment = HorizontalAlignment.Center; today.Background = B(Lavender); today.Height = 29;
            today.BorderBrush = B(ControlLine); today.BorderThickness = new Thickness(1);
            today.Margin = new Thickness(4, 0, 0, 0); Put(bar, today, 0, 3);
            return bar;
        }

        void AddDayAgenda(Panel parent, DateTime day)
        {
            var rows = CalendarItems(day);
            var heading = Columns(-1, -2); heading.Margin = new Thickness(0, 14, 0, 7); parent.Children.Add(heading);
            var title = new StackPanel(); heading.Children.Add(title);
            title.Children.Add(Text(day.ToString("M月d日"), compact ? 17 : 24, Ink, true));
            title.Children.Add(Text(Weekday(day), 13, Soft));
            var add = compact ? ActionButton("plus", "当天任务", delegate { app.EditTask(null, null, day); }) :
                Btn(Glyph("plus", Link, 15), delegate { app.EditTask(null, null, day); }, "在这一天添加任务");
            if (!compact) { add.Width = add.Height = 30; add.Background = B(Lavender); }
            Put(heading, add, 0, 1); agendaHeading = heading;
            if (rows.Count == 0) {
                var empty = Text("当天没有安排", 13, Soft); empty.Margin = new Thickness(0, 2, 0, 8); parent.Children.Add(empty);
            } else Paged(parent, rows.Count, "当日安排", 24, delegate(Panel container, int start, int end) {
                for (int i = start; i < end; i++) container.Children.Add(CalendarCard(rows[i]));
            });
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

        Button CalendarCard(CalendarItem row, Action<CalendarItem> select = null)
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
            var button = Btn(grid, delegate { if (select != null) select(row); else OpenCalendarItem(row); },
                (row.Event == null ? "编辑 " : "查看日程 ") + row.Title);
            button.Background = B(CardPaper); button.BorderBrush = B(ControlLine); button.BorderThickness = new Thickness(1, 1, 2, 2);
            button.Padding = new Thickness(8, 3, 7, 3); button.Margin = new Thickness(0, 1, 1, 6);
            if (select == null) AddCompleteAction(button,row); return button;
        }

        void ShowMeeting(CalendarItem row)
        {
            var dialog = ScheduleDialog("日程详情", 470, 365);
            dialog.MinHeight = 0;
            dialog.MaxHeight = WindowWorkArea.For(dialog).Height;
            dialog.SizeToContent = SizeToContent.Height;
            var layout = new DockPanel();
            var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(12, 10, 18, 14) };
            DockPanel.SetDock(actions, Dock.Bottom);
            layout.Children.Add(actions);
            var close = DialogTheme.Button("关闭", DialogTheme.Lavender, DialogTheme.Ink);
            close.IsCancel = true;
            close.Margin = new Thickness(0, 0, 8, 0);
            actions.Children.Add(close);
            var create = DialogTheme.Button("创建待办", DialogTheme.Purple, DialogTheme.Ink);
            create.ToolTip = "以本次日程的开始时间作为截止时间，可在保存前修改";
            create.Click += delegate { dialog.DialogResult = true; };
            actions.Children.Add(create);
            var content = new StackPanel { Margin = new Thickness(18, 18, 18, 5) };
            content.Children.Add(Wrapped(row.Title, 21, Ink, true));
            content.Children.Add(Wrapped(row.Event.Start.ToString("yyyy年M月d日") + "  ·  " + MeetingTime(row.Event), 14, Link, true));
            foreach (string value in new[] { row.Event.Location, row.Event.Description }) {
                if (String.IsNullOrWhiteSpace(value)) continue;
                var line = Wrapped(value, 14, Soft); line.Margin = new Thickness(0, 9, 0, 0); content.Children.Add(line);
            }
            layout.Children.Add(Scroll(content));
            dialog.Content = layout;
            TextScale.Apply(layout, app.State.Options.FontScalePercent);
            if (dialog.ShowDialog() == true) app.CreateTaskFromMeeting(row.Event);
        }
    }
}
