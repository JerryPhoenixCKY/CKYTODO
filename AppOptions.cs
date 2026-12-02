using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Linq;

namespace Dayfold
{
    public sealed class AppOptions
    {
        public const int DefaultAllDayHour = 9;
        public const int DefaultFontScale = 100;
        public static readonly ReadOnlyCollection<int> FontScaleChoices =
            Array.AsReadOnly(new[] { 85, DefaultFontScale, 115, 130, 150 });
        public static readonly ReadOnlyCollection<int> ReminderChoices =
            Array.AsReadOnly(new[] { -1, 0, 5, 10, 15, 30, 60, 1440 });
        private static readonly string[] Views = { "today", "upcoming", "important", "all", "completed", "calendar" };
        private static readonly string[] SortOrders = { "due", "priority", "created" };
        private static readonly string[] WidgetScopes = { "all", "today", "week" };
        private static readonly string[] DueChoices = { "none", "today", "tomorrow", "week" };

        public string StartView { get; set; }
        public string TaskSort { get; set; }
        public bool SundayFirst { get; set; }
        public bool CalendarCompleted { get; set; }
        public bool CalendarListDeadlines { get; set; }
        public bool CompactRows { get; set; }
        public int FontScalePercent { get; set; }
        public int WidgetRows { get; set; }
        public string WidgetScope { get; set; }
        public bool WidgetImportantOnly { get; set; }
        public bool WidgetListDeadlines { get; set; }
        public int DefaultPriority { get; set; }
        public string DefaultDue { get; set; }
        public int DefaultReminder { get; set; }
        public string DefaultListId { get; set; }
        public bool RemindersEnabled { get; set; }
        public int AllDayReminderHour { get; set; }

        public AppOptions()
        {
            StartView = "today"; TaskSort = "due";
            FontScalePercent = DefaultFontScale;
            CalendarCompleted = CalendarListDeadlines = true;
            WidgetRows = 4; WidgetScope = "all"; WidgetListDeadlines = true;
            DefaultDue = "none"; DefaultReminder = -1; DefaultListId = "inbox";
            RemindersEnabled = true; AllDayReminderHour = DefaultAllDayHour;
        }

        public AppOptions Copy() { return (AppOptions)MemberwiseClone(); }

        internal void Normalize(IEnumerable<string> listIds)
        {
            StartView = Choice(StartView, Views);
            TaskSort = Choice(TaskSort, SortOrders);
            WidgetScope = Choice(WidgetScope, WidgetScopes);
            DefaultDue = Choice(DefaultDue, DueChoices);
            if (!FontScaleChoices.Contains(FontScalePercent)) FontScalePercent = DefaultFontScale;
            WidgetRows = Math.Max(1, Math.Min(10, WidgetRows));
            DefaultPriority = Math.Max(0, Math.Min(2, DefaultPriority));
            AllDayReminderHour = Math.Max(0, Math.Min(23, AllDayReminderHour));
            if (!ReminderChoices.Contains(DefaultReminder)) DefaultReminder = -1;
            if (!listIds.Contains(DefaultListId)) DefaultListId = "inbox";
        }

        private static string Choice(string value, string[] choices)
        {
            string key = (value ?? "").Trim().ToLowerInvariant();
            return Array.IndexOf(choices, key) >= 0 ? key : choices[0];
        }

        internal DateTime? DueFrom(DateTime today)
        {
            int days;
            switch (DefaultDue)
            {
                case "today": return today.Date;
                case "tomorrow": days = 1; break;
                case "week": days = 7; break;
                default: return null;
            }
            return today.Date.AddDays(Math.Min(days, (DateTime.MaxValue.Date - today.Date).Days));
        }
    }
}
