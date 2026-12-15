using System;
using System.Diagnostics;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;

namespace Dayfold
{
    // Capture belongs to the sidebar, so the source row can disappear when the user changes pages.
    internal sealed class SidebarDrag
    {
        sealed class Item
        {
            internal string Id;
            internal bool Workspace;
            internal Button Button;
            internal Border Line;
        }

        readonly Window window;
        readonly Border sidebar;
        readonly Brush indicator;
        readonly Func<bool, string, string, bool, bool> move;
        readonly Action refresh;
        readonly DispatcherTimer timer;
        readonly Stopwatch dwell = new Stopwatch();
        Item pressed, target;
        Point origin;
        bool dragging, after, pendingRefresh;
        int pageDirection;
        Func<int, bool> changePage;
        Panel pageRows;

        internal ScrollViewer Scroll { get; set; }

        internal SidebarDrag(Window window, Border sidebar, Func<bool, string, string, bool, bool> move, Action refresh, Brush indicator)
        {
            this.window = window; this.sidebar = sidebar; this.move = move; this.refresh = refresh; this.indicator = indicator;
            timer = new DispatcherTimer(DispatcherPriority.Input, window.Dispatcher) { Interval = TimeSpan.FromMilliseconds(45) };
            timer.Tick += delegate {
                if (Mouse.LeftButton != MouseButtonState.Pressed || Mouse.Captured != sidebar) End(false);
                else Track(Mouse.GetPosition(Scroll), true);
            };
            sidebar.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                var row = FindButton(e.OriginalSource as DependencyObject);
                pressed = row == null ? null : row.Tag as Item;
                origin = e.GetPosition(window);
            };
            window.PreviewMouseMove += delegate(object sender, MouseEventArgs e) {
                if (pressed == null) return;
                if (e.LeftButton != MouseButtonState.Pressed) { End(false); return; }
                if (!dragging) {
                    Vector delta = e.GetPosition(window) - origin;
                    if (Math.Abs(delta.X) < SystemParameters.MinimumHorizontalDragDistance && Math.Abs(delta.Y) < SystemParameters.MinimumVerticalDragDistance) return;
                    if (!Mouse.Capture(sidebar)) { End(false); return; }
                    dragging = true; pressed.Button.Opacity = .57; sidebar.ForceCursor = true; timer.Start();
                }
                Track(e.GetPosition(Scroll), false); e.Handled = true;
            };
            window.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                if (pressed == null) return;
                if (dragging) { Track(e.GetPosition(Scroll), false, true); e.Handled = true; }
                End(dragging);
            };
            sidebar.LostMouseCapture += delegate(object sender, MouseEventArgs e) {
                if (Mouse.Captured == sidebar || pressed == null) return;
                if (ReferenceEquals(e.OriginalSource, sidebar) || ReferenceEquals(e.OriginalSource, pressed.Button)) End(false);
            };
            window.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (dragging && e.Key == Key.Escape) { End(false); e.Handled = true; }
            };
            window.Deactivated += delegate { End(false); };
            window.Closed += delegate { End(false); };
        }

        internal FrameworkElement Row(Button button, bool workspace, string id)
        {
            var line = new Border { Height = 3, Background = indicator, Margin = new Thickness(2, 0, 2, 0),
                IsHitTestVisible = false, Visibility = Visibility.Collapsed, CornerRadius = new CornerRadius(1) };
            var metadata = new Item { Id = id, Workspace = workspace, Button = button, Line = line };
            button.Tag = metadata;
            string help = UiLang.Pick("上下拖动可调整组内顺序", "Drag up or down to reorder this group");
            button.ToolTip = AutomationProperties.GetName(button) + " · " + help;
            AutomationProperties.SetHelpText(button, help);
            var holder = new Grid { Background = Brushes.Transparent, Tag = metadata };
            holder.Children.Add(button); holder.Children.Add(line);
            return holder;
        }

        internal void PageButton(Button button, int direction)
        {
            button.Tag = direction;
            button.ToolTip = AutomationProperties.GetName(button) + UiLang.Pick(" · 拖动清单时悬停翻页", " · Hover here while dragging a list to change pages");
        }

        internal void SetPageNavigation(Func<int, bool> change, Panel rows)
        {
            changePage = change; pageRows = rows;
        }

        internal bool DeferRefresh()
        {
            if (pressed == null) return false;
            pendingRefresh = true; return true;
        }

        static Button FindButton(DependencyObject hit)
        {
            while (hit is Visual) {
                var button = hit as Button;
                if (button != null) return button;
                var element = hit as FrameworkElement;
                var row = element == null ? null : element.Tag as Item;
                if (row != null) return row.Button;
                hit = VisualTreeHelper.GetParent(hit);
            }
            return null;
        }

        void Track(Point point, bool tick, bool dropping = false)
        {
            if (Scroll == null || !new Rect(Scroll.RenderSize).Contains(point)) { Mark(null, false); PageHover(0, false); return; }
            var button = FindButton(Scroll.InputHitTest(point) as DependencyObject);
            var row = button == null ? null : button.Tag as Item;
            if (row == null || row.Workspace != pressed.Workspace || row.Id == pressed.Id) Mark(null, false);
            else Mark(row, Scroll.TranslatePoint(point, row.Button).Y >= row.Button.ActualHeight / 2);
            if (dropping) return;

            int pager = !pressed.Workspace && button != null && button.IsEnabled && button.Tag is int ? (int)button.Tag : 0;
            if (pager != 0) { sidebar.Cursor = Cursors.Hand; PageHover(pager, false); return; }
            double height = Scroll.ActualHeight, zone = Math.Min(32, height / 4);
            int edge = point.Y < zone ? -1 : point.Y > height - zone ? 1 : 0;
            if (edge == 0 || point.X >= Scroll.ActualWidth - 9) { PageHover(0, false); return; }
            double offset = Scroll.VerticalOffset;
            if (edge < 0 ? offset > .5 : offset + .5 < Scroll.ScrollableHeight) {
                PageHover(0, false);
                double distance = edge < 0 ? point.Y : height - point.Y;
                if (tick) Scroll.ScrollToVerticalOffset(offset + edge * (5 + 18 * (1 - distance / zone)));
            }
            else PageHover(pressed.Workspace ? 0 : edge, true);
        }

        void Mark(Item row, bool insertAfter)
        {
            if (target != row && target != null) target.Line.Visibility = Visibility.Collapsed;
            target = row; after = insertAfter;
            sidebar.Cursor = row == null ? Cursors.No : Cursors.SizeNS;
            if (row == null) return;
            row.Line.VerticalAlignment = after ? VerticalAlignment.Bottom : VerticalAlignment.Top;
            row.Line.Visibility = Visibility.Visible;
        }

        void PageHover(int direction, bool atEdge)
        {
            if (direction != pageDirection) { pageDirection = direction; dwell.Restart(); return; }
            if (direction == 0 || changePage == null || dwell.ElapsedMilliseconds < 540) return;
            dwell.Restart();
            if (!changePage(direction)) return;
            Mark(null, false); Scroll.UpdateLayout();
            if (!atEdge || pageRows.Children.Count == 0) return;
            // Keep the neighbouring page's first/last item at the edge from which it arrived.
            var anchor = (FrameworkElement)pageRows.Children[direction > 0 ? 0 : pageRows.Children.Count - 1];
            double top = Scroll.VerticalOffset + anchor.TranslatePoint(new Point(), Scroll).Y;
            Scroll.ScrollToVerticalOffset(direction > 0 ? top + anchor.ActualHeight - Scroll.ViewportHeight : top);
        }

        void End(bool drop)
        {
            if (pressed == null) return;
            Item source = pressed, destination = target;
            bool insertAfter = after, redraw = pendingRefresh;
            pressed = null; dragging = false; pendingRefresh = false; target = null; pageDirection = 0;
            dwell.Reset(); timer.Stop();
            if (destination != null) destination.Line.Visibility = Visibility.Collapsed;
            source.Button.Opacity = 1; sidebar.ForceCursor = false; sidebar.ClearValue(FrameworkElement.CursorProperty);
            if (Mouse.Captured == sidebar) Mouse.Capture(null);
            if (drop && destination != null && move(source.Workspace, source.Id, destination.Id, insertAfter)) return;
            if (redraw && window.IsVisible) window.Dispatcher.BeginInvoke(DispatcherPriority.Background, refresh);
        }
    }
}
