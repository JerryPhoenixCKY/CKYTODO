using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using System.Text.RegularExpressions;

namespace Dayfold
{
    public sealed class ScheduleEvent
    {
        public string Title, Location, Description;
        public DateTime Start, End;
        public bool AllDay;
    }

    // Civil recurrence dates stay in the publisher's zone until an occurrence is displayed.
    public static class CalendarEngine
    {
        const int MaxEvents = 10000;
        static readonly string[] Weekdays = { "SU", "MO", "TU", "WE", "TH", "FR", "SA" };
        static FormatException Bad(string message) { return new FormatException(message); }
        static DateTime AddClamped(DateTime date, TimeSpan delta)
        {
            long ticks = Math.Max(-date.Ticks, Math.Min(DateTime.MaxValue.Ticks-date.Ticks,delta.Ticks));
            return date.AddTicks(ticks);
        }

        sealed class Field
        {
            public string Key, Value;
            public Dictionary<string, string> Params = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
            public string Param(string name) { string value; return Params.TryGetValue(name, out value) ? value : ""; }
            public static Field Parse(string line)
            {
                bool quoted = false;
                var parts = new List<string>();
                int mark = 0;
                for (int i = 0; i < line.Length; i++)
                {
                    char c = line[i];
                    if (c == '"') quoted = !quoted;
                    if (quoted || (c != ';' && c != ':')) continue;
                    parts.Add(line.Substring(mark, i - mark)); mark = i + 1;
                    if (c != ':') continue;
                    var result = new Field { Key = parts[0].ToUpperInvariant(), Value = line.Substring(mark) };
                    foreach (var part in parts.Skip(1))
                    {
                        int eq = part.IndexOf('=');
                        if (eq > 0) result.Params[part.Substring(0, eq)] = part.Substring(eq + 1).Trim('"');
                    }
                    return result;
                }
                throw Bad(UiLang.Pick("日历属性的格式无效。", "Invalid calendar property format."));
            }
        }

        static string Unescape(string value)
        {
            return Regex.Replace(value ?? "", @"\\([nN,;\\])", m => "nN".Contains(m.Groups[1].Value) ? "\n" : m.Groups[1].Value);
        }
        static string Value(List<Field> fields, string name)
        {
            var field = fields.FirstOrDefault(x => x.Key == name); return field == null ? "" : field.Value;
        }

        sealed class Stamp
        {
            public DateTime Wall;
            public TimeZoneInfo Zone;
            public bool AllDay;
            public bool ObservesDaylight { get { return !AllDay && (Zone ?? TimeZoneInfo.Local).SupportsDaylightSavingTime; } }
            public bool MissingTime(DateTime wall) { return ObservesDaylight && (Zone ?? TimeZoneInfo.Local).IsInvalidTime(wall); }
            public DateTime Instant(DateTime wall)
            {
                var z = Zone ?? TimeZoneInfo.Local;
                TimeSpan offset = z.IsAmbiguousTime(wall) ? z.GetAmbiguousTimeOffsets(wall).Max() :
                    z.GetUtcOffset(z.IsInvalidTime(wall) ? wall.AddHours(-4) : wall);
                return DateTime.SpecifyKind(AddClamped(wall,-offset),DateTimeKind.Utc);
            }
        }
        sealed class SourceZones
        {
            readonly Dictionary<string,string> aliases = new Dictionary<string,string>(StringComparer.OrdinalIgnoreCase);
            readonly Dictionary<string,TimeZoneInfo> fixedZones = new Dictionary<string,TimeZoneInfo>(StringComparer.OrdinalIgnoreCase);

            public void Register(List<Field> zone, List<Field> standard, int observances)
            {
                string id = Value(zone,"TZID"), location = Value(zone,"X-LIC-LOCATION");
                if (id == "") return;
                if (location != "") aliases[id] = location;
                string offset = Value(standard,"TZOFFSETTO");
                if (observances != 1 || offset != Value(standard,"TZOFFSETFROM")) return;
                var match = Regex.Match(offset, @"^([+-])([0-9]{2})([0-9]{2})(?:00)?$");
                if (!match.Success) return;
                int hours = int.Parse(match.Groups[2].Value, CultureInfo.InvariantCulture);
                int minutes = int.Parse(match.Groups[3].Value, CultureInfo.InvariantCulture);
                if (minutes >= 60 || hours*60+minutes > 840) return;
                var span = TimeSpan.FromMinutes((hours*60+minutes) * (offset[0]=='-' ? -1 : 1));
                string label = "UTC" + offset;
                fixedZones[id] = TimeZoneInfo.CreateCustomTimeZone(label,span,label,label);
            }

