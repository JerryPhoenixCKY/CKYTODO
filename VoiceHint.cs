using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;

namespace Dayfold
{
    public static partial class Editors
    {
        // This belongs to the editor's visual tree. Moving, scaling or hiding the
        // editor cannot leave an independent popup behind.
        private sealed class VoiceHint
        {
            readonly EditorDialog dialog;
            readonly Button anchor;
            readonly Grid popup = new Grid { VerticalAlignment = VerticalAlignment.Top,
                HorizontalAlignment = HorizontalAlignment.Right, Visibility = Visibility.Collapsed };
            readonly TextBlock heading = VoiceText("", true), timer = VoiceText("", true);
            readonly StackPanel details = new StackPanel { Margin = new Thickness(12, 8, 12, 9) };
            readonly ScrollViewer scroller;
            readonly Button dismiss;
            readonly Border indicator;
            readonly TextBlock maximum = VoiceText(" / 05:00", true);
            double desiredWidth;
            internal bool Visible { get { return popup.Visibility == Visibility.Visible; } }

            internal VoiceHint(EditorDialog dialog, Button anchor, Action cancel)
            {
                this.dialog = dialog; this.anchor = anchor;
                AutomationProperties.SetAutomationId(popup, "VoiceHint");
                AutomationProperties.SetAutomationId(heading, "VoiceStatus");
                AutomationProperties.SetAutomationId(timer, "VoiceElapsed");
                var content = new DockPanel();
                var top = new DockPanel { Background = DialogTheme.Selected, LastChildFill = true };
                dismiss = Link("×", "VoiceDismiss", cancel);
                var symbol = (TextBlock)dismiss.Content;
                symbol.FontFamily = new FontFamily("Segoe UI"); symbol.FontSize = 18;
                symbol.TextDecorations = null;
                dismiss.Width = 32; dismiss.MinHeight = 30;
                DockPanel.SetDock(dismiss, Dock.Right); top.Children.Add(dismiss);
                indicator = new Border { Width = 9, Height = 9, Margin = new Thickness(12, 0, 8, 0),
                    Background = Accent, BorderBrush = Ink, BorderThickness = new Thickness(1) };
                top.Children.Add(indicator);
                timer.FontFamily = Brand.Mono; timer.FontSize = 12;
                timer.Margin = new Thickness(6, 0, 0, 0);
                maximum.FontFamily = Brand.Mono; maximum.FontSize = 12;
                DockPanel.SetDock(maximum, Dock.Right); top.Children.Add(maximum);
                DockPanel.SetDock(timer, Dock.Right); top.Children.Add(timer);
                top.Children.Add(heading);
                DockPanel.SetDock(top, Dock.Top);
                content.Children.Add(top);
                scroller = DialogTheme.VerticalScroll(details, focusable: false);
                content.Children.Add(scroller);
                popup.Children.Add(new Border { Background = DialogTheme.Shadow, Margin = new Thickness(3, 10, 0, 0) });
                popup.Children.Add(new Border { Background = Paper, Child = content, BorderBrush = Ink,
                    BorderThickness = new Thickness(1.5), Margin = new Thickness(0, 7, 3, 3) });
                popup.Children.Add(new System.Windows.Shapes.Path { HorizontalAlignment = HorizontalAlignment.Right,
                    VerticalAlignment = VerticalAlignment.Top, Margin = new Thickness(0, 0, 19, 0),
                    Data = Geometry.Parse("M0,8 L8,0 L16,8 Z"), Fill = Ink });
                dialog.layers.Children.Add(popup);
            }

            static Button Link(string label, string id, Action click)
            {
                var text = VoiceText(label, true);
                text.TextDecorations = TextDecorations.Underline;
                text.HorizontalAlignment = HorizontalAlignment.Center;
                text.Foreground = DialogTheme.Link;
                var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
                var button = new Button { Content = text, HorizontalAlignment = HorizontalAlignment.Left,
                    Cursor = Cursors.Hand, MinHeight = 23, Template = new ControlTemplate(typeof(Button)) { VisualTree = presenter } };
                button.MouseEnter += delegate { text.Foreground = Ink; };
                button.MouseLeave += delegate { text.Foreground = DialogTheme.Link; };
                button.Click += delegate { click(); };
                AutomationProperties.SetName(button, label);
                AutomationProperties.SetAutomationId(button, id);
                return button;
            }

