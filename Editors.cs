using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace Dayfold
{
    internal static class DialogTheme
    {
        internal static readonly Brush Ink = Paint("#30253E"), Purple = Paint(Brand.Accent), Link = Paint("#624094"),
            Canvas = Paint("#F8F6FC"), Lavender = Paint("#EEE6FC"),
            Line = Paint("#DDD6E8"), FieldLine = Paint("#BFB5CE"), Muted = Paint("#645A72"), Error = Paint("#A32D54");
        internal static readonly FontFamily Mono = Brand.Font;
        private static readonly ResourceDictionary Styles = CreateStyles();

        internal static Brush Paint(string color)
        {
            SolidColorBrush brush = (SolidColorBrush)new BrushConverter().ConvertFromString(color);
            brush.Freeze();
            return brush;
        }

        internal static Style Style(string key) { return (Style)Styles[key]; }

        private static ResourceDictionary CreateStyles()
        {
            var parsed = (ResourceDictionary)XamlReader.Parse(StyleMarkup.Replace("ACCENT_COLOR", Brand.Accent));
            var result = new ResourceDictionary();
            foreach (string key in parsed.Keys)
            {
                var basis = (Style)parsed[key];
                var themed = new Style(basis.TargetType, basis);
                themed.Setters.Add(new Setter(Control.FontFamilyProperty, Brand.Font));
                result.Add(key, themed);
            }
            return result;
        }

        internal static Button Button(string text, Brush bg, Brush fg)
        {
            bool flat = bg == Brushes.Transparent;
            Button button = new Button
            {
                Content = text, Background = bg, Foreground = fg, BorderBrush = bg == Purple ? Purple : Line,
                BorderThickness = new Thickness(flat ? 0 : 1), Padding = new Thickness(12, 5, 12, 5),
                MinHeight = 31, Cursor = Cursors.Hand, FontSize = 13, FontWeight = FontWeights.SemiBold,
                Style = Style("Action")
            };
            return button;
        }

        internal static Border Header(string title, string icon)
        {
            DockPanel row = new DockPanel { Margin = new Thickness(24, 13, 25, 13) };
            Border tile = new Border
            {
                Width = 36, Height = 36, Background = Lavender, CornerRadius = new CornerRadius(8), Margin = new Thickness(0, 0, 12, 0),
                Child = new TextBlock
                {
                    Text = icon, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 17, Foreground = Link,
                    VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
                }
            };
            DockPanel.SetDock(tile, Dock.Left);
            row.Children.Add(tile);
            row.Children.Add(new TextBlock { Text = title, Foreground = Ink, FontSize = 22,
                FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            return new Border { Background = Brushes.White, BorderBrush = Line, BorderThickness = new Thickness(0, 0, 0, 1), Child = row };
        }

        private const string StyleMarkup = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style x:Key='Action' TargetType='Button'>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
      <Grid>
        <Border x:Name='Frame' CornerRadius='7' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='{TemplateBinding BorderThickness}' Background='{TemplateBinding Background}'/>
        <Border x:Name='Hover' Background='#18A882FF' CornerRadius='7' Visibility='Hidden' IsHitTestVisible='False'/>
        <ContentPresenter Margin='{TemplateBinding Padding}' HorizontalAlignment='Center' VerticalAlignment='Center' RecognizesAccessKey='True'/>
        <Border x:Name='Focus' Margin='2' CornerRadius='5' BorderThickness='2' IsHitTestVisible='False' Visibility='Hidden'/>
      </Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Hover' Property='Visibility' Value='Visible'/><Setter TargetName='Frame' Property='BorderBrush' Value='ACCENT_COLOR'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Focus' Property='Visibility' Value='Visible'/><Setter TargetName='Focus' Property='BorderBrush' Value='{Binding Foreground, RelativeSource={RelativeSource TemplatedParent}}'/></Trigger>
        <Trigger Property='IsPressed' Value='True'><Setter TargetName='Hover' Property='Visibility' Value='Visible'/><Setter TargetName='Hover' Property='Background' Value='#32452B60'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.42'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Input' TargetType='TextBox'>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'>
      <Border x:Name='Frame' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='7'>
        <ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' Focusable='False'/>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Frame' Property='BorderBrush' Value='ACCENT_COLOR'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Frame' Property='BorderBrush' Value='#7952AE'/><Setter TargetName='Frame' Property='BorderThickness' Value='2'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.52'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='ChoiceItem' TargetType='ComboBoxItem'>
    <Setter Property='FontSize' Value='13'/><Setter Property='Foreground' Value='#241637'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'>
      <Border x:Name='Item' Background='White' CornerRadius='4' Padding='9,6'>
        <TextBlock Text='{TemplateBinding Content}' TextTrimming='CharacterEllipsis' ToolTip='{TemplateBinding Content}'/>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsSelected' Value='True'><Setter TargetName='Item' Property='Background' Value='#EEE6FC'/><Setter Property='FontWeight' Value='Bold'/></Trigger>
        <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Item' Property='Background' Value='ACCENT_COLOR'/><Setter Property='Foreground' Value='#241637'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.5'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Choice' TargetType='ComboBox'>
    <Setter Property='MaxDropDownHeight' Value='255'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'>
      <Grid>
        <Border x:Name='Frame' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='7'/>
        <DockPanel Margin='10,2' IsHitTestVisible='False'>
          <Path DockPanel.Dock='Right' Data='M0,0 L4,4 L8,0' Stroke='#563193' StrokeThickness='1.5' VerticalAlignment='Center' Margin='6,0,1,0'/>
          <ContentPresenter Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' VerticalAlignment='Center' ClipToBounds='True'/>
        </DockPanel>
        <ToggleButton Focusable='False' IsTabStop='False' Cursor='Hand' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
          <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border Background='Transparent'/></ControlTemplate></ToggleButton.Template>
        </ToggleButton>
        <Popup x:Name='PART_Popup' Placement='Bottom' AllowsTransparency='True' Focusable='False' IsOpen='{TemplateBinding IsDropDownOpen}'>
          <Border Width='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' MaxHeight='{TemplateBinding MaxDropDownHeight}' Margin='0,2,0,1' Background='White' RenderOptions.ClearTypeHint='Enabled' BorderBrush='#BFB5CE' BorderThickness='1' CornerRadius='7' Padding='3'>
            <ScrollViewer HorizontalScrollBarVisibility='Disabled' VerticalScrollBarVisibility='Auto' CanContentScroll='True'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer>
          </Border>
        </Popup>
      </Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Frame' Property='BorderBrush' Value='ACCENT_COLOR'/></Trigger>
        <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='Frame' Property='BorderBrush' Value='#7952AE'/><Setter TargetName='Frame' Property='BorderThickness' Value='2'/></Trigger>
        <Trigger Property='IsDropDownOpen' Value='True'><Setter TargetName='Frame' Property='Background' Value='#F0E9FC'/><Setter TargetName='Frame' Property='BorderBrush' Value='ACCENT_COLOR'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.48'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Day' TargetType='CalendarDayButton'>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='MinWidth' Value='30'/><Setter Property='MinHeight' Value='27'/><Setter Property='Foreground' Value='#241637'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CalendarDayButton'>
      <Border x:Name='Cell' Background='Transparent' BorderThickness='1' BorderBrush='Transparent' CornerRadius='5'>
        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsInactive' Value='True'><Setter Property='Foreground' Value='#82768A'/></Trigger>
        <Trigger Property='IsToday' Value='True'><Setter TargetName='Cell' Property='BorderBrush' Value='ACCENT_COLOR'/></Trigger>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Cell' Property='Background' Value='#E4D7FC'/></Trigger>
        <Trigger Property='IsSelected' Value='True'><Setter TargetName='Cell' Property='Background' Value='ACCENT_COLOR'/><Setter Property='Foreground' Value='#241637'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Cell' Property='BorderBrush' Value='#241637'/><Setter TargetName='Cell' Property='BorderThickness' Value='2'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='StepCheck' TargetType='CheckBox'>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'>
      <Border x:Name='Box' HorizontalAlignment='Left' VerticalAlignment='Center' Width='18' Height='18' CornerRadius='5' BorderThickness='1' BorderBrush='#877794' Background='White'>
        <Path x:Name='Tick' Data='M0,4 L3,7 L9,0' Stroke='#241637' StrokeThickness='2' HorizontalAlignment='Center' VerticalAlignment='Center' Visibility='Hidden'/>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='BorderBrush' Value='ACCENT_COLOR'/><Setter TargetName='Box' Property='Background' Value='#E4D7FC'/></Trigger>
        <Trigger Property='IsChecked' Value='True'><Setter TargetName='Box' Property='Background' Value='ACCENT_COLOR'/><Setter TargetName='Tick' Property='Visibility' Value='Visible'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Box' Property='BorderBrush' Value='#241637'/><Setter TargetName='Box' Property='BorderThickness' Value='2'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Setting' TargetType='CheckBox'>
    <Setter Property='Foreground' Value='#241637'/><Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'>
      <Border x:Name='Frame' BorderThickness='1' BorderBrush='Transparent' Background='White' CornerRadius='6' Padding='4,7'>
        <DockPanel>
          <Border x:Name='Track' DockPanel.Dock='Right' Width='40' Height='22' Margin='12,0,0,0' VerticalAlignment='Center' Background='#EEE9F4' CornerRadius='11' BorderBrush='#756284' BorderThickness='1'>
            <Border x:Name='Thumb' VerticalAlignment='Center' HorizontalAlignment='Left' Width='14' Height='14' Margin='3,0' Background='#756284' CornerRadius='7'/>
          </Border>
          <ContentPresenter VerticalAlignment='Center' RecognizesAccessKey='True'/>
        </DockPanel>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Frame' Property='Background' Value='#F2ECFC'/><Setter TargetName='Frame' Property='BorderBrush' Value='ACCENT_COLOR'/></Trigger>
        <Trigger Property='IsChecked' Value='True'><Setter TargetName='Track' Property='Background' Value='ACCENT_COLOR'/><Setter TargetName='Thumb' Property='HorizontalAlignment' Value='Right'/><Setter TargetName='Thumb' Property='Background' Value='#241637'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Frame' Property='BorderBrush' Value='ACCENT_COLOR'/><Setter TargetName='Frame' Property='BorderThickness' Value='2'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.48'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
</ResourceDictionary>";
    }

    public static class Editors
    {
        private static readonly Brush Ink = DialogTheme.Ink;
        private static readonly Brush Muted = DialogTheme.Muted;
        private static readonly Brush Line = DialogTheme.Line;
        private static readonly Brush Paper = DialogTheme.Canvas;
        private static readonly Brush Accent = DialogTheme.Purple;
        private static readonly Brush Tint = DialogTheme.Lavender;
        private static readonly string[] RepeatKeys = { "none", "daily", "weekly", "monthly" };

        public static bool Task(Window owner, AppState state, TodoItem draft, bool existing, out bool delete)
        {
            EditorDialog dialog = new EditorDialog(owner, existing ? "编辑任务" : "新建任务", existing ? "保存更改" : "创建任务", 795, state.Options.FontScalePercent);
            TextBox title = Input(draft.Title, "任务名称");
            title.Height = 42;
            title.FontSize = 17;
            title.FontWeight = FontWeights.SemiBold;
            dialog.Field("任务名称", title);

            List<TodoList> lists = state.Lists.ToList();
            ComboBox category = Choices(lists.Select(x => x.Title), lists.FindIndex(x => x.Id == draft.ListId), "所属清单");
            if (category.SelectedIndex < 0 && lists.Count > 0)
                category.SelectedIndex = Math.Max(0, lists.FindIndex(x => x.Id == "inbox"));
            ComboBox priority = Choices(new[] { "普通", "重要", "紧急" }, Math.Max(0, Math.Min(2, draft.Priority)), "重要程度");
            dialog.Pair("所属清单", category, "重要程度", priority);

            DueField due = new DueField(draft.Due, draft.Timed, WorkspaceOptions.FirstWeekday(state.Options), state.Options.FontScalePercent);
            dialog.Field("截止日期与时间", due.Panel);
            ComboBox repeat = Choices(new[] { "不重复", "每天", "每周", "每月" },
                Math.Max(0, Array.IndexOf(RepeatKeys, draft.Repeat)), "重复周期");
            List<int> reminderValues = AppOptions.ReminderChoices.ToList();
            if (draft.ReminderMinutes >= 0 && !reminderValues.Contains(draft.ReminderMinutes))
                reminderValues.Add(draft.ReminderMinutes);
            ComboBox reminder = Choices(reminderValues.Select(ReminderLabel),
                Math.Max(0, reminderValues.IndexOf(draft.ReminderMinutes)), "提醒");
            var options = state.Options;
            reminder.ToolTip = "全天任务以当天 " + options.AllDayReminderHour.ToString("00", CultureInfo.InvariantCulture) + ":00 计算提醒时间";
            if (!existing && !draft.Due.HasValue && draft.ReminderMinutes < 0 && options.DefaultReminder >= 0)
                ApplyReminderOnDate(due, reminder, reminderValues.IndexOf(options.DefaultReminder));
            dialog.Pair("重复周期", repeat, "提醒", reminder);

            StepEditor steps = new StepEditor(draft.Steps);
            dialog.Field("子步骤", steps.Panel);

            TextBox notes = Input(draft.Notes, "备注");
            notes.AcceptsReturn = true;
            notes.TextWrapping = TextWrapping.Wrap;
            notes.Height = 68;
            notes.VerticalContentAlignment = VerticalAlignment.Top;
            notes.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            dialog.Field("备注", notes);
            TextBox tags = Input(draft.Tags, "标签");
            dialog.Field("标签", tags);

            dialog.OnSave = delegate
            {
                if (String.IsNullOrWhiteSpace(title.Text))
                    return dialog.Fail("请输入任务名称。", title);
                if (category.SelectedIndex < 0)
                    return dialog.Fail("请选择任务所属的清单。", category);
                if (priority.SelectedIndex < 0) return dialog.Fail("请选择重要程度。", priority);
                if (repeat.SelectedIndex < 0) return dialog.Fail("请选择重复周期。", repeat);
                if (reminder.SelectedIndex < 0) return dialog.Fail("请选择提醒时间。", reminder);
                DateTime? deadline;
                if (!due.Read(dialog, out deadline)) return false;
                int lead = reminderValues[reminder.SelectedIndex];
                if (!deadline.HasValue && (repeat.SelectedIndex > 0 || lead >= 0))
                    return dialog.Fail("请先填写截止日期，以便安排重复任务或提醒。", due.DateBox);

                draft.Title = title.Text.Trim();
                draft.ListId = lists[category.SelectedIndex].Id;
                draft.Priority = priority.SelectedIndex;
                draft.Due = deadline;
                draft.HasDueTime = due.HasTime;
                draft.Repeat = RepeatKeys[repeat.SelectedIndex];
                draft.ReminderMinutes = lead;
                draft.Notes = notes.Text.Trim();
                draft.Tags = tags.Text.Trim();
                draft.Steps = steps.Read();
                return true;
            };
            if (existing)
            {
                int count = draft.Steps == null ? 0 : draft.Steps.Count;
                string impact = count == 0 ? "这项任务将从待办列表中删除。" :
                    "任务及其 " + count + " 个子步骤会一并删除。";
                dialog.EnableDelete("删除任务", draft.Title, impact);
            }
            return dialog.Open(title, out delete);
        }

        public static bool List(Window owner, AppState state, TodoList draft, bool existing, out bool delete)
        {
            EditorDialog dialog = new EditorDialog(owner, existing ? "编辑清单" : "新建清单", existing ? "保存更改" : "创建清单", 458, state.Options.FontScalePercent);
            TextBox title = Input(draft.Title, "清单名称");
            title.Height = 42;
            title.FontSize = 17;
            title.FontWeight = FontWeights.SemiBold;
            dialog.Field("清单名称", title);
            DueField due = new DueField(draft.Due, draft.Timed, WorkspaceOptions.FirstWeekday(state.Options), state.Options.FontScalePercent);
            dialog.Field("清单截止日期与时间", due.Panel);

            string[] colors = { Brand.Accent, "#D75239", "#B48726", "#64834E", "#408274", "#507DA6", "#7365A2", "#AA6689", "#727C77" };
            string[] colorLabels = { "鸢尾紫", "朱红", "金黄", "草绿", "青绿", "湖蓝", "紫罗兰", "蔷薇", "石灰" };
            string selected = ValidColor(draft.Color) ? draft.Color : colors[0];
            WrapPanel palette = new WrapPanel();
            List<string> available = colors.ToList();
            if (!available.Contains(selected, StringComparer.OrdinalIgnoreCase))
                available.Insert(0, selected);
            foreach (string color in available)
            {
                string value = color;
                int index = Array.IndexOf(colors, color);
                string label = index < 0 ? "当前颜色" : colorLabels[index];
                RadioButton swatch = new RadioButton
                {
                    Width = 37, Height = 36, Margin = new Thickness(0, 0, 5, 4),
                    Cursor = Cursors.Hand, ToolTip = label, GroupName = "ListColor",
                    Background = DialogTheme.Paint(value), Template = SwatchTemplate()
                };
                AutomationProperties.SetName(swatch, label);
                swatch.Checked += delegate { selected = value; };
                swatch.IsChecked = String.Equals(value, selected, StringComparison.OrdinalIgnoreCase);
                palette.Children.Add(swatch);
            }
            dialog.Field("清单颜色", palette);
            dialog.OnSave = delegate
            {
                if (String.IsNullOrWhiteSpace(title.Text)) return dialog.Fail("请输入清单名称。", title);
                DateTime? deadline;
                if (!due.Read(dialog, out deadline)) return false;
                draft.Title = title.Text.Trim();
                draft.Color = selected;
                draft.Due = deadline;
                draft.HasDueTime = due.HasTime;
                return true;
            };
            if (existing && draft.Id != "inbox")
            {
                TodoList inbox = state.Lists.FirstOrDefault(x => x.Id == "inbox");
                string inboxName = inbox == null ? "收集箱" : inbox.Title;
                int count = state.Tasks.Count(x => x.ListId == draft.Id);
                string impact = count > 0 ? "清单中的 " + count + " 个任务会移入「" + inboxName + "」。" :
                    "这是一个空清单，删除后会从「我的清单」移除。";
                dialog.EnableDelete("删除清单", draft.Title, impact);
            }
            return dialog.Open(title, out delete);
        }

        private static string ReminderLabel(int value)
        {
            if (value < 0) return "不提醒";
            if (value == 0) return "截止时";
            if (value % 1440 == 0) return "提前 " + value / 1440 + " 天";
            if (value % 60 == 0) return "提前 " + value / 60 + " 小时";
            return "提前 " + value + " 分钟";
        }

        private static void ApplyReminderOnDate(DueField due, ComboBox reminder, int defaultIndex)
        {
            if (defaultIndex < 0) return;
            bool automaticChange = false, manualChoice = false;
            reminder.SelectionChanged += delegate { if (!automaticChange) manualChoice = true; };
            // Explicitly choosing the currently selected “不提醒” does not raise SelectionChanged.
            var choices = new Style(typeof(ComboBoxItem), reminder.ItemContainerStyle);
            choices.Setters.Add(new EventSetter(UIElement.PreviewMouseLeftButtonDownEvent, new MouseButtonEventHandler(delegate { manualChoice = true; })));
            reminder.ItemContainerStyle = choices;
            reminder.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (reminder.IsDropDownOpen && (e.Key == Key.Enter || e.Key == Key.Space)) manualChoice = true;
            };
            due.DateBox.TextChanged += delegate {
                if (manualChoice) return;
                automaticChange = true;
                try { reminder.SelectedIndex = due.HasValidDate ? defaultIndex : 0; }
                finally { automaticChange = false; }
            };
        }

        private static bool ValidColor(string value)
        {
            if (value == null || value.Length != 7 || value[0] != '#') return false;
            int rgb;
            return Int32.TryParse(value.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb);
        }

        private static TextBox Input(string value, string accessibleName)
        {
            TextBox field = new TextBox
            {
                Text = value ?? "", MinHeight = 36, Padding = new Thickness(9, 4, 9, 4), FontSize = 14,
                Background = Brushes.White, Foreground = Ink, BorderBrush = DialogTheme.FieldLine,
                CaretBrush = DialogTheme.Link, SelectionBrush = Accent, SelectionOpacity = .30,
                Style = DialogTheme.Style("Input"),
                VerticalContentAlignment = VerticalAlignment.Center
            };
            AutomationProperties.SetName(field, accessibleName);
            return field;
        }

        private static ComboBox Choices(IEnumerable<string> names, int selected, string accessibleName)
        {
            ComboBox box = new ComboBox
            {
                ItemsSource = names.ToList(), SelectedIndex = selected, MinHeight = 36,
                Padding = new Thickness(7, 3, 6, 3), FontSize = 13, VerticalContentAlignment = VerticalAlignment.Center,
                Background = Brushes.White, BorderBrush = DialogTheme.FieldLine, Foreground = Ink,
                Style = DialogTheme.Style("Choice"), ItemContainerStyle = DialogTheme.Style("ChoiceItem")
            };
            box.ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel)));
            VirtualizingPanel.SetIsVirtualizing(box, true);
            VirtualizingPanel.SetVirtualizationMode(box, VirtualizationMode.Recycling);
            AutomationProperties.SetName(box, accessibleName);
            return box;
        }

        private static Button Action(string text, Brush bg, Brush fg)
        {
            return DialogTheme.Button(text, bg, fg);
        }

        private static ControlTemplate SwatchTemplate()
        {
            FrameworkElementFactory ring = new FrameworkElementFactory(typeof(Border), "Ring");
            ring.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            ring.SetValue(Border.BorderThicknessProperty, new Thickness(2));
            ring.SetValue(Border.PaddingProperty, new Thickness(3));
            ring.SetValue(Border.BorderBrushProperty, Brushes.Transparent);
            ring.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            FrameworkElementFactory color = new FrameworkElementFactory(typeof(Border));
            color.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
            color.SetValue(Border.BackgroundProperty, new TemplateBindingExtension(Control.BackgroundProperty));
            ring.AppendChild(color);
            ControlTemplate template = new ControlTemplate(typeof(RadioButton)) { VisualTree = ring };
            Trigger active = new Trigger { Property = ToggleButton.IsCheckedProperty, Value = true };
            active.Setters.Add(new Setter(Border.BorderBrushProperty, Ink, "Ring"));
            template.Triggers.Add(active);
            Trigger hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, Tint, "Ring"));
            template.Triggers.Add(hover);
            Trigger focus = new Trigger { Property = UIElement.IsKeyboardFocusedProperty, Value = true };
            focus.Setters.Add(new Setter(Border.BorderBrushProperty, Accent, "Ring"));
            template.Triggers.Add(focus);
            return template;
        }

        private sealed class EditorDialog
        {
            internal readonly Window Window;
            private readonly StackPanel body = new StackPanel { Margin = new Thickness(26, 16, 26, 6) };
            private readonly TextBlock error = new TextBlock
            {
                Foreground = DialogTheme.Error, TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 8)
            };
            private readonly Grid layers = new Grid();
            private readonly DockPanel form = new DockPanel { Background = Paper };
            private readonly Grid actions;
            private readonly Button save, cancel;
            private bool deleted;
            internal Func<bool> OnSave;

            internal EditorDialog(Window owner, string heading, string submit, double desiredHeight, int fontScalePercent)
            {
                Size area = WindowWorkArea.For(owner);
                double maxWidth = area.Width;
                double maxHeight = area.Height;
                bool useOwner = owner != null && owner.IsVisible;
                double initialSize = Math.Max(1, TextScale.Factor(fontScalePercent));
                Window = new Window
                {
                    Title = heading + " · CKYTODO", Width = Math.Min(552 * initialSize, maxWidth), Height = Math.Min(desiredHeight * initialSize, maxHeight),
                    MaxWidth = maxWidth, MaxHeight = maxHeight,
                    MinWidth = Math.Min(370, maxWidth), MinHeight = Math.Min(330, maxHeight),
                    WindowStartupLocation = useOwner ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen,
                    ShowInTaskbar = !useOwner, ResizeMode = ResizeMode.CanResize, Background = Paper, Foreground = Ink,
                    FontFamily = Brand.Font, FontSize = 13,
                    Language = XmlLanguage.GetLanguage("zh-CN"), UseLayoutRounding = true
                };
                TextOptions.SetTextFormattingMode(Window, TextFormattingMode.Display);
                if (useOwner) Window.Owner = owner;
                WindowWorkArea.Track(Window, delegate(Size work) {
                    Window.MinWidth = Math.Min(370, work.Width); Window.MinHeight = Math.Min(330, work.Height);
                    Window.MaxWidth = work.Width; Window.MaxHeight = work.Height;
                });
                TextScale.Apply(layers, fontScalePercent);
                layers.Children.Add(form);
                Window.Content = layers;
                Border head = DialogTheme.Header(heading, heading.EndsWith("任务") ? "\uE70F" : "\uE8FD");
                DockPanel.SetDock(head, Dock.Top);
                form.Children.Add(head);

                StackPanel footContent = new StackPanel { Margin = new Thickness(24, 13, 24, 13) };
                footContent.Children.Add(error);
                actions = new Grid();
                actions.ColumnDefinitions.Add(new ColumnDefinition());
                actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                actions.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                actions.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                actions.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                footContent.Children.Add(actions);
                save = Action(submit, Accent, Ink);
                save.MinWidth = 88;
                save.Height = 36;
                save.ToolTip = "Ctrl + Enter";
                save.Click += delegate { Save(); };
                Grid.SetColumn(save, 2);
                actions.Children.Add(save);
                cancel = Action("取消", Brushes.White, Ink);
                cancel.Margin = new Thickness(0, 0, 8, 0);
                cancel.Click += delegate { Window.DialogResult = false; };
                Grid.SetColumn(cancel, 1);
                actions.Children.Add(cancel);
                Border foot = new Border { Child = footContent, Background = Brushes.White, BorderBrush = Line, BorderThickness = new Thickness(0, 1, 0, 0) };
                DockPanel.SetDock(foot, Dock.Bottom);
                form.Children.Add(foot);
                form.Children.Add(new ScrollViewer { Content = body, VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled });
                Window.KeyDown += delegate(object sender, KeyEventArgs e)
                {
                    // Let the input method and the focused text control process their keys first.
                    if (e.Key == Key.Enter && Keyboard.Modifiers == ModifierKeys.Control)
                    {
                        e.Handled = true;
                        Save();
                    }
                    else if (e.Key == Key.Escape && Keyboard.Modifiers == ModifierKeys.None)
                    {
                        e.Handled = true;
                        Window.DialogResult = false;
                    }
                };
            }

            private void Save()
            {
                error.Visibility = Visibility.Collapsed;
                if (OnSave != null && OnSave()) Window.DialogResult = true;
            }

            internal void EnableDelete(string label, string name, string impact)
            {
                Button remove = Action(label, Brushes.Transparent, DialogTheme.Error);
                remove.Padding = new Thickness(2, 5, 7, 5);
                remove.HorizontalAlignment = HorizontalAlignment.Left;
                actions.SizeChanged += delegate {
                    bool stack = actions.ActualWidth < 242;
                    Grid.SetRow(save, stack ? 1 : 0); Grid.SetRow(cancel, stack ? 1 : 0);
                    Grid.SetColumnSpan(remove, stack ? 3 : 1);
                };
                actions.Children.Add(remove);
                DeleteConfirmation prompt = null;
                Action<bool> finish = delegate(bool confirmed)
                {
                    if (prompt == null) return;
                    layers.Children.Remove(prompt);
                    prompt = null;
                    form.IsEnabled = true;
                    if (!confirmed) { remove.Focus(); return; }
                    deleted = true;
                    Window.DialogResult = true;
                };
                remove.Click += delegate
                {
                    if (prompt != null) return;
                    prompt = new DeleteConfirmation(label, name, impact, finish);
                    form.IsEnabled = false;
                    layers.Children.Add(prompt);
                    prompt.FocusCancel();
                };
                Window.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
                {
                    if (prompt != null) prompt.HandleKey(e);
                };
                Window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e)
                {
                    if (prompt == null) return;
                    e.Cancel = true;
                    finish(false);
                };
            }

            internal bool Fail(string message, Control field)
            {
                error.Text = message;
                error.Visibility = Visibility.Visible;
                field.Focus();
                field.BringIntoView();
                return false;
            }

            private static StackPanel Group(string label, FrameworkElement field)
            {
                StackPanel group = new StackPanel { Margin = new Thickness(0, 0, 0, 15) };
                group.Children.Add(new TextBlock
                {
                    Text = label, FontWeight = FontWeights.Bold, FontSize = 13,
                    Foreground = Ink, Margin = new Thickness(0, 0, 0, 5)
                });
                group.Children.Add(field);
                return group;
            }

            internal void Field(string label, FrameworkElement field) { body.Children.Add(Group(label, field)); }

            internal void Pair(string a, FrameworkElement first, string b, FrameworkElement second)
            {
                Grid row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(14) });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                var primary = Group(a, first);
                row.Children.Add(primary);
                StackPanel other = Group(b, second);
                Grid.SetColumn(other, 2);
                row.Children.Add(other);
                row.SizeChanged += delegate {
                    bool stack = row.ActualWidth < 285;
                    Grid.SetColumnSpan(primary, stack ? 3 : 1);
                    Grid.SetRow(other, stack ? 1 : 0); Grid.SetColumn(other, stack ? 0 : 2); Grid.SetColumnSpan(other, stack ? 3 : 1);
                };
                body.Children.Add(row);
            }

            internal bool Open(TextBox title, out bool delete)
            {
                FocusManager.SetFocusedElement(Window, title);
                Window.Loaded += delegate { title.Focus(); title.SelectAll(); };
                bool accepted = Window.ShowDialog() == true;
                delete = accepted && deleted;
                return accepted;
            }
        }

        private sealed class DueField
        {
            internal readonly StackPanel Panel = new StackPanel();
            internal readonly TextBox DateBox;
            private readonly TextBox clock;
            internal bool HasTime { get { return !String.IsNullOrWhiteSpace(clock.Text); } }
            internal bool HasValidDate { get { DateTime value; return TryDate(out value); } }
            private readonly string[] dateFormats = { "yyyy-MM-dd", "yyyy-M-d", "yyyy/MM/dd", "yyyy/M/d", "yyyy.M.d" };

            internal DueField(DateTime? initial, bool timed, DayOfWeek firstWeekday, int fontScalePercent)
            {
                DateBox = Input(initial.HasValue ? DateString(initial.Value) : "", "截止日期");
                DateBox.ToolTip = "可留空，也可输入年-月-日";
                clock = Input(initial.HasValue && timed ?
                    initial.Value.ToString("HH:mm", CultureInfo.InvariantCulture) : "", "截止时间");
                clock.ToolTip = "24 小时制，留空为全天";
                DateBox.FontFamily = clock.FontFamily = DialogTheme.Mono;
                Grid fields = new Grid();
                fields.ColumnDefinitions.Add(new ColumnDefinition());
                fields.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                fields.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(87) });
                fields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                fields.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                fields.Children.Add(WithHint(DateBox, "年-月-日"));
                Button pick = Action("选日期", Tint, Ink);
                pick.Margin = new Thickness(5, 0, 10, 0);
                pick.Padding = new Thickness(9, 3, 9, 3);
                Grid.SetColumn(pick, 1);
                Grid clockField = WithHint(clock, "时:分");
                Grid.SetColumn(clockField, 2);
                fields.Children.Add(pick);
                fields.Children.Add(clockField);
                fields.SizeChanged += delegate {
                    bool stack = fields.ActualWidth < 250;
                    fields.ColumnDefinitions[2].Width = new GridLength(stack ? 0 : 87);
                    Grid.SetRow(clockField, stack ? 1 : 0); Grid.SetColumn(clockField, stack ? 0 : 2); Grid.SetColumnSpan(clockField, stack ? 3 : 1);
                    clockField.Margin = stack ? new Thickness(0, 4, 0, 0) : new Thickness();
                };
                Panel.Children.Add(fields);
                WrapPanel quick = new WrapPanel { Margin = new Thickness(0, 6, 0, 0) };
                var today = AddShortcut(quick, "今天", delegate { DateBox.Text = DateString(DateTime.Today); });
                var tomorrow = AddShortcut(quick, "明天", delegate { DateBox.Text = DateString(DateTime.Today.AddDays(1)); });
                var clear = AddShortcut(quick, "清除", delegate { DateBox.Clear(); clock.Clear(); });
                clear.ToolTip = "清除截止日期和时间";
                Action syncShortcuts = delegate {
                    DateTime value;
                    bool dated = TryDate(out value);
                    MarkDate(today, dated && value == DateTime.Today);
                    MarkDate(tomorrow, dated && value == DateTime.Today.AddDays(1));
                    clear.IsEnabled = DateBox.Text.Length > 0 || clock.Text.Length > 0;
                };
                DateBox.TextChanged += delegate { syncShortcuts(); };
                clock.TextChanged += delegate { syncShortcuts(); };
                syncShortcuts();
                quick.Children.Add(new TextBlock
                {
                    Text = "时间可留空，表示全天", Foreground = Muted, FontSize = 11, VerticalAlignment = VerticalAlignment.Center,
                    Margin = new Thickness(5, 0, 0, 0)
                });
                Panel.Children.Add(quick);

                System.Windows.Controls.Calendar calendar = new System.Windows.Controls.Calendar
                {
                    FirstDayOfWeek = firstWeekday, Background = Brushes.White, Foreground = Ink,
                    FontFamily = Brand.Font,
                    BorderBrush = Ink, CalendarDayButtonStyle = DialogTheme.Style("Day"),
                    Language = XmlLanguage.GetLanguage("zh-CN")
                };
                TextScale.Apply(calendar, fontScalePercent);
                Popup popup = new Popup
                {
                    StaysOpen = false, PlacementTarget = DateBox, Placement = PlacementMode.Bottom,
                    Child = calendar, AllowsTransparency = true
                };
                pick.Click += delegate
                {
                    if (popup.IsOpen) { popup.IsOpen = false; return; }
                    DateTime current;
                    if (!TryDate(out current)) current = DateTime.Today;
                    calendar.DisplayMode = CalendarMode.Month;
                    calendar.DisplayDate = current;
                    calendar.SelectedDate = current;
                    popup.IsOpen = true;
                    calendar.Focus();
                };
                Action commitDate = delegate
                {
                    if (calendar.SelectedDate.HasValue) DateBox.Text = DateString(calendar.SelectedDate.Value);
                    popup.IsOpen = false;
                    pick.Focus();
                };
                calendar.AddHandler(UIElement.PreviewMouseLeftButtonUpEvent, new MouseButtonEventHandler(delegate(object sender, MouseButtonEventArgs e)
                {
                    DependencyObject hit = e.OriginalSource as DependencyObject;
                    while (hit is Visual && !(hit is CalendarDayButton)) hit = VisualTreeHelper.GetParent(hit);
                    if (hit is CalendarDayButton)
                    {
                        calendar.Dispatcher.BeginInvoke(DispatcherPriority.Background, commitDate);
                    }
                }), true);
                calendar.PreviewKeyDown += delegate(object sender, KeyEventArgs e)
                {
                    if (e.Key == Key.Enter && calendar.DisplayMode == CalendarMode.Month)
                    {
                        e.Handled = true; commitDate();
                    }
                    if (e.Key == Key.Escape) { e.Handled = true; popup.IsOpen = false; pick.Focus(); }
                };
                pick.Unloaded += delegate { popup.IsOpen = false; };
            }

            private static Button AddShortcut(WrapPanel panel, string text, Action callback)
            {
                Button button = Action(text, Brushes.White, DialogTheme.Link);
                button.Padding = new Thickness(9, 2, 9, 2);
                button.Margin = new Thickness(0, 0, 5, 2);
                button.FontSize = 12;
                button.MinHeight = 27;
                AutomationProperties.SetName(button, text);
                button.Click += delegate { callback(); };
                panel.Children.Add(button);
                return button;
            }

            private static void MarkDate(Button button, bool selected)
            {
                button.Background = selected ? Tint : Brushes.White;
                button.BorderBrush = selected ? Accent : Line;
                AutomationProperties.SetItemStatus(button, selected ? "已选" : "");
            }

            private static Grid WithHint(TextBox field, string hint)
            {
                Grid wrapper = new Grid();
                TextBlock watermark = new TextBlock
                {
                    Text = hint, Margin = new Thickness(10, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center,
                    Foreground = Muted, FontSize = 12, IsHitTestVisible = false,
                    Visibility = field.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed
                };
                field.TextChanged += delegate { watermark.Visibility = field.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
                wrapper.Children.Add(field);
                wrapper.Children.Add(watermark);
                return wrapper;
            }

            private static string DateString(DateTime value) { return value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture); }
            private bool TryDate(out DateTime value)
            {
                return DateTime.TryParseExact(DateBox.Text.Trim(), dateFormats, CultureInfo.InvariantCulture, DateTimeStyles.None, out value);
            }

            internal bool Read(EditorDialog dialog, out DateTime? due)
            {
                due = null;
                string time = clock.Text.Trim().Replace('：', ':');
                if (String.IsNullOrWhiteSpace(DateBox.Text))
                    return time.Length == 0 || dialog.Fail("请先填写截止日期，再设置时间。", DateBox);
                DateTime date;
                if (!TryDate(out date)) return dialog.Fail("请输入有效日期，例如 2026-12-03，或点击“选日期”。", DateBox);
                if (time.Length > 0)
                {
                    DateTime parsed;
                    if (!DateTime.TryParseExact(time, new[] { "H:mm", "HH:mm" }, CultureInfo.InvariantCulture, DateTimeStyles.None, out parsed))
                        return dialog.Fail("请按 24 小时制填写时间，例如 09:30 或 18:00。", clock);
                    date = date.Add(parsed.TimeOfDay);
                }
                due = date;
                return true;
            }
        }

        private sealed class StepEditor
        {
            private const int PageSize = 12;
            internal readonly StackPanel Panel = new StackPanel();
            private readonly StackPanel rows = new StackPanel();
            private readonly Button add = Action("＋ 添加子步骤", Tint, Ink);
            private readonly List<TodoStep> steps;
            private readonly DockPanel pager = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            private readonly TextBlock position = new TextBlock { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Muted };
            private readonly Button previous = Action("上一页", Tint, Ink), next = Action("下一页", Tint, Ink);
            private readonly List<TextBox> visible = new List<TextBox>();
            private int page;

            internal StepEditor(IEnumerable<TodoStep> source)
            {
                steps = source == null ? new List<TodoStep>() : source.Select(s => s.Copy()).ToList();
                AutomationProperties.SetName(previous, "子步骤上一页"); AutomationProperties.SetName(next, "子步骤下一页");
                DockPanel.SetDock(previous, Dock.Left); DockPanel.SetDock(next, Dock.Right);
                pager.Children.Add(previous); pager.Children.Add(next); pager.Children.Add(position);
                Panel.Children.Add(pager); Panel.Children.Add(rows);
                previous.Click += delegate { page--; Render(); };
                next.Click += delegate { page++; Render(); };
                add.HorizontalAlignment = HorizontalAlignment.Left;
                add.Click += delegate { Append(); };
                Panel.Children.Add(add); Render();
            }

            private void Append()
            {
                steps.Add(new TodoStep { Title = "" });
                FocusStep(steps.Count - 1);
            }

            private void FocusStep(int index)
            {
                if (page != index / PageSize || index >= page * PageSize + visible.Count)
                {
                    page = index / PageSize;
                    Render();
                }
                var field = visible[index % PageSize];
                field.Focus(); field.BringIntoView();
            }

            private void Render()
            {
                int count = (Math.Max(1, steps.Count) - 1) / PageSize + 1;
                page = Math.Max(0, Math.Min(page, count - 1));
                pager.Visibility = count == 1 ? Visibility.Collapsed : Visibility.Visible;
                position.Text = (page + 1) + " / " + count;
                previous.IsEnabled = page > 0; next.IsEnabled = page < count - 1;
                visible.Clear(); rows.Children.Clear();
                int start = page * PageSize;
                for (int index = start; index < Math.Min(steps.Count, start + PageSize); index++) AddRow(steps[index], index);
            }

            private void AddRow(TodoStep step, int index)
            {
                Grid row = new Grid { Margin = new Thickness(0, 0, 0, 5) };
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(25) });
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(41) });
                var check = new CheckBox { VerticalAlignment = VerticalAlignment.Center, IsChecked = step.Done, Style = DialogTheme.Style("StepCheck") };
                AutomationProperties.SetName(check, "子步骤已完成");
                check.Checked += delegate { step.Done = true; }; check.Unchecked += delegate { step.Done = false; };
                row.Children.Add(check);
                TextBox name = Input(step.Title, "子步骤名称");
                name.TextChanged += delegate { step.Title = name.Text; };
                visible.Add(name); Grid.SetColumn(name, 1); row.Children.Add(name);
                Button remove = Action("×", Brushes.Transparent, Muted);
                remove.ToolTip = "移除此步骤"; remove.FontSize = 19;
                AutomationProperties.SetName(remove, "移除此步骤");
                Grid.SetColumn(remove, 2); row.Children.Add(remove); rows.Children.Add(row);
                remove.Click += delegate {
                    steps.RemoveAt(index);
                    if (steps.Count == 0) { Render(); add.Focus(); }
                    else { Render(); FocusStep(Math.Min(index, steps.Count - 1)); }
                };
                name.KeyDown += delegate(object sender, KeyEventArgs e) {
                    if (e.Key != Key.Enter || Keyboard.Modifiers != ModifierKeys.None) return;
                    e.Handled = true;
                    if (index + 1 < steps.Count) FocusStep(index + 1);
                    else if (!String.IsNullOrWhiteSpace(step.Title)) Append();
                };
            }

            internal List<TodoStep> Read()
            {
                return steps.Where(s => !String.IsNullOrWhiteSpace(s.Title))
                    .Select(s => new TodoStep { Title = s.Title.Trim(), Done = s.Done }).ToList();
            }
        }
    }
}
