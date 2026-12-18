using System.Windows;
using System.Windows.Media;

namespace Dayfold
{
    // The same sky is drawn behind both date cards. Keep the left side quiet for text.
    internal static class DuskSky
    {
        internal static readonly DrawingBrush Wide = Sky(false);
        internal static readonly DrawingBrush Compact = Sky(true);

        static Color ColorOf(string value) { return (Color)ColorConverter.ConvertFromString(value); }

        static void Layer(DrawingContext context, string color, string path)
        {
            context.DrawGeometry(new SolidColorBrush(ColorOf(color)), null, Geometry.Parse(path));
        }

        static DrawingBrush Sky(bool compact)
        {
            var group = new DrawingGroup();
            using (var dc = group.Open()) {
                var sky = new LinearGradientBrush { StartPoint = new Point(.48, 0), EndPoint = new Point(.58, 1) };
                sky.GradientStops.Add(new GradientStop(ColorOf("#0C3177"), 0));
                sky.GradientStops.Add(new GradientStop(ColorOf("#25478F"), .49));
                sky.GradientStops.Add(new GradientStop(ColorOf("#5265A1"), .78));
                sky.GradientStops.Add(new GradientStop(ColorOf("#C08EA8"), 1));
                dc.DrawRectangle(sky, null, new Rect(0, 0, 360, 100));

                Layer(dc, "#6397B5F6", "M21 8h1v1h-1z M96 17h1v1h-1z M143 7h1v1h-1z M185 21h1v1h-1z M234 9h1v1h-1z M271 26h1v1h-1z M310 7h1v1h-1z M347 26h1v1h-1z M155 41h1v1h-1z M117 47h1v1h-1z");
                Layer(dc, "#E0ECFF", "M119 11l.6 2.4 2.4 .6-2.4 .6-.6 2.4-.6-2.4-2.4-.6 2.4-.6z M203 9h1v1h-1z M167 28h1v1h-1z M298 18h1v1h-1z M336 10v2h2v1h-2v2h-1v-2h-2v-1h2v-2z");

                // Stepped cloud edges pick up the last peach light on the horizon.
                Layer(dc, "#EAB7C0", "M91 77h22v-5h11v-6h7v-3h11v5h8v-2h11v-7h5v-8h6v-4h11v3h5v8h16v20H91Z");
                Layer(dc, "#9B86AE", "M75 81h37v-6h16v-7h5v-3h10v5h13v-3h7v-5h7v-8h5v-4h10v5h7v5h10v-6h8v-9h8v-7h15v6h10v13h36v25H75Z");
                Layer(dc, "#6566A0", "M70 90V77h28v-3h16v4h12v-5h12v-4h6v5h13v-4h15v-8h5v-4h6v-5h6v6h8v3h18v-8h7v-7h8v-4h12v7h8v5h16v7h18v-8h26v-4h17v6h10v-5h7v-9h16v49Z");
                Layer(dc, "#394C86", "M0 68h12v4h24v4h24v5h30v4h26v-4h9v-3h13v3h18v-3h14v-6h9v-5h12v-4h9v6h16v-4h13v-9h9v-4h10v9h13v5h11v4h19v-3h12v-6h23v4h20v-8h14v30H0Z");
                Layer(dc, "#192F64", "M0 100V79h18v5h29v4h25v6h29v3h26v-3h26v-3h14v-4h6v-3h9v4h6v-2h7v-9h4v-4h6v13h9v3h6v-5h9v-4h7v4h12v-3h19v-4h9v-5h9v5h16v-3h17v5h14v-5h8v-4h9v-4h11v33Z");
                Layer(dc, "#FFD0C5", "M162 94h2v1h-2z M177 89h1v2h-1z M182 91h2v1h-2z M202 80h1v2h-1z M202 85h1v1h-1z M213 91h3v1h-3z M231 87h2v1h-2z M329 84h2v1h-2z M345 80h1v1h-1z");
                var shade = new LinearGradientBrush { StartPoint = new Point(0, 0), EndPoint = new Point(1, 0) };
                shade.GradientStops.Add(new GradientStop(ColorOf("#A8112852"), 0));
                shade.GradientStops.Add(new GradientStop(ColorOf("#90102A63"), compact ? .63 : .27));
                shade.GradientStops.Add(new GradientStop(ColorOf("#00102A63"), compact ? .88 : .48));
                dc.DrawRectangle(shade, null, new Rect(0, 0, 360, 100));
            }
            var brush = new DrawingBrush(group) { Stretch = Stretch.Fill };
            brush.Freeze();
            return brush;
        }
    }
}
