using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Input;
using System.Windows.Threading;

namespace Dayfold
{
    public static partial class Editors
    {
        static FrameworkElement Microphone()
        {
            // A stepped grille and yoke, drawn in DIPs for all display scales.
            return new System.Windows.Shapes.Path {
                Fill = DialogTheme.OnAccent, Stretch = Stretch.Uniform, Width = 16, Height = 20, SnapsToDevicePixels = true,
                Data = Geometry.Parse("F0 M5,0 H11 V1.5 H12.5 V10 H11 V11.5 H5 V10 H3.5 V1.5 H5 Z " +
                    "M6,3 H10 V4.5 H6 Z M6,6 H10 V7.5 H6 Z " +
                    "M0,8 H2 V11 H4 V13 H12 V11 H14 V8 H16 V12 H14 V14 H12 V15 H9 V18 H12 V20 H4 V18 H7 V15 H4 V14 H2 V12 H0 Z")
            };
        }

        private sealed class VoiceEntry
        {
            internal readonly StackPanel Panel = new StackPanel();
            readonly Button mic = Action("", Accent, Ink);
            readonly TextBlock review = VoiceText("");
            readonly TextBox title;
            readonly EditorDialog editor;
            readonly VoiceHint hint;
            readonly Action<Window> settings;
            readonly Func<IVoiceRecorder> create;
            readonly DispatcherTimer clock = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(250) };
            readonly Stopwatch elapsed = new Stopwatch();
            IVoiceRecorder recorder;
            VoiceConfig config;
            byte[] audio;
            DateTimeOffset stoppedAt;
            string transcript;
            CancellationTokenSource pending;
            Action<VoiceDraft> fill;
            DueField dueField;
            bool busy;

            internal VoiceEntry(EditorDialog editor, TextBox title, Action<Window> settings, Func<IVoiceRecorder> create)
            {
                this.editor = editor; this.title = title; this.settings = settings;
                this.create = create ?? (() => new VoiceRecorder());
                var row = new Grid();
                title.Padding = new Thickness(9, 4, 52, 4);
                row.Children.Add(title);
                mic.MinHeight = 0; mic.Width = 39; mic.Height = 32;
                mic.Padding = new Thickness(3); mic.Margin = new Thickness(0, 0, 6, 0);
                mic.HorizontalAlignment = HorizontalAlignment.Right;
                AutomationProperties.SetAutomationId(mic, "VoiceInput");
                row.Children.Add(mic);
                Panel.Children.Add(row);
                review.Margin = new Thickness(0, 6, 0, 0);
                review.Visibility = Visibility.Collapsed;
                Panel.Children.Add(review);
                hint = new VoiceHint(editor, mic, Cancel);
                Idle();
                mic.Click += delegate {
                    if (pending != null) return;
                    if (recorder != null) Stop(true);
                    else if (busy) Process();
                    else if (hint.Visible) Cancel();
                    else Start();
                };
                clock.Tick += delegate {
                    if (recorder == null) return;
                    if (elapsed.Elapsed.TotalMinutes >= 5) Stop(false);
                    else hint.Elapsed(elapsed.Elapsed);
                };
                editor.Window.PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                    if (hint.Visible && e.Key == Key.Escape) {
                        e.Handled = true;
                        Cancel(); mic.Focus();
                    }
                };
                editor.Window.PreviewMouseDown += delegate {
                    if (!busy && hint.Visible && !hint.ContainsMouse) Cancel();
                };
                editor.scroll.ScrollChanged += delegate(object sender, ScrollChangedEventArgs e) {
                    if (!hint.Visible || e.OriginalSource != editor.scroll || e.VerticalChange == 0) return;
                    if (busy) editor.scroll.ScrollToTop(); else Cancel();
                };
                editor.Window.StateChanged += delegate {
                    if (editor.Window.WindowState == WindowState.Minimized) Cancel();
                };
                editor.Window.Closing += delegate { Cancel(); };
                editor.Window.Closed += delegate { Cancel(); };
            }

            void Icon(FrameworkElement image, Brush color, string label)
            {
                mic.Content = image;
                mic.Background = color;
                mic.ToolTip = label;
                AutomationProperties.SetName(mic, label);
            }

            void Idle()
            {
                Icon(Microphone(), Accent, UiLang.Pick("语音输入", "Voice input"));
            }

