using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Threading;
using Dayfold;

internal static class TrashFlow
{
    [STAThread]
    static int Main()
    {
        var ui = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        var store = new Store(Path.Combine(Path.GetTempPath(), "CKYTODO-Trash-" + Guid.NewGuid().ToString("N")));
        try {
            CheckExpiration(store);
            CheckSelection(store);
            Console.WriteLine("Passed Trash startup, expiry, backup, selection, pagination, recovery and purge checks.");
            return 0;
        }
        catch (Exception e) { Console.Error.WriteLine(e); return 1; }
        finally {
            ui.Shutdown();
            if (Directory.Exists(store.DirectoryPath)) Directory.Delete(store.DirectoryPath, true);
        }
    }

    static object Invoke(Planner app, string operation, object argument)
    {
        return typeof(Planner).GetMethod(operation, BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(app, new object[] { argument });
    }

    static void CheckExpiration(Store store)
    {
        var now = DateTime.UtcNow;
        var seed = AppState.Fresh();
        seed.Tasks.Add(new TodoItem { Id = "expired", Title = "old" });
        seed.Tasks.Add(new TodoItem { Id = "later", Title = "recent", ListId = "study" });
        store.Save(seed);
        seed.MoveToTrash(new[] { "expired" }, now.AddDays(-31), false);
        seed.MoveToTrash(new[] { "later" }, now.AddDays(-2), false);
        store.Save(seed);
        using (var planner = new Planner(store)) {
            Check(store.Load().Trash.Single().Id == "later", "restart purges overdue tasks without opening settings");
            Check(!Store.Read(store.DataFile + ".bak").Tasks.Any(t => t.Id == "expired"), "startup scrubs backup");
            var incoming = AppState.Fresh();
            incoming.RemoveList("study");
            Check((bool)Invoke(planner, "Restore", incoming), "restore an exported backup");
            Check(planner.State.Trash.Single().ListId == "inbox", "restore keeps local trash even when its list is missing");
            DateTime expiry = planner.State.Trash.Single().TrashExpiryUtc;
            Invoke(planner, "CleanTrash", expiry.AddTicks(-1));
            Check(store.Load().Trash.Count == 1, "do not round the deadline to midnight");
            Invoke(planner, "CleanTrash", expiry);
            Check(store.Load().Trash.Count == 0 && Store.Read(store.DataFile + ".bak").Trash.Count == 0,
                "running cleanup persists in both generations");
        }
    }

