using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Text;
using System.Threading.Tasks;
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
                var config = typeof(Planner).Assembly.GetType("Dayfold.VoiceConfig", true);
                var testFile = Path.Combine(root, "test.dpapi");
                var file = config.GetField("FileName", BindingFlags.NonPublic | BindingFlags.Static);
                file.SetValue(null, testFile);
                Require((string)file.GetValue(null) == testFile, "isolated voice settings");
                var store = new Store(original);
                var seed = AppState.Fresh();
                seed.WidgetVisible = false;
                store.Save(seed);
                CheckLanguage(store);
                CheckFontPicker();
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
                using (var planner = new Planner(recovered, () => new FakeMicrophone()))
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
                    CheckVoice(planner, recovered, testFile);
                }
                Console.WriteLine("PASS  Seven settings pages, narrow layout, accent and widget options, scoped reset, live saves, restart, backup round-trip and task defaults");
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

        private sealed class FakeMicrophone : IAsyncVoiceRecorder
        {
            internal static int Starts, Stops, Disposals;
            internal static TaskCompletionSource<byte[]> Deferred;
            public void Start() { Starts++; }
            public void Dispose() { Disposals++; }
            public Task<byte[]> StopAsync()
            {
                var source = Deferred;
                Deferred = null;
                return source == null ? Task.FromResult(Stop()) : source.Task;
            }
            public byte[] Stop()
            {
                Stops++;
                var type = typeof(Planner).Assembly.GetType("Dayfold.VoiceRecorder", true);
                return (byte[])type.GetMethod("Wave", BindingFlags.Static | BindingFlags.NonPublic)
                    .Invoke(null, new object[] { new byte[16000], 16000 });
            }
        }

        private static void CheckVoice(Planner planner, Store store, string testFile)
        {
            var listener = new TcpListener(IPAddress.Loopback, 0);
            listener.Start();
            try {
                string endpoint = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/v1";
                Settings(planner, w => {
                    Tab(w, "语音与 AI");
                    Selected(w, "转写模型", "gpt-transcribe");
                    Selected(w, "解析模型", "gpt-5.4-mini");
                    var model = Find<ComboBox>(w, "解析模型");
                    var url = Find<TextBox>(w, "任务解析 API 基础地址");
                    var key = Find<PasswordBox>(w, "任务解析 API Key");
                    Select(w, "解析接口格式", "OpenAI · Responses");
                    Require(model.Items.Contains("gpt-5.4-nano") && !url.IsVisible, "shared Responses API and smaller model");
                    Select(w, "解析模型", "gpt-6.3-astra");
                    Require(model.Text == "gpt-6.3-astra", "choosing a preset fills editable ID");
                    Select(w, "解析接口格式", "Claude · Anthropic");
                    Require(url.IsVisible && url.Text == "https://api.anthropic.com/v1" &&
                        model.Text.StartsWith("claude-"), "Claude has a dedicated account and models");
                    key.Password = "never-forward";
                    Select(w, "解析接口格式", "DeepSeek");
                    Require(key.Password.Length == 0 && url.Text == "https://api.deepseek.com" &&
                        model.Items.Contains("deepseek-v4-pro"), "switching providers clears the previous key");
                    Select(w, "解析接口格式", "Google Gemini");
                    url.Text = endpoint + "/models/gemini-sandbox:generateContent";
                    Require(model.Text == "gemini-sandbox", "Gemini model extracted from full endpoint");
                    Select(w, "解析接口格式", "OpenAI 兼容 · Chat Completions");
                    Require(Find<CheckBox>(w, "沿用转写的地址和密钥").IsChecked == false, "credential sharing is never re-enabled implicitly");
                    url.Text = endpoint + "/chat/completions";
                    var editor = (TextBox)model.Template.FindName("PART_EditableTextBox", model);
                    Require(model.IsEditable && editor.IsVisible && editor.ActualWidth > 90, "can type a model ID directly");
                    editor.Text = "team/local-task:fast";
                    key.Password = "synthetic-key";
                    Require(!listener.Pending(), "no discovery before explicit click");
                    Click(w, "获取解析模型");
                    string listing = Reply(listener, "{\"data\":[{\"id\":\"my-proxy-v2\"},{\"id\":\"my-proxy-lite\"}]}");
                    WaitFor(() => Find<Button>(w, "获取解析模型").IsEnabled);
                    Require(listing.StartsWith("GET /v1/models ") && listing.Contains("Bearer synthetic-key") &&
                        model.Items.Contains("my-proxy-lite") && model.Text == "team/local-task:fast",
                        "manual discovery on unsaved endpoint preserves typed IDs");
                    Select(w, "解析模型", "my-proxy-v2");
                    Require(editor.Text == "my-proxy-v2", "discovered model selectable");
                    Click(w, "获取解析模型");
                    WaitFor(listener.Pending);
                    using (var abandoned = listener.AcceptTcpClient()) {
                        url.Text = endpoint;
                        Require(key.Password.Length == 0 && Find<Button>(w, "获取解析模型").IsEnabled &&
                            !model.Items.Contains("my-proxy-v2"), "editing URL cancels discovery and resets credentials and stale options");
                    }
                    key.Password = "synthetic-key";
                    editor.Text = "team/local-task:fast";
                    Click(w, "保存配置");
                    Require(File.Exists(testFile) && Find<PasswordBox>(w, "任务解析 API Key").Password.Length == 0,
                        "key saved to isolated settings, hidden after save");
                    Require(Walk(w).OfType<TextBlock>().Any(t => t.Text.Contains("录音前请补全语音转写配置")),
                        "partial save explains which step still needs setup");
                });
                int before = store.Load().Tasks.Count;
                Modal("新建任务 · CKYTODO", () => planner.EditTask(), editor => {
                    var title = Find<TextBox>(editor, "任务名称");
                    var voice = Find<Button>(editor, "语音输入");
                    var point = voice.TranslatePoint(new Point(0,0), title);
                    Require(point.X > title.ActualWidth / 2 && point.X + voice.ActualWidth <= title.ActualWidth &&
                        point.Y >= 0 && point.Y + voice.ActualHeight <= title.ActualHeight, "title microphone bounds");
                    var burst = "计划review" + new string('a', 180) + new string('测', 40);
                    foreach (char ch in burst) {
                        title.Select(title.Text.Length, 0);
                        title.SelectedText = ch.ToString();
                    }
                    editor.UpdateLayout();
                    Require(title.Text == burst, "title still accepts a long mixed-language entry");
                    title.Text = "未保存的原始标题";
                    Find<TextBox>(editor, "备注").Text = "私人备注";
                    int windows = application.Windows.Count;
                    Click(editor, "语音输入");
                    var popup = Walk(editor).OfType<Grid>().Single(g => AutomationProperties.GetAutomationId(g) == "VoiceHint");
                    Require(application.Windows.Count == windows && popup.IsVisible && !listener.Pending() &&
                        FakeMicrophone.Starts == 0, "incomplete setup opens only a hint without recording");
                    Require(popup.TranslatePoint(new Point(), title).Y >= title.ActualHeight - 3, "hint anchored below name");
                    Require(Hittable(editor, Find<Button>(editor, "前往设置 → 语音与 AI")), "settings link is clickable");
                    Modal("CKYTODO 设置", () => Click(editor, "前往设置 → 语音与 AI"), prefs => {
                        Require(AutomationProperties.GetItemStatus(Find<Button>(prefs, "语音与 AI")) == "当前页", "settings deep link");
                        Require(Find<ComboBox>(prefs, "解析模型").Text == "team/local-task:fast", "custom model reopened");
                        Require(Find<TextBox>(prefs, "任务解析 API 基础地址").Text == endpoint, "custom endpoint reopened");
                        Tab(prefs, "数据与字体");
                        Require(!Find<Button>(prefs, "恢复备份").IsEnabled, "no data replacement under open draft");
                        Tab(prefs, "语音与 AI");
                        Find<TextBox>(prefs, "语音转写 API 基础地址").Text = endpoint;
                        Click(prefs, "保存配置");
                    });
                    Require(!popup.IsVisible && title.Text == "未保存的原始标题" && FakeMicrophone.Starts == 0,
                        "return to original draft without starting the microphone");
                    Click(editor, "语音输入");
                    Require(popup.IsVisible && FakeMicrophone.Starts == 1 && application.Windows.Count == windows &&
                        AutomationProperties.GetName(voice) == "停止录音并填入草稿" && !Find<Button>(editor, "创建任务").IsEnabled,
                        "one-click recording, active icon and locked save");
                    CheckVoiceFields(popup, "任务", "清单", "重要程度", "时间", "重复", "提醒", "子步骤");
                    double width = editor.Width, height = editor.Height;
                    var layer = (FrameworkElement)editor.Content;
                    var zoom = layer.LayoutTransform;
                    CheckCompactVoiceHint(editor, popup);
                    Require(Hittable(editor, voice) && Hittable(editor, Find<Button>(editor, "取消录音")) &&
                        popup.TranslatePoint(new Point(), title).Y >= title.ActualHeight - 3,
                        "stop and cancel stay accessible at minimum window size and maximum zoom");
                    CheckVoiceFields(popup, "任务", "清单", "重要程度", "时间", "重复", "提醒", "子步骤");
                    editor.Width = width; editor.Height = height; layer.LayoutTransform = zoom;
                    editor.UpdateLayout(); PumpNetwork();
                    Click(editor, "取消录音");
                    Require(!listener.Pending() && !popup.IsVisible && FakeMicrophone.Stops == 0 && FakeMicrophone.Disposals == 1 &&
                        title.Text == "未保存的原始标题" && !title.IsReadOnly, "discard is local and non-mutating");
                    Click(editor, "语音输入");
                    Click(editor, "停止录音并填入草稿");
                    WaitFor(listener.Pending);
                    using (var late = listener.AcceptTcpClient()) {
                        Click(editor, "取消处理");
                        Require(!popup.IsVisible && !title.IsReadOnly && title.Text == "未保存的原始标题",
                            "cancel a pending upload without affecting the form");
                        Click(editor, "语音输入");
                    }
                    PumpNetwork();
                    Require(popup.IsVisible && AutomationProperties.GetName(voice) == "停止录音并填入草稿",
                        "a late completion cannot interfere with the next recording");
                    Click(editor, "停止录音并填入草稿");
                    string source = "隔周一和周三下午两点开组会，共八次，提前二十分钟提醒，重要";
                    string speech = Reply(listener, "{\"text\":\"" + source + "\"}");
                    Require(speech.Contains("/audio/transcriptions") && speech.Contains("RIFF") && !speech.Contains("私人备注"),
                        "audio only goes to transcription on second click");
                    string bad = Reply(listener, Completion("{\"title\":\"无效\",\"date\":\"2027-02-30\"}"));
                    WaitFor(() => voice.IsEnabled);
                    Require(editor.IsVisible && title.Text == "未保存的原始标题" && popup.IsVisible,
                        "invalid proposal leaves draft unchanged");
                    Require(bad.Contains("local-task") && bad.Contains(source) && !bad.Contains("私人备注") &&
                        !bad.Contains("未保存的原始标题") && !bad.Contains("{{NOW}}"), "send only dictation and resolved prompt");
                    Click(editor, "继续填入草稿");
                    string retry = Reply(listener, Completion("{\"title\":\"开组会\",\"date\":\"2027-01-04\",\"time\":\"14:00\",\"list\":\"工作\"," +
                        "\"repeat\":\"weekly\",\"interval\":2,\"weekdays\":[1,3],\"count\":8,\"priority\":1," +
                        "\"reminderMinutes\":20,\"steps\":[\"整理数据\",\"准备讲义\"],\"tags\":[\"实验室\"],\"notes\":\"208\"}"));
                    WaitFor(() => voice.IsEnabled);
                    Require(retry.Contains("/chat/completions") && !popup.IsVisible && !title.IsReadOnly &&
                        FakeMicrophone.Starts == 3 && FakeMicrophone.Disposals == 3, "retry failed stage only");
                    Require(title.Text == "开组会" && store.Load().Tasks.Count == before, "review before committing");
                    Selected(editor, "所属清单", "工作"); Selected(editor, "提醒", "提前 20 分钟");
                    Selected(editor, "重要程度", "重要"); Selected(editor, "重复周期", "每周");
                    title.Text += "（已确认）";
                    Click(editor, "创建任务");
                });
                var task = store.Load().Tasks.Single(t => t.Title == "开组会（已确认）");
                Require(task.Timed && task.Due == new DateTime(2027, 1, 4, 14, 0, 0) && task.RepeatWeekdays == 10 &&
                    task.RepeatInterval == 2 && task.RepeatCount == 8 && task.ReminderMinutes == 20 && task.Steps.Count == 2 &&
                    task.Notes.Contains("私人备注") && task.Notes.Contains("208") && task.Tags == "实验室", "round trip after review");
                Modal("新建任务 · CKYTODO", () => planner.EditTask(), editor => {
                    var title = Find<TextBox>(editor, "任务名称");
                    Click(editor, "语音输入");
                    Click(editor, "停止录音并填入草稿");
                    string audio = Reply(listener, "{\"text\":\"明天下午两点半开组会。\"}");
                    WaitFor(() => title.Text == "开组会" && !title.IsReadOnly, "single-request dictation");
                    Require(audio.Contains("/audio/transcriptions") && !listener.Pending() && Find<Button>(editor, "创建任务").IsEnabled,
                        "quick task returns an editable draft without a second request");
                    Click(editor, "取消");
                    Click(editor, "放弃更改");
                });
                Modal("新建任务 · CKYTODO", () => planner.EditTask(), editor => {
                    var work = new TaskCompletionSource<byte[]>();
                    FakeMicrophone.Deferred = work;
                    Click(editor, "语音输入");
                    Click(editor, "停止录音并填入草稿");
                    Click(editor, "取消处理");
                    Click(editor, "语音输入");
                    var discarded = new byte[] { 23, 11, 22 };
                    work.SetResult(discarded);
                    WaitFor(() => discarded.All(b => b == 0), "clear discarded audio after local processing");
                    Require(!listener.Pending() && Find<Button>(editor, "停止录音并填入草稿").IsEnabled,
                        "late audio cannot upload or affect the new recording");
                    Click(editor, "取消录音");
                    Click(editor, "取消");
                });
                foreach (string locale in new[] { "en", "zh-Hant" }) {
                    bool english = locale == "en";
                    Require(planner.UpdateOptions(o => o.Language = locale), "set voice hint language");
                    Modal(english ? "New Task · CKYTODO" : "新增任務 · CKYTODO", () => planner.EditTask(), editor => {
                        Click(editor, english ? "Voice input" : "語音輸入");
                        var popup = Walk(editor).OfType<Grid>().Single(g => AutomationProperties.GetAutomationId(g) == "VoiceHint");
                        CheckCompactVoiceHint(editor, popup);
                        if (english) CheckVoiceFields(popup, "Task", "List", "Priority", "Time", "Repeat", "Reminder", "Steps");
                        else CheckVoiceFields(popup, "任務", "清單", "重要程度", "時間", "重複", "提醒", "子步驟");
                        Click(editor, english ? "Discard recording" : "取消錄音");
                        Require(!popup.IsVisible && !listener.Pending(), "cancel localized voice input without upload");
                        Click(editor, english ? "Cancel" : "取消");
                    });
                }
                Require(planner.UpdateOptions(o => o.Language = "zh"), "restore settings language");
                Settings(planner, w => {
                    Tab(w, "语音与 AI");
                    Select(w, "解析接口格式", "Claude · Anthropic");
                    Find<TextBox>(w, "任务解析 API 基础地址").Text = endpoint + "/messages";
                    Find<ComboBox>(w, "解析模型").Text = "private/sonnet";
                    Click(w, "保存配置");
                });
                Settings(planner, w => {
                    Tab(w, "语音与 AI");
                    Selected(w, "解析接口格式", "Claude · Anthropic");
                    Require(Find<ComboBox>(w, "解析模型").Text == "private/sonnet" &&
                        Find<TextBox>(w, "任务解析 API 基础地址").Text == endpoint, "protocol, full endpoint and model saved");
                    w.Width = 355;
                    w.UpdateLayout();
                    var narrow = Find<ComboBox>(w, "解析模型");
                    narrow.BringIntoView(); w.UpdateLayout(); PumpNetwork();
                    Require(narrow.ActualWidth >= 100 && Hittable(w, Find<Button>(w, "获取解析模型")),
                        "model controls remain usable in compact mode");
                    w.Width = 680;
                    Click(w, "清除配置");
                    Find<PasswordBox>(w, "任务解析 API Key").Password = "edited";
                    Click(w, "清除配置");
                    Require(File.Exists(testFile), "editing disarms clear confirmation");
                    Click(w, "确认清除");
                    Require(!File.Exists(testFile), "clear credentials");
                });
                Console.WriteLine("PASS  Provider switching, editable IDs, local discovery, cancellation, voice setup, review and recurring task creation");
            } finally { listener.Stop(); }
        }

        private static void CheckCompactVoiceHint(Window editor, Grid popup)
        {
            editor.Width = 370; editor.Height = 330;
            ((FrameworkElement)editor.Content).LayoutTransform = new ScaleTransform(1.5, 1.5);
            editor.UpdateLayout(); PumpNetwork();
            var fields = Walk(popup).OfType<WrapPanel>().Single();
            Require(fields.Children[6].TranslatePoint(new Point(), fields).Y >
                fields.Children[0].TranslatePoint(new Point(), fields).Y, "voice labels wrap at narrow widths");
        }

        private static void CheckVoiceFields(Grid popup, params string[] expected)
        {
            var timer = Walk(popup).OfType<TextBlock>().Single(t => AutomationProperties.GetAutomationId(t) == "VoiceElapsed");
            Require(timer.IsVisible && timer.Text.Length == 5 && timer.Text[2] == ':', "elapsed time during recording");
            var details = Walk(popup).OfType<ScrollViewer>().Single();
            var labels = Walk(details).OfType<TextBlock>().ToArray();
            Require(labels.Select(t => t.Text).SequenceEqual(expected), "only the seven voice fields appear below the timer");
            Require(labels.All(t => t.ActualWidth > 0 && t.TranslatePoint(new Point(), popup).X >= 0 &&
                t.TranslatePoint(new Point(t.ActualWidth, 0), popup).X <= popup.ActualWidth + 1),
                "voice labels stay within the hint");
        }

        private static bool Hittable(Window window, Button button)
        {
            var center = button.TranslatePoint(new Point(button.ActualWidth / 2, button.ActualHeight / 2), window);
            var hit = window.InputHitTest(center) as DependencyObject;
            return hit != null && (button == hit || button.IsAncestorOf(hit));
        }

        private static string Completion(string proposal)
        {
            return "{\"choices\":[{\"message\":{\"content\":\"" + proposal.Replace("\"", "\\\"") + "\"}}]}";
        }

        private static void WaitFor(Func<bool> ready, string timeout = "local voice request timed out")
        {
            var timer = System.Diagnostics.Stopwatch.StartNew();
            while (!ready() && timer.ElapsedMilliseconds < 6000) PumpNetwork();
            Require(ready(), timeout);
        }

        private static string Reply(TcpListener listener, string response)
        {
            WaitFor(listener.Pending);
            string request;
            using (var client = listener.AcceptTcpClient())
            using (var stream = client.GetStream()) {
                stream.ReadTimeout = 5000;
                var header = new StringBuilder();
                while (header.Length < 8192 && !header.ToString().EndsWith("\r\n\r\n")) header.Append((char)stream.ReadByte());
                request = header.ToString();
                if (!request.StartsWith("GET ")) {
                    var length = request.Split('\n').Single(l => l.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase));
                    request += Encoding.UTF8.GetString(new BinaryReader(stream).ReadBytes(Int32.Parse(length.Split(':')[1])));
                }
                var payload = Encoding.UTF8.GetBytes(response);
                var prefix = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\nConnection: close\r\nContent-Length: " + payload.Length + "\r\n\r\n");
                stream.Write(prefix, 0, prefix.Length); stream.Write(payload, 0, payload.Length);
            }
            return request;
        }

        private static void PumpNetwork()
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
            timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
            timer.Start();
            Dispatcher.PushFrame(frame);
        }

        private static void CheckFontPicker()
        {
            var root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "CKY-FontUI-" + Guid.NewGuid().ToString("N")));
            try {
                var store = new Store(root.FullName);
                var source = Path.Combine(root.FullName, "preview.ttf");
                var resources = new System.Resources.ResourceManager("CKYTODO.g", typeof(Planner).Assembly);
                using (var file = File.Create(source))
                using (var stream = resources.GetStream("fonts/spacemono-regular.ttf", CultureInfo.InvariantCulture))
                    stream.CopyTo(file);
                const string phrase = "預覽 Preview 09:00";
                string applied = null;
                using (var planner = new Planner(store)) {
                    var main = new MainWindow(planner) { ShowInTaskbar = false, ShowActivated = false,
                        WindowStartupLocation = WindowStartupLocation.Manual, Top = -12000, Left = -12000 };
                    main.Show();
                    try {
                        Settings(planner, w => {
                            Tab(w, "数据与字体");
                            var original = w.FontFamily;
                            var sample = Find<TextBox>(w, "字体预览");
                            sample.Text = phrase;
                            var panel = Walk(w).Single(x => x.GetType().Name == "FontPicker");
                            var import = panel.GetType().GetMethod("ImportFiles", BindingFlags.Instance | BindingFlags.NonPublic);
                            var task = (System.Threading.Tasks.Task)import.Invoke(panel, new object[] { new[] { source } });
                            WaitFor(() => task.IsCompleted, "font import timed out");
                            task.GetAwaiter().GetResult();
                            Require(sample.FontFamily.Source.Contains("file:") && original.Equals(main.FontFamily) &&
                                Find<Button>(w, "应用字体").IsEnabled, "import previews a new font before changing the workspace");
                            applied = sample.FontFamily.Source;
                            Click(w, "应用字体");
                            Require(w.FontFamily.Source == applied && main.FontFamily.Source == applied &&
                                Walk(main).OfType<TextBox>().Any(t => t.FontFamily.Source == applied) &&
                                Find<TextBox>(w, "字体预览").Text == phrase && !Find<Button>(w, "移除字体").IsEnabled,
                                "application updates search and settings immediately, preserving the phrase");
                            Tab(w, "工作区"); Click(w, "繁體中文");
                            Require(w.FontFamily.Source.StartsWith("Microsoft JhengHei UI"), "Traditional default is independent");
                            Click(w, "简体中文");
                            Require(w.FontFamily.Source == applied, "switching back restores the chosen font");
                        });
                    } finally { main.Close(); }
                }
                using (var planner = new Planner(store)) {
                    Settings(planner, w => {
                        Require(w.FontFamily.Source == applied, "local font survives restart");
                        Tab(w, "数据与字体");
                        var picker = Find<ComboBox>(w, "界面字体");
                        Require(picker.Items.Count > 2 && picker.SelectedIndex == 1, "import precedes installed fonts");
                        picker.SelectedIndex = 2;
                        Click(w, "应用字体");
                        Require(w.FontFamily.Source != applied, "can switch to an installed font");
                        Click(w, "恢复默认");
                        picker = Find<ComboBox>(w, "界面字体");
                        Require(picker.SelectedIndex == 0 && !Find<Button>(w, "应用字体").IsEnabled, "default restored");
                        picker.SelectedIndex = 1;
                        Click(w, "移除字体"); Click(w, "确认移除");
                        Require(File.Exists(source) && picker.SelectedIndex == 0 &&
                            !picker.Items.Cast<string>().Any(text => text.Contains("已导入")), "removal preserves the original file");
                    });
                }
                Console.WriteLine("PASS  Interface font import, preview, live apply, language switch, restart, system font, reset and removal");
            } finally { root.Delete(true); }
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
                    var originalFont = w.FontFamily;
                    var traditionalFont = Find<Button>(w, "繁體中文").FontFamily;
                    Require(traditionalFont.Source.StartsWith("Microsoft JhengHei UI") && !traditionalFont.Source.Contains("Lemi"),
                        "Traditional selector never mixes partial pixel glyphs");
                    Click(w, "繁體中文");
                    Require(w.Title == "CKYTODO 設定" && store.Load().Options.Language == "zh-Hant", "switch between Chinese scripts live");
                    Require(AutomationProperties.GetItemStatus(Find<Button>(w, "繁體中文")) == "已選擇", "Traditional Chinese selection");
                    Selected(w, "字體大小", "150%");
                    Require(w.FontFamily == traditionalFont && Find<ComboBox>(w, "字體大小").FontFamily == traditionalFont &&
                        Find<Button>(w, "完成").FontFamily == traditionalFont && Find<Button>(w, "工作區").FontFamily == traditionalFont,
                        "open settings replace inherited, cached and explicit fonts");
                    var languageButtons = new[] { "简体中文", "繁體中文", "English" }.Select(name => Find<Button>(w, name)).ToArray();
                    var view = Walk(w).OfType<ScrollViewer>().Single(x => x.Content is StackPanel);
                    foreach (var choice in languageButtons) {
                        Rect bounds = choice.TransformToAncestor(view).TransformBounds(new Rect(choice.RenderSize));
                        Require(bounds.Left >= -1 && bounds.Right <= view.ActualWidth + 1 && choice.ActualWidth >= 80,
                            "all language buttons fit at 150% on a narrow form");
                    }
                    Click(w, "English");
                    Require(w.Title == "CKYTODO Settings" && store.Load().Options.Language == "en", "switch the open settings window");
                    Selected(w, "Text size", "150%");
                    Require(w.FontFamily == originalFont && Find<ComboBox>(w, "Text size").FontFamily == originalFont &&
                        Find<Button>(w, "Done").FontFamily == originalFont, "English restores the bundled fonts");
                    Require(AutomationProperties.GetItemStatus(Find<Button>(w, "English")) == "Selected", "English visibly selected");
                    Require(Find<ComboBox>(w, "Settings page").IsVisible, "narrow settings use compact navigation");
                    Select(w, "Settings page", "Trash");
                    Require(Find<ComboBox>(w, "Settings page").Items.Count == 7, "trash available in narrow navigation");
                    Select(w, "Settings page", "Tasks & alerts");
                    Selected(w, "Default list", "Inbox");
                    Selected(w, "Default priority", "Normal");
                    Select(w, "Settings page", "Desktop");
                    Selected(w, "Widget width", "Auto");
                    Select(w, "Settings page", "Data & font");
                    Find<Button>(w, "Export backup");
                    Select(w, "Settings page", "Personalize");
                    var choices = Walk(w).OfType<Button>().Where(b => AutomationProperties.GetAutomationId(b).StartsWith("Appearance-")).ToArray();
                    Require(choices.Select(b => AutomationProperties.GetAutomationId(b)).SequenceEqual(new[] {
                        "Appearance-lilac", "Appearance-blue", "Appearance-orange", "Appearance-dusk", "Appearance-mono", "Appearance-arcade"
                    }), "Mono and Arcade follow the four existing themes");
                    foreach (var choice in choices) {
                        Rect bounds = choice.TransformToAncestor(view).TransformBounds(new Rect(choice.RenderSize));
                        Require(bounds.Left >= -1 && bounds.Right <= view.ActualWidth + 1 && choice.ActualWidth >= 80,
                            "all theme buttons fit at 150% on a narrow form");
                    }
                    var canvases = new HashSet<string>();
                    var footers = new HashSet<string>();
                    var inks = new HashSet<string>();
                    var arrows = new HashSet<string>();
                    var thumbColors = new HashSet<string>();
                    foreach (string label in new[] { "Mono", "Arcade", "Lilac", "Blue", "Hermès Orange", "Dusk" }) {
                        Click(w, label);
                        var active = Find<Button>(w, label);
                        var done = Find<Button>(w, "Done");
                        var footer = (Border)((DockPanel)done.Parent).Parent;
                        var picker = Find<ComboBox>(w, "Widget text size");
                        var arrow = (Border)picker.Template.FindName("ArrowTile", picker);
                        Require(arrows.Add(arrow.Background.ToString()), label + " updates the dropdown template");
                        var scrollbar = Walk(w).OfType<ScrollBar>().First(b => b.IsVisible && b.Orientation == Orientation.Vertical);
                        var thumb = Walk(scrollbar).OfType<Thumb>().First();
                        Require(thumbColors.Add(Walk(thumb).OfType<Border>().First().Background.ToString()),
                            label + " updates the visible scrollbar without reopening preferences");
                        Require(AutomationProperties.GetItemStatus(active) == "Selected" &&
                            done.Background.ToString() == active.Background.ToString() &&
                            canvases.Add(((DockPanel)w.Content).Background.ToString()) &&
                            footers.Add(footer.Background.ToString()) && inks.Add(done.Foreground.ToString()),
                            label + " recolors the open settings dialog, footer and confirmation action at 150%");
                        Require(Walk(Find<Button>(w, "Lilac")).OfType<Grid>().Any(g => g.Background != null &&
                            g.Background.ToString() == "#FFD4ADFF"), "theme previews keep their original palette");
                        if (label == "Mono" || label == "Arcade") {
                            bool mono = label == "Mono";
                            var toggle = Find<CheckBox>(w, "Show calendar and deadlines panel");
                            var track = (Border)toggle.Template.FindName("Track", toggle);
                            Require(toggle.IsChecked == true && track.Background.ToString() == (mono ? "#FF52DCAD" : "#FF63E5D0"),
                                label + " highlights enabled switches with a separate accent");
                            Require(store.Load().Options.Appearance == (mono ? "mono" : "arcade") &&
                                done.Background.ToString() == (mono ? "#FF171717" : "#FFFFD600") &&
                                done.Foreground.ToString() == (mono ? "#FFFFFFFF" : "#FF0A0A0A") &&
                                ((DockPanel)w.Content).Background.ToString() == (mono ? "#FFFAFAFA" : "#FFFFFBF0"),
                                label + " persists and applies its canvas and high-contrast confirmation action immediately");
                        }
                        if (label == "Hermès Orange")
                            Require(done.Background.ToString() == "#FFFF6900" && done.Foreground.ToString() == "#FF32190D",
                                "orange accent and ink apply to the open dialog");
                    }
                    Require(Find<Button>(w, "Done").Background.ToString() == "#FF35569B" &&
                        Find<Button>(w, "Done").Foreground.ToString() == "#FFF1F3FF" &&
                        ((DockPanel)w.Content).Background.ToString() == "#FF0D1C3D",
                        "dusk uses light text, a blue action and a dark canvas");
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
                    Click(w, "繁體中文");
                    Selected(w, "日曆視圖", "週");
                    Click(w, "個人化");
                    Require(AutomationProperties.GetAutomationId(Find<Button>(w, "街機黃")) == "Appearance-arcade",
                        "Traditional Chinese Arcade theme label");
                    Click(w, "工作區");
                    Click(w, "简体中文");
                    Tab(w, "个性化");
                    Require(AutomationProperties.GetItemStatus(Find<Button>(w, "暮云蓝")) == "已选择", "localized dusk theme survives restart");
                    Require(AutomationProperties.GetAutomationId(Find<Button>(w, "爱马仕橙")) == "Appearance-orange",
                        "localized orange theme is available");
                    Require(AutomationProperties.GetAutomationId(Find<Button>(w, "海洋蓝")) == "Appearance-blue",
                        "localized blue theme is available");
                    Require(AutomationProperties.GetAutomationId(Find<Button>(w, "墨白")) == "Appearance-mono" &&
                        AutomationProperties.GetAutomationId(Find<Button>(w, "街机黄")) == "Appearance-arcade",
                        "localized Mono and Arcade themes are available");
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
            foreach (string action in new[] { "导出备份", "恢复备份", "数据文件夹", "导入字体" })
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
                    var current = w ?? application.Windows.Cast<Window>().LastOrDefault(x => x != owner && x.IsVisible);
                    if (current != null && current.IsVisible) {
                        current.Close();
                        if (!current.IsVisible) return;
                        current.UpdateLayout();
                        var discard = Walk(current).OfType<Button>().FirstOrDefault(b => AutomationProperties.GetAutomationId(b) == "DiscardConfirm");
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
