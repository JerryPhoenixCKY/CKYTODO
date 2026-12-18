using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Media;
using Microsoft.Win32;

namespace Dayfold
{
    public sealed partial class Preferences : Window
    {
        readonly Planner app;
        readonly StackPanel body = new StackPanel { Margin = new Thickness(22, 8, 22, 18) };
        StackPanel group;
        readonly TextBlock status = new TextBlock { TextWrapping = TextWrapping.Wrap, Foreground = DialogTheme.Ink, FontSize = 12, Margin = new Thickness(0, 6, 0, 0) };
        readonly WrapPanel sections = new WrapPanel { Margin = new Thickness(18, 8, 14, 4) };
        readonly ComboBox sectionPicker = new ComboBox { Height = 34, Margin = new Thickness(18, 7, 18, 7),
            Background = DialogTheme.Surface, Foreground = DialogTheme.Ink, BorderBrush = DialogTheme.FieldLine, Visibility = Visibility.Collapsed };
        readonly Action[] pages;
        readonly ScrollViewer scroll = DialogTheme.VerticalScroll();
        Action syncWidgetOptions;
        readonly Border header = new Border();
        readonly Button close;
        readonly Button saveVoice;
        readonly TextBlock versionLabel;
        Editors.VoiceSettingsForm voiceForm;
        Button selectedLanguage;
        int section;
        string displayedLanguage, displayedAppearance;
        Size workArea;
        public Preferences(Planner app, Window owner) : this(app, owner, false) { }

        internal Preferences(Planner app, Window owner, bool startOnVoice)
        {
            this.app = app;
            Owner = owner;
            workArea = WindowWorkArea.For(owner);
            Width = Math.Min(680, workArea.Width);
            Height = Math.Min(760, workArea.Height);
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.CanResizeWithGrip; ShowInTaskbar = false;
            Background = DialogTheme.Canvas; Foreground = DialogTheme.Ink; UseLayoutRounding = true;
            FontWeight = Brand.BodyWeight;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            FontSize = 14;
            var layout = new DockPanel { Background = DialogTheme.Canvas };
            DockPanel.SetDock(header, Dock.Top); layout.Children.Add(header);
            pages = new Action[] { Workspace, Tasks, Desktop, Data, Personalize, Voice };
            if (startOnVoice) section = Array.IndexOf(pages, (Action)Voice);
            sectionPicker.SelectionChanged += delegate {
                int page = sectionPicker.SelectedIndex;
                if (page >= 0 && page != section) SelectSection(page, pages[page]);
            };
            var navigation = new Grid();
            navigation.Children.Add(sections);
            navigation.Children.Add(sectionPicker);
            layout.SizeChanged += delegate {
                bool compact = layout.ActualWidth < 420 || layout.ActualHeight < 380;
                sections.Visibility = compact ? Visibility.Collapsed : Visibility.Visible;
                sectionPicker.Visibility = compact ? Visibility.Visible : Visibility.Collapsed;
                header.Visibility = layout.ActualHeight < 380 ? Visibility.Collapsed : Visibility.Visible;
            };
            var tabBar = new Border { Child = navigation, Background = DialogTheme.Lavender, BorderBrush = DialogTheme.Line, BorderThickness = new Thickness(0, 0, 0, 1) };
            DockPanel.SetDock(tabBar, Dock.Top); layout.Children.Add(tabBar);
            var footer = new DockPanel { Margin = new Thickness(24, 12, 24, 14) };
            var footerBox = new Border { Child = footer, Background = DialogTheme.Lavender, BorderBrush = DialogTheme.Line, BorderThickness = new Thickness(0, 1, 0, 0) };
            DockPanel.SetDock(footerBox, Dock.Bottom); layout.Children.Add(footerBox);
            close = DialogTheme.Button("", DialogTheme.Purple, DialogTheme.Ink);
            close.Click += delegate { Close(); };
            close.MinWidth = 82; close.Height = 35;
            close.IsCancel = true;
            DockPanel.SetDock(close, Dock.Right); footer.Children.Add(close);
            saveVoice = DialogTheme.Button("", DialogTheme.Purple, DialogTheme.Ink);
            saveVoice.Margin = new Thickness(0, 0, 8, 0);
            saveVoice.Height = 35;
            saveVoice.Click += delegate { if (voiceForm != null && voiceForm.Save() && startOnVoice) Close(); };
            DockPanel.SetDock(saveVoice, Dock.Right); footer.Children.Add(saveVoice);
            Version version = typeof(Preferences).Assembly.GetName().Version;
            var footText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            versionLabel = new TextBlock { Text = "CKYTODO  /  " + version.ToString(3), Foreground = DialogTheme.Muted,
                FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 };
            footText.Children.Add(versionLabel);
            status.Visibility = Visibility.Collapsed;
            footText.Children.Add(status); footer.Children.Add(footText);
            scroll.Content = body; layout.Children.Add(scroll);
            Content = layout;
            RefreshOptions();
            WindowWorkArea.Track(this, delegate(Size area) { workArea = area; FitToWorkArea(); });
            app.Changed += RefreshOptions;
            Closed += delegate { app.Changed -= RefreshOptions; };
        }

