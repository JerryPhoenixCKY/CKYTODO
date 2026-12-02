using System.Windows;
using System.Windows.Media;

namespace Dayfold
{
    internal static class TextScale
    {
        internal static double Factor(int percent)
        {
            return (AppOptions.FontScaleChoices.Contains(percent) ? percent : AppOptions.DefaultFontScale) / 100.0;
        }

        internal static double Apply(FrameworkElement content, int percent)
        {
            double factor = Factor(percent);
            var previous = content.LayoutTransform.Value;
            if (previous.M11 == factor && previous.M22 == factor) return factor;
            if (factor == 1.0) content.ClearValue(FrameworkElement.LayoutTransformProperty);
            else
            {
                var transform = new ScaleTransform(factor, factor);
                transform.Freeze(); content.LayoutTransform = transform;
            }
            return factor;
        }
    }
}
