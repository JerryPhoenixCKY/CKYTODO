using System;
using System.Globalization;

namespace Dayfold
{
    // One locale per running desktop session. A background calendar parse can
    // read the same language without changing the machine's formatting rules.
    internal static partial class UiLang
    {
        static volatile bool english;
        public static bool En { get { return english; } }
        public static void Select(string code) { english = code == "en"; }
        public static string Pick(string zh, string en) { return english ? en : zh; }
        public static CultureInfo Culture { get { return CultureInfo.GetCultureInfo(Pick("zh-CN", "en-US")); } }
        public static string Date(DateTime d) { return d.ToString(Pick("yyyy年M月d日", "MMM d, yyyy"), Culture); }
        public static string Month(DateTime d) { return d.ToString(Pick("yyyy年M月", "MMMM yyyy"), Culture); }
        public static string Count(int n, string singular, string plural)
        {
            return n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? singular : plural);
        }
    }
}
