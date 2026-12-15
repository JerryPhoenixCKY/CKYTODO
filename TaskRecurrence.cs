using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;

namespace Dayfold
{
    public static class TaskRecurrence
    {
        const int LastDay = 3652058; // 9999-12-31, measured from Monday 0001-01-01.

        internal static void Normalize(TodoItem task)
        {
            if (task.Repeat != "daily" && task.Repeat != "weekly" && task.Repeat != "monthly" && task.Repeat != "yearly")
                task.Repeat = "none";
            task.RepeatInterval = Clamp(task.RepeatInterval, 1, 999);
            task.RepeatWeekdays = Clamp(task.RepeatWeekdays, 0, 127);
            task.RepeatMonthDay = Clamp(task.RepeatMonthDay, 0, 31);
            task.RepeatOrdinal = Clamp(task.RepeatOrdinal, -1, 4);
            task.RepeatWeekday = Clamp(task.RepeatWeekday, 0, 6);
            task.RepeatDay = Clamp(task.RepeatDay, 0, 31);
            task.RepeatCount = Clamp(task.RepeatCount, 0, 9999);
            task.RepeatIndex = Clamp(task.RepeatIndex, 1, LastDay + 1);
            if (String.IsNullOrEmpty(task.RepeatUntil)) task.RepeatUntil = null;
            else
            {
                DateTime end;
                if (!ParseEnd(task.RepeatUntil, out end)) throw new InvalidDataException(UiLang.Pick("任务的重复结束日期无效。", "Invalid end date for the recurring task."));
            }
        }

        static bool ParseEnd(string text, out DateTime end)
        {
            return DateTime.TryParseExact(text, "yyyy-MM-dd", CultureInfo.InvariantCulture, DateTimeStyles.None, out end);
        }

        static int Clamp(int n, int min, int max) { return Math.Max(min, Math.Min(n, max)); }
        static int DayNumber(DateTime date) { return (int)(date.Ticks / TimeSpan.TicksPerDay); }
        static int WeekMask(TodoItem task, DateTime due)
        {
            return task.RepeatWeekdays == 0 ? 1 << (int)due.DayOfWeek : task.RepeatWeekdays;
        }

        // Rebuild the series only when its calendar dates change. Editing a label or
        // the time of day can race a widget completion without losing series progress.
        public static void Reconcile(TodoItem draft, TodoItem original, TodoItem current)
        {
            bool same = (draft.Due.HasValue ? draft.Due.Value.Date : (DateTime?)null) ==
                (original.Due.HasValue ? original.Due.Value.Date : (DateTime?)null) &&
                draft.Repeat == original.Repeat && draft.RepeatInterval == original.RepeatInterval;
            if (same && draft.Due.HasValue)
            {
                var due = draft.Due.Value;
                if (draft.Repeat == "weekly") same = WeekMask(draft, due) == WeekMask(original, due);
                if (draft.Repeat == "monthly" || draft.Repeat == "yearly")
                {
                    int anchorDay = original.RepeatDay > 0 ? original.RepeatDay : due.Day;
                    same = draft.RepeatOrdinal == original.RepeatOrdinal && (draft.RepeatOrdinal == 0
                        ? (draft.RepeatMonthDay > 0 ? draft.RepeatMonthDay : anchorDay) ==
                          (original.RepeatMonthDay > 0 ? original.RepeatMonthDay : anchorDay)
                        : draft.RepeatWeekday == original.RepeatWeekday);
                }
            }
            draft.RepeatIndex = same ? current.RepeatIndex : 1;
            draft.RepeatDay = same ? current.RepeatDay : 0;
        }

        public static List<DateTime> Preview(TodoItem task, int count)
        {
            var dates = new List<DateTime>();
            if (!task.Due.HasValue || count <= 0) return dates;
            dates.Add(task.Due.Value);
            var cursor = task.ShallowCopy();
            if (cursor.RepeatDay == 0) cursor.RepeatDay = task.Due.Value.Day;
            while (dates.Count < count)
            {
                DateTime next;
                int index;
                if (!TryNext(cursor, cursor.Due.Value, out next, out index)) break;
                dates.Add(next);
                cursor.Due = next;
                cursor.RepeatIndex = index;
            }
            return dates;
        }

