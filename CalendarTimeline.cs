using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Media;

namespace Dayfold
{
    public sealed partial class MainWindow
    {
        const double TimeGutter = 50, HourMinHeight = 44, CardMinMinutes = 45;
        TimelineClock timelineClock;
        bool locateCurrentTime, revealWeekDay;

        // One overlay follows the same fractional hour axis as the cards. It sits
        // below appointments, so the rule never strikes through their labels.
        sealed class TimelineClock : Panel
        {
            static string Berry { get { return Theme.Mono || Theme.Arcade ? Theme.Danger : "#B32755"; } }
            readonly Grid hours;
            readonly int column, firstHour;
            readonly List<TextBlock> labels;
            readonly TextBlock time = CenterText("", 11, "#FFFFFF", true);
            readonly Border tag = Surface(Berry, 1);
            readonly Border line = Surface(Berry, 0);
            readonly Border point = Surface(Berry, 4);
            double progress;

            public TimelineClock(Grid hours, Canvas axis, List<TextBlock> labels, int column, int firstHour, DateTime now)
            {
                this.hours = hours;
                this.labels = labels;
                this.column = column;
                this.firstHour = firstHour;
                IsHitTestVisible = false;
                AutomationProperties.SetAutomationId(tag, "TimelineClock");
                AutomationProperties.SetAutomationId(line, "TimelineNowLine");
                tag.Child = time;
                tag.Width = TimeGutter - 4; tag.Height = 18;
                Canvas.SetLeft(tag, 2);
                axis.Children.Add(tag);
                Children.Add(line);
                Children.Add(point);
                SetTime(now);
            }

            public bool SetTime(DateTime now)
            {
                int hour = now.Hour - firstHour;
                if (hour < 0 || hour >= labels.Count) return false;
                progress = (hour + now.Minute / 60.0) / labels.Count;
                time.Text = now.ToString("HH:mm");
                AutomationProperties.SetName(tag, UiLang.Pick("当前时间 ", "Current time ") + time.Text);
                InvalidateArrange();
                return true;
            }

            protected override Size ArrangeOverride(Size size)
            {
                double y = Math.Round(progress * size.Height);
                var today = hours.ColumnDefinitions[column];
                double top = Math.Max(0, Math.Min(size.Height - 18, y - 9));
                Canvas.SetTop(tag, top);
                line.Arrange(new Rect(today.Offset, Math.Max(0, Math.Min(size.Height - 2, y - 1)), today.ActualWidth, 2));
                point.Arrange(new Rect(today.Offset - 3, Math.Max(0, Math.Min(size.Height - 7, y - 3)), 7, 7));
                for (int i = 0; i < labels.Count; i++) {
                    double labelTop = hours.RowDefinitions[i].Offset + labels[i].Margin.Top;
                    labels[i].Opacity = labelTop < top + 19 && labelTop + labels[i].DesiredSize.Height > top ? 0 : 1;
                }
                return size;
            }

            public void Reveal(ScrollViewer vertical, ScrollViewer horizontal)
            {
                double y = line.TranslatePoint(new Point(), vertical).Y + vertical.VerticalOffset;
                vertical.ScrollToVerticalOffset(Math.Max(0, y - vertical.ViewportHeight / 2));
                RevealDayColumn(line, horizontal);
            }
        }

        static void RevealDayColumn(FrameworkElement column, ScrollViewer viewer)
        {
            double x = column.TranslatePoint(new Point(), viewer).X;
            if (x < TimeGutter || x + column.ActualWidth > viewer.ViewportWidth)
                viewer.ScrollToHorizontalOffset(viewer.HorizontalOffset + x + (column.ActualWidth - viewer.ViewportWidth - TimeGutter) / 2);
        }

        static Grid TimeColumns(int days)
        {
            var grid = Columns(TimeGutter);
            for (int i=0; i<days; i++) grid.ColumnDefinitions.Add(Star());
            return grid;
        }

