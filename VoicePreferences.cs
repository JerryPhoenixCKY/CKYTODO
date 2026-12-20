using System.IO;
using System.Threading;
using System.Web.Script.Serialization;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;

namespace Dayfold
{
    public static partial class Editors
    {
        private static TextBlock VoiceText(string text, bool bold = false)
        {
            return new TextBlock { Text = text, TextWrapping = TextWrapping.Wrap, FontSize = bold ? 13 : 12,
                Foreground = bold ? Ink : Muted, FontWeight = bold ? FontWeights.Bold : Brand.BodyWeight,
                VerticalAlignment = VerticalAlignment.Center };
        }

        private sealed class VoiceFormat
        {
            public string id { get; set; }
            public string zh { get; set; }
            public string en { get; set; }
            public string url { get; set; }
            public string path { get; set; }
            public string[] models { get; set; }
        }

        private sealed class VoiceCatalog
        {
            public VoiceFormat[] speech { get; set; }
            public VoiceFormat[] chat { get; set; }

            // Both desktop clients ship exactly the same presets. Read only the JSON object.
            internal static VoiceCatalog Read()
            {
                using (var reader = new StreamReader(typeof(Editors).Assembly.GetManifestResourceStream("voice-models.js"))) {
                    string script = reader.ReadToEnd();
                    int start = script.IndexOf('{');
                    return new JavaScriptSerializer().Deserialize<VoiceCatalog>(
                        script.Substring(start, script.LastIndexOf('}') - start + 1));
                }
            }
        }

        private sealed class ProviderFields
        {
            internal readonly StackPanel Card = new StackPanel();
            internal readonly Grid Credentials;
            internal readonly TextBox Url;
            internal readonly PasswordBox Key;
            internal readonly ComboBox Protocol, Model;
            internal readonly Button Fetch;
            internal readonly TextBlock Result = VoiceText("");
            internal VoiceFormat Format { get; private set; }
            internal event Action Changed;
            readonly TextBlock keyLabel = VoiceText(""), route = VoiceText("");
            readonly VoiceFormat[] formats;
            CancellationTokenSource pending;
            string savedUrl, savedKey;
            bool binding, discovered;

            static Grid Pair(FrameworkElement a, FrameworkElement b, double fraction)
            {
                var row = new Grid();
                row.ColumnDefinitions.Add(new ColumnDefinition());
                row.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(fraction, GridUnitType.Star) });
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                row.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                row.Children.Add(a); row.Children.Add(b);
                row.SizeChanged += delegate {
                    bool compact = row.ActualWidth < 418;
                    Grid.SetColumnSpan(a, compact ? 2 : 1);
                    Grid.SetColumnSpan(b, compact ? 2 : 1);
                    Grid.SetColumn(b, compact ? 0 : 1);
                    Grid.SetRow(b, compact ? 1 : 0);
                    b.Margin = compact ? new Thickness(0, 5, 0, 0) : new Thickness(10, 0, 0, 0);
                };
                return row;
            }

            static StackPanel Field(TextBlock label, FrameworkElement input)
            {
                var field = new StackPanel();
                label.Margin = new Thickness(0, 0, 0, 3);
                field.Children.Add(label);
                field.Children.Add(input);
                return field;
            }

