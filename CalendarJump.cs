using System;
using System.Globalization;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Dayfold
{
    public sealed partial class MainWindow
    {
        Popup dateJump;
        Button dateJumpHeading;
        bool pendingJumpRefresh;

        bool DeferDateJumpRefresh()
        {
            if (dateJump == null || !dateJump.IsOpen) return false;
            pendingJumpRefresh = true;
            return true;
        }

        FrameworkElement JumpDateHeading(string label, double size)
        {
            var face = Columns(-1, 20);
            var title = Text(label, size, Ink, true);
            title.TextWrapping = TextWrapping.Wrap;
            face.Children.Add(title);
            Put(face, Glyph("down", Link, 12), 0, 1);
            Button anchor = null;
            anchor = Btn(face, delegate { OpenDateJump(anchor); }, UiLang.Pick("跳转到日期", "Jump to date"));
            anchor.HorizontalAlignment = HorizontalAlignment.Left;
            anchor.Template = ButtonChrome.Small;
            anchor.Background = B(CardPaper);
            anchor.Padding = new Thickness(7, 3, 4, 3);
            anchor.ToolTip = UiLang.Pick("跳转到日期", "Jump to date");
            dateJumpHeading = anchor;
            return anchor;
        }

        void OpenDateJump(Button anchor)
        {
            if (dateJump != null && dateJump.IsOpen) return;
            var popup = new Popup { PlacementTarget = anchor, Placement = PlacementMode.Bottom,
                StaysOpen = false, AllowsTransparency = true, VerticalOffset = 4 };
            var frame = Surface(CardPaper, 4, ControlLine, new Thickness(1));
            frame.Padding = new Thickness(12);
            var body = new StackPanel { Width = UiLang.En ? 248 : 222 };
            KeyboardNavigation.SetTabNavigation(body, KeyboardNavigationMode.Cycle);
            frame.Child = body;
            TextScale.Apply(frame, app.State.Options.FontScalePercent);
            popup.Child = frame;

            var row = Columns(-1, -2);
            body.Children.Add(row);
            var input = new TextBox { Text = selected.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                VerticalContentAlignment = VerticalAlignment.Center, Padding = new Thickness(6, 4, 6, 4),
                Style = DialogTheme.Style("Input"),
                FontFamily = Brand.Font, FontWeight = Brand.BodyWeight, Foreground = B(Ink), Background = B(CardPaper), BorderBrush = B(ControlLine) };
            AutomationProperties.SetName(input, UiLang.Pick("目标日期，年-月-日", "Go to date, YYYY-MM-DD"));
            input.ToolTip = UiLang.Pick("年-月-日", "YYYY-MM-DD");
            row.Children.Add(input);
            var error = Wrapped(UiLang.Pick("请输入有效日期，例如 2027-02-22", "Enter a date such as 2027-02-22."), 11, Urgent);
            error.Visibility = Visibility.Collapsed;
            body.Children.Add(error);
            input.TextChanged += delegate { error.Visibility = Visibility.Collapsed; };
            DateTime? destination = null;
            bool returnFocus = false;
            Action<DateTime> choose = delegate(DateTime day) {
                destination = day; returnFocus = true; popup.IsOpen = false;
            };
            Action submit = delegate {
                DateTime day;
                if (DateTime.TryParseExact(input.Text.Trim(), new[] { "yyyy-M-d", "yyyy/M/d", "yyyy年M月d日" },
                    CultureInfo.InvariantCulture, DateTimeStyles.None, out day)) choose(day);
                else { error.Visibility = Visibility.Visible; input.Focus(); input.SelectAll(); }
            };
            var go = Btn(Text(UiLang.Pick("前往", "Go"), 13, Theme.OnAccent, true), submit, UiLang.Pick("前往目标日期", "Go to date"));
            go.Margin = new Thickness(6, 0, 0, 0); go.Padding = new Thickness(10, 4, 10, 4); go.Background = B(Violet);
            go.Template = ButtonChrome.Small;
            Put(row, go, 0, 1);

            var calendar = new System.Windows.Controls.Calendar { DisplayDate = selected, SelectedDate = selected,
                FirstDayOfWeek = WorkspaceOptions.FirstWeekday(app.State.Options), FontFamily = Brand.Font,
                CalendarItemStyle = DialogTheme.Style("DateGrid"), CalendarButtonStyle = DialogTheme.Style("Period"),
                CalendarDayButtonStyle = DialogTheme.Style("Day"), Background = B(CardPaper), Foreground = B(Ink),
                BorderBrush = B(Rule), Language = System.Windows.Markup.XmlLanguage.GetLanguage(UiLang.Culture.Name),
                Margin = new Thickness(0, 8, 0, 0), HorizontalAlignment = HorizontalAlignment.Center };
            AutomationProperties.SetName(calendar, UiLang.Pick("选择目标日期", "Choose date"));
            body.Children.Add(calendar);
            calendar.AddHandler(PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(delegate(object sender, MouseButtonEventArgs e) {
                DependencyObject hit = e.OriginalSource as DependencyObject;
                while (hit is Visual && !(hit is CalendarDayButton)) hit = VisualTreeHelper.GetParent(hit);
                var cell = hit as CalendarDayButton;
                if (cell != null && cell.IsEnabled && cell.DataContext is DateTime) {
                    var day = (DateTime)cell.DataContext;
                    Dispatcher.BeginInvoke(DispatcherPriority.Input, new Action(delegate { if (popup.IsOpen) choose(day); }));
                }
            }), true);
            body.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key == Key.Escape) { e.Handled = true; returnFocus = true; popup.IsOpen = false; }
                else if (e.Key == Key.Enter && input.IsKeyboardFocusWithin) { e.Handled = true; submit(); }
                else if (e.Key == Key.Enter && calendar.IsKeyboardFocusWithin && calendar.DisplayMode == CalendarMode.Month && calendar.SelectedDate.HasValue) {
                    e.Handled = true; choose(calendar.SelectedDate.Value);
                }
            };
            popup.Opened += delegate { input.Focus(); input.SelectAll(); };
            RoutedEventHandler closeOnUnload = delegate { popup.IsOpen = false; };
            anchor.Unloaded += closeOnUnload;
            popup.Closed += delegate {
                anchor.Unloaded -= closeOnUnload;
                dateJump = null;
                bool repaint = pendingJumpRefresh;
                pendingJumpRefresh = false;
                if (!IsVisible) return;
                if (destination.HasValue) SelectDate(destination.Value);
                else if (repaint) RefreshView();
                if (returnFocus && dateJumpHeading != null && dateJumpHeading.IsLoaded) dateJumpHeading.Focus();
            };
            dateJump = popup;
            popup.IsOpen = true;
        }
    }
}
