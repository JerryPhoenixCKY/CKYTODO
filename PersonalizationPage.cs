using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;

namespace Dayfold
{
    public sealed partial class Preferences
    {
        Button selectedSwatch;

        void Personalize()
        {
            Heading(UiLang.Pick("主题色", "Color theme"));
            var colors = new UniformGrid { Columns = 3, Margin = new Thickness(-3, 0, -3, 6) };
            foreach (var choice in Personalization.Choices) colors.Children.Add(ColorButton(choice));
            colors.SizeChanged += delegate { colors.Columns = colors.ActualWidth < (UiLang.En ? 414 : 330) ? 2 : 3; };
            group.Children.Add(colors);
            Toggle(UiLang.Pick("减少动态效果", "Reduce motion"), UiLang.Pick("保留悬停提示，关闭按钮的浮起和按压动画。", "Keep hover feedback without moving buttons."),
                o => o.ReduceMotion, (o, v) => o.ReduceMotion = v);

            Heading(UiLang.Pick("任务与日历", "Tasks & calendar"));
            Toggle(UiLang.Pick("显示今日进度", "Show today's progress"), "",
                o => o.ShowTodayProgress, (o, v) => o.ShowTodayProgress = v);
            var panel = Toggle(UiLang.Pick("显示右侧日历和即将截止事项", "Show calendar and deadlines panel"),
                UiLang.Pick("任务页空间不足时自动收起。", "Hides automatically when the task view is narrow."),
                o => o.ShowTaskAside, (o, v) => o.ShowTaskAside = v);
            var rows = AppOptions.UpcomingRowChoices.ToArray();
            Choice(UiLang.Pick("即将截止最多显示", "Upcoming deadlines"), "", rows,
                rows.Select(n => n + UiLang.Pick(" 项", " items")).ToArray(),
                o => o.UpcomingRows, (o, v) => o.UpcomingRows = v, enabledBy: panel);
            Toggle(UiLang.Pick("侧栏显示任务数量", "Show sidebar counts"), "",
                o => o.SidebarCounts, (o, v) => o.SidebarCounts = v);
            Toggle(UiLang.Pick("显示任务所属清单", "Show list names on tasks"), "",
                o => o.ShowTaskList, (o, v) => o.ShowTaskList = v);
            Toggle(UiLang.Pick("显示任务标签", "Show task tags"), "",
                o => o.ShowTaskTags, (o, v) => o.ShowTaskTags = v);
            Toggle(UiLang.Pick("月历突出显示周末", "Highlight weekends in month view"), "",
                o => o.HighlightWeekends, (o, v) => o.HighlightWeekends = v);

            Heading(UiLang.Pick("桌面小组件", "Desktop widget"));
            var sizes = new[] { 0 }.Concat(AppOptions.FontScaleChoices).ToArray();
            Choice(UiLang.Pick("小组件字体大小", "Widget text size"), "", sizes,
                sizes.Select(n => n == 0 ? UiLang.Pick("跟随主应用", "Match app") : n + "%").ToArray(),
                o => o.WidgetFontScalePercent, (o, v) => o.WidgetFontScalePercent = v);
            Toggle(UiLang.Pick("显示点阵日历", "Show dot calendar"), "",
                o => o.WidgetCalendar, (o, v) => o.WidgetCalendar = v);
            Toggle(UiLang.Pick("显示清单名称", "Show list names"), "",
                o => o.WidgetCategories, (o, v) => o.WidgetCategories = v);
            Toggle(UiLang.Pick("显示重要程度", "Show priority badges"), "",
                o => o.WidgetPriority, (o, v) => o.WidgetPriority = v);
            Toggle(UiLang.Pick("紧凑排列事项", "Compact widget rows"), "",
                o => o.WidgetCompact, (o, v) => o.WidgetCompact = v);

            var reset = Button(UiLang.Pick("仅重置本页设置", "Reset only this page"), delegate {
                var previous = app.State.Options.Appearance;
                if (!app.UpdateOptions(o => o.ResetPersonalization())) return;
                if (previous == app.State.Options.Appearance) SelectSection(section, Personalize);
                Report(UiLang.Pick("已恢复个性化默认设置", "Personalization reset"));
                selectedSwatch.Focus();
            });
            reset.HorizontalAlignment = HorizontalAlignment.Left;
            reset.Margin = new Thickness(0, 14, 0, 2);
            body.Children.Add(reset);
        }

        Button ColorButton(Personalization.Swatch color)
        {
            bool active = color.Key == app.State.Options.Appearance;
            var button = DialogTheme.Button(color.Name, active ? color.AccentBrush : DialogTheme.Surface, active ? DialogTheme.OnAccent : DialogTheme.Ink);
            button.Margin = new Thickness(3);
            button.Padding = new Thickness(4);
            button.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            AutomationProperties.SetAutomationId(button, "Appearance-" + color.Key);
            AutomationProperties.SetName(button, color.Name);
            var tile = new StackPanel();
            var preview = new Grid { Background = color.HeroBrush, Height = 36 };
            var previewInk = DialogTheme.Paint(color.Ink);
            var note = new StackPanel { Background = DialogTheme.Paint(color.Paper) };
            note.Children.Add(new Border { Height = 6, Background = color.AccentBrush, BorderBrush = previewInk, BorderThickness = new Thickness(0, 0, 0, 1) });
            foreach (int width in new[] { 24, 16 })
                note.Children.Add(new Border { Background = DialogTheme.Paint(color.Meter), Height = 2, Width = width,
                    HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(5, 3, 0, 0) });
            preview.Children.Add(new Border { Width = 39, Height = 23, Margin = new Thickness(4, 4, 0, 0), Background = DialogTheme.Paint(color.Shadow) });
            preview.Children.Add(new Border { Width = 39, Height = 23, BorderBrush = previewInk, BorderThickness = new Thickness(1), Child = note });
            tile.Children.Add(preview);
            tile.Children.Add(new TextBlock { Text = color.Name, TextAlignment = TextAlignment.Center, TextWrapping = TextWrapping.Wrap,
                HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) });
            button.Content = tile;
            if (active) {
                selectedSwatch = button;
                AutomationProperties.SetItemStatus(button, UiLang.Pick("已选择", "Selected"));
                preview.Children.Add(new System.Windows.Shapes.Path { Data = Geometry.Parse("M0 4 L4 8 L11 0"),
                    Stroke = previewInk, StrokeThickness = 2, HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 5, 5, 0) });
            } else {
                button.Click += delegate {
                    if (!app.UpdateOptions(o => o.Appearance = color.Key)) return;
                    Report(UiLang.Pick("更改已保存", "Changes saved"));
                    selectedSwatch.Focus();
                };
            }
            return button;
        }
    }
}
