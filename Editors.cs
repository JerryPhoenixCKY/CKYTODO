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
        // These brushes stay attached to open windows, including a task editor behind Settings.
        internal static readonly SolidColorBrush Ink = new SolidColorBrush(), Link = new SolidColorBrush(),
            Canvas = new SolidColorBrush(), Lavender = new SolidColorBrush(), Selected = new SolidColorBrush(),
            Line = new SolidColorBrush(), FieldLine = new SolidColorBrush(), Muted = new SolidColorBrush(),
            Purple = new SolidColorBrush(), Soft = new SolidColorBrush(), Tint = new SolidColorBrush(),
            SideIcon = new SolidColorBrush(), Wash = new SolidColorBrush(),
            Surface = new SolidColorBrush(), Shadow = new SolidColorBrush(),
            Error = new SolidColorBrush(), DangerFill = new SolidColorBrush();
        internal static readonly SolidColorBrush OnAccent = new SolidColorBrush(), Indicator = new SolidColorBrush(),
            DangerButton = new SolidColorBrush();
        private static ResourceDictionary styles;
        private static FontFamily styleFont;

        static DialogTheme() { Apply(Personalization.Current); }

        internal static void Apply(Personalization.Swatch palette)
        {
            Ink.Color = ColorOf(palette.Ink);
            Link.Color = ColorOf(palette.Link);
            Canvas.Color = ColorOf(palette.Paper);
            Surface.Color = ColorOf(palette.Surface);
            Shadow.Color = ColorOf(palette.Shadow);
            Error.Color = ColorOf(palette.Danger);
            DangerFill.Color = ColorOf(palette.DangerFill);
            Lavender.Color = ColorOf(palette.Rail);
            Selected.Color = ColorOf(palette.Sidebar);
            Line.Color = ColorOf(palette.Rule);
            FieldLine.Color = ColorOf(palette.FieldLine);
            Muted.Color = ColorOf(palette.Muted);
            Purple.Color = ColorOf(palette.Accent);
            OnAccent.Color = ColorOf(palette.OnAccent);
            Indicator.Color = ColorOf(palette.Indicator);
            DangerButton.Color = ColorOf(palette.Mono || palette.Arcade ? palette.Danger : "#A32D54");
            Soft.Color = ColorOf(palette.Soft);
            Tint.Color = ColorOf(palette.Lavender);
            SideIcon.Color = ColorOf(palette.SideIcon);
            Wash.Color = Color.FromArgb(64, Purple.Color.R, Purple.Color.G, Purple.Color.B);
            if (Application.Current == null) return;
            // ResourceDictionary can freeze its values. Keep snapshots separate from the
            // live brushes held by existing controls, even when the popup has been opened.
            var resources = Application.Current.Resources;
            resources["CKYTODO.ScrollThumb"] = Paint(palette.ScrollThumb);
            resources["CKYTODO.Field.Accent"] = Paint(palette.ControlAccent);
            resources["CKYTODO.Field.Checked"] = Paint(palette.CheckedFill);
            resources["CKYTODO.Field.Ink"] = Ink.GetAsFrozen();
            resources["CKYTODO.Field.Surface"] = Surface.GetAsFrozen();
            resources["CKYTODO.Field.Shadow"] = Shadow.GetAsFrozen();
            resources["CKYTODO.Field.Link"] = Link.GetAsFrozen();
            resources["CKYTODO.Field.Muted"] = Muted.GetAsFrozen();
            resources["CKYTODO.Field.Tint"] = Tint.GetAsFrozen();
            resources["CKYTODO.Field.Hover"] = Selected.GetAsFrozen();
            resources["CKYTODO.Field.Edge"] = Soft.GetAsFrozen();
            resources["CKYTODO.Field.Wash"] = Wash.GetAsFrozen();
        }

        static Color ColorOf(string hex) { return (Color)ColorConverter.ConvertFromString(hex); }

        internal static ScrollViewer VerticalScroll(UIElement content = null, bool focusable = true)
        {
            var viewer = new ScrollViewer {
                Content = content, Focusable = focusable, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            viewer.Resources.Add(typeof(ScrollBar), MainWindow.PageScroll);
            viewer.Resources.Add(SystemParameters.VerticalScrollBarWidthKey, 8.0);
            return viewer;
        }

        internal static Brush Paint(string color)
        {
            SolidColorBrush brush = (SolidColorBrush)new BrushConverter().ConvertFromString(color);
            brush.Freeze();
            return brush;
        }

        internal static Style Style(string key)
        {
            // A sealed WPF style keeps its original font even after the locale changes.
            if (styles == null || styleFont != Brand.Font)
            {
                styles = CreateStyles();
                styleFont = Brand.Font;
            }
            return (Style)styles[key];
        }

        private static ResourceDictionary CreateStyles()
        {
            var parsed = (ResourceDictionary)XamlReader.Parse(StyleMarkup
                .Replace("ACCENT_COLOR", "{DynamicResource CKYTODO.Field.Accent}").Replace("INK_COLOR", "{DynamicResource CKYTODO.Field.Ink}")
                .Replace("SURFACE_COLOR", "{DynamicResource CKYTODO.Field.Surface}").Replace("SHADOW_COLOR", "{DynamicResource CKYTODO.Field.Shadow}")
                .Replace("SWATCH_TICK", Brand.Ink)
                .Replace("FOCUS_COLOR", "{DynamicResource CKYTODO.Field.Link}").Replace("MUTED_COLOR", "{DynamicResource CKYTODO.Field.Muted}")
                .Replace("TINT_COLOR", "{DynamicResource CKYTODO.Field.Tint}").Replace("HOVER_COLOR", "{DynamicResource CKYTODO.Field.Hover}")
                .Replace("EDGE_COLOR", "{DynamicResource CKYTODO.Field.Edge}").Replace("WASH_COLOR", "{DynamicResource CKYTODO.Field.Wash}"));
            var result = new ResourceDictionary();
            foreach (string key in parsed.Keys)
            {
                var basis = (Style)parsed[key];
                var themed = new Style(basis.TargetType, basis);
                themed.Setters.Add(new Setter(Control.FontFamilyProperty, Brand.Font));
                themed.Setters.Add(new Setter(Control.FontWeightProperty, Brand.BodyWeight));
                if (key == "Choice" || key == "StepCheck" || key == "Setting" || key == "Swatch")
                    ButtonChrome.StyleField(themed, key == "Choice");
                result.Add(key, themed);
            }
            return result;
        }

        internal static Button Button(string text, Brush bg, Brush fg)
        {
            Button button = new Button
            {
                Content = text, Foreground = bg == Purple && fg == Ink ? OnAccent : fg, FontFamily = Brand.Font,
                Background = bg,
                Padding = new Thickness(10, 4, 10, 4),
                MinHeight = 31, Cursor = Cursors.Hand, FontSize = 13, FontWeight = FontWeights.SemiBold,
                Template = bg == DangerButton ? ButtonChrome.Danger : fg == Error ? ButtonChrome.Remove :
                    bg == Purple ? ButtonChrome.Command : ButtonChrome.Small
            };
            return button;
        }

        internal static Border Header(string title, string icon)
        {
            DockPanel row = new DockPanel { Margin = new Thickness(24, 13, 25, 13) };
            Border tile = new Border
            {
                Width = 36, Height = 36, Background = Purple, BorderBrush = Link, BorderThickness = new Thickness(1,1,1,2),
                CornerRadius = new CornerRadius(3), Margin = new Thickness(0, 0, 12, 0),
                Child = new TextBlock
                {
                    Text = icon, FontFamily = new FontFamily("Segoe MDL2 Assets"), FontSize = 17, Foreground = OnAccent,
                    VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center
                }
            };
            DockPanel.SetDock(tile, Dock.Left);
            row.Children.Add(tile);
            row.Children.Add(new TextBlock { Text = title, Foreground = Ink, FontSize = 22,
                FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center });
            return new Border { Background = Selected, BorderBrush = Link, BorderThickness = new Thickness(0, 0, 0, 1), Child = row };
        }

        private const string StyleMarkup = @"
<ResourceDictionary xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml'>
  <Style x:Key='Input' TargetType='TextBox'>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='TextBox'>
      <Border x:Name='Frame' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1' CornerRadius='2'>
        <ScrollViewer x:Name='PART_ContentHost' Margin='{TemplateBinding Padding}' Focusable='False'/>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Frame' Property='BorderBrush' Value='ACCENT_COLOR'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Frame' Property='BorderBrush' Value='FOCUS_COLOR'/><Setter TargetName='Frame' Property='BorderThickness' Value='2'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.52'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='ChoiceItem' TargetType='ComboBoxItem'>
    <Setter Property='FontSize' Value='13'/><Setter Property='Foreground' Value='INK_COLOR'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBoxItem'>
        <Border x:Name='Item' Background='SURFACE_COLOR' BorderBrush='Transparent' BorderThickness='3,0,0,0' CornerRadius='1' Padding='6,6,9,6'>
        <TextBlock Text='{TemplateBinding Content}' TextTrimming='CharacterEllipsis' ToolTip='{TemplateBinding Content}'/>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='Item' Property='Background' Value='HOVER_COLOR'/></Trigger>
        <Trigger Property='IsSelected' Value='True'><Setter TargetName='Item' Property='Background' Value='ACCENT_COLOR'/><Setter TargetName='Item' Property='BorderBrush' Value='INK_COLOR'/><Setter Property='FontWeight' Value='Bold'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.5'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Choice' TargetType='ComboBox'>
    <Setter Property='MaxDropDownHeight' Value='255'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ComboBox'>
      <Grid>
        <Border Margin='3,3,0,0' Background='SHADOW_COLOR' IsHitTestVisible='False'/>
        <Grid x:Name='Plate' Margin='1,1,2,2'>
        <Border x:Name='Frame' Background='{TemplateBinding Background}' BorderBrush='EDGE_COLOR' BorderThickness='1'>
          <DockPanel IsHitTestVisible='False'>
            <Border x:Name='ArrowTile' DockPanel.Dock='Right' Width='23' Background='TINT_COLOR' BorderBrush='EDGE_COLOR' BorderThickness='1,0,0,0'>
              <Path Data='M0,0 L4,4 L8,0' Stroke='INK_COLOR' StrokeThickness='1.7' HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ContentPresenter x:Name='SelectedLabel' Margin='8,1,3,1' Content='{TemplateBinding SelectionBoxItem}' ContentTemplate='{TemplateBinding SelectionBoxItemTemplate}' VerticalAlignment='Center' ClipToBounds='True'/>
          </DockPanel>
        </Border>
        <Border x:Name='Wash' Opacity='0' Background='WASH_COLOR' IsHitTestVisible='False'/>
        </Grid>
        <ToggleButton Focusable='False' IsTabStop='False' Cursor='Hand' ClickMode='Press' IsChecked='{Binding IsDropDownOpen, Mode=TwoWay, RelativeSource={RelativeSource TemplatedParent}}'>
          <ToggleButton.Template><ControlTemplate TargetType='ToggleButton'><Border Background='Transparent'/></ControlTemplate></ToggleButton.Template>
        </ToggleButton>
        <TextBox x:Name='PART_EditableTextBox' Visibility='Collapsed' Margin='4,4,27,5' Padding='4,0'
                 BorderThickness='0' Background='SURFACE_COLOR' Foreground='{TemplateBinding Foreground}' IsReadOnly='{TemplateBinding IsReadOnly}'
                 VerticalContentAlignment='Center' MaxLength='256' CaretBrush='FOCUS_COLOR' />
        <Popup x:Name='PART_Popup' Placement='Bottom' AllowsTransparency='True' Focusable='False' IsOpen='{TemplateBinding IsDropDownOpen}'>
          <Border Width='{Binding ActualWidth, RelativeSource={RelativeSource TemplatedParent}}' MaxHeight='{TemplateBinding MaxDropDownHeight}' Margin='0,2,0,1' Background='SURFACE_COLOR' RenderOptions.ClearTypeHint='Enabled' BorderBrush='FOCUS_COLOR' BorderThickness='1,1,1,2' CornerRadius='2' Padding='2'>
            <ScrollViewer HorizontalScrollBarVisibility='Disabled' VerticalScrollBarVisibility='Auto' CanContentScroll='True'><ItemsPresenter KeyboardNavigation.DirectionalNavigation='Contained'/></ScrollViewer>
          </Border>
        </Popup>
      </Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsEditable' Value='True'>
          <Setter TargetName='SelectedLabel' Property='Visibility' Value='Collapsed'/>
          <Setter TargetName='PART_EditableTextBox' Property='Visibility' Value='Visible'/>
          <Setter Property='IsTabStop' Value='False'/>
        </Trigger>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='ArrowTile' Property='Background' Value='HOVER_COLOR'/><Setter TargetName='Frame' Property='BorderBrush' Value='FOCUS_COLOR'/></Trigger>
        <Trigger Property='IsDropDownOpen' Value='True'><Setter TargetName='ArrowTile' Property='Background' Value='ACCENT_COLOR'/><Setter TargetName='Frame' Property='BorderBrush' Value='FOCUS_COLOR'/></Trigger>
        <Trigger Property='IsKeyboardFocusWithin' Value='True'><Setter TargetName='Frame' Property='BorderBrush' Value='FOCUS_COLOR'/><Setter TargetName='Frame' Property='BorderThickness' Value='2'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.65'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <!-- Keep CalendarItem's standard parts for keyboard navigation and month/year switching.
       Its system template hard-codes dark weekday labels and arrows even on a dark panel. -->
  <Style x:Key='DateGrid' TargetType='CalendarItem'>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CalendarItem'>
      <ControlTemplate.Resources>
        <DataTemplate x:Key='{x:Static CalendarItem.DayTitleTemplateResourceKey}'>
          <TextBlock Text='{Binding}' FontSize='11' FontWeight='Bold' Margin='0,5' Foreground='FOCUS_COLOR' HorizontalAlignment='Center'/>
        </DataTemplate>
        <Style x:Key='DateNav' TargetType='Button'>
          <Setter Property='Cursor' Value='Hand'/><Setter Property='Focusable' Value='False'/>
          <Setter Property='Foreground' Value='INK_COLOR'/><Setter Property='Height' Value='26'/>
          <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='Button'>
            <Border x:Name='Face' Background='Transparent'>
              <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
            </Border>
            <ControlTemplate.Triggers>
              <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Face' Property='Background' Value='HOVER_COLOR'/></Trigger>
              <Trigger Property='IsPressed' Value='True'><Setter TargetName='Face' Property='Background' Value='ACCENT_COLOR'/></Trigger>
              <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.4'/></Trigger>
            </ControlTemplate.Triggers>
          </ControlTemplate></Setter.Value></Setter>
        </Style>
      </ControlTemplate.Resources>
      <Border x:Name='PART_Root' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}'
              BorderThickness='{TemplateBinding BorderThickness}' Padding='3'>
        <Grid>
          <Grid.RowDefinitions><RowDefinition Height='Auto'/><RowDefinition Height='Auto'/></Grid.RowDefinitions>
          <Grid.ColumnDefinitions><ColumnDefinition Width='30'/><ColumnDefinition/><ColumnDefinition Width='30'/></Grid.ColumnDefinitions>
          <Button x:Name='PART_PreviousButton' Style='{StaticResource DateNav}'>
            <Button.ContentTemplate><DataTemplate><Path Data='M6,0 L1,5 L6,10' Stroke='INK_COLOR' StrokeThickness='1.8'/></DataTemplate></Button.ContentTemplate>
          </Button>
          <Button x:Name='PART_HeaderButton' Grid.Column='1' Style='{StaticResource DateNav}' FontSize='12' FontWeight='Bold'/>
          <Button x:Name='PART_NextButton' Grid.Column='2' Style='{StaticResource DateNav}'>
            <Button.ContentTemplate><DataTemplate><Path Data='M0,0 L5,5 L0,10' Stroke='INK_COLOR' StrokeThickness='1.8'/></DataTemplate></Button.ContentTemplate>
          </Button>
          <Grid x:Name='PART_MonthView' Grid.Row='1' Grid.ColumnSpan='3'>
            <Grid.ColumnDefinitions>
              <ColumnDefinition/><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/>
              <ColumnDefinition/><ColumnDefinition/><ColumnDefinition/>
            </Grid.ColumnDefinitions>
            <Grid.RowDefinitions>
              <RowDefinition/><RowDefinition/><RowDefinition/><RowDefinition/>
              <RowDefinition/><RowDefinition/><RowDefinition/>
            </Grid.RowDefinitions>
          </Grid>
          <Grid x:Name='PART_YearView' Grid.Row='1' Grid.ColumnSpan='3'>
            <Grid.ColumnDefinitions><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/><ColumnDefinition/></Grid.ColumnDefinitions>
            <Grid.RowDefinitions><RowDefinition/><RowDefinition/><RowDefinition/></Grid.RowDefinitions>
          </Grid>
        </Grid>
      </Border>
      <ControlTemplate.Triggers>
        <DataTrigger Binding='{Binding DisplayMode, RelativeSource={RelativeSource AncestorType=Calendar}}' Value='Month'>
          <Setter TargetName='PART_YearView' Property='Visibility' Value='Hidden'/>
        </DataTrigger>
        <DataTrigger Binding='{Binding DisplayMode, RelativeSource={RelativeSource AncestorType=Calendar}}' Value='Year'>
          <Setter TargetName='PART_MonthView' Property='Visibility' Value='Hidden'/>
        </DataTrigger>
        <DataTrigger Binding='{Binding DisplayMode, RelativeSource={RelativeSource AncestorType=Calendar}}' Value='Decade'>
          <Setter TargetName='PART_MonthView' Property='Visibility' Value='Hidden'/>
        </DataTrigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Period' TargetType='CalendarButton'>
    <Setter Property='Foreground' Value='INK_COLOR'/><Setter Property='FontSize' Value='12'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CalendarButton'>
      <Border x:Name='Cell' Background='Transparent' BorderThickness='1' BorderBrush='Transparent'>
        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsInactive' Value='True'><Setter Property='Foreground' Value='MUTED_COLOR'/></Trigger>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Cell' Property='Background' Value='HOVER_COLOR'/></Trigger>
        <Trigger Property='HasSelectedDays' Value='True'><Setter TargetName='Cell' Property='Background' Value='ACCENT_COLOR'/><Setter Property='Foreground' Value='INK_COLOR'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Cell' Property='BorderBrush' Value='INK_COLOR'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Day' TargetType='CalendarDayButton'>
    <Setter Property='FontSize' Value='13'/>
    <Setter Property='MinWidth' Value='30'/><Setter Property='MinHeight' Value='27'/><Setter Property='Foreground' Value='INK_COLOR'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CalendarDayButton'>
      <Border x:Name='Cell' Background='Transparent' BorderThickness='1' BorderBrush='Transparent' CornerRadius='2'>
        <ContentPresenter HorizontalAlignment='Center' VerticalAlignment='Center'/>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsInactive' Value='True'><Setter Property='Foreground' Value='MUTED_COLOR'/></Trigger>
        <Trigger Property='IsToday' Value='True'><Setter TargetName='Cell' Property='BorderBrush' Value='FOCUS_COLOR'/></Trigger>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Cell' Property='Background' Value='HOVER_COLOR'/></Trigger>
        <Trigger Property='IsSelected' Value='True'><Setter TargetName='Cell' Property='Background' Value='ACCENT_COLOR'/><Setter TargetName='Cell' Property='BorderBrush' Value='INK_COLOR'/><Setter Property='Foreground' Value='INK_COLOR'/><Setter Property='FontWeight' Value='Bold'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Cell' Property='BorderBrush' Value='INK_COLOR'/><Setter TargetName='Cell' Property='BorderThickness' Value='2'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Swatch' TargetType='RadioButton'>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='RadioButton'>
      <Grid Background='Transparent'>
        <Border Margin='3,3,0,0' Background='SHADOW_COLOR'/>
        <Grid x:Name='Plate' Margin='1,1,2,2'>
          <Border Background='{TemplateBinding Background}' BorderBrush='INK_COLOR' BorderThickness='1'/>
          <Border x:Name='Wash' Opacity='0' Background='#7FFFFFFF' Margin='1'/>
          <Path x:Name='Active' Data='M1 6 L6 11 L16 1' Stroke='SWATCH_TICK' StrokeThickness='3'
              HorizontalAlignment='Center' VerticalAlignment='Center' Visibility='Hidden'/>
          <Border x:Name='Focus' BorderBrush='SWATCH_TICK' BorderThickness='1' Margin='3' Visibility='Hidden'/>
        </Grid>
      </Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsChecked' Value='True'><Setter TargetName='Active' Property='Visibility' Value='Visible'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Focus' Property='Visibility' Value='Visible'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='StepCheck' TargetType='CheckBox'>
    <Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'>
      <Grid Background='Transparent' HorizontalAlignment='Left' VerticalAlignment='Center' Width='21' Height='21'>
        <Border Margin='3,3,0,0' Background='SHADOW_COLOR'/>
        <Grid x:Name='Plate' Margin='1,1,2,2'>
          <Border x:Name='Box' BorderThickness='1' BorderBrush='INK_COLOR' Background='SURFACE_COLOR'/>
          <Border x:Name='Wash' Opacity='0' Margin='1' Background='ACCENT_COLOR'/>
          <Path x:Name='Tick' Data='M0,4 L3,7 L9,0' Stroke='INK_COLOR' StrokeThickness='2' HorizontalAlignment='Center' VerticalAlignment='Center' Visibility='Hidden'/>
        </Grid>
      </Grid>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Box' Property='BorderBrush' Value='ACCENT_COLOR'/><Setter TargetName='Box' Property='Background' Value='HOVER_COLOR'/></Trigger>
        <Trigger Property='IsChecked' Value='True'><Setter TargetName='Box' Property='Background' Value='{DynamicResource CKYTODO.Field.Checked}'/><Setter TargetName='Tick' Property='Visibility' Value='Visible'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Box' Property='BorderBrush' Value='INK_COLOR'/><Setter TargetName='Box' Property='BorderThickness' Value='2'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.45'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
  <Style x:Key='Setting' TargetType='CheckBox'>
    <Setter Property='Foreground' Value='INK_COLOR'/><Setter Property='Cursor' Value='Hand'/>
    <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='CheckBox'>
      <Border x:Name='Frame' BorderThickness='1' BorderBrush='Transparent' Background='SURFACE_COLOR' CornerRadius='2' Padding='4,7'>
        <DockPanel>
          <Grid DockPanel.Dock='Right' Width='43' Height='25' Margin='9,0,0,0' VerticalAlignment='Center'>
            <Border Margin='3,3,0,0' Background='SHADOW_COLOR'/>
            <Grid x:Name='Plate' Margin='1,1,2,2'>
              <Border x:Name='Track' Background='TINT_COLOR' BorderBrush='INK_COLOR' BorderThickness='1'/>
              <Border x:Name='Wash' Opacity='0' Margin='1' Background='ACCENT_COLOR'/>
              <Border x:Name='Thumb' VerticalAlignment='Center' HorizontalAlignment='Left' Width='14' Height='14' Margin='4,0' Background='MUTED_COLOR'/>
            </Grid>
          </Grid>
          <ContentPresenter VerticalAlignment='Center' RecognizesAccessKey='True'/>
        </DockPanel>
      </Border>
      <ControlTemplate.Triggers>
        <Trigger Property='IsMouseOver' Value='True'><Setter TargetName='Frame' Property='Background' Value='TINT_COLOR'/><Setter TargetName='Frame' Property='BorderBrush' Value='ACCENT_COLOR'/></Trigger>
        <Trigger Property='IsChecked' Value='True'><Setter TargetName='Track' Property='Background' Value='{DynamicResource CKYTODO.Field.Checked}'/><Setter TargetName='Thumb' Property='HorizontalAlignment' Value='Right'/><Setter TargetName='Thumb' Property='Background' Value='INK_COLOR'/></Trigger>
        <Trigger Property='IsKeyboardFocused' Value='True'><Setter TargetName='Frame' Property='BorderBrush' Value='FOCUS_COLOR'/></Trigger>
        <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.48'/></Trigger>
      </ControlTemplate.Triggers>
    </ControlTemplate></Setter.Value></Setter>
  </Style>
