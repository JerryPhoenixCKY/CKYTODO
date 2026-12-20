using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using Dayfold;

static class VoiceDraftChecks
{
    static readonly Type Draft = typeof(TodoItem).Assembly.GetType("Dayfold.VoiceDraft", true);
    const BindingFlags Static = BindingFlags.Static | BindingFlags.NonPublic;

    static object Parse(string json, DateTime? formDate = null)
    {
        return Draft.GetMethod("Parse", Static).Invoke(null, new object[] { json, formDate });
    }

    static T Read<T>(object draft, string name)
    {
        return (T)Draft.GetField(name, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(draft);
    }

    static void Require(bool pass, string message)
    {
        if (!pass) throw new Exception(message);
    }

    static string Reject(string input)
    {
        try { Parse(input); }
        catch (TargetInvocationException e) {
            if (e.InnerException is InvalidDataException) return e.InnerException.Message;
            throw;
        }
        throw new Exception("Accepted invalid task: " + input.Substring(0, Math.Min(100, input.Length)));
    }

    static void SpokenListNames()
    {
        var ui = typeof(TodoItem).Assembly.GetType("Dayfold.UiLang", true);
        var select = ui.GetMethod("Select");
        var display = ui.GetMethod("ListName", new[] { typeof(TodoList) });
        var matches = (Func<TodoList,string,bool>)Delegate.CreateDelegate(typeof(Func<TodoList,string,bool>),
            ui.GetMethod("MatchesListName"));
        var resolve = (Func<IEnumerable<TodoList>,string,TodoList>)Delegate.CreateDelegate(
            typeof(Func<IEnumerable<TodoList>,string,TodoList>), Draft.GetMethod("SpokenList", Static));
        var messages = new HashSet<string>();
        foreach (var locale in new[] { "zh", "zh-Hant", "en" }) {
            select.Invoke(null, new object[] { locale });
            Require(messages.Add(Reject("{}")), locale + " localizes invalid dictation feedback");
            var lists = AppState.Fresh().Lists;
            var study = lists.Single(l => l.Id == "study");
            var expected = locale == "en" ? "Study" : locale == "zh-Hant" ? "學習" : "学习";
            Require((string)display.Invoke(null, new object[] { study }) == expected, locale + " selected");
            foreach (string alias in new[] { "Study", "study", "学习", "學習" })
                Require(lists.Single(l => matches(l, alias)) == study, locale + " can understand " + alias);
            foreach (string name in new[] { "學習清單", "学习清单", "Study LIST", "Study 清單" })
                Require(resolve(lists, name) == study, "understand spoken list suffix " + name);
            var named = new TodoList { Id = "named", Title = "Study list" };
            Require(resolve(lists.Concat(new[] { named }), "Study List") == named, "exact title takes precedence over short form");
            Require(lists.Single(l => matches(l, "Work")).Id == "work" && lists.Single(l => matches(l, "生活")).Id == "life" &&
                lists.Single(l => matches(l, "Inbox")).Id == "inbox", "default list names in either language");
            var custom = new TodoList { Id = "custom", Title = "学习" };
            Require(!matches(custom, "Study") && !matches(custom, "學習") && matches(custom, "学习"),
                "a user title is not a built-in alias");
            lists.Add(custom);
            Require(resolve(lists, "学习清单") == null && resolve(lists, "学习") == null, "never choose ambiguous lists");
            Require(lists.Count(l => matches(l, "学习")) == 2, "ambiguous dictation must not resolve to one list");
            study.Title = "Research";
            Require(!matches(study, "Study") && !matches(study, "學習") && matches(study, "research"),
                "renamed list no longer accepts default aliases");
        }
        select.Invoke(null, new object[] { "zh" });
    }

    static void Main()
    {
        SpokenListNames();
        // Thai Buddhist calendar and a non-integral offset expose locale and time-zone mistakes.
        Thread.CurrentThread.CurrentCulture = CultureInfo.GetCultureInfo("th-TH");
        var now = new DateTimeOffset(2028, 2, 29, 23, 59, 0, TimeSpan.FromMinutes(345));
        var prompt = (string)Draft.GetMethod("Prompt", Static).Invoke(null, new object[] { now });
        Require(!prompt.Contains("{{NOW}}") && prompt.Contains("2028-02-29 Tuesday 23:59 +05:45"), "prompt local clock");
        Require(!prompt.Contains("{{DAYS}}") && prompt.Contains("2028-02-29 Tuesday (2) 星期二, 2028-03-01 Wednesday (3)") &&
            prompt.Contains("2028-03-13 Monday (1)") && !prompt.Contains("2028-03-14"), "two-week local reference across leap day");
        var dictation = (Func<string,DateTime?,DateTime,string,object>)Delegate.CreateDelegate(
            typeof(Func<string,DateTime?,DateTime,string,object>), Draft.GetMethod("ParseAt", Static));
        Func<string,DateTime?,DateTime,object> parseAt = (json,date,clock) => dictation(json,date,clock,null);
        var quick = (Func<string,string>)Delegate.CreateDelegate(typeof(Func<string,string>), Draft.GetMethod("QuickTask", Static));
        var reference = new DateTime(2028,2,28,23,59,59);
        foreach (var row in new[] {
            new[] {"明天下午两点半开组会。","开组会","2028-02-29","14:30"},
            new[] {"後天上午九點交報告","交報告","2028-03-01","09:00"},
            new[] {"今天 23:59 取快递","取快递","2028-02-28","23:59"},
            new[] {"Tomorrow at 3:30 pm, call Alex.","call Alex","2028-02-29","15:30"},
            new[] {"Today at 12 a.m. email Jo","email Jo","2028-02-28","00:00"},
            new[] {"Tomorrow at 12 PM text Sam","text Sam","2028-02-29","12:00"}
        }) {
            var fast = dictation(quick(row[0]), null, reference, row[0]);
            Require(Read<string>(fast,"Title") == row[1] && Read<string>(fast,"Date") == row[2] && Read<string>(fast,"Time") == row[3],
                "quick task failed for " + row[0]);
        }
        foreach (string complex in new[] { "明天下午两点开会提前十分钟提醒", "明天三点开会", "明天中午十二点交报告", "明天上午九点开会，改到十点",
            "明天 25:00 跑步", "明天早上八点跑步，每天重复", "Tomorrow at 3 pm call Alex urgently", "Tomorrow at 3 pm call Alex instead",
            "Today at 3:75 pm call Alex", "Today at 7 am call Alex every week", "Today at 7 am call tomorrow", "明天 18:00 开会，重要" })
            Require(quick(complex) == null, "skipped extraction on " + complex);
        Require(Read<string>(parseAt("{\"title\":\"x\",\"date\":\"in2days\"}", null, new DateTime(2027,12,31)), "Date") == "2028-01-02",
            "year rollover from relative date");
        Reject("{\"title\":\"x\",\"date\":\"tomorrow \"}");
        var clockTime = new DateTime(2026, 12, 16, 9, 0, 0);
        const string meeting = "{\"title\":\"開會\",\"date\":\"next\",\"time\":\"14:00\",\"list\":\"工作清單\",\"reminderMinutes\":10}";
        object chinese = dictation(meeting, null, clockTime, "每週一下午兩點開會,放到工作清單,標為重要提前十分鐘提醒我");
        Require(Read<string>(chinese, "Date") == "2026-12-21" && Read<TodoItem>(chinese, "Rule").RepeatWeekdays == 2,
            "an omitted Mandarin weekly rule still uses the requested day");
        const string study = "{\"title\":\"Study English\",\"date\":\"2026-12-18\",\"time\":\"15:00\",\"priority\":1,\"list\":\"Study List\",\"reminderMinutes\":15}";
        object english = dictation(study, null, clockTime,
            "Study English every Friday at 3 in the afternoon. Add it to the Study List. This task is important. Remind me 15 minutes before.");
        Require(Read<TodoItem>(english, "Rule").RepeatWeekdays == 32 && Read<string>(english, "Date") == "2026-12-18",
            "omitted weekly rule recovered only with the matching date");
        foreach (string words in new[] { "Don't repeat every Friday", "Every Friday except Sunday", "every Thursday",
            "every Friday and Monday", "每周五、六上课", "不要每週五上課", "下周开始每周五开会", "每周五和周一", "每周五和三開會",
            "每周五次", "每週五個任務", "每周五分鐘", "每個星期五堂課", "Every Friday from February 1st" })
            Require(Read<TodoItem>(dictation(study, null, clockTime, words), "Rule") == null, "avoid inferring ambiguous rule " + words);
        var once = dictation(study.Replace("{", "{\"repeat\":\"none\","), null, clockTime, "every Friday");
        Require(Read<TodoItem>(once, "Rule").Repeat == "none", "preserve explicit non-repeating response");
        const string next = "{\"title\":\"Meeting\",\"repeat\":\"weekly\",\"date\":\"next\",\"weekdays\":[2,5]";
        Require(Read<string>(parseAt(next + "}", null, now.DateTime), "Date") == "2028-02-29", "all-day today is still valid");
        Require(Read<string>(parseAt(next + ",\"time\":\"23:59\"}", null, now.DateTime), "Date") == "2028-02-29",
            "the current minute remains valid");
        Require(Read<string>(parseAt(next + ",\"time\":\"10:00\"}", null, now.DateTime), "Date") == "2028-03-03",
            "skip a passed time to the next weekday, even across a month boundary");
        Require(Read<string>(parseAt(next + "}", null, new DateTime(2026,12,31)), "Date") == "2027-01-01",
            "year rollover for recurring speech");
        Reject("{\"title\":\"x\",\"date\":\"next\"}");
        Reject("{\"title\":\"x\",\"date\":\"next \",\"repeat\":\"weekly\",\"weekdays\":[1]}");
        Reject("{\"title\":\"x\",\"date\":\"next\",\"repeat\":\"weekly\",\"weekdays\":[]}");
        Reject("{\"title\":\"x\",\"date\":\"next\",\"repeat\":\"monthly\",\"weekdays\":[1]}");

        object weekly = Parse("```json\n" +
            "{\"title\":\" 组会 \",\"date\":\"2027-01-04\",\"time\":\"14:00\",\"list\":\"研究\",\"priority\":2," +
            "\"repeat\":\"weekly\",\"weekdays\":[1,3],\"interval\":2,\"count\":4,\"reminderMinutes\":20," +
            "\"tags\":[\"论文\"],\"steps\":[\"整理数据\",\"导出图表\"],\"notes\":\"第一行\\n第二行\"}\n```");
        Require(Read<string>(weekly, "Title") == "组会" && Read<string>(weekly, "ListName") == "研究" &&
            Read<int>(weekly, "Priority") == 2 && Read<int>(weekly, "Reminder") == 20, "list, priority, custom reminder");
        Require(Read<string[]>(weekly, "Steps").SequenceEqual(new[] { "整理数据", "导出图表" }) &&
            Read<string[]>(weekly, "Tags").Single() == "论文" && Read<string>(weekly, "Notes") == "第一行\n第二行", "details");
        var rule = Read<TodoItem>(weekly, "Rule");
        rule.Due = DateTime.ParseExact(Read<string>(weekly, "Date") + " " + Read<string>(weekly, "Time"),
            "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
        var dates = TaskRecurrence.Preview(rule, 8);
        Require(dates.SequenceEqual(new[] { 4, 6, 18, 20 }.Select(d => new DateTime(2027, 1, d, 14, 0, 0))), "biweekly count");

        var leap = Parse("{\"title\":\"Review\",\"date\":\"2028-02-29\",\"time\":\"\",\"reminderMinutes\":0," +
            "\"repeat\":\"monthly\",\"ordinal\":-1,\"weekday\":2,\"until\":\"2028-02-29\"}");
        var monthly = Read<TodoItem>(leap, "Rule");
        Require(monthly.RepeatOrdinal == -1 && monthly.RepeatWeekday == 2 && monthly.RepeatUntil == "2028-02-29" &&
            Read<string>(leap, "Time") == "" && Read<int>(leap, "Reminder") == 0, "all day, due reminder, last Tuesday");
        var midnight = Parse("{\"title\":\"Start\",\"time\":\"00:00\",\"reminderMinutes\":-1}", now.Date);
        Require(Read<string>(midnight, "Time") == "00:00" && Read<string>(midnight, "Date") == null &&
            Read<int>(midnight, "Reminder") == -1 && Read<TodoItem>(midnight, "Rule") == null, "form date and midnight");
        var minimal = Parse("{\"title\":\"Idea\"}");
        Require(Read<string>(minimal, "Time") == null && Read<int?>(minimal, "Priority") == null &&
            Read<int?>(minimal, "Reminder") == null, "omitted fields must not replace defaults");

        foreach (string bad in new[] { "[]", "{}", "not JSON", "{\"title\":\" \"}", "{\"title\":\"bad\\u0001\"}",
            "{\"title\":\"x\",\"delete\":true}", "{\"title\":\"x\",\"time\":\"12:15\"}",
            "{\"title\":\"x\",\"reminderMinutes\":0}", "{\"title\":\"x\",\"repeat\":\"weekly\"}",
            "{\"title\":\"" + new string('x', 257) + "\"}", new string(' ', 64000) + "{\"title\":\"x\"}" })
            Reject(bad);
        foreach (string invalid in new[] {
            "\"time\":\"24:00\"", "\"time\":\"12:60\"", "\"priority\":3", "\"priority\":\"1\"",
            "\"reminderMinutes\":43201", "\"reminderMinutes\":-2", "\"steps\":[null]", "\"tags\":\"a\"",
            "\"repeat\":\"weekly\",\"weekdays\":[0,0]", "\"repeat\":\"weekly\",\"weekdays\":[7]",
            "\"repeat\":\"yearly\",\"monthDay\":32", "\"repeat\":\"monthly\",\"ordinal\":-1",
            "\"repeat\":\"monthly\",\"ordinal\":1,\"weekday\":5,\"monthDay\":4",
            "\"repeat\":\"daily\",\"until\":\"2028-02-28\"", "\"repeat\":\"daily\",\"interval\":0",
            "\"repeat\":\"daily\",\"count\":2,\"until\":\"2028-03-01\"", "\"repeat\":\"none\",\"count\":1"
        }) Reject("{\"title\":\"x\",\"date\":\"2028-02-29\"," + invalid + "}");
        Reject("{\"title\":\"x\",\"date\":\"2027-02-29\"}");
        Console.WriteLine("PASS  Spoken list aliases, voice prompt clock, draft mapping, reminders, recurrence previews and invalid replies");
    }
}