        FrameworkElement TimeTable(DateTime from, DateTime to, bool weekly, DateTime now)
        {
            var days = new List<DateTime>();
            for (var date = from; date < to; date = date.AddDays(1)) {
                days.Add(date);
                if (date == DateTime.MaxValue.Date) break;
            }
            var entries = days.Select(CalendarItems).ToArray();
            int first = 8, end = 19;
            int today = days.IndexOf(now.Date);
            if (today >= 0) {
                first = Math.Min(first,now.Hour);
                end = Math.Max(end,now.Hour + 1);
            }
            var periods = new List<TimeBlock>[days.Count];
            for (int i=0; i<days.Count; i++) {
                periods[i] = new List<TimeBlock>();
                foreach (var row in entries[i].Where(e => !e.AllDay)) {
                    var block = new TimeBlock(row,days[i]);
                    first = Math.Min(first,(int)(block.Start/60));
                    end = Math.Max(end,Math.Min(24,(int)Math.Ceiling(Math.Max(block.Start+0.01,block.End)/60)));
                    periods[i].Add(block);
                }
            }
            var frame = Surface(CardPaper,1,Theme.Outline,new Thickness(1));
            frame.Padding = new Thickness(4);
            var table = new Grid { MinWidth = weekly ? TimeGutter + 75*days.Count + 8 : 0 };
            table.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            table.RowDefinitions.Add(new RowDefinition());
            timelineHorizontal = new ScrollViewer { Content = table, VerticalScrollBarVisibility = ScrollBarVisibility.Disabled,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Stretch, Focusable = false };
            // Pin the time axis above the moving columns without duplicating the
            // labels or affecting vertical scrolling and time-slot hit testing.
            var axisOffset = new TranslateTransform();
            Action<FrameworkElement> pin = element => {
                element.RenderTransform = axisOffset;
                Panel.SetZIndex(element, 2);
            };
            timelineHorizontal.ScrollChanged += (sender, e) => {
                if (e.OriginalSource == sender) axisOffset.X = e.HorizontalOffset;
            };
            table.SetBinding(WidthProperty,new Binding("ViewportWidth") { Source = timelineHorizontal });
            frame.Child = timelineHorizontal;
            var header = TimeColumns(days.Count);
            AutomationProperties.SetAutomationId(header,"TimelineDates");
            table.Children.Add(header);
            var corner = Surface(Lavender,0);
            pin(corner);
            corner.Child = CenterText(UiLang.Pick("时间", "Time"),11,Soft); header.Children.Add(corner);

            var body = new Grid();
            body.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            body.RowDefinitions.Add(new RowDefinition());
            contentScroll = Scroll(body);
            Put(table,contentScroll,1,0);
            body.SetBinding(MinHeightProperty,new Binding("ViewportHeight") { Source = contentScroll });
            header.HorizontalAlignment = HorizontalAlignment.Left;
            header.SetBinding(WidthProperty,new Binding("ViewportWidth") { Source = contentScroll });
            var allDay = TimeColumns(days.Count);
            AutomationProperties.SetAutomationId(allDay,"TimelineAllDay");
            body.Children.Add(allDay);
            var allDayLabel = Surface(Rail,0,Rule,new Thickness(0,1,0,1));
            pin(allDayLabel);
            allDayLabel.MinHeight = 28; allDayLabel.Child = CenterText(UiLang.Pick("全天", "All day"),11,Soft);
            allDay.Children.Add(allDayLabel);

            var hours = TimeColumns(days.Count);
            var labels = new List<TextBlock>();
            AutomationProperties.SetAutomationId(hours,"TimelineHours");
            Put(body,hours,1,0);
            for (int hour=first; hour<end; hour++) {
                hours.RowDefinitions.Add(new RowDefinition { MinHeight = HourMinHeight });
                var gutter = Surface(Rail,0,Rule,new Thickness(0,0,0,1));
                pin(gutter);
                var label = CenterText(hour.ToString("00")+":00",11,Soft);
                label.VerticalAlignment = VerticalAlignment.Top; label.Margin = new Thickness(0,4,0,0);
                AutomationProperties.SetAutomationId(label,"TimelineHour"+hour.ToString("00"));
                labels.Add(label);
                gutter.Child = label; Put(hours,gutter,hour-first,0);
            }
            for (int i=0; i<days.Count; i++) {
                DateTime date = days[i]; bool chosen = date == selected;
                var heading = TimeDateHeading(date,weekly);
                Put(header,heading,0,i+1);
                if (weekly && chosen && revealWeekDay) {
                    var viewer = timelineHorizontal;
                    heading.Loaded += delegate {
                        if (viewer != timelineHorizontal || !revealWeekDay) return;
                        revealWeekDay = false;
                        if (!locateCurrentTime) RevealDayColumn(heading, viewer);
                    };
                }
                var cell = Surface(chosen && weekly ? Rail : CardPaper,0,Rule,new Thickness(1,1,0,1));
                var notes = new StackPanel { Margin = new Thickness(2), VerticalAlignment = VerticalAlignment.Center };
                var all = entries[i].Where(e=>e.AllDay).ToList();
                int shown = narrow && all.Count > 1 ? 0 : Math.Min(2,all.Count);
                foreach (var row in all.Take(shown)) notes.Children.Add(TimeCard(row,weekly,null));
                if (all.Count > shown) {
                    int additional = all.Count - shown;
                    string label = UiLang.En ? (shown == 0 ? UiLang.Count(additional, "item", "items") : "+" + additional + " more") :
                        (shown == 0 ? "" : "+") + additional + UiLang.Zh(" 项");
                    var more = Btn(Text(label,11,Link,true),delegate { ShowTimeGroup(date,all,UiLang.Pick("全天安排", "All-day events")); },UiLang.Pick("查看全部全天安排", "Show all all-day items"));
                    more.Padding = new Thickness(5,2,5,2); notes.Children.Add(more);
                }
                cell.Child = notes; Put(allDay,cell,0,i+1);
                for (int hour=first; hour<end; hour++) {
                    var slot = Surface(chosen && weekly ? Rail : CardPaper,0,Rule,new Thickness(1,0,0,1));
                    DateTime start = date.AddHours(hour);
                    slot.ToolTip = UiLang.Pick("双击空白处，在这个时段新建任务", "Double-click an empty slot to add a task at that time");
                    slot.MouseLeftButtonDown += (sender,e) => {
                        if (e.ClickCount != 2) return;
                        e.Handled = true;
                        app.EditTaskAt(start.AddMinutes(e.GetPosition(slot).Y < slot.ActualHeight / 2 ? 0 : 30));
                    };
                    Put(hours,slot,hour-first,i+1);
                }
                var lane = TimeLane(periods[i],date,weekly,first,end);
                Panel.SetZIndex(lane,1);
                Grid.SetRowSpan(lane,end-first); Put(hours,lane,0,i+1);
            }
            if (today >= 0) {
                var axis = new Canvas { IsHitTestVisible = false };
                pin(axis);
                Grid.SetRowSpan(axis,end-first);
                hours.Children.Add(axis);
                var marker = timelineClock = new TimelineClock(hours,axis,labels,today+1,first,now);
                Grid.SetRowSpan(marker,end-first);
                Grid.SetColumnSpan(marker,days.Count + 1);
                hours.Children.Add(marker);
                if (locateCurrentTime && !readingCalendar) {
                    marker.Loaded += delegate {
                        if (timelineClock != marker || !locateCurrentTime) return;
                        locateCurrentTime = false;
                        marker.Reveal(contentScroll,timelineHorizontal);
                    };
                }
            }
            var result = ShadowBox(frame,2);
            AutomationProperties.SetAutomationId(result,"CalendarTable");
            return result;
        }

