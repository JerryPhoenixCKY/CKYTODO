using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Forms = System.Windows.Forms;

[assembly: AssemblyTitle("CKYTODO")]
[assembly: AssemblyProduct("CKYTODO")]
[assembly: AssemblyCompany("CKYTODO")]
[assembly: AssemblyVersion("1.25.1.0")]
[assembly: AssemblyFileVersion("1.25.1.0")]

namespace Dayfold
{
    public static class Program
    {
        [STAThread]
        public static int Main(string[] args)
        {
            Diagnostics.UseApplicationLog();
            AppDomain.CurrentDomain.UnhandledException += delegate(object sender, UnhandledExceptionEventArgs e) {
                Diagnostics.Record("process", e.ExceptionObject as Exception);
            };
            try
            {
                if (args.Contains("--migrate-startup")) return StartupLink.TryMigrate() ? 0 : 1;
                return Run(args);
            }
            catch (Exception error)
            {
                Diagnostics.Record("startup", error);
                MessageBox.Show(UiLang.Pick("CKYTODO 未能启动。\n", "CKYTODO could not start.\n") + error.GetBaseException().Message + UiLang.Pick("\n\n诊断位置：", "\n\nDiagnostics: ") + Diagnostics.LogPath,
                    "CKYTODO", MessageBoxButton.OK, MessageBoxImage.Error);
                return 1;
            }
        }

        private static int Run(string[] args)
        {
            bool first;
            bool widgetRequested = args.Contains("--widget");
            bool background = args.Contains("--background");
            using (var instance = new Mutex(true, @"Local\Dayfold.Planner.A8F13C1E", out first))
            using (var activate = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Dayfold.Show.A8F13C1E"))
            using (var revealWidget = new EventWaitHandle(false, EventResetMode.AutoReset, @"Local\Dayfold.Widget.A8F13C1E"))
            {
                if (!first)
                {
                    if (widgetRequested) revealWidget.Set();
                    else if (!background)
                    {
                        WindowActivation.GrantToRunningInstance();
                        activate.Set();
                    }
                    return 0;
                }
                try
                {
                    var ui = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
                    Forms.Application.SetUnhandledExceptionMode(Forms.UnhandledExceptionMode.ThrowException);
                    DesktopChrome.StyleWindowCaptions();
                    StartupLink.TryMigrate();
                    Accounts.Initialize(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData));
                    bool allowLegacy = (widgetRequested || background) && Accounts.AllowOfflineStartup();
                    // A login item must never unlock an account, or reveal a different person's workspace.
                    if (background && !allowLegacy) return 0;
                    Planner planner = null;
                    bool terminating = false;
                    ui.DispatcherUnhandledException += delegate(object sender, DispatcherUnhandledExceptionEventArgs e)
                    {
                        Diagnostics.Record("ui", e.Exception);
                        e.Handled = true;
                        if (terminating) return;
                        terminating = true;
                        if (planner != null) planner.AllowClose();
                        try
                        {
                            MessageBox.Show(UiLang.Pick("遇到意外错误，CKYTODO 将关闭。重新打开后可继续使用已保存的待办。\n\n诊断位置：", "CKYTODO encountered an error and will close. Reopen the app to access your saved tasks.\n\nDiagnostics: ") + Diagnostics.LogPath,
                                "CKYTODO", MessageBoxButton.OK, MessageBoxImage.Error);
                        }
                        finally { ui.Shutdown(1); }
                    };
                    var mainRequest = Listen(activate, ui.Dispatcher, delegate {
                        if (planner != null) planner.OpenFromShortcut();
                        else if (ui.MainWindow != null) ui.MainWindow.Activate();
                    });
                    var widgetRequest = Listen(revealWidget, ui.Dispatcher, delegate {
                        if (planner != null) planner.RevealDesktopWidget();
                        else if (ui.MainWindow != null) ui.MainWindow.Activate();
                    });
                    try
                    {
                        Action<bool> open = initial => {
                            Brand.CustomFont = null;
                            Personalization.Apply(new AppOptions());
                            var session = initial && allowLegacy ? Accounts.Offline() : AccountWindow.Choose();
                            if (session == null) { ui.Shutdown(); return; }
                            var store = new Store(session.DirectoryPath);
                            planner = LoadPlanner(store);
                            if (planner == null) { ui.Shutdown(1); return; }
                            Accounts.Select(session);
                            planner.Start(!initial || (!background && !widgetRequested));
                            if (initial && widgetRequested) planner.RevealDesktopWidget();
                            if (session.Sync != null) session.Sync.Queue();
                        };
                        Accounts.SwitchRequested = async delegate {
                            if (planner == null || !planner.CanSwitch) return;
                            var previous = Accounts.Current;
                            var closing = planner;
                            planner = null;
                            closing.CloseWorkspace();
                            Accounts.Select(null);
                            ui.MainWindow = null;
                            if (previous.Sync != null) await previous.Sync.CloseAsync(true);
                            if (!ui.Dispatcher.HasShutdownStarted) open(false);
                        };
                        ui.Startup += delegate { ui.Dispatcher.BeginInvoke(new Action(() => open(true))); };
                        ui.SessionEnding += delegate { if (planner != null) planner.AllowClose(); };
                        ui.Exit += delegate {
                            if (planner != null) planner.Dispose();
                            var session = Accounts.Current;
                            if (session != null && session.Sync != null) session.Sync.CloseAsync(true).GetAwaiter().GetResult();
                            Accounts.SwitchRequested = null;
                        };
                        return ui.Run();
                    }
                    finally { mainRequest.Unregister(null); widgetRequest.Unregister(null); }
                }
                finally { instance.ReleaseMutex(); }
            }
        }

