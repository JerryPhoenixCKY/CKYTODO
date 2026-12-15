using System;
using System.Collections.Generic;
using System.Linq;

namespace Dayfold
{
    public sealed partial class MainWindow
    {
        sealed class Section
        {
            public string Title;
            public List<Entry> Rows;
        }

        sealed class TaskPage
        {
            public int Count;
            public readonly List<Section> Sections = new List<Section>();

            public void Add(string title, IEnumerable<Entry> rows)
            {
                var list = rows as List<Entry> ?? rows.ToList();
                if (list.Count == 0) return;
                Count += list.Count;
                Sections.Add(new Section { Title = title, Rows = list });
            }
        }

        // Planner publishes a new AppState after each commit. All cached entries belong to
        // that snapshot and are discarded together when it changes or a deadline passes.
        AppState indexedState;
        DateTime indexedAt;
        bool indexedCompleted, indexedLists;
        List<Entry> entries, upcomingPreview;
        Dictionary<DateTime, List<Entry>> dated;
        Dictionary<DateTime, int> monthCounts;
        Dictionary<string, TodoList> listsById;
        ILookup<string, Entry> tasksByList;
        readonly Dictionary<string, int> workspaceCounts = new Dictionary<string, int>();
        readonly Dictionary<string, TaskPage> taskPages = new Dictionary<string, TaskPage>();
        string indexedSort, lastQuery;
        TaskPage lastResults;
        List<Entry> searchOrder;
        int todayTotal, todayDone;

        bool UpdateIndex(DateTime now)
        {
            var state = app.State;
            var options = state.Options;
            if (indexedState == state && indexedAt.Date == now.Date && indexedAt <= now &&
                (!nextDeadline.HasValue || nextDeadline.Value > now) &&
                indexedCompleted == options.CalendarCompleted && indexedLists == options.CalendarListDeadlines) return false;
            indexedState = state; indexedAt = now;
            indexedCompleted = options.CalendarCompleted; indexedLists = options.CalendarListDeadlines;
            listsById = state.Lists.ToDictionary(l => l.Id);
            entries = new List<Entry>(state.Tasks.Count + state.Lists.Count);
            todayTotal = todayDone = 0; nextDeadline = null;
            foreach (var task in state.Tasks) {
                TodoList list;
                listsById.TryGetValue(task.ListId ?? "", out list);
                entries.Add(new Entry { Task = task, List = list });
                if (task.Due.HasValue && task.Due.Value.Date == now.Date) {
                    todayTotal++;
                    if (task.Done) todayDone++;
                }
            }
            tasksByList = entries.ToLookup(e => e.Task.ListId ?? "");
            entries.AddRange(state.Lists.Where(list => list.Due.HasValue).Select(list => new Entry { List = list }));
            foreach (var entry in entries) {
                if (entry.Done || !entry.Due.HasValue) continue;
                var due = entry.Due.Value;
                entry.Overdue = entry.Timed ? due <= now : due.Date < now.Date;
                if (entry.Timed && due > now && (!nextDeadline.HasValue || due < nextDeadline.Value)) nextDeadline = due;
            }
            dated = entries.Where(e => e.Due.HasValue && (indexedCompleted || !e.Done) && (indexedLists || e.Task != null))
                .GroupBy(e => e.Due.Value.Date).ToDictionary(g => g.Key,
                    g => g.OrderBy(e => e.Done).ThenBy(e => e.Due).ThenBy(e => e.Task == null ? 0 : 1).ThenBy(e => e.Title).ToList());
            monthCounts = dated.GroupBy(d => FirstOfMonth(d.Key)).ToDictionary(g => g.Key, g => g.Sum(d => d.Value.Count));
            upcomingPreview = entries.Where(e => !e.Done && e.Due.HasValue && !e.Overdue).OrderBy(e => e.Due).ThenBy(e => e.Title).Take(5).ToList();
            workspaceCounts.Clear();
            foreach (string key in options.WorkspaceOrder)
                if (key != "calendar") workspaceCounts[key] = ViewEntries(key, null).Count(e => e.Task != null);
            taskPages.Clear(); lastQuery = null; lastResults = null; searchOrder = null;
            return true;
        }