            public TimeZoneInfo Find(string id)
            {
                TimeZoneInfo zone;
                return fixedZones.TryGetValue(id,out zone) ? zone : CalendarZones.Find(id,aliases);
            }
        }
        static Stamp Date(Field field, string value, SourceZones aliases, Stamp fallback)
        {
            // Older Google birthday exports append Z to all-day recurrence dates.
            if (fallback != null && fallback.AllDay && (field.Key=="RDATE" || field.Key=="EXDATE") &&
                value.Length==9 && value.EndsWith("Z",StringComparison.OrdinalIgnoreCase)) value=value.Substring(0,8);
            if (field.Param("VALUE").Equals("PERIOD",StringComparison.OrdinalIgnoreCase) || value.Contains("/"))
                throw Bad(UiLang.Pick("暂不支持 RDATE 时段。请将其导出为单独的日程。", "RDATE periods are not supported. Export them as separate events."));
            bool allDay = value.Length == 8, utc = value.EndsWith("Z", StringComparison.OrdinalIgnoreCase);
            string kind = field.Param("VALUE").ToUpperInvariant();
            if (kind != "" && kind != (allDay ? "DATE" : "DATE-TIME")) throw Bad(UiLang.Pick("日历日期的类型无效。", "Invalid calendar date type."));
            DateTime wall;
            string raw = utc ? value.Substring(0, value.Length - 1) : value;
            string[] formats = allDay ? new[]{"yyyyMMdd"} : new[]{"yyyyMMdd'T'HHmmss", "yyyyMMdd'T'HHmm"};
            if (!DateTime.TryParseExact(raw, formats, CultureInfo.InvariantCulture, DateTimeStyles.None, out wall)
                || wall.Year < 100)
                throw Bad(UiLang.Pick("日历中含有无效的日期或时间。", "The calendar contains an invalid date or time."));
            string id = field.Param("TZID");
            TimeZoneInfo zone = null;
            if (!allDay)
            {
                if (utc) zone = TimeZoneInfo.Utc;
                else if (id != "") zone = aliases.Find(id);
                else if (fallback != null) zone = fallback.Zone;
            }
            return new Stamp { Wall = wall, Zone = zone, AllDay = allDay };
        }