        void RefreshOptions()
        {
            if (displayedLanguage != app.State.Options.Language || displayedAppearance != app.State.Options.Appearance)
                BuildLocalizedPage();
            TextScale.Apply((FrameworkElement)Content, app.State.Options.FontScalePercent);
            FitToWorkArea();
            if (syncWidgetOptions != null) syncWidgetOptions();
        }

        void BuildLocalizedPage()
        {
            displayedLanguage = app.State.Options.Language;
            displayedAppearance = app.State.Options.Appearance;
            Language = System.Windows.Markup.XmlLanguage.GetLanguage(UiLang.Culture.Name);
            FontFamily = close.FontFamily = saveVoice.FontFamily = Brand.Font;
            versionLabel.FontFamily = Brand.Mono;
            Title = UiLang.Pick("CKYTODO 设置", "CKYTODO Settings");
            header.Child = DialogTheme.Header(UiLang.Pick("设置", "Settings"), "\uE713");
            close.Content = UiLang.Pick("完成", "Done");
            close.Background = DialogTheme.Purple;
            AutomationProperties.SetName(status, UiLang.Pick("设置状态", "Settings status"));
            status.Visibility = Visibility.Collapsed;
            sections.Children.Clear();
            MakeSections();
        }

        void FitToWorkArea()
        {
            double scale = TextScale.Factor(app.State.Options.FontScalePercent);
            MinWidth = Math.Min(workArea.Width, 340 * scale);
            MinHeight = Math.Min(workArea.Height, 290 * scale);
            MaxWidth = workArea.Width; MaxHeight = workArea.Height;
        }

        void Voice()
        {
            voiceForm = new Editors.VoiceSettingsForm();
            body.Children.Add(voiceForm.Panel);
            saveVoice.Content = UiLang.Pick("保存配置", "Save settings");
            saveVoice.Background = DialogTheme.Purple;
            saveVoice.Visibility = Visibility.Visible;
            close.Background = DialogTheme.Surface;
        }

        void Desktop()
        {
            Heading(UiLang.Pick("桌面小组件", "Desktop widget"));
            var widget = new CheckBox();
            Setting(widget, UiLang.Pick("显示桌面小组件", "Show desktop widget"), UiLang.Pick("按 Win + D 查看，拖动顶部可调整位置。", "Press Win + D to see the widget. Drag its header to move it."));
            widget.IsChecked = app.State.WidgetVisible;
            widget.Click += delegate { app.SetWidget(widget.IsChecked == true); widget.IsChecked = app.State.WidgetVisible; };
            WidgetChoices();
            Heading(UiLang.Pick("登录启动", "Startup"));
            var startup = new CheckBox();
            Setting(startup, UiLang.Pick("登录 Windows 时在后台启动", "Start in the background when I sign in"), UiLang.Pick("登录后自动运行小组件和任务提醒。", "Run the widget and reminders when Windows starts."));
            startup.IsChecked = StartupLink.Enabled;
            startup.Click += delegate {
                try { StartupLink.Set(startup.IsChecked == true); }
                catch (Exception ex) { startup.IsChecked = StartupLink.Enabled; app.Error(UiLang.Pick("无法更改登录启动设置", "Could not change startup settings"), ex); }
            };
        }

        void Data()
        {
            Heading(UiLang.Pick("本地备份", "Local backups"));
            Detail(UiLang.Pick("完整备份包含可用于访问日历的订阅链接。离线副本仅移除订阅地址，仍包含任务、备注和课表。", "Full backups include subscription links that can grant calendar access. Offline copies omit these links but keep tasks, notes and schedules."));
            var actions = new WrapPanel();
            actions.Children.Add(Button(UiLang.Pick("导出备份", "Export backup"), delegate { Export(false); }));
            actions.Children.Add(Button(UiLang.Pick("导出离线副本", "Export offline copy"), delegate { Export(true); }));
            var restore = Button(UiLang.Pick("恢复备份", "Restore backup"), Import);
            if (app.IsEditingItem) {
                restore.IsEnabled = false;
                restore.ToolTip = UiLang.Pick("请先关闭任务编辑器。", "Close the task editor first.");
                ToolTipService.SetShowOnDisabled(restore, true);
            }
            actions.Children.Add(restore);
            actions.Children.Add(Button(UiLang.Pick("数据文件夹", "Data folder"), Folder));
            group.Children.Add(actions);
            Heading(UiLang.Pick("界面字体", "Interface font"));
            Detail(UiLang.Traditional
                ? "繁體中文優先使用微軟正黑體 UI。匯入樂米像素體只會影響簡體中文介面與英文介面中的中文字。"
                : UiLang.Pick("繁体中文优先使用微软正黑体 UI。简体中文可使用乐米像素体。英文使用内置的 Space Grotesk 和 Space Mono。",
                    "Traditional Chinese uses Microsoft JhengHei UI when available. Simplified Chinese can use Lemi Pixel. English uses Space Grotesk and Space Mono."));
            Detail(UiLang.Pick("导入乐米像素体 TTF 文件后，从托盘退出并重新打开 CKYTODO 即可使用。",
                "After importing a Lemi Pixel TTF file, quit from the system tray and reopen CKYTODO."));
            var fonts = new WrapPanel();
            fonts.Children.Add(Button(UiLang.Pick("导入乐米像素体", "Import Lemi Pixel"), ImportFont));
            group.Children.Add(fonts);
        }

