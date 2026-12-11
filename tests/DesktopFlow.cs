using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Dayfold.Tests
{
    // Drive the same modal editors, calendar, navigation and controller used by the installed app.
    internal static class DesktopFlow
    {
        static Application application;
        static Exception dialogFailure;

        [STAThread]
        static int Main()
        {
            var folder = Path.Combine(Path.GetTempPath(), "Dayfold-DesktopFlow-" + Guid.NewGuid().ToString("N"));
            var store = new Store(folder);
            var state = AppState.Fresh();
            state.WidgetVisible = false;
            store.Save(state);
            application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            try
            {
                using (var planner = new Planner(store))
                {
                    planner.Start(false);
                    var window = application.MainWindow;
                    window.WindowStartupLocation = WindowStartupLocation.Manual;
                    window.Left = -16000; window.Top = -16000;
                    planner.ShowMain();
                    window.UpdateLayout();
                    var day = DateTime.Today;
                    WithDialog(delegate { planner.EditList(); }, w => {
                        Field(w, "清单名称").Text = "日历验证清单";
                        Field(w, "截止日期").Text = day.ToString("yyyy-MM-dd");
                        Field(w, "截止时间").Text = "17:45";
                        Click(w, "明天");
                        Check(Field(w, "截止日期").Text == day.AddDays(1).ToString("yyyy-MM-dd") &&
                            Field(w, "截止时间").Text == "17:45" && AutomationProperties.GetItemStatus(Get<Button>(w, "明天")) == "已选",
                            "list date shortcut preserves time and marks the selected day");
                        Click(w, "今天");
                        Click(w, "创建清单");
                    });
                    var list = planner.State.Lists.Single(l => l.Title == "日历验证清单");
                    Check(list.Due == day.AddHours(17).AddMinutes(45), "list deadline");
                    WithDialog(delegate { planner.EditTask(null, list.Id, day); }, w => {
                        Field(w, "任务名称").Text = "独立截止的任务";
                        Field(w, "截止时间").Text = "00:00";
                        Click(w, "明天");
                        Check(Field(w, "截止时间").Text == "00:00", "task date shortcut preserves explicit midnight");
                        Click(w, "清除");
                        Check(Field(w, "截止日期").Text == "" && Field(w, "截止时间").Text == "" && !Get<Button>(w, "清除").IsEnabled,
                            "clearing removes date and time together");
                        Click(w, "今天");
                        Check(Get<Button>(w, "清除").IsEnabled && AutomationProperties.GetItemStatus(Get<Button>(w, "今天")) == "已选",
                            "choosing today restores the clear action and marks the current choice");
                        Field(w, "截止时间").Text = "00:00";
                        Field(w, "备注").Text = "可通过备注检索";
                        Field(w, "标签").Text = "#复查";
                        Get<ComboBox>(w, "重要程度").SelectedIndex = 2;
                        Get<ComboBox>(w, "重复周期").SelectedIndex = 3;
                        Click(w, "创建任务");
                    });
                    var task = planner.State.Tasks.Single();
                    Check(task.Timed && task.Due == day && task.ListId == list.Id && task.Priority == 2, "task editor");
                    Click(window, "日历");
                    window.UpdateLayout();
                    var labels = Descendants(window).OfType<TextBlock>().Select(t => t.Text).ToList();
                    Check(labels.Any(t => t.Contains("00:00")) && labels.Any(t => t.Contains("17:45")), "both deadlines on the daily agenda");
                    Check(labels.Contains(list.Title) && labels.Contains(task.Title), "both titles on calendar");
                    Click(window, "下个月"); Click(window, "回到今天");
                    Click(window, "重要任务");
                    Field(window, "搜索任务、清单或标签").Text = "#复查";
                    window.UpdateLayout();
                    Check(Descendants(window).OfType<TextBlock>().Any(t => t.Text == task.Title), "tag search");
                    Click(window, "清空搜索");
                    DateTime? completedWhileEditing = null;
                    WithDialog(delegate { planner.EditTask(task.Id); }, w => {
                        Field(w, "备注").Text = "编辑时通过小组件完成";
                        planner.ToggleTask(task.Id);
                        var liveTask = planner.State.Tasks.Single(t => t.Id == task.Id);
                        completedWhileEditing = liveTask.Completed;
                        Check(liveTask.Done && completedWhileEditing.HasValue && liveTask.RepeatDay == day.Day, "monthly completion while editor remains open");
                        Click(w, "保存更改");
                    });
                    Click(window, "已完成");
                    var persisted = store.Load();
                    var saved = persisted.Tasks.Single(t => t.Id == task.Id);
                    var occurrence = persisted.Tasks.Single(t => t.PreviousOccurrence == task.Id);
                    Check(saved.Done && saved.Completed == completedWhileEditing && saved.RepeatDay == day.Day && saved.Notes == "编辑时通过小组件完成",
                        "saving a stale draft preserves the concurrent completion, its timestamp, recurrence anchor and edited notes");
                    Check(!occurrence.Done && occurrence.RepeatDay == day.Day && occurrence.Due == day.AddMonths(1) && planner.State.Tasks.Count == 2,
                        "exactly one next monthly occurrence persisted");
                    SaveRetryKeepsDraft(planner, store, task.Id);
                    WithDialog(delegate { planner.EditTask(task.Id); }, w => {
                        Check(Field(w, "截止时间").Text == "00:00", "explicit midnight reopened");
                        Field(w, "任务名称").Text = "取消的修改";
                        w.DialogResult = false;
                    });
                    Check(planner.State.Tasks.Any(t => t.Title == task.Title), "cancel keeps data");
                    WithDialog(delegate { planner.OpenSettings(); }, w => {
                        Check(w.Title == "CKYTODO 设置", "settings accessible");
                        Click(w, "完成");
                    });
                    window.Close();
                    Check(!window.IsVisible, "close to tray");
                    planner.SetWidget(false);
                    planner.RevealDesktopWidget();
                    Check(!window.IsVisible && store.Load().WidgetVisible, "widget shortcut restores the widget without opening the main window");
                    planner.SetWidget(false);
                    window.WindowState = WindowState.Minimized;
                    planner.OpenFromShortcut();
                    Check(window.IsVisible && window.WindowState != WindowState.Minimized, "shortcut reopens and restores minimized window");
                    Console.WriteLine("PASS  Real desktop editors, calendar, search, concurrent completion, locked-file save retry, settings, tray lifecycle");
                }
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
            finally
            {
                application.Shutdown();
                foreach (string f in Directory.GetFiles(folder)) File.Delete(f);
                Directory.Delete(folder);
            }
        }

        static void SaveRetryKeepsDraft(Planner planner, Store store, string taskId)
        {
            const string draftNotes = "保存失败后仍保留的输入";
            string originalNotes = planner.State.Tasks.Single(t => t.Id == taskId).Notes;
            uint uiThread = GetCurrentThreadId();
            uint processId;
            using (var self = Process.GetCurrentProcess()) processId = (uint)self.Id;
            bool acknowledged = false, retried = false;
            Window original = null;
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(50) };
            using (var fileLock = new FileStream(store.DataFile, FileMode.Open, FileAccess.Read, FileShare.None))
            using (var finished = new ManualResetEvent(false))
            {
                // The UI thread can enter a native modal message loop. Bound the whole
                // test even if a platform fails to dispatch our WPF timer in that loop.
                var observer = new Thread(delegate() {
                    if (!finished.WaitOne(TimeSpan.FromSeconds(20))) {
                        Console.Error.WriteLine("Save retry timed out in the isolated DesktopFlow test process.");
                        Environment.Exit(2);
                    }
                }) { IsBackground = true };
                timer.Tick += delegate {
                    if (original == null) return;
                    if (!acknowledged)
                    {
                        EnumThreadWindows(uiThread, delegate(IntPtr handle, IntPtr ignored) {
                            uint owner;
                            if (GetWindowThreadProcessId(handle, out owner) != uiThread || owner != processId || !IsWindowVisible(handle)) return true;
                            var name = new StringBuilder(128);
                            if (GetClassName(handle, name, name.Capacity) == 0 || name.ToString() != "#32770") return true;
                            if (GetWindowText(handle, name, name.Capacity) == 0 || name.ToString() != "更改未能保存") return true;
                            // End this known modal on its own UI thread. Its button tree varies
                            // across Windows versions, and no input is sent to the desktop.
                            if (EndDialog(handle, new IntPtr(1))) acknowledged = true;
                            return false;
                        }, IntPtr.Zero);
                    }
                    var retry = application.Windows.Cast<Window>().FirstOrDefault(w => w != original && w != application.MainWindow && w.IsVisible && w.Title == original.Title);
                    if (retry == null) return;
                    timer.Stop();
                    try
                    {
                        Check(Field(retry, "备注").Text == draftNotes, "reopened editor retains unsaved input");
                        Check(planner.State.Tasks.Single(t => t.Id == taskId).Notes == originalNotes, "failed save did not publish draft");
                        fileLock.Dispose();
                        Check(store.Load().Tasks.Single(t => t.Id == taskId).Notes == originalNotes, "failed save left the persisted task intact");
                        retried = true;
                        Click(retry, "保存更改");
                    }
                    catch (Exception error) { dialogFailure = error; if (retry.IsVisible) retry.DialogResult = false; }
                };
                observer.Start(); timer.Start();
                try
                {
                    WithDialog(delegate { planner.EditTask(taskId); }, w => {
                        original = w; Field(w, "备注").Text = draftNotes; Click(w, "保存更改");
                    });
                }
                finally { timer.Stop(); finished.Set(); observer.Join(); }
            }
            Check(acknowledged && retried && store.Load().Tasks.Single(t => t.Id == taskId).Notes == draftNotes && planner.State.Tasks.Count == 2,
                "retry persisted the original draft without duplicating the task");
        }

        delegate bool ThreadWindowCallback(IntPtr handle, IntPtr argument);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern bool EnumThreadWindows(uint thread, ThreadWindowCallback callback, IntPtr argument);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle, out uint process);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr handle, StringBuilder name, int length);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr handle, StringBuilder text, int length);
        [DllImport("user32.dll")] static extern bool EndDialog(IntPtr handle, IntPtr result);

        static void WithDialog(Action open, Action<Window> act)
        {
            dialogFailure = null;
            application.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate {
                var dialog = application.Windows.Cast<Window>().Single(w => w != application.MainWindow && w.IsVisible);
                try
                {
                    dialog.UpdateLayout();
                    act(dialog);
                    if (dialog.IsVisible) throw new Exception("Dialog did not close after submission: " + dialog.Title);
                }
                catch (Exception ex) { dialogFailure = ex; if (dialog.IsVisible) dialog.DialogResult = false; }
            }));
            open();
            if (dialogFailure != null) throw new Exception("Modal editor flow failed", dialogFailure);
        }

        static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                yield return child;
                foreach (var nested in Descendants(child)) yield return nested;
            }
        }
        static TextBox Field(Window w, string name) { return Get<TextBox>(w, name); }
        static T Get<T>(Window w, string name) where T : Control
        {
            w.UpdateLayout();
            var element = Descendants(w).OfType<T>().FirstOrDefault(c => AutomationProperties.GetName(c) == name ||
                (c is Button && Equals(((Button)(Control)c).Content, name)));
            if (element == null) throw new Exception("Missing control: " + name);
            return element;
        }
        static void Click(Window w, string name)
        {
            var b = Get<Button>(w, name);
            b.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            w.UpdateLayout();
        }
        static void Check(bool ok, string subject) { if (!ok) throw new Exception("Failed: " + subject); }
    }
}
