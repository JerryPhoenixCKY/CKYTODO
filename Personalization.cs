using System;
using System.Windows.Media;

namespace Dayfold
{
    internal static class Personalization
    {
        internal sealed class Swatch
        {
            internal readonly string Key, Accent, Hero, Meter, Weekend;
            readonly string chinese, english;
            internal string Name { get { return UiLang.Pick(chinese, english); } }
            Brush accentBrush, heroBrush;
            internal Brush AccentBrush { get { return accentBrush ?? (accentBrush = DialogTheme.Paint(Accent)); } }
            internal Brush HeroBrush { get { return heroBrush ?? (heroBrush = DialogTheme.Paint(Hero)); } }

            internal Swatch(string key, string zh, string en, string accent, string hero, string meter, string weekend)
            {
                Key = key; chinese = zh; english = en;
                Accent = accent; Hero = hero; Meter = meter; Weekend = weekend;
            }
        }

        internal static readonly Swatch[] Choices = {
            new Swatch("lilac", "香芋紫", "Lilac", Brand.Accent, Brand.Hero, Brand.Progress, "#F6EDFF"),
            new Swatch("rose", "樱花粉", "Rose", Brand.Rose, "#FFD0E0", "#9D265B", "#FFF0F5"),
            new Swatch("apricot", "杏子橙", "Apricot", Brand.Apricot, "#FFD8A8", "#994410", "#FFF3E4"),
            new Swatch("mint", "薄荷绿", "Mint", Brand.Mint, "#B8F1DF", "#126756", "#E5FAF3")
        };
        internal static Swatch Palette(string key)
        {
            return Array.Find(Choices, choice => choice.Key == key) ?? Choices[0];
        }
        static Personalization() { Current = Choices[0]; }
        internal static Swatch Current { get; private set; }
        internal static bool ReduceMotion { get; private set; }

        internal static void Apply(AppOptions options)
        {
            Current = Palette(options.Appearance);
            ReduceMotion = options.ReduceMotion;
        }
    }
}