        sealed class Rule
        {
            public string Freq;
            public int Interval = 1, Count = int.MaxValue, WeekStart = 1;
            public Stamp Until;
            public int[] ByMonth = new int[0], ByMonthDay = new int[0], ByPos = new int[0];
            public readonly Dictionary<DayOfWeek,HashSet<int>> Days = new Dictionary<DayOfWeek,HashSet<int>>();
            static int[] Numbers(string value, int min, int max)
            {
                return value.Split(',').Select(s => {
                    int i; if (!int.TryParse(s, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out i) || i == 0 || i < min || i > max)
                        throw Bad(UiLang.Pick("重复日程的数值无效。", "Invalid value for a recurring event."));
                    return i;
                }).Distinct().ToArray();
            }
            static int Positive(string value)
            {
                int n; if (!int.TryParse(value, NumberStyles.None, CultureInfo.InvariantCulture, out n) || n <= 0) throw Bad(UiLang.Pick("重复间隔或次数无效。", "Invalid repeat interval or count."));
                return n;
            }
            public static Rule Parse(Field f, Stamp start, SourceZones aliases)
            {
                if (f.Value.Length > 16384) throw Bad(UiLang.Pick("单条日程重复规则最多可包含 16,384 个字符。", "Each recurrence rule can contain up to 16,384 characters."));
                var r = new Rule(); var seen = new HashSet<string>();
                foreach (string part in f.Value.ToUpperInvariant().Split(';'))
                {
                    var kv = part.Split('='); if (kv.Length != 2 || !seen.Add(kv[0])) throw Bad(UiLang.Pick("重复日程规则无效。", "Invalid recurrence rule."));
                    string v = kv[1];
                    switch (kv[0])
                    {
                        case "FREQ": r.Freq = v; break;
                        case "INTERVAL": r.Interval = Positive(v); break;
                        case "COUNT": r.Count = Positive(v); break;
                        case "UNTIL": r.Until = Date(f,v,aliases,start); break;
                        case "WKST": r.WeekStart = Array.IndexOf(Weekdays,v); if (r.WeekStart < 0) throw Bad(UiLang.Pick("无效的周起始日。", "Invalid first day of the week.")); break;
                        case "BYMONTH": r.ByMonth = Numbers(v,1,12); break;
                        case "BYMONTHDAY": r.ByMonthDay = Numbers(v,-31,31); break;
                        case "BYSETPOS": r.ByPos = Numbers(v,-366,366); break;
                        case "BYDAY":
                            foreach (string token in v.Split(','))
                            {
                                var match = Regex.Match(token, @"^([+-]?[1-9][0-9]?)?(SU|MO|TU|WE|TH|FR|SA)$");
                                if (!match.Success) throw Bad(UiLang.Pick("重复日程中的星期无效。", "Invalid weekday for a recurring event."));
                                int ordinal = match.Groups[1].Success ? Numbers(match.Groups[1].Value,-53,53)[0] : 0;
                                var weekday = (DayOfWeek)Array.IndexOf(Weekdays,match.Groups[2].Value);
                                HashSet<int> ordinals;
                                if (!r.Days.TryGetValue(weekday,out ordinals)) {
                                    ordinals = new HashSet<int>();
                                    r.Days.Add(weekday,ordinals);
                                }
                                ordinals.Add(ordinal);
                            }
                            break;
                        default: throw Bad(UiLang.Pick("暂不支持此重复规则：", "Unsupported recurrence rule: ") + kv[0].Substring(0,Math.Min(24,kv[0].Length)));
                    }
                }
                if (!new[]{"DAILY","WEEKLY","MONTHLY","YEARLY"}.Contains(r.Freq))
                    throw Bad(UiLang.Pick("支持按日、周、月和年重复的日程。", "Only daily, weekly, monthly and yearly repeats are supported."));
                if (seen.Contains("COUNT") && seen.Contains("UNTIL")) throw Bad(UiLang.Pick("重复规则同时指定了次数和结束时间。", "A repeat rule cannot specify both a count and an end date."));
                if ((r.Freq == "DAILY" || r.Freq == "WEEKLY") && r.Days.Values.Any(set => set.Any(ordinal => ordinal != 0))) throw Bad(UiLang.Pick("星期序号仅适用于按月或按年重复。", "Numbered weekdays require monthly or yearly repeats."));
                return r;
            }
            public DateTime Period(DateTime d)
            {
                switch (Freq)
                {
                    case "DAILY": return d.Date;
                    case "WEEKLY": return AddClamped(d.Date,TimeSpan.FromDays(-(((int)d.DayOfWeek - WeekStart + 7) % 7)));
                    case "MONTHLY": return new DateTime(d.Year,d.Month,1);
                    default: return new DateTime(d.Year,1,1);
                }
            }
            public int Distance(DateTime a, DateTime b)
            {
                if (Freq == "DAILY") return (b-a).Days;
                if (Freq == "WEEKLY") return (b-a).Days/7;
                if (Freq == "MONTHLY") return (b.Year-a.Year)*12+b.Month-a.Month;
                return b.Year-a.Year;
            }
            public DateTime Shift(DateTime a, int periods)
            {
                if (Freq == "DAILY") return a.AddDays(periods);
                if (Freq == "WEEKLY") return a.AddDays((long)periods*7);
                if (Freq == "MONTHLY") return a.AddMonths(periods);
                return a.AddYears(periods);
            }
            bool Matches(DateTime d, DateTime start)
            {
                if (ByMonth.Length > 0 && !ByMonth.Contains(d.Month)) return false;
                bool dayFilter = ByMonthDay.Length > 0 || Days.Count > 0;
                if (Freq == "YEARLY" && ByMonth.Length == 0 && !dayFilter && d.Month != start.Month) return false;
                if (!dayFilter && (Freq == "MONTHLY" || Freq == "YEARLY") && d.Day != start.Day) return false;
                if (Freq == "WEEKLY" && Days.Count == 0 && d.DayOfWeek != start.DayOfWeek) return false;
                int monthDays = DateTime.DaysInMonth(d.Year,d.Month);
                if (ByMonthDay.Length > 0 && !ByMonthDay.Contains(d.Day) && !ByMonthDay.Contains(d.Day - monthDays - 1)) return false;
                if (Days.Count == 0) return true;
                HashSet<int> ordinals;
                if (!Days.TryGetValue(d.DayOfWeek,out ordinals)) return false;
                bool yearOrdinal = Freq == "YEARLY" && ByMonth.Length == 0;
                int n = yearOrdinal ? d.DayOfYear : d.Day, total = yearOrdinal ? (DateTime.IsLeapYear(d.Year) ? 366 : 365) : monthDays;
                return ordinals.Contains(0) || ordinals.Contains((n-1)/7+1) || ordinals.Contains(-((total-n)/7+1));
            }
            public List<DateTime> Candidates(DateTime period, DateTime start, Budget budget)
            {
                var dates = new List<DateTime>();
                int count = Freq == "YEARLY" ? (DateTime.IsLeapYear(period.Year) ? 366 : 365) :
                    Freq == "MONTHLY" ? DateTime.DaysInMonth(period.Year,period.Month) : Freq == "WEEKLY" ? 7 : 1;
                count = Math.Min(count,(DateTime.MaxValue.Date-period).Days+1);
                for (int i=0; i<count; i++)
                {
                    budget.Spend();
                    DateTime d = period.AddDays(i);
                    if (Matches(d,start)) dates.Add(d + start.TimeOfDay);
                }
                if (ByPos.Length == 0) return dates;
                return ByPos.Select(p => p > 0 ? p-1 : dates.Count+p).Where(i => i>=0 && i<dates.Count).Distinct().OrderBy(i => i).Select(i => dates[i]).ToList();
            }
        }

