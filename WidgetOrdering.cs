using System;
using System.Collections.Generic;
using System.Linq;

namespace Dayfold
{
    public static class WidgetOrdering
    {
        // Select the earliest matching deadlines first. Only reorder the slots
        // with saved keys, so newly visible items keep their automatic positions.
        public static string[] Apply(string[] visible, string[] saved)
        {
            if (visible == null) return new string[0];
            var result = (string[])visible.Clone();
            if (saved == null || saved.Length == 0 || visible.Length < 2) return result;
            var automatic = new HashSet<string>(visible);
            if (automatic.Count != visible.Length) return result;
            var ordered = saved.Where(automatic.Remove).ToArray();
            int next = 0;
            for (int i = 0; i < result.Length; i++)
                if (!automatic.Contains(result[i])) result[i] = ordered[next++];
            return result;
        }

        // Hidden or filtered rows may return later. Task and list IDs occupy
        // separate namespaces, even when the IDs themselves are identical.
        static HashSet<string> ActiveKeys(AppState state)
        {
            var keys = new HashSet<string>();
            foreach (var task in state.Tasks)
                if (!task.Done) keys.Add("task:" + task.Id);
            foreach (var list in state.Lists)
                if (list.Due.HasValue) keys.Add("list:" + list.Id);
            return keys;
        }

        internal static void Normalize(AppState state)
        {
            string[] saved = state.Options.WidgetOrder;
            if (saved == null) state.Options.WidgetOrder = new string[0];
            else if (saved.Length > 0) {
                var active = ActiveKeys(state);
                state.Options.WidgetOrder = saved.Where(active.Remove).ToArray();
            }
        }

        public static bool Move(AppState state, string[] visible, string source, string target, bool after)
        {
            if (state == null || visible == null || source == target) return false;
            int from = Array.IndexOf(visible, source), anchor = Array.IndexOf(visible, target);
            if (from < 0 || anchor < 0) return false;
            int to = anchor + (after ? 1 : 0) - (from < anchor ? 1 : 0);
            if (from == to) return false;

            var shown = new HashSet<string>(visible);
            var active = ActiveKeys(state);
            if (shown.Count != visible.Length || !shown.IsSubsetOf(active)) return false;
            var saved = state.Options.WidgetOrder ?? new string[0];
            if (!visible.SequenceEqual(Apply(visible, saved))) return false;

            var moved = visible.ToList();
            moved.RemoveAt(from);
            moved.Insert(to, source);
            // Fill only the shown positions in the prior order, keeping the
            // relative order and slots of entries hidden by the current filter.
            int next = 0;
            var merged = new List<string>();
            foreach (string key in saved)
                if (active.Remove(key)) merged.Add(shown.Contains(key) ? moved[next++] : key);
            merged.AddRange(moved.Skip(next));
            state.Options.WidgetOrder = merged.ToArray();
            return true;
        }
    }
}
