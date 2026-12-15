using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;

namespace Dayfold
{
    internal sealed class DeleteConfirmation : Grid
    {
        readonly Button cancel, confirm;
        readonly ScrollViewer nameScroll, impactScroll;
        readonly Action<bool> finish;

        internal DeleteConfirmation(string action, string itemName, string impact, Action<bool> finish)
        {
            this.finish = finish;
            Background = DialogTheme.Paint("#64342942");
            KeyboardNavigation.SetTabNavigation(this, KeyboardNavigationMode.Cycle);
            KeyboardNavigation.SetControlTabNavigation(this, KeyboardNavigationMode.Cycle);

            var panel = new Grid { MaxWidth = 394, Margin = new Thickness(12), VerticalAlignment = VerticalAlignment.Center };
            Children.Add(panel);
            var shadow = new Border {
                Background = Brushes.White, CornerRadius = new CornerRadius(4), IsHitTestVisible = false,
                Effect = new DropShadowEffect { BlurRadius = 5, ShadowDepth = 4, Opacity = .32,
                    Color = Color.FromRgb(52, 38, 70) }
            };
            panel.Children.Add(shadow);
            var surface = new Border { Background = Brushes.White, BorderBrush = DialogTheme.Link,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4) };
            AutomationProperties.SetAutomationId(surface, "EditorDeletePrompt");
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
                Child = new TextBlock { Text = "\uE74D", FontFamily = new FontFamily("Segoe MDL2 Assets"),
                    FontSize = 17, Foreground = DialogTheme.Link, VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center } };
            DockPanel.SetDock(icon, Dock.Left);
            heading.Children.Add(icon);
            heading.Children.Add(new TextBlock { Text = action + UiLang.Pick("？", "?"), TextWrapping = TextWrapping.Wrap, Foreground = DialogTheme.Ink,
                FontSize = 21, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            layout.Children.Add(heading);

            var body = new DockPanel { Margin = new Thickness(19, 0, 19, 14) };
            Grid.SetRow(body, 1); layout.Children.Add(body);
            // Reserve the consequence before giving the name the remaining space.
            // Both strings can contain long user-entered names.
            var message = new TextBlock { Text = impact, Foreground = DialogTheme.Muted,
                FontSize = 13, TextWrapping = TextWrapping.Wrap };
            AutomationProperties.SetAutomationId(message, "DeleteImpact");
            impactScroll = TextViewport(message, UiLang.Pick("删除影响", "What will be deleted"), 3);
            impactScroll.MaxHeight = 82;
            impactScroll.Margin = new Thickness(0, 8, 0, 0);
            DockPanel.SetDock(impactScroll, Dock.Bottom); body.Children.Add(impactScroll);

            var name = new TextBlock { Text = itemName, TextWrapping = TextWrapping.Wrap, FontSize = 15,
                Foreground = DialogTheme.Ink, FontWeight = FontWeights.SemiBold };
            AutomationProperties.SetAutomationId(name, "DeleteItemName");
            nameScroll = TextViewport(name, UiLang.Pick("待删除的名称", "Item to delete"), 2);
            nameScroll.MaxHeight = 72; nameScroll.Margin = new Thickness(0, 5, 7, 5);
            var nameRow = new DockPanel();
            var stripe = new Border { Width = 3, Background = DialogTheme.Purple, CornerRadius = new CornerRadius(2),
                Margin = new Thickness(0, 3, 8, 3) };
            DockPanel.SetDock(stripe, Dock.Left); nameRow.Children.Add(stripe); nameRow.Children.Add(nameScroll);
            body.Children.Add(new Border { Background = DialogTheme.Lavender, BorderBrush = DialogTheme.Line,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(2), Child = nameRow });

            var actions = new WrapPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right,
                Margin = new Thickness(12, 9, 16, 10) };
            cancel = DialogTheme.Button(UiLang.Pick("取消", "Cancel"), Brushes.White, DialogTheme.Ink);
            cancel.MinWidth = 68; cancel.MinHeight = 34;
            cancel.Margin = new Thickness(0, 0, 7, 0);
            confirm = DialogTheme.Button(action, DialogTheme.Error, Brushes.White);
            confirm.MinHeight = 34; confirm.BorderBrush = DialogTheme.Error;
            KeyboardNavigation.SetTabIndex(cancel, 0);
            KeyboardNavigation.SetTabIndex(confirm, 1);
            AutomationProperties.SetAutomationId(cancel, "DeleteCancel");
            AutomationProperties.SetAutomationId(confirm, "DeleteConfirm");
            AutomationProperties.SetHelpText(cancel, action + UiLang.Pick("？ ", "? ") + itemName + UiLang.Pick("。", ". ") + impact);
            AutomationProperties.SetHelpText(confirm, itemName + UiLang.Pick("。", ". ") + impact);
            cancel.Click += delegate { finish(false); };
            confirm.Click += delegate { finish(true); };
            actions.Children.Add(cancel); actions.Children.Add(confirm);
            var footer = new Border { Background = DialogTheme.Lavender, CornerRadius = new CornerRadius(0,0,3,3),
                BorderBrush = DialogTheme.Line, BorderThickness = new Thickness(0, 1, 0, 0), Child = actions };
            Grid.SetRow(footer, 2); layout.Children.Add(footer);

            SizeChanged += delegate {
                bool compact = ActualHeight < 255;
                panel.Margin = new Thickness(compact ? 7 : 12);
                heading.Margin = compact ? new Thickness(15, 9, 15, 7) : new Thickness(19, 17, 19, 12);
                icon.Width = icon.Height = compact ? 30 : 36;
                body.Margin = compact ? new Thickness(15, 0, 15, 7) : new Thickness(19, 0, 19, 14);
                actions.Margin = compact ? new Thickness(10, 6, 12, 7) : new Thickness(12, 9, 16, 10);
                impactScroll.MaxHeight = compact ? Math.Max(22, (ActualHeight - 120) / 2) : 82;
            };
        }

        static ScrollViewer TextViewport(TextBlock text, string label, int tabIndex)
        {
            var scroll = new ScrollViewer { Content = text, Focusable = false,
                VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
            AutomationProperties.SetName(scroll, label);
            KeyboardNavigation.SetTabIndex(scroll, tabIndex);
            scroll.ScrollChanged += delegate { scroll.Focusable = scroll.ScrollableHeight > 0; };
            return scroll;
        }

        internal void FocusCancel() { cancel.Focus(); }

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