        sealed class Entry
        {
            public string Uid, Title, Location, Description;
            public Stamp Start, RecurrenceId;
            public bool Cancelled;
            public int Sequence, NominalDays;
            public TimeSpan Duration;
            public Rule Rule;
            public List<Stamp> Extra = new List<Stamp>();
            public HashSet<long> Omit = new HashSet<long>();
        }
        static Entry ParseEvent(List<Field> fields, SourceZones aliases, int index, bool cancel)
        {
            var e = new Entry { Uid = Value(fields,"UID"), Title = Unescape(Value(fields,"SUMMARY")),
                Location = Unescape(Value(fields,"LOCATION")), Description = Unescape(Value(fields,"DESCRIPTION")),
                Cancelled = cancel || Value(fields,"STATUS").Equals("CANCELLED",StringComparison.OrdinalIgnoreCase) };
            if (e.Uid == "") e.Uid = "\0" + index;
            if (e.Title == "") e.Title = UiLang.Pick("无标题日程", "Untitled event");
            int.TryParse(Value(fields,"SEQUENCE"),out e.Sequence);
            var start = fields.FirstOrDefault(x => x.Key == "DTSTART");
            var rid = fields.FirstOrDefault(x => x.Key == "RECURRENCE-ID");
            if (rid != null)
            {
                if (rid.Param("RANGE") != "") throw Bad(UiLang.Pick("暂不支持一次调整所有后续日程的 RANGE 参数。", "Changing future events with the RANGE parameter is not supported."));
                e.RecurrenceId = Date(rid,rid.Value,aliases,null);
            }
            if (e.Cancelled) return e;
            if (start == null) throw Bad(UiLang.Pick("日程缺少开始时间。", "An event is missing its start time."));
            e.Start = Date(start,start.Value,aliases,null);
            var end = fields.FirstOrDefault(x => x.Key == "DTEND");
            string duration = Value(fields,"DURATION");
            if (end != null && duration != "") throw Bad(UiLang.Pick("同一日程不能同时指定结束时间和持续时长。", "An event cannot specify both an end time and a duration."));
            if (end != null)
            {
                var stop = Date(end,end.Value,aliases,e.Start);
                if (e.Start.AllDay != stop.AllDay) throw Bad(UiLang.Pick("日程起止时间的类型不一致。", "The event start and end must use the same date type."));
                if (e.Start.AllDay) e.NominalDays = (stop.Wall - e.Start.Wall).Days;
                else e.Duration = stop.Instant(stop.Wall) - e.Start.Instant(e.Start.Wall);
            }
            else if (duration != "")
            {
                var m = Regex.Match(duration, @"^\+?P(?:(\d+)W|(?:(\d+)D)?(?:T(?:(\d+)H)?(?:(\d+)M)?(?:(\d+)S)?)?)$");
                if (!m.Success || duration.EndsWith("T") || !m.Groups.Cast<Group>().Skip(1).Any(g => g.Success)) throw Bad(UiLang.Pick("日程时长无效。", "Invalid event duration."));
                Func<int,double> n = i => m.Groups[i].Success ? double.Parse(m.Groups[i].Value,CultureInfo.InvariantCulture) : 0;
                double nominal = n(1)*7+n(2), seconds = n(3)*3600+n(4)*60+n(5);
                if (nominal+seconds/86400 > 3652059) throw Bad(UiLang.Pick("日程时长超出了日期范围。", "The event duration exceeds the supported date range."));
                e.NominalDays = (int)nominal; e.Duration = TimeSpan.FromSeconds(seconds);
            }
            else if (e.Start.AllDay) e.NominalDays = 1;
            if (e.NominalDays < 0 || e.Duration < TimeSpan.Zero || (e.Start.AllDay && e.Duration != TimeSpan.Zero)) throw Bad(UiLang.Pick("日程结束时间无效。", "Invalid event end time."));
            if (e.NominalDays + e.Duration.TotalDays > (DateTime.MaxValue.Date - e.Start.Wall.Date).TotalDays+1) throw Bad(UiLang.Pick("日程时长超出了日期范围。", "The event duration exceeds the supported date range."));
            foreach (var f in fields)
            {
                if (f.Key == "RRULE")
                {
                    if (e.Rule != null) throw Bad(UiLang.Pick("同一日程有多个重复规则。", "An event has more than one recurrence rule."));
                    e.Rule = Rule.Parse(f,e.Start,aliases);
                }
                if (f.Key == "EXRULE") throw Bad(UiLang.Pick("暂不支持 EXRULE，请使用 EXDATE 表示停课日期。", "EXRULE is not supported. Use EXDATE for canceled classes."));
                if (f.Key == "RDATE" || f.Key == "EXDATE")
                {
                    foreach (var part in f.Value.Split(','))
                    {
                        var d = Date(f,part,aliases,e.Start);
                        if (d.AllDay != e.Start.AllDay) throw Bad(UiLang.Pick("重复日期与日程开始时间的类型不一致。", "The repeat dates and the event start must use the same date type."));
                        if (f.Key == "RDATE") e.Extra.Add(d); else e.Omit.Add(d.Instant(d.Wall).Ticks);
                    }
                }
            }
            return e;
        }

