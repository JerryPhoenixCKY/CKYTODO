using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Dayfold
{
    internal sealed class DeleteOverlay
    {
        readonly Grid host;
        DeleteConfirmation prompt;

        internal DeleteOverlay(Window owner, Grid host)
        {
            this.host = host;
            owner.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (prompt != null) prompt.HandleKey(e);
            };
            owner.IsVisibleChanged += delegate { if (!owner.IsVisible && prompt != null) prompt.Cancel(); };
        }

        internal bool Active { get { return prompt != null; } }

        internal void Show(string label, string item, string effect, Action confirm)
        {
            if (Active) return;
            var focus = Keyboard.FocusedElement as UIElement;
            var behind = host.Children.Cast<UIElement>().Where(x => x.IsEnabled).ToArray();
            foreach (var child in behind) child.IsEnabled = false;
            prompt = new DeleteConfirmation(label, item, effect, accepted => {
                host.Children.Remove(prompt);
                prompt = null;
                foreach (var child in behind) child.IsEnabled = true;
                if (focus != null && focus.IsVisible) focus.Focus();
                if (accepted) confirm();
            }, false);
            Grid.SetColumnSpan(prompt, Math.Max(1, host.ColumnDefinitions.Count));
            Panel.SetZIndex(prompt, 100);
            host.Children.Add(prompt);
            prompt.FocusCancel();
        }
    }

    internal sealed class DeleteConfirmation : Grid
    {
        readonly Button cancel, confirm;
        readonly ScrollViewer nameScroll, impactScroll;
        readonly Action<bool> finish;

        internal DeleteConfirmation(string action, string itemName, string impact, Action<bool> finish, bool discard)
        {
            this.finish = finish;
            string kind = discard ? "Discard" : "Delete";
            string question = discard ? UiLang.Pick("放弃更改？", "Discard changes?") : action + UiLang.Pick("？", "?");
            Background = DialogTheme.Paint("#64" + Personalization.Current.Shadow.Substring(1));
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetControlTabNavigation(this, KeyboardNavigationMode.Cycle);

            var panel = new Grid { MaxWidth = 394, Margin = new Thickness(12), VerticalAlignment = VerticalAlignment.Center };
            Children.Add(panel);
            var shadow = new Border {
                Background = DialogTheme.Shadow, Margin = new Thickness(5,5,0,0), IsHitTestVisible = false
            };
            panel.Children.Add(shadow);
            var surface = new Border { Background = DialogTheme.Canvas, BorderBrush = DialogTheme.Ink,
                BorderThickness = new Thickness(2), Margin = new Thickness(0,0,5,5) };
            AutomationProperties.SetAutomationId(surface, "Editor" + kind + "Prompt");
            panel.Children.Add(surface);
            var layout = new Grid();
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            layout.RowDefinitions.Add(new RowDefinition());
            layout.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            surface.Child = layout;

            var heading = new DockPanel { Margin = new Thickness(19, 17, 19, 12) };
            var icon = new Border { Width = 36, Height = 36, Background = DialogTheme.Selected,
                BorderBrush = DialogTheme.FieldLine, BorderThickness = new Thickness(1),
                CornerRadius = new CornerRadius(2), Margin = new Thickness(0, 0, 11, 0),
                Child = new TextBlock { Text = discard ? "\uE7A7" : "\uE74D", FontFamily = new FontFamily("Segoe MDL2 Assets"),
                    FontSize = 17, Foreground = DialogTheme.Link, VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center } };
            DockPanel.SetDock(icon, Dock.Left);
            heading.Children.Add(icon);
            var questionText = new TextBlock { Text = question, TextWrapping = TextWrapping.Wrap, Foreground = DialogTheme.Ink,
                FontSize = 21, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center };
            heading.Children.Add(questionText);
            layout.Children.Add(heading);

            var body = new DockPanel { Margin = new Thickness(19, 0, 19, 14) };
            Grid.SetRow(body, 1); layout.Children.Add(body);
            // Reserve the consequence before giving the name the remaining space.
            // Both strings can contain long user-entered names.
            var message = new TextBlock { Text = impact, Foreground = DialogTheme.Muted,
                FontSize = 13, TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetAutomationId(message, kind + "Impact");
            impactScroll = TextViewport(message, discard ? question : UiLang.Pick("删除影响", "What will be deleted"), 3);
            impactScroll.MaxHeight = 82;
            impactScroll.Margin = new Thickness(0, 8, 0, 0);
            DockPanel.SetDock(impactScroll, Dock.Bottom); body.Children.Add(impactScroll);

            var name = new TextBlock { Text = itemName, TextWrapping = TextWrapping.Wrap, FontSize = 15,
                Foreground = DialogTheme.Ink, FontWeight = FontWeights.SemiBold };
            AutomationProperties.SetAutomationId(name, kind + "ItemName");
            nameScroll = TextViewport(name, discard ? UiLang.Pick("草稿", "Draft") : UiLang.Pick("待删除的名称", "Item to delete"), 2);
            nameScroll.MaxHeight = 72; nameScroll.Margin = new Thickness(0, 5, 7, 5);
            var nameRow = new DockPanel();
            var stripe = new Border { Width = 3, Background = DialogTheme.Purple, CornerRadius = new CornerRadius(2),
                Margin = new Thickness(0, 3, 8, 3) };
            DockPanel.SetDock(stripe, Dock.Left); nameRow.Children.Add(stripe); nameRow.Children.Add(nameScroll);
            body.Children.Add(new Border { Background = DialogTheme.Lavender, BorderBrush = DialogTheme.Line,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2), Child = nameRow });

            var actions = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(12, 9, 16, 10) };
            cancel = DialogTheme.Button(discard ? UiLang.Pick("继续编辑", "Keep editing") : UiLang.Pick("取消", "Cancel"), DialogTheme.Surface, DialogTheme.Ink);
            cancel.MinWidth = 68; cancel.MinHeight = 34;
            cancel.Margin = new Thickness(0, 0, 7, 0);
            confirm = DialogTheme.Button(action, DialogTheme.DangerButton, Brushes.White);
            confirm.MinHeight = 34; confirm.BorderBrush = DialogTheme.DangerButton;
            KeyboardNavigation.SetTabIndex(cancel, 0);
            KeyboardNavigation.SetTabIndex(confirm, 1);
            AutomationProperties.SetAutomationId(cancel, kind + "Cancel");
            AutomationProperties.SetAutomationId(confirm, kind + "Confirm");
            AutomationProperties.SetHelpText(cancel, question + " " + itemName + UiLang.Pick("。", ". ") + impact);
            AutomationProperties.SetHelpText(confirm, itemName + UiLang.Pick("。", ". ") + impact);
            cancel.Click += delegate { finish(false); };
            confirm.Click += delegate { finish(true); };
            actions.Children.Add(cancel); actions.Children.Add(confirm);
            var footer = new Border { Background = DialogTheme.Lavender,
                BorderBrush = DialogTheme.Line, BorderThickness = new Thickness(0, 1, 0, 0), Child = actions };
            Grid.SetRow(footer, 2); layout.Children.Add(footer);

            SizeChanged += delegate {
                bool compact = ActualHeight < 255;
                bool tight = compact && ActualWidth < 300;
                panel.Margin = new Thickness(compact ? 7 : 12);
                questionText.FontSize = tight ? 16 : 21;
                heading.Margin = compact ? new Thickness(15, 9, 15, 7) : new Thickness(19, 17, 19, 12);
                icon.Width = icon.Height = tight ? 25 : compact ? 30 : 36;
                nameScroll.Margin = tight ? new Thickness(0, 2, 5, 2) : new Thickness(0, 5, 7, 5);
                body.Margin = compact ? new Thickness(15, 0, 15, 7) : new Thickness(19, 0, 19, 14);
                actions.Margin = compact ? new Thickness(10, 6, 12, 7) : new Thickness(12, 9, 16, 10);
                impactScroll.MaxHeight = compact ? Math.Max(22, (ActualHeight - 120) / 2) : 82;
            };
        }

        static ScrollViewer TextViewport(TextBlock text, string label, int tabIndex)
        {
            var scroll = DialogTheme.VerticalScroll(text, focusable: false);
            AutomationProperties.SetName(scroll, label);
            KeyboardNavigation.SetTabIndex(scroll, tabIndex);
            scroll.ScrollChanged += delegate { scroll.Focusable = scroll.ScrollableHeight > 0; };
            return scroll;
        }

        internal void FocusCancel() { cancel.Focus(); }
        internal void Cancel() { finish(false); }

        internal void HandleKey(KeyEventArgs e)
        {
            if (e.Key == Key.Escape || e.Key == Key.Enter)
            {
                e.Handled = true;
                if (Keyboard.Modifiers == ModifierKeys.None && !e.IsRepeat)
                    finish(e.Key == Key.Enter && confirm.IsKeyboardFocused);
            }
            else if (e.Key == Key.PageDown || e.Key == Key.PageUp)
            {
                e.Handled = true;
                var scroll = impactScroll.IsKeyboardFocusWithin || (impactScroll.IsMouseOver && !nameScroll.IsKeyboardFocusWithin) ||
                    nameScroll.ScrollableHeight == 0 ? impactScroll : nameScroll;
                if (e.Key == Key.PageDown) scroll.PageDown(); else scroll.PageUp();
            }
        }
    }
}
