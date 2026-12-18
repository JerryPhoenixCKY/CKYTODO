using System;
using System.Windows.Media;

namespace Dayfold
{
    internal static class Personalization
    {
        internal sealed class Swatch
        {
            internal readonly string Key, Accent, Hero, Meter, Weekend;
            internal bool Dark { get { return Key == "dusk"; } }
            internal string Surface { get { return Dark ? "#152D59" : Brand.CardPaper; } }
            internal string Shadow { get { return Dark ? "#06132E" : Ink; } }
            internal string Outline { get { return Dark ? "#91ABDA" : Ink; } }
            internal string Danger { get { return Dark ? "#FFAAC0" : "#A32D54"; } }
            internal string DangerFill { get { return Dark ? "#51233D" : "#FFF1F4"; } }
            internal string Ink = Brand.Ink, Soft = Brand.Soft, Muted = Brand.Muted, Link = Brand.Link;
            internal string Paper = Brand.Paper, Rail = Brand.Rail, Rule = Brand.Rule, Lavender = Brand.Lavender;
            internal string Sidebar = Brand.Sidebar, SideKey = Brand.SideKey, SideEdge = Brand.SideEdge;
            internal string SideIcon = Brand.SideIcon, SideShadow = Brand.SideShadow, SideLabel = Brand.SideLabel;
            internal string SideRule = Brand.SideRule, SideBadge = Brand.SideBadge;
            internal string ControlLine = "#A177CB", FieldLine = "#9763B9", ScrollThumb = "#AC8DDE";
            internal string ArtGrid = "#BF93E9", ArtShadow = "#A77FD6", ArtSpine = "#9B71D9", ArtHeader = "#7041CB";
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
            new Swatch("blue", "海洋蓝", "Blue", Brand.Blue, "#AEDAFF", "#125795", "#EAF5FF") {
                Ink = "#132A46", Soft = "#284C70", Muted = "#446585", Link = "#125795",
                Paper = "#F8FCFF", Rail = "#F0F7FF", Rule = "#CCDFF0", Lavender = "#E2F1FF",
                Sidebar = "#DCEEFF", SideKey = "#ECF6FF", SideEdge = "#B3D6F6", SideIcon = "#26547F",
                SideShadow = "#A9CCEC", SideLabel = "#B5DCFF", SideRule = "#8DBCE6", SideBadge = "#C4E3FF",
                ControlLine = "#689CD0", FieldLine = "#4785BD", ScrollThumb = "#7CB4E9",
                ArtGrid = "#89C2F3", ArtShadow = "#6DAAE0", ArtSpine = "#498FD2", ArtHeader = "#206CC2"
            },
            new Swatch("orange", "爱马仕橙", "Hermès Orange", "#FF6900", "#FF944D", "#913600", "#FFEBD9") {
                Ink = "#32190D", Soft = "#683418", Muted = "#834625", Link = "#913600",
                Paper = "#FFFBF5", Rail = "#FFF1E3", Rule = "#F0C9A9", Lavender = "#FFE6CD",
                Sidebar = "#FFD7B5", SideKey = "#FFEAD6", SideEdge = "#F2AA70", SideIcon = "#84350B",
                SideShadow = "#E99A58", SideLabel = "#FFAB66", SideRule = "#CD7436", SideBadge = "#FFC18C",
                ControlLine = "#C86C2C", FieldLine = "#B25919", ScrollThumb = "#DF7C39",
                ArtGrid = "#EB772B", ArtShadow = "#D7661E", ArtSpine = "#EB6214", ArtHeader = "#A43F07"
            },
            new Swatch("dusk", "暮云蓝", "Dusk", "#35569B", "#25478F", "#EAB7C0", "#252F58") {
                Ink = "#F1F3FF", Soft = "#CED8F7", Muted = "#B3C6ED", Link = "#FFCCD2",
                Paper = "#0D1C3D", Rail = "#102349", Rule = "#354D7C", Lavender = "#283F75",
                Sidebar = "#112852", SideKey = "#193568", SideEdge = "#405E99", SideIcon = "#BBD1F9",
                SideShadow = "#06132E", SideLabel = "#414678", SideRule = "#696DA4", SideBadge = "#303E70",
                ControlLine = "#627FB7", FieldLine = "#7594CB", ScrollThumb = "#7E80B7",
                ArtGrid = "#445DA1", ArtShadow = "#142754", ArtSpine = "#6770A9", ArtHeader = "#526AB0"
            }
        };
        internal static Swatch Palette(string key)
        {
            return Array.Find(Choices, choice => choice.Key == key) ?? Choices[0];
        }
        static Personalization() { Current = Choices[0]; }
        internal static Swatch Current { get; private set; }
        internal static bool ReduceMotion { get; private set; }
        static Swatch applied;

        internal static void Apply(AppOptions options)
        {
            Current = Palette(options.Appearance);
            ReduceMotion = options.ReduceMotion;
            if (Current == applied || System.Windows.Application.Current == null) return;
            DialogTheme.Apply(Current);
            DesktopChrome.ApplyTheme();
            applied = Current;
        }
    }
}
