using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Threading;

namespace Dayfold
{
    public sealed partial class Preferences
    {
        readonly DeleteOverlay trashPrompt;
        readonly DispatcherTimer trashClock = new DispatcherTimer { Interval = TimeSpan.FromMinutes(1) };
        Action<DateTime> refreshRemaining;
        int trashPage;

        void Trash()
        {
            trashPage = 0;
            DrawTrash();
            trashClock.Tick += RefreshRemaining;
            trashClock.Start();
        }

        void StopTrashClock()
        {
            trashClock.Stop();
            trashClock.Tick -= RefreshRemaining;
            refreshRemaining = null;
        }

        void RefreshRemaining(object sender, EventArgs e)
        {
            if (refreshRemaining != null) refreshRemaining(DateTime.UtcNow);
        }

        void DrawTrash()
        {
            const int pageSize = 12;
            body.Children.Clear();
            refreshRemaining = null;
            var now = DateTime.UtcNow;
            var items = app.State.Trash.Where(t => t.TrashExpiryUtc > now).OrderByDescending(t => t.DeletedAtUtcMs).ToList();
            Heading(UiLang.Pick("回收站", "Trash"), TrashCount(items.Count));
            Detail(UiLang.Pick("任务移入回收站 30 天后自动彻底删除。", "Tasks are permanently deleted 30 days after you move them to Trash."));
            if (items.Count == 0) {
                group.Children.Add(new TextBlock { Text = UiLang.Pick("回收站是空的", "Trash is empty"),
                    HorizontalAlignment = HorizontalAlignment.Center, Margin = new Thickness(0, 25, 0, 36),
                    Foreground = DialogTheme.Muted, FontSize = 15, FontWeight = FontWeights.Bold });
                return;
            }

            var all = items.Select(t => t.Id).ToArray();
            var actions = new WrapPanel();
            var restore = Button(UiLang.Pick("全部还原", "Restore All"), () => ChangeTrash(all, false));
            restore.Background = DialogTheme.Selected;
            actions.Children.Add(restore);
            actions.Children.Add(TrashDeleteButton(all, null));
            group.Children.Add(actions);

            int pages = (items.Count - 1) / pageSize + 1;
            trashPage = Math.Min(trashPage, pages - 1);
            if (pages > 1) {
                var pager = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center,
                    Margin = new Thickness(0, 6, 0, 3) };
                var previous = Button("‹", () => { trashPage--; DrawTrash(); scroll.ScrollToTop(); });
                var next = Button("›", () => { trashPage++; DrawTrash(); scroll.ScrollToTop(); });
                AutomationProperties.SetName(previous, UiLang.Pick("上一页", "Previous page"));
                AutomationProperties.SetName(next, UiLang.Pick("下一页", "Next page"));
                previous.IsEnabled = trashPage > 0;
                next.IsEnabled = trashPage + 1 < pages;
                pager.Children.Add(previous);
                pager.Children.Add(new TextBlock { Text = (trashPage + 1) + " / " + pages, FontFamily = Brand.Mono,
                    Margin = new Thickness(5, 0, 13, 6), VerticalAlignment = VerticalAlignment.Center, Foreground = DialogTheme.Link });
                pager.Children.Add(next);
                group.Children.Add(pager);
            }

            var lists = app.State.Lists.ToDictionary(l => l.Id);
            foreach (var task in items.Skip(trashPage * pageSize).Take(pageSize)) {
                TodoList list;
                if (!lists.TryGetValue(task.ListId, out list)) list = lists["inbox"];
                TrashRow(task, list);
            }
            RefreshRemaining(null, EventArgs.Empty);
        }

