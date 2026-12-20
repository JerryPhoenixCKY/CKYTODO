using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text;
using System.Xml;
using System.Xml.Serialization;

namespace Dayfold
{
    internal static partial class UiLang
    {
        public static string ListName(TodoList list) { return ListName(list, Code); }

        // Dictation can name a built-in list in a language other than the UI's.
        public static bool MatchesListName(TodoList list, string spoken)
        {
            return String.Equals(list.Title, spoken, StringComparison.OrdinalIgnoreCase) ||
                String.Equals(ListName(list, "en"), spoken, StringComparison.OrdinalIgnoreCase) ||
                String.Equals(ListName(list, Hant), spoken, StringComparison.OrdinalIgnoreCase);
        }

        // Both the original ID and title must match, so renamed lists stay untouched.
        static string ListName(TodoList list, string language)
        {
            if (language == "zh") return list.Title;
            bool en = language == "en";
            switch (list.Id)
            {
                case "inbox": if (list.Title == "收集箱") return en ? "Inbox" : "收集箱"; break;
                case "work": if (list.Title == "工作") return en ? "Work" : "工作"; break;
                case "study": if (list.Title == "学习") return en ? "Study" : "學習"; break;
                case "life": if (list.Title == "生活") return en ? "Life" : "生活"; break;
            }
            return list.Title;
        }
    }

    public sealed class TodoStep
    {
        public string Title { get; set; }
        public bool Done { get; set; }
        public TodoStep Copy() { return (TodoStep)MemberwiseClone(); }
    }

    public sealed class TodoList
    {
        public string Id { get; set; }
        public string Title { get; set; }
        public string Color { get; set; }
        internal static bool ValidColor(string value)
        {
            return value != null && value.Length == 7 && value[0] == '#' && value.Skip(1).All(Uri.IsHexDigit);
        }
        public DateTime? Due { get; set; }
        public bool HasDueTime { get; set; }
        [XmlIgnore] public bool Timed { get { return Due.HasValue && (HasDueTime || Due.Value.TimeOfDay != TimeSpan.Zero); } }
        public TodoList Copy() { return (TodoList)MemberwiseClone(); }
    }

    public sealed class TodoItem
    {
        public string Id { get; set; }
        public string ListId { get; set; }
        public string Title { get; set; }
        public string Notes { get; set; }
        public string Tags { get; set; }
        public string Repeat { get; set; }
        public int Priority { get; set; }
        public bool Done { get; set; }
        public DateTime? Due { get; set; }
        public bool HasDueTime { get; set; }
        [XmlIgnore] public bool Timed { get { return Due.HasValue && (HasDueTime || Due.Value.TimeOfDay != TimeSpan.Zero); } }
        public DateTime Created { get; set; }
        public DateTime? Completed { get; set; }
        internal const long TrashLifetimeMs = 30L * 24 * 60 * 60 * 1000;
        internal const long LastDeletionMs = 253402300799999L - TrashLifetimeMs;
        [DefaultValue(0L)] public long DeletedAtUtcMs { get; set; }
        [XmlIgnore] public DateTime TrashExpiryUtc
        {
            get { return DateTimeOffset.FromUnixTimeMilliseconds(DeletedAtUtcMs + TrashLifetimeMs).UtcDateTime; }
        }
        public int ReminderMinutes { get; set; }
        public bool ReminderSent { get; set; }
        public string PreviousOccurrence { get; set; }
        public int RepeatDay { get; set; }
        [DefaultValue(1)] public int RepeatInterval { get; set; }
        [DefaultValue(0)] public int RepeatWeekdays { get; set; }
        [DefaultValue(0)] public int RepeatMonthDay { get; set; }
        [DefaultValue(0)] public int RepeatOrdinal { get; set; }
        [DefaultValue(0)] public int RepeatWeekday { get; set; }
        public string RepeatUntil { get; set; }
        [DefaultValue(0)] public int RepeatCount { get; set; }
        [DefaultValue(1)] public int RepeatIndex { get; set; }
        public List<TodoStep> Steps { get; set; }