            internal ProviderFields(bool speech, VoiceFormat[] options, VoiceConfig initial, CheckBox shared, TextBlock warning)
            {
                formats = options;
                string title = speech ? UiLang.Pick("语音转写", "Transcription") : UiLang.Pick("任务解析", "Task extraction");
                string modelLabel = speech ? UiLang.Pick("转写模型", "Speech model") : UiLang.Pick("解析模型", "Task model");
                string formatLabel = speech ? UiLang.Pick("转写接口格式", "Speech API format") : UiLang.Pick("解析接口格式", "Task API format");
                var heading = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
                heading.Children.Add(VoiceText((speech ? "01   " : "02   ") + title, true));
                route.Foreground = DialogTheme.Link;
                route.FontSize = 11;
                route.Margin = new Thickness(0, 2, 0, 0);
                heading.Children.Add(route);
                Protocol = Choices(options.Select(p => UiLang.Pick(p.zh, p.en)), 0, formatLabel);
                Protocol.ToolTip = formatLabel;
                Card.Children.Add(Pair(heading, Protocol, 1.7));
                if (shared != null) { Card.Children.Add(shared); Card.Children.Add(warning); }

                Url = Input("", title + UiLang.Pick(" API 基础地址", " API base URL"));
                Url.MaxLength = 1024;
                Url.FontSize = 13;
                Key = new PasswordBox { Background = DialogTheme.Surface, Foreground = Ink, BorderBrush = DialogTheme.FieldLine,
                    CaretBrush = DialogTheme.Link,
                    BorderThickness = new Thickness(1), Padding = new Thickness(9, 3, 9, 3), MinHeight = 36,
                    VerticalContentAlignment = VerticalAlignment.Center, MaxLength = 4096 };
                AutomationProperties.SetName(Key, title + " API Key");
                Credentials = Pair(Field(VoiceText(UiLang.Pick("API 地址", "API URL")), Url), Field(keyLabel, Key), .88);
                Credentials.Margin = new Thickness(0, 7, 0, 0);
                Card.Children.Add(Credentials);

                Model = Choices(options[0].models, 0, modelLabel);
                Model.IsEditable = true;
                Model.IsTextSearchEnabled = false;
                Model.StaysOpenOnEdit = false;
                Model.ToolTip = UiLang.Pick("从列表选择或直接输入模型 ID", "Choose a model or type its ID");
                Fetch = Action(UiLang.Pick("获取模型", "Fetch models"), Tint, Ink);
                Fetch.FontSize = 12;
                Fetch.MinHeight = 34;
                Fetch.Margin = new Thickness(8, 0, 0, 0);
                AutomationProperties.SetName(Fetch, speech ? UiLang.Pick("获取转写模型", "Fetch speech models") :
                    UiLang.Pick("获取解析模型", "Fetch task models"));
                var picker = new DockPanel();
                DockPanel.SetDock(Fetch, Dock.Right); picker.Children.Add(Fetch);
                picker.Children.Add(Model);
                var field = Field(VoiceText(modelLabel + UiLang.Pick("  ·  可直接输入模型 ID", "  ·  or type a model ID")), picker);
                field.Margin = new Thickness(0, 7, 0, 0);
                Card.Children.Add(field);
                Result.Margin = new Thickness(0, 4, 0, 0);
                Card.Children.Add(Result);

                Bind(speech, initial);
                Protocol.SelectionChanged += delegate {
                    if (binding || Protocol.SelectedIndex < 0) return;
                    var old = Format;
                    SetFormat(options[Protocol.SelectedIndex]);
                    if (old.url != Format.url) {
                        Url.Text = Format.url;
                        Key.Clear();
                    } else {
                        try { Url.Text = VoiceConfig.NormalizeUrl(Url.Text, old.id); }
                        catch (InvalidOperationException) { }
                    }
                    string model = Model.Text.Trim();
                    Models(Format.models, old.url == Format.url && model != "" ? model : Format.models[0]);
                    Invalidate();
                };
                Url.TextChanged += delegate {
                    if (binding) return;
                    Key.Clear();
                    string pasted = VoiceConfig.PastedModel(Url.Text, Format.id);
                    if (pasted.Length != 0) Model.Text = pasted;
                    Invalidate();
                };
                Key.PasswordChanged += delegate { if (!binding) Invalidate(); };
            }

            void SetFormat(VoiceFormat format)
            {
                Format = format;
                route.Text = format.path;
            }

            void Models(string[] values, string model)
            {
                Model.ItemsSource = values;
                Model.SelectedIndex = Array.IndexOf(values, model);
                Model.Text = model;
            }

            internal void Bind(bool speech, VoiceConfig config)
            {
                binding = true;
                Cancel();
                var id = speech ? config.SpeechFormat : config.ChatFormat;
                SetFormat(formats.FirstOrDefault(f => f.id == id) ?? formats[0]);
                Protocol.SelectedIndex = Array.IndexOf(formats, Format);
                savedUrl = Url.Text = speech ? config.SpeechUrl : config.ChatUrl;
                savedKey = speech ? config.SpeechKey : config.ChatKey;
                Key.Clear();
                Models(Format.models, speech ? config.SpeechModel : config.ChatModel);
                UpdateLabel();
                binding = false;
            }

            bool SameAddress {
                get {
                    try { return VoiceConfig.NormalizeUrl(Url.Text, Format.id) == savedUrl; }
                    catch (InvalidOperationException) { return false; }
                }
            }
            internal bool HasKey { get { return !String.IsNullOrEmpty(savedKey) || Key.Password.Length > 0; } }
            internal string Secret { get { return Key.Password.Length == 0 && SameAddress ? savedKey : Key.Password.Trim(); } }

