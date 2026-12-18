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
using System.Windows.Input;
using System.Windows.Interop;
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
            Check(state.Lists.Select(l => l.Color).SequenceEqual(new[] { "#A882FF", "#72CDFF", "#62D9B9", "#FFAD68" }),
                "new profiles use four distinct list colors");
            state.Lists.Single(l => l.Id == "life").Color = "#788374";
            state.Lists.Single(l => l.Id == "study").Color = "#62d9b9";
            state.WidgetVisible = false;
            state.ScheduleSources.Add(new ScheduleSource { Id = "semester", Name = "测试课表", Content =
                "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VEVENT\r\nUID:lecture\r\nDTSTART:" +
                DateTime.Today.AddDays(-7).ToString("yyyyMMdd") + "T103000\r\nDURATION:PT1H\r\nRRULE:FREQ=WEEKLY;COUNT=2\r\n" +
                "SUMMARY:信号与系统\r\nLOCATION:教学楼 A201\r\nDESCRIPTION:预习第二章，带上课堂讲义。\r\nEND:VEVENT\r\n" +
                "BEGIN:VEVENT\r\nUID:registration\r\nDTSTART;VALUE=DATE:" + DateTime.Today.ToString("yyyyMMdd") +
                "\r\nSUMMARY:选课确认日\r\nEND:VEVENT\r\nEND:VCALENDAR" });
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
                    CheckListPalette(planner, store);
                    CheckUnsavedDrafts(planner, store);
                    WithDialog(delegate { planner.EditList(); }, w => {
                        Field(w, "清单名称").Text = "日历验证清单";
                        Check(Get<RadioButton>(w, "香芋紫").IsChecked == true, "new list starts on the current theme");
                        Get<RadioButton>(w, "蜂蜜黄").IsChecked = true;
                        Check(Field(w, "清单色号").Text == "#FFD761", "preset fills color code");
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
                    Check(list.Due == day.AddHours(17).AddMinutes(45) && list.Color == "#FFD761", "list deadline and color");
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
                        Click(w, "＋ 添加子步骤");
                        Field(w, "子步骤名称").Text = "核对数据";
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
                    window.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(delegate { }));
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
                        ConfirmDiscard(w);
                    });
                    Check(planner.State.Tasks.Any(t => t.Title == task.Title), "cancel keeps data");
                    WithDialog(delegate { planner.OpenSettings(); }, w => {
                        Check(w.Title == "CKYTODO 设置", "settings accessible");
                        Click(w, "完成");
                    });
                    CheckDeletePrompts(planner, store, task.Id, occurrence.Id, list.Id);
                    CheckScheduleEditor(planner, store);
                    CheckMeetingTask(planner, store, window);
                    CheckEnglishEditors(planner, store, window);
                    window.Close();
                    Check(!window.IsVisible, "close to tray");
                    planner.SetWidget(false);
                    planner.RevealDesktopWidget();
                    Check(!window.IsVisible && store.Load().WidgetVisible, "widget shortcut restores the widget without opening the main window");
                    CheckWidgetCalendar(planner, window);
                    planner.SetWidget(false);
                    window.WindowState = WindowState.Minimized;
                    planner.OpenFromShortcut();
                    Check(window.IsVisible && window.WindowState != WindowState.Minimized, "shortcut reopens and restores minimized window");
                    Console.WriteLine("PASS  Real desktop editors, visual time and recurrence rules, calendar, search, concurrent completion, locked-file save retry, delete confirmations, settings, tray lifecycle");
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

        static void CheckMeetingTask(Planner planner, Store store, Window main)
        {
            planner.UpdateOptions(o => {
                o.DefaultListId = "study"; o.DefaultPriority = 1;
                o.DefaultReminder = 15; o.RemindersEnabled = false;
            });
            Click(main, "日历"); Click(main, "回到今天");
            var until = DateTime.UtcNow.AddSeconds(6);
            while (!Descendants(main).OfType<Button>().Any(b => AutomationProperties.GetName(b) == "查看日程 信号与系统")) {
                if (DateTime.UtcNow >= until) throw new TimeoutException("Missing course on today's agenda");
                main.Dispatcher.Invoke(DispatcherPriority.ApplicationIdle, new Action(main.UpdateLayout));
                Thread.Sleep(5);
            }
            var original = store.Load();
            WithDialog(() => Click(main, "查看日程 选课确认日"), details => {
                details.Width = 330; details.UpdateLayout();
                Check(VisibleInPrompt(Get<Button>(details, "创建待办"), details), "large-text action fits narrow details");
                Click(details, "创建待办");
            }, draft => {
                Check(Field(draft, "截止日期").Text == DateTime.Today.ToString("yyyy-MM-dd") &&
                    Field(draft, "截止时间").Text == "" && Field(draft, "备注").Text == "", "all-day task with no location");
                Click(draft, "取消");
            });
            Check(store.Load().Tasks.Count == original.Tasks.Count, "cancelling the draft leaves tasks intact");
            WithDialog(() => Click(main, "查看日程 信号与系统"), details => Click(details, "创建待办"), draft => {
                Check(Field(draft, "任务名称").Text == "信号与系统" && Field(draft, "备注").Text == "教学楼 A201" &&
                    Field(draft, "截止日期").Text == DateTime.Today.ToString("yyyy-MM-dd") && Field(draft, "截止时间").Text == "10:30",
                    "course title, location and the selected occurrence's deadline");
                Field(draft, "任务名称").Text = "预习信号与系统";
                Field(draft, "截止时间").Text = "09:45";
                Click(draft, "创建任务");
            });
            var saved = store.Load();
            var task = saved.Tasks.Single(t => t.Title == "预习信号与系统");
            Check(task.Due == DateTime.Today.AddHours(9).AddMinutes(45) && task.Repeat == "none" &&
                task.ListId == "study" && task.Priority == 1 && task.ReminderMinutes == 15 &&
                saved.ScheduleSources.Single().Content == original.ScheduleSources.Single().Content, "independent course task follows defaults");
        }

        static void ConfirmDiscard(Window w)
        {
            Identified<Button>(w, "DiscardConfirm").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }

        static void CheckUnsavedDrafts(Planner planner, Store store)
        {
            WithDialog(() => planner.EditTask(), w => {
                var title = Field(w, "任务名称");
                title.Text = "未完成的草稿";
                SendDialogKey(title, Key.Escape);
                var keep = Identified<Button>(w, "DiscardCancel");
                Check(keep.IsKeyboardFocused || FocusManager.GetFocusedElement(w) == keep, "keep editing by default");
                SendDialogKey(keep, Key.Enter);
                Check(w.IsVisible && title.Text == "未完成的草稿" && title.IsEnabled, "Enter keeps the draft");
                title.Text = "";
                Click(w, "＋ 添加子步骤");
                var step = Field(w, "子步骤名称");
                step.Text = "题目尚未填写";
                w.Close();
                SendDialogKey(Identified<Button>(w, "DiscardCancel"), Key.Escape);
                Check(w.IsVisible && step.Text == "题目尚未填写", "only a step changed");
                step.Text = "";
                w.Close();
            });
            WithDialog(() => planner.EditTask(), w => {
                Get<ComboBox>(w, "重复周期").SelectedIndex = 2;
                w.Close();
                ConfirmDiscard(w);
            });
            Check(!store.Load().Tasks.Any(), "discarding a draft creates no task");
            Console.WriteLine("PASS  Protect unsaved drafts on Escape and close, default to editing, ignore reverted fields");
        }

        static void CheckListPalette(Planner planner, Store store)
        {
            foreach (var theme in new[] { new { Key = "orange", Accent = "#FF6900" }, new { Key = "dusk", Accent = "#35569B" } }) {
                Check(planner.UpdateOptions(o => o.Appearance = theme.Key), "choose " + theme.Key);
                WithDialog(() => planner.EditList(), w => {
                    var code = Field(w, "清单色号");
                    Check(code.Text == theme.Accent, "new list inherits " + theme.Key);
                    if (theme.Key == "dusk")
                        Check(code.Foreground.ToString() == "#FFF1F3FF" && code.Background.ToString() == "#FF152D59",
                            "dusk keeps the editor field readable");
                    Check(Get<RadioButton>(w, "薄荷绿").Background.ToString() == "#FF62D9B9" &&
                        Get<RadioButton>(w, "杏子橙").Background.ToString() == "#FFFFAD68", "existing list swatches keep their colors");
                    Click(w, "取消");
                });
            }
            Check(planner.UpdateOptions(o => { o.Appearance = "blue"; o.FontScalePercent = 150; }), "test large blue palette");
            WithDialog(() => planner.EditList(), w => {
                Check(Field(w, "清单色号").Text == "#69B5FF", "new list uses the selected blue accent");
                w.Width = 410; w.UpdateLayout();
                var colors = Descendants(w).OfType<RadioButton>().Where(b => b.GroupName == "ListColor").ToList();
                Check(colors.Count == 10 && colors.Select(b => b.Background.ToString()).Distinct().Count() == 10,
                    "ten distinct swatches");
                Check(colors.Any(b => b.Background.ToString() == "#FFA882FF") &&
                    colors.Any(b => b.Background.ToString() == "#FF72CDFF"), "existing list colors remain independent of the active theme");
                Check(colors.Select(b => b.TranslatePoint(new Point(), w).Y).Distinct().Count() == 2 &&
                    colors.All(b => b.ActualWidth > 26 && b.TranslatePoint(new Point(b.ActualWidth, 0), w).X <= w.ActualWidth),
                    "narrow 150 percent palette fits two rows");
                foreach (var button in colors) {
                    button.IsChecked = true;
                    Check(colors.Count(b => b.IsChecked == true) == 1 && button.Background.ToString() == "#FF" + Field(w, "清单色号").Text.Substring(1),
                        "one selected swatch matches its code");
                }
                Get<RadioButton>(w, "青柠绿").IsChecked = true;
                Click(w, "取消");
                ConfirmDiscard(w);
            });
            Check(planner.UpdateOptions(o => { o.Appearance = "lilac"; o.FontScalePercent = 100; }), "restore preferences");
            WithDialog(() => planner.EditList("life"), w => {
                var field = Field(w, "清单色号");
                Check(field.Text == "#788374" && Descendants(w).OfType<RadioButton>().Count(b => b.GroupName == "ListColor") == 10,
                    "legacy colors do not displace palette choices");
                Get<RadioButton>(w, "薄荷绿").IsChecked = true;
                Click(w, "还原");
                Check(field.Text == "#788374" && !Get<Button>(w, "还原").IsEnabled, "revert to legacy color");
                Click(w, "保存更改");
            });
            Check(store.Load().Lists.Single(l => l.Id == "life").Color == "#788374", "legacy color remains unchanged");
            WithDialog(() => planner.EditList("life"), w => {
                var field = Field(w, "清单色号");
                field.Text = "#ffeegg";
                Click(w, "保存更改");
                Check(w.IsVisible && store.Load().Lists.Single(l => l.Id == "life").Color == "#788374", "invalid input cannot be saved");
                field.Text = "de95f5";
                Check(Get<RadioButton>(w, "兰花紫").IsChecked == true, "typed code selects matching preset");
                field.Text = "7f3eda";
                Click(w, "保存更改");
            });
            WithDialog(() => planner.EditList("life"), w => {
                Check(Field(w, "清单色号").Text == "#7F3EDA", "custom color survives reopening");
                Get<RadioButton>(w, "青柠绿").IsChecked = true;
                Click(w, "取消");
                SendDialogKey(Identified<Button>(w, "DiscardCancel"), Key.Escape);
                Click(w, "还原");
                Click(w, "取消");
            });
            Check(store.Load().Lists.Single(l => l.Id == "life").Color == "#7F3EDA", "cancel preserves the saved color");
            Console.WriteLine("PASS  List palette, 150% narrow layout, active accent, hex validation, legacy colors, revert and cancel");
        }

        static void CheckEnglishEditors(Planner planner, Store store, Window main)
        {
            var original = store.Load();
            var task = original.Tasks.Single(t => t.Title == "周期编辑验证");
            const string mixedTitle = "安排学习 / 安排學習 · Study";
            const string mixedNotes = "设置 → 設定 → Settings · {0}";
            const string mixedTags = "学习 學習 Study";
            Check(planner.UpdateOptions(o => o.Language = "zh-Hant"), "switch editor locale to Traditional Chinese");
            WithDialog(() => planner.EditTask(task.Id), w => {
                Check(Field(w, "任務名稱").Text == task.Title && Equals(Get<ComboBox>(w, "重複週期").SelectedItem, "每月"),
                    "Traditional recurrence, Simplified user text");
                Check(w.FontFamily.Source.StartsWith("Microsoft JhengHei UI") && Field(w, "任務名稱").FontFamily == w.FontFamily &&
                    Get<ComboBox>(w, "重複週期").FontFamily == w.FontFamily, "Traditional editor fields share the system font");
                Click(w, "選日期");
                var picker = PresentationSource.CurrentSources.Cast<PresentationSource>().Where(p => p.RootVisual != null && p.RootVisual != w)
                    .SelectMany(p => Descendants(p.RootVisual)).OfType<Calendar>().Single();
                Check(String.Equals(picker.Language.IetfLanguageTag, "zh-HK", StringComparison.OrdinalIgnoreCase), "Traditional calendar picker");
                SendDialogKey(picker, Key.Escape);
                Field(w, "任務名稱").Text = mixedTitle;
                Field(w, "備註").Text = mixedNotes;
                Field(w, "標籤").Text = mixedTags;
                Click(w, "儲存更改");
            });
            var stored = store.Load().Tasks.Single(t => t.Id == task.Id);
            Check(stored.Title == mixedTitle && stored.Notes == mixedNotes && stored.Tags == mixedTags, "mixed script fields saved unchanged");
            WithDialog(() => planner.EditList("study"), w => {
                Check(Field(w, "清單名稱").Text == "學習", "Traditional built-in list name");
                Click(w, "儲存更改");
            });
            Check(store.Load().Lists.Single(l => l.Id == "study").Title == "学习", "Traditional labels leave storage intact");
            Check(planner.UpdateOptions(o => o.Language = "en"), "switch the active UI to English");
            WithDialog(() => planner.EditTask(task.Id), w => {
                Check(Field(w, "Task name").Text == mixedTitle && Field(w, "Notes").Text == mixedNotes &&
                    Field(w, "Tags").Text == mixedTags, "mixed language data unchanged when reopened in English");
                Field(w, "Task name").Text = task.Title;
                Field(w, "Notes").Text = task.Notes;
                Field(w, "Tags").Text = task.Tags;
                Click(w, "Save Changes");
            });
            Click(main, "Week view"); Click(main, "Day view"); Click(main, "Month view");
            WithDialog(() => Click(main, "Sources"), w => {
                Check(w.Title == "Calendar Sources · CKYTODO", "calendar sources in English");
                Click(w, "Subscribe");
                Check(Descendants(w).OfType<TextBlock>().Any(t => t.Text.StartsWith("Enter a complete HTTPS")),
                    "subscription validation follows the selected language");
                w.Close();
            });
            WithDialog(() => planner.EditList("study"), w => {
                Check(Field(w, "List name").Text == "Study", "built-in list displays its English name");
                Check(Get<RadioButton>(w, "Mint").IsChecked == true && Field(w, "List color code").Text == "#62d9b9",
                    "lowercase saved color matches the localized swatch");
                Click(w, "Save Changes");
            });
            Check(store.Load().Lists.Single(l => l.Id == "study").Title == "学习", "saving does not translate the stored name");
            Check(store.Load().Lists.Single(l => l.Id == "study").Color == "#62d9b9", "untouched color keeps its original case");
            WithDialog(() => planner.EditTask(task.Id), w => {
                Check(Field(w, "Task name").Text == task.Title && Equals(Get<ComboBox>(w, "Repeat").SelectedItem, "Monthly") &&
                    Equals(Get<ComboBox>(w, "Day of week").SelectedItem, "Friday"), "English rules with the original user title");
                var preview = Identified<WrapPanel>(w, "RecurrencePreview");
                Check(Descendants(preview).OfType<TextBlock>().Select(t => t.Text).SequenceEqual(
                    new[] { "Mon, Mar 1 07:43", "Fri, Mar 26 07:43" }), "English recurrence preview");
                Click(w, "Date");
                var picker = PresentationSource.CurrentSources.Cast<PresentationSource>().Where(p => p.RootVisual != null && p.RootVisual != w)
                    .SelectMany(p => Descendants(p.RootVisual)).OfType<Calendar>().Single();
                Check(String.Equals(picker.Language.IetfLanguageTag, "en-US", StringComparison.OrdinalIgnoreCase),
                    "English calendar picker");
                SendDialogKey(picker, Key.Escape);
                Click(w, "Delete Task");
                Check(Identified<TextBlock>(w, "DeleteItemName").Text == task.Title &&
                    Identified<TextBlock>(w, "DeleteImpact").Text.Contains("removed"), "English prompt keeps the task title");
                SendDialogKey(Identified<Button>(w, "DeleteCancel"), Key.Escape);
                Click(w, "Cancel");
            });
            Check(planner.UpdateOptions(o => o.FontScalePercent = 150), "large English editor");
            WithDialog(() => planner.EditTask(), w => {
                w.Width = 370; w.Height = 330;
                Field(w, "Task name").Text = new string('X', 256);
                Click(w, "Cancel");
                var panel = Identified<FrameworkElement>(w, "EditorDiscardPrompt");
                var title = Identified<TextBlock>(w, "DiscardItemName");
                var viewport = Descendants(panel).OfType<ScrollViewer>().Single(v => v.Content == title);
                Check(viewport.ViewportHeight >= title.FontSize && VisibleInPrompt(Identified<TextBlock>(w, "DiscardImpact"), panel),
                    "long draft has space for its first line and warning");
                Check(VisibleInPrompt(Get<Button>(w, "Keep editing"), panel) &&
                    VisibleInPrompt(Get<Button>(w, "Discard"), panel), "English discard actions fit at minimum size");
                ConfirmDiscard(w);
            });
            Check(store.Load().Tasks.Count == original.Tasks.Count && store.Load().ScheduleSources.Single().Content ==
                original.ScheduleSources.Single().Content, "switching languages preserves the calendar and tasks");
            Check(planner.UpdateOptions(o => { o.Language = "zh"; o.FontScalePercent = original.Options.FontScalePercent; }), "switch back to Chinese");
            Click(main, "月视图");
        }

        static void CheckScheduleEditor(Planner planner, Store store)
        {
            var anchor = new DateTime(2027, 3, 1);
            WithDialog(delegate { planner.EditTask(null, "inbox", anchor); }, w => {
                Field(w, "任务名称").Text = "周期编辑验证";
                Click(w, "清除"); Click(w, "14:00");
                Check(Field(w, "截止日期").Text == DateTime.Today.ToString("yyyy-MM-dd") && Field(w, "截止时间").Text == "14:00",
                    "choosing a time without a date selects today");
                Click(w, "全天");
                Check(Field(w, "截止时间").Text == "" && Field(w, "截止日期").Text.Length > 0, "all-day retains date");
                Click(w, "选日期");
                var calendar = PresentationSource.CurrentSources.Cast<PresentationSource>().Where(p => p.RootVisual != null && p.RootVisual != w)
                    .SelectMany(p => Descendants(p.RootVisual)).OfType<Calendar>().Single();
                calendar.SelectedDate = anchor; SendDialogKey(calendar, Key.Enter);
                Check(Field(w, "截止日期").Text == "2027-03-01", "month picker accepts a keyboard-selected date");
                Click(w, "选时间");
                var slot = PresentationSource.CurrentSources.Cast<PresentationSource>().Where(p => p.RootVisual != null && p.RootVisual != w)
                    .SelectMany(p => Descendants(p.RootVisual)).OfType<Button>().Single(b => Equals(b.Content, "10:30"));
                slot.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(Field(w, "截止时间").Text == "10:30", "half-hour slot applies");
                Field(w, "截止时间").Text = "07:43";
                Get<ComboBox>(w, "重复周期").SelectedIndex = 2;
                Field(w, "重复间隔").Text = "2"; Click(w, "周五");
                Get<ComboBox>(w, "结束条件").SelectedIndex = 2;
                Field(w, "重复次数").Text = "3";
                var preview = Identified<WrapPanel>(w, "RecurrencePreview");
                var labels = Descendants(preview).OfType<TextBlock>().Select(el => el.Text).ToList();
                Check(labels.SequenceEqual(new[] { "3/1 周一 07:43", "3/5 周五 07:43", "3/15 周一 07:43" }), "preview includes chosen weekdays, interval and precise time");
                Field(w, "重复间隔").Text = "0"; Click(w, "创建任务");
                Check(w.IsVisible && Field(w, "任务名称").Text == "周期编辑验证", "invalid interval retains draft");
                Field(w, "重复间隔").Text = "2"; Click(w, "创建任务");
            });
            var task = store.Load().Tasks.Single(t => t.Title == "周期编辑验证");
            Check(task.Repeat == "weekly" && task.RepeatWeekdays == 34 && task.RepeatInterval == 2 &&
                task.RepeatCount == 3 && task.Due == anchor.AddHours(7).AddMinutes(43), "custom schedule round-trip");
            WithDialog(delegate { planner.EditTask(task.Id); }, w => {
                Check(AutomationProperties.GetItemStatus(Get<Button>(w, "周五")) == "已选" && Field(w, "重复次数").Text == "3",
                    "reopened editor restores weekly controls");
                Get<ComboBox>(w, "重复周期").SelectedIndex = 3; Field(w, "重复间隔").Text = "1";
                Get<ComboBox>(w, "月份规则").SelectedIndex = 1;
                Get<ComboBox>(w, "周次").SelectedIndex = 4; Get<ComboBox>(w, "月份星期").SelectedIndex = 5;
                Get<ComboBox>(w, "结束条件").SelectedIndex = 1; Field(w, "重复结束日期").Text = "2027-02-28";
                Click(w, "保存更改"); Check(w.IsVisible, "ends before due rejected");
                Field(w, "重复结束日期").Text = "2027-03-26";
                var preview = Identified<WrapPanel>(w, "RecurrencePreview");
                Check(Descendants(preview).OfType<TextBlock>().Select(el => el.Text).SequenceEqual(new[] { "3/1 周一 07:43", "3/26 周五 07:43" }),
                    "preview uses last Friday and inclusive end date");
                Click(w, "保存更改");
            });
            var revised = store.Load().Tasks.Single(t => t.Id == task.Id);
            Check(revised.RepeatOrdinal == -1 && revised.RepeatWeekday == 5 && revised.RepeatUntil == "2027-03-26" &&
                revised.RepeatCount == 0 && revised.RepeatWeekdays == 0, "changing rule replaces inactive constraints");
        }

        static void CheckDeletePrompts(Planner planner, Store store, string taskId, string otherId, string listId)
        {
            var savedTask = store.Load().Tasks.Single(t => t.Id == taskId);
            Check(savedTask.Steps.Count == 1, "task with a saved substep");
            WithDialog(delegate { planner.EditTask(taskId); }, w => {
                var notes = Field(w, "备注");
                notes.Text = "仍在编辑的备注";
                var trigger = Get<Button>(w, "删除任务");
                Click(w, "删除任务");
                var cancel = Identified<Button>(w, "DeleteCancel");
                Check(cancel.IsKeyboardFocused || FocusManager.GetFocusedElement(w) == cancel, "delete prompt initially focuses cancel");
                Check(Identified<TextBlock>(w, "DeleteItemName").Text == savedTask.Title &&
                    Identified<TextBlock>(w, "DeleteImpact").Text.Contains("子步骤"), "task name and substep impact");
                SendDialogKey(cancel, Key.Escape);
                Check(w.IsVisible && notes.Text == "仍在编辑的备注" && trigger.IsEnabled &&
                    store.Load().Tasks.Single(t => t.Id == taskId).Notes == savedTask.Notes, "Escape restores the task editor and keeps unsaved input");
                Click(w, "删除任务");
                SendDialogKey(Identified<Button>(w, "DeleteCancel"), Key.Enter);
                Check(w.IsVisible && trigger.IsEnabled && notes.Text == "仍在编辑的备注", "Enter with initial focus cancels");
                Click(w, "删除任务");
                w.Close();
                Check(w.IsVisible && trigger.IsEnabled && notes.Text == "仍在编辑的备注", "closing dismisses the prompt first");
                Click(w, "删除任务");
                Identified<Button>(w, "DeleteConfirm").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            var after = store.Load();
            Check(!after.Tasks.Any(t => t.Id == taskId) && after.Tasks.Single(t => t.Id == otherId).Steps.Count == 1 &&
                after.Trash.Single(t => t.Id == taskId).Steps.Count == savedTask.Steps.Count,
                "only the confirmed task and its substeps move to Trash");

            string longTitle = string.Concat(Enumerable.Repeat("实验安排与课程作业", 12));
            WithDialog(delegate { planner.EditList(listId); }, w => {
                Field(w, "清单名称").Text = longTitle;
                Click(w, "保存更改");
            });
            planner.UpdateOptions(o => o.FontScalePercent = 150);
            WithDialog(delegate { planner.EditList(listId); }, w => {
                w.Width = 390; w.Height = 365; w.UpdateLayout();
                var date = Field(w, "截止日期"); date.Text = "2027-03-05";
                Click(w, "删除清单");
                var name = Identified<TextBlock>(w, "DeleteItemName");
                var impact = Identified<TextBlock>(w, "DeleteImpact");
                Check(name.Text == longTitle && impact.Text.Contains("收集箱"),
                    "long list name and task destination");
                var prompt = Identified<FrameworkElement>(w, "EditorDeletePrompt");
                Check(VisibleInPrompt(impact, prompt), "long names leave the consequence visible before scrolling");
                foreach (string id in new[] {"DeleteCancel", "DeleteConfirm"}) {
                    var action = Identified<Button>(w, id);
                    Check(VisibleInPrompt(action, prompt), "large-text deletion action fits its card");
                }
                Identified<Button>(w, "DeleteCancel").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                Check(w.IsVisible && date.Text == "2027-03-05" && store.Load().Lists.Any(l => l.Id == listId),
                    "cancel retains the list and its date draft");
                Click(w, "删除清单");
                Identified<Button>(w, "DeleteConfirm").RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            });
            after = store.Load();
            Check(after.Lists.All(l => l.Id != listId) && after.Tasks.Single(t => t.Id == otherId).ListId == "inbox",
                "confirmed list deletion keeps its tasks in the inbox");
        }

        static T Identified<T>(Window w, string id) where T : FrameworkElement
        {
            w.UpdateLayout();
            return Descendants(w).OfType<T>().Single(el => el.IsVisible && AutomationProperties.GetAutomationId(el) == id);
        }

        static bool VisibleInPrompt(FrameworkElement item, FrameworkElement prompt)
        {
            for (DependencyObject node = VisualTreeHelper.GetParent(item); node != null; node = VisualTreeHelper.GetParent(node)) {
                var parent = node as FrameworkElement;
                if (parent == null || !(parent == prompt || parent.ClipToBounds || parent is ScrollContentPresenter)) continue;
                var bounds = item.TransformToAncestor(parent).TransformBounds(new Rect(item.RenderSize));
                if (bounds.Height < 1 || bounds.Width < 1 || bounds.Left < -1 || bounds.Top < -1 ||
                    bounds.Right > parent.ActualWidth+1 || bounds.Bottom > parent.ActualHeight+1) return false;
                if (parent == prompt) return true;
            }
            return false;
        }

        static void SendDialogKey(Control target, Key input)
        {
            var key = new KeyEventArgs(Keyboard.PrimaryDevice, PresentationSource.FromVisual(target), 0, input);
            key.RoutedEvent = Keyboard.PreviewKeyDownEvent;
            target.RaiseEvent(key);
            if (key.Handled) return;
            key.RoutedEvent = Keyboard.KeyDownEvent;
            target.RaiseEvent(key);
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
                        retry.Close();
                        SendDialogKey(Identified<Button>(retry, "DiscardCancel"), Key.Escape);
                        fileLock.Dispose();
                        Check(store.Load().Tasks.Single(t => t.Id == taskId).Notes == originalNotes, "failed save left the persisted task intact");
                        retried = true;
                        Click(retry, "保存更改");
                    }
                    catch (Exception error) { dialogFailure = error; CloseTestEditor(retry); }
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

        static void WithDialog(Action open, params Action<Window>[] steps)
        {
            dialogFailure = null;
            int index = 0;
            Action advance = null;
            advance = delegate {
                var dialog = application.Windows.Cast<Window>().Single(w => w != application.MainWindow && w.IsVisible);
                try
                {
                    dialog.UpdateLayout();
                    steps[index++](dialog);
                    if (dialog.IsVisible) throw new Exception("Dialog did not close after submission: " + dialog.Title);
                    if (index < steps.Length) application.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, advance);
                }
                catch (Exception ex) {
                    dialogFailure = ex;
                    CloseTestEditor(dialog);
                }
            };
            application.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, advance);
            open();
            if (dialogFailure != null) throw new Exception("Modal editor flow failed", dialogFailure);
            Check(index == steps.Length, "all expected dialogs appeared");
        }

        static void CloseTestEditor(Window dialog)
        {
            for (int i = 0; i < 3 && dialog.IsVisible; i++) {
                dialog.UpdateLayout();
                var discard = Descendants(dialog).OfType<Button>().FirstOrDefault(b => AutomationProperties.GetAutomationId(b) == "DiscardConfirm");
                if (discard != null) discard.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                else dialog.Close();
            }
        }

        static void CheckWidgetCalendar(Planner planner, Window main)
        {
            var selected = main.GetType().GetField("selected", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance);
            Action<string> press = id => {
                var button = PresentationSource.CurrentSources.OfType<HwndSource>().Select(s => s.RootVisual).OfType<Border>()
                    .SelectMany(Descendants).OfType<Button>().Single(b => b.IsVisible && AutomationProperties.GetAutomationId(b) == id);
                button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
                main.UpdateLayout();
            };
            var today = DateTime.Today;
            var first = new DateTime(today.Year, today.Month, 1);
            var last = new DateTime(today.Year, today.Month, DateTime.DaysInMonth(today.Year, today.Month));
            string firstLink = "WidgetCalendarDay-" + first.ToString("yyyy-MM-dd"), lastLink = "WidgetCalendarDay-" + last.ToString("yyyy-MM-dd");
            planner.UpdateOptions(o => { o.CalendarView = "week"; o.CalendarCompleted = false; });
            press(firstLink);
            Check(main.IsVisible && (DateTime)selected.GetValue(main) == first &&
                AutomationProperties.GetItemStatus(Get<Button>(main, "周视图")) == "已选择", "widget opens the requested week and date from the tray");
            WithDialog(delegate { planner.EditTask(); }, editor => {
                Field(editor, "任务名称").Text = "仍在编辑的草稿";
                press(lastLink);
                Check(editor.IsVisible && Field(editor, "任务名称").Text == "仍在编辑的草稿" && (DateTime)selected.GetValue(main) == first,
                    "calendar shortcut retains an open editor and its underlying day");
                Click(editor, "取消");
                ConfirmDiscard(editor);
            });
            press(lastLink);
            Check((DateTime)selected.GetValue(main) == last && !planner.State.Options.CalendarCompleted, "month-end navigation preserves filters");
            press("WidgetOpenToday");
            Check((DateTime)selected.GetValue(main) == today, "large date opens today");
            press(first == today ? lastLink : firstLink);
            planner.UpdateOptions(o => { o.WidgetWidthDip = 220; o.WidgetHeightDip = 160; o.FontScalePercent = 150; });
            press("WidgetOpenTodayCompact");
            Check((DateTime)selected.GetValue(main) == today, "compact date opens today");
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