        static TextBlock CenterText(string value,double font,string color,bool bold = false)
        {
            var label = Number(value,font,color,bold);
            label.HorizontalAlignment = HorizontalAlignment.Center;
            return label;
        }

        FrameworkElement TimeDateHeading(DateTime day,bool weekly)
        {
            bool chosen = day == selected;
            var face = Surface(chosen ? Lavender : Rail,0,chosen ? Link : Rule,chosen ? new Thickness(1,0,1,2) : new Thickness(1,0,0,0));
            if (weekly) {
                var info = new StackPanel { Margin = new Thickness(2,3,2,3) };
                string name = UiLang.Pick("周", "") + Week[(int)day.DayOfWeek];
                if (!narrow) info.Children.Add(CenterText(name,10,Soft));
                var date = DateStamp(day, narrow ? name+" "+day.Day : day.ToString("M/d"),13,chosen ? Link : Ink);
                info.Children.Add(date);
                var open = Btn(info, delegate {
                    SetCalendarDate(day); app.UpdateOptions(o => o.CalendarView = "day");
                },string.Format(UiLang.Pick("查看{0}的日程", "View schedule for {0}"), AgendaDate(day)));
                AutomationProperties.SetItemStatus(open, AutomationProperties.GetItemStatus(date));
                face.Child = open;
            } else {
                var info = Columns(-1,-2); info.Margin = new Thickness(8,3,4,3);
                var date = DateStamp(day, UiLang.En ? day.ToString(narrow ? "ddd, MMM d" : "dddd, MMM d", UiLang.Culture) : AgendaDate(day)+"  "+Weekday(day),13,Link);
                date.HorizontalAlignment = HorizontalAlignment.Left; info.Children.Add(date);
                var add = ActionButton("plus",UiLang.Pick("当天任务", "Add Task"),delegate { app.EditTask(null,null,day); });
                add.Padding = new Thickness(6,3,6,3); Put(info,add,0,1); face.Child = info;
            }
            return face;
        }

        sealed class TimeBlock
        {
            public CalendarItem Item;
            public double Start, End, Top, Bottom;
            public int Lane;
            public List<CalendarItem> Overflow;

