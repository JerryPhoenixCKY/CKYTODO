using System;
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
            for (int i = 0; i < sections.Children.Count; i++) {
                var tab = (Button)sections.Children[i];
                tab.Background = i == selected ? DialogTheme.Purple : Brushes.White;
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

        void Choice<T>(string label, string help, T[] values, string[] labels, Func<AppOptions, T> read, Action<AppOptions, T> write)
        {
            var row = new Grid { Margin = new Thickness(0, 0, 0, 10) };
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1.3, GridUnitType.Star) });
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            var caption = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 2, 10, 2) };
            caption.Children.Add(new TextBlock { Text = label, Foreground = DialogTheme.Ink, TextWrapping = TextWrapping.Wrap, FontWeight = FontWeights.SemiBold });
            if (!String.IsNullOrEmpty(help)) caption.Children.Add(new TextBlock { Text = help, Foreground = DialogTheme.Muted, FontSize = 12, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 2, 0, 0) });
            var box = new ComboBox { ItemsSource = labels, SelectedIndex = Array.IndexOf(values, read(app.State.Options)), Height = 34, VerticalAlignment = VerticalAlignment.Center,
                Style = DialogTheme.Style("Choice"), ItemContainerStyle = DialogTheme.Style("ChoiceItem"), Background = Brushes.White, Foreground = DialogTheme.Ink, BorderBrush = DialogTheme.Line };
            box.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
            VirtualizingPanel.SetIsVirtualizing(box, true);
            VirtualizingPanel.SetVirtualizationMode(box, VirtualizationMode.Recycling);
            AutomationProperties.SetName(box, label); AutomationProperties.SetHelpText(box, help);
            bool updating = false;
            box.SelectionChanged += delegate {
                int i = box.SelectedIndex;
                if (updating || i < 0 || i >= values.Length) return;
                updating = true;
                try {
                    if (app.UpdateOptions(o => write(o, values[i]))) Report("更改已保存");
                    box.SelectedIndex = Array.IndexOf(values, read(app.State.Options));
                } finally { updating = false; }
            };
            row.Children.Add(caption); Grid.SetColumn(box, 1); row.Children.Add(box); body.Children.Add(row);
        }
    }
}
