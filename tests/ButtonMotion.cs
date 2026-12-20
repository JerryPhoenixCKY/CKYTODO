using System;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Threading;

namespace Dayfold.Tests
{
    internal static class ButtonMotion
    {
        [STAThread]
        static int Main()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            string folder = Path.Combine(Path.GetTempPath(), "CKYTODO-Buttons-" + Guid.NewGuid().ToString("N"));
            try {
                using (var planner = new Planner(new Store(folder))) {
                    var main = new MainWindow(planner);
                    Exercise(main, "addTask");
                    planner.State.Options.FontScalePercent = 150;
                    Exercise(new Preferences(planner, main), "close");
                    Check(planner.UpdateOptions(o => { o.ReduceMotion = true; o.Appearance = "blue"; }), "apply motion preference");
                    Exercise(new Preferences(planner, main), "close", true);
                    foreach (string key in new[] { "mono", "arcade" }) {
                        Check(planner.UpdateOptions(o => { o.ReduceMotion = false; o.Appearance = key; }), "apply " + key);
                        Exercise(new Preferences(planner, main), "close", false, key);
                    }
                    main.Close();
                }
                Console.WriteLine("PASS  Main and dialog button shadows, hover, press, reversal, disabling and stable hit targets");
                return 0;
            } catch (Exception error) { Console.Error.WriteLine(error); return 1; }
            finally {
                app.Shutdown();
                if (Directory.Exists(folder)) {
                    foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
                    Directory.Delete(folder);
                }
            }
        }

        static void Exercise(Window window, string field, bool reduced = false, string theme = null)
        {
            window.WindowStartupLocation = WindowStartupLocation.Manual;
            window.Left = SystemParameters.VirtualScreenLeft - 2000;
            window.Top = SystemParameters.VirtualScreenTop - 1600;
            window.ShowInTaskbar = window.ShowActivated = false;
            window.Show();
            window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { }));
            var button = (Button)window.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(window);
            var plate = (Grid)button.Template.FindName("Plate", button);
            var shadow = (Border)button.Template.FindName("Shadow", button);
            var wash = (Border)button.Template.FindName("Wash", button);
            Check(plate != null && plate.IsLoaded && shadow != null && wash != null && !shadow.IsHitTestVisible &&
                button.Effect == null && plate.Effect == null && shadow.Effect == null, field + " flat layers");
            var offset = shadow.TranslatePoint(new Point(), plate);
            Check(shadow.IsVisible && shadow.Background != null && offset.X > 0 && offset.Y > 0, field + " solid offset shadow");

            // Replay the actual template triggers without moving the system cursor.
            Func<DependencyProperty, Setter> trigger = property => button.Template.Triggers.OfType<Trigger>()
                .Where(t => t.Property == property && Equals(t.Value, true))
                .SelectMany(t => t.Setters.OfType<Setter>()).Single(s => s.TargetName == plate.Name && s.Property.Name == "State");
            var over = trigger(UIElement.IsMouseOverProperty);
            var press = trigger(ButtonBase.IsPressedProperty);
            var state = over.Property;
            var rest = plate.GetValue(state);
            var root = (FrameworkElement)window.Content;
            Func<Rect> bounds = () => button.TransformToAncestor(root).TransformBounds(new Rect(button.RenderSize));
            Rect original = bounds();
            Action stable = delegate {
                Check(bounds() == original, field + " kept its layout slot");
                foreach (double x in new[] { original.Left + .5, original.Right - .5 })
                    foreach (double y in new[] { original.Top + .5, original.Bottom - .5 }) {
                        var hit = root.InputHitTest(new Point(x, y)) as DependencyObject;
                        Check(hit == button || (hit != null && button.IsAncestorOf(hit)), field + " corner hit");
                    }
            };
            stable();
            double idle = wash.Opacity;
            plate.SetCurrentValue(state, over.Value);
            bool animated = !reduced && SystemParameters.ClientAreaAnimation && !SystemParameters.HighContrast;
            if (reduced) Check(!wash.HasAnimatedProperties && wash.Background.ToString() == "#FF69B5FF" &&
                shadow.Background.ToString() != "#FF281735", "instant blue hover and themed shadow");
            Check(plate.RenderTransform.HasAnimatedProperties == animated, field + " respects system motion preference");
            Settle(); stable();
            var hover = plate.RenderTransform.Value;
            double tint = wash.Opacity;
            if (theme == "arcade") Check(tint == 1 && wash.Background.ToString() == "#FFFF6B00" &&
                shadow.Background.ToString() == "#FF0A0A0A", "Arcade orange hover with black shadow");
            if (theme == "mono") Check(tint < .5 && wash.Background.ToString() == "#FFA0A0A0" &&
                button.Foreground.ToString() == "#FFFFFFFF", "Mono preserves white text on a dark hover");
            Check(tint > idle && (animated ? hover.OffsetX < 0 && hover.OffsetY < 0 : hover.IsIdentity), field + " lifted");
            plate.SetCurrentValue(state, press.Value);
            Settle(); stable();
            var down = plate.RenderTransform.Value;
            Check((theme == "arcade" ? wash.Opacity > idle && wash.Opacity < tint : wash.Opacity > tint)
                && (animated ? down.OffsetX > 0 && down.OffsetY > 0 : down.IsIdentity), field + " depressed");
            for (int i = 0; i < 6; ++i) {
                plate.SetCurrentValue(state, over.Value);
                plate.SetCurrentValue(state, press.Value);
            }
            plate.SetCurrentValue(state, rest);
            Settle(); stable();
            Check(plate.RenderTransform.Value.IsIdentity && wash.Opacity == idle, field + " settled after rapid reversals");
            plate.SetCurrentValue(state, over.Value);
            button.IsEnabled = false;
            Settle();
            Check(plate.RenderTransform.Value.IsIdentity && wash.Opacity == idle, field + " disabled mid-hover");
        }

        static void Settle()
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(300) };
            timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
            timer.Start(); Dispatcher.PushFrame(frame);
        }

        static void Check(bool ok, string message)
        {
            if (!ok) throw new InvalidOperationException("Button motion: " + message);
        }
    }
}
