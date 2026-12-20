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
            internal bool Mono { get { return Key == "mono"; } }
            internal bool Arcade { get { return Key == "arcade"; } }
            internal string OnAccent { get { return Mono ? "#FFFFFF" : Ink; } }
            internal string ControlAccent { get { return Mono ? Deadline : Accent; } }
            internal string CheckedFill { get { return Mono ? Marker : Arcade ? SideLabel : Accent; } }
            internal string Hover { get { return Arcade ? "#FF6B00" : Mono ? "#A0A0A0" : Accent; } }
            internal string Deadline { get { return Mono ? "#B9EFDA" : Arcade ? "#97EBAD" : Brand.TaskGreen; } }
            internal string DeadlineInk { get { return Mono ? "#134B3F" : Arcade ? "#0B4626" : Brand.TaskGreenInk; } }
            internal string Marker { get { return Mono ? "#52DCAD" : Arcade ? "#00CC70" : "#DCFA86"; } }
            internal string Indicator { get { return Mono || Arcade ? Marker : "#DAFA94"; } }
            internal string SectionFill { get { return Arcade ? SideLabel : Lavender; } }
            internal string ImportantFill { get { return Arcade ? SideBadge : Lavender; } }
            internal string Surface { get { return Dark ? "#152D59" : Brand.CardPaper; } }
            internal string Shadow { get { return Dark ? "#06132E" : Ink; } }
            internal string Outline { get { return Dark ? "#91ABDA" : Ink; } }
            internal string Danger { get { return Mono ? "#B53646" : Arcade ? "#B91C1C" : Dark ? "#FFAAC0" : "#A32D54"; } }
            internal string DangerFill { get { return Mono ? "#FFE7E8" : Arcade ? "#FFE3DC" : Dark ? "#51233D" : "#FFF1F4"; } }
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
            },
            new Swatch("mono", "墨白", "Mono", "#171717", "#E2E2E2", "#26BD96", "#F1F1F1") {
                Ink = "#111111", Soft = "#343434", Muted = "#575757", Link = "#171717",
                Paper = "#FAFAFA", Rail = "#F4F4F4", Rule = "#CDCDCD", Lavender = "#EDEDED",
                Sidebar = "#E7E7E7", SideKey = "#FFFFFF", SideEdge = "#222222", SideIcon = "#222222",
                SideShadow = "#111111", SideLabel = "#CECECE", SideRule = "#929292", SideBadge = "#E5E5E5",
                ControlLine = "#848484", FieldLine = "#4B4B4B", ScrollThumb = "#797979",
                ArtGrid = "#C8C8C8", ArtShadow = "#AFAFAF", ArtSpine = "#767676", ArtHeader = "#4B4B4B"
            },
            new Swatch("arcade", "街机黄", "Arcade", "#FFD600", "#FFCA28", "#14BEA5", "#FFF4CF") {
                Ink = "#0A0A0A", Soft = "#353535", Muted = "#5D594E", Link = "#161616",
                Paper = "#FFFBF0", Rail = "#FFF1C1", Rule = "#DCCEAE", Lavender = "#FFE88C",
                Sidebar = "#FFE88C", SideKey = "#FFFFFF", SideEdge = "#0A0A0A", SideIcon = "#0A0A0A",
                SideShadow = "#0A0A0A", SideLabel = "#63E5D0", SideRule = "#897148", SideBadge = "#FFB876",
                ControlLine = "#84704D", FieldLine = "#0A0A0A", ScrollThumb = "#937230",
                ArtGrid = "#E9A71B", ArtShadow = "#F28A22", ArtSpine = "#3BD7C3", ArtHeader = "#FF6B00"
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
