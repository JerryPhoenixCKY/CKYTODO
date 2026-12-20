using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Dayfold
{
    public sealed partial class MainWindow
    {
        readonly DeleteOverlay bulkPrompt;
        HashSet<string> bulkIds;
        TextBlock selectedCount;
        Button selectAll, moveSelected;
        int bulkTotal;

        void BeginBulk()
        {
            ForgetUndo();
            bulkIds = new HashSet<string>();
            RefreshView();
            if (selectAll != null) selectAll.Focus();
        }

        void StopBulk()
        {
            bulkIds = null;
            RefreshView();
        }

        void SelectAllCompleted()
        {
            bulkIds = new HashSet<string>(app.State.Tasks.Where(t => t.Done).Select(t => t.Id));
            RefreshView();
            if (selectAll != null) selectAll.Focus();
        }

        void ShowBulkBar(int count)
        {
            bulkTotal = count;
            bulkIds.IntersectWith(app.State.Tasks.Where(t => t.Done).Select(t => t.Id));
            var host = new DockPanel();
            var actions = new WrapPanel { Margin = new Thickness(14, 9, 6, 4) };
            selectedCount = MonoText("", 13, Ink, true);
            selectedCount.Margin = new Thickness(3, 0, 15, 6);
            selectedCount.VerticalAlignment = VerticalAlignment.Center;
            AutomationProperties.SetAutomationId(selectedCount, "BulkCount");
            actions.Children.Add(selectedCount);
            selectAll = ActionButton("check", "", delegate {
                if (bulkIds.Count != bulkTotal) SelectAllCompleted();
                else { bulkIds.Clear(); RefreshView(); selectAll.Focus(); }
            });
            AutomationProperties.SetAutomationId(selectAll, "BulkAll");
            var cancel = ActionButton("close", UiLang.Pick("取消", "Cancel"), StopBulk);
            moveSelected = ActionButton("trash", UiLang.Pick("移入回收站", "Move to Trash"), ConfirmBulk, true);
            AutomationProperties.SetAutomationId(moveSelected, "BulkMove");
            foreach (var button in new[] { selectAll, cancel, moveSelected }) {
                button.Margin = new Thickness(0, 0, 8, 6);
                button.Padding = new Thickness(8, 5, 8, 5);
                actions.Children.Add(button);
            }
            UpdateBulkCount();
            var bar = new Border { Child = actions, Background = B(Lavender), BorderBrush = B(ControlLine),
                BorderThickness = new Thickness(0, 0, 0, 1) };
            DockPanel.SetDock(bar, Dock.Top);
            host.Children.Add(bar);
            host.Children.Add(contentScroll);
            page.Children.Add(host);
        }

        void UpdateBulkCount()
        {
            selectedCount.Text = UiLang.Pick("已选 ", "Selected ") + bulkIds.Count + " / " + bulkTotal;
            moveSelected.IsEnabled = bulkIds.Count > 0;
            moveSelected.Opacity = moveSelected.IsEnabled ? 1 : .48;
            string label = bulkIds.Count == bulkTotal ? UiLang.Pick("取消全选", "Deselect all") : UiLang.Pick("全选", "Select all");
            selectAll.Content = ActionLabel("check", label, false);
            selectAll.ToolTip = label;
            AutomationProperties.SetName(selectAll, label);
        }

        FrameworkElement BulkRow(TodoItem task, Grid row, StackPanel details)
        {
            Action toggle = null;
            var check = Btn(null, () => toggle(), "");
            check.Template = ButtonChrome.Check;
            check.HorizontalContentAlignment = HorizontalAlignment.Center;
            AutomationProperties.SetAutomationId(check, "BulkSelect-" + task.Id);
            row.Children.Add(check);
            var detail = Btn(details, () => toggle(), task.Title);
            Grid.SetColumnSpan(detail, 2);
            Put(row, detail, 0, 1);
            Action draw = delegate {
                bool selected = bulkIds.Contains(task.Id);
                check.Content = selected ? Glyph("check", Theme.OnAccent, 14) : null;
                check.Background = B(selected ? Violet : CardPaper);
                row.Background = B(selected ? Lavender : CardPaper);
                string label = (selected ? UiLang.Pick("取消选择 ", "Deselect ") : UiLang.Pick("选择 ", "Select ")) + task.Title;
                check.ToolTip = detail.ToolTip = label;
                AutomationProperties.SetName(check, label);
                AutomationProperties.SetName(detail, label);
            };
            toggle = delegate {
                if (bulkIds == null) return;
                if (!bulkIds.Add(task.Id)) bulkIds.Remove(task.Id);
                draw();
                UpdateBulkCount();
            };
            draw();
            return row;
        }

        void ConfirmBulk()
        {
            var ids = bulkIds.ToArray();
            if (ids.Length == 0) return;
            string summary = UiLang.En ? UiLang.Count(ids.Length, "completed task", "completed tasks") :
                ids.Length + UiLang.Zh(" 项已完成任务");
            bulkPrompt.Show(UiLang.Pick("移入回收站", "Move to Trash"), summary,
                UiLang.Pick("30 天内可在「设置 → 回收站」中还原。未完成的任务和后续重复任务不受影响。",
                    "Restore from Settings → Trash within 30 days. Open tasks and future occurrences are unaffected."),
                delegate {
                    var previous = bulkIds;
                    bulkIds = null;
                    if (!app.DeleteCompleted(ids)) { bulkIds = previous; RefreshView(); }
                });
        }
    }
}