        bool HasActiveDeadline(DateTime day)
        {
            // The filtered day index puts active entries before completed entries.
            List<Entry> rows;
            return dated.TryGetValue(day, out rows) && rows.Count > 0 && !rows[0].Done;
        }

        IEnumerable<Entry> ViewEntries(string target, string id)
        {
            var today = indexedAt.Date;
            switch (target) {
                case "today": return entries.Where(e => e.Due.HasValue && (e.Due.Value.Date == today || (!e.Done && e.Task != null && e.Due.Value.Date < today)));
                case "upcoming":
                    var last = today.AddDays(Math.Min(6, (DateTime.MaxValue.Date - today).Days));
                    return entries.Where(e => !e.Done && e.Due.HasValue && e.Due.Value.Date >= today && e.Due.Value.Date <= last);
                case "important": return entries.Where(e => e.Task != null && !e.Done && e.Task.Priority > 0);
                case "completed": return entries.Where(e => e.Done);
                case "list": return tasksByList[id];
                default: return entries.Where(e => e.Task != null);
            }
        }

        TaskPage GetTaskPage(string query)
        {
            if (indexedSort != sort) { indexedSort = sort; taskPages.Clear(); lastQuery = null; lastResults = null; searchOrder = null; }
            string key = view == "list" ? "list:" + listId : view;
            TaskPage result;
            if (query.Length == 0 && taskPages.TryGetValue(key, out result)) return result;
            if (query.Length > 0 && query == lastQuery) return lastResults;
            List<Entry> sorted;
            if (query.Length == 0) sorted = SortRows(ViewEntries(view, listId));
            else {
                if (searchOrder == null) {
                    var listRows = app.State.Lists.Select(l => new Entry { List = l, Overdue = l.Due.HasValue &&
                        (l.Timed ? l.Due.Value <= indexedAt : l.Due.Value.Date < indexedAt.Date) });
                    searchOrder = SortRows(entries.Where(e => e.Task != null).Concat(listRows));
                }
                var matchingIds = new HashSet<string>(app.State.Lists.Where(l => Has(UiLang.ListName(l), query) || Has(l.Title, query)).Select(l => l.Id));
                sorted = searchOrder.Where(e => e.Task == null ? matchingIds.Contains(e.List.Id) :
                    matchingIds.Contains(e.Task.ListId) || Has(e.Title, query) || Has(e.Task.Notes, query) || Has(e.Task.Tags, query)).ToList();
            }
            result = new TaskPage();
            if (query.Length > 0) {
                result.Add(UiLang.Pick("清单", "Lists"), sorted.Where(e => e.Task == null));
                result.Add(UiLang.Pick("待办任务", "Open tasks"), sorted.Where(e => e.Task != null && !e.Done));
                result.Add(UiLang.Pick("已完成", "Completed"), sorted.Where(e => e.Done));
                lastQuery = query; lastResults = result;
            } else {
                if (view == "today") {
                    result.Add(UiLang.Pick("已逾期", "Overdue"), sorted.Where(e => e.Overdue));
                    result.Add(UiLang.Pick("今天截止", "Due today"), sorted.Where(e => !e.Done && !e.Overdue));
                    result.Add(UiLang.Pick("已完成", "Completed"), sorted.Where(e => e.Done));
                } else if (view == "list" || view == "all") {
                    result.Add(UiLang.Pick("待完成", "Open"), sorted.Where(e => !e.Done));
                    result.Add(UiLang.Pick("已完成", "Completed"), sorted.Where(e => e.Done));
                } else result.Add(null, sorted);
                taskPages[key] = result;
            }
            return result;
        }

        List<Entry> SortRows(IEnumerable<Entry> rows)
        {
            if (sort == "priority") return rows.OrderByDescending(e => e.Task == null ? 0 : e.Task.Priority).ThenBy(e => e.Due ?? DateTime.MaxValue).ToList();
            if (sort == "created") return rows.OrderByDescending(e => e.Task == null ? DateTime.MinValue : e.Task.Created).ToList();
            return rows.OrderBy(e => e.Due ?? DateTime.MaxValue).ThenByDescending(e => e.Task == null ? 0 : e.Task.Priority).ToList();
        }
    }
}