        static List<Entry> Parse(string text)
        {
            if (String.IsNullOrWhiteSpace(text) || text.Length > 2097152) throw Bad(UiLang.Pick("日历为空或超过 2 MiB。", "The calendar is empty or exceeds 2 MiB."));
            var lines = new List<string>();
            var current = new StringBuilder();
            foreach (string physical in text.TrimStart('\uFEFF').Replace("\r\n","\n").Replace('\r','\n').Split('\n'))
            {
                if (physical.Length > 0 && (physical[0] == ' ' || physical[0] == '\t')) current.Append(physical.Substring(1));
                else { if (current.Length > 0) lines.Add(current.ToString()); current.Clear(); current.Append(physical); }
            }
            if (current.Length > 0) lines.Add(current.ToString());
            var stack = new Stack<string>(); var entries = new List<List<Field>>();
            var parsed = new List<Entry>();
            var aliases = new SourceZones();
            var zone = new List<Field>(); var standard = new List<Field>();
            int calendarCount = 0, observances = 0;
            bool cancel = false, inStandard = false;
            foreach (var line in lines)
            {
                var f = Field.Parse(line);
                if (f.Key == "BEGIN")
                {
                    string name = f.Value.ToUpperInvariant();
                    if ((stack.Count == 0) != (name == "VCALENDAR") || stack.Count > 16) throw Bad(UiLang.Pick("需要一个有效的 iCalendar 文件。", "Choose a valid iCalendar file."));
                    if (stack.Count == 2 && stack.Peek() == "VTIMEZONE" && (name == "STANDARD" || name == "DAYLIGHT"))
                    {
                        observances++;
                        inStandard = name == "STANDARD";
                    }
                    stack.Push(name);
                    if (stack.Count == 2 && name == "VEVENT") { if (parsed.Count + entries.Count >= MaxEvents) throw Bad(UiLang.Pick("单个来源的日程过多。", "This source contains too many events.")); entries.Add(new List<Field>()); }
                    if (stack.Count == 2 && name == "VTIMEZONE") { zone.Clear(); standard.Clear(); observances = 0; inStandard = false; }
                }
                else if (f.Key == "END")
                {
                    if (stack.Count == 0 || !stack.Peek().Equals(f.Value,StringComparison.OrdinalIgnoreCase)) throw Bad(UiLang.Pick("日历组件没有完整结束。", "An iCalendar component is missing its closing line."));
                    if (stack.Count == 2 && stack.Peek() == "VTIMEZONE")
                        aliases.Register(zone,standard,observances);
                    if (stack.Count == 3 && stack.Peek() == "STANDARD") inStandard = false;
                    stack.Pop();
                    if (stack.Count == 0)
                    {
                        string prefix = calendarCount.ToString(CultureInfo.InvariantCulture) + ":";
                        foreach (var fields in entries)
                        {
                            var entry = ParseEvent(fields,aliases,parsed.Count,cancel);
                            entry.Uid = prefix + entry.Uid;
                            parsed.Add(entry);
                        }
                        calendarCount++; entries.Clear(); aliases = new SourceZones(); cancel = false;
                    }
                }
                else if (stack.Count == 0) throw Bad(UiLang.Pick("日历组件外含有无效内容。", "Invalid content outside an iCalendar component."));
                else if (stack.Count == 1 && f.Key == "VERSION" && f.Value != "2.0") throw Bad(UiLang.Pick("仅支持 iCalendar 2.0 文件。", "Only iCalendar 2.0 files are supported."));
                else if (stack.Count == 1 && f.Key == "CALSCALE" && !f.Value.Equals("GREGORIAN",StringComparison.OrdinalIgnoreCase)) throw Bad(UiLang.Pick("暂不支持此日历系统。", "This calendar system is not supported."));
                else if (stack.Count == 1 && f.Key == "METHOD" && f.Value.Equals("CANCEL",StringComparison.OrdinalIgnoreCase)) cancel = true;
                else if (stack.Count == 2 && stack.Peek() == "VEVENT") entries.Last().Add(f);
                else if (stack.Count == 2 && stack.Peek() == "VTIMEZONE") zone.Add(f);
                else if (inStandard && stack.Count == 3 && stack.Peek() == "STANDARD") standard.Add(f);
            }
            if (calendarCount == 0 || stack.Count != 0) throw Bad(UiLang.Pick("日历文件不完整。", "The calendar file is incomplete."));
            return parsed;
        }
        static readonly object CacheLock = new object();
        static readonly LinkedList<KeyValuePair<string,List<Entry>>> Cache = new LinkedList<KeyValuePair<string,List<Entry>>>();
        static List<Entry> Load(string text)
        {
            lock (CacheLock)
            {
                foreach (var cached in Cache) if (cached.Key == text) return cached.Value;
            }
            var value = Parse(text);
            lock (CacheLock) { Cache.AddFirst(new KeyValuePair<string,List<Entry>>(text,value)); if (Cache.Count > 4) Cache.RemoveLast(); }
            return value;
        }
        public static void Validate(string ics) { Load(ics); }

