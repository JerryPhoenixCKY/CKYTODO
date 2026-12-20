using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace Dayfold
{
    public static partial class Editors
    {
        private static readonly string[] DateFormats = { "yyyy-MM-dd", "yyyy-M-d", "yyyy/MM/dd", "yyyy/M/d", "yyyy.M.d" };
        private static string DateString(DateTime value) { return value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
        private static bool ParseDate(TextBox box, out DateTime date)
        {
            return DateTime.TryParseExact(box.Text.Trim(), DateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out date);
        }

        private static Grid WithHint(TextBox field, string hint)
        {
            Grid wrapper = new Grid();
            var watermark = new TextBlock { Text = hint, Margin = new Thickness(10, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center,
                Foreground = Muted, FontSize = 12, IsHitTestVisible = false };
            Action sync = delegate { watermark.Visibility = field.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
            field.TextChanged += delegate { sync(); };
            sync(); wrapper.Children.Add(field); wrapper.Children.Add(watermark);
            return wrapper;
        }

        private static DockPanel PickerRow(TextBox field, string placeholder, Button trigger, bool date)
        {
            var row = new DockPanel();
            var title = new TextBlock { Text = (string)trigger.Content, Margin = new Thickness(4, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var symbol = new TextBlock { Text = date ? "\uE787" : "\uE823", FontFamily = new FontFamily("Segoe MDL2 Assets"),
                FontSize = 14, VerticalAlignment = VerticalAlignment.Center };
            var label = new StackPanel { Orientation = Orientation.Horizontal };
            label.Children.Add(symbol); label.Children.Add(title);
            trigger.Content = label;
            trigger.ToolTip = AutomationProperties.GetName(trigger);
            trigger.Padding = new Thickness(7, 2, 7, 2);
            trigger.Margin = new Thickness(4, 0, 0, 0);
            DockPanel.SetDock(trigger, Dock.Right);
            row.Children.Add(trigger); row.Children.Add(WithHint(field, placeholder));
            row.SizeChanged += delegate { title.Visibility = row.ActualWidth < (UiLang.En ? 206 : 190) ? Visibility.Collapsed : Visibility.Visible; };
            return row;
        }

        private static FrameworkElement DatePickerRow(TextBox box, string label, DayOfWeek first, int scale)
        {
            var trigger = Action(UiLang.Pick("选日期", "Date"), Tint, DialogTheme.Link);
            AutomationProperties.SetName(trigger, label);
            var calendar = new System.Windows.Controls.Calendar { FirstDayOfWeek = first, Background = DialogTheme.Surface, Foreground = Ink, FontFamily = Brand.Font,
                CalendarItemStyle = DialogTheme.Style("DateGrid"), CalendarButtonStyle = DialogTheme.Style("Period"),
                BorderThickness = new Thickness(0), CalendarDayButtonStyle = DialogTheme.Style("Day"), Language = XmlLanguage.GetLanguage(UiLang.Culture.Name) };
            var frame = new Border { Background = Tint, BorderBrush = DialogTheme.Link, BorderThickness = new Thickness(1,1,1,2),
                Padding = new Thickness(3), CornerRadius = new CornerRadius(3), Child = calendar };
            TextScale.Apply(frame, scale);
            var popup = new Popup { StaysOpen = false, PlacementTarget = box, Placement = PlacementMode.Bottom, Child = frame, AllowsTransparency = true };
            trigger.Click += delegate {
                if (popup.IsOpen) { popup.IsOpen = false; return; }
                DateTime current;
                if (!ParseDate(box, out current)) current = DateTime.Today;
                calendar.DisplayMode = CalendarMode.Month;
                calendar.DisplayDate = current; calendar.SelectedDate = current;
                popup.IsOpen = true; calendar.Focus();
            };
            Action commit = delegate {
                if (calendar.SelectedDate.HasValue) box.Text = DateString(calendar.SelectedDate.Value);
                popup.IsOpen = false; trigger.Focus();
            };
            calendar.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(delegate(object sender, MouseButtonEventArgs e) {
                DependencyObject hit = e.OriginalSource as DependencyObject;
                while (hit is Visual && !(hit is CalendarDayButton)) hit = VisualTreeHelper.GetParent(hit);
                if (hit is CalendarDayButton) calendar.Dispatcher.BeginInvoke(DispatcherPriority.Background, commit);
            }), true);
            calendar.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Enter && calendar.DisplayMode == CalendarMode.Month) { e.Handled = true; commit(); }
                if (e.Key == Key.Escape) { e.Handled = true; popup.IsOpen = false; trigger.Focus(); }
            };
            trigger.Unloaded += delegate { popup.IsOpen = false; };
            return PickerRow(box, UiLang.Pick("年-月-日", "YYYY-MM-DD"), trigger, true);
        }

        private static Button Chip(string name, Action callback)
        {
            var button = Action(name, DialogTheme.Surface, DialogTheme.Link);
            button.Padding = new Thickness(7, 2, 7, 2); button.Margin = new Thickness(0, 1, 4, 2);
            button.FontSize = 12; button.MinHeight = 25;
            AutomationProperties.SetName(button, name);
            button.Click += delegate { callback(); };
            return button;
        }

        private static void SelectChip(Button button, bool selected)
        {
            button.Background = selected ? Accent : DialogTheme.Surface;
            button.Foreground = selected ? DialogTheme.OnAccent : DialogTheme.Link;
            button.FontWeight = selected ? FontWeights.Bold : FontWeights.SemiBold;
            AutomationProperties.SetItemStatus(button, selected ? UiLang.Pick("已选", "Selected") : "");
        }

        private sealed class DueField
        {
            internal readonly Grid Panel = new Grid();
            internal readonly TextBox DateBox, Clock;
            internal bool HasTime { get { return !String.IsNullOrWhiteSpace(Clock.Text); } }
            internal bool HasValidDate { get { DateTime value; return ParseDate(DateBox, out value); } }

            internal DueField(DateTime? initial, bool timed, DayOfWeek firstWeekday, int fontScalePercent)
            {
                DateBox = Input(initial.HasValue ? DateString(initial.Value) : "", UiLang.Pick("截止日期", "Due date"));
                Clock = Input(initial.HasValue && timed ? initial.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : "", UiLang.Pick("截止时间", "Due time"));
                DateBox.ToolTip = UiLang.Pick("输入日期或打开月历选择", "Enter a date or pick one from the calendar");
                Clock.FontFamily = DateBox.FontFamily = Brand.Digits;
                Clock.FontWeight = DateBox.FontWeight = Brand.MonoWeight;
                Clock.ToolTip = UiLang.Pick("输入任意 24 小时时间，也可从时间表选择", "Enter a 24-hour time or pick a time slot");
                var dates = new StackPanel(); var times = new StackPanel();
                dates.Children.Add(DatePickerRow(DateBox, UiLang.Pick("选日期", "Date"), firstWeekday, fontScalePercent));
                times.Children.Add(PickerRow(Clock, UiLang.Pick("全天", "All day"), TimePicker(fontScalePercent), false));
                var dateChips = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
                var today = Chip(UiLang.Pick("今天", "Today"), delegate { DateBox.Text = DateString(DateTime.Today); });
                var tomorrow = Chip(UiLang.Pick("明天", "Tomorrow"), delegate { DateBox.Text = DateString(DateTime.Today.AddDays(1)); });
                var week = Chip(UiLang.Pick("一周后", "In a week"), delegate { DateBox.Text = DateString(DateTime.Today.AddDays(7)); });
                var clear = Chip(UiLang.Pick("清除", "Clear"), delegate { DateBox.Clear(); Clock.Clear(); });
                clear.ToolTip = UiLang.Pick("清除截止日期和时间", "Clear the due date and time");
                foreach(var chip in new[] { today, tomorrow, week, clear }) {
                    if (UiLang.En) chip.Padding = new Thickness(4, 2, 4, 2);
                    dateChips.Children.Add(chip);
                }
                dates.Children.Add(dateChips);
                var timeChips = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
                var allDay = Chip(UiLang.Pick("全天", "All day"), delegate { Clock.Clear(); });
                timeChips.Children.Add(allDay);
                var shortcuts = new List<Button>();
                foreach(string time in new[] { "09:00", "14:00", "18:00" }) {
                    var chip = Chip(time, delegate { SetTime(time); });
                    chip.FontFamily = Brand.Digits;
                    timeChips.Children.Add(chip); shortcuts.Add(chip);
                }
                times.Children.Add(timeChips);
                Action sync = delegate {
                    DateTime value;
                    bool valid = ParseDate(DateBox, out value);
                    SelectChip(today, valid && value == DateTime.Today);
                    SelectChip(tomorrow, valid && value == DateTime.Today.AddDays(1));
                    SelectChip(week, valid && value == DateTime.Today.AddDays(7));
                    SelectChip(allDay, valid && !HasTime);
                    foreach(var chip in shortcuts) SelectChip(chip, (string)chip.Content == Clock.Text);
                    clear.IsEnabled = DateBox.Text.Length > 0 || Clock.Text.Length > 0;
                };
                DateBox.TextChanged += delegate { sync(); }; Clock.TextChanged += delegate { sync(); }; sync();
                Panel.ColumnDefinitions.Add(new ColumnDefinition());
                Panel.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(12) });
                Panel.ColumnDefinitions.Add(new ColumnDefinition());
                Panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Panel.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                Panel.Children.Add(dates); Panel.Children.Add(times);
                Grid.SetColumn(times, 2);
                Panel.SizeChanged += delegate {
                    bool stack = Panel.ActualWidth < 390;
                    Grid.SetColumnSpan(dates, stack ? 3 : 1); Grid.SetColumnSpan(times, stack ? 3 : 1);
                    Grid.SetColumn(times, stack ? 0 : 2); Grid.SetRow(times, stack ? 1 : 0);
                    times.Margin = stack ? new Thickness(0, 7, 0, 0) : new Thickness();
                };
            }

            private void SetTime(string time)
            {
                if (String.IsNullOrWhiteSpace(DateBox.Text)) DateBox.Text = DateString(DateTime.Today);
                Clock.Text = time;
            }

            private Button TimePicker(int scale)
            {
                var trigger = Action(UiLang.Pick("选时间", "Time"), Tint, DialogTheme.Link);
                AutomationProperties.SetName(trigger, UiLang.Pick("选时间", "Time"));
                var grid = new UniformGrid { Columns = 4 };
                var scroll = DialogTheme.VerticalScroll(grid);
                scroll.MaxHeight = 180;
                var frame = new Border { Background = Tint, BorderBrush = DialogTheme.Link, BorderThickness = new Thickness(1,1,1,2), CornerRadius = new CornerRadius(3),
                    Padding = new Thickness(6), Child = scroll };
                KeyboardNavigation.SetTabNavigation(frame, KeyboardNavigationMode.Cycle);
                TextScale.Apply(frame, scale);
                var popup = new Popup { StaysOpen = false, PlacementTarget = Clock, Placement = PlacementMode.Bottom, AllowsTransparency = true, Child = frame };
                // Build the 48 slots on demand so opening or typing in an editor stays lightweight.
                trigger.Click += delegate {
                    if (popup.IsOpen) { popup.IsOpen = false; return; }
                    if (grid.Children.Count == 0) {
                        for (int index = 0; index < 48; index++) {
                            string time = (index / 2).ToString("00") + (index % 2 == 0 ? ":00" : ":30");
                            var button = Chip(time, delegate { SetTime(time); popup.IsOpen = false; trigger.Focus(); });
                            button.FontFamily = Brand.Digits;
                            grid.Children.Add(button);
                        }
                    }
                    DateTime value;
                    bool valid = ParseClock(out value);
                    int selected = valid ? value.Hour * 2 + value.Minute / 30 : 18;
                    for (int i = 0; i < grid.Children.Count; i++) SelectChip((Button)grid.Children[i], valid && value.Minute % 30 == 0 && i == selected);
                    popup.IsOpen = true;
                    var focus = (Button)grid.Children[selected]; focus.Focus(); focus.BringIntoView();
                };
                frame.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                    if (e.Key == Key.Escape) { e.Handled = true; popup.IsOpen = false; trigger.Focus(); }
                };
                trigger.Unloaded += delegate { popup.IsOpen = false; };
                return trigger;
            }

            private bool ParseClock(out DateTime time)
            {
                return DateTime.TryParseExact(Clock.Text.Trim().Replace('：', ':'), new[] { "H:mm", "HH:mm" }, CultureInfo.InvariantCulture,
                    DateTimeStyles.None, out time);
            }

            internal bool Read(EditorDialog dialog, out DateTime? due)
            {
                due = null;
                if (String.IsNullOrWhiteSpace(DateBox.Text))
                    return !HasTime || (dialog != null && dialog.Fail(UiLang.Pick("请先填写截止日期，再设置时间。", "Set a due date before entering a time."), DateBox));
                DateTime date, time;
                if (!ParseDate(DateBox, out date))
                    return dialog != null && dialog.Fail(UiLang.Pick("请输入有效日期，或点击「选日期」打开月历。", "Enter a date in YYYY-MM-DD format or choose one from the calendar."), DateBox);
                if (HasTime) {
                    if (!ParseClock(out time))
                        return dialog != null && dialog.Fail(UiLang.Pick("请按 24 小时制填写时间，例如 09:30 或 18:00。", "Enter a 24-hour time, such as 09:30 or 18:00."), Clock);
                    date = date.Add(time.TimeOfDay);
                }
                due = date; return true;
            }
        }

        private sealed class RecurrenceField
        {
            private static readonly string[] Keys = { "none", "daily", "weekly", "monthly", "yearly" };
            private static readonly string[] Days = { "日", "一", "二", "三", "四", "五", "六" };
            internal readonly ComboBox Frequency;
            internal readonly Border Panel;
            private readonly TextBox interval, until, count;
            private readonly ComboBox monthMode, monthDay, ordinal, weekday, end;
            private readonly Button[] weekButtons = new Button[7];
            private readonly WrapPanel weekRow, monthRow, endRow, preview;
            private readonly FrameworkElement dateEnd;
            private readonly TextBlock unit, previewNote;
            private readonly TodoItem original;
            private readonly DueField due;
            private int weekMask;

            internal RecurrenceField(TodoItem draft, DueField due, DayOfWeek firstDay, int scale)
            {
                original = draft; this.due = due; weekMask = draft.RepeatWeekdays;
                Frequency = Choices(new[] { UiLang.Pick("不重复", "Never"), UiLang.Pick("每天", "Daily"),
                    UiLang.Pick("每周", "Weekly"), UiLang.Pick("每月", "Monthly"), UiLang.Pick("每年", "Yearly") },
                    Math.Max(0, Array.IndexOf(Keys, draft.Repeat)), UiLang.Pick("重复周期", "Repeat"));
                var body = new StackPanel();
                Panel = new Border { Background = Tint, BorderBrush = DialogTheme.FieldLine, BorderThickness = new Thickness(1),
                    CornerRadius = new CornerRadius(4), Margin = new Thickness(0, -5, 0, 15), Child = body };
                var form = new StackPanel { Margin = new Thickness(12, 8, 9, 8) }; body.Children.Add(form);
                var intervalRow = Row(form);
                intervalRow.Children.Add(Label(UiLang.Pick("每隔", "Every")));
                interval = Numeric(Math.Max(1, draft.RepeatInterval), UiLang.Pick("重复间隔", "Repeat interval"), 3); intervalRow.Children.Add(interval);
                unit = Label(""); intervalRow.Children.Add(unit);

                weekRow = Row(form);
                for (int i = 0; i < 7; i++) {
                    int day = ((int)firstDay + i) % 7;
                    var button = Chip(UiLang.En ? UiLang.Culture.DateTimeFormat.GetAbbreviatedDayName((DayOfWeek)day) : UiLang.Zh("周") + Days[day], delegate {
                        int proposed = EffectiveWeekMask() ^ (1 << day);
                        if (proposed != 0) weekMask = proposed;
                        Refresh();
                    });
                    button.MinWidth = 34;
                    weekButtons[day] = button; weekRow.Children.Add(button);
                }
                monthRow = Row(form);
                monthMode = InlineChoice(new[] { UiLang.Pick("按日期", "By date"), UiLang.Pick("按星期", "By weekday") },
                    draft.RepeatOrdinal == 0 ? 0 : 1, UiLang.Pick("月份规则", "Monthly rule"), UiLang.En ? 131 : 92);
                monthRow.Children.Add(monthMode);
                monthDay = InlineChoice(new[] { UiLang.Pick("同截止日", "Due day") }.Concat(Enumerable.Range(1,31).Select(d => UiLang.En ? "Day " + d : d + " 日")),
                    draft.RepeatMonthDay, UiLang.Pick("每月日期", "Day of month"), 111);
                monthRow.Children.Add(monthDay);
                ordinal = InlineChoice(new[] { UiLang.Pick("第一个", "First"), UiLang.Pick("第二个", "Second"),
                    UiLang.Pick("第三个", "Third"), UiLang.Pick("第四个", "Fourth"), UiLang.Pick("最后一个", "Last") },
                    draft.RepeatOrdinal == -1 ? 4 : Math.Max(0, draft.RepeatOrdinal-1), UiLang.Pick("周次", "Week of month"), UiLang.En ? 105 : 90);
                weekday = InlineChoice(Enumerable.Range(0,7).Select(i => UiLang.En ? UiLang.Culture.DateTimeFormat.GetDayName((DayOfWeek)i) : "星期" + Days[i]),
                    draft.RepeatOrdinal != 0 ? draft.RepeatWeekday : (int)(draft.Due ?? DateTime.Today).DayOfWeek, UiLang.Pick("月份星期", "Day of week"), UiLang.En ? 123 : 87);
                monthRow.Children.Add(ordinal); monthRow.Children.Add(weekday);

                endRow = Row(form);
                endRow.Children.Add(Label(UiLang.Pick("结束", "Ends")));
                end = InlineChoice(new[] { UiLang.Pick("永不结束", "Never"), UiLang.Pick("截至日期", "On date"), UiLang.Pick("指定次数", "After") },
                    !String.IsNullOrWhiteSpace(draft.RepeatUntil) ? 1 : draft.RepeatCount > 0 ? 2 : 0, UiLang.Pick("结束条件", "End rule"), 109);
                endRow.Children.Add(end);
                until = Input(draft.RepeatUntil, UiLang.Pick("重复结束日期", "Repeat end date"));
                until.FontFamily = Brand.Digits;
                until.FontWeight = Brand.MonoWeight;
                dateEnd = DatePickerRow(until, UiLang.Pick("选择重复结束日期", "Choose repeat end date"), firstDay, scale);
                dateEnd.Width = 176;
                endRow.Children.Add(dateEnd);
                endRow.SizeChanged += delegate { dateEnd.Width = Math.Min(176, Math.Max(1, endRow.ActualWidth)); };
                count = Numeric(draft.RepeatCount > 0 ? draft.RepeatCount : 5, UiLang.Pick("重复次数", "Occurrence count"), 4);
                var countRow = new WrapPanel(); countRow.Children.Add(count); countRow.Children.Add(Label(UiLang.Pick("次（含首期）", "times (including the first)"))); endRow.Children.Add(countRow);

                var result = new StackPanel { Margin = new Thickness(11, 7, 10, 8) };
                var previewBand = new Border { Background = DialogTheme.Selected, BorderBrush = DialogTheme.FieldLine, BorderThickness = new Thickness(0,1,0,0),
                    CornerRadius = new CornerRadius(0, 0, 3, 3), Child = result };
                body.Children.Add(previewBand);
                result.Children.Add(new TextBlock { Text = UiLang.Pick("近期安排", "Upcoming dates"), FontSize = 12, FontWeight = FontWeights.Bold, Foreground = DialogTheme.Link });
                preview = new WrapPanel { Margin = new Thickness(0, 5, 0, 0) };
                AutomationProperties.SetAutomationId(preview, "RecurrencePreview"); result.Children.Add(preview);
                previewNote = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = Muted, FontSize = 11, Margin = new Thickness(0, 3, 0, 0) };
                result.Children.Add(previewNote);
                foreach(var choice in new[] { Frequency, monthMode, monthDay, ordinal, weekday, end })
                    choice.SelectionChanged += delegate { Refresh(); };
                foreach(var box in new[] { interval, due.DateBox, due.Clock, until, count })
                    box.TextChanged += delegate { Refresh(); };
                Refresh();
            }

            internal void Apply(TodoItem rule)
            {
                Frequency.SelectedIndex = 0;
                interval.Text = rule.RepeatInterval.ToString(CultureInfo.InvariantCulture);
                weekMask = rule.RepeatWeekdays;
                monthMode.SelectedIndex = rule.RepeatOrdinal == 0 ? 0 : 1;
                monthDay.SelectedIndex = rule.RepeatMonthDay;
                ordinal.SelectedIndex = rule.RepeatOrdinal == -1 ? 4 : Math.Max(0, rule.RepeatOrdinal - 1);
                weekday.SelectedIndex = rule.RepeatWeekday;
                until.Text = rule.RepeatUntil ?? "";
                count.Text = rule.RepeatCount == 0 ? "5" : rule.RepeatCount.ToString(CultureInfo.InvariantCulture);
                end.SelectedIndex = rule.RepeatUntil != null ? 1 : rule.RepeatCount > 0 ? 2 : 0;
                Frequency.SelectedIndex = Array.IndexOf(Keys, rule.Repeat);
            }

            private static WrapPanel Row(StackPanel panel)
            {
                var row = new WrapPanel { Margin = new Thickness(0, 2, 0, 2) }; panel.Children.Add(row); return row;
            }

            private static TextBlock Label(string text)
            {
                return new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, Foreground = Muted, FontSize = 12, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(0, 0, 8, 0) };
            }

            private static ComboBox InlineChoice(IEnumerable<string> choices, int selected, string name, int width)
            {
                var field = Choices(choices, selected, name);
                field.MinHeight = 30; field.Width = width; field.Margin = new Thickness(0, 1, 5, 1); return field;
            }

            private static TextBox Numeric(int value, string name, int digits)
            {
                var field = Input(value.ToString(CultureInfo.InvariantCulture), name);
                field.FontFamily = Brand.Digits;
                field.FontWeight = Brand.MonoWeight;
                field.MaxLength = digits; field.Width = digits == 3 ? 55 : 66; field.MinHeight = 30;
                field.TextAlignment = TextAlignment.Center; field.Margin = new Thickness(0, 1, 6, 1);
                return field;
            }

            private int EffectiveWeekMask()
            {
                DateTime day;
                return weekMask != 0 ? weekMask : 1 << (int)(ParseDate(due.DateBox, out day) ? day.DayOfWeek : DateTime.Today.DayOfWeek);
            }

            private void Refresh()
            {
                int frequency = Frequency.SelectedIndex;
                Panel.Visibility = frequency > 0 ? Visibility.Visible : Visibility.Collapsed;
                if (frequency <= 0) return;
                bool monthly = frequency >= 3;
                weekRow.Visibility = frequency == 2 ? Visibility.Visible : Visibility.Collapsed;
                monthRow.Visibility = monthly ? Visibility.Visible : Visibility.Collapsed;
                monthDay.Visibility = monthMode.SelectedIndex == 0 ? Visibility.Visible : Visibility.Collapsed;
                ordinal.Visibility = weekday.Visibility = monthMode.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
                dateEnd.Visibility = end.SelectedIndex == 1 ? Visibility.Visible : Visibility.Collapsed;
                ((FrameworkElement)count.Parent).Visibility = end.SelectedIndex == 2 ? Visibility.Visible : Visibility.Collapsed;
                int mask = EffectiveWeekMask();
                for(int i = 0; i < weekButtons.Length; i++) SelectChip(weekButtons[i], (mask & (1 << i)) != 0);
                unit.Text = UiLang.En ? new[] { "", "day", "week", "month", "year" }[frequency] + (interval.Text.Trim() == "1" ? "" : "s") :
                    new[] { "", "天", UiLang.Zh("周"), UiLang.Zh("个月"), "年" }[frequency];
                DateTime date;
                if (frequency == 4 && ParseDate(due.DateBox, out date)) unit.Text += " · " + (UiLang.En ? date.ToString("MMM", UiLang.Culture) : date.Month + " 月");
                preview.Children.Clear();
                DateTime? anchor;
                if (!due.Read(null, out anchor) || !anchor.HasValue) {
                    previewNote.Text = UiLang.Pick("填写有效的截止日期与时间后，可预览重复安排。", "Enter a valid due date and time to preview upcoming dates."); return;
                }
                var rule = new TodoItem { Due = anchor, HasDueTime = due.HasTime };
                if (!Read(rule, anchor, null)) return;
                TaskRecurrence.Reconcile(rule, original, original);
                var dates = TaskRecurrence.Preview(rule, 3);
                foreach(DateTime entry in dates) {
                    bool sameYear = entry.Year == anchor.Value.Year;
                    string label = UiLang.En ? entry.ToString(sameYear ? "ddd, MMM d" : "ddd, MMM d, yyyy", UiLang.Culture) :
                        entry.ToString(sameYear ? "M/d" : "yyyy/M/d", CultureInfo.InvariantCulture) + " " + UiLang.Zh("周") + Days[(int)entry.DayOfWeek];
                    if (due.HasTime) label += entry.ToString(" HH:mm", CultureInfo.InvariantCulture);
                    var chipText = new TextBlock { Text = label, FontFamily = Brand.Digits, FontWeight = Brand.MonoWeight, Foreground = Ink, FontSize = 12 };
                    preview.Children.Add(new Border { Background = DialogTheme.Surface, BorderBrush = DialogTheme.FieldLine, BorderThickness = new Thickness(1),
                        CornerRadius = new CornerRadius(2), Padding = new Thickness(6,3,6,3), Margin = new Thickness(0,0,4,3), Child = chipText });
                }
                previewNote.Text = dates.Count == 1 ? UiLang.Pick("本次是这一周期的最后一期。", "This is the last occurrence.") : UiLang.Pick("含本次截止日期，完成任务后生成下一期。", "Includes this due date. Completing the task creates the next one.");
            }

            private bool Invalid(string message, Control field, EditorDialog dialog)
            {
                if (dialog != null) return dialog.Fail(message, field);
                previewNote.Text = message; return false;
            }

            // Only active controls are part of the draft. Reading raw values also
            // protects unfinished input without triggering validation on close.
            internal object Snapshot()
            {
                int frequency = Frequency.SelectedIndex;
                if (frequency == 0) return null;
                bool byDay = frequency >= 3 && monthMode.SelectedIndex == 0;
                bool byWeekday = frequency >= 3 && !byDay;
                return new {
                    frequency, interval = interval.Text, week = frequency == 2 ? EffectiveWeekMask() : 0,
                    day = byDay ? monthDay.SelectedIndex : -1, ordinal = byWeekday ? ordinal.SelectedIndex : -1,
                    weekday = byWeekday ? weekday.SelectedIndex : -1, end = end.SelectedIndex,
                    limit = end.SelectedIndex == 1 ? until.Text : end.SelectedIndex == 2 ? count.Text : ""
                };
            }

            internal bool Read(TodoItem target, DateTime? anchor, EditorDialog dialog)
            {
                int frequency = Frequency.SelectedIndex;
                if (frequency < 0) return Invalid(UiLang.Pick("请选择重复周期。", "Choose a repeat frequency."), Frequency, dialog);
                int every = 1, limit = 0;
                string endDate = null;
                if (frequency > 0) {
                    if (!Int32.TryParse(interval.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out every) || every < 1 || every > 999)
                        return Invalid(UiLang.Pick("重复间隔须为 1 至 999 的整数。", "Enter an interval from 1 to 999."), interval, dialog);
                    if (end.SelectedIndex == 1) {
                        DateTime last;
                        if (!ParseDate(until, out last)) return Invalid(UiLang.Pick("请选择有效的重复结束日期。", "Choose a valid repeat end date."), until, dialog);
                        if (anchor.HasValue && last < anchor.Value.Date) return Invalid(UiLang.Pick("结束日期须在本次截止日期当天或之后。", "The end date must be on or after the due date."), until, dialog);
                        endDate = DateString(last);
                    }
                    if (end.SelectedIndex == 2 &&
                        (!Int32.TryParse(count.Text.Trim(), NumberStyles.None, CultureInfo.InvariantCulture, out limit) || limit < 1 || limit > 9999))
                        return Invalid(UiLang.Pick("重复总次数须为 1 至 9999 的整数，包含首期。", "Enter 1 to 9,999 occurrences, including the first."), count, dialog);
                }
                bool byWeekday = frequency >= 3 && monthMode.SelectedIndex == 1;
                target.Repeat = Keys[frequency]; target.RepeatInterval = every;
                target.RepeatWeekdays = frequency == 2 ? weekMask : 0;
                target.RepeatMonthDay = frequency >= 3 && !byWeekday ? monthDay.SelectedIndex : 0;
                target.RepeatOrdinal = byWeekday ? (ordinal.SelectedIndex == 4 ? -1 : ordinal.SelectedIndex + 1) : 0;
                target.RepeatWeekday = byWeekday ? weekday.SelectedIndex : 0;
                target.RepeatCount = limit; target.RepeatUntil = endDate; return true;
            }
        }
    }
}
