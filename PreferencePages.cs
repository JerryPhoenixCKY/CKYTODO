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
            var names = new[] { "工作区", "任务与提醒", "桌面与启动", "数据与字体" };
            Action[] pages = { Workspace, Tasks, Desktop, Data };
            for (int i = 0; i < names.Length; i++) {
                int page = i;
                sections.Children.Add(Button(names[i], () => SelectSection(page, pages[page])));
            }
            SelectSection(0, Workspace);
        }

        void SelectSection(int selected, Action draw)
        {
            syncWidgetSize = null;
            for (int i = 0; i < sections.Children.Count; i++) {
                var tab = (Button)sections.Children[i];
                tab.Background = i == selected ? DialogTheme.Lavender : Brushes.Transparent;
                tab.Foreground = i == selected ? DialogTheme.Link : DialogTheme.Muted;
                tab.BorderBrush = i == selected ? DialogTheme.Purple : Brushes.Transparent;
                tab.FontWeight = i == selected ? FontWeights.Bold : FontWeights.Normal;
                AutomationProperties.SetItemStatus(tab, i == selected ? "当前页" : "");
            }
            body.Children.Clear();
            draw();
            scroll.ScrollToTop();
        }

        void Workspace()
        {
            Heading("主窗口");
            var sizes = AppOptions.FontScaleChoices.ToArray();
            Choice("字体大小", "立即调整主窗口、编辑器、设置和桌面小组件。默认 100%。",
                sizes, sizes.Select(p => p + "%").ToArray(), o => o.FontScalePercent, (o, v) => o.FontScalePercent = v);
            Choice("启动时打开", "下次启动应用时生效。", new[] { "today", "upcoming", "important", "all", "completed", "calendar" },
                new[] { "今天", "即将截止", "重要", "全部任务", "已完成", "日历" }, o => o.StartView, (o, v) => o.StartView = v);
            Choice("默认任务排序", "", new[] { "due", "priority", "created" }, new[] { "截止日期", "重要程度", "创建时间" }, o => o.TaskSort, (o, v) => o.TaskSort = v);
            Toggle("紧凑任务行", "缩小任务行间距，在同一屏显示更多事项。", o => o.CompactRows, (o, v) => o.CompactRows = v);
            Heading("日历");
            Choice("每周第一天", "", new[] { false, true }, new[] { "星期一", "星期日" }, o => o.SundayFirst, (o, v) => o.SundayFirst = v);
            Toggle("在日历显示已完成任务", "", o => o.CalendarCompleted, (o, v) => o.CalendarCompleted = v);
            Toggle("在日历显示清单截止日期", "", o => o.CalendarListDeadlines, (o, v) => o.CalendarListDeadlines = v);
        }

        void Tasks()
        {
            Heading("新任务默认值");
            var lists = app.State.Lists;
            Choice("默认清单", "从某个清单中新建时，使用当前清单。", lists.Select(l => l.Id).ToArray(),
                lists.Select(l => l.Title).ToArray(), o => o.DefaultListId, (o, v) => o.DefaultListId = v);
            Choice("默认重要程度", "", new[] { 0, 1, 2 }, new[] { "普通", "重要", "紧急" }, o => o.DefaultPriority, (o, v) => o.DefaultPriority = v);
            Choice("默认截止日期", "从日历新建时，使用选中的日期。", new[] { "none", "today", "tomorrow", "week" },
                new[] { "不设日期", "今天", "明天", "7 天后" }, o => o.DefaultDue, (o, v) => o.DefaultDue = v);
            Choice("默认提醒", "适用于有截止日期的新任务。", AppOptions.ReminderChoices.ToArray(),
                new[] { "不提醒", "截止时", "提前 5 分钟", "提前 10 分钟", "提前 15 分钟", "提前 30 分钟", "提前 1 小时", "提前 1 天" }, o => o.DefaultReminder, (o, v) => o.DefaultReminder = v);
            Heading("提醒");
            Toggle("启用任务提醒", "重新开启后，应用会检查尚未发送的提醒。", o => o.RemindersEnabled, (o, v) => o.RemindersEnabled = v);
            var hours = Enumerable.Range(0, 24).ToArray();
            Choice("全天任务提醒基准", "提前量以当天所选时刻计算。", hours, hours.Select(h => h.ToString("00") + ":00").ToArray(), o => o.AllDayReminderHour, (o, v) => o.AllDayReminderHour = v);
        }

        void WidgetChoices()
        {
            Detail("宽高使用 Windows 逻辑像素（DIP），会按显示器的缩放比例换算。也可拖动小组件右下角调整尺寸，字号保持当前设置。");
            Func<int, string> sizeLabel = n => n == 0 ? "自动" : n + " DIP";
            int[] widths = { 0, AppOptions.MinWidgetWidth, 260, 320, 360, 420, 520, 680, 840, 1200, AppOptions.MaxWidgetWidth };
            int[] heights = { 0, AppOptions.MinWidgetHeight, 220, 300, 360, 420, 520, 680, 900, 1100, AppOptions.MaxWidgetHeight };
            var syncWidth = Choice("小组件宽度", "", widths, widths.Select(sizeLabel).ToArray(),
                o => o.WidgetWidthDip, (o, v) => o.WidgetWidthDip = v, sizeLabel);
            var syncHeight = Choice("小组件高度", "", heights, heights.Select(sizeLabel).ToArray(),
                o => o.WidgetHeightDip, (o, v) => o.WidgetHeightDip = v, sizeLabel);
            syncWidgetSize = delegate { syncWidth(); syncHeight(); };
            var reset = Button("恢复自动大小", delegate {
                if (app.State.Options.WidgetWidthDip == 0 && app.State.Options.WidgetHeightDip == 0) return;
                if (app.UpdateOptions(o => { o.WidgetWidthDip = 0; o.WidgetHeightDip = 0; })) Report("小组件已恢复自动大小");
            });
            reset.HorizontalAlignment = HorizontalAlignment.Left;
            AutomationProperties.SetName(reset, "恢复自动大小");
            group.Children.Add(reset);
            var rows = Enumerable.Range(1, 10).ToArray();
            Choice("最多显示事项", "", rows, rows.Select(n => n + " 项").ToArray(), o => o.WidgetRows, (o, v) => o.WidgetRows = v);
            Choice("显示日期范围", "接下来 7 天包含今天。", new[] { "all", "today", "week" }, new[] { "全部日期", "仅今天", "接下来 7 天" },
                o => o.WidgetScope, (o, v) => o.WidgetScope = v);
            Toggle("仅显示重要和紧急任务", "清单没有重要程度，启用后只显示任务。", o => o.WidgetImportantOnly, (o, v) => o.WidgetImportantOnly = v);
            Toggle("显示清单截止日期", "", o => o.WidgetListDeadlines, (o, v) => o.WidgetListDeadlines = v);
        }

        void Toggle(string label, string help, Func<AppOptions, bool> read, Action<AppOptions, bool> write)
        {
            var check = new CheckBox { IsChecked = read(app.State.Options) };
            Setting(check, label, help);
            check.Click += delegate {
                bool value = check.IsChecked == true;
                if (app.UpdateOptions(o => write(o, value))) Report("更改已保存");
                check.IsChecked = read(app.State.Options);
            };
        }

        Action Choice<T>(string label, string help, T[] values, string[] labels, Func<AppOptions, T> read, Action<AppOptions, T> write,
            Func<T, string> customLabel = null)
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
                Style = DialogTheme.Style("Choice"), ItemContainerStyle = DialogTheme.Style("ChoiceItem"), Background = Brushes.White, Foreground = DialogTheme.Ink, BorderBrush = DialogTheme.FieldLine };
            box.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
            VirtualizingPanel.SetIsVirtualizing(box, true);
            VirtualizingPanel.SetVirtualizationMode(box, VirtualizationMode.Recycling);
            AutomationProperties.SetName(box, label); AutomationProperties.SetHelpText(box, help);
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
                if (!Object.Equals(value, read(app.State.Options)) && app.UpdateOptions(o => write(o, value))) Report("更改已保存");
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