            public TimeBlock(CalendarItem item,DateTime day)
            {
                Item = item;
                Start = item.Start.Date < day ? 0 : item.Start.TimeOfDay.TotalMinutes;
                End = item.Event == null ? Start : item.Event.End.Date > day ? 1440 : item.Event.End.TimeOfDay.TotalMinutes;
            }
        }

        // Coordinates stay in minutes and fractions of the day column. WPF can
        // resize a live timetable without expanding the calendars again.
        sealed class TimelineColumn : Panel
        {
            readonly List<Rect> bounds = new List<Rect>();
            public void Add(UIElement item,Rect relativeBounds)
            {
                bounds.Add(relativeBounds); Children.Add(item);
            }
            protected override Size MeasureOverride(Size available)
            {
                // A ScrollViewer can measure this panel with an unbounded axis.
                // Let text measure naturally on that axis; zero is not its constraint.
                for (int i=0;i<Children.Count;i++)
                    Children[i].Measure(new Size(available.Width*bounds[i].Width,available.Height*bounds[i].Height));
                return new Size();
            }
            protected override Size ArrangeOverride(Size finalSize)
            {
                for (int i=0;i<Children.Count;i++) {
                    Rect r = bounds[i];
                    var cell = new Rect(r.Left*finalSize.Width,r.Top*finalSize.Height,r.Width*finalSize.Width,r.Height*finalSize.Height);
                    Children[i].Arrange(cell);
                }
                return finalSize;
            }
        }

        Panel TimeLane(List<TimeBlock> items,DateTime day,bool weekly,int firstHour,int endHour)
        {
            var panel = new TimelineColumn { ClipToBounds = true };
            double lower = firstHour*60, upper = endHour*60;
            foreach (var block in items) {
                block.Top = Math.Min(block.Start,upper-CardMinMinutes);
                block.Bottom = Math.Min(upper,Math.Max(block.End,block.Top+CardMinMinutes));
            }
            var sorted = items.OrderBy(b=>b.Top).ThenBy(b=>b.Start).ThenBy(b=>b.Item.Title).ToList();
            // Unrelated time periods span the full column; only overlapping
            // groups share lanes. Dense groups retain every entry in a chooser.
            for (int start=0; start<sorted.Count;) {
                int stop = start+1;
                double bottom = sorted[start].Bottom;
                while (stop<sorted.Count && sorted[stop].Top<bottom) {
                    bottom = Math.Max(bottom,sorted[stop].Bottom); stop++;
                }
                var lanes = new List<TimeBlock>();
                var visible = new List<TimeBlock>();
                int max = weekly ? 2 : 5;
                for (int i=start;i<stop;i++) {
                    var block = sorted[i];
                    int lane = lanes.FindIndex(last=>last.Bottom<=block.Top);
                    if (lane<0 && lanes.Count==max) {
                        var shared = lanes[max-1];
                        if (shared.Overflow==null) shared.Overflow = new List<CalendarItem> { shared.Item };
                        shared.Overflow.Add(block.Item);
                        shared.Bottom = Math.Max(shared.Bottom,block.Bottom);
                        continue;
                    }
                    if (lane<0) { lane = lanes.Count; lanes.Add(block); } else lanes[lane] = block;
                    block.Lane = lane; visible.Add(block);
                }
                foreach (var block in visible) {
                    FrameworkElement card;
                    if (block.Overflow==null) card = TimeCard(block.Item,weekly,block);
                    else {
                        var entries = block.Overflow;
                        var label = Text(UiLang.En ? "+" + entries.Count : entries.Count + UiLang.Zh(" 项"),12,Link,true); label.TextAlignment = TextAlignment.Center;
                        var button = Btn(label,delegate { ShowTimeGroup(day,entries,UiLang.Pick("重叠安排", "Overlapping items")); },
                            string.Format(UiLang.Pick("查看{0}项重叠安排", "Show {0} overlapping items"), entries.Count));
                        button.Background = B(Lavender); button.BorderBrush = B(Violet); button.BorderThickness = new Thickness(1);
                        button.ToolTip = string.Join("\n",entries.Take(8).Select(e=>e.Title));
                        card = button;
                    }
                    card.Margin = new Thickness(2,1,1,2);
                    panel.Add(card,new Rect((double)block.Lane/lanes.Count,(block.Top-lower)/(upper-lower),
                        1.0/lanes.Count,(block.Bottom-block.Top)/(upper-lower)));
                }
                start = stop;
            }
            return panel;
        }