        public TodoItem()
        {
            Id = Guid.NewGuid().ToString("N");
            ListId = "inbox";
            Created = DateTime.Now;
            Title = Notes = Tags = "";
            Repeat = "none";
            RepeatInterval = RepeatIndex = 1;
            ReminderMinutes = -1;
            Steps = new List<TodoStep>();
        }

        internal TodoItem ShallowCopy() { return (TodoItem)MemberwiseClone(); }

        public TodoItem Copy()
        {
            var copy = ShallowCopy();
            copy.Steps = Steps.Select(s => s.Copy()).ToList();
            return copy;
        }

        public bool ReminderReady(DateTime now) { return ReminderReady(now, AppOptions.DefaultAllDayHour); }

        internal bool ReminderReady(DateTime now, int allDayHour)
        {
            if (DeletedAtUtcMs != 0 || Done || ReminderSent || ReminderMinutes < 0 || !Due.HasValue) return false;
            var target = Due.Value;
            if (!Timed) target = target.Date.AddHours(allDayHour);
            return target.Ticks - now.Ticks <= (long)ReminderMinutes * TimeSpan.TicksPerMinute;
        }
    }

    public sealed class ScheduleSource
    {
        public string Id { get; set; }
        public string Name { get; set; }
        public string Url { get; set; }
        public string Content { get; set; }
        public string UpdatedUtc { get; set; }
        public ScheduleSource Copy() { return (ScheduleSource)MemberwiseClone(); }
    }

    [XmlRoot("Dayfold")]
    public sealed class AppState
    {
        [XmlAttribute] public int Version { get; set; }
        public List<TodoList> Lists { get; set; }
        public List<TodoItem> Tasks { get; set; }
        public List<TodoItem> Trash { get; set; }
        public bool ShouldSerializeTrash() { return Trash.Count > 0; }
        public List<ScheduleSource> ScheduleSources { get; set; }
        public bool WidgetVisible { get; set; }
        public double WidgetX { get; set; }
        public double WidgetY { get; set; }
        private AppOptions options = new AppOptions();
        public AppOptions Options { get { return options; } set { options = value ?? new AppOptions(); } }

        public AppState()
        {
            Version = 1;
            Lists = new List<TodoList>();
            Tasks = new List<TodoItem>();
            Trash = new List<TodoItem>();
            ScheduleSources = new List<ScheduleSource>();
            WidgetVisible = true;
            WidgetX = WidgetY = double.NaN;
        }

        public static AppState Fresh()
        {
            var state = new AppState();
            state.Lists.Add(new TodoList { Id = "inbox", Title = "收集箱", Color = Brand.Accent });
            state.Lists.Add(new TodoList { Id = "work", Title = "工作", Color = Brand.Sky });
            state.Lists.Add(new TodoList { Id = "study", Title = "学习", Color = Brand.Mint });
            state.Lists.Add(new TodoList { Id = "life", Title = "生活", Color = Brand.Apricot });
            return state;
        }

        public AppState Copy() { return Copy(true); }

        private AppState Copy(bool includeTrash)
        {
            var copy = (AppState)MemberwiseClone();
            copy.Lists = Lists.Select(x => x.Copy()).ToList();
            copy.Tasks = Tasks.Select(x => x.Copy()).ToList();
            copy.Trash = includeTrash ? Trash.Select(x => x.Copy()).ToList() : new List<TodoItem>();
            copy.ScheduleSources = ScheduleSources.Select(x => x.Copy()).ToList();
            copy.Options = Options.Copy();
            return copy;
        }

        public AppState OfflineCopy() { return ExportCopy(true); }

        internal AppState ExportCopy(bool offline)
        {
            var copy = Copy(false);
            if (offline) foreach (var source in copy.ScheduleSources) source.Url = "";
            return copy;
        }

        public TodoItem NewTaskDraft(string listId, DateTime? day, DateTime now)
        {
            string targetList = listId ?? Options.DefaultListId;
            DateTime? due = day ?? Options.DueFrom(now);
            return new TodoItem {
                Created = now, ListId = Lists.Any(l => l.Id == targetList) ? targetList : "inbox",
                Due = due, Priority = Options.DefaultPriority, ReminderMinutes = due.HasValue ? Options.DefaultReminder : -1
            };
        }

