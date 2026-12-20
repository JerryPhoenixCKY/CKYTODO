using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Media.Animation;

namespace Dayfold
{
    // The hit rectangle and the block of ink underneath the face never move.
    // The two margins reserve the complete travel inside the existing button.
    internal static class ButtonChrome
    {
        internal static readonly DependencyProperty StateProperty = DependencyProperty.RegisterAttached(
            "State", typeof(int), typeof(ButtonChrome), new PropertyMetadata(0, StateChanged));

        // The same templates stay mounted when a theme changes, including during a press.
        const string InkKey = "CKYTODO.Button.Ink", ShadowKey = "CKYTODO.Button.SideShadow";
        const string HeroKey = "CKYTODO.Button.Hero", AccentKey = "CKYTODO.Button.Accent";
        const string Cast = "{DynamicResource CKYTODO.Button.Cast}";
        internal const string LinkKey = "CKYTODO.Button.Link";
        internal const string Ink = "{DynamicResource " + InkKey + "}";
        const string Hero = "{DynamicResource " + HeroKey + "}", Accent = "{DynamicResource " + AccentKey + "}";
        const string SideShadow = "{DynamicResource " + ShadowKey + "}";

        internal static void ApplyTheme(ResourceDictionary resources)
        {
            var palette = Personalization.Current;
            resources[InkKey] = DialogTheme.Paint(palette.Outline);
            resources["CKYTODO.Button.Cast"] = DialogTheme.Paint(palette.Shadow);
            bool useTheme = palette.Mono || palette.Arcade;
            resources["CKYTODO.Button.Remove"] = DialogTheme.Paint(useTheme ? palette.DangerFill : palette.Dark ? "#852746" : "#FFBFD1");
            resources["CKYTODO.Button.RemoveEdge"] = DialogTheme.Paint(useTheme ? palette.Danger : "#902748");
            resources["CKYTODO.Button.DangerEdge"] = DialogTheme.Paint(useTheme ? palette.Ink : "#70203D");
            resources["CKYTODO.Button.DangerCast"] = DialogTheme.Paint(useTheme ? palette.Shadow : "#571D39");
            resources["CKYTODO.Button.DangerWash"] = DialogTheme.Paint(palette.Mono ? "#484848" : palette.Arcade ? "#7F1D1D" : "#681432");
            resources[ShadowKey] = DialogTheme.Paint(palette.SideShadow);
            resources[LinkKey] = DialogTheme.Paint(palette.Link);
            resources[AccentKey] = DialogTheme.Paint(palette.Hover);
            resources[HeroKey] = DialogTheme.Paint(palette.Mono ? "#484848" : palette.Arcade ? palette.Hover : palette.Hero);
        }

        internal static readonly ControlTemplate Primary = Make(2, 3, Ink, Cast, Hero);
        internal static readonly ControlTemplate Command = Make(1, 3, Ink, Cast, Accent);
        internal static readonly ControlTemplate Danger = Make(1, 2, "{DynamicResource CKYTODO.Button.DangerEdge}",
            "{DynamicResource CKYTODO.Button.DangerCast}", "{DynamicResource CKYTODO.Button.DangerWash}");
        internal static readonly ControlTemplate Remove = Make(1, 2, "{DynamicResource CKYTODO.Button.RemoveEdge}",
            "{DynamicResource CKYTODO.Button.DangerCast}", "{DynamicResource CKYTODO.Button.Remove}");
        internal static readonly ControlTemplate Small = Make(1, 2, Ink, Cast, Accent);
        internal static readonly ControlTemplate Tiny = Make(1, 1, Ink, Cast, Accent);
        internal static readonly ControlTemplate Check = Make(1, 2, Ink, Cast, Accent, 21);
        internal static readonly ControlTemplate WidgetCheck = Make(1, 2, Ink, Cast, Accent, 19);
        internal static readonly ControlTemplate Navigation = Make(1, 2, "{TemplateBinding BorderBrush}", SideShadow, Accent);
        internal static readonly ControlTemplate Selected = Make(1, 2, Ink, Cast, Hero);
        internal static readonly ControlTemplate Inline = Flat(Accent);

        internal static ControlTemplate Flat(string tint)
        {
            return Make(0, 0, "{TemplateBinding BorderBrush}", null, tint);
        }