        // Seek directly to the first slot after both the current occurrence and the
        // completion time. The index counts skipped slots for finite-length series.
        internal static bool TryNext(TodoItem task, DateTime after, out DateTime next, out int index)
        {
            next = default(DateTime);
            index = Math.Max(1, task.RepeatIndex);
            if (!task.Due.HasValue || task.Repeat == "none") return false;
            var due = task.Due.Value;
            var cutoff = after > due ? after : due;
            int start = DayNumber(due);
            int first = DayNumber(cutoff) + (due.TimeOfDay <= cutoff.TimeOfDay ? 1 : 0);
            if (first > LastDay) return false;
            int interval = Clamp(task.RepeatInterval, 1, 999);
            int day, steps;
            if (task.Repeat == "daily")
            {
                steps = (first - start + interval - 1) / interval;
                day = start + steps * interval;
            }
            else if (task.Repeat == "weekly")
            {
                int monday = start - start % 7;
                int span = interval * 7;
                int block = (first - monday) / span;
                int mask = WeekMask(task, due), throughDue = 0;
                var active = new List<int>(7);
                for (int w = 0; w < 7; w++)
                {
                    if ((mask & (1 << ((w + 1) % 7))) == 0) continue;
                    active.Add(w);
                    if (w <= start % 7) throughDue++;
                }
                if (active.Count == 0) return false;
                int slot = (first - monday) % span;
                int pos = active.FindIndex(w => w >= slot);
                if (pos < 0) { block++; pos = 0; }
                day = monday + block * span + active[pos];
                steps = block * active.Count + pos + 1 - throughDue;
            }
            else if (task.Repeat == "monthly" || task.Repeat == "yearly")
            {
                int months = interval * (task.Repeat == "yearly" ? 12 : 1);
                int baseMonth = (due.Year - 1) * 12 + due.Month - 1;
                var firstDate = new DateTime((long)first * TimeSpan.TicksPerDay);
                int block = ((firstDate.Year - 1) * 12 + firstDate.Month - 1 - baseMonth) / months;
                int initial = MonthDay(task, due, baseMonth) > start ? 0 : 1;
                block = Math.Max(initial, block);
                day = MonthDay(task, due, baseMonth + block * months);
                if (day < first) day = MonthDay(task, due, baseMonth + ++block * months);
                steps = block - initial + 1;
            }
            else return false;
            index += steps;
            if (day > LastDay || (task.RepeatCount > 0 && index > task.RepeatCount)) return false;
            DateTime until;
            if (!String.IsNullOrEmpty(task.RepeatUntil) && (!ParseEnd(task.RepeatUntil, out until) || day > DayNumber(until))) return false;
            next = new DateTime((long)day * TimeSpan.TicksPerDay + due.TimeOfDay.Ticks, due.Kind);
            return true;
        }

        static int MonthDay(TodoItem task, DateTime due, int monthIndex)
        {
            int year = monthIndex / 12 + 1, month = monthIndex % 12 + 1;
            if (year > 9999) return LastDay + 1;
            int first = DayNumber(new DateTime(year, month, 1));
            int length = DateTime.DaysInMonth(year, month);
            if (task.RepeatOrdinal != 0)
            {
                int weekday = (task.RepeatWeekday + 6) % 7; // Monday-based day number.
                if (task.RepeatOrdinal < 0)
                    return first + length - 1 - ((first + length - 1) % 7 - weekday + 7) % 7;
                return first + (weekday - first % 7 + 7) % 7 + (task.RepeatOrdinal - 1) * 7;
            }
            int targetDay = task.RepeatMonthDay > 0 ? task.RepeatMonthDay :
                task.RepeatDay > 0 ? task.RepeatDay : due.Day;
            return first + Math.Min(targetDay, length) - 1;
        }
    }
}
