using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Web.Script.Serialization;
using System.Xml;

namespace Dayfold
{
    // This is a proposal, never a TodoItem or an operation on the store.
    internal sealed class VoiceDraft
    {
        internal string Title, Date, Time, ListName, Notes;
        internal string[] Steps, Tags;
        internal int? Priority, Reminder;
        internal TodoItem Rule;

        internal static string Prompt(DateTimeOffset now)
        {
            var dates = Enumerable.Range(0, 14).Select(i => now.Date.AddDays(i)).Select(day =>
                day.ToString("yyyy-MM-dd dddd", CultureInfo.InvariantCulture) + " (" + (int)day.DayOfWeek + ") 星期" +
                "日一二三四五六"[(int)day.DayOfWeek]);
            using (var reader = new StreamReader(typeof(VoiceDraft).Assembly.GetManifestResourceStream("voice-prompt.txt")))
                return reader.ReadToEnd().Replace("{{NOW}}", now.ToString("yyyy-MM-dd dddd HH:mm zzz", CultureInfo.InvariantCulture))
                    .Replace("{{DAYS}}", String.Join(", ", dates));
        }

        internal static TodoList SpokenList(IEnumerable<TodoList> lists, string spoken)
        {
            if (String.IsNullOrWhiteSpace(spoken)) return null;
            string name = spoken.Trim();
            var exact = lists.Where(item => UiLang.MatchesListName(item, name)).Take(2).ToArray();
            if (exact.Length != 0) return exact.Length == 1 ? exact[0] : null;
            foreach (string suffix in new[] { "清单", "清單", " list" }) {
                if (!name.EndsWith(suffix, StringComparison.OrdinalIgnoreCase)) continue;
                string shortName = name.Substring(0, name.Length - suffix.Length).TrimEnd();
                var matches = lists.Where(item => UiLang.MatchesListName(item, shortName)).Take(2).ToArray();
                return matches.Length == 1 ? matches[0] : null;
            }
            return null;
        }

        static void Require(bool valid)
        {
            if (!valid) throw new FormatException();
        }

        static string Text(object raw, int limit, bool multiline = false, bool empty = false)
        {
            if (raw == null) return null;
            string value = raw as string;
            Require(value != null && value.Length <= limit);
            value = XmlConvert.VerifyXmlChars(value).Trim();
            Require((empty || value.Length != 0) && (multiline || !value.Any(Char.IsControl)));
            return value;
        }

        static int? Number(object raw, int min, int max)
        {
            if (raw == null) return null;
            Require(raw is int && (int)raw >= min && (int)raw <= max);
            return (int)raw;
        }

        static object[] Items(object raw, int max)
        {
            object[] items = raw == null ? new object[0] : raw as object[];
            Require(items != null && items.Length <= max && !items.Any(i => i == null));
            return items;
        }

        static DateTime? ReadDate(string date, string pattern)
        {
            if (date == null) return null;
            return DateTime.ParseExact(date, pattern, CultureInfo.InvariantCulture, DateTimeStyles.None);
        }

        static Dictionary<string, object> ReadObject(string response)
        {
            Require(response != null && response.Length <= 64000);
            var json = response.Trim();
            if (json.StartsWith("```", StringComparison.Ordinal) && json.EndsWith("```", StringComparison.Ordinal)) {
                int skip = json.StartsWith("```json", StringComparison.OrdinalIgnoreCase) ? 7 : 3;
                json = json.Substring(skip, json.Length - skip - 3).Trim();
            }
            var parser = new JavaScriptSerializer { MaxJsonLength = 64000, RecursionLimit = 6 };
            var values = parser.DeserializeObject(json) as Dictionary<string,object>;
            Require(values != null);
            return values;
        }

        internal static VoiceDraft Parse(string response, DateTime? formDate)
        {
            return ParseAt(response, formDate, DateTime.Now, null);
        }

        // Some extractors omit both recurrence fields. Recover only a single, affirmative
        // weekday that agrees with the returned date. Never rewrite an explicit rule.
        static readonly Regex Weekday = new Regex(
            @"\b(?:(every) )?(monday|tuesday|wednesday|thursday|friday|saturday|sunday)s?\b|(每 ?(?:[个個] ?)?)?(?:周|週|星期|[礼禮]拜) ?([一二三四五六日天])",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);
        static readonly Regex AmbiguousWeek = new Regex(
            @"\b(?:no|not|never|except|excluding|exclude|without|skip|cancel|stop|only|instead|rather|once|other|until|" +
            @"starting|start|beginning|begin|from|next|today|tomorrow|yesterday|alternate|every|weekly|monthly|yearly|daily|" +
            @"weekends?|weekdays?|weeks?|months?|years?|days?|later|delay|postpone|after|first|second|third|fourth|last|or|" +
            @"mon|tues?|wed|thu(?:rs)?|fri|sat|sun|jan(?:uary)?|feb(?:ruary)?|mar(?:ch)?|apr(?:il)?|may|jun(?:e)?|jul(?:y)?|" +
            @"aug(?:ust)?|sep(?:tember)?|oct(?:ober)?|nov(?:ember)?|dec(?:ember)?|\d+(?:st|nd|rd|th))\b|n['’]t\b|\d[/.-]\d|" +
            @"[不没沒勿非除隔僅仅別别每只周週年月號号從从起後后]|星期|[礼禮]拜|取消|跳[過过]|[開开]始|改成|改[为為]|延[期遲迟]|今天|明天|後天|下次|一次",
            RegexOptions.IgnoreCase | RegexOptions.CultureInvariant);