    static void CheckSelection(Store store)
    {
        var seed = AppState.Fresh();
        for (int i = 0; i < 26; i++)
            seed.Tasks.Add(new TodoItem { Id = "done" + i, Title = "课后练习 " + i, ListId = "study",
                Done = true, Due = DateTime.Today.AddDays(i), Completed = DateTime.Now,
                Steps = { new TodoStep { Title = "记录结果", Done = true } } });
        seed.Tasks.Add(new TodoItem { Id = "future", PreviousOccurrence = "done0", Due = DateTime.Today.AddDays(50), Title = "下一期" });
        seed.Lists.Single(l => l.Id == "work").Due = DateTime.Today;
        store.Save(seed);
        using (var planner = new Planner(store)) {
            var main = new MainWindow(planner);
            Show(main);
            Click(main, "已完成");
            Click(main, "批量删除");
            Check(!Find(main, "BulkMove").IsEnabled, "cannot move an empty selection");
            Click(main, "BulkSelect-done0");
            Click(main, "任务下一页");
            Click(main, "BulkSelect-done25");
            Check(Has(main, "已选 2 / 26") && planner.State.Tasks.Count(t => t.Done) == 26, "selection spans pages without reopening tasks");
            Click(main, "BulkMove");
            Check(!Find(main, "BulkAll").IsEnabled, "confirmation blocks background controls");
            Escape(main, "DeleteCancel");
            Check(Has(main, "已选 2 / 26") && planner.State.Trash.Count == 0, "Escape cancels without clearing selection");
            Click(main, "BulkMove");
            Click(main, "DeleteConfirm");
            Check(store.Load().Trash.Count == 2 && store.Load().Tasks.Count == 25, "only selected rows moved");
            var recovery = Store.Read(store.DataFile + ".bak");
            Check(recovery.Trash.Count == 2 && recovery.Trash.First().DeletedAtUtcMs == planner.State.Trash.First().DeletedAtUtcMs,
                "immediate recovery preserves deletion and expiration times");
            Click(main, "批量删除");
            Click(main, "BulkAll");
            Click(main, "BulkAll");
            Check(!Find(main, "BulkMove").IsEnabled, "deselect all");
            Click(main, "BulkAll");
            Click(main, "BulkMove");
            planner.ToggleTask("done1");
            Layout(main);
            Click(main, "DeleteConfirm");
            Check(planner.State.Trash.Count == 25 && planner.State.Tasks.All(t => !t.Done) &&
                planner.State.Tasks.Any(t => t.Id == "future") && planner.State.Lists.Single(l => l.Id == "work").Due.HasValue,
                "recheck completion after confirmation and leave subsequent occurrences and lists alone");

            var prefs = new Preferences(planner, main);
            Show(prefs);
            Click(prefs, "回收站");
            Check(Has(prefs, "还剩 30 天"), "remaining time is visible");
            Click(prefs, "下一页");
            Click(prefs, "下一页");
            Check(Has(prefs, "3 / 3"), "trash paging");
            Click(prefs, "全部还原");
            Check(Has(prefs, "回收站是空的") && store.Load().Tasks.Count(t => t.Done) == 25, "restore all pages");
            prefs.Close();
            Layout(main);
            Click(main, "批量删除");
            Click(main, "BulkAll");
            Check(Has(main, "已选 25 / 25"), "select all pages");
            Click(main, "BulkMove");
            Click(main, "DeleteConfirm");
            Check(Has(main, "还没有已完成的任务") && planner.State.Tasks.Count == 2, "empty completed page");

            prefs = new Preferences(planner, main);
            Show(prefs);
            Click(prefs, "回收站");
            var id = planner.State.Trash.First().Id;
            Click(prefs, "Restore-" + id);
            var restored = store.Load().Tasks.Single(t => t.Id == id);
            Check(restored.Done && restored.Steps.Single().Done && restored.Completed.HasValue, "single restore preserves details");
            id = planner.State.Trash.First().Id;
            Click(prefs, "Purge-" + id);
            Click(prefs, "DeleteCancel");
            Check(store.Load().Trash.Count == 24, "cancel permanent deletion");
            Click(prefs, "Purge-" + id);
            Click(prefs, "DeleteConfirm");
            Check(store.Load().Trash.Count == 23 && !Store.Read(store.DataFile + ".bak").Trash.Any(t => t.Id == id), "purge single");
            planner.UpdateOptions(o => o.Language = "zh-Hant");
            Layout(prefs);
            Check(Has(prefs, "資源回收筒") && Find(prefs, "清空資源回收筒") != null, "Traditional Chinese");
            planner.UpdateOptions(o => { o.Language = "en"; o.FontScalePercent = 150; });
            prefs.Width = 515; prefs.Height = 475; Layout(prefs);
            Click(prefs, "Empty Trash");
            Escape(prefs, "DeleteCancel");
            Check(prefs.IsVisible && planner.State.Trash.Count == 23, "Escape keeps settings open");
            Click(prefs, "Empty Trash");
            Click(prefs, "DeleteConfirm");
            Check(Has(prefs, "Trash is empty") && store.Load().Tasks.Count == 3 && store.Load().Trash.Count == 0,
                "empty all pages without touching restored or active tasks");
            prefs.Close();
            main.Close();
        }
        using (var planner = new Planner(store))
            Check(planner.State.Trash.Count == 0 && planner.State.Tasks.Count == 3, "restart keeps deletion");
    }

    static void Show(Window w)
    {
        w.WindowStartupLocation = WindowStartupLocation.Manual;
        w.Left = SystemParameters.VirtualScreenLeft - 2000;
        w.Top = SystemParameters.VirtualScreenTop - 1800;
        w.ShowInTaskbar = w.ShowActivated = false;
        w.Show();
        Layout(w);
    }
    static void Layout(Window w)
    {
        w.UpdateLayout();
        w.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { }));
        w.UpdateLayout();
    }
    static IEnumerable<DependencyObject> Walk(DependencyObject root)
    {
        for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) {
            var child = VisualTreeHelper.GetChild(root, i);
            yield return child;
            foreach (var sub in Walk(child)) yield return sub;
        }
    }
    static void Check(bool condition, string message)
    {
        if (!condition) throw new Exception(message);
    }
    static bool Has(Window w, string text)
    {
        return Walk(w).OfType<TextBlock>().Any(t => t.Text == text && t.IsVisible);
    }
    static Button Find(Window w, string key)
    {
        var button = Walk(w).OfType<Button>().FirstOrDefault(b => b.IsVisible &&
            (AutomationProperties.GetAutomationId(b) == key || AutomationProperties.GetName(b) == key || Equals(b.Content, key)));
        if (button == null) throw new Exception("Missing button " + key);
        return button;
    }
    static void Click(Window w, string key)
    {
        var button = Find(w, key);
        Check(button.IsEnabled, "Disabled button " + key);
        button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        Layout(w);
    }
    static void Escape(Window w, string key)
    {
        var args = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(w), Environment.TickCount, Key.Escape)
            { RoutedEvent = Keyboard.PreviewKeyDownEvent };
        Find(w, key).RaiseEvent(args);
        Layout(w);
        Check(args.Handled, "Escape consumed by confirmation");
    }
}
