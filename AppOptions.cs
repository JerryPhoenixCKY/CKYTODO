using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Xml.Serialization;

namespace Dayfold
{
    public sealed class AppOptions
    {
        public const int DefaultAllDayHour = 9;
        public const int DefaultFontScale = 100;
        public const int MinWidgetWidth = 220, MaxWidgetWidth = 1600;
        public const int MinWidgetHeight = 160, MaxWidgetHeight = 1400;
        public static readonly ReadOnlyCollection<int> FontScaleChoices =
            Array.AsReadOnly(new[] { 85, DefaultFontScale, 115, 130, 150 });
        public static readonly ReadOnlyCollection<int> ReminderChoices =
            Array.AsReadOnly(new[] { -1, 0, 5, 10, 15, 30, 60, 1440 });
        private static readonly string[] Views = { "today", "upcoming", "important", "all", "completed", "calendar" };
        private static readonly string[] SortOrders = { "due", "priority", "created" };
        private static readonly string[] WidgetScopes = { "all", "today", "week" };
        private static readonly string[] DueChoices = { "none", "today", "tomorrow", "week" };

        public string StartView { get; set; }
        public string[] WorkspaceOrder { get; set; }
        public string TaskSort { get; set; }
        public bool SundayFirst { get; set; }
        public bool CalendarCompleted { get; set; }
        public string CalendarView { get; set; }
        public bool CalendarListDeadlines { get; set; }
        public bool CompactRows { get; set; }
        public int FontScalePercent { get; set; }
        public int WidgetRows { get; set; }
        // Zero leaves the corresponding axis under automatic layout; other values are DIPs.
        [XmlIgnore] public int WidgetWidthDip { get; set; }
        [XmlIgnore] public int WidgetHeightDip { get; set; }
        // A bad optional dimension in an imported XML file must not discard the user's tasks.
        [XmlElement("WidgetWidthDip")]
        public string SerializedWidgetWidth
        {
            get { return WidgetWidthDip.ToString(CultureInfo.InvariantCulture); }
            set { WidgetWidthDip = ReadDimension(value, MinWidgetWidth, MaxWidgetWidth); }
        }
        [XmlElement("WidgetHeightDip")]
        public string SerializedWidgetHeight
        {
            get { return WidgetHeightDip.ToString(CultureInfo.InvariantCulture); }
            set { WidgetHeightDip = ReadDimension(value, MinWidgetHeight, MaxWidgetHeight); }
        }
        public string WidgetScope { get; set; }
        public bool WidgetImportantOnly { get; set; }
        public bool WidgetListDeadlines { get; set; }
        public int DefaultPriority { get; set; }
        public string DefaultDue { get; set; }
        public int DefaultReminder { get; set; }
        public string DefaultListId { get; set; }
        public bool RemindersEnabled { get; set; }
        public int AllDayReminderHour { get; set; }
        public string Language { get; set; }

        public AppOptions()
        {
            StartView = "today"; TaskSort = "due";
            WorkspaceOrder = (string[])Views.Clone();
            FontScalePercent = DefaultFontScale;
            CalendarCompleted = CalendarListDeadlines = true;
            CalendarView = "month";
            WidgetRows = 4; WidgetScope = "all"; WidgetListDeadlines = true;
            DefaultDue = "none"; DefaultReminder = -1; DefaultListId = "inbox";
            RemindersEnabled = true; AllDayReminderHour = DefaultAllDayHour;
            Language = "zh";
        }

        public AppOptions Copy()
        {
            var copy = (AppOptions)MemberwiseClone();
            copy.WorkspaceOrder = (string[])(WorkspaceOrder ?? Views).Clone();
            return copy;
        }

        internal void Normalize(IEnumerable<string> listIds)
        {
            Language = Language == "en" ? "en" : "zh";
            StartView = Choice(StartView, Views);
            WorkspaceOrder = (WorkspaceOrder ?? Views)
                .Select(id => (id ?? "").Trim().ToLowerInvariant())
                .Where(id => Array.IndexOf(Views, id) >= 0)
                .Concat(Views).Distinct(StringComparer.Ordinal).ToArray();
            TaskSort = Choice(TaskSort, SortOrders);
            CalendarView = Choice(CalendarView, new[] { "month", "week", "day" });
            WidgetScope = Choice(WidgetScope, WidgetScopes);
            DefaultDue = Choice(DefaultDue, DueChoices);
            if (!FontScaleChoices.Contains(FontScalePercent)) FontScalePercent = DefaultFontScale;
            WidgetRows = Math.Max(1, Math.Min(10, WidgetRows));
            if (WidgetWidthDip < MinWidgetWidth || WidgetWidthDip > MaxWidgetWidth) WidgetWidthDip = 0;
            if (WidgetHeightDip < MinWidgetHeight || WidgetHeightDip > MaxWidgetHeight) WidgetHeightDip = 0;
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

        private static int ReadDimension(string value, int minimum, int maximum)
        {
            int result;
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result) &&
                result >= minimum && result <= maximum ? result : 0;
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