        public IEnumerable<TodoItem> PendingReminders(DateTime now)
        {
            if (!Options.RemindersEnabled) return Enumerable.Empty<TodoItem>();
            return Tasks.Where(t => t.ReminderReady(now, Options.AllDayReminderHour));
        }

        internal AppState WithSidebarMove(bool workspace, string sourceId, string targetId, bool after)
        {
            if (string.IsNullOrEmpty(sourceId) || string.IsNullOrEmpty(targetId) || sourceId == targetId) return null;
            int from = workspace ? Array.IndexOf(Options.WorkspaceOrder, sourceId) : Lists.FindIndex(list => list.Id == sourceId);
            int target = workspace ? Array.IndexOf(Options.WorkspaceOrder, targetId) : Lists.FindIndex(list => list.Id == targetId);
            if (from < 0 || target < 0) return null;
            // Removing an earlier row shifts the target back one position.
            int to = target + (after ? 1 : 0) - (from < target ? 1 : 0);
            if (from == to) return null;
            var next = Copy();
            if (workspace)
            {
                var order = next.Options.WorkspaceOrder.ToList();
                order.RemoveAt(from);
                order.Insert(to, sourceId);
                next.Options.WorkspaceOrder = order.ToArray();
            }
            else
            {
                TodoList item = next.Lists[from];
                next.Lists.RemoveAt(from);
                next.Lists.Insert(to, item);
            }
            return next;
        }

        public void RemoveList(string id)
        {
            if (id == "inbox") return;
            foreach (var task in Tasks.Concat(Trash).Where(t => t.ListId == id)) task.ListId = "inbox";
            Lists.RemoveAll(l => l.Id == id);
            if (Options.DefaultListId == id) Options.DefaultListId = "inbox";
        }

        private static DateTime AsUtc(DateTime value)
        {
            return value.Kind == DateTimeKind.Local ? value.ToUniversalTime() : DateTime.SpecifyKind(value, DateTimeKind.Utc);
        }

        public int MoveToTrash(IEnumerable<string> ids, DateTime utcNow, bool completedOnly)
        {
            long deleted = new DateTimeOffset(AsUtc(utcNow)).ToUnixTimeMilliseconds();
            if (deleted <= 0 || deleted > TodoItem.LastDeletionMs) throw new ArgumentOutOfRangeException("utcNow");
            var selected = new HashSet<string>(ids);
            return Tasks.RemoveAll(task =>
            {
                if (!selected.Contains(task.Id) || (completedOnly && !task.Done)) return false;
                task.DeletedAtUtcMs = deleted;
                Trash.Add(task);
                return true;
            });
        }

        public int RestoreFromTrash(IEnumerable<string> ids, DateTime utcNow)
        {
            var now = AsUtc(utcNow);
            var selected = new HashSet<string>(ids);
            var lists = new HashSet<string>(Lists.Select(list => list.Id));
            return Trash.RemoveAll(task =>
            {
                if (!selected.Contains(task.Id) || task.TrashExpiryUtc <= now) return false;
                if (!lists.Contains(task.ListId)) task.ListId = "inbox";
                task.DeletedAtUtcMs = 0;
                Tasks.Add(task);
                return true;
            });
        }

        public int PurgeTrash(IEnumerable<string> ids)
        {
            var selected = new HashSet<string>(ids);
            return Trash.RemoveAll(task => selected.Contains(task.Id));
        }

        public int PurgeExpiredTrash(DateTime utcNow)
        {
            var now = AsUtc(utcNow);
            return Trash.RemoveAll(task => task.TrashExpiryUtc <= now);
        }

        public DateTime? NextTrashExpiryUtc()
        {
            return Trash.Min(task => (DateTime?)task.TrashExpiryUtc);
        }