        Button TimeCard(CalendarItem row,bool weekly,TimeBlock block)
        {
            bool allDay = block == null;
            var copy = new StackPanel { VerticalAlignment = VerticalAlignment.Top, ClipToBounds = true };
            var title = Text(row.Title,weekly ? 11 : 13,row.Done ? Muted : Ink,true);
            if (row.Done) title.TextDecorations = TextDecorations.Strikethrough;
            copy.Children.Add(title);
            string when = row.Event == null ? allDay ? UiLang.Pick("全天", "All day") : row.Start.ToString("HH:mm") : MeetingTime(row.Event);
            string location = row.Event == null ? null : row.Event.Location;
            if (!allDay) {
                string compactTime = TimeSpan.FromMinutes(block.Start).ToString(@"hh\:mm");
                if (row.Event!=null && row.Event.End>row.Event.Start) compactTime += "–"+(block.End==1440 ? "24:00" : TimeSpan.FromMinutes(block.End).ToString(@"hh\:mm"));
                if (row.Deadline!=null) compactTime += " · "+row.Kind;
            copy.Children.Add(Number(weekly ? compactTime : when+"  ·  "+row.Kind,10,Link));
                if (!String.IsNullOrWhiteSpace(location)) copy.Children.Add(Text(location,11,Soft));
            }
            var grid = Columns(3,-1); grid.ClipToBounds = true;
            var mark = Surface(row.Color,1);
            if (allDay) grid.Children.Add(mark);
            else {
                // Short events keep a readable target. The colored segment still
                // marks the actual interval (a point for a deadline) within it.
                var track = new Grid();
                foreach (double length in new[] { block.Start-block.Top,block.End-block.Start,block.Bottom-block.End })
                    track.RowDefinitions.Add(new RowDefinition { Height = new GridLength(Math.Max(0,length),GridUnitType.Star) });
                track.RowDefinitions[1].MinHeight = 3;
                Put(track,mark,1,0); grid.Children.Add(track);
            }
            copy.Margin = new Thickness(weekly ? 3 : 7,0,2,0); Put(grid,copy,0,1);
            var button = Btn(grid,delegate { OpenCalendarItem(row); },(row.Event==null ? UiLang.Pick("编辑 ", "Edit ") : UiLang.Pick("查看日程 ", "View event "))+row.Title);
            button.ToolTip = row.Title+"\n"+when+" · "+row.Kind+(String.IsNullOrWhiteSpace(location) ? "" : "\n"+location);
            button.Background = B(row.Event==null ? Paper : Lavender);
            button.BorderBrush = B(row.Event==null ? Rule : Theme.SideEdge); button.BorderThickness = new Thickness(1);
            button.Padding = new Thickness(3,2,2,2); button.VerticalContentAlignment = VerticalAlignment.Stretch;
            if (allDay) button.Margin = new Thickness(0,1,0,1);
            AddCompleteAction(button,row);
            return button;
        }

        void AddCompleteAction(Button button, CalendarItem row)
        {
            if (row.Deadline==null || row.Deadline.Task==null) return;
            var menu = OptionsMenu();
            var toggle = new MenuItem { Header = row.Done ? UiLang.Pick("重新打开任务", "Reopen Task") : UiLang.Pick("标为完成", "Mark Complete") };
            toggle.Click += delegate { app.ToggleTask(row.Deadline.Task.Id); };
            menu.Items.Add(toggle); button.ContextMenu = menu;
        }

        void OpenCalendarItem(CalendarItem row)
        {
            if (row.Event!=null) ShowMeeting(row); else OpenEntry(row.Deadline);
        }

        void ShowTimeGroup(DateTime day,List<CalendarItem> rows,string title)
        {
            var dialog = ScheduleDialog(title,450,470);
            var stack = new StackPanel { Margin = new Thickness(17) };
            stack.Children.Add(Text(AgendaDate(day)+" · "+title,18,Ink,true));
            CalendarItem chosen = null;
            Paged(stack,rows.Count,title,24,delegate(Panel container,int start,int end) {
                for (int i=start;i<end;i++) container.Children.Add(CalendarCard(rows[i],delegate(CalendarItem row) { chosen = row; dialog.Close(); }));
            });
            var close = DialogTheme.Button(UiLang.Pick("关闭", "Close"),DialogTheme.Lavender,DialogTheme.Ink); close.IsCancel = true;
            close.HorizontalAlignment = HorizontalAlignment.Right; stack.Children.Add(close);
            dialog.Content = Scroll(stack);
            TextScale.Apply(stack,app.State.Options.FontScalePercent); dialog.ShowDialog();
            if (chosen!=null) OpenCalendarItem(chosen);
        }
    }
}
