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
        readonly ScrollViewer scroll = new ScrollViewer { VerticalScrollBarVisibility = ScrollBarVisibility.Auto, HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled };
        Action syncWidgetSize;
        Size workArea;
        public Preferences(Planner app, Window owner)
        {
            this.app = app;
            Title = "CKYTODO 设置"; Owner = owner;
            workArea = WindowWorkArea.For(owner);
            Width = Math.Min(630, workArea.Width);
            Height = Math.Min(640, workArea.Height);
            WindowStartupLocation = WindowStartupLocation.CenterOwner;
            ResizeMode = ResizeMode.CanResizeWithGrip; ShowInTaskbar = false;
            Background = DialogTheme.Canvas; Foreground = DialogTheme.Ink; UseLayoutRounding = true;
            FontFamily = Brand.Font;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            FontSize = 14;
            var layout = new DockPanel { Background = DialogTheme.Canvas };
            var header = DialogTheme.Header("设置", "\uE713");
            DockPanel.SetDock(header, Dock.Top); layout.Children.Add(header);
            var tabBar = new Border { Child = sections, Background = DialogTheme.Lavender, BorderBrush = DialogTheme.Line, BorderThickness = new Thickness(0, 0, 0, 1) };
            DockPanel.SetDock(tabBar, Dock.Top); layout.Children.Add(tabBar);
            var footer = new DockPanel { Margin = new Thickness(24, 12, 24, 14) };
            var footerBox = new Border { Child = footer, Background = DialogTheme.Lavender, BorderBrush = DialogTheme.Line, BorderThickness = new Thickness(0, 1, 0, 0) };
            DockPanel.SetDock(footerBox, Dock.Bottom); layout.Children.Add(footerBox);
            var close = DialogTheme.Button("完成", DialogTheme.Purple, DialogTheme.Ink);
            close.Click += delegate { Close(); };
            close.MinWidth = 82; close.Height = 35;
            close.IsCancel = true;
            DockPanel.SetDock(close, Dock.Right); footer.Children.Add(close);
            Version version = typeof(Preferences).Assembly.GetName().Version;
            var footText = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            footText.Children.Add(new TextBlock { Text = "CKYTODO  /  " + version.ToString(3), Foreground = DialogTheme.Muted,
                FontFamily = DialogTheme.Mono, FontWeight = FontWeights.Bold, VerticalAlignment = VerticalAlignment.Center, FontSize = 12 });
            status.Visibility = Visibility.Collapsed;
            AutomationProperties.SetName(status, "设置状态");
            footText.Children.Add(status); footer.Children.Add(footText);
            scroll.Content = body; layout.Children.Add(scroll);
            Content = layout;
            MakeSections();
            RefreshOptions();
            WindowWorkArea.Track(this, delegate(Size area) { workArea = area; FitToWorkArea(); });
            app.Changed += RefreshOptions;
            Closed += delegate { app.Changed -= RefreshOptions; };
        }

        void RefreshOptions()
        {
            TextScale.Apply((FrameworkElement)Content, app.State.Options.FontScalePercent);
            FitToWorkArea();
            if (syncWidgetSize != null) syncWidgetSize();
        }

        void FitToWorkArea()
        {
            double scale = TextScale.Factor(app.State.Options.FontScalePercent);
            MinWidth = Math.Min(workArea.Width, 340 * scale);
            MinHeight = Math.Min(workArea.Height, 290 * scale);
            MaxWidth = workArea.Width; MaxHeight = workArea.Height;
        }

        void Desktop()
        {
            Heading("桌面小组件");
            var widget = new CheckBox();
            Setting(widget, "显示桌面小组件", "按 Win + D 查看，拖动顶部可调整位置。");
            widget.IsChecked = app.State.WidgetVisible;
            widget.Click += delegate { app.SetWidget(widget.IsChecked == true); widget.IsChecked = app.State.WidgetVisible; };
            WidgetChoices();
            Heading("登录启动");
            var startup = new CheckBox();
            Setting(startup, "登录 Windows 时在后台启动", "登录后自动运行小组件和任务提醒。");
            startup.IsChecked = StartupLink.Enabled;
            startup.Click += delegate {
                try { StartupLink.Set(startup.IsChecked == true); }
                catch (Exception ex) { startup.IsChecked = StartupLink.Enabled; app.Error("无法更改登录启动设置", ex); }
            };
        }

        void Data()
        {
            Heading("本地备份");
            Detail("完整备份包含可用于访问日历的订阅链接。离线副本仅移除订阅地址，仍包含任务、备注和课表。");
            var actions = new WrapPanel();
            actions.Children.Add(Button("导出备份", delegate { Export(false); }));
            actions.Children.Add(Button("导出离线副本", delegate { Export(true); }));
            actions.Children.Add(Button("恢复备份", Import));
            actions.Children.Add(Button("数据文件夹", Folder));
            group.Children.Add(actions);
            Heading("界面字体");
            Detail("可选择本机的乐米像素体 TTF 文件。导入后，从托盘退出并重新打开 CKYTODO 即可使用。未安装乐米像素体时会使用系统字体。");
            var fonts = new WrapPanel();
            fonts.Children.Add(Button("导入乐米像素体", ImportFont));
            group.Children.Add(fonts);
        }

        void ImportFont()
        {
            var dialog = new OpenFileDialog { Title = "选择乐米像素体", Filter = "TrueType 字体 (*.ttf)|*.ttf" };
            if (dialog.ShowDialog(this) != true) return;
            try { Brand.ImportFont(dialog.FileName); Report("字体已导入，重新启动后生效。"); }
            catch (Exception e) { app.Error("无法导入字体", e); }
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
            body.Children.Add(new Border { Child = group, Background = Brushes.White, BorderBrush = DialogTheme.Line,
                BorderThickness = new Thickness(1), CornerRadius = new CornerRadius(4), Padding = new Thickness(12, 10, 12, 6) });
        }
        void Detail(string text)
        {
            group.Children.Add(new TextBlock { Text = text, FontSize = 12, Foreground = DialogTheme.Muted, TextWrapping = TextWrapping.Wrap, Margin = new Thickness(0, 0, 0, 11) });
        }
        static Button Button(string text, Action click)
        {
            var result = DialogTheme.Button(text, Brushes.White, DialogTheme.Ink);
            result.Margin = new Thickness(0, 0, 8, 6);
            result.Click += delegate { click(); }; return result;
        }
        void Folder()
        {
            try {
                Directory.CreateDirectory(app.Storage.DirectoryPath);
                Process.Start(new ProcessStartInfo(app.Storage.DirectoryPath) { UseShellExecute = true });
            } catch (Exception ex) { app.Error("无法打开文件夹", ex); }
        }
        void Export(bool offline)
        {
            string label = offline ? "离线副本" : "备份";
            var dialog = new SaveFileDialog { Title = "导出 CKYTODO " + label, Filter = "CKYTODO 备份 (*.ckytodo)|*.ckytodo", DefaultExt = ".ckytodo",
                AddExtension = true, FileName = "CKYTODO" + label + "-" + DateTime.Now.ToString("yyyyMMdd-HHmm", CultureInfo.InvariantCulture) };
            try {
                if (dialog.ShowDialog(this) != true) return;
                Store.Write(dialog.FileName, offline ? app.State.OfflineCopy() : app.State, false);
                Report(label + "已导出。");
            }
            catch (Exception ex) { app.Error("备份未能导出", ex); }
        }
        void Import()
        {
            var dialog = new OpenFileDialog { Title = "选择 CKYTODO 备份", Filter = "CKYTODO 备份 (*.ckytodo;*.dayfold;*.xml;*.bak)|*.ckytodo;*.dayfold;*.xml;*.bak|所有文件 (*.*)|*.*" };
            try
            {
                if (dialog.ShowDialog(this) != true) return;
                var incoming = Store.Read(dialog.FileName);
                var prompt = string.Format("用备份中的 {0} 个清单和 {1} 个任务替换当前数据？CKYTODO 会先保留一份恢复前的副本。", incoming.Lists.Count, incoming.Tasks.Count);
                if (MessageBox.Show(this, prompt, "恢复备份", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                string backup = Path.Combine(app.Storage.DirectoryPath, "恢复前-" + DateTime.Now.ToString("yyyyMMdd-HHmmss-fff") + ".ckytodo");
                Store.Write(backup, app.State, false);
                if (app.Restore(incoming)) Report("已恢复备份。恢复前的副本可在数据文件夹内找到。");
            }
            catch (Exception ex) { app.Error("备份未能恢复", ex); }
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
                type.InvokeMember("Description", BindingFlags.SetProperty, null, shortcut, new object[] { "CKYTODO 桌面小组件与任务提醒" });
                type.InvokeMember("Save", BindingFlags.InvokeMethod, null, shortcut, null);
            }
            finally { if (shortcut != null) Marshal.FinalReleaseComObject(shortcut); Marshal.FinalReleaseComObject(shell); }
        }
    }
}
