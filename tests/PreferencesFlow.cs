using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Media;
using System.Windows.Threading;

namespace Dayfold.Tests
{
    internal static class PreferencesFlow
    {
        private static Application application;
        private static Window owner;

        [STAThread]
        private static int Main()
        {
            string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "CKYTODO-Preferences-" + Guid.NewGuid().ToString("N"))).FullName;
            string original = Path.Combine(root, "original"), restored = Path.Combine(root, "restored");
            string export = Path.Combine(root, "preferences.ckytodo");
            application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            try
            {
                owner = new Window { Title = "PreferencesFlow", Width = 100, Height = 100, Left = -16000, Top = -16000,
                    ShowInTaskbar = false, ShowActivated = false };
                owner.Show();
                var store = new Store(original);
                var seed = AppState.Fresh();
                seed.WidgetVisible = false;
                store.Save(seed);
                CheckLanguage(store);
                using (var planner = new Planner(store))
                {
                    Settings(planner, w => Configure(w, store));
                    CheckSelectedProfile(store.Load().Options);
                    AddTask(planner, "按偏好创建", null, null, "学习", "紧急", DateTime.Today.AddDays(1), "提前 15 分钟");
                    // Use the same portable backup writer/reader as the settings page without
                    // opening a shell file picker or registering this test file in Windows Recent.
                    store.Export(export, planner.State, false);
                    var item = planner.State.Tasks.Single(t => t.Title == "按偏好创建");
                    Require(planner.UpdateOptions(o => o.WidgetOrder = new[] { "task:" + item.Id }), "save manual widget order");
                    Settings(planner, w =>
                    {
                        ChangeFontScale(w, 130);
                        Tab(w, "桌面与启动");
                        const string reset = "恢复按截止时间排序";
                        Require(Find<Button>(w, reset).IsEnabled, "manual order can be reset");
                        Click(w, reset);
                        var options = store.Load().Options;
                        Require(!Find<Button>(w, reset).IsEnabled && options.WidgetOrder.Length == 0 &&
                            options.WidgetRows == 7 && options.WidgetScope == "week", "only the widget order was reset");
                        Selected(w, "小组件宽度", "360 DIP"); Selected(w, "小组件高度", "420 DIP");
                        Select(w, "小组件宽度", "自动");
                        Require(store.Load().Options.WidgetWidthDip == 0 && planner.State.Options.WidgetHeightDip == 420
                            && planner.State.Options.FontScalePercent == 130, "resetting one widget axis preserves the other axis and font");
                        Tab(w, "任务与提醒");
                        Select(w, "默认清单", "工作");
                        Select(w, "默认重要程度", "普通");
                        Select(w, "默认截止日期", "不设日期");
                    });
                    // A drag can yield dimensions that are not present in the preset list.
                    Require(planner.UpdateOptions(o => { o.WidgetWidthDip = 397; o.WidgetHeightDip = 335; }),
                        "store non-preset widget dimensions");
                }
                using (var reopened = new Planner(new Store(original)))
                {
                    Settings(reopened, w =>
                    {
                        CheckFontScale(w, 130);
                        Tab(w, "桌面与启动");
                        Require(!Find<Button>(w, "恢复按截止时间排序").IsEnabled, "automatic order survives restart");
                        Selected(w, "小组件宽度", "397 DIP"); Selected(w, "小组件高度", "335 DIP");
                        Select(w, "小组件高度", "自动");
                        Require(reopened.State.Options.WidgetWidthDip == 397 && reopened.Storage.Load().Options.WidgetHeightDip == 0,
                            "height can return to automatic with custom width preserved");
                        Tab(w, "任务与提醒");
                        Selected(w, "默认清单", "工作"); Selected(w, "默认截止日期", "不设日期");
                        Selected(w, "默认重要程度", "普通"); Selected(w, "默认提醒", "提前 15 分钟");
                        Require(Find<CheckBox>(w, "启用任务提醒").IsChecked == false, "global reminder state after restart");
                        Tab(w, "工作区"); Selected(w, "启动时打开", "日历");
                    });
                    AddTask(reopened, "无日期任务", null, null, "工作", "普通", null, "不提醒");
                    var last = reopened.Storage.Load().Tasks.Single(x => x.Title == "无日期任务");
                    Require(last.ListId == "work" && last.Priority == 0 && !last.Due.HasValue && last.ReminderMinutes == -1,
                        "new task writes the changed defaults");
                    Modal("新建任务 · CKYTODO", () => reopened.EditTask(), w =>
                    {
                        var field = Find<TextBox>(w, "截止日期");
                        field.Text = DateTime.Today.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                        Selected(w, "提醒", "提前 15 分钟");
                        Select(w, "提醒", "不提醒");
                        field.Clear();
                        field.Text = DateTime.Today.AddDays(2).ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
                        Selected(w, "提醒", "不提醒");
                        Find<TextBox>(w, "任务名称").Text = "自选提醒";
                        Click(w, "创建任务");
                    });
                    Require(reopened.Storage.Load().Tasks.Single(x => x.Title == "自选提醒").ReminderMinutes == -1,
                        "an explicit reminder choice survives date changes");
                }
                var recovered = new Store(restored);
                recovered.RestoreFromBackup(export);
                using (var planner = new Planner(recovered))
                {
                    CheckSelectedProfile(planner.State.Options);
                    var saved = planner.State.Tasks.Single();
                    Require(saved.Title == "按偏好创建" && saved.ListId == "study" && saved.Priority == 2 && saved.ReminderMinutes == 15,
                        "backup restores tasks and preferences together");
                    Settings(planner, w =>
                    {
                        CheckFontScale(w, 115);
                        Tab(w, "任务与提醒"); Selected(w, "默认清单", "学习"); Selected(w, "默认截止日期", "明天");
                        Tab(w, "桌面与启动"); Selected(w, "最多显示事项", "7 项");
                        Selected(w, "小组件宽度", "360 DIP"); Selected(w, "小组件高度", "420 DIP");
                    });
                    var explicitDate = DateTime.Today.AddDays(12);
                    AddTask(planner, "选中日新建", "life", explicitDate, "生活", "紧急", explicitDate, "提前 15 分钟");
                    var explicitTask = recovered.Load().Tasks.Single(x => x.Title == "选中日新建");
                    Require(explicitTask.ListId == "life" && explicitTask.Due == explicitDate, "explicit list and calendar date override defaults");
                }
                Console.WriteLine("PASS  Five settings pages, narrow layout, accent and widget options, scoped reset, live saves, restart, backup round-trip and task defaults");
                return 0;
            }
            catch (Exception error) { Console.Error.WriteLine(error); return 1; }
            finally
            {
                if (owner != null) owner.Close();
                application.Shutdown();
                foreach (var directory in new[] { original, restored, root })
                    if (Directory.Exists(directory))
                    {
                        foreach (string f in Directory.GetFiles(directory)) File.Delete(f);
                        Directory.Delete(directory);
                    }
            }
        }

        private static void CheckLanguage(Store store)
        {
            using (var planner = new Planner(store))
            {
                var dialog = new Preferences(planner, owner);
                Modal("CKYTODO 设置", () => dialog.ShowDialog(), w =>
                {
                    ChangeFontScale(w, 150);
                    w.Width = 510;
                    Click(w, "English");
                    Require(w.Title == "CKYTODO Settings" && store.Load().Options.Language == "en", "switch the open settings window");
                    Selected(w, "Text size", "150%");
                    Require(AutomationProperties.GetItemStatus(Find<Button>(w, "English")) == "Selected", "English visibly selected");
                    Require(Find<ComboBox>(w, "Settings page").IsVisible, "narrow settings use compact navigation");
                    Select(w, "Settings page", "Tasks & alerts");
                    Selected(w, "Default list", "Inbox");
                    Selected(w, "Default priority", "Normal");
                    Select(w, "Settings page", "Desktop");
                    Selected(w, "Widget width", "Auto");
                    Select(w, "Settings page", "Data & font");
                    Find<Button>(w, "Export backup");
                    Select(w, "Settings page", "Personalize");
                    Click(w, "Mint");
                    Require(AutomationProperties.GetItemStatus(Find<Button>(w, "Mint")) == "Selected" &&
                        Find<Button>(w, "Done").Background.ToString() == "#FF62D9B9", "accent applies to the open dialog at 150%");
                    Select(w, "Widget text size", "85%");
                    Select(w, "Upcoming deadlines", "10 items");
                    Toggle(w, "Show calendar and deadlines panel", false);
                    Require(!Find<ComboBox>(w, "Upcoming deadlines").IsEnabled, "hidden preview disables its row limit");
                    Toggle(w, "Show dot calendar", false);
                    Toggle(w, "Compact widget rows", true);
                    Toggle(w, "Reduce motion", true);
                    Select(w, "Settings page", "Workspace");
                    Select(w, "Calendar view", "Week");
                    Click(w, "Done");
                });
            }
            using (var reopened = new Planner(store))
            {
                Require(reopened.State.Lists.First(l => l.Id == "inbox").Title == "收集箱", "localization leaves list data unchanged");
                var window = new Preferences(reopened, owner);
                Modal("CKYTODO Settings", () => window.ShowDialog(), w =>
                {
                    Selected(w, "Text size", "150%");
                    Click(w, "简体中文");
                    Require(w.Title == "CKYTODO 设置" && reopened.Storage.Load().Options.Language == "zh", "return to Chinese after restart");
                    Selected(w, "日历视图", "周");
                    Tab(w, "个性化");
                    Require(AutomationProperties.GetItemStatus(Find<Button>(w, "薄荷绿")) == "已选择", "localized accent survives restart");
                    Selected(w, "小组件字体大小", "85%");
                    Selected(w, "即将截止最多显示", "10 项");
                    Require(!Find<ComboBox>(w, "即将截止最多显示").IsEnabled && !reopened.State.Options.WidgetCalendar &&
                        reopened.State.Options.WidgetCompact && reopened.State.Options.ReduceMotion, "persist independent toggles");
                    Click(w, "仅重置本页设置");
                    Selected(w, "小组件字体大小", "跟随主应用");
                    Selected(w, "即将截止最多显示", "5 项");
                    var defaults = store.Load().Options;
                    Require(defaults.WidgetCalendar && !defaults.WidgetCompact && !defaults.ReduceMotion && defaults.Appearance == "lilac" &&
                        defaults.CalendarView == "week" && defaults.FontScalePercent == 150 && defaults.Language == "zh" &&
                        Find<ComboBox>(w, "即将截止最多显示").IsEnabled, "reset only this page");
                    Toggle(w, "显示任务标签", false);
                    Click(w, "仅重置本页设置");
                    Require(Find<CheckBox>(w, "显示任务标签").IsChecked == true, "refresh controls even if accent unchanged");
                    Tab(w, "工作区");
                    Select(w, "日历视图", "月");
                    ChangeFontScale(w, 100);
                    Click(w, "完成");
                });
            }
        }

        private static void Configure(Window w, Store store)
        {
            Tab(w, "工作区"); Selected(w, "启动时打开", "今天");
            CheckFontScale(w, 100);
            ChangeFontScale(w, 150);
            var zoom = Find<ComboBox>(w, "字体大小");
            zoom.BringIntoView();
            w.UpdateLayout();
            var scroller = Walk(w).OfType<ScrollViewer>().Single(s => s.Content is StackPanel);
            Rect field = zoom.TransformToAncestor(scroller).TransformBounds(new Rect(zoom.RenderSize));
            Require(zoom.IsEnabled && field.Left >= -1 && field.Right <= scroller.ActualWidth + 1 &&
                field.Top >= -1 && field.Bottom <= scroller.ActualHeight + 1, "font selector reachable at 150 percent");
            zoom.IsDropDownOpen = true;
            try
            {
                w.Dispatcher.Invoke(DispatcherPriority.ContextIdle, new Action(delegate { }));
                var popup = (Popup)zoom.Template.FindName("PART_Popup", zoom);
                var surface = (FrameworkElement)popup.Child;
                Require(PresentationSource.FromVisual(surface) != null &&
                    Math.Abs(surface.ActualWidth - zoom.ActualWidth) < 2, "open popup follows selector width");
                Require(Walk(surface).OfType<TextBlock>().Any(x => x.Text == "150%"), "option text rendered inside popup");
            }
            finally { zoom.IsDropDownOpen = false; }
            Require(Find<Button>(w, "完成").Effect == null, "button text renders directly on its opaque surface");
            ChangeFontScale(w, 85);
            ChangeFontScale(w, 100);
            Require(store.Load().Options.FontScalePercent == 100, "reverting the scale also persists");
            ChangeFontScale(w, 115);
            Select(w, "启动时打开", "日历"); Select(w, "默认任务排序", "重要程度");
            Select(w, "每周第一天", "星期日"); Toggle(w, "紧凑任务行", true);
            Toggle(w, "在日历显示已完成任务", false); Toggle(w, "在日历显示清单截止日期", false);
            Require(store.Load().Options.StartView == "calendar" && !store.Load().Options.CalendarCompleted,
                "workspace settings stored before leaving page");
            Tab(w, "任务与提醒");
            Select(w, "默认清单", "学习"); Select(w, "默认重要程度", "紧急");
            Select(w, "默认截止日期", "明天"); Select(w, "默认提醒", "提前 15 分钟");
            Select(w, "全天任务提醒基准", "14:00"); Toggle(w, "启用任务提醒", false);
            Tab(w, "桌面与启动");
            // The startup switch represents a real Windows setting; only verify it is available.
            Find<CheckBox>(w, "登录 Windows 时在后台启动");
            Require(Find<CheckBox>(w, "显示桌面小组件").IsChecked == false, "isolated widget stays off");
            Selected(w, "小组件宽度", "自动"); Selected(w, "小组件高度", "自动");
            Select(w, "小组件宽度", "360 DIP"); Select(w, "小组件高度", "420 DIP");
            var sized = store.Load().Options;
            Require(sized.WidgetWidthDip == 360 && sized.WidgetHeightDip == 420 && sized.FontScalePercent == 115,
                "choosing widget dimensions leaves the current font size unchanged");
            Select(w, "最多显示事项", "7 项"); Select(w, "显示日期范围", "接下来 7 天");
            Toggle(w, "仅显示重要和紧急任务", true); Toggle(w, "显示清单截止日期", false);
            Tab(w, "数据与字体");
            foreach (string action in new[] { "导出备份", "恢复备份", "数据文件夹", "导入乐米像素体" })
                Require(Find<Button>(w, action).IsEnabled, "available data action " + action);
            Tab(w, "工作区"); Selected(w, "每周第一天", "星期日"); Selected(w, "默认任务排序", "重要程度");
            Require(Find<CheckBox>(w, "紧凑任务行").IsChecked == true, "toggle state after rebuilding the page");
            Tab(w, "桌面与启动"); Selected(w, "显示日期范围", "接下来 7 天");
            w.Width = 350; w.Height = 380; w.UpdateLayout();
            Select(w, "设置页面", "任务与提醒");
            var scroll = Walk(w).OfType<ScrollViewer>().First(s => s.Content is StackPanel && s.ScrollableHeight > 0);
            Require(scroll.ActualHeight > 140, "compact navigation leaves room for settings");
            scroll.ScrollToEnd(); w.UpdateLayout();
            var last = Find<ComboBox>(w, "全天任务提醒基准");
            Require(Grid.GetRow(last) == 1, "narrow preference rows place the value below its label");
            last.BringIntoView();
            w.UpdateLayout();
            var position = last.TranslatePoint(new Point(0, 0), scroll);
            Require(position.Y >= -1 && position.Y + last.ActualHeight <= scroll.ActualHeight + 1, "last control reachable in narrow layout");
            Selected(w, "全天任务提醒基准", "14:00");
            Require(!String.IsNullOrWhiteSpace(Find<TextBlock>(w, "设置状态").Text), "saved feedback");
        }

        private static void CheckSelectedProfile(AppOptions o)
        {
            Require(o.WidgetWidthDip == 360 && o.WidgetHeightDip == 420 && o.FontScalePercent == 115 &&
                o.StartView == "calendar" && o.TaskSort == "priority" && o.SundayFirst && o.CompactRows &&
                !o.CalendarCompleted && !o.CalendarListDeadlines && o.WidgetRows == 7 && o.WidgetScope == "week" &&
                o.WidgetImportantOnly && !o.WidgetListDeadlines && o.DefaultListId == "study" && o.DefaultPriority == 2 &&
                o.DefaultDue == "tomorrow" && o.DefaultReminder == 15 && !o.RemindersEnabled && o.AllDayReminderHour == 14,
                "full settings profile in persisted data");
        }

        private static void Settings(Planner planner, Action<Window> edit)
        {
            var dialog = new Preferences(planner, owner);
            Modal("CKYTODO 设置", () => dialog.ShowDialog(), w => { edit(w); Click(w, "完成"); });
        }

        private static void CheckFontScale(Window w, int percent)
        {
            Selected(w, "字体大小", percent.ToString(CultureInfo.InvariantCulture) + "%");
            var transform = ((FrameworkElement)w.Content).LayoutTransform.Value;
            double expected = percent / 100.0;
            Require(Math.Abs(transform.M11 - expected) < .001 && Math.Abs(transform.M22 - expected) < .001,
                "settings content layout scale " + percent + "%");
        }

        private static void ChangeFontScale(Window w, int percent)
        {
            Select(w, "字体大小", percent.ToString(CultureInfo.InvariantCulture) + "%");
            CheckFontScale(w, percent);
        }

        private static void AddTask(Planner planner, string title, string listId, DateTime? day, string list, string priority,
            DateTime? expectedDue, string reminder)
        {
            Modal("新建任务 · CKYTODO", () => planner.EditTask(null, listId, day), w =>
            {
                Selected(w, "所属清单", list); Selected(w, "重要程度", priority); Selected(w, "提醒", reminder);
                string expected = expectedDue.HasValue ? expectedDue.Value.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture) : "";
                Require(Find<TextBox>(w, "截止日期").Text == expected, "expected date " + expected + " for " + title);
                Find<TextBox>(w, "任务名称").Text = title;
                Click(w, "创建任务");
            });
        }

        private static void Modal(string title, Action show, Action<Window> inspect)
        {
            Exception failure = null;
            application.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate
            {
                var w = application.Windows.Cast<Window>().SingleOrDefault(x => x.IsVisible && x != owner && x.Title == title);
                try
                {
                    Require(w != null, "expected modal " + title);
                    w.Left = -16000; w.Top = -16000; w.UpdateLayout();
                    inspect(w);
                    Require(!w.IsVisible, "dialog should close after submission: " + title);
                }
                catch (Exception error)
                {
                    failure = error;
                    // Close only the test application's modal to allow a useful failure diagnostic.
                    foreach (var modal in application.Windows.Cast<Window>().Where(x => x != owner && x.IsVisible).ToArray()) {
                        modal.Close();
                        if (!modal.IsVisible) continue;
                        modal.UpdateLayout();
                        var discard = Walk(modal).OfType<Button>().FirstOrDefault(b => AutomationProperties.GetAutomationId(b) == "DiscardConfirm");
                        if (discard != null) discard.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                    }
                }
            }));
            show();
            if (failure != null) throw new InvalidOperationException(title, failure);
        }

        private static void Tab(Window w, string name)
        {
            Click(w, name);
            Require(AutomationProperties.GetItemStatus(Find<Button>(w, name)) == "当前页", "selected page " + name);
        }

        private static void Select(Window w, string label, string item)
        {
            var box = Find<ComboBox>(w, label);
            Require(box.Items.Contains(item), label + " option " + item);
            box.SelectedItem = item;
            w.UpdateLayout();
            Selected(w, label, item);
        }

        private static void Selected(Window w, string label, string expected)
        {
            object actual = Find<ComboBox>(w, label).SelectedItem;
            Require(Equals(actual, expected), label + " expected “" + expected + "”, got “" + actual + "”");
        }

        private static void Toggle(Window w, string label, bool value)
        {
            var check = Find<CheckBox>(w, label);
            if (check.IsChecked == value) return;
            check.IsChecked = value;
            check.RaiseEvent(new RoutedEventArgs(CheckBox.ClickEvent));
            w.UpdateLayout();
            Require(Find<CheckBox>(w, label).IsChecked == value, label + " checked=" + value);
        }

        private static void Click(Window w, string name)
        {
            Find<Button>(w, name).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            w.UpdateLayout();
        }

        private static T Find<T>(Window w, string name) where T : FrameworkElement
        {
            w.UpdateLayout();
            var item = Walk(w).OfType<T>().FirstOrDefault(x => AutomationProperties.GetName(x) == name ||
                (x is Button && Equals(((Button)(FrameworkElement)x).Content, name)));
            if (item == null) throw new InvalidOperationException(w.Title + " missing " + typeof(T).Name + " “" + name + "”");
            return item;
        }

        private static IEnumerable<DependencyObject> Walk(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++)
            {
                var child = VisualTreeHelper.GetChild(root, i);
                yield return child;
                foreach (var descendant in Walk(child)) yield return descendant;
            }
        }

        private static void Require(bool ok, string what)
        {
            if (!ok) throw new InvalidOperationException("PreferencesFlow: " + what);
        }
    }
}
