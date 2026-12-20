using System;
using System.IO;
using System.Linq;
using System.Xml;

namespace Dayfold.Tests
{
    internal static class ModelChecks
    {
        private static readonly DateTime March1 = new DateTime(2028, 3, 1);

        private static int Main()
        {
            string directory = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(),
                "Dayfold-ModelChecks-" + Guid.NewGuid().ToString("N"))).FullName;
            try
            {
                PersistenceAndLists(directory);
                MidnightPersistence(directory);
                Console.WriteLine("PASS  Independent deadlines, task fields, steps, inbox migration");
                Recurrences();
                CustomRecurrences();
                Console.WriteLine("PASS  Custom recurrence previews, late completion, counts, end dates, month ends and idempotency");
                Reminders();
                Console.WriteLine("PASS  Timed and all-day reminders, boundary and suppression");
                Backups(directory);
                Console.WriteLine("PASS  Backup rotation, recovery, preserved unreadable data");
                InStore(directory, "first", FirstSaveAndMissingPrimary);
                InStore(directory, "blocked", BlockedFiles);
                InStore(directory, "reader", BriefReader);
                InStore(directory, "conflict", ConflictingDirectory);
                InStore(directory, "manual", ManualRecovery);
                InStore(directory, "restore-generations", RestoreGenerations);
                InStore(directory, "restore-identical", IdenticalGenerations);
                Console.WriteLine("PASS  Pre-restore generations, identical backup deduplication and live-file export protection");
                InStore(directory, "formats", DocumentLimits);
                Console.WriteLine("PASS  First-save backup, file locks, manual recovery, version and XML limits");
                InStore(directory, "options", PreferencesRoundTrip);
                InStore(directory, "personalization", Personalization);
                Console.WriteLine("PASS  Personalization defaults, backup migration and individual preference recovery");
                InStore(directory, "schedules", ScheduleBackups);
                TaskDefaultsAndReminders();
                Console.WriteLine("PASS  Legacy preferences, deep copies, settings backups, task defaults and reminder controls");
                InStore(directory, "sidebar", SidebarOrder);
                Console.WriteLine("PASS  Workspace/list ordering, inbox membership, legacy migration, no-op writes and backup recovery");
                InStore(directory, "widths", SidebarWidths);
                Console.WriteLine("PASS  Independent sidebar widths, bounds, reset, legacy and damaged backups");
                InStore(directory, "widget-order", WidgetOrder);
                Console.WriteLine("PASS  Widget row ordering, hidden slots, stale drops and XML recovery");
                InStore(directory, "trash", TrashRoundTrip);
                InStore(directory, "trash-purge", TrashExpiryAndRecovery);
                InStore(directory, "trash-files", TrashFiles);
                InStore(directory, "trash-archives", TrashArchives);
                InStore(directory, "unreadable-archive", UnreadableArchive);
                Console.WriteLine("PASS  Completed selection, trash restore, 30-day UTC expiry, recovery, exports and malformed trash");
                return 0;
            }
            catch (Exception exception)
            {
                Console.Error.WriteLine(exception);
                return 1;
            }
            finally
            {
                foreach (string file in Directory.GetFiles(directory))
                    File.Delete(file);
                Directory.Delete(directory);
            }
        }

        private static void Require(bool condition, string description)
        {
            if (!condition) throw new InvalidOperationException(description);
        }

        private static void WidgetOrder(Store store)
        {
            var state = AppState.Fresh();
            state.Lists.Single(l => l.Id == "work").Due = March1;
            foreach (string key in new[] { "work", "Work", "hidden", "x:<&>" })
                state.Tasks.Add(new TodoItem { Id = key, Title = "Same title", Due = March1 });
            var original = state.Tasks.Select(t => t.Id).ToArray();
            var automatic = new[] { "task:work", "list:work", "task:hidden", "task:Work" };
            var o = state.Options;
            Require(o.WidgetOrder.Length == 0 && WidgetOrdering.Apply(automatic, null).SequenceEqual(automatic),
                "empty order preserves automatic preview");
            Require(WidgetOrdering.Move(state, automatic, "task:Work", "task:work", false), "move matching task title to top");
            var first = new[] { "task:Work", "task:work", "list:work", "task:hidden" };
            Require(o.WidgetOrder.SequenceEqual(first) && WidgetOrdering.Apply(automatic, o.WidgetOrder).SequenceEqual(first),
                "case-sensitive IDs and list/task namespaces");
            Require(!WidgetOrdering.Move(state, automatic, "task:work", "list:work", true), "reject stale preview");
            Require(!WidgetOrdering.Move(state, first, "task:work", "task:Work", true) &&
                !WidgetOrdering.Move(state, first, "list:work", "list:work", false) &&
                !WidgetOrdering.Move(state, new[] { "task:work", "missing" }, "missing", "task:work", false) &&
                !WidgetOrdering.Move(state, new[] { "task:work", "task:work", "task:Work" }, "task:Work", "task:work", false) &&
                o.WidgetOrder.SequenceEqual(first), "invalid or no-op drops leave preferences unchanged");
            var filtered = WidgetOrdering.Apply(new[] { "list:work", "task:Work" }, o.WidgetOrder);
            Require(WidgetOrdering.Move(state, filtered, "task:Work", "list:work", true), "move filtered row down");
            Require(o.WidgetOrder.SequenceEqual(new[] { "list:work", "task:work", "task:Work", "task:hidden" }),
                "unshown rows keep their positions");
            var fresh = new[] { "task:Work", "task:x:<&>", "list:work" };
            var shown = WidgetOrdering.Apply(fresh, o.WidgetOrder);
            Require(shown.SequenceEqual(new[] { "list:work", "task:x:<&>", "task:Work" }) &&
                WidgetOrdering.Move(state, shown, shown[1], shown[0], false), "new item keeps its automatic slot until dragged");
            Require(WidgetOrdering.Apply(fresh, o.WidgetOrder).SequenceEqual(new[] { shown[1], shown[0], shown[2] }) &&
                state.Tasks.Select(t => t.Id).SequenceEqual(original) && state.Tasks.All(t => t.Due == March1 && !t.Done),
                "widget order does not reorder or modify tasks");
            var expected = (string[])o.WidgetOrder.Clone();
            state.Copy().Options.WidgetOrder[0] = "changed";
            store.Save(state);
            Require(store.Load().Options.WidgetOrder.SequenceEqual(expected), "widget order deep copy and restart");

            var file = Path.Combine(store.DirectoryPath, "order.ckytodo");
            var xml = new XmlDocument { XmlResolver = null };
            xml.Load(store.DataFile);
            var node = xml.SelectSingleNode("/Dayfold/Options/WidgetOrder");
            node.InnerXml = "<string>bad</string><string>task:work</string><string>task:work</string>" +
                "<string>task:gone</string><string>list:inbox</string><string>list:work</string>";
            xml.Save(file);
            Require(Store.Read(file).Options.WidgetOrder.SequenceEqual(new[] { "task:work", "list:work" }), "repair bad keys independently");
            node.ParentNode.RemoveChild(node);
            xml.Save(file);
            Require(Store.Read(file).Options.WidgetOrder.Length == 0, "backups predating widget ordering");
            state.Toggle("work", March1);
            Require(!WidgetOrdering.Move(state, expected, "task:work", "list:work", true), "reject completed row");
            state.RemoveList("work");
            store.Save(state);
            Require(store.Load().Options.WidgetOrder.SequenceEqual(expected.Where(k => k != "task:work" && k != "list:work")),
                "drop completed and deleted entries only");
        }

        private static void SidebarWidths(Store store)
        {
            var state = AppState.Fresh();
            state.Tasks.Add(new TodoItem { Title = "保留任务" });
            var o = state.Options;
            Require(o.SidebarWidthDip == 0 && o.AsideWidthDip == 0, "new profiles use automatic widths");
            o.SidebarWidthDip = 236; o.AsideWidthDip = 312;
            o.ResetPersonalization();
            o.ShowTaskAside = false;
            store.Save(state);
            var saved = new Store(store.DirectoryPath).Load().Options;
            Require(saved.SidebarWidthDip == 236 && saved.AsideWidthDip == 312 && !saved.ShowTaskAside,
                "both widths survive a personalization reset, hiding the right pane and restarting");

            var xml = new XmlDocument { XmlResolver = null };
            var file = Path.Combine(store.DirectoryPath, "widths.ckytodo");
            foreach (string field in new[] { "SidebarWidthDip", "AsideWidthDip" })
            {
                foreach (string bad in new[] { null, "invalid", "123456789123", "2.5e2", "250.4", "0x100" })
                {
                    xml.Load(store.DataFile);
                    var node = xml.SelectSingleNode("/Dayfold/Options/" + field);
                    if (bad == null) node.ParentNode.RemoveChild(node);
                    else node.InnerText = bad;
                    xml.Save(file);
                    var read = Store.Read(file);
                    Require(read.Options.SidebarWidthDip == (field == "SidebarWidthDip" ? 0 : 236) &&
                        read.Options.AsideWidthDip == (field == "AsideWidthDip" ? 0 : 312) &&
                        !read.Options.ShowTaskAside && read.Tasks.Single().Title == "保留任务",
                        "repair only missing or malformed " + field);
                }
            }
            int[,] sizes = { { 166, 480, 166, 480 }, { 360, 228, 360, 228 }, { 165, 320, 0, 320 },
                { 361, 300, 0, 300 }, { 210, 227, 210, 0 }, { 240, 481, 240, 0 }, { 0, 0, 0, 0 } };
            for (int i = 0; i < sizes.GetLength(0); ++i)
            {
                o.SidebarWidthDip = sizes[i, 0]; o.AsideWidthDip = sizes[i, 1];
                Store.Write(file, state, false);
                var read = Store.Read(file).Options;
                Require(read.SidebarWidthDip == sizes[i, 2] && read.AsideWidthDip == sizes[i, 3],
                    "sidebar dimensions validate independently at each boundary");
            }
        }

        private static void SidebarOrder(Store store)
        {
            string[] original = { "today", "upcoming", "important", "all", "completed", "calendar" };
            string[] customized = { "today", "calendar", "upcoming", "important", "all", "completed" };
            var state = AppState.Fresh();
            state.Options.DefaultListId = "study";
            state.Tasks.Add(new TodoItem { Id = "p", Title = "保留清单关联", ListId = "inbox" });
            state.Tasks.Add(new TodoItem { Id = "q", Title = "准备实验", ListId = "study" });
            state.Copy().Options.WorkspaceOrder[0] = "calendar";
            Require(state.Options.WorkspaceOrder.SequenceEqual(original) &&
                new AppOptions().WorkspaceOrder.SequenceEqual(original), "copied and new options own their arrays");
            store.Save(state);

            var xml = new XmlDocument { XmlResolver = null };
            xml.Load(store.DataFile);
            var element = xml.SelectSingleNode("/Dayfold/Options/WorkspaceOrder");
            element.ParentNode.RemoveChild(element);
            xml.Save(store.DataFile);
            Require(store.Load().Options.WorkspaceOrder.SequenceEqual(original), "older XML with no workspace order");
            state.Options.WorkspaceOrder = new[] { " Calendar ", null, "today", "CALENDAR", "unknown", "", "ALL" };
            store.Save(state);
            Require(store.Load().Options.WorkspaceOrder.SequenceEqual(new[] {
                "calendar", "today", "all", "upcoming", "important", "completed"
            }), "preserve first valid occurrences and append missing rows in the old order");
            state.Options.WorkspaceOrder = new string[0];
            store.Save(state);
            Require(store.Load().Options.WorkspaceOrder.SequenceEqual(original), "empty array restores default order");
            state.Options.WorkspaceOrder = (string[])original.Clone();
            store.Save(state);

            using (var planner = new Planner(store))
            {
                int notifications = 0;
                planner.Changed += delegate { notifications++; };
                var live = planner.State;
                string previousGeneration = File.ReadAllText(store.DataFile);
                Require(planner.MoveSidebarRow(true, "calendar", "today", true), "workspace upward move after target");
                Require(planner.State.Options.WorkspaceOrder.SequenceEqual(customized) &&
                    live.Options.WorkspaceOrder.SequenceEqual(original) &&
                    File.ReadAllText(store.DataFile + ".bak") == previousGeneration, "move saved without mutating the previous snapshot");
                Require(planner.MoveSidebarRow(false, "inbox", "life", true) &&
                    planner.MoveSidebarRow(false, "study", "work", false), "move inbox down and regular list up");
                var moved = planner.State;
                Require(moved.Lists.Select(l => l.Id).SequenceEqual(new[] { "study", "work", "life", "inbox" }) &&
                    moved.Tasks.Select(t => t.ListId).SequenceEqual(new[] { "inbox", "study" }) &&
                    moved.Options.DefaultListId == "study", "task membership and default list are stable");
                Require(Store.Read(store.DataFile + ".bak").Lists.Select(l => l.Id).SequenceEqual(new[] {
                    "work", "study", "life", "inbox"
                }), "each successful action rotates exactly one generation");

                var modified = new DateTime(2021, 5, 12, 10, 0, 0, DateTimeKind.Utc);
                File.SetLastWriteTimeUtc(store.DataFile, modified);
                File.SetLastWriteTimeUtc(store.DataFile + ".bak", modified);
                Require(!planner.MoveSidebarRow(true, "today", "calendar", false) &&
                    !planner.MoveSidebarRow(true, "today", "today", true) &&
                    !planner.MoveSidebarRow(true, "work", "today", false) &&
                    !planner.MoveSidebarRow(false, "today", "work", true) &&
                    !planner.MoveSidebarRow(false, null, "inbox", true) &&
                    !planner.MoveSidebarRow(false, "inbox", "life", true), "invalid drops and unchanged neighbours are ignored");
                Require(ReferenceEquals(moved, planner.State) && notifications == 3 &&
                    File.GetLastWriteTimeUtc(store.DataFile) == modified && File.GetLastWriteTimeUtc(store.DataFile + ".bak") == modified,
                    "no-op moves don't publish, replace storage, or rotate backups");
                Store.Write(Path.Combine(store.DirectoryPath, "sidebar.ckytodo"), moved, false);
            }
            using (var restarted = new Planner(store))
            {
                Require(restarted.State.Options.WorkspaceOrder.SequenceEqual(customized) &&
                    restarted.State.Lists.Last().Id == "inbox", "restart restores the two independent orders");
            }
            File.Delete(store.DataFile);
            File.Delete(store.DataFile + ".bak");
            var restored = store.RestoreFromBackup(Path.Combine(store.DirectoryPath, "sidebar.ckytodo"));
            Require(restored.Options.WorkspaceOrder.SequenceEqual(customized) &&
                restored.Lists.First().Id == "study" && restored.Lists.Last().Id == "inbox" &&
                restored.Tasks.First().ListId == "inbox", "restore from an exported backup preserves both orders and links");
        }

        private static void ScheduleBackups(Store store)
        {
            var state = AppState.Fresh();
            var original = new ScheduleSource { Id = "campus", Name = "课程 & 教室", Url = "https://example.invalid/term.ics",
                Content = "BEGIN:VCALENDAR\nVERSION:2.0\nEND:VCALENDAR", UpdatedUtc = "2027-02-18T12:00:00Z" };
            state.ScheduleSources.Add(original);
            state.Options.CalendarView = "week";
            var draft = state.Copy();
            draft.ScheduleSources[0].Name = "changed";
            Require(original.Name == "课程 & 教室", "schedule edits leave prior snapshots intact");
            store.Save(state);
            var loaded = store.Load();
            Require(loaded.Options.CalendarView == "week" && loaded.ScheduleSources.Single().Content == original.Content &&
                loaded.ScheduleSources[0].Url == original.Url, "schedule, subscription and view survive restart");
            string offlineFile = Path.Combine(store.DirectoryPath, "offline.ckytodo");
            Store.Write(offlineFile, loaded.OfflineCopy(), false);
            var offline = Store.Read(offlineFile).ScheduleSources.Single();
            Require(string.IsNullOrEmpty(offline.Url) && offline.Content == original.Content &&
                loaded.ScheduleSources[0].Url == original.Url && !File.ReadAllText(offlineFile).Contains(original.Url),
                "offline export preserves the calendar and excludes its subscription address");
            var previous = File.ReadAllBytes(store.DataFile);
            draft.ScheduleSources.Add(original.Copy());
            try { store.Save(draft); throw new Exception("duplicate source accepted"); }
            catch (InvalidDataException) { }
            Require(File.ReadAllBytes(store.DataFile).SequenceEqual(previous), "invalid calendar change leaves prior data intact");
            var xml = new XmlDocument { XmlResolver = null };
            xml.Load(store.DataFile);
            foreach (string field in new[] { "/Dayfold/ScheduleSources", "/Dayfold/Options/CalendarView" })
            {
                var node = xml.SelectSingleNode(field);
                node.ParentNode.RemoveChild(node);
            }
            xml.Save(store.DataFile);
            loaded = store.Load();
            Require(loaded.ScheduleSources.Count == 0 && loaded.Options.CalendarView == "month", "legacy calendar defaults");
        }

        private static void PersistenceAndLists(string directory)
        {
            Store store = new Store(directory);
            AppState source = store.Load();
            TodoList project = new TodoList
            {
                Id = "project", Title = "试验计划", Color = "#826DA8", Due = March1.AddDays(14).AddHours(18)
            };
            source.Lists.Add(project);
            TodoItem item = new TodoItem
            {
                Title = "记录观测结果", ListId = project.Id, Created = March1.AddDays(-2),
                Due = March1.AddHours(11).AddMinutes(45), Priority = 2, Tags = "实验 调研",
                Notes = "先检查校准 <阶段 1>\n再记录数据 & 单位", ReminderMinutes = 15
            };
            item.Steps.Add(new TodoStep { Title = "校准", Done = true });
            item.Steps.Add(new TodoStep { Title = "整理", Done = false });
            source.Tasks.Add(item);
            TodoItem second = new TodoItem { Title = "预约设备", ListId = project.Id };
            source.Tasks.Add(second);
            source.Toggle(item.Id, March1.AddHours(10));
            source.WidgetVisible = false;
            source.WidgetX = -450;
            source.WidgetY = 60;
            store.Save(source);

            AppState reopened = new Store(directory).Load();
            TodoList savedList = reopened.Lists.Single(x => x.Id == project.Id);
            TodoItem savedTask = reopened.Tasks.Single(x => x.Id == item.Id);
            Require(savedList.Title == project.Title && savedList.Color == project.Color && savedList.Due == project.Due,
                "list metadata and distinct deadline survive restart");
            Require(savedTask.Due == item.Due && savedTask.Due != savedList.Due && savedTask.ListId == project.Id,
                "task deadline is independent of its list deadline");
            Require(savedTask.Title == item.Title && savedTask.Notes == item.Notes && savedTask.Tags == item.Tags
                && savedTask.Priority == 2 && savedTask.ReminderMinutes == 15, "task fields survive restart");
            Require(savedTask.Created == item.Created && savedTask.Completed == March1.AddHours(10) && savedTask.Done,
                "task dates and completion survive restart");
            Require(savedTask.Steps.Count == 2 && savedTask.Steps[0].Title == "校准" && savedTask.Steps[0].Done
                && savedTask.Steps[1].Title == "整理" && !savedTask.Steps[1].Done, "step sequence and states");
            Require(!reopened.WidgetVisible && reopened.WidgetX == -450 && reopened.WidgetY == 60,
                "widget preference and multi-monitor position survive restart");
            Require(reopened.Tasks.Single(x => x.Id == second.Id).Due == null, "undated task stays undated");
            reopened.RemoveList(project.Id);
            reopened.RemoveList("inbox");
            store.Save(reopened);
            reopened = new Store(directory).Load();
            Require(reopened.Lists.Any(x => x.Id == "inbox") && reopened.Lists.All(x => x.Id != project.Id)
                && reopened.Tasks.Count == 2 && reopened.Tasks.All(x => x.ListId == "inbox"),
                "removing a list preserves active and completed tasks in the inbox");
            Require(reopened.Tasks.Single(x => x.Id == item.Id).Due == item.Due, "moving list preserves task deadline");
        }

        private static TodoItem Recurring(AppState state, string repeat, DateTime due)
        {
            TodoItem task = new TodoItem
            {
                Title = "周记", Due = due, Repeat = repeat, ReminderMinutes = 5, ReminderSent = true,
                Priority = 1, Notes = "保留备注", Tags = "阅读"
            };
            task.Steps.Add(new TodoStep { Title = "复盘", Done = true });
            state.Tasks.Add(task);
            return task;
        }

        private static void MidnightPersistence(string directory)
        {
            AppState state = AppState.Fresh();
            TodoList midnightList = state.Lists.Single(x => x.Id == "work");
            midnightList.Due = March1;
            midnightList.HasDueTime = true;
            TodoList allDayList = state.Lists.Single(x => x.Id == "study");
            allDayList.Due = March1;
            TodoItem midnight = new TodoItem { Title = "零点交稿", Due = March1, HasDueTime = true };
            TodoItem allDay = new TodoItem { Title = "全天整理", Due = March1 };
            TodoItem olderTimed = new TodoItem { Title = "晚间复习", Due = March1.AddHours(22) };
            state.Tasks.Add(midnight);
            state.Tasks.Add(allDay);
            state.Tasks.Add(olderTimed);
            string path = Path.Combine(directory, "times.xml");
            Store.Write(path, state, false);
            state = Store.Read(path);
            midnight = state.Tasks.Single(x => x.Id == midnight.Id);
            allDay = state.Tasks.Single(x => x.Id == allDay.Id);
            midnightList = state.Lists.Single(x => x.Id == "work");
            allDayList = state.Lists.Single(x => x.Id == "study");
            Require(midnight.Due == allDay.Due && midnight.HasDueTime && midnight.Timed && !allDay.Timed,
                "exact midnight and all-day tasks remain distinct after reopening");
            Require(midnightList.Due == allDayList.Due && midnightList.HasDueTime && midnightList.Timed && !allDayList.Timed,
                "exact midnight and all-day lists remain distinct after reopening");
            Require(state.Tasks.Single(x => x.Id == olderTimed.Id).Timed, "older nonzero times are inferred as timed");
        }

        private static TodoItem CompleteAndCheck(AppState state, TodoItem item, DateTime now, DateTime expected)
        {
            int oldCount = state.Tasks.Count;
            state.Toggle(item.Id, now);
            Require(item.Done && item.Completed == now && state.Tasks.Count == oldCount + 1,
                "completing a recurring task records one successor");
            TodoItem next = state.Tasks.Single(x => x.PreviousOccurrence == item.Id);
            Require(next.Id != item.Id && next.Due == expected && !next.Done && next.Completed == null && next.Created == now,
                item.Repeat + " next deadline expected " + expected.ToString("s") + ", got " + next.Due);
            Require(next.Repeat == item.Repeat && next.Title == item.Title && next.Notes == item.Notes && next.Tags == item.Tags
                && next.ListId == item.ListId && next.Priority == item.Priority && next.ReminderMinutes == item.ReminderMinutes
                && !next.ReminderSent, "new occurrence retains task settings and resets reminder delivery");
            Require(next.Steps.Count == 1 && next.Steps[0].Title == "复盘" && !next.Steps[0].Done
                && !Object.ReferenceEquals(next.Steps[0], item.Steps[0]), "new occurrence gets its own incomplete steps");
            return next;
        }

        private static void Recurrences()
        {
            AppState state = AppState.Fresh();
            TodoItem daily = Recurring(state, "daily", March1.AddHours(10));
            CompleteAndCheck(state, daily, March1.AddDays(4).AddHours(9), March1.AddDays(4).AddHours(10));
            int afterCompletion = state.Tasks.Count;
            state.Toggle(daily.Id, March1.AddDays(4).AddHours(9));
            Require(!daily.Done && daily.Completed == null, "undo clears completion state");
            state.Toggle(daily.Id, March1.AddDays(4).AddHours(10));
            Require(daily.Done && state.Tasks.Count == afterCompletion
                && state.Tasks.Count(x => x.PreviousOccurrence == daily.Id) == 1, "redo does not duplicate the next occurrence");
            TodoItem allDay = Recurring(state, "daily", March1);
            CompleteAndCheck(state, allDay, March1.AddDays(3).AddHours(23), March1.AddDays(4));
            TodoItem weekly = Recurring(state, "weekly", March1.AddHours(18));
            CompleteAndCheck(state, weekly, March1.AddDays(14).AddHours(18), March1.AddDays(21).AddHours(18));
            TodoItem early = Recurring(state, "weekly", March1.AddHours(12));
            CompleteAndCheck(state, early, March1.AddDays(-3), March1.AddDays(7).AddHours(12));
            TodoItem january = Recurring(state, "monthly", new DateTime(2028, 1, 31, 16, 5, 0));
            TodoItem february = CompleteAndCheck(state, january, january.Due.Value, new DateTime(2028, 2, 29, 16, 5, 0));
            CompleteAndCheck(state, february, february.Due.Value, new DateTime(2028, 3, 31, 16, 5, 0));
            TodoItem lateMonthly = Recurring(state, "monthly", new DateTime(2027, 1, 31));
            CompleteAndCheck(state, lateMonthly, new DateTime(2027, 3, 31, 20, 0, 0), new DateTime(2027, 4, 30));
            TodoItem single = new TodoItem { Title = "单次", Due = March1 };
            state.Tasks.Add(single);
            state.Toggle(single.Id, March1);
            Require(single.Done && state.Tasks.All(x => x.PreviousOccurrence != single.Id), "ordinary task never repeats");
            DateTime longAgo = new DateTime(1000, 1, 1, 6, 0, 0);
            DateTime nearDeadline = new DateTime(9000, 1, 1, 6, 0, 0);
            CompleteAndCheck(state, Recurring(state, "daily", longAgo), nearDeadline.AddTicks(-1), nearDeadline);
            TodoItem terminal = Recurring(state, "monthly", DateTime.MaxValue);
            state.Toggle(terminal.Id, DateTime.MaxValue);
            Require(terminal.Done && state.Tasks.All(x => x.PreviousOccurrence != terminal.Id),
                "last calendar month completes without an unrepresentable occurrence");
        }

        private static void CustomRecurrences()
        {
            var state = AppState.Fresh();
            var monday = new DateTime(2026, 12, 14, 9, 30, 0);
            var weekly = Recurring(state, "weekly", monday);
            weekly.RepeatInterval = 2;
            weekly.RepeatWeekdays = (1 << (int)DayOfWeek.Monday) | (1 << (int)DayOfWeek.Wednesday);
            weekly.RepeatCount = 5;
            var expected = new[] { 0, 2, 14, 16, 28 }.Select(n => monday.AddDays(n));
            Require(TaskRecurrence.Preview(weekly, 9).SequenceEqual(expected), "biweekly selected weekdays across year + finite count");
            var fourth = CompleteAndCheck(state, weekly, monday.AddDays(14), monday.AddDays(16));
            Require(fourth.RepeatIndex == 4, "late completion consumes skipped slots");
            var edited = fourth.Copy();
            edited.RepeatCount = 8;
            TaskRecurrence.Reconcile(edited, fourth, fourth);
            Require(edited.RepeatIndex == 4 && TaskRecurrence.Preview(edited, 10).Count == 5, "extend without restarting");
            edited.RepeatCount = 2;
            TaskRecurrence.Reconcile(edited, fourth, fourth);
            Require(TaskRecurrence.Preview(edited, 10).Count == 1, "shorter limit ends the existing series");
            edited.RepeatInterval = 3;
            TaskRecurrence.Reconcile(edited, fourth, fourth);
            Require(edited.RepeatIndex == 1, "changed cadence starts at current deadline");
            var last = CompleteAndCheck(state, fourth, fourth.Due.Value, monday.AddDays(28));
            state.Toggle(last.Id, last.Due.Value);
            Require(last.RepeatIndex == 5 && state.Tasks.All(t => t.PreviousOccurrence != last.Id), "final completion");
            var daily = Recurring(state, "daily", monday);
            daily.RepeatInterval = 3;
            daily.RepeatUntil = "2026-12-20";
            Require(TaskRecurrence.Preview(daily, 8).SequenceEqual(new[] { monday, monday.AddDays(3), monday.AddDays(6) }),
                "date limit includes a timed deadline on the last day");
            foreach (var invalid in new[] { "2026-12-99", "bad" })
            {
                var draft = daily.Copy();
                draft.RepeatUntil = invalid;
                Require(TaskRecurrence.Preview(draft, 3).SequenceEqual(new[] { monday }),
                    "malformed end dates cannot turn a draft into an unlimited series");
            }
            var unbounded = new TodoItem { Repeat = "daily", Due = monday, RepeatInterval = Int32.MaxValue };
            Require(TaskRecurrence.Preview(unbounded, 2).SequenceEqual(new[] { monday, monday.AddDays(999) }),
                "bound a draft interval before doing date arithmetic");
            var monthly = Recurring(state, "monthly", new DateTime(2027, 1, 10));
            monthly.RepeatMonthDay = 31;
            Require(TaskRecurrence.Preview(monthly, 4).SequenceEqual(new[] { monthly.Due.Value, new DateTime(2027, 1, 31),
                new DateTime(2027, 2, 28), new DateTime(2027, 3, 31) }), "chosen day uses shorter month's final day");
            monthly.RepeatOrdinal = -1;
            monthly.RepeatWeekday = (int)DayOfWeek.Friday;
            monthly.RepeatInterval = 3;
            Require(TaskRecurrence.Preview(monthly, 3).SequenceEqual(new[] { monthly.Due.Value, new DateTime(2027, 1, 29),
                new DateTime(2027, 4, 30) }), "quarterly last Friday, unmatched initial date");
            monthly.RepeatOrdinal = 2;
            var february = new DateTime(2027, 2, 12);
            monthly.RepeatInterval = 1;
            Require(TaskRecurrence.Preview(monthly, 2).Last() == february, "second Friday is already past in first month");
            var leap = Recurring(state, "yearly", new DateTime(2028, 2, 29, 0, 0, 0));
            leap.HasDueTime = true;
            var anniversary = CompleteAndCheck(state, leap, new DateTime(2031, 2, 27), new DateTime(2031, 2, 28));
            Require(anniversary.HasDueTime && TaskRecurrence.Preview(anniversary, 2).Last() == new DateTime(2032, 2, 29),
                "annual leap-day anchor and explicit midnight");
            monthly.Repeat = "yearly";
            Require(TaskRecurrence.Preview(monthly, 2).Last() == new DateTime(2028, 1, 14),
                "yearly ordinal within the deadline month");
        }

        private static void Reminders()
        {
            TodoItem item = new TodoItem { Due = March1.AddHours(12), ReminderMinutes = 15 };
            DateTime at = March1.AddHours(11).AddMinutes(45);
            Require(!item.ReminderReady(at.AddTicks(-1)) && item.ReminderReady(at) && item.ReminderReady(at.AddHours(2)),
                "scheduled reminder first becomes ready at its exact boundary");
            item.Done = true;
            Require(!item.ReminderReady(at), "completed tasks do not notify");
            item.Done = false;
            item.ReminderSent = true;
            Require(!item.ReminderReady(at), "sent reminders do not repeat");
            item.ReminderSent = false;
            item.ReminderMinutes = -1;
            Require(!item.ReminderReady(at.AddDays(2)), "disabled reminder stays disabled");
            item.ReminderMinutes = 0;
            item.Due = null;
            Require(!item.ReminderReady(at), "undated task never notifies");
            item.Due = March1;
            at = March1.AddHours(9);
            Require(!item.ReminderReady(at.AddTicks(-1)) && item.ReminderReady(at), "all-day reminder defaults to 09:00");
            item.ReminderMinutes = 1440;
            at = at.AddDays(-1);
            Require(!item.ReminderReady(at.AddTicks(-1)) && item.ReminderReady(at), "all-day advance reminder uses 09:00");
            item.HasDueTime = true;
            item.ReminderMinutes = 0;
            Require(!item.ReminderReady(March1.AddTicks(-1)) && item.ReminderReady(March1), "exact midnight reminder fires at 00:00");
            item.ReminderMinutes = 15;
            at = March1.AddMinutes(-15);
            Require(!item.ReminderReady(at.AddTicks(-1)) && item.ReminderReady(at), "advance midnight reminder fires the previous evening");
            item.Due = DateTime.MaxValue.Date;
            item.HasDueTime = false;
            item.ReminderMinutes = 0;
            Require(item.ReminderReady(DateTime.MaxValue), "final supported all-day date remains representable");
            item.Due = DateTime.MinValue; item.HasDueTime = true; item.ReminderMinutes = Int32.MaxValue;
            Require(item.ReminderReady(DateTime.MinValue), "advance reminder before first date does not underflow");
        }

        private static void Backups(string directory)
        {
            Store store = new Store(directory);
            AppState state = AppState.Fresh();
            TodoItem task = new TodoItem { Title = "版本一" };
            state.Tasks.Add(task);
            store.Save(state);
            task.Title = "版本二";
            store.Save(state);
            Require(Store.Read(store.DataFile + ".bak").Tasks.Single().Title == "版本一", "first backup contains previous save");
            task.Title = "版本三";
            store.Save(state);
            Require(Store.Read(store.DataFile).Tasks.Single().Title == "版本三"
                && Store.Read(store.DataFile + ".bak").Tasks.Single().Title == "版本二", "backup advances on later saves");
            string corrupt = "<broken without end";
            File.WriteAllText(store.DataFile, corrupt);
            Store restarted = new Store(directory);
            AppState recovered = restarted.Load();
            Require(recovered.Tasks.Single().Title == "版本二" && !String.IsNullOrWhiteSpace(restarted.RecoveryNotice),
                "unreadable primary recovers last good backup with a notice");
            string original = Directory.GetFiles(directory, "planner.xml.unreadable-*").Single();
            Require(File.ReadAllText(original) == corrupt && Store.Read(store.DataFile).Tasks.Single().Title == "版本二",
                "recovery preserves original and repairs primary");
            recovered.Tasks[0].Title = "恢复后编辑";
            restarted.Save(recovered);
            Require(new Store(directory).Load().Tasks.Single().Title == "恢复后编辑"
                && Store.Read(store.DataFile + ".bak").Tasks.Single().Title == "版本二", "new saves after recovery rotate normally");
        }

        private static void InStore(string root, string name, Action<Store> check)
        {
            string folder = Path.Combine(root, name);
            try { check(new Store(folder)); }
            finally
            {
                if (Directory.Exists(folder))
                {
                    foreach (string file in Directory.GetFiles(folder)) File.Delete(file);
                    Directory.Delete(folder);
                }
            }
        }

        private static T Expect<T>(Action action, string operation) where T : Exception
        {
            try { action(); }
            catch (T expected) { return expected; }
            throw new InvalidOperationException("Expected " + typeof(T).Name + " for " + operation);
        }

        private static void TrashRoundTrip(Store store)
        {
            var state = store.Load();
            var now = new DateTime(2028, 3, 1, 23, 55, 59, 137, DateTimeKind.Utc);
            var recurring = Recurring(state, "daily", March1.AddHours(10));
            recurring.ListId = "study";
            state.Toggle(recurring.Id, March1.AddHours(9));
            var next = state.Tasks.Last();
            var other = new TodoItem { Title = "Other", Done = true, Completed = March1.AddYears(-1) };
            var keep = new TodoItem { Title = "Unselected", Done = true };
            state.Tasks.Add(other);
            state.Tasks.Add(keep);
            var selected = new[] { recurring.Id, other.Id, other.Id, next.Id, "missing" };
            Require(state.MoveToTrash(selected, now, true) == 2 && state.MoveToTrash(selected, now, true) == 0 &&
                state.Tasks.SequenceEqual(new[] { next, keep }), "bulk move uses the selected IDs and rechecks completion");
            Require(state.Trash.All(t => t.DeletedAtUtcMs == new DateTimeOffset(now).ToUnixTimeMilliseconds()) &&
                state.NextTrashExpiryUtc() == now.AddDays(30), "deletion, not completion, starts the 30-day clock");
            var copy = state.Copy();
            copy.Trash.First().Steps.First().Title = "Edited";
            copy.Trash.Clear();
            Require(state.Trash.Count == 2 && recurring.Steps.Single().Title == "复盘", "trash deeply copied");
            store.Save(state);
            state = store.Load();
            Require(state.RestoreFromTrash(new[] { recurring.Id }, now.AddDays(30).AddMilliseconds(-1)) == 1 &&
                state.RestoreFromTrash(new[] { recurring.Id }, now) == 0, "restore once just before expiry");
            var restored = state.Tasks.Single(t => t.Id == recurring.Id);
            Require(restored.DeletedAtUtcMs == 0 && restored.ListId == "study" && restored.Done &&
                restored.Completed == recurring.Completed && restored.Due == recurring.Due && restored.Repeat == "daily" &&
                restored.Notes == recurring.Notes && restored.Tags == recurring.Tags && restored.Priority == recurring.Priority &&
                restored.ReminderSent && restored.ReminderMinutes == 5 && restored.Steps.Single().Done,
                "restored task retains all details, steps, reminder and completion");
            var due = March1.AddDays(1).AddHours(10);
            Require(state.PendingReminders(due).Single().Id == next.Id, "next occurrence can remind");
            state.MoveToTrash(new[] { next.Id }, now, false);
            Require(!state.PendingReminders(due).Any() && !state.Trash.Last().ReminderReady(due), "trashed items never remind");
            state.Toggle(restored.Id, March1);
            state.Toggle(restored.Id, March1);
            Require(state.Tasks.Count == 2, "trashed next occurrence blocks duplicate generation");
            state.RemoveList("study");
            store.Save(state);
            state = store.Load();
            Require(state.RestoreFromTrash(state.Trash.Select(t => t.Id), now.ToLocalTime()) == 2 &&
                state.Tasks.Single(t => t.Id == next.Id).ListId == "inbox" &&
                state.Tasks.Count(t => t.PreviousOccurrence == restored.Id) == 1 &&
                state.PendingReminders(due).Single().Id == next.Id && !state.NextTrashExpiryUtc().HasValue,
                "restore all, including an item whose list has gone, without losing recurrence or reminders");
        }

        private static void TrashExpiryAndRecovery(Store store)
        {
            var state = store.Load();
            var now = new DateTime(2028, 2, 29, 10, 30, 1, 411, DateTimeKind.Utc);
            var expired = new TodoItem { Title = "Expired", Done = true };
            var later = new TodoItem { Title = "Later" };
            var keep = new TodoItem { Title = "Old" };
            state.Tasks.AddRange(new[] { expired, later, keep });
            state.MoveToTrash(new[] { later.Id }, now.AddMilliseconds(1), false);
            store.Save(state);
            keep.Title = "New";
            state.MoveToTrash(new[] { expired.Id }, now, true);
            store.Save(state);
            state = store.Load();
            var edge = now.AddHours(720);
            Require(state.NextTrashExpiryUtc() == edge && state.NextTrashExpiryUtc().Value.Kind == DateTimeKind.Utc &&
                state.PurgeExpiredTrash(edge.AddTicks(-1)) == 0 &&
                state.RestoreFromTrash(new[] { expired.Id }, edge) == 0 &&
                state.PurgeExpiredTrash(edge) == 1 && state.PurgeExpiredTrash(edge) == 0 &&
                state.NextTrashExpiryUtc() == edge.AddMilliseconds(1), "UTC expiry is exact, ordered and idempotent");
            string backup = store.DataFile + ".bak";
            using (File.Open(backup, FileMode.Open, FileAccess.Read, FileShare.None))
                Expect<IOException>(() => store.SaveAfterPurge(state), "locked recovery file");
            Require(store.Load().Trash.Count == 2, "failed purge keeps previous primary intact");
            store.SaveAfterPurge(state);
            var older = Store.Read(backup);
            Require(older.Tasks.Single().Title == "Old" && older.Trash.Single().Id == later.Id &&
                store.Load().Tasks.Single().Title == "New", "clean purged active IDs and retain unrelated older generation");
            Require(state.PurgeTrash(new[] { keep.Id, later.Id, later.Id }) == 1 && state.Tasks.Count == 1,
                "manual purge is restricted to trash");
            store.SaveAfterPurge(state);
            Require(!store.Load().Trash.Any(), "manual purge persisted");
            File.WriteAllText(store.DataFile, "<damaged");
            var recovered = store.Load();
            Require(!recovered.Trash.Any() && recovered.Tasks.Single().Id == keep.Id,
                "automatic recovery cannot resurrect purged tasks");
        }

        private static void TrashFiles(Store store)
        {
            var state = store.Load();
            state.Tasks.Add(new TodoItem { Id = "visible", Title = "Keep" });
            state.Tasks.Add(new TodoItem { Id = "removed", Title = "Deleted-only secret" });
            store.Save(state);
            var original = File.ReadAllText(store.DataFile);
            Require(!original.Contains("<Trash") && !original.Contains("DeletedAtUtcMs") && store.Load().Trash.Count == 0,
                "empty trash retains legacy format");
            state.MoveToTrash(new[] { "removed" }, new DateTime(1970, 1, 1, 0, 0, 1, DateTimeKind.Utc), false);
            store.Save(state);
            Require(store.Load().Trash.Single().DeletedAtUtcMs == 1000, "expired records survive load until persisted cleanup");
            string path = Path.Combine(store.DirectoryPath, "export.ckytodo");
            foreach (bool offline in new[] { false, true })
            {
                store.Export(path, state, offline);
                Require(!File.ReadAllText(path).Contains("Deleted-only secret") && Store.Read(path).Tasks.Single().Id == "visible" &&
                    !Store.Read(path).Trash.Any() && state.Trash.Count == 1, "user exports omit trash without changing live state");
            }
            var xml = File.ReadAllText(store.DataFile);
            const string stamp = "<DeletedAtUtcMs>1000</DeletedAtUtcMs>";
            Require(xml.Contains(stamp), "UTC epoch milliseconds XML");
            foreach (string invalid in new[] {
                xml.Replace(stamp, ""), xml.Replace(stamp, stamp + stamp), xml.Replace(stamp, "<DeletedAtUtcMs>0</DeletedAtUtcMs>"),
                xml.Replace(stamp, "<DeletedAtUtcMs>-1</DeletedAtUtcMs>"), xml.Replace(stamp, "<DeletedAtUtcMs>253399708800000</DeletedAtUtcMs>"),
                xml.Replace(stamp, "<DeletedAtUtcMs>bad</DeletedAtUtcMs>"), xml.Replace("</Trash>", "</Trash><Trash />"),
                xml.Replace("<Id>removed</Id>", ""), xml.Replace("<Id>removed</Id>", "<Id>removed</Id><Id>other</Id>"),
                xml.Replace("<Id>removed</Id>", "<Id>visible</Id>"), xml.Replace("<Id>visible</Id>", "<Id>visible</Id>" + stamp)
            })
            {
                File.WriteAllText(path, invalid);
                Expect<InvalidDataException>(() => Store.Read(path), "invalid trash or deletion timestamp");
            }
        }

        private static void RestoreGenerations(Store store)
        {
            var state = store.Load();
            state.Tasks.Add(new TodoItem { Title = "之前" }); store.Save(state);
            state.Tasks[0].Title = "现在"; store.Save(state);
            var next = AppState.Fresh();
            next.Tasks.Add(new TodoItem { Title = "导入" });
            var prior = store.DataFile + ".bak";
            Expect<IOException>(() => store.Export(store.DataFile.ToUpperInvariant(), next, false), "export to primary");
            Expect<IOException>(() => store.Export(prior, next, true), "offline export to automatic backup");
            Require(store.Load().Tasks.Single().Title == "现在" && Store.Read(prior).Tasks.Single().Title == "之前", "live files unchanged");
            store.ArchiveBeforeRestore(state);
            store.Save(next);
            next.Tasks[0].Title = "导入后修改"; store.Save(next);
            var archived = Directory.GetFiles(store.DirectoryPath).Where(p => p != store.DataFile && p != prior)
                .Select(p => Store.Read(p).Tasks.Single().Title).ToArray();
            Require(archived.Length == 2 && archived.Contains("之前") && archived.Contains("现在"), "both snapshots survive later rotations");
        }

        private static void TrashArchives(Store store)
        {
            var state = store.Load();
            var first = new TodoItem { Title = "First secret" };
            var second = new TodoItem { Title = "Second secret" };
            var keep = new TodoItem { Title = "Before" };
            state.Tasks.AddRange(new[] { first, second, keep });
            state.MoveToTrash(new[] { first.Id }, DateTime.UtcNow, false);
            store.Save(state);
            state.MoveToTrash(new[] { second.Id }, DateTime.UtcNow, false);
            keep.Title = "Current";
            store.Save(state);
            store.ArchiveBeforeRestore(state);
            var archives = Directory.GetFiles(store.DirectoryPath).Where(p => p != store.DataFile && p != store.DataFile + ".bak").ToArray();
            Require(archives.Length == 2 && archives.All(p => !File.ReadAllText(p).Contains("secret")) &&
                archives.Select(p => Store.Read(p).Tasks.Single().Title).OrderBy(s => s).SequenceEqual(new[] { "Before", "Current" }),
                "pre-restore snapshots omit trash, including prior active records, and retain unrelated history");
            Require(store.Load().Trash.Count == 2 && Store.Read(store.DataFile + ".bak").Trash.Count == 1,
                "archive creation leaves original generations untouched");
        }

        private static void UnreadableArchive(Store store)
        {
            var state = store.Load();
            store.Save(state);
            File.WriteAllText(store.DataFile + ".bak", "<unreadable");
            store.ArchiveBeforeRestore(state);
            var prior = Directory.GetFiles(store.DirectoryPath, "*.bak").Single(p => p != store.DataFile + ".bak");
            Require(File.ReadAllText(prior) == "<unreadable", "unreadable older generation remains recoverable verbatim");
        }

        private static void IdenticalGenerations(Store store)
        {
            var state = store.Load();
            state.Tasks.Add(new TodoItem { Title = "初次保存" }); store.Save(state);
            store.ArchiveBeforeRestore(state);
            Require(Directory.GetFiles(store.DirectoryPath).Length == 3, "identical contents need one archive");
        }

        private static void FirstSaveAndMissingPrimary(Store store)
        {
            AppState state = store.Load();
            Require(!File.Exists(store.DataFile) && state.Tasks.Count == 0 && state.Lists.Any(x => x.Id == "inbox"), "first launch");
            state.Tasks.Add(new TodoItem { Title = "第一份数据" });
            store.Save(state);
            string backup = store.DataFile + ".bak";
            byte[] saved = File.ReadAllBytes(backup);
            Require(saved.SequenceEqual(File.ReadAllBytes(store.DataFile)), "first save has independent complete backup");
            File.Delete(store.DataFile);
            Require(store.Load().Tasks.Single().Title == "第一份数据" && store.RecoveryNotice != null, "missing primary recovery");
            Require(saved.SequenceEqual(File.ReadAllBytes(backup)), "recovering a missing primary keeps previous backup");
            store.Load();
            Require(store.RecoveryNotice == null, "later ordinary loads clear the recovery notice");
        }

        private static void BriefReader(Store store)
        {
            var state = store.Load();
            state.Tasks.Add(new TodoItem { Title = "原内容" });
            store.Save(state);
            state.Tasks[0].Title = "刚保存的内容";
            using (var reader = File.OpenRead(store.DataFile))
            {
                var release = new System.Threading.Thread(delegate() {
                    System.Threading.Thread.Sleep(25);
                    reader.Dispose();
                });
                release.Start();
                try { store.Save(state); }
                finally { release.Join(); }
            }
            Require(store.Load().Tasks.Single().Title == "刚保存的内容" &&
                Store.Read(store.DataFile + ".bak").Tasks.Single().Title == "原内容",
                "transient read lock rotates only once");
        }

        private static void BlockedFiles(Store store)
        {
            AppState state = store.Load();
            state.Tasks.Add(new TodoItem { Title = "上一份" }); store.Save(state);
            state.Tasks[0].Title = "当前"; store.Save(state);
            byte[] primary = File.ReadAllBytes(store.DataFile);
            byte[] backup = File.ReadAllBytes(store.DataFile + ".bak");
            state.Tasks[0].Title = "尚未保存";
            using (File.Open(store.DataFile, FileMode.Open, FileAccess.Read, FileShare.None))
            {
                Require(!(Expect<IOException>(() => store.Load(), "locked primary") is StoreRecoveryException),
                    "a temporary lock is not reported as corrupted data");
                Expect<IOException>(() => store.Save(state), "save to locked primary");
            }
            using (File.Open(store.DataFile + ".bak", FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Expect<IOException>(() => store.Save(state), "save with locked backup");
            }
            Require(primary.SequenceEqual(File.ReadAllBytes(store.DataFile)) &&
                    backup.SequenceEqual(File.ReadAllBytes(store.DataFile + ".bak")), "failed save retains primary and generation backup");
            state.Tasks.Add(new TodoItem { Title = "" });
            Expect<InvalidDataException>(() => store.Save(state), "invalid in-memory task");
            Require(primary.SequenceEqual(File.ReadAllBytes(store.DataFile)) && !Directory.GetFiles(store.DirectoryPath, "*.tmp").Any(),
                "invalid model leaves previous data intact and no staging files");
            state.Tasks.RemoveAt(1);
            store.Save(state);
            Require(store.Load().Tasks.Single().Title == "尚未保存", "unlocked save can be retried");
        }

        private static void ManualRecovery(Store store)
        {
            AppState valid = store.Load();
            valid.Tasks.Add(new TodoItem { Title = "从导出备份恢复" });
            string exported = Path.Combine(store.DirectoryPath, "older.dayfold");
            Store.Write(exported, valid, false);
            const string damaged = "<Dayfold";
            File.WriteAllText(store.DataFile, damaged);
            Expect<StoreRecoveryException>(() => store.Load(), "damaged primary with missing backup");
            string backup = store.DataFile + ".bak";
            File.WriteAllText(backup, "<Dayfold Version=");
            Expect<StoreRecoveryException>(() => store.Load(), "damaged primary and backup");
            string oldBackup = File.ReadAllText(backup);
            Expect<InvalidDataException>(() => store.RestoreFromBackup(backup), "unreadable manual restore source");
            using (File.Open(store.DataFile, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Expect<IOException>(() => store.RestoreFromBackup(exported), "failed atomic replacement");
                Require(File.ReadAllText(store.DataFile) == damaged, "failed recovery leaves original at its normal path");
            }
            AppState fixedState = store.RestoreFromBackup(exported);
            string archived = Directory.GetFiles(store.DirectoryPath, "planner.xml.unreadable-*").Single();
            Require(fixedState.Tasks.Single().Title == valid.Tasks[0].Title && File.ReadAllText(archived) == damaged
                && File.ReadAllText(backup) == oldBackup, "manual recovery archives damaged primary and keeps original generation backup");
            Expect<IOException>(() => store.RestoreFromBackup(exported), "manual recovery after the primary became valid");
            Require(Directory.GetFiles(store.DirectoryPath, "planner.xml.unreadable-*").Length == 1, "healthy primary is not overwritten");
        }

        private static void ConflictingDirectory(Store store)
        {
            Directory.CreateDirectory(store.DataFile);
            try
            {
                Expect<IOException>(() => store.Save(AppState.Fresh()), "directory occupying the primary path");
                Require(!File.Exists(store.DataFile + ".bak") && !Directory.GetFiles(store.DirectoryPath).Any(),
                    "failed first save neither commits a backup nor leaves staging files");
            }
            finally { Directory.Delete(store.DataFile); }
        }

        private static void DocumentLimits(Store store)
        {
            AppState valid = store.Load();
            valid.Tasks.Add(new TodoItem { Title = "本地文件", Notes = new String('&', 4096) }); store.Save(valid);
            string original = File.ReadAllText(store.DataFile);
            string future = original.Replace("Version=\"1\"", "Version=\"2\"");
            File.WriteAllText(store.DataFile, future);
            Expect<NotSupportedException>(() => store.Load(), "newer version with available old backup");
            Require(File.ReadAllText(store.DataFile) == future && !Directory.GetFiles(store.DirectoryPath, "*.unreadable-*").Any(),
                "unsupported data is never automatically downgraded");
            File.WriteAllText(store.DataFile, "<Dayfold Version=\"2\"><Lists/></Dayfold>");
            Expect<NotSupportedException>(() => store.RestoreFromBackup(store.DataFile + ".bak"), "manual restore over a newer file");
            using (var file = File.Open(store.DataFile, FileMode.Create)) file.SetLength(64L * 1024 * 1024 + 1);
            Expect<NotSupportedException>(() => store.Load(), "oversized local file");
            Require(new FileInfo(store.DataFile).Length == 64L * 1024 * 1024 + 1, "oversized primary remains untouched");
            string import = Path.Combine(store.DirectoryPath, "example.ckytodo");
            File.WriteAllText(import, original.Insert(original.IndexOf("<Dayfold", StringComparison.Ordinal), "<!DOCTYPE Dayfold>"));
            Expect<InvalidDataException>(() => Store.Read(import), "local document type declaration");
            File.WriteAllText(import, original + "<Extra/>");
            Expect<InvalidDataException>(() => Store.Read(import), "trailing second document element");
            var xml = new XmlDocument { XmlResolver = null };
            xml.LoadXml(original);
            xml.DocumentElement.RemoveChild(xml.DocumentElement.SelectSingleNode("Tasks"));
            xml.Save(import);
            Expect<InvalidDataException>(() => Store.Read(import), "missing task section must not become an empty task list");
            xml.DocumentElement.AppendChild(xml.CreateElement("Tasks"));
            xml.Save(import);
            Require(Store.Read(import).Tasks.Count == 0, "explicitly empty task list is valid");
            foreach (string section in new[] { "Lists", "Tasks", "ScheduleSources", "Options" })
            {
                var duplicate = xml.DocumentElement.AppendChild(xml.CreateElement(section));
                xml.Save(import);
                Expect<InvalidDataException>(() => Store.Read(import), "ambiguous backup section " + section);
                xml.DocumentElement.RemoveChild(duplicate);
            }
            File.WriteAllText(import, original);
            var roundtrip = Store.Read(import).Tasks.Single();
            Require(roundtrip.Title == "本地文件" && roundtrip.Notes == valid.Tasks[0].Notes,
                "current and older backup extensions use the same local schema, including escaped characters");
            xml.DocumentElement.RemoveChild(xml.DocumentElement.SelectSingleNode("Tasks"));
            xml.Save(store.DataFile);
            byte[] incomplete = File.ReadAllBytes(store.DataFile);
            Require(store.Load().Tasks.Single().Title == "本地文件" &&
                File.ReadAllBytes(Directory.GetFiles(store.DirectoryPath, "*.unreadable-*").Single()).SequenceEqual(incomplete),
                "missing task section recovers the previous generation and preserves the incomplete original");
        }

        private static void CheckPersonalizationDefaults(AppOptions o)
        {
            Require(o.Appearance == "lilac" && o.UpcomingRows == 5 && o.WidgetFontScalePercent == 0 &&
                o.EffectiveWidgetFontScalePercent == o.FontScalePercent &&
                o.ShowTodayProgress && o.ShowTaskAside && o.SidebarCounts && o.ShowTaskList && o.ShowTaskTags &&
                !o.HighlightWeekends && !o.ReduceMotion && o.WidgetCalendar && o.WidgetCategories &&
                o.WidgetPriority && !o.WidgetCompact, "personalization defaults preserve existing layouts");
        }

        private static void Personalization(Store store)
        {
            var state = AppState.Fresh();
            state.Lists.First(l => l.Id == "work").Color = "#FF92BB";
            state.Tasks.Add(new TodoItem { Title = "保留任务", Tags = "#study" });
            var o = state.Options;
            o.FontScalePercent = 130;
            o.Language = "en";
            o.WidgetRows = 6;
            CheckPersonalizationDefaults(o);
            var original = state.Copy();
            o.Appearance = " DUSK ";
            o.UpcomingRows = 8;
            o.WidgetFontScalePercent = 115;
            o.ShowTodayProgress = o.ShowTaskAside = o.SidebarCounts = o.ShowTaskList = o.ShowTaskTags = false;
            o.HighlightWeekends = o.ReduceMotion = o.WidgetCompact = true;
            o.WidgetCalendar = o.WidgetCategories = o.WidgetPriority = false;
            CheckPersonalizationDefaults(original.Options);
            store.Save(state);
            var saved = new Store(store.DirectoryPath).Load().Options;
            Require(saved.Appearance == "dusk" && saved.UpcomingRows == 8 && saved.WidgetFontScalePercent == 115 &&
                saved.EffectiveWidgetFontScalePercent == 115 && saved.FontScalePercent == 130 &&
                !saved.ShowTodayProgress && !saved.ShowTaskAside && !saved.SidebarCounts &&
                !saved.ShowTaskList && !saved.ShowTaskTags && saved.HighlightWeekends && saved.ReduceMotion &&
                !saved.WidgetCalendar && !saved.WidgetCategories && !saved.WidgetPriority && saved.WidgetCompact,
                "all personalization overrides persist after restart");
            saved.ResetPersonalization();
            CheckPersonalizationDefaults(saved);
            Require(saved.Language == "en" && saved.FontScalePercent == 130 && saved.WidgetRows == 6 &&
                saved.EffectiveWidgetFontScalePercent == 130, "reset only touches personalization");

            var xml = new XmlDocument { XmlResolver = null };
            xml.Load(store.DataFile);
            var options = xml.SelectSingleNode("/Dayfold/Options");
            Require(options.SelectSingleNode("EffectiveWidgetFontScalePercent") == null, "derived widget size is never persisted");
            var names = new[] { "Appearance", "UpcomingRows", "WidgetFontScalePercent", "ShowTodayProgress",
                "ShowTaskAside", "SidebarCounts", "ShowTaskList", "ShowTaskTags", "HighlightWeekends", "ReduceMotion",
                "WidgetCalendar", "WidgetCategories", "WidgetPriority", "WidgetCompact" };
            string backup = Path.Combine(store.DirectoryPath, "personalized.ckytodo");
            foreach (var legacy in new[] {
                new { Old = "rose", Current = "blue" },
                new { Old = " Apricot ", Current = "orange" },
                new { Old = " MINT ", Current = "dusk" }
            }) {
                options.SelectSingleNode("Appearance").InnerText = legacy.Old;
                xml.Save(backup);
                var migrated = Store.Read(backup);
                Require(migrated.Options.Appearance == legacy.Current && migrated.Options.UpcomingRows == 8 &&
                    migrated.Lists.Select(l => l.Color).SequenceEqual(state.Lists.Select(l => l.Color)) &&
                    migrated.Tasks.Single().Title == "保留任务",
                    legacy.Old + " migrates without recoloring lists or losing tasks and preferences");
                store.Save(migrated);
                var persisted = new XmlDocument { XmlResolver = null };
                persisted.Load(store.DataFile);
                Require(persisted.SelectSingleNode("/Dayfold/Options/Appearance").InnerText == legacy.Current &&
                    store.Load().Options.Appearance == legacy.Current, "persist migrated " + legacy.Current + " key");
            }
            foreach (bool missing in new[] { false, true })
            {
                foreach (string name in names)
                {
                    var node = options.SelectSingleNode(name);
                    if (missing) options.RemoveChild(node);
                    else node.InnerText = name == "UpcomingRows" ? "999999999999" : "invalid";
                }
                xml.Save(backup);
                var recovered = Store.Read(backup);
                CheckPersonalizationDefaults(recovered.Options);
                Require(recovered.Options.Language == "en" && recovered.Options.FontScalePercent == 130 &&
                    recovered.Options.WidgetRows == 6 && recovered.Tasks.Single().Title == "保留任务" &&
                    recovered.Tasks.Single().Tags == "#study", "legacy or damaged preferences preserve task and other settings");
            }

            string[] themes = { "lilac", "blue", "orange", "dusk", "mono", "arcade" };
            int[] rows = { 3, 5, 8, 10 };
            for (int i = 0; i < themes.Length; i++)
            {
                int upcoming = rows[i % rows.Length];
                o.Appearance = themes[i];
                o.UpcomingRows = upcoming;
                store.Save(state);
                var restored = store.Load();
                saved = restored.Options;
                Require(saved.Appearance == themes[i] && saved.UpcomingRows == upcoming && saved.WidgetRows == 6,
                    "valid palette and upcoming row choices survive restart independently of widget rows");
                Require(restored.Lists.First(l => l.Id == "work").Color == "#FF92BB",
                    themes[i] + " leaves the stored list color intact");
            }
            foreach (int scale in new[] { 0, 85, 100, 115, 130, 150, 110 })
            {
                o.WidgetFontScalePercent = scale;
                store.Save(state);
                saved = store.Load().Options;
                int expected = scale == 110 ? 0 : scale;
                Require(saved.WidgetFontScalePercent == expected && saved.FontScalePercent == 130 &&
                    saved.EffectiveWidgetFontScalePercent == (expected == 0 ? 130 : expected),
                    "widget can follow the application or use an independent scale");
            }
            o.UpcomingRows = 6;
            o.Appearance = "unknown";
            store.Save(state);
            saved = store.Load().Options;
            Require(saved.UpcomingRows == 5 && saved.Appearance == "lilac" && !saved.ShowTaskList && saved.ReduceMotion,
                "unsupported choices fall back individually");
        }

        private static void PreferencesRoundTrip(Store store)
        {
            var state = store.Load();
            store.Save(state);
            var legacy = new XmlDocument { XmlResolver = null };
            legacy.Load(store.DataFile);
            var node = legacy.DocumentElement.SelectSingleNode("Options");
            legacy.DocumentElement.RemoveChild(node);
            legacy.Save(store.DataFile);
            state = store.Load();
            AppOptions options = state.Options;
            CheckPersonalizationDefaults(options);
            Require(options.Language == "zh", "older backups default to Chinese");
            Require(options.FontScalePercent == 100 && options.StartView == "today" && options.TaskSort == "due" && !options.SundayFirst
                && options.CalendarCompleted && options.CalendarListDeadlines && !options.CompactRows
                && options.WidgetRows == 4 && options.WidgetWidthDip == 0 && options.WidgetHeightDip == 0
                && options.WidgetScope == "all" && !options.WidgetImportantOnly && options.WidgetListDeadlines
                && options.DefaultPriority == 0 && options.DefaultDue == "none" && options.DefaultReminder == -1
                && options.DefaultListId == "inbox" && options.RemindersEnabled && options.AllDayReminderHour == 9,
                "older backups without options preserve previous behavior");

            var configured = state.Copy();
            var custom = configured.Options;
            custom.FontScalePercent = 130;
            custom.Language = "en";
            custom.WidgetWidthDip = 397; custom.WidgetHeightDip = 335;
            custom.StartView = "calendar"; custom.TaskSort = "priority"; custom.SundayFirst = true;
            custom.CalendarCompleted = custom.CalendarListDeadlines = false; custom.CompactRows = true;
            custom.WidgetRows = 8; custom.WidgetScope = "week"; custom.WidgetImportantOnly = true;
            custom.WidgetListDeadlines = false; custom.DefaultPriority = 2; custom.DefaultDue = "tomorrow";
            custom.DefaultReminder = 15; custom.DefaultListId = "study"; custom.RemindersEnabled = false; custom.AllDayReminderHour = 18;
            Require(!Object.ReferenceEquals(custom, options) && options.FontScalePercent == 100 && options.DefaultListId == "inbox" && options.WidgetRows == 4,
                "editing a copy does not alter live preferences");
            store.Save(configured);
            options = new Store(store.DirectoryPath).Load().Options;
            Require(options.FontScalePercent == 130 && options.WidgetWidthDip == 397 && options.WidgetHeightDip == 335
                && options.StartView == "calendar" && options.TaskSort == "priority" && options.SundayFirst
                && !options.CalendarCompleted && !options.CalendarListDeadlines && options.CompactRows
                && options.WidgetRows == 8 && options.WidgetScope == "week" && options.WidgetImportantOnly && !options.WidgetListDeadlines
                && options.DefaultPriority == 2 && options.DefaultDue == "tomorrow" && options.DefaultReminder == 15
                && options.DefaultListId == "study" && !options.RemindersEnabled && options.AllDayReminderHour == 18,
                "all preference values survive a new application store");
            string exported = Path.Combine(store.DirectoryPath, "options.ckytodo");
            Store.Write(exported, configured, false);
            AppOptions exportedOptions = Store.Read(exported).Options;
            Require(options.Language == "en" && exportedOptions.Language == "en", "English survives restart and backup");
            Require(exportedOptions.FontScalePercent == 130 && exportedOptions.WidgetWidthDip == 397 && exportedOptions.WidgetHeightDip == 335
                && exportedOptions.WidgetRows == 8 && exportedOptions.DefaultReminder == 15,
                "exported backups contain preferences");
            legacy.Load(exported);
            var font = legacy.SelectSingleNode("/Dayfold/Options/FontScalePercent");
            font.ParentNode.RemoveChild(font);
            string oldSettings = Path.Combine(store.DirectoryPath, "older-options.ckytodo");
            var language = legacy.SelectSingleNode("/Dayfold/Options/Language");
            language.InnerText = "zh-Hant";
            legacy.Save(oldSettings);
            var traditional = Store.Read(oldSettings);
            Store.Write(oldSettings, traditional, false);
            Require(Store.Read(oldSettings).Options.Language == "zh-Hant", "Traditional Chinese backup round-trip");
            language.InnerText = "unsupported";
            legacy.Save(oldSettings);
            Require(Store.Read(oldSettings).Options.Language == "zh", "unknown language falls back to Chinese");
            language.ParentNode.RemoveChild(language);
            legacy.Save(oldSettings);
            AppOptions migrated = Store.Read(oldSettings).Options;
            Require(migrated.Language == "zh", "old preferences without a language default to Chinese");
            Require(migrated.FontScalePercent == 100 && migrated.StartView == "calendar" && migrated.WidgetRows == 8,
                "older backups with other settings receive standard font size without discarding preferences");
            legacy.Load(exported);
            var legacyOptions = legacy.SelectSingleNode("/Dayfold/Options");
            legacyOptions.RemoveChild(legacyOptions.SelectSingleNode("WidgetWidthDip"));
            legacyOptions.RemoveChild(legacyOptions.SelectSingleNode("WidgetHeightDip"));
            legacy.Save(oldSettings);
            migrated = Store.Read(oldSettings).Options;
            Require(migrated.WidgetWidthDip == 0 && migrated.WidgetHeightDip == 0 && migrated.FontScalePercent == 130,
                "existing font-size preference is preserved when older backups lack explicit widget dimensions");
            legacy.Load(exported);
            legacy.SelectSingleNode("/Dayfold/Options/WidgetWidthDip").InnerText = "9999999999999";
            legacy.SelectSingleNode("/Dayfold/Options/WidgetHeightDip").InnerText = "not a number";
            legacy.Save(oldSettings);
            migrated = Store.Read(oldSettings).Options;
            Require(migrated.WidgetWidthDip == 0 && migrated.WidgetHeightDip == 0 && migrated.FontScalePercent == 130,
                "invalid numeric input in optional widget fields does not reject the rest of the backup");
            custom.FontScalePercent = 120;
            custom.StartView = "unknown"; custom.TaskSort = " CREATED "; custom.WidgetScope = "invalid";
            custom.WidgetRows = -5; custom.DefaultPriority = 60; custom.DefaultDue = "invalid"; custom.DefaultReminder = 99;
            custom.AllDayReminderHour = 87; custom.DefaultListId = "missing";
            store.Save(configured);
            options = store.Load().Options;
            Require(options.FontScalePercent == 100 && options.StartView == "today" && options.TaskSort == "created" && options.WidgetScope == "all"
                && options.WidgetRows == 1 && options.DefaultPriority == 2 && options.DefaultDue == "none"
                && options.DefaultReminder == -1 && options.AllDayReminderHour == 23 && options.DefaultListId == "inbox",
                "unsupported option values normalize and missing lists fall back to inbox");
            var previous = Store.Read(store.DataFile + ".bak").Options;
            Require(previous.FontScalePercent == 130 && previous.StartView == "calendar", "automatic backups retain previous preferences");
            custom.FontScalePercent = 150;
            int[,] sizes = {
                { 220, 1400, 220, 1400 }, { 1600, 160, 1600, 160 },
                { 219, 335, 0, 335 }, { 1601, 335, 0, 335 },
                { 397, 159, 397, 0 }, { 397, 1401, 397, 0 }
            };
            for (int i = 0; i < sizes.GetLength(0); i++)
            {
                custom.WidgetWidthDip = sizes[i, 0];
                custom.WidgetHeightDip = sizes[i, 1];
                store.Save(configured);
                var read = store.Load().Options;
                Require(read.WidgetWidthDip == sizes[i, 2] && read.WidgetHeightDip == sizes[i, 3] && read.FontScalePercent == 150,
                    "each widget axis validates independently of the other axis and font size");
            }
        }

        private static void TaskDefaultsAndReminders()
        {
            var state = AppState.Fresh();
            var options = state.Options;
            DateTime now = March1.AddHours(7).AddMinutes(45);
            options.DefaultListId = "study"; options.DefaultPriority = 2; options.DefaultReminder = 30;
            var undated = state.NewTaskDraft(null, null, now);
            Require(!undated.Due.HasValue && undated.ReminderMinutes == -1 && undated.ListId == "study" && undated.Priority == 2,
                "undated task keeps its default list and priority without an unusable reminder");
            options.DefaultDue = "week";
            var draft = state.NewTaskDraft(null, null, now);
            Require(draft.Due == March1.AddDays(7) && !draft.Timed && draft.ReminderMinutes == 30 && draft.Created == now,
                "week default starts seven days from today and makes an all-day deadline");
            options.DefaultDue = "tomorrow";
            Require(state.NewTaskDraft(null, null, now).Due == March1.AddDays(1), "tomorrow default");
            options.DefaultDue = "today";
            Require(state.NewTaskDraft(null, null, now).Due == March1, "today default");
            DateTime selected = March1.AddDays(14);
            var context = state.NewTaskDraft("work", selected, now);
            Require(context.Due == selected && context.ListId == "work" && context.Priority == 2 && context.ReminderMinutes == 30,
                "explicit calendar day and list take precedence while the remaining defaults apply");
            state.RemoveList("study");
            Require(options.DefaultListId == "inbox" && state.NewTaskDraft(null, null, now).ListId == "inbox",
                "deleted default list resets to inbox");
            var allDay = new TodoItem { Title = "全天", Due = March1, ReminderMinutes = 30 };
            var timed = new TodoItem { Title = "零点", Due = March1, HasDueTime = true, ReminderMinutes = 0 };
            state.Tasks.Add(allDay); state.Tasks.Add(timed); options.AllDayReminderHour = 17;
            Require(state.PendingReminders(March1).Single() == timed, "explicit midnight remains at midnight");
            DateTime at = March1.AddHours(16).AddMinutes(30);
            Require(!state.PendingReminders(at.AddTicks(-1)).Contains(allDay) && state.PendingReminders(at).Contains(allDay),
                "custom all-day reminder hour still honors advance minutes");
            options.RemindersEnabled = false;
            Require(!state.PendingReminders(at).Any() && !allDay.ReminderSent && !timed.ReminderSent,
                "global reminder switch suppresses delivery without consuming reminders");
            options.RemindersEnabled = true;
            Require(state.PendingReminders(at).Count() == 2, "reenabling resumes pending notifications");
        }
    }
}