        public void Toggle(string id, DateTime now)
        {
            var task = Tasks.FirstOrDefault(t => t.Id == id);
            if (task == null) return;
            task.Done = !task.Done;
            task.Completed = task.Done ? (DateTime?)now : null;
            if (!task.Done || !task.Due.HasValue || task.Repeat == "none" ||
                Tasks.Concat(Trash).Any(t => t.PreviousOccurrence == id)) return;
            DateTime next;
            int index;
            if (!TaskRecurrence.TryNext(task, task.Timed ? now : now.Date, out next, out index)) return;
            if ((task.Repeat == "monthly" || task.Repeat == "yearly") && task.RepeatDay == 0)
                task.RepeatDay = task.Due.Value.Day;
            var occurrence = task.Copy();
            occurrence.Id = Guid.NewGuid().ToString("N");
            occurrence.PreviousOccurrence = id;
            occurrence.Due = next;
            occurrence.RepeatIndex = index;
            occurrence.Created = now;
            occurrence.Completed = null;
            occurrence.Done = occurrence.ReminderSent = false;
            foreach (var step in occurrence.Steps) step.Done = false;
            Tasks.Add(occurrence);
        }

    }

    public sealed class StoreRecoveryException : IOException
    {
        internal StoreRecoveryException(string message, Exception cause) : base(message, cause) {}
    }

    public sealed class Store
    {
        private const long MaxBytes = 64L * 1024 * 1024;
        private const int MaxElements = 750000;
        private const int MaxDepth = 32;
        private static readonly XmlSerializer Format = new XmlSerializer(typeof(AppState));
        public string DirectoryPath { get; private set; }
        public string DataFile { get { return Path.Combine(DirectoryPath, "planner.xml"); } }
        bool? recoveredDamagedFile;
        public string RecoveryNotice
        {
            get
            {
                // Planner selects the language only after loading the restored file.
                if (!recoveredDamagedFile.HasValue) return null;
                return recoveredDamagedFile.Value
                    ? UiLang.Pick("已从备份恢复。原文件保存在数据文件夹内。", "Restored from backup. Your original file is in the data folder.")
                    : UiLang.Pick("已从备份恢复缺失的主数据文件。", "The missing data file was restored from backup.");
            }
        }
        public Store(string directory) { DirectoryPath = Path.GetFullPath(directory); }

        public AppState Load()
        {
            recoveredDamagedFile = null;
            Directory.CreateDirectory(DirectoryPath);
            InvalidDataException damaged = null;
            try
            {
                var primary = ReadIfPresent(DataFile);
                if (primary != null) return primary;
            }
            catch (InvalidDataException e) { damaged = e; }

            AppState backup;
            try { backup = ReadIfPresent(DataFile + ".bak"); }
            catch (InvalidDataException e)
            {
                throw new StoreRecoveryException(UiLang.Pick("自动备份也无法读取。原文件保存在 ", "The automatic backup could not be read either. Original files are in ") + DirectoryPath,
                    damaged == null ? (Exception)e : new AggregateException(damaged, e));
            }
            if (backup == null)
            {
                if (damaged != null)
                    throw new StoreRecoveryException(UiLang.Pick("本机数据文件损坏，且没有自动备份。原文件保存在 ", "Local data is damaged and no automatic backup is available. Original files are in ") + DirectoryPath, damaged);
                return AppState.Fresh();
            }
            return Restore(backup, damaged != null);
        }

        private static AppState ReadIfPresent(string path)
        {
            try { return Read(path); }
            catch (FileNotFoundException) { return null; }
        }

        public AppState RestoreFromBackup(string path)
        {
            AppState candidate = Read(path);
            Directory.CreateDirectory(DirectoryPath);
            bool damaged = false;
            try
            {
                if (ReadIfPresent(DataFile) != null)
                    throw new IOException(UiLang.Pick("主数据文件已可读取，请重新打开应用。", "Your data is readable again. Please reopen the app."));
            }
            catch (InvalidDataException) { damaged = true; }
            return Restore(candidate, damaged);
        }

        private AppState Restore(AppState validated, bool damaged)
        {
            // Replace a corrupt primary in one filesystem operation. The normal .bak stays untouched.
            string archive = damaged ? DataFile + ".unreadable-" + Guid.NewGuid().ToString("N") : null;
            WriteFile(DataFile, validated, archive, !damaged);
            recoveredDamagedFile = damaged;
            return validated;
        }

