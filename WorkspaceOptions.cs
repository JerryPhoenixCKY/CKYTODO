using System;

namespace Dayfold
{
    internal static class WorkspaceOptions
    {
        internal static DayOfWeek FirstWeekday(AppOptions options)
        {
            return options.SundayFirst ? DayOfWeek.Sunday : DayOfWeek.Monday;
        }

        // Offsets relative to the first of the month also represent the blank cells
        // before 0001-01-01 or after 9999-12-31 without constructing an invalid date.
        internal static bool TryCalendarDay(DateTime month, int offset, out DateTime day)
        {
            long ticks = month.Ticks + offset * TimeSpan.TicksPerDay;
            if (ticks < 0 || ticks > DateTime.MaxValue.Ticks) { day = default(DateTime); return false; }
            day = new DateTime(ticks, month.Kind);
            return true;
        }
    }
}