            void LockFields(bool value)
            {
                if (busy == value) return;
                busy = value;
                title.IsReadOnly = value;
                editor.save.IsEnabled = !value;
                // Keep the title and its stop button available while processing.
                foreach (UIElement group in editor.body.Children.Cast<UIElement>().Skip(1))
                    group.IsEnabled = !value;
            }

            void Cancel()
            {
                if (pending != null) {
                    var request = pending; pending = null;
                    request.Cancel();
                }
                clock.Stop();
                if (recorder != null) { recorder.Dispose(); recorder = null; }
                ReleaseAudio();
                config = null;
                transcript = null;
                hint.Hide();
                if (busy) {
                    mic.IsEnabled = true;
                    LockFields(false);
                    Idle();
                }
            }

            void ReleaseAudio()
            {
                if (audio != null) { Array.Clear(audio, 0, audio.Length); audio = null; }
            }

            void OfferSettings()
            {
                if (settings == null) return;
                hint.Offer(UiLang.Pick("前往设置 → 语音与 AI", "Go to Settings → Voice & AI"), "VoiceSettingsLink", delegate {
                    Cancel();
                    settings(editor.Window);
                    mic.Focus();
                });
            }

            void Start()
            {
                try {
                    config = VoiceConfig.Load();
                    config.Validate(true);
                    config.Validate(false);
                } catch (InvalidOperationException error) {
                    config = null;
                    hint.Show(UiLang.Pick("请先配置 API", "Set up your API first"), false, UiLang.Pick("关闭提示", "Dismiss"));
                    hint.Lines(error.Message);
                    OfferSettings();
                    return;
                }
                try {
                    recorder = create();
                    recorder.Start();
                    LockFields(true);
                    editor.scroll.ScrollToTop();
                    bool themed = Personalization.Current.Mono || Personalization.Current.Arcade;
                    var stop = new System.Windows.Shapes.Path {
                        Fill = themed ? DialogTheme.Error : DialogTheme.Paint("#771039"), Width = 23, Height = 16, Stretch = Stretch.Uniform,
                        Data = Geometry.Parse("M0,5 H2 V11 H0 Z M4,2 H6 V14 H4 Z M8,3 H18 V13 H8 Z M20,2 H22 V14 H20 Z M24,5 H26 V11 H24 Z")
                    };
                    Icon(stop, themed ? DialogTheme.DangerFill : DialogTheme.Paint(Brand.Rose), UiLang.Pick("停止录音并填入草稿", "Stop recording and fill draft"));
                    hint.Show(UiLang.Pick("正在录音", "Recording"), true, UiLang.Pick("取消录音", "Discard recording"));
                    elapsed.Restart(); hint.Elapsed(TimeSpan.Zero); clock.Start();
                } catch (Exception error) { Cancel(); Failure(error); }
            }

            async void Stop(bool send)
            {
                stoppedAt = DateTimeOffset.Now;
                clock.Stop();
                using (var request = new CancellationTokenSource()) {
                    pending = request;
                    try {
                        using (var current = recorder) {
                            recorder = null;
                            var capture = current as IAsyncVoiceRecorder;
                            if (capture == null) audio = current.Stop();
                            else {
                                var work = capture.StopAsync();
                                if (!work.IsCompleted) Progress(UiLang.Pick("正在处理录音…", "Preparing audio…"));
                                var bytes = await work;
                                if (pending != request) {
                                    Array.Clear(bytes, 0, bytes.Length);
                                    return;
                                }
                                audio = bytes;
                            }
                        }
                    } catch (Exception error) {
                        if (pending != request) return;
                        Cancel(); Failure(error); return;
                    }
                    pending = null;
                    mic.IsEnabled = true;
                }
                if (send) Process();
                else {
                    hint.Show(UiLang.Pick("已录满 5 分钟", "Five minutes recorded"), false, UiLang.Pick("丢弃录音", "Discard"));
                    Retry();
                }
            }

            void Retry()
            {
                string label = UiLang.Pick("继续填入草稿", "Continue filling draft");
                Icon(Microphone(), Accent, label);
                hint.Offer(label, "VoiceRetry", Process);
            }