        public void Save(AppState state) { Write(DataFile, state, true); }

        internal void SaveTrashMove(AppState state)
        {
            // If the primary is lost before another edit, recovery must still know
            // when these tasks were deleted, even if the app was closed for 30 days.
            WriteFile(DataFile + ".bak", state, null, false);
            WriteFile(DataFile, state, null, false);
        }

        public void SaveAfterPurge(AppState state)
        {
            Validate(state, false);
            Directory.CreateDirectory(DirectoryPath);
            var previous = ReadIfPresent(DataFile);
            var path = DataFile + ".bak";
            AppState backup;
            try { backup = ReadIfPresent(path); }
            catch (InvalidDataException) { backup = null; }

            // A prior generation can still contain the purged task as an active item.
            // Clean it first so a failed backup write leaves the primary untouched.
            if (backup == null || previous == null) WriteFile(path, state, null, false);
            else
            {
                var removed = new HashSet<string>(previous.Trash.Select(t => t.Id));
                removed.ExceptWith(state.Tasks.Concat(state.Trash).Select(t => t.Id));
                int count = backup.Tasks.RemoveAll(t => removed.Contains(t.Id));
                count += backup.Trash.RemoveAll(t => removed.Contains(t.Id));
                if (count > 0) WriteFile(path, backup, null, false);
            }
            WriteFile(DataFile, state, null, false);
        }

        public void Export(string path, AppState state, bool offline)
        {
            var target = Path.GetFullPath(path);
            if (String.Equals(target, DataFile, StringComparison.OrdinalIgnoreCase) ||
                String.Equals(target, DataFile + ".bak", StringComparison.OrdinalIgnoreCase))
                throw new IOException(UiLang.Pick("请另选导出位置，保留当前数据文件和自动备份。",
                    "Choose a different location to keep the current data and automatic backup intact."));
            Write(target, state.ExportCopy(offline), false);
        }

        // A normal save rotates the primary over .bak. Preserve the older generation
        // before a user-initiated restore, even if it cannot currently be parsed.
        public void ArchiveBeforeRestore(AppState current)
        {
            string stamp = DateTime.Now.ToString("yyyyMMdd-HHmmss-fff", CultureInfo.InvariantCulture);
            string prefix = Path.Combine(DirectoryPath, UiLang.Pick("恢复前-", "BeforeRestore-") + stamp);
            string previous = DataFile + ".bak";
            string snapshot = prefix + ".ckytodo";
            WriteFile(snapshot, current.ExportCopy(false), null, true);
            if (!RegularFileExists(previous)) return;
            string archive = prefix + UiLang.Pick("-自动备份.bak", "-Auto.bak");
            AppState prior = null;
            try { prior = Read(previous); }
            catch (InvalidDataException) { }
            catch (NotSupportedException) { }
            if (prior != null)
            {
                var deleted = new HashSet<string>(current.Trash.Select(t => t.Id));
                if (prior.Tasks.RemoveAll(t => deleted.Contains(t.Id)) > 0 || prior.Trash.Count > 0)
                {
                    prior.Trash.Clear();
                    WriteFile(archive, prior, null, true);
                    return;
                }
            }
            using (var source = File.OpenRead(previous))
            {
                if (source.Length == new FileInfo(snapshot).Length)
                {
                    using (var copy = File.OpenRead(snapshot))
                    using (var digest = System.Security.Cryptography.SHA256.Create())
                        if (digest.ComputeHash(source).SequenceEqual(digest.ComputeHash(copy))) return;
                    source.Position = 0;
                }
                using (var output = new FileStream(archive, FileMode.CreateNew, FileAccess.Write, FileShare.None))
                {
                    source.CopyTo(output);
                    output.Flush(true);
                }
            }
        }

        public static AppState Read(string path)
        {
            // Resolve only the chosen filesystem path. The XML reader never opens a URI.
            using (var input = new FileStream(Path.GetFullPath(path), FileMode.Open, FileAccess.Read, FileShare.Read))
                return ReadStream(input);
        }

        internal static AppState ReadCloud(string xml)
        {
            using (var input = new MemoryStream(new UTF8Encoding(false, true).GetBytes(xml)))
                return ReadStream(input);
        }

