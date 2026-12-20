using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.Globalization;
using System.Linq;
using System.Xml;
using System.Xml.Serialization;

namespace Dayfold
{
    public sealed class AppOptions
    {
        public const int DefaultAllDayHour = 9;
        public const int DefaultFontScale = 100;
        public const int DefaultUpcomingRows = 5;
        public const int MinWidgetWidth = 220, MaxWidgetWidth = 1600;
        public const int MinWidgetHeight = 160, MaxWidgetHeight = 1400;
        public const int MinSidebarWidth = 166, MaxSidebarWidth = 360;
        public const int MinAsideWidth = 228, MaxAsideWidth = 480;
        public static readonly ReadOnlyCollection<int> FontScaleChoices =
            Array.AsReadOnly(new[] { 85, DefaultFontScale, 115, 130, 150 });
        public static readonly ReadOnlyCollection<int> UpcomingRowChoices =
            Array.AsReadOnly(new[] { 3, DefaultUpcomingRows, 8, 10 });
        private static readonly string[] Appearances = { "lilac", "blue", "orange", "dusk", "mono", "arcade" };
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
        public string[] WidgetOrder { get; set; }
        // Zero leaves the corresponding axis under automatic layout; other values are DIPs.
        [XmlIgnore] public int WidgetWidthDip { get; set; }
        [XmlIgnore] public int WidgetHeightDip { get; set; }
        [XmlIgnore] public int SidebarWidthDip { get; set; }
        [XmlIgnore] public int AsideWidthDip { get; set; }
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
        [XmlElement("SidebarWidthDip")]
        public string SerializedSidebarWidth
        {
            get { return XmlConvert.ToString(SidebarWidthDip); }
            set { SidebarWidthDip = ReadDimension(value, MinSidebarWidth, MaxSidebarWidth); }
        }
        [XmlElement("AsideWidthDip")]
        public string SerializedAsideWidth
        {
            get { return XmlConvert.ToString(AsideWidthDip); }
            set { AsideWidthDip = ReadDimension(value, MinAsideWidth, MaxAsideWidth); }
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
        public string Appearance { get; set; }
        [XmlIgnore] public int UpcomingRows { get; set; }
        [XmlIgnore] public int WidgetFontScalePercent { get; set; }
        [XmlIgnore] public int EffectiveWidgetFontScalePercent
        {
            get { return FontScaleChoices.Contains(WidgetFontScalePercent) ? WidgetFontScalePercent : FontScalePercent; }
        }
        [XmlIgnore] public bool ShowTodayProgress { get; set; }
        [XmlIgnore] public bool ShowTaskAside { get; set; }
        [XmlIgnore] public bool SidebarCounts { get; set; }
        [XmlIgnore] public bool ShowTaskList { get; set; }
        [XmlIgnore] public bool ShowTaskTags { get; set; }
        [XmlIgnore] public bool HighlightWeekends { get; set; }
        [XmlIgnore] public bool ReduceMotion { get; set; }
        [XmlIgnore] public bool WidgetCalendar { get; set; }
        [XmlIgnore] public bool WidgetCategories { get; set; }
        [XmlIgnore] public bool WidgetPriority { get; set; }
        [XmlIgnore] public bool WidgetCompact { get; set; }

        // Parse optional display preferences separately so one damaged value can't block task recovery.
        [XmlElement("UpcomingRows")]
        public string SerializedUpcomingRows
        {
            get { return XmlConvert.ToString(UpcomingRows); }
            set { UpcomingRows = ReadChoice(value, UpcomingRowChoices, DefaultUpcomingRows); }
        }
        [XmlElement("WidgetFontScalePercent")]
        public string SerializedWidgetFontScalePercent
        {
            get { return XmlConvert.ToString(WidgetFontScalePercent); }
            set { WidgetFontScalePercent = ReadChoice(value, FontScaleChoices, 0); }
        }
        [XmlElement("ShowTodayProgress")]
        public string SerializedShowTodayProgress
        {
            get { return XmlConvert.ToString(ShowTodayProgress); }
            set { ShowTodayProgress = ReadFlag(value, ShowTodayProgress); }
        }
        [XmlElement("ShowTaskAside")]
        public string SerializedShowTaskAside
        {
            get { return XmlConvert.ToString(ShowTaskAside); }
            set { ShowTaskAside = ReadFlag(value, ShowTaskAside); }
        }
        [XmlElement("SidebarCounts")]
        public string SerializedSidebarCounts
        {
            get { return XmlConvert.ToString(SidebarCounts); }
            set { SidebarCounts = ReadFlag(value, SidebarCounts); }
        }
        [XmlElement("ShowTaskList")]
        public string SerializedShowTaskList
        {
            get { return XmlConvert.ToString(ShowTaskList); }
            set { ShowTaskList = ReadFlag(value, ShowTaskList); }
        }
        [XmlElement("ShowTaskTags")]
        public string SerializedShowTaskTags
        {
            get { return XmlConvert.ToString(ShowTaskTags); }
            set { ShowTaskTags = ReadFlag(value, ShowTaskTags); }
        }
        [XmlElement("HighlightWeekends")]
        public string SerializedHighlightWeekends
        {
            get { return XmlConvert.ToString(HighlightWeekends); }
            set { HighlightWeekends = ReadFlag(value, HighlightWeekends); }
        }
        [XmlElement("ReduceMotion")]
        public string SerializedReduceMotion
        {
            get { return XmlConvert.ToString(ReduceMotion); }
            set { ReduceMotion = ReadFlag(value, ReduceMotion); }
        }
        [XmlElement("WidgetCalendar")]
        public string SerializedWidgetCalendar
        {
            get { return XmlConvert.ToString(WidgetCalendar); }
            set { WidgetCalendar = ReadFlag(value, WidgetCalendar); }
        }
        [XmlElement("WidgetCategories")]
        public string SerializedWidgetCategories
        {
            get { return XmlConvert.ToString(WidgetCategories); }
            set { WidgetCategories = ReadFlag(value, WidgetCategories); }
        }
        [XmlElement("WidgetPriority")]
        public string SerializedWidgetPriority
        {
            get { return XmlConvert.ToString(WidgetPriority); }
            set { WidgetPriority = ReadFlag(value, WidgetPriority); }
        }
        [XmlElement("WidgetCompact")]
        public string SerializedWidgetCompact
        {
            get { return XmlConvert.ToString(WidgetCompact); }
            set { WidgetCompact = ReadFlag(value, WidgetCompact); }
        }

        public AppOptions()
        {
            StartView = "today"; TaskSort = "due";
            WorkspaceOrder = (string[])Views.Clone();
            FontScalePercent = DefaultFontScale;
            CalendarCompleted = CalendarListDeadlines = true;
            CalendarView = "month";
            WidgetRows = 4; WidgetScope = "all"; WidgetListDeadlines = true;
            WidgetOrder = new string[0];
            DefaultDue = "none"; DefaultReminder = -1; DefaultListId = "inbox";
            RemindersEnabled = true; AllDayReminderHour = DefaultAllDayHour;
            Language = "zh";
            ResetPersonalization();
        }

        public void ResetPersonalization()
        {
            Appearance = Appearances[0];
            UpcomingRows = DefaultUpcomingRows;
            ShowTodayProgress = ShowTaskAside = SidebarCounts = ShowTaskList = ShowTaskTags = true;
            HighlightWeekends = ReduceMotion = false;
            WidgetFontScalePercent = 0;
            WidgetCalendar = WidgetCategories = WidgetPriority = true;
            WidgetCompact = false;
        }

        public AppOptions Copy()
        {
            var copy = (AppOptions)MemberwiseClone();
            copy.WorkspaceOrder = (string[])(WorkspaceOrder ?? Views).Clone();
            copy.WidgetOrder = WidgetOrder == null ? new string[0] : (string[])WidgetOrder.Clone();
            return copy;
        }

        internal void Normalize(IEnumerable<string> listIds)
        {
            Language = UiLang.Normalize(Language);
            switch ((Appearance ?? "").Trim().ToLowerInvariant()) {
                case "rose": Appearance = "blue"; break;
                case "apricot": Appearance = "orange"; break;
                case "mint": Appearance = "dusk"; break;
                default: Appearance = Choice(Appearance, Appearances); break;
            }
            if (!UpcomingRowChoices.Contains(UpcomingRows)) UpcomingRows = DefaultUpcomingRows;
            if (!FontScaleChoices.Contains(WidgetFontScalePercent)) WidgetFontScalePercent = 0;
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
            if (SidebarWidthDip < MinSidebarWidth || SidebarWidthDip > MaxSidebarWidth) SidebarWidthDip = 0;
            if (AsideWidthDip < MinAsideWidth || AsideWidthDip > MaxAsideWidth) AsideWidthDip = 0;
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

        private static int ReadChoice(string value, ReadOnlyCollection<int> choices, int fallback)
        {
            int result;
            return int.TryParse(value, NumberStyles.Integer, CultureInfo.InvariantCulture, out result) &&
                choices.Contains(result) ? result : fallback;
        }

        private static bool ReadFlag(string value, bool fallback)
        {
            switch ((value ?? "").Trim())
            {
                case "1": case "true": return true;
                case "0": case "false": return false;
                default: return fallback;
            }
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