            void Failure(Exception error)
            {
                hint.Show(UiLang.Pick("语音输入未完成", "Voice input incomplete"), false, UiLang.Pick("关闭提示", "Dismiss"));
                hint.Lines(error is InvalidOperationException || error is InvalidDataException ? error.Message :
                    UiLang.Pick("请检查麦克风或服务配置后重试。", "Check the microphone or API settings and retry."));
                if (busy) { Retry(); OfferSettings(); }
            }

            void Progress(string message)
            {
                Icon(VoiceText("•••", true), DialogTheme.Selected, message);
                mic.IsEnabled = false;
                hint.Show(message, false, UiLang.Pick("取消处理", "Cancel request"));
                hint.Lines(UiLang.Pick("完成后请核对草稿，再创建任务。", "Review the draft before creating the task."));
            }

            async void Process()
            {
                if (pending != null || !busy || (audio == null && transcript == null)) return;
                using (var request = new CancellationTokenSource()) {
                    pending = request;
                    VoiceDraft proposal;
                    try {
                        if (audio != null) {
                            Progress(UiLang.Pick("正在转写录音…", "Transcribing…"));
                            var text = await VoiceService.TranscribeAsync(config, audio, request.Token);
                            if (pending != request) return;
                            ReleaseAudio();
                            transcript = text;
                        }
                        var now = stoppedAt;
                        var answer = VoiceDraft.QuickTask(transcript);
                        if (answer == null) {
                            Progress(UiLang.Pick("正在整理待办…", "Preparing your task…"));
                            answer = await VoiceService.ParseAsync(config, VoiceDraft.Prompt(now), transcript, request.Token);
                        }
                        if (pending != request) return;
                        DateTime anchor;
                        proposal = VoiceDraft.ParseAt(answer, ParseDate(dueField.DateBox, out anchor) ? (DateTime?)anchor : null, now.DateTime, transcript);
                    } catch (Exception error) {
                        if (pending != request) return;
                        pending = null; mic.IsEnabled = true;
                        Failure(error);
                        return;
                    }
                    pending = null;
                    Cancel();
                    fill(proposal);
                }
            }

            internal void Bind(List<TodoList> lists, ComboBox category,
                ComboBox priority, DueField due, RecurrenceField repeat, ComboBox reminder, List<int> leads,
                TextBox notes, TextBox tags, StepEditor steps)
            {
                dueField = due;
                fill = data => {
                    title.Text = data.Title;
                    if (data.Priority.HasValue) priority.SelectedIndex = data.Priority.Value;
                    if (data.Date != null) due.DateBox.Text = data.Date;
                    if (data.Time != null) due.Clock.Text = data.Time;
                    if (data.Rule != null) repeat.Apply(data.Rule);
                    if (data.Reminder.HasValue) {
                        int minutes = data.Reminder.Value;
                        if (!leads.Contains(minutes)) {
                            leads.Add(minutes);
                            reminder.ItemsSource = leads.Select(ReminderLabel).ToList();
                        }
                        reminder.SelectedIndex = leads.IndexOf(minutes);
                    }
                    if (data.Notes != null && !notes.Text.Contains(data.Notes))
                        notes.Text = Join(notes.Text, data.Notes, Environment.NewLine);
                    foreach (string tag in data.Tags)
                        if (!tags.Text.Split(' ', ',', '，', ';', '；').Contains(tag)) tags.Text = Join(tags.Text, tag, " ");
                    if (data.Steps.Length != 0) steps.AddSteps(data.Steps);
                    bool missing = false;
                    if (data.ListName != null) {
                        var match = VoiceDraft.SpokenList(lists, data.ListName);
                        if (match != null) category.SelectedIndex = lists.IndexOf(match);
                        else missing = true;
                    }
                    review.Foreground = missing ? DialogTheme.Error : DialogTheme.Link;
                    review.Text = missing ? UiLang.Pick("未匹配到唯一清单，已保留原选择。请核对后创建。",
                        "No unique list match. Check the current list before creating.") :
                        UiLang.Pick("AI 已填入草稿，请核对时间和重复安排。", "AI draft ready. Check the date, time and repeat settings.");
                    review.Visibility = Visibility.Visible;
                    title.Focus(); title.BringIntoView();
                };
            }

            static string Join(string before, string after, string separator)
            {
                return String.IsNullOrWhiteSpace(before) ? after : before.TrimEnd() + separator + after;
            }
        }
    }
}