        internal static string CloudDocument(AppState state)
        {
            var clean = state.Copy();
            foreach (var source in clean.ScheduleSources) source.Url = "";
            Validate(clean, false);
            using (var output = new MemoryStream()) {
                using (var writer = XmlWriter.Create(output, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true }))
                    Format.Serialize(writer, clean);
                return Encoding.UTF8.GetString(output.ToArray());
            }
        }

        static AppState ReadStream(Stream input)
        {
                try
                {
                    CheckDocument(input);
                    input.Position = 0;
                    using (var reader = XmlReader.Create(input, ReaderSettings()))
                    {
                        var state = (AppState)Format.Deserialize(reader);
                        Validate(state, true);
                        return state;
                    }
                }
                catch (XmlException e) { throw new InvalidDataException(UiLang.Pick("数据文件的 XML 不完整或格式无效。", "The data file contains incomplete or invalid XML."), e); }
                catch (InvalidOperationException e)
                {
                    Exception cause = e.GetBaseException();
                    if (cause is IOException || cause is UnauthorizedAccessException)
                        System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(cause).Throw();
                    if (cause is FormatException || cause is OverflowException || cause is XmlException)
                        throw new InvalidDataException(UiLang.Pick("数据文件中的字段格式无效。", "The data file contains an invalid field."), e);
                    throw;
                }
        }

        private static XmlReaderSettings ReaderSettings()
        {
            return new XmlReaderSettings {
                DtdProcessing = DtdProcessing.Prohibit, XmlResolver = null, MaxCharactersInDocument = MaxBytes,
                MaxCharactersFromEntities = 1024, CloseInput = false
            };
        }

        private static void CheckDocument(Stream source)
        {
            if (source.Length > MaxBytes) throw new NotSupportedException(UiLang.Pick("数据文件超出当前支持的 64 MiB 大小限制。", "The data file exceeds the 64 MiB limit."));
            using (var reader = XmlReader.Create(source, ReaderSettings()))
            {
                if (reader.MoveToContent() != XmlNodeType.Element) throw new InvalidDataException(UiLang.Pick("数据文件缺少根元素。", "The data file has no root element."));
                if (reader.LocalName != "Dayfold" || reader.NamespaceURI.Length != 0)
                    throw new NotSupportedException(UiLang.Pick("此文件不是受支持的 CKYTODO 或拾日备份。", "Choose a supported CKYTODO or Dayfold backup."));
                string version = reader.GetAttribute("Version");
                int number;
                if (version != null)
                {
                    if (!int.TryParse(version, NumberStyles.Integer, CultureInfo.InvariantCulture, out number))
                        throw new InvalidDataException(UiLang.Pick("备份版本字段无效。", "Invalid backup version."));
                    if (number != 1) throw new NotSupportedException(UiLang.Pick("当前应用无法读取版本 ", "CKYTODO cannot read version ") + number + UiLang.Pick(" 的数据。请使用兼容版本打开。", " data. Use a compatible app version."));
                }
                int elements = 0;
                bool inTrash = false, seenDeletion = false, seenId = false;
                var sections = new HashSet<string>(StringComparer.Ordinal);
                do
                {
                    // The serializer constructs a fresh ID if an old active task omits it.
                    // Deleted items must retain a stable ID across reads and backup cleanup.
                    if (inTrash && reader.NodeType == XmlNodeType.EndElement && reader.Depth == 2 &&
                        reader.Name == "TodoItem" && !seenId)
                        throw new InvalidDataException(UiLang.Pick("回收站任务缺少编号。", "Missing task ID in trash."));
                    if (reader.NodeType != XmlNodeType.Element) continue;
                    if (++elements > MaxElements || reader.Depth > MaxDepth)
                        throw new NotSupportedException(UiLang.Pick("数据文件的项目数量或层级超过当前支持的范围。", "This file contains too many items or levels."));
                    if (reader.Depth == 1 && reader.NamespaceURI.Length == 0 &&
                        (reader.LocalName == "Lists" || reader.LocalName == "Tasks" || reader.LocalName == "Trash" ||
                         reader.LocalName == "Options" || reader.LocalName == "ScheduleSources") &&
                        !sections.Add(reader.LocalName))
                        throw new InvalidDataException(UiLang.Pick("备份含有重复的数据分区：", "Duplicate section in backup: ") + reader.LocalName + UiLang.Pick("。", "."));
                    if (reader.Depth == 1) inTrash = reader.LocalName == "Trash" && reader.NamespaceURI.Length == 0;
                    if (reader.Depth == 2) seenDeletion = seenId = false;
                    if (inTrash && reader.Depth == 3 && reader.LocalName == "Id" && reader.NamespaceURI.Length == 0)
                    {
                        if (seenId) throw new InvalidDataException(UiLang.Pick("回收站任务编号重复。", "Duplicate task ID in trash."));
                        seenId = true;
                    }
                    if (reader.Depth == 3 && reader.LocalName == "DeletedAtUtcMs" && reader.NamespaceURI.Length == 0)
                    {
                        if (seenDeletion) throw new InvalidDataException(UiLang.Pick("任务含有重复的删除时间。", "Duplicate task deletion timestamp."));
                        seenDeletion = true;
                    }
                } while (reader.Read());
                if (!sections.Contains("Lists") || !sections.Contains("Tasks"))
                    throw new InvalidDataException(UiLang.Pick("备份缺少清单或任务分区。", "The backup is missing its lists or tasks section."));
            }
        }

