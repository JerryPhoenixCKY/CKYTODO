using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;

namespace Dayfold
{
    public sealed partial class MainWindow
    {
        bool sourcesOpen, importingFile;
        string importNotice;

        static string PickCalendarPath(Window owner)
        {
            var dialog = new Microsoft.Win32.OpenFileDialog {
                Filter = UiLang.Pick("日历与课表 (*.ics;*.zip)|*.ics;*.zip|iCalendar 日历 (*.ics)|*.ics|课表压缩包 (*.zip)|*.zip", "Calendars and timetables (*.ics;*.zip)|*.ics;*.zip|iCalendar (*.ics)|*.ics|Timetable ZIP (*.zip)|*.zip"),
                CheckFileExists = true, Title = UiLang.Pick("导入课表或日历", "Import a timetable or calendar")
            };
            return dialog.ShowDialog(owner) == true ? dialog.FileName : null;
        }

        bool SaveCalendarFile(Window owner, string path, string content)
        {
            string name = Path.GetFileNameWithoutExtension(path);
            var previous = app.State.ScheduleSources.FirstOrDefault(s => String.IsNullOrEmpty(s.Url) &&
                String.Equals(name, s.Name, StringComparison.OrdinalIgnoreCase));
            if (previous != null && previous.Content.Replace("\r\n", "\n") != content.Replace("\r\n", "\n") &&
                MessageBox.Show(owner, string.Format(UiLang.Pick("用选中的文件更新「{0}」？", "Update “{0}” with the selected file?"), previous.Name), UiLang.Pick("更新同名课表", "Update Timetable"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return false;
            return SaveCalendar(name, "", content, previous);
        }

        static string ImportError(Exception error)
        {
            return error is InvalidDataException || error is FormatException || error is ArgumentException ? error.Message :
                UiLang.Pick("无法导入日历，请检查文件、订阅链接和网络后重试。", "Could not import this calendar. Check the file, subscription URL and network connection, then try again.");
        }

        async void ImportFromCalendar()
        {
            if (importingFile || sourcesOpen) return;
            string path = PickCalendarPath(this);
            if (path == null) return;
            var token = scheduleLifetime.Token;
            importingFile = true;
            importNotice = UiLang.Pick("正在导入课表…", "Importing timetable…"); RefreshView();
            try {
                string content = await Task.Run(() => ScheduleTransfer.FromFile(path, token), token);
                if (token.IsCancellationRequested) return;
                importNotice = SaveCalendarFile(this, path, content) ? null : UiLang.Pick("已保留原有日程。", "Existing events were kept.");
            }
            catch (Exception error) { if (!token.IsCancellationRequested) importNotice = ImportError(error); }
            finally {
                importingFile = false;
                if (!token.IsCancellationRequested && view == "calendar") RefreshView();
            }
        }

        Window ScheduleDialog(string title, int width, int height)
        {
            var dialog = new Window {
                Owner = this, Title = title + " · CKYTODO", WindowStartupLocation = WindowStartupLocation.CenterOwner,
                FontFamily = Brand.Font, FontWeight = Brand.BodyWeight, Background = B(Paper), ShowInTaskbar = false, UseLayoutRounding = true,
                Language = System.Windows.Markup.XmlLanguage.GetLanguage(UiLang.Culture.Name)
            };
            var area = WindowWorkArea.For(dialog);
            dialog.Width = Math.Min(width, area.Width); dialog.Height = Math.Min(height, area.Height);
            dialog.MinWidth = Math.Min(330, area.Width); dialog.MinHeight = Math.Min(290, area.Height);
            return dialog;
        }

        static bool SameSource(ScheduleSource saved, ScheduleSource expected)
        {
            return saved != null && saved.Id == expected.Id && saved.Url == expected.Url &&
                saved.Content == expected.Content && saved.UpdatedUtc == expected.UpdatedUtc;
        }

        bool SaveCalendar(string name, string url, string content, ScheduleSource expected = null)
        {
            var current = app.State.ScheduleSources;
            var previous = expected == null ?
                current.FirstOrDefault(s => String.IsNullOrEmpty(url) ? String.IsNullOrEmpty(s.Url) &&
                    String.Equals(name, s.Name, StringComparison.OrdinalIgnoreCase) : s.Url == url) :
                current.FirstOrDefault(s => s.Id == expected.Id);
            if (expected != null && !SameSource(previous, expected)) return false;
            if (previous == null && current.Count >= 32) throw new InvalidDataException(UiLang.Pick("最多可添加 32 个日程来源。", "You can add up to 32 calendar sources."));
            if (current.Sum(s => (long)s.Content.Length) - (previous == null ? 0 : previous.Content.Length) + content.Length > 16L * 1024 * 1024)
                throw new InvalidDataException(UiLang.Pick("所有日程来源的总容量已达上限，请先移除不用的来源。", "Calendar storage is full. Remove unused sources and try again."));
            var next = new ScheduleSource {
                Id = previous == null ? Guid.NewGuid().ToString("N") : previous.Id,
                Name = name, Url = url ?? "", Content = content,
                UpdatedUtc = DateTimeOffset.UtcNow.ToString("yyyy-MM-dd'T'HH:mm:ss.fff'Z'", CultureInfo.InvariantCulture)
            };
            staleFailures.Remove(next.Id);
            return app.Commit(s => {
                if (previous == null) s.ScheduleSources.Add(next);
                else s.ScheduleSources[s.ScheduleSources.FindIndex(x => x.Id == previous.Id)] = next;
            });
        }

        async void RefreshStaleSources()
        {
            if (refreshRunning || sourcesOpen || scheduleLifetime.IsCancellationRequested) return;
            var now = DateTimeOffset.UtcNow;
            var source = app.State.ScheduleSources.FirstOrDefault(s => {
                DateTimeOffset updated, attempt;
                return !String.IsNullOrEmpty(s.Url) &&
                    (!DateTimeOffset.TryParse(s.UpdatedUtc, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out updated) || now - updated >= TimeSpan.FromHours(6)) &&
                    (!refreshAttempts.TryGetValue(s.Id, out attempt) || now - attempt >= TimeSpan.FromMinutes(10));
            });
            if (source == null) return;
            refreshRunning = true; refreshAttempts[source.Id] = now;
            try {
                await System.Windows.Threading.Dispatcher.Yield(System.Windows.Threading.DispatcherPriority.Background);
                var token = scheduleLifetime.Token;
                var content = await Task.Run(() => ScheduleTransfer.FromUrl(ScheduleTransfer.Address(source.Url), token), token);
                if (!token.IsCancellationRequested) SaveCalendar(source.Name, source.Url, content, source);
            }
            catch (OperationCanceledException) { }
            catch (Exception) {
                staleFailures.Add(source.Id);
                if (view == "calendar" && !scheduleLifetime.IsCancellationRequested) RefreshView();
            }
            finally {
                refreshRunning = false;
                if (!scheduleLifetime.IsCancellationRequested && IsVisible && view == "calendar") RefreshStaleSources();
            }
        }

        void OpenScheduleManager()
        {
            if (sourcesOpen || importingFile) return;
            importNotice = null;
            sourcesOpen = true;
            try { new ScheduleManager(this).Show(); }
            finally { sourcesOpen = false; }
        }

        sealed class ScheduleManager
        {
            readonly MainWindow host;
            readonly Window dialog;
            readonly StackPanel body = new StackPanel { Margin = new Thickness(20) };
            readonly StackPanel sources = new StackPanel();
            readonly PasswordBox link = new PasswordBox();
            readonly TextBox name = new TextBox();
            readonly TextBlock status = Wrapped("", 13, Soft);
            readonly CancellationTokenSource operation = new CancellationTokenSource();
            bool busy;

            public ScheduleManager(MainWindow host)
            {
                this.host = host;
                dialog = host.ScheduleDialog(UiLang.Pick("日程来源", "Calendar Sources"), 575, 600);
                body.Children.Add(Wrapped(UiLang.Pick("日程来源", "Calendar Sources"), 24, Ink, true));
                AddLabel(UiLang.Pick("可直接导入 .ics 文件或包含多个 .ics 的 ZIP 课表，也可添加订阅。重新导入同名文件可更新课表。", "Import an .ics file or a ZIP containing several .ics files, or add a subscription. Import a file with the same name to update a timetable."), 13);
                AddAction(body, UiLang.Pick("导入课表文件", "Import Timetable"), PickFile, true);
                AddLabel(UiLang.Pick("订阅链接（HTTPS / webcal）", "Subscription URL (HTTPS or webcal)"), 14);
                Input(link, UiLang.Pick("日历订阅链接", "Calendar subscription URL"));
                AddLabel(UiLang.Pick("订阅名称（可选）", "Subscription name (optional)"), 13); Input(name, UiLang.Pick("订阅名称", "Subscription name"));
                // Validate the complete pasted URL before any request; truncating it can change a private token.
                name.MaxLength = 120;
                AddAction(body, UiLang.Pick("添加订阅", "Subscribe"), Subscribe, true);
                AddLabel(UiLang.Pick("订阅每 6 小时可在打开日历时自动刷新，也可手动刷新。私密链接会随 CKYTODO 备份保存。", "Opening Calendar refreshes subscriptions that are at least 6 hours old. You can also refresh manually. Full CKYTODO backups include private URLs."), 12);
                status.Margin = new Thickness(0, 7, 0, 5); body.Children.Add(status);
                body.Children.Add(Line(new Thickness(0, 8, 0, 10)));
                body.Children.Add(Wrapped(UiLang.Pick("已添加的日历", "Your calendars"), 17, Ink, true)); body.Children.Add(sources);
                dialog.Content = Scroll(body); TextScale.Apply(body, host.app.State.Options.FontScalePercent);
                dialog.Closed += delegate { operation.Cancel(); host.app.Changed -= DrawSources; };
                host.app.Changed += DrawSources;
                DrawSources();
            }

            public void Show() { dialog.ShowDialog(); }

            void AddLabel(string value, int size)
            {
                var label = Wrapped(value, size, Soft, size == 14);
                label.Margin = new Thickness(0, 8, 0, 4); body.Children.Add(label);
            }

            void Input(Control input, string label)
            {
                input.FontFamily = Brand.Font; input.FontSize = 14; input.Padding = new Thickness(7, 5, 7, 5);
                input.Foreground = DialogTheme.Ink; input.Background = DialogTheme.Surface;
                if (input is TextBox) input.Style = DialogTheme.Style("Input");
                if (input is PasswordBox) ((PasswordBox)input).CaretBrush = DialogTheme.Link;
                input.BorderBrush = B(ControlLine); input.BorderThickness = new Thickness(1);
                AutomationProperties.SetName(input, label); body.Children.Add(input);
            }

            static Button AddAction(Panel panel, string title, Action action, bool primary = false)
            {
                var button = DialogTheme.Button(title, primary ? DialogTheme.Purple : DialogTheme.Lavender, DialogTheme.Ink);
                button.HorizontalAlignment = HorizontalAlignment.Left; button.Margin = new Thickness(0, 4, 5, 4);
                AutomationProperties.SetName(button, title);
                button.Click += delegate { action(); }; panel.Children.Add(button); return button;
            }

            void DrawSources()
            {
                sources.Children.Clear();
                if (host.app.State.ScheduleSources.Count == 0) {
                    var empty = Text(UiLang.Pick("尚未添加日历", "No calendars yet"), 13, Muted); empty.Margin = new Thickness(0, 6, 0, 0); sources.Children.Add(empty);
                }
                foreach (var source in host.app.State.ScheduleSources) {
                    var s = source;
                    var title = Wrapped(s.Name, 15, Ink, true); title.Margin = new Thickness(0, 10, 0, 3); sources.Children.Add(title);
                    DateTimeOffset updated;
                    string stamp = DateTimeOffset.TryParse(s.UpdatedUtc, CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal, out updated)
                        ? " · " + updated.ToLocalTime().ToString(UiLang.Pick("yyyy-MM-dd HH:mm", "MMM d, yyyy HH:mm"), UiLang.Culture) : "";
                    string origin = String.IsNullOrEmpty(s.Url) ? UiLang.Pick("本地文件", "Local file") : UiLang.Pick("订阅", "Subscription");
                    sources.Children.Add(Wrapped(origin + stamp + (host.staleFailures.Contains(s.Id) ? UiLang.Pick(" · 上次刷新失败", " · Last refresh failed") : ""), 12, Soft));
                    var actions = new WrapPanel(); sources.Children.Add(actions);
                    if (!String.IsNullOrEmpty(s.Url)) AddAction(actions, UiLang.Pick("刷新", "Refresh"), delegate { Refresh(s); });
                    AddAction(actions, UiLang.Pick("移除", "Remove"), delegate {
                        if (MessageBox.Show(dialog, string.Format(UiLang.Pick("要从日历移除「{0}」及其中的日程吗？", "Remove “{0}” and all its events from the calendar?"), s.Name), UiLang.Pick("移除日程来源", "Remove Calendar Source"), MessageBoxButton.YesNo,
                            MessageBoxImage.Question, MessageBoxResult.No) == MessageBoxResult.Yes) {
                            host.app.Commit(state => state.ScheduleSources.RemoveAll(x => x.Id == s.Id));
                            host.staleFailures.Remove(s.Id); host.refreshAttempts.Remove(s.Id);
                        }
                    });
                }
            }

            void PickFile()
            {
                string path = PickCalendarPath(dialog);
                if (path == null) return;
                Run(UiLang.Pick("正在导入课表…", "Importing timetable…"), () => ScheduleTransfer.FromFile(path, operation.Token),
                    content => host.SaveCalendarFile(dialog, path, content));
            }

            void Subscribe()
            {
                Uri uri;
                try { uri = ScheduleTransfer.Address(link.Password); }
                catch (InvalidDataException e) { Status(e.Message, true); link.Focus(); return; }
                string title = name.Text.Trim();
                var existing = host.app.State.ScheduleSources.FirstOrDefault(s => s.Url == uri.AbsoluteUri);
                if (title.Length == 0) title = existing == null ? uri.Host : existing.Name;
                Run(UiLang.Pick("正在读取订阅…", "Loading subscription…"), () => ScheduleTransfer.FromUrl(uri, operation.Token), content => {
                    bool saved = host.SaveCalendar(title, uri.AbsoluteUri, content, existing);
                    if (saved) { link.Clear(); name.Clear(); } return saved;
                });
            }

            void Refresh(ScheduleSource source)
            {
                Run(UiLang.Pick("正在刷新日历…", "Refreshing calendar…"), () => ScheduleTransfer.FromUrl(ScheduleTransfer.Address(source.Url), operation.Token),
                    content => host.SaveCalendar(source.Name, source.Url, content, source));
            }

            void Status(string text, bool error)
            {
                status.Text = text; status.Foreground = B(error ? Urgent : Link); status.BringIntoView();
            }

            async void Run(string progress, Func<string> read, Func<string, bool> save)
            {
                if (busy) return;
                busy = true; body.IsEnabled = false; Status(progress, false);
                try {
                    string content = await Task.Run(read, operation.Token);
                    if (operation.IsCancellationRequested) return;
                    if (save(content)) Status(UiLang.Pick("日历已更新。", "Calendar updated."), false);
                    else Status(UiLang.Pick("已保留原有日程。", "Existing events were kept."), false);
                }
                catch (Exception e) {
                    if (!operation.IsCancellationRequested) {
                        Status(ImportError(e), true);
                    }
                }
                finally { busy = false; body.IsEnabled = true; }
            }
        }
    }
}