        static int SpokenWeekday(string words)
        {
            if (String.IsNullOrEmpty(words) || words.Length > 1000) return -1;
            words = Regex.Replace(words.Normalize(System.Text.NormalizationForm.FormKC), @"\s+", " ");
            var day = Weekday.Match(words);
            if (!day.Success || !(day.Groups[1].Success || day.Groups[3].Success) || day.NextMatch().Success) return -1;
            string after = words.Substring(day.Index + day.Length);
            if (AmbiguousWeek.IsMatch(words.Substring(0, day.Index) + " " + after)) return -1;
            if (day.Groups[2].Success)
                return Array.FindIndex(CultureInfo.InvariantCulture.DateTimeFormat.DayNames,
                    name => String.Equals(name, day.Groups[2].Value, StringComparison.OrdinalIgnoreCase));
            if (Regex.IsMatch(after, @"^ *(?:次|回|[个個場场遍堂节節]|小[时時]|分[钟鐘])")) return -1;
            if (Regex.IsMatch(after, @"^ *(?:[、,和及與与至到或/-] *)*[一二三四五六日天1-7](?![\d:點点時时])")) return -1;
            return "日一二三四五六天".IndexOf(day.Groups[4].Value, StringComparison.Ordinal) % 7;
        }

        internal static VoiceDraft ParseAt(string response, DateTime? formDate, DateTime localNow, string transcript)
        {
            try {
                var data = ReadObject(response);
                Func<string,object> field = key => {
                    object value;
                    if (!data.TryGetValue(key, out value)) return null;
                    data.Remove(key);
                    return value;
                };
                object rawDate = field("date");
                var result = new VoiceDraft {
                    Title = Text(field("title"), 256), Date = Text(rawDate, 10), Time = Text(field("time"), 5, false, true),
                    Priority = Number(field("priority"), 0, 2), Reminder = Number(field("reminderMinutes"), -1, 43200),
                    ListName = Text(field("list"), 128), Notes = Text(field("notes"), 12000, true),
                    Tags = Items(field("tags"), 32).Select(t => Text(t, 64)).ToArray(),
                    Steps = Items(field("steps"), 64).Select(t => Text(t, 256)).ToArray()
                };
                Require(result.Title != null);
                bool timed = !String.IsNullOrEmpty(result.Time);
                if (timed) ReadDate(result.Time, "HH:mm");
                string repeat = Text(field("repeat"), 7);
                if (result.Date != null && (repeat == null || repeat == "weekly") &&
                    !data.ContainsKey("weekdays") && !data.ContainsKey("interval") && !data.ContainsKey("count") && !data.ContainsKey("until")) {
                    int dayIndex = SpokenWeekday(transcript);
                    if (dayIndex >= 0 && (result.Date == "next" || (int)ReadDate(result.Date, "yyyy-MM-dd").Value.DayOfWeek == dayIndex)) {
                        repeat = "weekly";
                        data.Add("weekdays", new object[] { dayIndex });
                    }
                }
                var rule = new TodoItem { Repeat = repeat };
                int? interval = Number(field("interval"), 1, 999);
                rule.RepeatInterval = interval ?? 1;
                rule.RepeatUntil = Text(field("until"), 10);
                rule.RepeatCount = Number(field("count"), 1, 9999) ?? 0;
                foreach (object weekday in Items(field("weekdays"), 7)) {
                    int flag = 1 << Number(weekday, 0, 6).Value;
                    Require(repeat == "weekly" && (rule.RepeatWeekdays & flag) == 0);
                    rule.RepeatWeekdays |= flag;
                }
                if (result.Date == "next") {
                    Require((string)rawDate == "next" && repeat == "weekly" && rule.RepeatWeekdays != 0);
                    var first = localNow.Date;
                    if (timed && String.CompareOrdinal(result.Time, localNow.ToString("HH:mm", CultureInfo.InvariantCulture)) < 0)
                        first = first.AddDays(1);
                    while ((rule.RepeatWeekdays & (1 << (int)first.DayOfWeek)) == 0) first = first.AddDays(1);
                    result.Date = first.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                }
                DateTime? date = ReadDate(result.Date, "yyyy-MM-dd") ?? formDate;
                if (timed || result.Reminder >= 0 || (repeat != null && repeat != "none")) Require(date.HasValue);
                if (rule.RepeatUntil != null) Require(rule.RepeatCount == 0 && ReadDate(rule.RepeatUntil, "yyyy-MM-dd") >= date);
                int? ordinal = Number(field("ordinal"), -1, 4), day = Number(field("weekday"), 0, 6);
                int? monthDay = Number(field("monthDay"), 1, 31);
                Require(day.HasValue == ordinal.HasValue && ordinal != 0 && !(day.HasValue && monthDay.HasValue));
                if (monthDay.HasValue || day.HasValue) Require(repeat == "monthly" || repeat == "yearly");
                rule.RepeatMonthDay = monthDay ?? 0;
                rule.RepeatOrdinal = ordinal ?? 0;
                rule.RepeatWeekday = day ?? 0;
                if (repeat == null || repeat == "none") Require(interval == null && rule.RepeatUntil == null && rule.RepeatCount == 0);
                else Require(repeat == "daily" || repeat == "weekly" || repeat == "monthly" || repeat == "yearly");
                Require(data.Count == 0);
                if (repeat != null) result.Rule = rule;
                return result;
            } catch (Exception ex) {
                if (!(ex is FormatException || ex is ArgumentException || ex is InvalidOperationException ||
                    ex is XmlException || ex is OverflowException || ex is System.Text.RegularExpressions.RegexMatchTimeoutException)) throw;
                throw new InvalidDataException(UiLang.Pick("未识别出有效任务。请补充具体日期、时间或重复条件后重试。",
                    "No valid task found. Check the dates, time and repeat details, then try again."));
            }
        }
    }
}