            internal void Show(string caption, bool recording, string closeLabel)
            {
                details.Children.Clear();
                if (recording) details.Children.Add(RecordingFields());
                scroller.ScrollToTop();
                heading.Text = caption;
                indicator.Opacity = 1;
                indicator.Background = recording ? DialogTheme.Error : Accent;
                timer.Text = "";
                timer.Visibility = recording ? Visibility.Visible : Visibility.Collapsed;
                dismiss.ToolTip = closeLabel + "  (Esc)";
                AutomationProperties.SetName(dismiss, closeLabel);
                desiredWidth = recording ? (UiLang.En ? 390 : 350) : 310;
                if (!Visible) {
                    popup.Visibility = Visibility.Visible;
                    popup.LayoutUpdated += Reposition;
                }
                Reposition(null, null);
            }

            internal void Elapsed(TimeSpan duration)
            {
                timer.Text = duration.ToString(@"mm\:ss");
                if (!Personalization.ReduceMotion && SystemParameters.ClientAreaAnimation)
                    indicator.Opacity = duration.Milliseconds < 500 ? 1 : .45;
            }

            static WrapPanel RecordingFields()
            {
                var fields = new WrapPanel { Margin = new Thickness(-2) };
                foreach (string name in new[] {
                    UiLang.Pick("任务", "Task"), UiLang.Pick("清单", "List"),
                    UiLang.Pick("重要程度", "Priority"), UiLang.Pick("时间", "Time"),
                    UiLang.Pick("重复", "Repeat"), UiLang.Pick("提醒", "Reminder"), UiLang.Pick("子步骤", "Steps")
                }) {
                    var label = VoiceText(name);
                    label.Foreground = Ink;
                    fields.Children.Add(new Border { Background = DialogTheme.Tint, Child = label,
                        BorderBrush = Line, BorderThickness = new Thickness(1),
                        Margin = new Thickness(2), Padding = new Thickness(5, 2, 5, 2) });
                }
                fields.SizeChanged += delegate(object sender, SizeChangedEventArgs e) {
                    if (!e.WidthChanged) return;
                    var padding = e.NewSize.Width < 200 ? new Thickness(2, 1, 2, 1) : new Thickness(5, 2, 5, 2);
                    foreach (Border field in fields.Children) field.Padding = padding;
                };
                return fields;
            }

            internal void Lines(string text)
            {
                details.Children.Add(VoiceText(text));
            }

            internal void Offer(string label, string id, Action click)
            {
                var link = Link(label, id, click);
                link.Margin = new Thickness(0, 4, 0, 0);
                details.Children.Add(link);
            }

            void Reposition(object sender, EventArgs args)
            {
                var layer = dialog.layers;
                if (!anchor.IsLoaded || !Visible || layer.ActualWidth < 1) return;
                var point = anchor.TranslatePoint(new Point(anchor.ActualWidth, anchor.ActualHeight), layer);
                double top = Math.Max(0, Math.Round(point.Y) + 5);
                double right = Math.Max(5, Math.Round(layer.ActualWidth - point.X) - 8);
                double width = Math.Max(1, Math.Min(desiredWidth, layer.ActualWidth - right - 6));
                maximum.Visibility = timer.Visibility == Visibility.Visible && width >= 245 ? Visibility.Visible : Visibility.Collapsed;
                double height = Math.Max(0, layer.ActualHeight - top - 5);
                if (popup.Width != width) popup.Width = width;
                if (popup.MaxHeight != height) popup.MaxHeight = height;
                var margin = new Thickness(0, top, right, 0);
                if (popup.Margin != margin) popup.Margin = margin;
            }

            internal bool ContainsMouse { get { return popup.IsMouseOver || anchor.IsMouseOver; } }

            internal void Hide()
            {
                if (!Visible) return;
                popup.LayoutUpdated -= Reposition;
                popup.Visibility = Visibility.Collapsed;
                indicator.Opacity = 1;
                details.Children.Clear();
            }
        }
    }
}