        sealed class Budget
        {
            int left = 2000000;
            public void Spend() { if (--left < 0) throw Bad(UiLang.Pick("此来源的重复规则过于复杂。", "The recurrence rules in this source are too complex.")); }
        }
        static IEnumerable<Stamp> Starts(Entry entry, DateTime from, DateTime to, Budget budget)
        {
            var s = entry.Start;
            yield return s;
            foreach (var extra in entry.Extra) yield return extra;
            var r = entry.Rule; if (r == null) yield break;
            DateTime origin = r.Period(s.Wall);
            int max = r.Distance(origin,r.Period(to.Date));
            if (max < 0) yield break;
            int first = Math.Max(0, r.Distance(origin,r.Period(from.Date)) / r.Interval);
            long seen = 1;
            if (r.Count != int.MaxValue && first > 0)
            {
                if (!s.ObservesDaylight && r.Freq == "DAILY" && r.Days.Count == 0 && r.ByMonth.Length == 0 && r.ByMonthDay.Length == 0 && r.ByPos.Length == 0)
                    seen = first;
                else if (!s.ObservesDaylight && r.Freq == "WEEKLY" && r.ByMonth.Length == 0 && r.ByMonthDay.Length == 0)
                {
                    var firstWeek = r.Candidates(origin,s.Wall,budget);
                    seen = 1L + firstWeek.Count(d => d > s.Wall) + (first-1L)*firstWeek.Count;
                }
                else first = 0;
            }
            for (long p = (long)first*r.Interval; p <= max && seen < r.Count; p += r.Interval)
            {
                var period = r.Shift(origin,(int)p);
                if (r.Until != null && period.Date > AddClamped(r.Until.Wall.Date,TimeSpan.FromDays(1))) yield break;
                foreach (var wall in r.Candidates(period,s.Wall,budget))
                {
                    if (wall <= s.Wall || s.MissingTime(wall)) continue;
                    if (r.Until != null && (r.Until.AllDay ? wall.Date > r.Until.Wall.Date : s.Instant(wall) > r.Until.Instant(r.Until.Wall))) yield break;
                    if (++seen > r.Count) yield break;
                    if (wall >= from && wall < to) yield return new Stamp {Wall=wall,Zone=s.Zone,AllDay=s.AllDay};
                }
            }
        }
        static void Emit(List<ScheduleEvent> result, Entry e, Stamp s, DateTime from, DateTime to)
        {
            DateTime start = s.AllDay ? s.Wall : s.Instant(s.Wall).ToLocalTime();
            DateTime endDay = AddClamped(s.Wall,TimeSpan.FromDays(e.NominalDays));
            DateTime end = s.AllDay ? endDay : AddClamped(s.Instant(endDay),e.Duration).ToLocalTime();
            if (start >= to || (end == start ? start < from : end <= from)) return;
            if (result.Count >= 30000) throw Bad(UiLang.Pick("此日期范围内的日程过多。", "There are too many events in this date range."));
            result.Add(new ScheduleEvent { Title=e.Title,Location=e.Location,Description=e.Description,Start=start,End=end,AllDay=s.AllDay });
        }
        public static List<ScheduleEvent> Read(string ics, DateTime fromLocalInclusive, DateTime toLocalExclusive)
        {
            var result = new List<ScheduleEvent>(); var budget = new Budget();
            if (toLocalExclusive <= fromLocalInclusive) return result;
            if ((toLocalExclusive-fromLocalInclusive).TotalDays > 370) throw Bad(UiLang.Pick("一次最多查看一年的日程。", "You can view up to one year of events at a time."));
            foreach (var group in Load(ics).GroupBy(e => e.Uid))
            {
                var master = group.Where(e => e.RecurrenceId == null).OrderBy(e => e.Sequence).LastOrDefault();
                if (master != null && master.Cancelled) continue;
                var detached = group.Where(e => e.RecurrenceId != null).GroupBy(e => e.RecurrenceId.Instant(e.RecurrenceId.Wall).Ticks)
                    .ToDictionary(g => g.Key,g => g.OrderBy(e => e.Sequence).Last());
                foreach (var item in detached.Values) if (!item.Cancelled) Emit(result,item,item.Start,fromLocalInclusive,toLocalExclusive);
                if (master == null) continue;
                var seen = new HashSet<long>(master.Omit); seen.UnionWith(detached.Keys);
                long lookback = (long)master.NominalDays + master.Duration.Days + 3;
                DateTime lower = AddClamped(fromLocalInclusive.Date,TimeSpan.FromDays(-lookback));
                DateTime upper = AddClamped(toLocalExclusive.Date,TimeSpan.FromDays(3));
                foreach (var s in Starts(master,lower,upper,budget))
                    if (seen.Add(s.Instant(s.Wall).Ticks)) Emit(result,master,s,fromLocalInclusive,toLocalExclusive);
            }
            return result.OrderBy(e => e.Start).ThenBy(e => e.Title,StringComparer.Ordinal).ToList();
        }
    }
}