</ResourceDictionary>";
    }

    public static partial class Editors
    {
        private static readonly Brush Ink = DialogTheme.Ink;
        private static readonly Brush Muted = DialogTheme.Muted;
        private static readonly Brush Line = DialogTheme.Line;
        private static readonly Brush Paper = DialogTheme.Canvas;
        private static Brush Accent { get { return DialogTheme.Purple; } }
        private static readonly Brush Tint = DialogTheme.Lavender;

        public static bool Task(Window owner, AppState state, TodoItem draft, bool existing, out bool delete, bool retry = false,
            Action<Window> voiceSettings = null, Func<IVoiceRecorder> createRecorder = null)
        {
            EditorDialog dialog = new EditorDialog(owner, existing ? UiLang.Pick("编辑任务", "Edit Task") : UiLang.Pick("新建任务", "New Task"), existing ? UiLang.Pick("保存更改", "Save Changes") : UiLang.Pick("创建任务", "Create Task"), 795, state.Options.FontScalePercent);
            TextBox title = Input(draft.Title, UiLang.Pick("任务名称", "Task name"));
            title.Height = 42;
            title.FontSize = 17;
            title.FontWeight = FontWeights.SemiBold;
            VoiceEntry voice = existing ? null : new VoiceEntry(dialog, title, voiceSettings, createRecorder);
            dialog.Field(UiLang.Pick("任务名称", "Task name"), voice == null ? (FrameworkElement)title : voice.Panel);

            List<TodoList> lists = state.Lists.ToList();
            ComboBox category = Choices(lists.Select(UiLang.ListName), lists.FindIndex(x => x.Id == draft.ListId), UiLang.Pick("所属清单", "List"));
            if (category.SelectedIndex < 0 && lists.Count > 0)
                category.SelectedIndex = Math.Max(0, lists.FindIndex(x => x.Id == "inbox"));
            ComboBox priority = Choices(new[] { UiLang.Pick("普通", "Normal"), UiLang.Pick("重要", "Important"), UiLang.Pick("紧急", "Urgent") }, Math.Max(0, Math.Min(2, draft.Priority)), UiLang.Pick("重要程度", "Priority"));
            dialog.Pair(UiLang.Pick("所属清单", "List"), category, UiLang.Pick("重要程度", "Priority"), priority);

            DueField due = new DueField(draft.Due, draft.Timed, WorkspaceOptions.FirstWeekday(state.Options), state.Options.FontScalePercent);
            dialog.Field(UiLang.Pick("截止日期与时间", "Due date and time"), due.Panel);
            RecurrenceField repeat = new RecurrenceField(draft, due, WorkspaceOptions.FirstWeekday(state.Options), state.Options.FontScalePercent);
            List<int> reminderValues = AppOptions.ReminderChoices.ToList();
            if (draft.ReminderMinutes >= 0 && !reminderValues.Contains(draft.ReminderMinutes))
                reminderValues.Add(draft.ReminderMinutes);
            ComboBox reminder = Choices(reminderValues.Select(ReminderLabel),
                Math.Max(0, reminderValues.IndexOf(draft.ReminderMinutes)), UiLang.Pick("提醒", "Reminder"));
            var options = state.Options;
            string hour = options.AllDayReminderHour.ToString("00", CultureInfo.InvariantCulture) + ":00";
            reminder.ToolTip = string.Format(UiLang.Pick("全天任务以当天 {0} 计算提醒时间", "All-day reminders are based on {0} on the due date."), hour);
            if (!existing && !draft.Due.HasValue && draft.ReminderMinutes < 0 && options.DefaultReminder >= 0)
                ApplyReminderOnDate(due, reminder, reminderValues.IndexOf(options.DefaultReminder));
            dialog.Pair(UiLang.Pick("重复周期", "Repeat"), repeat.Frequency, UiLang.Pick("提醒", "Reminder"), reminder);
            dialog.Details(repeat.Panel);

            StepEditor steps = new StepEditor(draft.Steps);
            dialog.Field(UiLang.Pick("子步骤", "Steps"), steps.Panel);

            TextBox notes = Input(draft.Notes, UiLang.Pick("备注", "Notes"));
            notes.AcceptsReturn = true;
            notes.TextWrapping = TextWrapping.Wrap;
            notes.Height = 68;
            notes.VerticalContentAlignment = VerticalAlignment.Top;
            notes.VerticalScrollBarVisibility = ScrollBarVisibility.Auto;
            dialog.Field(UiLang.Pick("备注", "Notes"), notes);
            TextBox tags = Input(draft.Tags, UiLang.Pick("标签", "Tags"));
            dialog.Field(UiLang.Pick("标签", "Tags"), tags);
            if (voice != null)
                voice.Bind(lists, category, priority, due, repeat,
                    reminder, reminderValues, notes, tags, steps);

            dialog.OnSave = delegate
            {
                if (String.IsNullOrWhiteSpace(title.Text))
                    return dialog.Fail(UiLang.Pick("请输入任务名称。", "Enter a task name."), title);
                if (category.SelectedIndex < 0)
                    return dialog.Fail(UiLang.Pick("请选择任务所属的清单。", "Choose a list for this task."), category);
                if (priority.SelectedIndex < 0) return dialog.Fail(UiLang.Pick("请选择重要程度。", "Choose a priority."), priority);
                if (reminder.SelectedIndex < 0) return dialog.Fail(UiLang.Pick("请选择提醒时间。", "Choose a reminder time."), reminder);
                DateTime? deadline;
                if (!due.Read(dialog, out deadline)) return false;
                int lead = reminderValues[reminder.SelectedIndex];
                if (!deadline.HasValue && (repeat.Frequency.SelectedIndex > 0 || lead >= 0))
                    return dialog.Fail(UiLang.Pick("请先填写截止日期，以便安排重复任务或提醒。", "Set a due date before adding a repeat or reminder."), due.DateBox);

                if (!repeat.Read(draft, deadline, dialog)) return false;
                draft.Title = title.Text.Trim();
                draft.ListId = lists[category.SelectedIndex].Id;
                draft.Priority = priority.SelectedIndex;
                draft.Due = deadline;
                draft.HasDueTime = due.HasTime;
                draft.ReminderMinutes = lead;
                draft.Notes = notes.Text.Trim();
                draft.Tags = tags.Text.Trim();
                draft.Steps = steps.Read();
                return true;
            };
            if (existing)
            {
                int count = draft.Steps == null ? 0 : draft.Steps.Count;
                string impact = count == 0 ? UiLang.Pick("任务将移入回收站。", "This task will be removed from your list. ") :
                    UiLang.En ? "This task and " + UiLang.Count(count, "step", "steps") + " will be removed from your list. " :
                    string.Format(UiLang.Zh("任务及其 {0} 个子步骤将一并移入回收站。"), count);
                impact += UiLang.Pick("30 天内可在「设置 → 回收站」中还原。", "Restore from Settings → Trash within 30 days.");
                dialog.EnableDelete(UiLang.Pick("删除任务", "Delete Task"), draft.Title, impact);
            }
            return dialog.Open(title, out delete, retry, () => new object[] {
                title.Text, category.SelectedIndex, priority.SelectedIndex, due.DateBox.Text, due.Clock.Text,
                reminder.SelectedIndex, repeat.Snapshot(), notes.Text, tags.Text
            }.Concat(steps.Read().Select(s => Tuple.Create(s.Title, s.Done))));
        }

        public static bool List(Window owner, AppState state, TodoList draft, bool existing, out bool delete, bool retry = false)
        {
            EditorDialog dialog = new EditorDialog(owner, existing ? UiLang.Pick("编辑清单", "Edit List") : UiLang.Pick("新建清单", "New List"), existing ? UiLang.Pick("保存更改", "Save Changes") : UiLang.Pick("创建清单", "Create List"), 512, state.Options.FontScalePercent);
            string displayName = UiLang.ListName(draft);
            TextBox title = Input(displayName, UiLang.Pick("清单名称", "List name"));
            title.Height = 42;
            title.FontSize = 17;
            title.FontWeight = FontWeights.SemiBold;
            dialog.Field(UiLang.Pick("清单名称", "List name"), title);
            DueField due = new DueField(draft.Due, draft.Timed, WorkspaceOptions.FirstWeekday(state.Options), state.Options.FontScalePercent);
            dialog.Field(UiLang.Pick("清单截止日期与时间", "List due date and time"), due.Panel);

            var palette = new ListColorPicker(draft.Color);
            dialog.Field(UiLang.Pick("清单颜色", "List color"), palette.Panel);
            dialog.OnSave = delegate
            {
                if (String.IsNullOrWhiteSpace(title.Text)) return dialog.Fail(UiLang.Pick("请输入清单名称。", "Enter a list name."), title);
                if (palette.Value == null) return dialog.Fail(UiLang.Pick("请输入六位色号，例如 #A882FF。", "Enter a six-digit color, such as #A882FF."), palette.Hex);
                DateTime? deadline;
                if (!due.Read(dialog, out deadline)) return false;
                // Editing a built-in list's color or deadline must not rename it.
                if (title.Text.Trim() != displayName) draft.Title = title.Text.Trim();
                draft.Color = palette.Value;
                draft.Due = deadline;
                draft.HasDueTime = due.HasTime;
                return true;
            };
            if (existing && draft.Id != "inbox")
            {
                TodoList inbox = state.Lists.FirstOrDefault(x => x.Id == "inbox");
                string inboxName = inbox == null ? UiLang.Pick("收集箱", "Inbox") : UiLang.ListName(inbox);
                int count = state.Tasks.Count(x => x.ListId == draft.Id);
                string impact = count == 0 ? UiLang.Pick("这是一个空清单，删除后会从「我的清单」移除。", "This empty list will be removed from My Lists.") :
                    UiLang.En ? UiLang.Count(count, "task", "tasks") + " will move to “" + inboxName + "”." :
                    string.Format(UiLang.Zh("清单中的 {0} 个任务会移入「{1}」。"), count, inboxName);
                dialog.EnableDelete(UiLang.Pick("删除清单", "Delete List"), displayName, impact);
            }
            return dialog.Open(title, out delete, retry, () => new object[] {
                title.Text, due.DateBox.Text, due.Clock.Text, palette.Value ?? palette.Hex.Text
            });
        }

        private static string ReminderLabel(int value)
        {
            if (value < 0) return UiLang.Pick("不提醒", "None");
            if (value == 0) return UiLang.Pick("截止时", "At due time");
            if (UiLang.En)
            {
                if (value % 1440 == 0) return UiLang.Count(value / 1440, "day", "days") + " before";
                if (value % 60 == 0) return UiLang.Count(value / 60, "hour", "hours") + " before";
                return value + " min before";
            }
            if (value % 1440 == 0) return string.Format(UiLang.Zh("提前 {0} 天"), value / 1440);
            if (value % 60 == 0) return string.Format(UiLang.Zh("提前 {0} 小时"), value / 60);
            return string.Format(UiLang.Zh("提前 {0} 分钟"), value);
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

        private static TextBox Input(string value, string accessibleName)
        {
            TextBox field = new TextBox
            {
                Text = value ?? "", MinHeight = 36, Padding = new Thickness(9, 4, 9, 4), FontSize = 14,
                Background = DialogTheme.Surface, Foreground = Ink, BorderBrush = DialogTheme.FieldLine,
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
                Background = DialogTheme.Surface, BorderBrush = DialogTheme.FieldLine, Foreground = Ink,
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


        private sealed class EditorDialog
        {
            internal readonly Window Window;
            internal readonly StackPanel body = new StackPanel { Margin = new Thickness(26, 16, 26, 6) };
            internal readonly ScrollViewer scroll = DialogTheme.VerticalScroll();
            private readonly TextBlock error = new TextBlock
            {
                Foreground = DialogTheme.Error, TextWrapping = TextWrapping.Wrap,
                Visibility = Visibility.Collapsed, Margin = new Thickness(0, 0, 0, 8)
            };
            internal readonly Grid layers = new Grid();
            private readonly DockPanel form = new DockPanel { Background = Paper };
            private readonly Grid actions;
            internal readonly Button save;
            private readonly Button cancel;
            private readonly string heading;
            private bool deleted, discarded;
            private DeleteConfirmation prompt;
            internal Func<bool> OnSave;

            internal EditorDialog(Window owner, string heading, string submit, double desiredHeight, int fontScalePercent)
            {
                this.heading = heading;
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
                    FontFamily = Brand.Font, FontWeight = Brand.BodyWeight, FontSize = 13,
                    Language = XmlLanguage.GetLanguage(UiLang.Culture.Name), UseLayoutRounding = true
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
                Border head = DialogTheme.Header(heading, heading.EndsWith(UiLang.Pick("任务", "Task"), StringComparison.Ordinal) ? "\uE70F" : "\uE8FD");
                DockPanel.SetDock(head, Dock.Top);
                form.Children.Add(head);
                layers.SizeChanged += delegate {
                    head.Visibility = layers.ActualHeight < 265 ? Visibility.Collapsed : Visibility.Visible;
                };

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
                cancel = Action(UiLang.Pick("取消", "Cancel"), DialogTheme.Surface, Ink);
                cancel.Margin = new Thickness(0, 0, 8, 0);
                cancel.Click += delegate { Window.DialogResult = false; };
                Grid.SetColumn(cancel, 1);
                actions.Children.Add(cancel);
                if (UiLang.En) actions.SizeChanged += delegate {
                    save.Content = actions.ActualWidth < 215 ? "Save" : submit;
                };
                Border foot = new Border { Child = footContent, Background = Tint, BorderBrush = Line, BorderThickness = new Thickness(0, 1, 0, 0) };
                DockPanel.SetDock(foot, Dock.Bottom);
                form.Children.Add(foot);
                scroll.Content = body;
                form.Children.Add(scroll);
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
                if (!save.IsEnabled) return;
                error.Visibility = Visibility.Collapsed;
                if (OnSave != null && OnSave()) Window.DialogResult = true;
            }

            internal void EnableDelete(string label, string name, string impact)
            {
                Button remove = Action(label, DialogTheme.DangerFill, DialogTheme.Error);
                remove.Padding = new Thickness(7, 4, 7, 4);
                remove.HorizontalAlignment = HorizontalAlignment.Left;
                actions.SizeChanged += delegate {
                    bool stack = actions.ActualWidth < (UiLang.En ? 325 : 242);
                    remove.Margin = new Thickness(0, 0, 6, stack ? 6 : 0);
                    Grid.SetRow(save, stack ? 1 : 0); Grid.SetRow(cancel, stack ? 1 : 0);
                    Grid.SetColumnSpan(remove, stack ? 3 : 1);
                };
                actions.Children.Add(remove);
                remove.Click += delegate { Confirm(label, name, impact, remove, false); };
            }

            private void Confirm(string label, string name, string impact, Control restore, bool discard)
            {
                if (prompt != null) return;
                Action<bool> finish = delegate(bool confirmed)
                {
                    if (prompt == null) return;
                    layers.Children.Remove(prompt);
                    prompt = null;
                    form.IsEnabled = true;
                    if (!confirmed) { restore.Focus(); return; }
                    if (discard) { discarded = true; Window.Close(); }
                    else { deleted = true; Window.DialogResult = true; }
                };
                prompt = new DeleteConfirmation(label, name, impact, finish, discard);
                form.IsEnabled = false;
                layers.Children.Add(prompt);
                prompt.FocusCancel();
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
                    Text = label, FontFamily = Brand.Mono, FontWeight = FontWeights.Bold, FontSize = 13,
                    Foreground = Ink, Margin = new Thickness(0, 0, 0, 5)
                });
                group.Children.Add(field);
                return group;
            }

            internal void Details(FrameworkElement field) { body.Children.Add(field); }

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
                    bool stack = row.ActualWidth < (UiLang.En ? 330 : 285);
                    Grid.SetColumnSpan(primary, stack ? 3 : 1);
                    Grid.SetRow(other, stack ? 1 : 0); Grid.SetColumn(other, stack ? 0 : 2); Grid.SetColumnSpan(other, stack ? 3 : 1);
                };
                body.Children.Add(row);
            }

            internal bool Open(TextBox title, out bool delete, bool retry, Func<IEnumerable<object>> snapshot)
            {
                var initial = snapshot().ToArray();
                Window.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                    if (prompt != null) prompt.HandleKey(e);
                };
                Window.Closing += delegate(object sender, System.ComponentModel.CancelEventArgs e) {
                    if (discarded || Window.DialogResult == true || Window.Dispatcher.HasShutdownStarted) return;
                    if (prompt != null) { e.Cancel = true; prompt.Cancel(); return; }
                    if (!retry && snapshot().SequenceEqual(initial)) return;
                    e.Cancel = true;
                    var focus = Keyboard.FocusedElement as Control;
                    Confirm(UiLang.Pick("放弃更改", "Discard"),
                        String.IsNullOrWhiteSpace(title.Text) ? heading : title.Text.Trim(),
                        UiLang.Pick("关闭后，未保存的内容会丢失。", "Closing will lose your unsaved changes."),
                        focus == null || focus == cancel ? title : focus, true);
                };
                FocusManager.SetFocusedElement(Window, title);
                Window.Loaded += delegate { title.Focus(); title.SelectAll(); };
                bool accepted = Window.ShowDialog() == true;
                delete = accepted && deleted;
                return accepted;
            }
        }

        private sealed class StepEditor
        {
            private const int PageSize = 12;
            internal readonly StackPanel Panel = new StackPanel();
            private readonly StackPanel rows = new StackPanel();
            private readonly Button add = Action(UiLang.Pick("＋ 添加子步骤", "＋ Add Step"), Tint, Ink);
            private readonly List<TodoStep> steps;
            private readonly DockPanel pager = new DockPanel { Margin = new Thickness(0, 0, 0, 6) };
            private readonly TextBlock position = new TextBlock { VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Center, Foreground = Muted };
            private readonly Button previous = Action(UiLang.Pick("上一页", "Prev"), Tint, Ink), next = Action(UiLang.Pick("下一页", "Next"), Tint, Ink);
            private readonly List<TextBox> visible = new List<TextBox>();
            private int page;

            internal StepEditor(IEnumerable<TodoStep> source)
            {
                steps = source == null ? new List<TodoStep>() : source.Select(s => s.Copy()).ToList();
                AutomationProperties.SetName(previous, UiLang.Pick("子步骤上一页", "Previous page of steps")); AutomationProperties.SetName(next, UiLang.Pick("子步骤下一页", "Next page of steps"));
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

            internal void AddSteps(IEnumerable<string> names)
            {
                foreach (var name in names)
                    if (!steps.Any(s => s.Title == name)) steps.Add(new TodoStep { Title = name });
                Render();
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
                AutomationProperties.SetName(check, UiLang.Pick("子步骤已完成", "Step completed"));
                check.Checked += delegate { step.Done = true; }; check.Unchecked += delegate { step.Done = false; };
                row.Children.Add(check);
                TextBox name = Input(step.Title, UiLang.Pick("子步骤名称", "Step name"));
                name.TextChanged += delegate { step.Title = name.Text; };
                visible.Add(name); Grid.SetColumn(name, 1); row.Children.Add(name);
                Button remove = Action("×", DialogTheme.Surface, Muted);
                remove.Padding = new Thickness(0); remove.Margin = new Thickness(5, 0, 0, 0);
                remove.ToolTip = UiLang.Pick("移除此步骤", "Remove step"); remove.FontSize = 19;
                AutomationProperties.SetName(remove, UiLang.Pick("移除此步骤", "Remove step"));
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