            void UpdateLabel()
            {
                keyLabel.Text = "API Key" + (String.IsNullOrEmpty(savedKey) || Key.Password.Length > 0 ? "" : SameAddress ?
                    UiLang.Pick("  ·  已保存，留空保留", "  ·  Saved, blank to keep") :
                    UiLang.Pick("  ·  请重新填写", "  ·  Enter a new key"));
            }

            void Invalidate()
            {
                Cancel();
                UpdateLabel();
                if (Changed != null) Changed();
            }

            internal void Cancel()
            {
                var old = pending;
                pending = null;
                if (old != null) old.Cancel();
                Fetch.IsEnabled = true;
                Result.Visibility = Visibility.Collapsed;
                if (discovered) { Models(Format.models, Model.Text); discovered = false; }
            }

            internal async void Discover(bool speech, Func<VoiceConfig> draft)
            {
                if (pending != null) return;
                using (var source = new CancellationTokenSource()) {
                    pending = source;
                    Fetch.IsEnabled = false;
                    Result.Foreground = DialogTheme.Link;
                    Result.Visibility = Visibility.Visible;
                    Result.Text = UiLang.Pick("正在获取可用模型…", "Fetching available models…");
                    try {
                        var ids = await VoiceService.ModelsAsync(draft(), speech, source.Token);
                        if (source != pending) return;
                        Models(ids.Concat(Format.models).Distinct().ToArray(), Model.Text);
                        discovered = true;
                        Result.Text = String.Format(UiLang.Pick("已将服务返回的 {0} 个模型放在列表前面，请确认所选模型支持此用途。",
                            "{0} models from this service appear first. Check that your model supports this step."), ids.Length);
                    } catch (Exception error) {
                        if (source != pending) return;
                        Result.Foreground = DialogTheme.Error;
                        Result.Text = error is InvalidOperationException ? error.Message :
                            UiLang.Pick("无法获取列表，仍可手动填写模型 ID。", "Cannot fetch models. You can still type a model ID.");
                    } finally {
                        if (source == pending) { pending = null; Fetch.IsEnabled = true; Result.BringIntoView(); }
                    }
                }
            }
        }

        internal sealed class VoiceSettingsForm
        {
            static readonly VoiceCatalog catalog = VoiceCatalog.Read();
            internal readonly StackPanel Panel = new StackPanel();
            readonly TextBlock status = VoiceText(""), warning = VoiceText("");
            readonly ProviderFields speech, chat;
            readonly CheckBox shared;
            readonly Button clear;
            bool confirm;

            internal VoiceSettingsForm()
            {
                VoiceConfig config;
                try { config = VoiceConfig.Load(); }
                catch (InvalidOperationException error) { config = new VoiceConfig(); Report(error.Message, true); }
                var intro = VoiceText(UiLang.Pick(
                    "可填基础地址或完整接口地址。密钥仅在本机加密保存，不随任务备份。转写服务接收录音。需要解析时，解析服务接收转写文本和本地时间。服务商可能收费。",
                    "Enter a base URL or full endpoint. Keys are encrypted on this device and excluded from backups. Audio goes to transcription. When needed, extraction receives the transcript and local time. Provider fees may apply."));
                intro.Margin = new Thickness(0, 2, 0, 10);
                Panel.Children.Add(intro);
                shared = new CheckBox { Style = DialogTheme.Style("Setting"), IsChecked = config.Shared,
                    Content = VoiceText(UiLang.Pick("沿用转写的地址和密钥", "Use the same URL and key as transcription"), true),
                    Margin = new Thickness(0, 6, 0, 0) };
                AutomationProperties.SetName(shared, ((TextBlock)shared.Content).Text);
                warning.Margin = new Thickness(0, 6, 0, 0);
                speech = new ProviderFields(true, catalog.speech, config, null, null);
                chat = new ProviderFields(false, catalog.chat, config, shared, warning);
                shared.Click += delegate { Edited(); chat.Cancel(); Toggle(); };
                speech.Changed += delegate { Edited(); if (shared.IsChecked == true) chat.Cancel(); Toggle(); };
                chat.Changed += delegate { Edited(); Toggle(); };
                speech.Fetch.Click += delegate { Edited(); speech.Discover(true, Draft); };
                chat.Fetch.Click += delegate { Edited(); chat.Discover(false, Draft); };
                Panel.Unloaded += delegate { speech.Cancel(); chat.Cancel(); };
                Toggle();
                foreach (var fields in new[] { speech, chat }) {
                    fields.Model.AddHandler(System.Windows.Controls.Primitives.TextBoxBase.TextChangedEvent,
                        new TextChangedEventHandler(delegate { Edited(); }));
                    Panel.Children.Add(new Border { Background = DialogTheme.Surface, BorderBrush = DialogTheme.FieldLine,
                        BorderThickness = new Thickness(1), Padding = new Thickness(12, 10, 12, 10),
                        Margin = new Thickness(0, 0, 0, 9), Child = fields.Card });
                }
                clear = Action(UiLang.Pick("清除配置", "Clear settings"), DialogTheme.Surface, DialogTheme.Error);
                clear.HorizontalAlignment = HorizontalAlignment.Left;
                clear.Click += delegate {
                    if (!confirm) {
                        confirm = true;
                        clear.Content = UiLang.Pick("确认清除", "Confirm clear");
                        Report(UiLang.Pick("再次点击会移除两组密钥并重置模型。", "Click again to remove both keys and reset models."), true);
                        return;
                    }
                    try {
                        VoiceConfig.Clear();
                        Bind(new VoiceConfig());
                        Report(UiLang.Pick("已清除本机配置。", "Local settings cleared."), false);
                    } catch { Report(UiLang.Pick("清除失败，请检查本机文件权限。", "Could not clear settings. Check file permissions."), true); }
                };
                status.Margin = new Thickness(0, 3, 0, 6);
                Panel.Children.Add(clear);
                Panel.Children.Add(status);
            }

            void Toggle()
            {
                bool allowed = VoiceConfig.CanShare(speech.Format.id, chat.Format.id);
                shared.Visibility = allowed ? Visibility.Visible : Visibility.Collapsed;
                if (!allowed) shared.IsChecked = false;
                bool reuse = shared.IsChecked == true;
                chat.Credentials.Visibility = reuse ? Visibility.Collapsed : Visibility.Visible;
                warning.Visibility = !allowed || (reuse && chat.HasKey) ? Visibility.Visible : Visibility.Collapsed;
                warning.Foreground = allowed ? DialogTheme.Error : Muted;
                warning.Text = allowed ? UiLang.Pick("保存后会移除单独的解析密钥。", "Saving will remove the separate task key.") :
                    UiLang.Pick("两种接口不同，请单独填写解析服务的地址和密钥。", "These formats need separate credentials. Enter the task service URL and key below.");
            }

            void Report(string text, bool failed)
            {
                status.Text = text;
                status.Foreground = failed ? DialogTheme.Error : DialogTheme.Link;
                status.BringIntoView();
            }

            void Edited()
            {
                status.Text = "";
                if (!confirm) return;
                confirm = false;
                clear.Content = UiLang.Pick("清除配置", "Clear settings");
            }

            void Bind(VoiceConfig config)
            {
                Edited();
                speech.Bind(true, config);
                chat.Bind(false, config);
                shared.IsChecked = config.Shared;
                Toggle();
            }

            VoiceConfig Draft()
            {
                var config = VoiceConfig.Load();
                config.SpeechFormat = speech.Format.id; config.ChatFormat = chat.Format.id;
                config.SpeechUrl = speech.Url.Text; config.SpeechKey = speech.Secret;
                config.SpeechModel = speech.Model.Text; config.ChatModel = chat.Model.Text;
                config.Shared = shared.IsChecked == true;
                config.ChatUrl = config.Shared ? chat.Format.url : chat.Url.Text;
                config.ChatKey = config.Shared ? "" : chat.Secret;
                return config;
            }

            internal bool Save()
            {
                Edited();
                try {
                    var config = Draft();
                    config.Save();
                    Bind(config);
                    // Preserve partial settings, but keep the form open when reached from the mic.
                    foreach (bool isSpeech in new[] { true, false }) {
                        try { config.Validate(isSpeech); }
                        catch (InvalidOperationException error) {
                            string step = isSpeech ? UiLang.Pick("语音转写", "transcription") : UiLang.Pick("任务解析", "task extraction");
                            Report(String.Format(UiLang.Pick("已保存。录音前请补全{0}配置。", "Saved. Finish setting up {0} before recording. "), step) +
                                error.Message, true);
                            return false;
                        }
                    }
                    Report(UiLang.Pick("配置已在本机保存。", "Settings saved on this device."), false);
                    return true;
                } catch (InvalidOperationException error) { Report(error.Message, true); }
                catch { Report(UiLang.Pick("无法保存语音设置。", "Could not save voice settings."), true); }
                return false;
            }
        }
    }
}
