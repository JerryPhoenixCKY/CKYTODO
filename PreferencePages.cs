using System;
using System.Collections.ObjectModel;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dayfold
{
    public sealed partial class Preferences
    {
        void MakeSections()
        {
            var names = new[] { UiLang.Pick("工作区", "Workspace"), UiLang.Pick("任务与提醒", "Tasks & alerts"), UiLang.Pick("桌面与启动", "Desktop"), UiLang.Pick("数据与字体", "Data & font"), UiLang.Pick("个性化", "Personalize"), UiLang.Pick("语音与 AI", "Voice & AI"), UiLang.Pick("回收站", "Trash") };
            sectionPicker.Style = DialogTheme.Style("Choice");
            sectionPicker.ItemContainerStyle = DialogTheme.Style("ChoiceItem");
            AutomationProperties.SetName(sectionPicker, UiLang.Pick("设置页面", "Settings page"));
            sectionPicker.ItemsSource = names;
            for (int i = 0; i < names.Length; i++) {
                int page = i;
                var tab = Button(names[i], () => SelectSection(page, pages[page]));
                tab.FontFamily = Brand.Mono;
                if (UiLang.En) {
                    tab.FontSize = 12;
                    tab.Padding = new Thickness(4, 4, 4, 4);
                    tab.Margin = new Thickness(0, 0, 6, 6);
                }
                sections.Children.Add(tab);
            }
            SelectSection(section, pages[section]);
        }

        void SelectSection(int selected, Action draw)
        {
            section = selected;
            StopTrashClock();
            sectionPicker.SelectedIndex = selected;
            selectedLanguage = null;
            selectedSwatch = null;
            syncWidgetOptions = null;
            status.Visibility = Visibility.Collapsed;
            voiceForm = null;
            saveVoice.Visibility = Visibility.Collapsed;
            close.Background = DialogTheme.Purple;
            close.Foreground = DialogTheme.OnAccent;
            for (int i = 0; i < sections.Children.Count; i++) {
                var tab = (Button)sections.Children[i];
                tab.Background = i == selected ? DialogTheme.Purple : DialogTheme.Surface;
                tab.Foreground = i == selected ? DialogTheme.OnAccent : DialogTheme.Link;
                tab.FontWeight = i == selected ? FontWeights.Bold : Brand.MonoWeight;
                AutomationProperties.SetItemStatus(tab, i == selected ? UiLang.Pick("当前页", "Current page") : "");
            }
            body.Children.Clear();
            draw();
            scroll.ScrollToTop();
        }

        void Workspace()
        {
            Heading(UiLang.Pick("主窗口", "Main window"));
            LanguageChoice();
            var sizes = AppOptions.FontScaleChoices.ToArray();
            Choice(UiLang.Pick("字体大小", "Text size"), UiLang.Traditional ? "預設 100%。小組件字號請至「個人化」調整。" :
                UiLang.Pick("默认 100%。小组件字号可在「个性化」中单独调整。", "Default is 100%. Set a separate widget size under Personalize."),
                sizes, sizes.Select(p => p + "%").ToArray(), o => o.FontScalePercent, (o, v) => o.FontScalePercent = v);
            Choice(UiLang.Pick("启动时打开", "Start page"), UiLang.Pick("下次启动应用时生效。", "Applies the next time you open the app."), new[] { "today", "upcoming", "important", "all", "completed", "calendar" },
                new[] { UiLang.Pick("今天", "Today"), UiLang.Pick("即将截止", "Next 7 days"), UiLang.Pick("重要", "Important"), UiLang.Pick("全部任务", "All tasks"), UiLang.Pick("已完成", "Completed"), UiLang.Pick("日历", "Calendar") }, o => o.StartView, (o, v) => o.StartView = v);
            Choice(UiLang.Pick("默认任务排序", "Default task order"), "", new[] { "due", "priority", "created" }, new[] { UiLang.Pick("截止日期", "Due date"), UiLang.Pick("重要程度", "Priority"), UiLang.Pick("创建时间", "Date created") }, o => o.TaskSort, (o, v) => o.TaskSort = v);
            Toggle(UiLang.Pick("紧凑任务行", "Compact task rows"), UiLang.Pick("缩小任务行间距，在同一屏显示更多事项。", "Show more tasks by reducing the space between rows."), o => o.CompactRows, (o, v) => o.CompactRows = v);
            Heading(UiLang.Pick("日历", "Calendar"));
            Choice(UiLang.Pick("日历视图", "Calendar view"), UiLang.Pick("与日历页面的选择同步。", "Matches the view selected in Calendar."),
                new[] { "month", "week", "day" }, new[] { UiLang.Pick("月", "Month"), UiLang.Pick("周", "Week"), UiLang.Pick("日", "Day") },
                o => o.CalendarView, (o, v) => o.CalendarView = v);
            Choice(UiLang.Pick("每周第一天", "First day of the week"), "", new[] { false, true }, new[] { UiLang.Pick("星期一", "Monday"), UiLang.Pick("星期日", "Sunday") }, o => o.SundayFirst, (o, v) => o.SundayFirst = v);
            Toggle(UiLang.Pick("在日历显示已完成任务", "Show completed tasks"), "", o => o.CalendarCompleted, (o, v) => o.CalendarCompleted = v);
            Toggle(UiLang.Pick("在日历显示清单截止日期", "Show list deadlines"), "", o => o.CalendarListDeadlines, (o, v) => o.CalendarListDeadlines = v);
        }

        void Tasks()
        {
            Heading(UiLang.Pick("新任务默认值", "New task defaults"));
            var lists = app.State.Lists;
            Choice(UiLang.Pick("默认清单", "Default list"), UiLang.Pick("从某个清单中新建时，使用当前清单。", "Tasks created inside a list stay in that list."), lists.Select(l => l.Id).ToArray(),
                lists.Select(UiLang.ListName).ToArray(), o => o.DefaultListId, (o, v) => o.DefaultListId = v);
            Choice(UiLang.Pick("默认重要程度", "Default priority"), "", new[] { 0, 1, 2 }, new[] { UiLang.Pick("普通", "Normal"), UiLang.Pick("重要", "Important"), UiLang.Pick("紧急", "Urgent") }, o => o.DefaultPriority, (o, v) => o.DefaultPriority = v);
            Choice(UiLang.Pick("默认截止日期", "Default due date"), UiLang.Pick("从日历新建时，使用选中的日期。", "Tasks created in Calendar use the selected date."), new[] { "none", "today", "tomorrow", "week" },
                new[] { UiLang.Pick("不设日期", "No date"), UiLang.Pick("今天", "Today"), UiLang.Pick("明天", "Tomorrow"), UiLang.Pick("7 天后", "In 7 days") }, o => o.DefaultDue, (o, v) => o.DefaultDue = v);
            Choice(UiLang.Pick("默认提醒", "Default reminder"), UiLang.Pick("适用于有截止日期的新任务。", "For new tasks with a due date."), AppOptions.ReminderChoices.ToArray(),
                new[] { UiLang.Pick("不提醒", "None"), UiLang.Pick("截止时", "When due"), UiLang.Pick("提前 5 分钟", "5 minutes before"), UiLang.Pick("提前 10 分钟", "10 minutes before"), UiLang.Pick("提前 15 分钟", "15 minutes before"), UiLang.Pick("提前 30 分钟", "30 minutes before"), UiLang.Pick("提前 1 小时", "1 hour before"), UiLang.Pick("提前 1 天", "1 day before") }, o => o.DefaultReminder, (o, v) => o.DefaultReminder = v);
            Heading(UiLang.Pick("提醒", "Reminders"));
            Toggle(UiLang.Pick("启用任务提醒", "Enable task reminders"), UiLang.Pick("重新开启后，应用会检查尚未发送的提醒。", "When turned back on, CKYTODO checks for missed reminders."), o => o.RemindersEnabled, (o, v) => o.RemindersEnabled = v);
            var hours = Enumerable.Range(0, 24).ToArray();
            Choice(UiLang.Pick("全天任务提醒基准", "All-day reminder time"), UiLang.Pick("提前量以当天所选时刻计算。", "Early reminders count back from this time."), hours, hours.Select(h => h.ToString("00") + ":00").ToArray(), o => o.AllDayReminderHour, (o, v) => o.AllDayReminderHour = v);
        }

        void WidgetChoices()
        {
            Detail(UiLang.Pick("宽高使用 Windows 逻辑像素（DIP），会按显示器的缩放比例换算。也可拖动小组件右下角调整尺寸，字号保持当前设置。", "Sizes use device-independent pixels (DIPs). You can also drag the bottom-right corner to resize the widget without changing the text size."));
            Func<int, string> sizeLabel = n => n == 0 ? UiLang.Pick("自动", "Auto") : n + " DIP";
            int[] widths = { 0, AppOptions.MinWidgetWidth, 260, 320, 360, 420, 520, 680, 840, 1200, AppOptions.MaxWidgetWidth };
            int[] heights = { 0, AppOptions.MinWidgetHeight, 220, 300, 360, 420, 520, 680, 900, 1100, AppOptions.MaxWidgetHeight };
            var syncWidth = Choice(UiLang.Pick("小组件宽度", "Widget width"), "", widths, widths.Select(sizeLabel).ToArray(),
                o => o.WidgetWidthDip, (o, v) => o.WidgetWidthDip = v, sizeLabel);
            var syncHeight = Choice(UiLang.Pick("小组件高度", "Widget height"), "", heights, heights.Select(sizeLabel).ToArray(),
                o => o.WidgetHeightDip, (o, v) => o.WidgetHeightDip = v, sizeLabel);
            var reset = Button(UiLang.Pick("恢复自动大小", "Reset widget size"), delegate {
                if (app.State.Options.WidgetWidthDip == 0 && app.State.Options.WidgetHeightDip == 0) return;
                if (app.UpdateOptions(o => { o.WidgetWidthDip = 0; o.WidgetHeightDip = 0; })) Report(UiLang.Pick("小组件已恢复自动大小", "Widget size reset"));
            });
            reset.HorizontalAlignment = HorizontalAlignment.Left;
            AutomationProperties.SetName(reset, UiLang.Pick("恢复自动大小", "Reset widget size"));
            group.Children.Add(reset);
            var rows = Enumerable.Range(1, 10).ToArray();
            Choice(UiLang.Pick("最多显示事项", "Maximum items"), "", rows, rows.Select(n => UiLang.En ? UiLang.Count(n, "item", "items") : n + UiLang.Zh(" 项")).ToArray(), o => o.WidgetRows, (o, v) => o.WidgetRows = v);
            Choice(UiLang.Pick("显示日期范围", "Date range"), UiLang.Pick("接下来 7 天包含今天。", "The next 7 days include today."), new[] { "all", "today", "week" }, new[] { UiLang.Pick("全部日期", "All dates"), UiLang.Pick("仅今天", "Today only"), UiLang.Pick("接下来 7 天", "Next 7 days") },
                o => o.WidgetScope, (o, v) => o.WidgetScope = v);
            Toggle(UiLang.Pick("仅显示重要和紧急任务", "Only show important and urgent tasks"), UiLang.Pick("清单没有重要程度，启用后只显示任务。", "This hides list deadlines because lists have no priority."), o => o.WidgetImportantOnly, (o, v) => o.WidgetImportantOnly = v);
            Toggle(UiLang.Pick("显示清单截止日期", "Show list deadlines"), "", o => o.WidgetListDeadlines, (o, v) => o.WidgetListDeadlines = v);
            Detail(UiLang.Pick("在小组件中长按任务名称，上下拖动即可调整显示顺序。主窗口的排序保持不变。",
                "Hold a title on the widget and drag it up or down. This only changes the widget order."));
            var resetOrder = Button(UiLang.Pick("恢复按截止时间排序", "Reset to due date order"), delegate {
                if (app.State.Options.WidgetOrder.Length == 0) return;
                if (app.UpdateOptions(o => o.WidgetOrder = new string[0]))
                    Report(UiLang.Pick("小组件已按截止时间排序", "Widget sorted by due date"));
            });
            resetOrder.HorizontalAlignment = HorizontalAlignment.Left;
            group.Children.Add(resetOrder);
            syncWidgetOptions = delegate {
                syncWidth(); syncHeight();
                resetOrder.IsEnabled = app.State.Options.WidgetOrder.Length > 0;
            };
            syncWidgetOptions();
        }

        void LanguageChoice()
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 12) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Auto) });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var caption = new TextBlock { Text = UiLang.Pick("界面语言 / Language", "Language"),
                VerticalAlignment = VerticalAlignment.Center, FontWeight = FontWeights.SemiBold,
                Foreground = DialogTheme.Ink, TextWrapping = TextWrapping.Wrap };
            row.Children.Add(caption);
            var buttons = new System.Windows.Controls.Primitives.UniformGrid { Columns = 3 };
            Grid.SetColumn(buttons, 1);
            row.Children.Add(buttons);
            foreach (string code in new[] { "zh", UiLang.Hant, "en" })
            {
                bool active = displayedLanguage == code;
                string label = code == "en" ? "English" : code == UiLang.Hant ? "繁體中文" : "简体中文";
                var button = DialogTheme.Button(label,
                    active ? DialogTheme.Purple : DialogTheme.Surface, active ? DialogTheme.Ink : DialogTheme.Link);
                if (code == UiLang.Hant) button.FontFamily = Brand.TraditionalFont;
                button.MinWidth = 82;
                button.Height = 34;
                button.Padding = new Thickness(5, 0, 5, 0);
                button.Margin = new Thickness(3);
                AutomationProperties.SetAutomationId(button, "Language-" + code);
                if (active) {
                    selectedLanguage = button;
                    AutomationProperties.SetItemStatus(button, UiLang.Pick("已选择", "Selected"));
                } else {
                    button.Click += delegate {
                        // Rebuild only on a committed change, including a backup restore.
                        if (!app.UpdateOptions(o => o.Language = code)) return;
                        Report(UiLang.En ? "Switched to English" : UiLang.Zh("已切换至") + label);
                        if (selectedLanguage != null) selectedLanguage.Focus();
                    };
                }
                buttons.Children.Add(button);
            }
            row.SizeChanged += delegate {
                bool stacked = row.ActualWidth < 442;
                buttons.Columns = row.ActualWidth < 268 ? 1 : 3;
                Grid.SetColumnSpan(caption, stacked ? 2 : 1);
                Grid.SetColumn(buttons, stacked ? 0 : 1);
                Grid.SetColumnSpan(buttons, stacked ? 2 : 1);
                Grid.SetRow(buttons, stacked ? 1 : 0);
                caption.Margin = new Thickness(0, 0, 0, stacked ? 6 : 0);
            };
            group.Children.Add(row);
        }

        CheckBox Toggle(string label, string help, Func<AppOptions, bool> read, Action<AppOptions, bool> write)
        {
            var check = new CheckBox { IsChecked = read(app.State.Options) };
            Setting(check, label, help);
            check.Click += delegate {
                bool value = check.IsChecked == true;
                if (app.UpdateOptions(o => write(o, value))) Report(UiLang.Pick("更改已保存", "Changes saved"));
                check.IsChecked = read(app.State.Options);
            };
            return check;
        }

        Action Choice<T>(string label, string help, T[] values, string[] labels, Func<AppOptions, T> read, Action<AppOptions, T> write,
            Func<T, string> customLabel = null, CheckBox enabledBy = null)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var caption = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 10, 2) };
            caption.Children.Add(new TextBlock { Text = label, Foreground = DialogTheme.Ink, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold });
            if (!String.IsNullOrEmpty(help)) caption.Children.Add(new TextBlock { Text = help, Foreground = DialogTheme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            var box = new ComboBox { ItemsSource = labels, Height = 34, VerticalAlignment = VerticalAlignment.Center,
                Style = DialogTheme.Style("Choice"), ItemContainerStyle = DialogTheme.Style("ChoiceItem"), Background = DialogTheme.Surface, Foreground = DialogTheme.Ink, BorderBrush = DialogTheme.FieldLine };
            box.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
            VirtualizingPanel.SetIsVirtualizing(box, true);
            VirtualizingPanel.SetVirtualizationMode(box, VirtualizationMode.Recycling);
            AutomationProperties.SetName(box, label); AutomationProperties.SetHelpText(box, help);
            if (enabledBy != null)
                box.SetBinding(IsEnabledProperty, new System.Windows.Data.Binding("IsChecked") { Source = enabledBy });
            var customItems = customLabel == null ? null : new ObservableCollection<string>(labels);
            if (customItems != null) box.ItemsSource = customItems;
            T customValue = default(T);
            bool syncing = false;
            Action sync = delegate {
                syncing = true;
                try {
                    T current = read(app.State.Options);
                    int index = Array.IndexOf(values, current);
                    if (index < 0 && customItems != null) {
                        index = values.Length;
                        if (customItems.Count == index) customItems.Add(customLabel(current));
                        else if (!Object.Equals(customValue, current)) customItems[index] = customLabel(current);
                        customValue = current;
                    }
                    if (box.SelectedIndex != index) box.SelectedIndex = index;
                } finally { syncing = false; }
            };
            sync();
            box.SelectionChanged += delegate {
                int i = box.SelectedIndex;
                if (syncing || i < 0) return;
                T value = i < values.Length ? values[i] : customValue;
                if (!Object.Equals(value, read(app.State.Options)) && app.UpdateOptions(o => write(o, value))) Report(UiLang.Pick("更改已保存", "Changes saved"));
                sync();
            };
            row.Children.Add(caption); Grid.SetColumn(box, 1); row.Children.Add(box); group.Children.Add(row);
            bool stacked = false;
            row.SizeChanged += delegate {
                bool narrow = row.ActualWidth < 310;
                if (narrow == stacked) return;
                stacked = narrow;
                Grid.SetColumnSpan(caption, narrow ? 2 : 1);
                Grid.SetColumnSpan(box, narrow ? 2 : 1);
                Grid.SetColumn(box, narrow ? 0 : 1);
                Grid.SetRow(box, narrow ? 1 : 0);
                caption.Margin = narrow ? new Thickness(0, 1, 0, 5) : new Thickness(0, 2, 10, 2);
            };
            return sync;
        }
    }
}