        private static ControlTemplate Make(int lift, int depth, string outline, string shadow, string tint, int square = 0)
        {
            const string markup = @"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
                 xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Button'>
  <Grid Background='Transparent' ClipToBounds='True' SnapsToDevicePixels='True'>
    SQUARE_START
    SHADOW
    <Grid x:Name='Plate' Margin='GUTTER'>
      <Border x:Name='Face' Background='{TemplateBinding Background}' BorderBrush='OUTLINE' BorderThickness='LINE'/>
      UNDERLAY
      <ContentPresenter Margin='{TemplateBinding Padding}' RecognizesAccessKey='True'
          HorizontalAlignment='{TemplateBinding HorizontalContentAlignment}'
          VerticalAlignment='{TemplateBinding VerticalContentAlignment}'/>
      OVERLAY
      <Border x:Name='Focus' BorderThickness='1' BorderBrush='White' Margin='1'
              Visibility='Hidden' IsHitTestVisible='False'>
        <Border BorderThickness='1' BorderBrush='{DynamicResource " + LinkKey + @"}'/>
      </Border>
    </Grid>
    SQUARE_END
  </Grid>
  <ControlTemplate.Triggers>
    <Trigger Property='IsKeyboardFocused' Value='True'>
      <Setter TargetName='Focus' Property='Visibility' Value='Visible'/>
    </Trigger>
    <Trigger Property='IsEnabled' Value='False'><Setter Property='Opacity' Value='.52'/></Trigger>
  </ControlTemplate.Triggers>
</ControlTemplate>";
            var bottom = shadow == null ? "" :
                "<Border x:Name='Shadow' Background='" + shadow + "' Margin='" + (lift + depth) + "," +
                (lift + depth) + ",0,0' IsHitTestVisible='False'/>";
            string line = depth == 0 ? "{TemplateBinding BorderThickness}" : depth >= 3 ? "2" : "1";
            const string wash = "<Border x:Name='Wash' Background='TINT' Margin='INSET' Opacity='0' IsHitTestVisible='False'/>";
            var template = (ControlTemplate)XamlReader.Parse(markup.Replace("SHADOW", bottom)
                .Replace("SQUARE_START", square > 0 ? "<Grid Width='" + square + "' Height='" + square + "'>" : "")
                .Replace("SQUARE_END", square > 0 ? "</Grid>" : "")
                .Replace("UNDERLAY", depth > 0 ? wash : "").Replace("OVERLAY", depth == 0 ? wash : "")
                .Replace("GUTTER", lift + "," + lift + "," + depth + "," + depth)
                .Replace("OUTLINE", outline).Replace("LINE", line).Replace("TINT", tint)
                .Replace("INSET", depth == 0 ? "0" : line));
            Connect(template.Triggers, ButtonBase.IsPressedProperty, "Plate");
            return template;
        }

        private static void Connect(TriggerCollection triggers, DependencyProperty pressed, string target)
        {
            // The later trigger wins while multiple conditions hold.
            AddState(triggers, UIElement.IsMouseOverProperty, true, 1, target);
            AddState(triggers, pressed, true, 2, target);
            AddState(triggers, UIElement.IsEnabledProperty, false, 3, target);
        }

        private static void AddState(TriggerCollection triggers, DependencyProperty property, bool value, int state, string target)
        {
            var trigger = new Trigger { Property = property, Value = value };
            trigger.Setters.Add(new Setter(StateProperty, state, target));
            triggers.Add(trigger);
        }

        // Editor switches and pickers own their own template. Only the small
        // movable part travels, not the row label, input or popup anchor.
        internal static void StyleField(Style style, bool picker)
        {
            Connect(style.Triggers, picker ? ComboBox.IsDropDownOpenProperty : ButtonBase.IsPressedProperty, null);
        }

        private static void StateChanged(DependencyObject sender, DependencyPropertyChangedEventArgs e)
        {
            var plate = sender as Grid;
            var owner = plate == null ? sender as Control : plate.TemplatedParent as Control;
            if (owner == null || owner.Template == null) return;
            if (plate == null) plate = owner.Template.FindName("Plate", owner) as Grid;
            var wash = owner.Template.FindName("Wash", owner) as Border;
            if (plate == null || wash == null) return;

            int state = (int)e.NewValue;
            bool hover = state == 1, down = state == 2;
            bool animate = state != 3 && !Personalization.ReduceMotion && plate.IsLoaded && SystemParameters.ClientAreaAnimation &&
                !SystemParameters.HighContrast;
            int ms = !animate ? 0 : down ? 60 : hover ? 145 : 125;
            var margins = plate.Margin;
            bool raised = margins.Right > 0;
            if (raised)
            {
                var slide = plate.RenderTransform as TranslateTransform;
                if (slide == null) plate.RenderTransform = slide = new TranslateTransform();
                double pos = !animate ? 0 : down ? margins.Right : hover ? -margins.Left : 0;
                Move(slide, TranslateTransform.XProperty, pos, ms);
                Move(slide, TranslateTransform.YProperty, pos, ms);
            }
            bool orange = Personalization.Current.Arcade && (owner.Template == Navigation || owner.Template == Selected ||
                owner.Template == Primary || owner.Template == Command || owner.Template == Small);
            double opacity = orange ? (down ? .78 : 1) : down ? (raised ? .57 : .28) : (raised ? .34 : .15);
            Move(wash, UIElement.OpacityProperty, down || hover ? opacity : 0, ms);
        }

        // Sample the current value when the pointer reverses. A new animation
        // replaces the old clock instead of queuing another trip to the edge.
        private static void Move(IAnimatable part, DependencyProperty property, double target, int ms)
        {
            var obj = (DependencyObject)part;
            double from = (double)obj.GetValue(property);
            obj.SetValue(property, target);
            part.BeginAnimation(property, ms == 0 || from == target ? null :
                new DoubleAnimation(from, target, TimeSpan.FromMilliseconds(ms)) {
                    EasingFunction = new CubicEase { EasingMode = EasingMode.EaseOut },
                    FillBehavior = FillBehavior.Stop
                });
        }
    }
}
