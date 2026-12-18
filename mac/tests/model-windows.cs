using System;
using System.IO;
using System.Linq;
using Dayfold;

// Build against the real Windows executable, not a second implementation of
// its serializer. All records are synthetic, including the widget coordinates.
class ModelWindowsFixture
{
    static AppState Sample()
    {
        var state = AppState.Fresh();
        state.WidgetVisible = false;
        state.WidgetX = -432.5;
        state.WidgetY = 75.25;
        var options = state.Options;
        options.StartView = "calendar";
        options.CalendarView = "week";
        state.ScheduleSources.Add(new ScheduleSource {
            Id = "course-feed", Name = "课程 <A> & B", Url = "https://example.invalid/calendar.ics",
            Content = "BEGIN:VCALENDAR\nVERSION:2.0\nBEGIN:VEVENT\nUID:math@example.invalid\nDTSTART:20280131T090000\nSUMMARY:数学 & 应用\nEND:VEVENT\nEND:VCALENDAR",
            UpdatedUtc = "2028-01-01T00:00:00Z"
        });
        options.WorkspaceOrder = new[] { "calendar", "important", "today", "upcoming", "completed", "all" };
        options.TaskSort = "priority";
        options.SundayFirst = options.CompactRows = true;
        options.FontScalePercent = 150;
        options.CalendarCompleted = options.CalendarListDeadlines = false;
        options.WidgetRows = 8;
        options.WidgetOrder = new[] { "task:undated", "list:study", "task:reading" };
        options.WidgetWidthDip = 360;
        options.WidgetHeightDip = 420;
        options.SidebarWidthDip = 236;
        options.AsideWidthDip = 312;
        options.WidgetScope = "week";
        options.WidgetImportantOnly = true;
        options.WidgetListDeadlines = false;
        options.DefaultListId = "study";
        options.DefaultPriority = 2;
        options.DefaultDue = "tomorrow";
        options.DefaultReminder = 15;
        options.RemindersEnabled = false;
        options.AllDayReminderHour = 11;
        options.Language = "en";
        options.Appearance = "mint";
        options.UpcomingRows = 8;
        options.WidgetFontScalePercent = 115;
        options.ShowTodayProgress = options.ShowTaskAside = options.SidebarCounts = false;
        options.ShowTaskList = options.ShowTaskTags = false;
        options.HighlightWeekends = options.ReduceMotion = options.WidgetCompact = true;
        options.WidgetCalendar = options.WidgetCategories = options.WidgetPriority = false;
        var date = new DateTime(2028, 1, 31);
        state.Lists.First(x => x.Id == "study").Due = date.AddHours(18);
        state.Lists.Reverse();
        var task = new TodoItem {
            Id = "reading", Title = "年末 <阅读> 与笔记 📚", ListId = "study", Notes = " 第一行 & 提示\n第二行 ",
            Tags = "学习 #周记", Due = date, HasDueTime = true, Priority = 2,
            Created = date.AddDays(-5).AddTicks(1234567), ReminderMinutes = 15,
            ReminderSent = true, Repeat = "monthly", RepeatDay = 31
        };
        task.Steps.Add(new TodoStep { Title = "阅读第一章", Done = true });
        task.Steps.Add(new TodoStep { Title = "写下疑问" });
        state.Tasks.Add(task);
        state.Tasks.Add(new TodoItem {
            Id = "allday", Title = "时间待定", ListId = "work", Due = date, Created = date,
            Completed = date.AddHours(18), Done = true, PreviousOccurrence = "older"
        });
        state.Tasks.Add(new TodoItem { Id = "undated", Title = "无截止日期", Created = date });
        state.Tasks.Add(new TodoItem {
            Id = "custom-series", Title = "隔周研讨", ListId = "study", Due = date.AddHours(14).AddMinutes(30),
            HasDueTime = true, Created = date, Repeat = "weekly", RepeatInterval = 2,
            RepeatWeekdays = (1 << (int)DayOfWeek.Monday) | (1 << (int)DayOfWeek.Thursday),
            RepeatCount = 12, RepeatIndex = 3
        });
        state.Tasks.Add(new TodoItem {
            Id = "month-end-review", Title = "季度回顾", Created = date, Due = date,
            Repeat = "monthly", RepeatInterval = 3, RepeatOrdinal = -1, RepeatWeekday = (int)DayOfWeek.Friday,
            RepeatUntil = "2029-01-31"
        });
        var archived = new TodoItem {
            Id = "archived", ListId = "study", Title = "旧笔记 & 归档", Notes = "先前的记录", Tags = "#archive",
            Repeat = "weekly", RepeatInterval = 2, Priority = 2, Done = true, Due = date, Created = date,
            Completed = date.AddHours(12), DeletedAtUtcMs = 1832970600123L, PreviousOccurrence = "older-archive"
        };
        archived.Steps.Add(new TodoStep { Title = "归档", Done = true });
        state.Trash.Add(archived);
        return state;
    }

    static int Main(string[] args)
    {
        if (args.Length == 2 && args[0] == "create") {
            Store.Write(args[1], Sample(), false);
            return 0;
        }
        if (args.Length != 3 || args[0] != "check")
            throw new ArgumentException("create OUTPUT.xml or check WINDOWS.xml MAC.xml");
        string folder = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),
            "CKYTODO-XML-" + Guid.NewGuid().ToString("N"))).FullName;
        try {
            var expected = Path.Combine(folder, "expected.xml");
            var actual = Path.Combine(folder, "actual.xml");
            Store.Write(expected, Store.Read(args[1]), false);
            Store.Write(actual, Store.Read(args[2]), false);
            if (!File.ReadAllBytes(expected).SequenceEqual(File.ReadAllBytes(actual)))
                throw new Exception("Windows canonical serialization differs after a round trip.");
            Console.WriteLine("PASS  Windows Store.Read and Store.Write preserve every fixture field after a Mac round trip.");
        } finally {
            foreach (var path in Directory.GetFiles(folder)) File.Delete(path);
            Directory.Delete(folder);
        }
        return 0;
    }
}
