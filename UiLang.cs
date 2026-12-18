using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;

namespace Dayfold
{
    // One locale per running desktop session. A background calendar parse can
    // read the same language without changing the machine's formatting rules.
    internal static partial class UiLang
    {
        public const string Hant = "zh-Hant";
        static volatile string language = "zh";
        public static string Code { get { return language; } }
        public static bool En { get { return language == "en"; } }
        public static bool Traditional { get { return language == Hant; } }
        public static string Normalize(string code) { return code == "en" || code == Hant ? code : "zh"; }
        public static void Select(string code) { language = Normalize(code); }
        public static string Pick(string zh, string en) { return En ? en : Zh(zh); }
        public static string Zh(string label) { return Traditional ? ToTraditional(label) : label; }
        public static CultureInfo Culture { get { return CultureInfo.GetCultureInfo(En ? "en-US" : Traditional ? "zh-HK" : "zh-CN"); } }

        // Only UI copy is converted. Format user titles and other data into labels afterwards.
        internal static string ToTraditional(string label)
        {
            return String.IsNullOrEmpty(label) ? label : TraditionalLabels.Cache.GetValue(label, TraditionalLabels.Translate);
        }

        static class TraditionalLabels
        {
            internal static readonly ConditionalWeakTable<string,string> Cache = new ConditionalWeakTable<string,string>();
            static readonly Dictionary<string,string> Words = new Dictionary<string,string>(StringComparer.Ordinal);
            static readonly Regex Tokens;

            static TraditionalLabels()
            {
                const string prefix = "window.CKTraditional = ";
                string source;
                using (var reader = new StreamReader(typeof(UiLang).Assembly.GetManifestResourceStream("zh-hant.js")))
                    source = reader.ReadToEnd().Trim();
                var data = (Dictionary<string,object>)new JavaScriptSerializer()
                    .DeserializeObject(source.Substring(prefix.Length).TrimEnd(';'));
                var phrases = (Dictionary<string,object>)data["phrases"];
                foreach (var pair in phrases) Words.Add(pair.Key, (string)pair.Value);
                string from = (string)data["from"], to = (string)data["to"];
                for (int i = 0; i < from.Length; i++) Words.Add(from[i].ToString(), to[i].ToString());
                var alternatives = phrases.Keys.OrderByDescending(key => key.Length).Select(Regex.Escape);
                Tokens = new Regex(String.Join("|", alternatives) + "|[" + Regex.Escape(from) + "]", RegexOptions.CultureInvariant);
            }

            internal static string Translate(string label)
            {
                return Tokens.Replace(label, match => Words[match.Value]);
            }
        }
        public static string Date(DateTime d) { return d.ToString(Pick("yyyy年M月d日", "MMM d, yyyy"), Culture); }
        public static string Month(DateTime d) { return d.ToString(Pick("yyyy年M月", "MMMM yyyy"), Culture); }
        public static string Count(int n, string singular, string plural)
        {
            return n.ToString(CultureInfo.InvariantCulture) + " " + (n == 1 ? singular : plural);
        }
    }
}