        private static void Validate(AppState state, bool normalize)
        {
            if (state == null || state.Tasks == null || state.Trash == null || state.Lists == null)
                throw new InvalidDataException(UiLang.Pick("数据文件缺少清单或任务集合。", "The data file is missing lists or tasks."));
            if (state.Version != 1) throw new NotSupportedException(UiLang.Pick("备份版本不受支持。", "Unsupported backup version."));
            var listIds = new HashSet<string>();
            foreach (var list in state.Lists)
            {
                if (list == null || string.IsNullOrWhiteSpace(list.Id) || string.IsNullOrWhiteSpace(list.Title) || !listIds.Add(list.Id))
                    throw new InvalidDataException(UiLang.Pick("备份中的清单名称或编号无效。", "Invalid list name or ID in the backup."));
                if (normalize && !TodoList.ValidColor(list.Color)) list.Color = Brand.Accent;
            }
            if (!listIds.Contains("inbox")) throw new InvalidDataException(UiLang.Pick("备份缺少收集箱。", "The backup is missing the inbox."));
            if (state.ScheduleSources == null || state.ScheduleSources.Count > 32)
                throw new InvalidDataException(UiLang.Pick("最多可保存 32 个日程来源。", "You can save up to 32 calendar sources."));
            var sourceIds = new HashSet<string>();
            long sourceLength = 0;
            foreach (var source in state.ScheduleSources)
            {
                if (source == null || string.IsNullOrWhiteSpace(source.Id) || !sourceIds.Add(source.Id) ||
                    string.IsNullOrWhiteSpace(source.Name) || string.IsNullOrEmpty(source.Content))
                    throw new InvalidDataException(UiLang.Pick("日程来源的编号、名称或内容无效。", "Invalid calendar source ID, name or content."));
                sourceLength += source.Content.Length;
                if (source.Content.Length > 2 * 1024 * 1024 || sourceLength > 16 * 1024 * 1024)
                    throw new InvalidDataException(UiLang.Pick("日程来源内容超出大小限制。", "The calendar source exceeds the size limit."));
            }
            if (normalize) state.Options.Normalize(listIds);
            var taskIds = new HashSet<string>();
            ValidateTasks(state.Tasks, false, taskIds, listIds, normalize);
            ValidateTasks(state.Trash, true, taskIds, listIds, normalize);
            WidgetOrdering.Normalize(state);
            if (normalize && (Double.IsInfinity(state.WidgetX) || Double.IsInfinity(state.WidgetY) ||
                Math.Abs(state.WidgetX) > int.MaxValue || Math.Abs(state.WidgetY) > int.MaxValue ||
                Double.IsNaN(state.WidgetX) != Double.IsNaN(state.WidgetY)))
                state.WidgetX = state.WidgetY = double.NaN;
        }

