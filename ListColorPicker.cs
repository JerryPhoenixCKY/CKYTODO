using System;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

namespace Dayfold
{
    public static partial class Editors
    {
        private sealed class ListColorPicker
        {
            readonly string original;
            readonly UniformGrid strip = new UniformGrid { Columns = 10, Margin = new Thickness(-3, 0, -3, 7) };
            readonly Border preview = new Border { Width = 15, Height = 15, BorderBrush = Ink, BorderThickness = new Thickness(1) };
            readonly TextBlock name = new TextBlock { Margin = new Thickness(7, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap };
            readonly Button reset;
            internal readonly StackPanel Panel = new StackPanel();
            internal readonly TextBox Hex;
            internal string Value { get; private set; }

            internal ListColorPicker(string initial)
            {
                original = TodoList.ValidColor(initial) ? initial : Personalization.Current.Accent;
                Hex = Input(original, UiLang.Pick("清单色号", "List color code"));
                Hex.FontFamily = Brand.Mono;
                Hex.FontSize = 13;
                Hex.Width = 102;
                Hex.ToolTip = UiLang.Pick("输入六位色号，例如 #A882FF", "Enter six hex digits, such as #A882FF");
                Hex.GotKeyboardFocus += delegate { Hex.SelectAll(); };
                reset = DialogTheme.Button(UiLang.Pick("还原", "Revert"), DialogTheme.Surface, Ink);
                reset.Margin = new Thickness(7, 0, 0, 0);
                reset.ToolTip = UiLang.Pick("还原原色 ", "Restore original color ") + original;
                reset.Click += delegate { Hex.Text = original; };

                Add(Brand.Accent, "香芋紫", "Lilac");
                Add("#DE95F5", "兰花紫", "Orchid");
                Add(Brand.Rose, "樱花粉", "Rose");
                Add("#FF8279", "珊瑚红", "Coral");
                Add(Brand.Apricot, "杏子橙", "Apricot");
                Add("#FFD761", "蜂蜜黄", "Honey");
                Add(Brand.TaskGreen, "青柠绿", "Lime");
                Add(Brand.Mint, "薄荷绿", "Mint");
                Add(Brand.Sky, "晴空蓝", "Sky");
                Add("#889EFF", "长春花蓝", "Periwinkle");
                Panel.Children.Add(strip);

                var info = new Grid();
                info.ColumnDefinitions.Add(new ColumnDefinition());
                info.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                info.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                info.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var caption = new DockPanel { VerticalAlignment = VerticalAlignment.Center };
                caption.Children.Add(preview);
                caption.Children.Add(name);
                info.Children.Add(caption);
                var controls = new StackPanel { Orientation = Orientation.Horizontal };
                controls.Children.Add(Hex);
                controls.Children.Add(reset);
                Grid.SetColumn(controls, 1);
                info.Children.Add(controls);
                Panel.Children.Add(info);
                Panel.SizeChanged += delegate {
                    bool stacked = Panel.ActualWidth < 305;
                    strip.Columns = Panel.ActualWidth < 370 ? 5 : 10;
                    Grid.SetColumnSpan(caption, stacked ? 2 : 1);
                    Grid.SetRow(controls, stacked ? 1 : 0);
                    Grid.SetColumn(controls, stacked ? 0 : 1);
                    Grid.SetColumnSpan(controls, stacked ? 2 : 1);
                    caption.Margin = new Thickness(0, 0, 0, stacked ? 6 : 0);
                };
                Hex.TextChanged += delegate { Update(); };
                Update();
            }

            void Add(string color, string zh, string en)
            {
                string label = UiLang.Pick(zh, en);
                var swatch = new RadioButton {
                    Tag = color, Height = 38, Margin = new Thickness(3, 0, 3, 4),
                    Cursor = Cursors.Hand, ToolTip = label + "  " + color, GroupName = "ListColor",
                    Background = DialogTheme.Paint(color), Style = DialogTheme.Style("Swatch")
                };
                AutomationProperties.SetName(swatch, label);
                AutomationProperties.SetAutomationId(swatch, "ListColor-" + color.Substring(1));
                swatch.Checked += delegate {
                    if (!String.Equals(Value, color, StringComparison.OrdinalIgnoreCase)) Hex.Text = color;
                };
                strip.Children.Add(swatch);
            }

            void Update()
            {
                string color = Hex.Text.Trim();
                if (color.Length == 6) color = "#" + color;
                if (!TodoList.ValidColor(color)) Value = null;
                else Value = String.Equals(original, color, StringComparison.OrdinalIgnoreCase) ? original : color.ToUpperInvariant();
                reset.IsEnabled = Value != original;
                preview.Background = Value == null ? Brushes.Transparent : DialogTheme.Paint(Value);
                name.Foreground = Value == null ? DialogTheme.Error : Ink;
                name.Text = Value == null ? UiLang.Pick("需六位色号", "Six hex digits required") : UiLang.Pick("自定义", "Custom");
                var theme = Array.Find(Personalization.Choices, choice => String.Equals(Value, choice.Accent, StringComparison.OrdinalIgnoreCase));
                if (theme != null) name.Text = theme.Name;
                foreach (RadioButton swatch in strip.Children) {
                    bool active = String.Equals(Value, (string)swatch.Tag, StringComparison.OrdinalIgnoreCase);
                    swatch.IsChecked = active;
                    if (active) name.Text = AutomationProperties.GetName(swatch);
                }
            }
        }
    }
}
