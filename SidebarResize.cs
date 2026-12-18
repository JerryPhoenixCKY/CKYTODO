using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Automation.Peers;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Dayfold
{
    public sealed partial class MainWindow
    {
        // Coordinates are in shell units, after the window's DPI and text scaling.
        const int CenterMinimum = 428;
        readonly SidebarHandle leftHandle = new SidebarHandle(true), rightHandle = new SidebarHandle(false);
        SidebarHandle resizing;
        double startX;
        int startWidth, previewWidth, dragMaximum;

        bool TightSidebar { get { return compact || sideWidth.Width.Value < 204; } }
        int MinimumLeft { get { return UiLang.En ? 182 : AppOptions.MinSidebarWidth; } }
        bool HasAside { get { return page.ColumnDefinitions.Count == 2; } }

        void InstallSplitters()
        {
            Grid.SetColumnSpan(leftHandle, 2);
            shell.Children.Add(leftHandle);
            Put(workspace, rightHandle, 1, 0);
            foreach (var handle in new[] { leftHandle, rightHandle }) {
                handle.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e) {
                    e.Handled = true;
                    if (e.ClickCount == 2) { SaveSidebar(handle, 0); return; }
                    if (handle.CaptureMouse()) BeginResize(handle, e.GetPosition(shell).X);
                };
                handle.MouseMove += delegate(object sender, MouseEventArgs e) {
                    if (resizing != handle) return;
                    if (e.LeftButton == MouseButtonState.Pressed) PreviewResize(e.GetPosition(shell).X);
                    else EndResize(false);
                    e.Handled = true;
                };
                handle.MouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e) {
                    if (resizing != handle) return;
                    PreviewResize(e.GetPosition(shell).X);
                    EndResize(true);
                    e.Handled = true;
                };
                handle.LostMouseCapture += delegate { if (resizing == handle) EndResize(false); };
                handle.KeyDown += delegate(object sender, KeyEventArgs e) {
                    if (resizing != null || !handle.IsVisible) return;
                    if (e.Key == Key.Home) SaveSidebar(handle, 0);
                    else if (e.Key == Key.Left || e.Key == Key.Right) {
                        int step = Keyboard.Modifiers == ModifierKeys.Shift ? 1 : 8;
                        BeginResize(handle, 0);
                        PreviewResize(e.Key == Key.Left ? -step : step);
                        EndResize(true);
                    } else return;
                    e.Handled = true;
                };
            }
            Deactivated += delegate { EndResize(false); };
            IsVisibleChanged += delegate { if (!IsVisible) EndResize(false); };
        }

        void LayoutSidebars(double available)
        {
            if (resizing != null && (narrow || (resizing == rightHandle && !HasAside))) ReleaseHandle();
            var options = app.State.Options;
            int left = resizing == leftHandle ? previewWidth : options.SidebarWidthDip;
            int right = resizing == rightHandle ? previewWidth : options.AsideWidthDip;
            if (left == 0) left = compact ? MinimumLeft : 204;
            if (right == 0) right = 258;
            // Clamp only the displayed widths. The requested sizes return when space permits.
            int budget = (int)Math.Floor(available) - CenterMinimum;
            left = narrow ? 49 : Math.Max(MinimumLeft, Math.Min(left, budget - (HasAside ? AppOptions.MinAsideWidth : 0)));
            right = HasAside ? Math.Max(AppOptions.MinAsideWidth, Math.Min(right, budget - left)) : 0;
            sideWidth.Width = new GridLength(left);
            if (HasAside) page.ColumnDefinitions[1].Width = new GridLength(right);
            leftHandle.Place(left, !narrow);
            rightHandle.Place(right, HasAside);
        }

        void BeginResize(SidebarHandle handle, double x)
        {
            int left = (int)sideWidth.Width.Value;
            int right = HasAside ? (int)page.ColumnDefinitions[1].Width.Value : 0;
            resizing = handle;
            startX = x;
            startWidth = previewWidth = handle.LeftSide ? left : right;
            int room = (int)Math.Floor(shell.ActualWidth) - CenterMinimum - (handle.LeftSide ? right : left);
            dragMaximum = Math.Min(room, handle.LeftSide ? AppOptions.MaxSidebarWidth : AppOptions.MaxAsideWidth);
        }

        void PreviewResize(double x)
        {
            int delta = (int)Math.Round((x - startX) * (resizing.LeftSide ? 1 : -1));
            int next = Math.Max(resizing.LeftSide ? MinimumLeft : AppOptions.MinAsideWidth, Math.Min(dragMaximum, startWidth + delta));
            if (next == previewWidth) return;
            previewWidth = next;
            LayoutSidebars(shell.ActualWidth);
        }

        void ReleaseHandle()
        {
            var handle = resizing;
            resizing = null;
            if (handle.IsMouseCaptured) handle.ReleaseMouseCapture();
        }

        void EndResize(bool commit)
        {
            var handle = resizing;
            if (handle == null) return;
            ReleaseHandle();
            if (commit && previewWidth != startWidth) SaveSidebar(handle, previewWidth);
            else LayoutSidebars(shell.ActualWidth);
        }

        void SaveSidebar(SidebarHandle handle, int value)
        {
            var options = app.State.Options;
            if ((handle.LeftSide ? options.SidebarWidthDip : options.AsideWidthDip) == value) return;
            var rail = RailScroll();
            double offset = rail == null ? 0 : rail.VerticalOffset;
            if (!app.UpdateOptions(o => {
                if (handle.LeftSide) o.SidebarWidthDip = value;
                else o.AsideWidthDip = value;
            })) LayoutSidebars(shell.ActualWidth);
            else if (offset > 0 && (rail = RailScroll()) != null) rail.ScrollToVerticalOffset(offset);
        }

        ScrollViewer RailScroll()
        {
            foreach (UIElement child in page.Children) {
                var panel = child as Border;
                if (panel != null && Grid.GetColumn(panel) == 1) return panel.Child as ScrollViewer;
            }
            return null;
        }

        sealed class SidebarHandle : Grid
        {
            internal readonly bool LeftSide;
            readonly Border line = new Border { HorizontalAlignment = HorizontalAlignment.Left, IsHitTestVisible = false };

            internal SidebarHandle(bool left)
            {
                LeftSide = left;
                Width = 9;
                Focusable = true;
                Cursor = Cursors.SizeWE;
                Background = Brushes.Transparent;
                HorizontalAlignment = left ? HorizontalAlignment.Left : HorizontalAlignment.Right;
                Panel.SetZIndex(this, 4);
                AutomationProperties.SetAutomationId(this, left ? "ResizeSidebar" : "ResizeAside");
                Children.Add(line);
                MouseEnter += delegate { Highlight(); };
                MouseLeave += delegate { Highlight(); };
                IsKeyboardFocusedChanged += delegate { Highlight(); };
                IsMouseCapturedChanged += delegate { Highlight(); };
                ToolTipService.SetInitialShowDelay(this, 550);
            }

            protected override AutomationPeer OnCreateAutomationPeer() { return new FrameworkElementAutomationPeer(this); }

            internal void Place(int width, bool visible)
            {
                Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                if (!visible) return;
                // Leave the neighbouring scrollbar thumb clear of the drag target.
                Margin = LeftSide ? new Thickness(width - 2, 0, 0, 0) : new Thickness(0, 0, width - 7, 0);
                AutomationProperties.SetItemStatus(this, width.ToString());
                Highlight();
            }

            internal void Localize()
            {
                string name = LeftSide ? UiLang.Pick("调整左侧栏宽度", "Resize navigation") : UiLang.Pick("调整右侧栏宽度", "Resize details");
                AutomationProperties.SetName(this, name);
                string help = UiLang.Pick("左右拖动，双击恢复默认宽度。也可用方向键调整，Home 键还原。",
                    "Drag or use the arrow keys. Double-click or press Home to reset.");
                AutomationProperties.SetHelpText(this, help);
                ToolTip = name + "  ·  " + help;
            }

            void Highlight()
            {
                bool active = IsMouseOver || IsMouseCaptured || IsKeyboardFocused;
                line.Width = active ? 3 : 1;
                line.Margin = new Thickness(active ? 1 : 2, 0, 0, 0);
                line.Background = active ? Personalization.Current.AccentBrush : B(LeftSide ? Theme.SideEdge : ControlLine);
                ToolTipService.SetIsEnabled(this, !IsMouseCaptured);
            }
        }
    }
}