        private static Planner LoadPlanner(Store store)
        {
            for (;;)
            {
                try {
                    if (!File.Exists(store.DataFile) && !File.Exists(store.DataFile + ".bak") &&
                        !Directory.Exists(store.DataFile) && !Directory.Exists(store.DataFile + ".bak")) {
                        var fresh = AppState.Fresh();
                        fresh.Options.Language = UiLang.Code;
                        store.Save(fresh);
                    }
                    return new Planner(store);
                }
                catch (StoreRecoveryException ex)
                {
                    Diagnostics.Record("data-recovery", ex);
                    if (MessageBox.Show(ex.Message + UiLang.Pick("\n\n现在选择一份已导出的备份恢复？", "\n\nChoose a backup to restore now?"),
                        UiLang.Pick("CKYTODO · 恢复待办", "CKYTODO · Restore tasks"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return null;
                    var choose = new Microsoft.Win32.OpenFileDialog { Title = UiLang.Pick("选择有效备份", "Choose a valid backup"), CheckFileExists = true,
                        Filter = UiLang.Pick("待办备份|*.ckytodo;*.dayfold;*.xml;*.bak|所有文件|*.*", "Task backups|*.ckytodo;*.dayfold;*.xml;*.bak|All files|*.*") };
                    if (choose.ShowDialog() != true) return null;
                    try { store.RestoreFromBackup(choose.FileName); }
                    catch (Exception restore)
                    {
                        Diagnostics.Record("restore", restore);
                        MessageBox.Show(restore.Message, UiLang.Pick("CKYTODO · 未能恢复", "CKYTODO · Restore failed"), MessageBoxButton.OK, MessageBoxImage.Warning);
                    }
                }
                catch (Exception ex)
                {
                    if (!(ex is IOException || ex is UnauthorizedAccessException || ex is NotSupportedException)) throw;
                    Diagnostics.Record("load", ex);
                    if (MessageBox.Show(ex.Message + UiLang.Pick("\n\n数据目录：", "\n\nData folder: ") + store.DirectoryPath + UiLang.Pick("\n重试读取？", "\nTry again?"),
                        UiLang.Pick("CKYTODO · 无法打开数据", "CKYTODO · Could not open data"), MessageBoxButton.YesNo, MessageBoxImage.Warning) != MessageBoxResult.Yes) return null;
                }
            }
        }

        private static RegisteredWaitHandle Listen(EventWaitHandle signal, Dispatcher dispatcher, Action callback)
        {
            return ThreadPool.RegisterWaitForSingleObject(signal, delegate(object sender, bool timeout)
            {
                if (!dispatcher.HasShutdownStarted) dispatcher.BeginInvoke(callback);
            }, null, Timeout.Infinite, false);
        }
    }

    public sealed class Planner : IDisposable
    {
        public AppState State { get; private set; }
        public event Action Changed;
        public Store Storage { get; private set; }
        internal LocalFonts FontLibrary { get; private set; }
        internal LocalFontChoice InterfaceFont { get; private set; }
        private MainWindow main;
        private DesktopWidget widget;
        private Forms.NotifyIcon tray;
        private Forms.ToolStripMenuItem widgetMenu;
        private DispatcherTimer timer;
        private bool exiting, editing, closeHintShown;
        internal bool IsEditingItem { get; private set; }
        private DateTime lastDay;
        private DateTime reminderRetry;
        private DateTime? nextTrashExpiry;

        readonly Func<IVoiceRecorder> createRecorder;

        public Planner(Store store) : this(store, () => new VoiceRecorder()) { }

        public Planner(Store store, Func<IVoiceRecorder> createRecorder)
        {
            this.createRecorder = createRecorder;
            Storage = store; State = store.Load();
            FontLibrary = new LocalFonts(Path.Combine(store.DirectoryPath, "Fonts"));
            SelectLanguage();
            Personalization.Apply(State.Options);
            nextTrashExpiry = State.NextTrashExpiryUtc();
            CleanTrash(DateTime.UtcNow);
        }

        void SelectLanguage()
        {
            UiLang.Select(State.Options.Language);
            if (Application.Current == null) return;
            InterfaceFont = FontLibrary.Current(UiLang.Code);
            Brand.CustomFont = InterfaceFont == null ? null : InterfaceFont.WithFallback(UiLang.Code);
        }

        internal void ApplyInterfaceFont(LocalFontChoice choice)
        {
            var font = choice == null ? null : choice.WithFallback(UiLang.Code);
            FontLibrary.Apply(UiLang.Code, choice);
            InterfaceFont = choice;
            Brand.CustomFont = font;
            Publish();
        }

        public void Start(bool showMain)
        {
            main = new MainWindow(this);
            Application.Current.MainWindow = main;
            main.Closing += MainClosing;
            tray = new Forms.NotifyIcon();
            tray.Icon = System.Drawing.Icon.ExtractAssociatedIcon(Assembly.GetExecutingAssembly().Location);
            tray.ContextMenuStrip = DesktopChrome.TrayMenu();
            tray.ContextMenuStrip.Items.Add("", null, delegate { ShowMain(); });
            tray.ContextMenuStrip.Items.Add("", null, delegate { EditTask(); });
            widgetMenu = (Forms.ToolStripMenuItem)tray.ContextMenuStrip.Items.Add("", null, delegate { SetWidget(!State.WidgetVisible); });
            tray.ContextMenuStrip.Items.Add("", null, delegate { OpenSettings(); });
            tray.ContextMenuStrip.Items.Add(new Forms.ToolStripSeparator());
            tray.ContextMenuStrip.Items.Add("", null, delegate { Exit(); });
            UpdateTrayLanguage();
            tray.DoubleClick += delegate { ShowMain(); };
            tray.BalloonTipClicked += delegate { ShowMain(); };
            tray.Visible = true;
            widget = new DesktopWidget(this);
            widget.SetVisible(State.WidgetVisible);
            widgetMenu.Checked = State.WidgetVisible;
            Changed += delegate { widget.RefreshView(); widgetMenu.Checked = State.WidgetVisible; };
            if (showMain) OpenFromShortcut();
            lastDay = DateTime.Today;
            timer = new DispatcherTimer { Interval = TimeSpan.FromSeconds(15) };
            timer.Tick += delegate { Tick(); };
            timer.Start();
            if (!string.IsNullOrEmpty(Storage.RecoveryNotice)) Notify(UiLang.Pick("已恢复备份", "Backup restored"), Storage.RecoveryNotice);
            Tick();
        }

        private void UpdateTrayLanguage()
        {
            tray.Text = UiLang.Pick("CKYTODO · 待办清单", "CKYTODO · Tasks");
            var items = tray.ContextMenuStrip.Items;
            items[0].Text = UiLang.Pick("打开 CKYTODO", "Open CKYTODO");
            items[1].Text = UiLang.Pick("新建任务", "New Task");
            widgetMenu.Text = UiLang.Pick("桌面小组件", "Desktop widget");
            items[3].Text = UiLang.Pick("设置", "Settings");
            items[5].Text = UiLang.Pick("退出 CKYTODO", "Quit CKYTODO");
        }

        private void MainClosing(object sender, CancelEventArgs e)
        {
            if (exiting || Application.Current.Dispatcher.HasShutdownStarted) return;
            e.Cancel = true;
            main.Hide();
            if (!closeHintShown)
            {
                closeHintShown = true;
                Notify(UiLang.Pick("CKYTODO 仍在后台运行", "CKYTODO is running in the background"), UiLang.Pick("双击通知区域的 CKYTODO 图标可重新打开主窗口。", "Double-click CKYTODO in the system tray to reopen the main window."));
            }
        }

        private bool Notify(string title, string message)
        {
            if (exiting || tray == null || string.IsNullOrWhiteSpace(message)) return false;
            try { tray.ShowBalloonTip(7000, title, message, Forms.ToolTipIcon.Info); return true; }
            catch (ExternalException ex) { Diagnostics.Record("notify-area", ex); }
            catch (InvalidOperationException ex) { Diagnostics.Record("notify-area", ex); }
            return false;
        }

        internal void Tick()
        {
            if (exiting) return;
            CleanTrash(DateTime.UtcNow);
            var now = DateTime.Now;
            if (lastDay != now.Date) { lastDay = now.Date; Publish(); }
            if (now < reminderRetry) return;
            var due = State.PendingReminders(now).OrderBy(t => t.Due).ToList();
            if (due.Count == 0) return;
            string text = string.Join("\n", due.Take(3).Select(t => t.Title.Length > 215 ? t.Title.Substring(0, 214) + "…" : t.Title));
            if (due.Count > 3) text += string.Format(UiLang.Pick("\n另有 {0} 项", "\n+{0} more"), due.Count - 3);
            if (text.Length > 220) text = text.Substring(0, 219) + "…";
            reminderRetry = now.AddMinutes(5);
            if (!Notify(due.Count == 1 ? UiLang.Pick("CKYTODO · 任务提醒", "CKYTODO · Task reminder") : "CKYTODO · " + due.Count + UiLang.Pick(" 项任务提醒", " task reminders"), text)) return;
            var ids = new System.Collections.Generic.HashSet<string>(due.Select(t => t.Id));
            if (Commit(s => { foreach (var t in s.Tasks.Where(t => ids.Contains(t.Id))) t.ReminderSent = true; }))
                reminderRetry = DateTime.MinValue;
        }

        private void Publish() { var changed = Changed; if (changed != null) changed(); }

        public bool MoveSidebarRow(bool workspace, string sourceId, string targetId, bool after)
        {
            if (exiting) return false;
            AppState next = State.WithSidebarMove(workspace, sourceId, targetId, after);
            return next != null && Replace(next);
        }

        internal bool MoveWidgetRow(string[] visible, string sourceKey, string targetKey, bool after)
        {
            if (exiting) return false;
            var next = State.Copy();
            return WidgetOrdering.Move(next, visible, sourceKey, targetKey, after) && Replace(next);
        }

        public bool UpdateOptions(Action<AppOptions> change)
        {
            if (change == null) throw new ArgumentNullException("change");
            if (exiting) return false;
            var previous = State.Options;
            if (!Commit(next => {
                change(next.Options);
                next.Options.Normalize(next.Lists.Select(list => list.Id));
            })) return false;
            if (State.Options.RemindersEnabled != previous.RemindersEnabled || State.Options.AllDayReminderHour != previous.AllDayReminderHour)
                reminderRetry = DateTime.MinValue;
            return true;
        }

        internal bool Commit(Action<AppState> change)
        {
            if (exiting) return false;
            var next = State.Copy();
            change(next);
            return Replace(next);
        }

        internal void CleanTrash(DateTime utcNow)
        {
            if (!nextTrashExpiry.HasValue || utcNow < nextTrashExpiry.Value || exiting) return;
            var next = State.Copy();
            if (next.PurgeExpiredTrash(utcNow) == 0) { nextTrashExpiry = next.NextTrashExpiryUtc(); return; }
            if (!Replace(next, true, true)) nextTrashExpiry = utcNow.AddMinutes(1);
        }

        internal bool DeleteCompleted(string[] ids)
        {
            if (exiting) return false;
            var next = State.Copy();
            return next.MoveToTrash(ids, DateTime.UtcNow, true) > 0 && Replace(next);
        }

        internal int ChangeTrash(string[] ids, bool permanent)
        {
            if (exiting) return 0;
            var next = State.Copy();
            int count = permanent ? next.PurgeTrash(ids) : next.RestoreFromTrash(ids, DateTime.UtcNow);
            if (count == 0) { CleanTrash(DateTime.UtcNow); return 0; }
            return Replace(next, permanent) ? count : 0;
        }

        private bool Replace(AppState next, bool permanent = false, bool background = false)
        {
            if (exiting) return false;
            try {
                bool moved = next.Trash.Count > State.Trash.Count;
                int expired = next.PurgeExpiredTrash(DateTime.UtcNow);
                if (moved) Storage.SaveTrashMove(next);
                else if (expired > 0 || permanent) Storage.SaveAfterPurge(next);
                else Storage.Save(next);
            }
            catch (Exception e) {
                if (background) Diagnostics.Record("trash-expiry", e);
                else Error(UiLang.Pick("更改未能保存", "Could not save changes"), e);
                return false;
            }
            State = next;
            var account = Accounts.Current;
            if (account != null && account.Sync != null && account.DirectoryPath == Storage.DirectoryPath)
                account.Sync.Queue();
            nextTrashExpiry = next.NextTrashExpiryUtc();
            Personalization.Apply(State.Options);
            if (UiLang.Code != State.Options.Language)
            {
                SelectLanguage();
                if (tray != null) UpdateTrayLanguage();
            }
            Publish();
            return true;
        }

        internal void Error(string title, Exception e)
        {
            Diagnostics.Record("operation", e);
            MessageBox.Show(e.Message, title, MessageBoxButton.OK, MessageBoxImage.Warning);
        }

        public void OpenFromShortcut() { OpenMain(true); }
        public void ShowMain() { OpenMain(false); }

        internal void ShowCalendarDay(DateTime day)
        {
            if (main == null || exiting) return;
            ShowMain();
            if (!editing && WindowActivation.CanNavigate(main)) main.SelectDate(day);
        }

        private void OpenMain(bool followPointer)
        {
            if (main == null || exiting) return;
            WindowActivation.Restore(main, followPointer);
        }

        public void RevealDesktopWidget()
        {
            if (widget == null || exiting) return;
            if (!State.WidgetVisible && !Commit(s => s.WidgetVisible = true)) return;
            widget.RevealOnCurrentDisplay();
        }

        public void ToggleTask(string id) { Commit(s => s.Toggle(id, DateTime.Now)); }

        internal Func<bool> ToggleWithUndo(TodoItem task)
        {
            if (exiting || editing || !State.Tasks.Contains(task)) return null;
            // A toggle can also create the next occurrence and prune the widget order.
            // Restore all three atomically, but only while this exact save is current.
            var before = State;
            var after = before.Copy();
            after.Toggle(task.Id, DateTime.Now);
            if (!Replace(after) || State != after) return null;
            return () => !exiting && !editing && State == after && Replace(before);
        }
        public void ToggleImportant(string id)
        {
            Commit(s => { var t = s.Tasks.FirstOrDefault(i => i.Id == id); if (t != null) t.Priority = t.Priority == 0 ? 1 : 0; });
        }

        public void EditTask(string id = null, string listId = null, DateTime? day = null)
        {
            OpenTaskEditor(id, listId, day, false);
        }

        internal void EditTaskAt(DateTime deadline)
        {
            OpenTaskEditor(null, null, deadline, true);
        }

        internal void CreateTaskFromMeeting(ScheduleEvent meeting)
        {
            OpenTaskEditor(null, null, meeting.Start, !meeting.AllDay, meeting);
        }

        void OpenTaskEditor(string id, string listId, DateTime? day, bool timed, ScheduleEvent meeting = null)
        {
            if (editing) { ShowMain(); return; }
            var old = State.Tasks.FirstOrDefault(t => t.Id == id);
            if (id != null && old == null) return;
            var draft = old == null ? State.NewTaskDraft(listId, day, DateTime.Now) : old.Copy();
            if (timed) draft.HasDueTime = true;
            if (meeting != null)
            {
                draft.Title = meeting.Title.Replace("\r\n", " ").Replace('\r', ' ').Replace('\n', ' ').Trim();
                draft.Notes = meeting.Location ?? "";
            }
            if (!State.Lists.Any(l => l.Id == draft.ListId)) draft.ListId = "inbox";
            ShowMain();
            editing = IsEditingItem = true;
            try
            {
                bool delete, retry = false;
                while (Editors.Task(main, State, draft, old != null, out delete, retry, OpenVoiceSettings, createRecorder))
                {
                    if (Commit(s =>
                    {
                        if (delete) { s.MoveToTrash(new[] { id }, DateTime.UtcNow, false); return; }
                        if (old == null) { s.Tasks.Add(draft); return; }
                        var current = s.Tasks.First(t => t.Id == id);
                        // The desktop widget can complete this occurrence while its editor is open.
                        draft.Done = current.Done;
                        draft.Completed = current.Completed;
                        draft.ReminderSent = current.ReminderSent && draft.Due == old.Due && draft.Timed == old.Timed && draft.ReminderMinutes == old.ReminderMinutes;
                        TaskRecurrence.Reconcile(draft, old, current);
                        s.Tasks[s.Tasks.IndexOf(current)] = draft;
                    })) return;
                    // A failed disk save leaves the user's draft available to fix or retry.
                    retry = true;
                }
            }
            finally { FinishEditing(); }
        }

        public void EditList(string id = null)
        {
            if (editing) { ShowMain(); return; }
            var old = State.Lists.FirstOrDefault(l => l.Id == id);
            if (id != null && old == null) return;
            var draft = old == null ? new TodoList { Id = Guid.NewGuid().ToString("N"), Color = Personalization.Current.Accent } : old.Copy();
            ShowMain();
            editing = IsEditingItem = true;
            try
            {
                bool delete, retry = false;
                while (Editors.List(main, State, draft, old != null, out delete, retry))
                {
                    if (Commit(s =>
                    {
                        if (delete) s.RemoveList(id);
                        else if (old == null) s.Lists.Add(draft);
                        else s.Lists[s.Lists.FindIndex(l => l.Id == id)] = draft;
                    })) return;
                    retry = true;
                }
            }
            finally { FinishEditing(); }
        }

        private void FinishEditing()
        {
            editing = IsEditingItem = false;
            if (!exiting && main != null) main.ResumeEditorRefresh();
        }

        public void SetWidget(bool visible)
        {
            if (visible != State.WidgetVisible && !Commit(s => s.WidgetVisible = visible)) return;
            if (widget != null) widget.SetVisible(visible);
        }

        public void SaveWidgetPosition(double x, double y)
        {
            if (x != State.WidgetX || y != State.WidgetY) Commit(s => { s.WidgetX = x; s.WidgetY = y; });
        }

        internal bool Restore(AppState incoming)
        {
            var existing = new System.Collections.Generic.HashSet<string>(incoming.Tasks.Concat(incoming.Trash).Select(t => t.Id));
            var lists = new System.Collections.Generic.HashSet<string>(incoming.Lists.Select(l => l.Id));
            foreach (var item in State.Trash.Where(t => !existing.Contains(t.Id))) {
                var saved = item.Copy();
                if (!lists.Contains(saved.ListId)) saved.ListId = "inbox";
                incoming.Trash.Add(saved);
            }
            if (!Replace(incoming)) return false;
            if (widget != null)
            {
                widget.RestorePosition();
                widget.SetVisible(incoming.WidgetVisible);
            }
            return true;
        }

        void OpenVoiceSettings(Window editor)
        {
            new Preferences(this, editor, true).ShowDialog();
        }

        public void OpenSettings()
        {
            ShowMain();
            if (editing) return;
            editing = true;
            try { new Preferences(this, main).ShowDialog(); }
            finally { editing = false; }
        }

        internal void AllowClose() { exiting = true; }
        internal bool CanSwitch { get { return !editing && !exiting; } }
        internal void CloseWorkspace()
        {
            Dispose();
            if (main != null) main.Close();
        }
        public void Exit() { exiting = true; Application.Current.Shutdown(); }
        public void Dispose()
        {
            exiting = true;
            if (timer != null) timer.Stop();
            if (widget != null) widget.ShutdownWidget();
            if (tray != null)
            {
                tray.Visible = false;
                var menu = tray.ContextMenuStrip;
                var icon = tray.Icon;
                tray.Dispose();
                if (menu != null) menu.Dispose();
                if (icon != null) icon.Dispose();
                tray = null;
            }
        }
    }
}
