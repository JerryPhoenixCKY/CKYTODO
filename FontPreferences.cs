using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Dayfold
{
    public sealed partial class Preferences
    {
        // The test phrase lives only for this settings session.
        string fontSample;

        void FontSettings()
        {
            Heading(UiLang.Pick("界面字体", "Interface font"), UiLang.En ? "English" : UiLang.Traditional ? "繁體中文" : "简体中文");
            group.Children.Add(new FontPicker(this));
        }

        sealed class FontPicker : StackPanel
        {
            readonly Preferences owner;
            readonly Planner app;
            readonly ComboBox choices;
            readonly TextBox sample;
            readonly TextBlock letters, state, fallback;
            readonly Button apply, reset, remove;
            readonly List<LocalFontChoice> fonts = new List<LocalFontChoice>();
            GlyphTypeface previewFace;
            bool confirmRemove;

            LocalFontChoice Selected { get { return choices.SelectedIndex < 0 ? null : fonts[choices.SelectedIndex]; } }

            static Button ActionButton(string title, Action action, bool primary = false)
            {
                var button = DialogTheme.Button(title, primary ? DialogTheme.Purple : DialogTheme.Surface, DialogTheme.Ink);
                button.MinHeight = 35;
                button.Click += delegate { action(); };
                AutomationProperties.SetName(button, title);
                return button;
            }

            internal FontPicker(Preferences owner)
            {
                this.owner = owner;
                app = owner.app;
                Margin = new Thickness(0, 2, 0, 6);
                var top = new Grid();
                top.ColumnDefinitions.Add(new ColumnDefinition());
                top.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
                top.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                top.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
                choices = new ComboBox { Height = 37, FontSize = 14, Background = DialogTheme.Surface,
                    Foreground = DialogTheme.Ink, Style = DialogTheme.Style("Choice"), ItemContainerStyle = DialogTheme.Style("ChoiceItem"),
                    ItemsPanel = new ItemsPanelTemplate(new FrameworkElementFactory(typeof(VirtualizingStackPanel))) };
                VirtualizingPanel.SetVirtualizationMode(choices, VirtualizationMode.Recycling);
                AutomationProperties.SetName(choices, UiLang.Pick("界面字体", "Interface font"));
                choices.SelectionChanged += delegate { if (choices.SelectedIndex >= 0) Preview(); };
                var import = ActionButton(UiLang.Pick("导入字体", "Import font"), Browse);
                import.Content = "+  " + import.Content;
                import.MinWidth = 106;
                import.ToolTip = UiLang.Pick("选择本机的 TTF 或 OTF 文件，每个最大 64 MB。", "Choose local TTF or OTF files, up to 64 MB each.");
                top.Children.Add(choices);
                top.Children.Add(import);
                top.SizeChanged += delegate {
                    bool narrow = top.ActualWidth < 310;
                    Grid.SetColumnSpan(choices, narrow ? 2 : 1);
                    Grid.SetColumn(import, narrow ? 0 : 1);
                    Grid.SetColumnSpan(import, narrow ? 2 : 1);
                    Grid.SetRow(import, narrow ? 1 : 0);
                    import.Margin = narrow ? new Thickness(0, 6, 0, 0) : new Thickness(10, 0, 0, 0);
                };
                Children.Add(top);

                var legend = new DockPanel { Margin = new Thickness(1, 13, 1, 6) };
                var caption = new TextBlock { Text = UiLang.Pick("输入文字预览", "Type to preview"),
                    FontSize = 12, FontWeight = FontWeights.SemiBold, Foreground = DialogTheme.Soft };
                state = new TextBlock { FontSize = 12, Foreground = DialogTheme.Muted, TextAlignment = TextAlignment.Right,
                    TextTrimming = TextTrimming.CharacterEllipsis, Margin = new Thickness(8,0,0,0) };
                legend.Children.Add(caption); legend.Children.Add(state);
                Children.Add(legend);
                var example = new DockPanel();
                letters = new TextBlock { Text = "Aa", FontWeight = FontWeights.Bold, FontSize = 24, VerticalAlignment = VerticalAlignment.Center,
                    HorizontalAlignment = HorizontalAlignment.Center, Foreground = DialogTheme.Ink, TextTrimming = TextTrimming.CharacterEllipsis };
                example.Children.Add(new Border { Child = letters, Width = 60, Background = DialogTheme.Selected, BorderBrush = DialogTheme.FieldLine,
                    BorderThickness = new Thickness(1,1,0,1) });
                sample = new TextBox { Style = DialogTheme.Style("Input"), Background = DialogTheme.Canvas, Foreground = DialogTheme.Ink,
                    CaretBrush = DialogTheme.Link, SelectionBrush = DialogTheme.Purple, BorderBrush = DialogTheme.FieldLine,
                    MinHeight = 56, Padding = new Thickness(11,7,11,7), FontSize = 18, VerticalContentAlignment = VerticalAlignment.Center,
                    MaxLength = 160, MaxLines = 3, TextWrapping = TextWrapping.Wrap,
                    Text = owner.fontSample ?? (UiLang.Traditional ? "今日待辦   09:30  ·  整理會議紀錄" :
                        UiLang.Pick("今日待办   09:30  ·  整理会议记录", "Today   09:30  ·  Review meeting notes")) };
                AutomationProperties.SetName(sample, UiLang.Pick("字体预览", "Font preview"));
                sample.TextChanged += delegate { owner.fontSample = sample.Text; CheckSample(); };
                example.Children.Add(sample);
                Children.Add(example);
                fallback = new TextBlock { Foreground = DialogTheme.Soft, FontSize = 12, TextWrapping = TextWrapping.Wrap,
                    Margin = new Thickness(0, 5, 0, 0), Visibility = Visibility.Collapsed,
                    Text = UiLang.Pick("预览中缺少的字形由系统字体补齐。", "System fonts fill in missing characters in this preview.") };
                Children.Add(fallback);

                var actions = new WrapPanel { HorizontalAlignment = HorizontalAlignment.Right };
                reset = ActionButton(UiLang.Pick("恢复默认", "Restore default"), delegate { Save(null); });
                // Always keep a legible way out of a decorative interface font.
                reset.FontFamily = Brand.LanguageDefault;
                remove = ActionButton(UiLang.Pick("移除字体", "Remove font"), Remove);
                apply = ActionButton(UiLang.Pick("应用字体", "Apply font"), delegate { Save(Selected); }, true);
                apply.MinWidth = 102;
                reset.Margin = remove.Margin = new Thickness(0, 10, 8, 0);
                apply.Margin = new Thickness(0, 10, 0, 0);
                actions.Children.Add(remove); actions.Children.Add(reset); actions.Children.Add(apply);
                var bottom = new Grid();
                var hint = new TextBlock { Text = UiLang.Pick("拖入 TTF / OTF 文件", "Drop TTF / OTF files here"), Foreground = DialogTheme.Muted,
                    VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Margin = new Thickness(0, 10, 0, 0), IsHitTestVisible = false };
                bottom.Children.Add(hint);
                bottom.Children.Add(actions);
                SizeChangedEventHandler fitHint = delegate {
                    if (bottom.ActualWidth > 0)
                        hint.Visibility = actions.ActualWidth + hint.DesiredSize.Width + 15 < bottom.ActualWidth ? Visibility.Visible : Visibility.Hidden;
                };
                bottom.SizeChanged += fitHint;
                hint.SizeChanged += fitHint;
                actions.SizeChanged += fitHint;
                Children.Add(bottom);
                AllowDrop = true;
                Background = Brushes.Transparent;
                PreviewDragOver += delegate(object sender, DragEventArgs e) {
                    if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                    e.Effects = e.AllowedEffects & DragDropEffects.Copy;
                    e.Handled = true;
                };
                PreviewDrop += async delegate(object sender, DragEventArgs e) {
                    if (!e.Data.GetDataPresent(DataFormats.FileDrop)) return;
                    e.Handled = true;
                    try {
                        var files = e.Data.GetData(DataFormats.FileDrop) as string[];
                        if (files != null && files.Length > 0 && IsEnabled) await ImportFiles(files);
                    } catch (Exception ex) { Failed(ex, UiLang.Pick("无法导入字体。", "Could not import the font.")); }
                };
                Populate(app.InterfaceFont);
            }

            void Populate(LocalFontChoice selection)
            {
                choices.ItemsSource = null;
                fonts.Clear();
                fonts.Add(null);
                fonts.AddRange(app.FontLibrary.ImportedFonts());
                fonts.AddRange(app.FontLibrary.SystemFonts());
                var labels = fonts.Select(f => f == null ? UiLang.Pick("默认字体", "Default font") :
                    f.Name + (f.Imported ? UiLang.Pick("  ·  已导入", "  ·  Imported") : "")).ToArray();
                choices.ItemsSource = labels;
                choices.SelectedIndex = selection == null ? 0 : Math.Max(0, fonts.FindIndex(f => f != null && f.Id == selection.Id));
            }

            void Preview()
            {
                var selected = Selected;
                var active = app.InterfaceFont;
                bool current = selected == null ? active == null : active != null && active.Id == selected.Id;
                letters.FontFamily = sample.FontFamily = selected == null ? Brand.LanguageDefault : selected.WithFallback(UiLang.Code);
                previewFace = null;
                if (selected != null)
                    new Typeface(selected.Family, FontStyles.Normal, FontWeights.Normal, FontStretches.Normal).TryGetGlyphTypeface(out previewFace);
                CheckSample();
                state.Text = UiLang.Pick("使用中", "In use") + " · " + (active == null ? UiLang.Pick("默认字体", "Default font") : active.Name);
                state.ToolTip = state.Text;
                choices.ToolTip = choices.SelectedItem;
                apply.IsEnabled = !current;
                reset.IsEnabled = active != null || selected != null;
                confirmRemove = false;
                remove.Content = UiLang.Pick("移除字体", "Remove font");
                remove.Visibility = selected != null && selected.Imported ? Visibility.Visible : Visibility.Collapsed;
                remove.IsEnabled = !current;
                remove.ToolTip = current ? UiLang.Pick("请先切换到其他字体。", "Switch to another font first.") :
                    UiLang.Pick("只移除应用中的副本，保留原文件。", "Remove the app copy and keep the original file.");
                ToolTipService.SetShowOnDisabled(remove, true);
            }

            void CheckSample()
            {
                fallback.Visibility = Visibility.Collapsed;
                if (previewFace == null) return;
                var text = sample.Text;
                var glyphs = previewFace.CharacterToGlyphMap;
                for (int i = 0; i < text.Length; i++) {
                    if (Char.IsWhiteSpace(text[i])) continue;
                    int code = text[i];
                    if (Char.IsSurrogatePair(text, i)) code = Char.ConvertToUtf32(text, i++);
                    else if (Char.IsSurrogate(text[i])) continue;
                    ushort glyph;
                    if (!glyphs.TryGetValue(code, out glyph) || glyph == 0) {
                        fallback.Visibility = Visibility.Visible;
                        break;
                    }
                }
            }

            void Save(LocalFontChoice font)
            {
                try {
                    app.ApplyInterfaceFont(font);
                    if (owner.IsAncestorOf(this)) Populate(font);
                    owner.Report(font == null ? UiLang.Pick("已恢复默认字体", "Default font restored") :
                        UiLang.Pick("已应用字体", "Font applied") + " · " + font.Name);
                } catch (Exception ex) { Failed(ex, UiLang.Pick("无法应用字体，请重新选择。", "Could not apply this font. Choose another.")); }
            }

            void Remove()
            {
                var selected = Selected;
                if (selected == null || !selected.Imported) return;
                try {
                    if (app.FontLibrary.InUse(selected)) {
                        owner.Report(UiLang.Pick("此字体仍在使用，请先在对应语言中切换字体。", "Switch fonts in every language using this font first."));
                        return;
                    }
                    if (!confirmRemove) {
                        confirmRemove = true;
                        remove.Content = UiLang.Pick("确认移除", "Confirm removal");
                        owner.Report(UiLang.Pick("只移除应用中的副本，保留原文件。", "Only the app copy will be removed."));
                        return;
                    }
                    app.FontLibrary.Remove(selected);
                    Populate(app.InterfaceFont);
                    owner.Report(UiLang.Pick("已移除字体", "Font removed"));
                } catch (Exception ex) { Failed(ex, UiLang.Pick("无法移除此字体。", "Could not remove this font.")); }
            }

            async void Browse()
            {
                var dialog = new OpenFileDialog { Title = UiLang.Pick("导入字体", "Import font"), Multiselect = true,
                    Filter = UiLang.Pick("字体文件", "Font files") + " (*.ttf, *.otf)|*.ttf;*.otf|TrueType (*.ttf)|*.ttf|OpenType (*.otf)|*.otf" };
                try {
                    if (dialog.ShowDialog(owner) == true) await ImportFiles(dialog.FileNames);
                } catch (Exception ex) { Failed(ex, UiLang.Pick("无法导入字体。", "Could not import the font.")); }
            }

            async Task ImportFiles(string[] paths)
            {
                IsEnabled = false;
                owner.Report(UiLang.Pick("正在导入字体…", "Importing fonts…"));
                try {
                    LocalFontChoice first = null;
                    int failed = 0;
                    foreach (var path in paths) {
                        try {
                            var next = await Task.Run(() => app.FontLibrary.Import(path));
                            if (first == null) first = next;
                        } catch (Exception ex) {
                            failed++;
                            Diagnostics.Record("font-import", ex);
                        }
                    }
                    if (!owner.IsAncestorOf(this)) return;
                    if (first != null) Populate(first);
                    owner.Report(first == null ? UiLang.Pick("导入失败。请选择有效的 TTF 或 OTF 字体，单个文件不超过 64 MB。",
                        "Choose a valid TTF or OTF file up to 64 MB.") :
                        failed > 0 ? UiLang.Pick("部分字体未能导入，请检查文件格式与大小。", "Some fonts could not be imported. Check their format and size.") :
                        UiLang.Pick("已导入。预览后点「应用字体」。", "Imported. Preview the font, then select Apply font."));
                } finally { IsEnabled = true; }
            }

            void Failed(Exception error, string message)
            {
                Diagnostics.Record("font-settings", error);
                owner.Report(message);
            }
        }
    }
}