        void ImportFont()
        {
            var dialog = new OpenFileDialog { Title = UiLang.Pick("选择乐米像素体", "Choose Lemi Pixel"), Filter = UiLang.Pick("TrueType 字体 (*.ttf)|*.ttf", "TrueType font (*.ttf)|*.ttf") };
            if (dialog.ShowDialog(this) != true) return;
            try { Brand.ImportFont(dialog.FileName); Report(UiLang.Pick("字体已导入，重新启动后生效。", "Font imported. Restart the app to apply it.")); }
            catch (Exception e) { app.Error(UiLang.Pick("无法导入字体", "Could not import the font"), e); }
        }

        void Report(string text) { status.Text = text; status.Visibility = Visibility.Visible; }

        void Setting(CheckBox check, string name, string description)
        {
            StackPanel labels = new StackPanel();
            labels.Children.Add(new TextBlock { Text = name, Foreground = DialogTheme.Ink, FontSize = 14, FontWeight = FontWeights.SemiBold, TextWrapping = TextWrapping.Wrap });
            if (!String.IsNullOrEmpty(description)) labels.Children.Add(new TextBlock { Text = description, Foreground = DialogTheme.Muted, FontSize = 12, Margin = new Thickness(0, 3, 0, 0), TextWrapping = TextWrapping.Wrap });
            check.Content = labels;
            check.Style = DialogTheme.Style("Setting");
            check.Margin = new Thickness(0, 0, 0, 2);
            AutomationProperties.SetName(check, name);
            AutomationProperties.SetHelpText(check, description);
            group.Children.Add(check);
        }
        void Heading(string text)
        {
            var heading = new TextBlock { Text = text, Foreground = DialogTheme.Ink, FontSize = 16, FontWeight = FontWeights.Bold };
            body.Children.Add(new Border { BorderBrush = DialogTheme.Purple, BorderThickness = new Thickness(4,0,0,0),
                Padding = new Thickness(8,0,0,0), Margin = new Thickness(1, body.Children.Count == 0 ? 7 : 17, 0, 8), Child = heading });
            group = new StackPanel();
            body.Children.Add(new Border { Child = group, Background = DialogTheme.Surface, BorderBrush = DialogTheme.Line,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(12, 10, 12, 6) });
        }
        void Detail(string text)
        {
            group.Children.Add(new TextBlock { Text = text, FontSize = 12, Foreground = DialogTheme.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 11) });
        }
        static Button Button(string text, Action click)
        {
            var result = DialogTheme.Button(text, DialogTheme.Surface, DialogTheme.Ink);
            result.Margin = new Thickness(0, 0, 8, 6);
            result.Click += delegate { click(); }; return result;
        }
        void Folder()
        {
            try {
                Directory.CreateDirectory(app.Storage.DirectoryPath);
                Process.Start(new ProcessStartInfo(app.Storage.DirectoryPath) { UseShellExecute = true });
            } catch (Exception ex) { app.Error(UiLang.Pick("无法打开文件夹", "Could not open the folder"), ex); }
        }
        void Export(bool offline)
        {
            string label = offline ? UiLang.Pick("离线副本", "Offline copy") : UiLang.Pick("备份", "Backup");
            var dialog = new SaveFileDialog { Title = UiLang.Pick("导出 CKYTODO ", "Export CKYTODO ") + label, Filter = UiLang.Pick("CKYTODO 备份 (*.ckytodo)|*.ckytodo", "CKYTODO backup (*.ckytodo)|*.ckytodo"), DefaultExt = ".ckytodo",
                AddExtension = true, FileName = "CKYTODO" + label + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) };
            try {
                if (dialog.ShowDialog(this) != true) return;
                app.Storage.Export(dialog.FileName, app.State, offline);
                Report(label + UiLang.Pick("已导出。", " exported."));
            }
            catch (Exception ex) { app.Error(UiLang.Pick("备份未能导出", "Could not export the backup"), ex); }
        }
        void Import()
        {
            var dialog = new OpenFileDialog { Title = UiLang.Pick("选择 CKYTODO 备份", "Choose a CKYTODO backup"), Filter = UiLang.Pick("CKYTODO 备份 (*.ckytodo;*.dayfold;*.xml;*.bak)|*.ckytodo;*.dayfold;*.xml;*.bak|所有文件 (*.*)|*.*", "CKYTODO backups (*.ckytodo;*.dayfold;*.xml;*.bak)|*.ckytodo;*.dayfold;*.xml;*.bak|All files (*.*)|*.*") };
            try
            {
                if (dialog.ShowDialog(this) != true) return;
                var incoming = Store.Read(dialog.FileName);
                var prompt = string.Format(UiLang.Pick("用备份中的 {0} 个清单和 {1} 个任务替换当前数据？CKYTODO 会先保留一份恢复前的副本。", "Replace current data with this backup ({0} lists, {1} tasks)? CKYTODO will keep a copy of your current data first."), incoming.Lists.Count, incoming.Tasks.Count);
                if (MessageBox.Show(this, prompt, UiLang.Pick("恢复备份", "Restore backup"), MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                app.Storage.ArchiveBeforeRestore(app.State);
                if (app.Restore(incoming)) Report(UiLang.Pick("已恢复备份。恢复前的副本可在数据文件夹内找到。", "Backup restored. The previous copy is in your data folder."));
            }
            catch (Exception ex) { app.Error(UiLang.Pick("备份未能恢复", "Could not restore the backup"), ex); }
        }
    }

    internal static class StartupLink
    {
        static string LinkPath { get { return Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.Startup), "CKYTODO-Startup.lnk"); } }
        public static bool Enabled { get { return File.Exists(LinkPath); } }
        public static bool TryMigrate()
        {
            string programs = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");
            string executable = typeof(StartupLink).Assembly.Location;
            if (!string.Equals(executable, Path.Combine(programs, "CKYTODO", "CKYTODO.exe"), StringComparison.OrdinalIgnoreCase)) return true;
            string previous = Path.Combine(Path.GetDirectoryName(LinkPath), "Dayfold-Startup.lnk");
            if (!File.Exists(previous)) return true;
            try
            {
                string oldTarget = ReadTarget(previous);
                if (!string.Equals(oldTarget, Path.Combine(programs, "Dayfold", "Dayfold.exe"), StringComparison.OrdinalIgnoreCase)) return true;
                if (File.Exists(LinkPath) && !string.Equals(ReadTarget(LinkPath), executable, StringComparison.OrdinalIgnoreCase)) return false;
                Set(true);
                if (!string.Equals(ReadTarget(LinkPath), executable, StringComparison.OrdinalIgnoreCase)) return false;
                File.Delete(previous);
                return true;
            }
            catch (Exception error)
            {
                Diagnostics.Record("startup-shortcut", error);
                return false;
            }
        }

        static string ReadTarget(string path)
        {
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
            object shortcut = null;
            try
            {
                shortcut = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { path });
                return (string)shortcut.GetType().InvokeMember("TargetPath", BindingFlags.GetProperty, null, shortcut, null);
            }
            finally { if (shortcut != null) Marshal.FinalReleaseComObject(shortcut); Marshal.FinalReleaseComObject(shell); }
        }
        public static void Set(bool enabled)
        {
            if (!enabled) { File.Delete(LinkPath); return; }
            var exe = Assembly.GetExecutingAssembly().Location;
            Directory.CreateDirectory(Path.GetDirectoryName(LinkPath));
            object shell = Activator.CreateInstance(Type.GetTypeFromProgID("WScript.Shell", true));
            object shortcut = null;
            try
            {
                shortcut = shell.GetType().InvokeMember("CreateShortcut", BindingFlags.InvokeMethod, null, shell, new object[] { LinkPath });
                var type = shortcut.GetType();
                type.InvokeMember("TargetPath", BindingFlags.SetProperty, null, shortcut, new object[] { exe });
                type.InvokeMember("Arguments", BindingFlags.SetProperty, null, shortcut, new object[] { "--background" });
                type.InvokeMember("WorkingDirectory", BindingFlags.SetProperty, null, shortcut, new object[] { Path.GetDirectoryName(exe) });
                type.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { UiLang.Pick("CKYTODO 桌面小组件与任务提醒", "CKYTODO desktop widget and reminders") });
                type.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            finally { if (shortcut != null) Marshal.FinalReleaseComObject(shortcut); Marshal.FinalReleaseComObject(shell); }
        }
    }
}