        void TrashRow(TodoItem task, TodoList list)
        {
            var row = new Grid();
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var labels = new StackPanel { Margin = new Thickness(0, 0, 6, 3) };
            var title = new TextBlock { Text = task.Title, ToolTip = task.Title, FontWeight = FontWeights.Bold,
                FontSize = 15, Foreground = DialogTheme.Ink, TextTrimming = TextTrimming.CharacterEllipsis };
            labels.Children.Add(title);
            var meta = new WrapPanel { Margin = new Thickness(0, 4, 0, 0) };
            meta.Children.Add(new Border { Width = 9, Height = 9, Background = DialogTheme.Paint(list.Color),
                BorderBrush = DialogTheme.FieldLine, BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, 5, 0) });
            meta.Children.Add(new TextBlock { Text = UiLang.ListName(list), MaxWidth = 140, ToolTip = UiLang.ListName(list),
                TextTrimming = TextTrimming.CharacterEllipsis, FontSize = 12, Foreground = DialogTheme.Muted, Margin = new Thickness(0, 0, 10, 0) });
            meta.Children.Add(new TextBlock { Text = task.Done ? UiLang.Pick("已完成", "Completed") : UiLang.Pick("待完成", "Open"),
                FontSize = 12, Foreground = DialogTheme.Muted, Margin = new Thickness(0, 0, 10, 0) });
            var expiry = task.TrashExpiryUtc;
            var remaining = new TextBlock { FontSize = 12, FontWeight = FontWeights.SemiBold,
                ToolTip = UiLang.Pick("自动删除时间 ", "Auto-delete on ") + expiry.ToLocalTime().ToString("yyyy-MM-dd HH:mm") };
            refreshRemaining += now => {
                TimeSpan left = expiry - now;
                bool days = left.TotalDays >= 1, hours = left.TotalHours >= 1;
                int n = Math.Max(1, (int)Math.Ceiling(days ? left.TotalDays : hours ? left.TotalHours : left.TotalMinutes));
                remaining.Foreground = days ? DialogTheme.Link : DialogTheme.Error;
                remaining.Text = left <= TimeSpan.Zero ? UiLang.Pick("已到期", "Expired") :
                    UiLang.En ? (days ? UiLang.Count(n, "day", "days") : hours ? UiLang.Count(n, "hour", "hours") : UiLang.Count(n, "minute", "minutes")) + " left" :
                    UiLang.Zh("还剩 " + n + (days ? " 天" : hours ? " 小时" : " 分钟"));
            };
            meta.Children.Add(remaining);
            labels.Children.Add(meta);
            row.Children.Add(labels);

            var ids = new[] { task.Id };
            var controls = new WrapPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(0, 4, 0, 0) };
            var restore = Button(UiLang.Pick("还原", "Restore"), () => ChangeTrash(ids, false));
            AutomationProperties.SetAutomationId(restore, "Restore-" + task.Id);
            AutomationProperties.SetName(restore, restore.Content + " " + task.Title);
            controls.Children.Add(restore);
            controls.Children.Add(TrashDeleteButton(ids, task));
            Grid.SetColumn(controls, 1);
            row.Children.Add(controls);
            row.SizeChanged += delegate {
                bool stack = row.ActualWidth < (UiLang.En ? 470 : 365);
                Grid.SetColumnSpan(labels, stack ? 2 : 1);
                Grid.SetRow(controls, stack ? 1 : 0);
                Grid.SetColumn(controls, stack ? 0 : 1);
                Grid.SetColumnSpan(controls, stack ? 2 : 1);
            };
            group.Children.Add(new Border { Child = row, BorderBrush = DialogTheme.Line,
                BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(0, 11, 0, 8) });
        }

        static string TrashCount(int count)
        {
            return UiLang.En ? UiLang.Count(count, "task", "tasks") : count + UiLang.Zh(" 项任务");
        }

        Button TrashDeleteButton(string[] ids, TodoItem task)
        {
            var action = task == null ? UiLang.Pick("清空回收站", "Empty Trash") : UiLang.Pick("彻底删除", "Delete Forever");
            var button = DialogTheme.Button(action, DialogTheme.Surface, DialogTheme.Error);
            button.Margin = new Thickness(0, 0, 0, 6);
            if (task != null) {
                AutomationProperties.SetAutomationId(button, "Purge-" + task.Id);
                AutomationProperties.SetName(button, action + " " + task.Title);
            }
            button.Click += delegate {
                trashPrompt.Show(action, task == null ? TrashCount(ids.Length) : task.Title,
                    UiLang.Pick("任务及其子步骤将立即彻底删除，无法还原。", "Tasks and their steps will be permanently deleted. This cannot be undone."),
                    () => ChangeTrash(ids, true));
            };
            return button;
        }

        void ChangeTrash(string[] ids, bool permanent)
        {
            int count = app.ChangeTrash(ids, permanent);
            if (count == 0) { DrawTrash(); return; }
            Report((permanent ? UiLang.Pick("已彻底删除 ", "Permanently deleted ") : UiLang.Pick("已还原 ", "Restored ")) + TrashCount(count));
        }
    }
}