        private static void ValidateTasks(List<TodoItem> tasks, bool inTrash, HashSet<string> taskIds,
            HashSet<string> listIds, bool normalize)
        {
            foreach (var t in tasks)
            {
                if (t == null || string.IsNullOrWhiteSpace(t.Id) || !taskIds.Add(t.Id) || string.IsNullOrWhiteSpace(t.Title))
                    throw new InvalidDataException(UiLang.Pick("备份中的任务无效。", "Invalid task in the backup."));
                if (inTrash ? t.DeletedAtUtcMs <= 0 || t.DeletedAtUtcMs > TodoItem.LastDeletionMs : t.DeletedAtUtcMs != 0)
                    throw new InvalidDataException(UiLang.Pick("任务删除时间无效。", "Invalid task deletion timestamp."));
                if (!listIds.Contains(t.ListId))
                {
                    if (normalize && inTrash) t.ListId = "inbox";
                    else throw new InvalidDataException(UiLang.Pick("备份中的任务所属清单无效。", "Invalid task list in the backup."));
                }
                if (!normalize) continue;
                t.Priority = Math.Max(0, Math.Min(t.Priority, 2));
                TaskRecurrence.Normalize(t);
                if (t.Steps == null) t.Steps = new List<TodoStep>();
                else t.Steps.RemoveAll(s => s == null || string.IsNullOrWhiteSpace(s.Title));
                t.Notes = t.Notes ?? ""; t.Tags = t.Tags ?? "";
            }
        }

        public static void Write(string path, AppState state, bool backup)
        {
            string target = Path.GetFullPath(path);
            WriteFile(target, state, backup ? target + ".bak" : null, false);
        }

        private static void WriteFile(string target, AppState state, string priorCopy, bool createOnly)
        {
            Validate(state, false);
            Directory.CreateDirectory(Path.GetDirectoryName(target));
            string temp = target + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var output = new FileStream(temp, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None))
                {
                    using (var writer = XmlWriter.Create(output, new XmlWriterSettings { Encoding = new UTF8Encoding(false), Indent = true }))
                        Format.Serialize(writer, state);
                    output.Position = 0;
                    CheckDocument(output);
                    output.Flush(true);
                }
                if (createOnly) File.Move(temp, target);
                else if (RegularFileExists(target)) ReplaceFile(temp, target, priorCopy);
                else
                {
                    // A user who has only saved once still has an independent recovery copy.
                    if (priorCopy == target + ".bak" && !RegularFileExists(priorCopy))
                    {
                        using (var original = File.OpenRead(temp))
                        using (var duplicate = new FileStream(temp + ".bak", FileMode.CreateNew, FileAccess.Write, FileShare.None))
                        {
                            original.CopyTo(duplicate);
                            duplicate.Flush(true);
                        }
                        File.Move(temp + ".bak", priorCopy);
                    }
                    File.Move(temp, target);
                }
            }
            finally
            {
                try { File.Delete(temp); File.Delete(temp + ".bak"); }
                catch (IOException) { }
                catch (UnauthorizedAccessException) { }
            }
        }

        private static void ReplaceFile(string temp, string target, string priorCopy)
        {
            // A short-lived reader can deny replacement momentarily. Only retry
            // sharing violations while the original staged write is still present.
            const int sharingViolation = unchecked((int)0x80070020);
            for (int retry = 0; ; retry++) {
                try { File.Replace(temp, target, priorCopy); return; }
                catch (IOException ex) {
                    if (ex.HResult != sharingViolation || retry >= 3 || !File.Exists(temp)) throw;
                    System.Threading.Thread.Sleep(12 << retry);
                }
            }
        }

        private static bool RegularFileExists(string path)
        {
            try
            {
                if ((File.GetAttributes(path) & FileAttributes.Directory) != 0)
                    throw new IOException(UiLang.Pick("文件位置已被文件夹占用：", "A folder already exists at this path: ") + path);
                return true;
            }
            catch (FileNotFoundException) { return false; }
        }
    }
}
