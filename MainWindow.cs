using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Shapes;
using System.Windows.Threading;

namespace Dayfold
{
    public sealed partial class MainWindow : Window
    {
        static Personalization.Swatch Theme { get { return Personalization.Current; } }
        static string Ink { get { return Theme.Ink; } }
        static string Soft { get { return Theme.Soft; } }
        static string Muted { get { return Theme.Muted; } }
        static string Rule { get { return Theme.Rule; } }
        static string Paper { get { return Theme.Paper; } }
        static string Link { get { return Theme.Link; } }
        static string Violet { get { return Theme.Accent; } }
        static string Lavender { get { return Theme.Lavender; } }
        static string Rail { get { return Theme.Rail; } }
        static string ControlLine { get { return Theme.ControlLine; } }
        static string Lime { get { return Theme.Indicator; } }
        static string Urgent { get { return Theme.Dark || Theme.Mono || Theme.Arcade ? Theme.Danger : "#A12E52"; } }
        static string CardPaper { get { return Theme.Surface; } }
        static string TaskGreen { get { return Theme.Deadline; } }
        static string TaskGreenInk { get { return Theme.DeadlineInk; } }
        static readonly string[] ChineseWeek = { "日", "一", "二", "三", "四", "五", "六" };
        static readonly string[] EnglishWeek = { "Sun", "Mon", "Tue", "Wed", "Thu", "Fri", "Sat" };
        static string[] Week { get { return UiLang.En ? EnglishWeek : ChineseWeek; } }
        static readonly Dictionary<string, Brush> BrushesByColor = new Dictionary<string, Brush>(StringComparer.OrdinalIgnoreCase);
        static readonly Dictionary<string, Geometry> Geometries = new Dictionary<string, Geometry>();
        internal static readonly Style PageScroll = ScrollStyle("{DynamicResource CKYTODO.ScrollThumb}");

        readonly Planner app;
        readonly Grid shell = new Grid(), workspace = new Grid(), page = new Grid();
        readonly DockPanel sidebar = new DockPanel();
        readonly Border sideFrame, shade;
        readonly SidebarDrag sidebarDrag;
        readonly TextBox search = new TextBox();
        readonly TextBlock hint = Text("", 13, Muted);
        readonly Button addTask;
        string commandLanguage, commandTheme;
        readonly Button clearSearch;
        readonly ColumnDefinition sideWidth = new ColumnDefinition();
        readonly DispatcherTimer clock = new DispatcherTimer();
        DispatcherOperation searchRefresh;
        readonly Dictionary<string, int> pageNumbers = new Dictionary<string, int>();
        readonly Dictionary<string, Action<bool>> workspaceSelection = new Dictionary<string, Action<bool>>();
        readonly Dictionary<string, Action<bool>> listSelection = new Dictionary<string, Action<bool>>();
        int listPage;
        ScrollViewer contentScroll, listScroll, timelineHorizontal;
        FrameworkElement agendaHeading;
        string lastPageKey = "";
        DateTime selected = DateTime.Today, month = FirstOfMonth(DateTime.Today), lastToday = DateTime.Today;
        DateTime? nextDeadline;
        string view, listId, sort, configuredSort;
        bool compact, narrow, navExpanded, rebuilding, refreshAfterEditor;
        bool sidebarExpanded;
        AccountSession sidebarSession;
        Image sidebarAvatar;
        FrameworkElement aside;
        DateTime asideMonth, asideSelected;
        bool asideSundayFirst;

        sealed class Entry
        {
            public TodoItem Task;
            public TodoList List;
            public string Title { get { return Task == null ? UiLang.ListName(List) : Task.Title; } }
            public string Color { get { return List == null || String.IsNullOrEmpty(List.Color) ? Brand.Accent : List.Color; } }
            public DateTime? Due { get { return Task == null ? List.Due : Task.Due; } }
            public bool Timed { get { return Task == null ? List.Timed : Task.Timed; } }
            public bool Overdue;
            public bool Done { get { return Task != null && Task.Done; } }
        }

        public MainWindow(Planner app)
        {
            this.app = app;
            var options = app.State.Options;
            view = options.StartView;
            sort = configuredSort = options.TaskSort;
            Title = "CKYTODO";
            var workArea = WindowWorkArea.For(this);
            Width = Math.Min(1250, workArea.Width); Height = Math.Min(840, workArea.Height);
            Action<Size> setMinimums = area => {
                MinWidth = Math.Min(680, area.Width); MinHeight = Math.Min(510, area.Height);
            };
            setMinimums(workArea); WindowWorkArea.Track(this, setMinimums);
            WindowStartupLocation = WindowStartupLocation.CenterScreen;
            FontWeight = Brand.BodyWeight;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            UseLayoutRounding = true;
            Background = shell.Background = DialogTheme.Canvas;
            Content = shell;
            bulkPrompt = new DeleteOverlay(this, shell);
            shell.ColumnDefinitions.Add(sideWidth);
            shell.ColumnDefinitions.Add(Star());
            sideFrame = new Border { Background = DialogTheme.Selected };
            sidebarDrag = new SidebarDrag(this, sideFrame, app.MoveSidebarRow, RefreshView, DialogTheme.Indicator);
            sideFrame.Child = sidebar;
            shell.Children.Add(sideFrame);
            Panel.SetZIndex(sideFrame, 2);
            shade = new Border { Background = DialogTheme.Shadow, Opacity = .29, Visibility = Visibility.Collapsed };
            shade.MouseLeftButtonDown += delegate { navExpanded = false; RefreshView(); };
            Grid.SetColumnSpan(shade, 2); Panel.SetZIndex(shade, 1); shell.Children.Add(shade);
            Put(shell, workspace, 0, 1);
            workspace.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            workspace.RowDefinitions.Add(new RowDefinition());
            var commandFrame = new Border { Background = DialogTheme.Canvas, BorderBrush = DialogTheme.Ink, BorderThickness = new Thickness(0, 0, 0, 2) };
            var commands = Columns(-1, 18, -2, -2);
            commands.Margin = new Thickness(24, 12, 24, 12);
            commandFrame.Child = commands;
            workspace.Children.Add(commandFrame);
            Put(workspace, page, 1, 0);
            InstallSplitters();
            var searchFrame = new Border { Background = DialogTheme.Surface, CornerRadius = new CornerRadius(1),
                BorderBrush = DialogTheme.Ink, BorderThickness = new Thickness(1, 1, 2, 2) };
            var searchSlot = Columns(-1);
            searchSlot.ColumnDefinitions[0].MaxWidth = 440;
            searchFrame.Height = 38;
            searchSlot.Children.Add(searchFrame);
            commands.Children.Add(searchSlot);
            var searchGrid = Columns(34, -1, 32);
            searchFrame.Child = searchGrid;
            searchGrid.Children.Add(Glyph("search", DialogTheme.Soft, 15));
            var input = new Grid();
            Put(searchGrid, input, 0, 1);
            hint.VerticalAlignment = VerticalAlignment.Center;
            hint.IsHitTestVisible = false;
            input.SizeChanged += delegate { UpdateSearchHint(); };
            search.Background = Brushes.Transparent;
            search.BorderThickness = new Thickness(0);
            search.Foreground = DialogTheme.Ink;
            search.CaretBrush = DialogTheme.Link;
            search.SelectionBrush = DialogTheme.Purple;
            hint.Foreground = DialogTheme.Muted;
            search.Padding = new Thickness(0);
            search.FontSize = 13;
            search.VerticalContentAlignment = VerticalAlignment.Center;
            search.GotKeyboardFocus += delegate { searchFrame.BorderBrush = DialogTheme.Link; searchFrame.BorderThickness = new Thickness(2); };
            search.LostKeyboardFocus += delegate { searchFrame.BorderBrush = DialogTheme.Ink; searchFrame.BorderThickness = new Thickness(1, 1, 2, 2); };
            input.Children.Add(hint);
            input.Children.Add(search);
            clearSearch = Btn(Glyph("close", Muted, 12), delegate { search.Clear(); search.Focus(); }, "");
            clearSearch.Visibility = Visibility.Hidden;
            Put(searchGrid, clearSearch, 0, 2);
            search.TextChanged += delegate {
                if (undoToggle != null) ForgetUndo();
                hint.Visibility = search.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                clearSearch.Visibility = search.Text.Length == 0 ? Visibility.Hidden : Visibility.Visible;
                if (searchRefresh == null) searchRefresh = Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(delegate {
                    searchRefresh = null; RefreshView();
                }));
            };
            addTask = ActionButton("plus", "", delegate { NewTask(); }, true);
            addTask.MinWidth = 122;
            InstallUndo(commands);
            Put(commands, addTask, 0, 3);
            // ActualWidth on the transformed content is the client width in design DIPs.
            shell.SizeChanged += delegate(object sender, SizeChangedEventArgs e) {
                if (!e.WidthChanged || shell.ActualWidth <= 0) return;
                if (compact != (shell.ActualWidth < 940) || narrow != (shell.ActualWidth < 610)) RefreshView();
                else LayoutSidebars(shell.ActualWidth);
            };
            PreviewKeyDown += OnKey;
            app.Changed += RefreshView;
            clock.Tick += delegate { UpdateClock(DateTime.Now); };
            IsVisibleChanged += delegate { if (IsVisible) UpdateClock(DateTime.Now); };
            UpdateClock(DateTime.Now);
            clock.Start();
            Closed += delegate { StopScheduleWork(); clock.Stop(); app.Changed -= RefreshView; if (searchRefresh != null) searchRefresh.Abort(); };
            RefreshView();
        }

        void UpdateClock(DateTime now)
        {
            // Fire just after the next minute boundary even after sleep or waking.
            clock.Interval = TimeSpan.FromMilliseconds(60025 - now.Second * 1000 - now.Millisecond);
            if (IsVisible && view == "calendar") RefreshStaleSources();
            if (lastToday != now.Date) {
                if (selected == lastToday) SetCalendarDate(now.Date);
                lastToday = now.Date;
                RefreshView();
            } else if ((nextDeadline.HasValue && nextDeadline <= now) ||
                       (timelineClock != null && !timelineClock.SetTime(now))) {
                RefreshView();
            }
        }

        static DateTime FirstOfMonth(DateTime day) { return new DateTime(day.Year, day.Month, 1); }
        static Brush B(string value)
        {
            Brush result;
            if (!BrushesByColor.TryGetValue(value, out result))
            {
                try { result = new SolidColorBrush((Color)ColorConverter.ConvertFromString(value)); }
                catch (FormatException) { result = new SolidColorBrush(Colors.Gray); }
                result.Freeze(); BrushesByColor[value] = result;
            }
            return result;
        }
        static TextBlock Text(string value, double size, string color, bool bold = false)
        {
            return new TextBlock { Text = value ?? "", FontFamily = Brand.Font, FontSize = size, Foreground = B(color),
                FontWeight = bold ? FontWeights.Bold : Brand.BodyWeight, TextTrimming = TextTrimming.CharacterEllipsis,
                VerticalAlignment = VerticalAlignment.Center };
        }
        static Border Surface(string color, double radius, string line = null, Thickness? stroke = null)
        {
            return new Border { Background = B(color), CornerRadius = new CornerRadius(radius), BorderBrush = line == null ? null : B(line),
                BorderThickness = stroke ?? new Thickness(0) };
        }
        static Geometry GeometryFor(string path)
        {
            Geometry geometry;
            if (!Geometries.TryGetValue(path, out geometry)) {
                geometry = Geometry.Parse(path); geometry.Freeze(); Geometries[path] = geometry;
            }
            return geometry;
        }
        static Border ShadowBox(Border face, double offset)
        {
            var layers = new Grid();
            var shadow = new Border { Background = B(Theme.Shadow), CornerRadius = face.CornerRadius, Margin = new Thickness(offset, offset, 0, 0), IsHitTestVisible = false };
            layers.Children.Add(shadow); var spacing = face.Margin; face.Margin = new Thickness(0, 0, offset, offset); layers.Children.Add(face);
            return new Border { Child = layers, Margin = spacing };
        }
        static TextBlock Number(string value, double size, string color, bool bold = false)
        {
            var label = Text(value, size, color, bold);
            label.FontFamily = Brand.Digits;
            if (!bold) label.FontWeight = Brand.MonoWeight;
            return label;
        }
        static TextBlock MonoText(string value, double size, string color, bool bold = false)
        {
            var label = Text(value, size, color, bold);
            label.FontFamily = Brand.Mono;
            if (!bold) label.FontWeight = Brand.HasEnglish(value) ? FontWeights.Bold : Brand.MonoWeight;
            return label;
        }
        static Path Shape(string geometry, string fill, string stroke = null, double weight = 1)
        {
            return new Path { Data = GeometryFor(geometry), Fill = fill == null ? null : B(fill), Stroke = stroke == null ? null : B(stroke), StrokeThickness = weight, StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round };
        }
        static ColumnDefinition Star() { return new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) }; }
        static Grid Columns(params double[] widths)
        {
            var result = new Grid();
            foreach (double width in widths) result.ColumnDefinitions.Add(new ColumnDefinition { Width = width == -1 ? new GridLength(1, GridUnitType.Star) : width == -2 ? GridLength.Auto : new GridLength(width) });
            return result;
        }
        static void Put(Grid grid, UIElement item, int row, int col)
        {
            Grid.SetRow(item, row); Grid.SetColumn(item, col); grid.Children.Add(item);
        }
        static Style ScrollStyle(string thumbColor)
        {
            const string xaml = @"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='ScrollBar'>
                <Setter Property='Width' Value='8'/><Setter Property='Background' Value='Transparent'/>
                <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='ScrollBar'><Grid Background='Transparent'>
                <Track x:Name='PART_Track' Orientation='Vertical' IsDirectionReversed='True'>
                <Track.DecreaseRepeatButton><RepeatButton Command='ScrollBar.PageUpCommand' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.DecreaseRepeatButton>
                <Track.Thumb><Thumb MinHeight='20'><Thumb.Template><ControlTemplate TargetType='Thumb'><Border Background='THUMB_COLOR' Width='4' HorizontalAlignment='Center' Margin='0,1' CornerRadius='2'/></ControlTemplate></Thumb.Template></Thumb></Track.Thumb>
                <Track.IncreaseRepeatButton><RepeatButton Command='ScrollBar.PageDownCommand' Focusable='False'><RepeatButton.Template><ControlTemplate TargetType='RepeatButton'><Border Background='Transparent'/></ControlTemplate></RepeatButton.Template></RepeatButton></Track.IncreaseRepeatButton>
                </Track></Grid></ControlTemplate></Setter.Value></Setter></Style>";
            return (Style)XamlReader.Parse(xaml.Replace("THUMB_COLOR", thumbColor));
        }
        static ScrollViewer Scroll(UIElement content, bool inSidebar = false)
        {
            var viewer = new ScrollViewer {
                Content = content, Focusable = false,
                VerticalScrollBarVisibility = inSidebar ? ScrollBarVisibility.Hidden : ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled
            };
            if (!inSidebar) viewer.Resources.Add(typeof(ScrollBar), PageScroll);
            return viewer;
        }
        static readonly Style MenuOption = (Style)XamlReader.Parse(
            @"<Style xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation' xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='MenuItem'>
                <Setter Property='Template'><Setter.Value><ControlTemplate TargetType='MenuItem'>
                  <Border x:Name='option' Padding='6,5' Margin='1' CornerRadius='2' BorderThickness='1' BorderBrush='Transparent' Background='Transparent'>
                    <DockPanel>
                      <Grid x:Name='checkSpace' Width='16' Margin='0,0,6,0' Visibility='Collapsed'>
                        <Path x:Name='mark' Visibility='Hidden' Data='M1 6 L5 10 L13 2' Stroke='{TemplateBinding Foreground}' StrokeThickness='2' VerticalAlignment='Center'/>
                      </Grid>
                      <ContentPresenter ContentSource='Header' RecognizesAccessKey='True' VerticalAlignment='Center'/>
                    </DockPanel>
                  </Border>
                  <ControlTemplate.Triggers>
                    <Trigger Property='IsCheckable' Value='True'><Setter TargetName='checkSpace' Property='Visibility' Value='Visible'/></Trigger>
                    <Trigger Property='IsChecked' Value='True'><Setter TargetName='mark' Property='Visibility' Value='Visible'/><Setter TargetName='option' Property='Background' Value='ACCENT_COLOR'/></Trigger>
                    <Trigger Property='IsHighlighted' Value='True'><Setter TargetName='option' Property='Background' Value='TINT_COLOR'/><Setter TargetName='option' Property='BorderBrush' Value='FOCUS_COLOR'/></Trigger>
                  </ControlTemplate.Triggers>
                </ControlTemplate></Setter.Value></Setter>
              </Style>".Replace("ACCENT_COLOR", "{DynamicResource CKYTODO.Field.Accent}").Replace("TINT_COLOR", "{DynamicResource CKYTODO.Field.Tint}").Replace("FOCUS_COLOR", "{DynamicResource CKYTODO.Field.Link}"));

        ContextMenu OptionsMenu()
        {
            var menu = new ContextMenu { FontFamily = Brand.Mono, FontWeight = Brand.MonoWeight, Foreground = B(Ink), Background = B(CardPaper),
                BorderBrush = B(ControlLine), BorderThickness = new Thickness(1), Padding = new Thickness(3), ItemContainerStyle = MenuOption };
            TextScale.Apply(menu, app.State.Options.FontScalePercent);
            return menu;
        }

        static Button Btn(object content, Action action, string name)
        {
            var button = new Button { Content = content, Template = ButtonChrome.Inline, Background = Brushes.Transparent,
                BorderThickness = new Thickness(0), Padding = new Thickness(0), HorizontalContentAlignment = HorizontalAlignment.Stretch,
                VerticalContentAlignment = VerticalAlignment.Center, Cursor = Cursors.Hand, ToolTip = name };
            AutomationProperties.SetName(button, name);
            button.Click += delegate { action(); };
            return button;
        }
        static StackPanel ActionLabel(string glyph, string label, bool primary)
        {
            var row = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Center };
            var icon = Glyph(glyph, primary ? Theme.OnAccent : Link, 15);
            icon.Margin = new Thickness(0, 0, 7, 0); row.Children.Add(icon);
            row.Children.Add(glyph == "sort" ? MonoText(label, 12, Link, true) : Text(label, 13, primary ? Theme.OnAccent : Link, true));
            return row;
        }
        static Button ActionButton(string glyph, string label, Action action, bool primary = false)
        {
            var button = Btn(ActionLabel(glyph, label, primary), action, label);
            button.Template = primary ? ButtonChrome.Primary : ButtonChrome.Command;
            button.Background = B(primary ? Violet : Rail);
            button.Padding = new Thickness(11, 6, 11, 6);
            return button;
        }
        static Viewbox Glyph(string key, string color, double size)
        {
            return Glyph(key, B(color), size);
        }
        static Viewbox Glyph(string key, Brush color, double size)
        {
            string geometry;
            switch (key)
            {
                case "today": geometry = "M12 2 V4 M12 20 V22 M2 12 H4 M20 12 H22 M4.9 4.9 L6.3 6.3 M17.7 17.7 L19.1 19.1 M4.9 19.1 L6.3 17.7 M17.7 6.3 L19.1 4.9 M17 12 A5 5 0 1 1 7 12 A5 5 0 1 1 17 12"; break;
                case "upcoming": geometry = "M3 6 H19 M3 12 H14 M3 18 H10 M16 14 L20 18 L16 22 M12 18 H20"; break;
                case "important": geometry = "M12 2.8 L14.9 8.7 L21.5 9.6 L16.8 14.2 L17.9 20.8 L12 17.7 L6.1 20.8 L7.2 14.2 L2.5 9.6 L9.1 8.7 Z"; break;
                case "all": geometry = "M4 4 H8 V8 H4 Z M11 6 H21 M4 10 H8 V14 H4 Z M11 12 H21 M4 16 H8 V20 H4 Z M11 18 H21"; break;
                case "completed": geometry = "M21 12 A9 9 0 1 1 3 12 A9 9 0 1 1 21 12 M7.5 12 L10.5 15 L16.6 8.9"; break;
                case "calendar": geometry = "M3 6 Q3 4 5 4 H19 Q21 4 21 6 V19 Q21 21 19 21 H5 Q3 21 3 19 Z M7 2 V7 M17 2 V7 M3 10 H21 M7 14 H9 M12 14 H14"; break;
                case "widget": geometry = "M3 5 H21 V18 H3 Z M3 9 H21 M7 9 V18 M9 21 H15"; break;
                case "settings": geometry = "M3 6 H8 M13 6 H21 M3 12 H14 M19 12 H21 M3 18 H5 M10 18 H21 M12 6 A2 2 0 1 1 8 6 A2 2 0 1 1 12 6 M18 12 A2 2 0 1 1 14 12 A2 2 0 1 1 18 12 M9 18 A2 2 0 1 1 5 18 A2 2 0 1 1 9 18"; break;
                case "plus": geometry = "M12 4 V20 M4 12 H20"; break;
                case "import": geometry = "M12 3 V14 M7.5 9.5 L12 14 L16.5 9.5 M4 15 V20 H20 V15"; break;
                case "close": geometry = "M6 6 L18 18 M18 6 L6 18"; break;
                case "search": geometry = "M16 10 A6 6 0 1 1 4 10 A6 6 0 1 1 16 10 M14.5 14.5 L21 21"; break;
                case "left": geometry = "M14.5 5 L7.5 12 L14.5 19"; break;
                case "right": geometry = "M9.5 5 L16.5 12 L9.5 19"; break;
                case "down": geometry = "M5 9 L12 16 L19 9"; break;
                case "undo": geometry = "M8 4 L3 9 L8 14 M3 9 H14 A5.5 5.5 0 0 1 14 20 H8"; break;
                case "sort": geometry = "M3 6 H20 M3 12 H15 M3 18 H9"; break;
                case "check": geometry = "M4 12 L9.5 17.5 L20 6.5"; break;
                case "edit": geometry = "M4 20 L8 19 L20 7 L16 3 L4 15 Z M14 5 L18 9"; break;
                case "trash": geometry = "M3 6 H21 M9 6 V3 H15 V6 M5 6 L6 21 H18 L19 6 M10 10 V17 M14 10 V17"; break;
                case "list": geometry = "M4 6 H10 L12 8 H20 V19 H4 Z"; break;
                default: geometry = "M5 5 H19 V19 H5 Z"; break;
            }
            var canvas = new Canvas { Width = 24, Height = 24 };
            canvas.Children.Add(new Path { Data = GeometryFor(geometry), Stroke = color, StrokeThickness = 1.65,
                StrokeLineJoin = PenLineJoin.Round, StrokeStartLineCap = PenLineCap.Round, StrokeEndLineCap = PenLineCap.Round });
            return new Viewbox { Child = canvas, Height = size, Width = size, HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center };
        }
        static string Weekday(DateTime date) { return date.ToString("dddd", UiLang.Culture); }
        static string ShortDate(DateTime date) { return date.ToString(UiLang.Pick("M月d日", "MMM d"), UiLang.Culture); }
        static string DueLabel(DateTime? due, bool timed)
        {
            if (!due.HasValue) return UiLang.Pick("无截止日期", "No due date");
            DateTime d = due.Value;
            string day = d.Date == DateTime.Today ? UiLang.Pick("今天", "Today") :
                d.Date == DateTime.Today.AddDays(1) ? UiLang.Pick("明天", "Tomorrow") :
                d.Year == DateTime.Today.Year ? ShortDate(d) : UiLang.Date(d);
            return day + (timed ? "  " + d.ToString("HH:mm") : "");
        }
        void NewTask() { app.EditTask(null, view == "list" ? listId : null, view == "calendar" ? (DateTime?)selected : view == "today" ? (DateTime?)DateTime.Today : null); }
        void OnKey(object sender, KeyEventArgs e)
        {
            if (bulkPrompt.Active) return;
            if (bulkIds != null && e.Key == Key.Escape) { StopBulk(); e.Handled = true; return; }
            if (bulkIds != null && e.Key == Key.A && Keyboard.Modifiers == ModifierKeys.Control && !search.IsKeyboardFocusWithin)
            { SelectAllCompleted(); e.Handled = true; return; }
            if (resizing != null && e.Key == Key.Escape) { EndResize(false); e.Handled = true; return; }
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.Z && undoToggle != null &&
                !(e.OriginalSource is TextBoxBase) && !(Keyboard.FocusedElement is TextBoxBase) && !search.IsKeyboardFocusWithin) {
                UndoLastToggle(); e.Handled = true; return;
            }
            if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.F) { search.Focus(); search.SelectAll(); }
            else if (Keyboard.Modifiers == (ModifierKeys.Control | ModifierKeys.Shift) && e.Key == Key.N) app.EditList();
            else if (Keyboard.Modifiers == ModifierKeys.Control && e.Key == Key.N) NewTask();
            else if (e.Key == Key.Escape && navExpanded) { navExpanded = false; RefreshView(); }
            else if (e.Key == Key.Escape && search.Text.Length > 0) search.Clear();
            else return;
            e.Handled = true;
        }
        void Go(string target, string id = null)
        {
            ForgetUndo();
            if (view == "calendar" && target != "calendar") importNotice = null;
            view = target; listId = id; navExpanded = false;
            if (search.Text.Length > 0) {
                search.Clear();
                if (searchRefresh != null) RefreshView();
            } else RefreshView();
        }
        // A short month only clamps the current selection. Keep the requested
        // day until an explicit date selection replaces it.
        int preferredMonthDay;

        void SetCalendarDate(DateTime date)
        {
            if (date.Date != selected) pageNumbers.Remove(UiLang.Pick("当日安排", "Agenda"));
            selected = date.Date;
            month = FirstOfMonth(date);
            preferredMonthDay = date.Day;
            revealWeekDay = true;
        }

        internal void SelectDate(DateTime date)
        {
            SetCalendarDate(date);
            Go("calendar");
            if (compact && agendaHeading != null)
            {
                var heading = agendaHeading;
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate {
                    if (heading != agendaHeading) return;
                    double top = heading.TranslatePoint(new Point(), contentScroll).Y + contentScroll.VerticalOffset;
                    contentScroll.ScrollToVerticalOffset(Math.Max(0, top - 8));
                }));
            }
        }
        void ChangeMonth(int amount)
        {
            if ((amount < 0 && month.Year == 1 && month.Month == 1) || (amount > 0 && month.Year == 9999 && month.Month == 12)) return;
            if (preferredMonthDay == 0) preferredMonthDay = selected.Day;
            month = month.AddMonths(amount);
            selected = month.AddDays(Math.Min(preferredMonthDay, DateTime.DaysInMonth(month.Year, month.Month)) - 1);
            RefreshView();
        }
        void UpdateSearchHint()
        {
            hint.Text = hint.ActualWidth < (UiLang.En ? 218 : 144)
                ? UiLang.Pick("搜索", "Search") : AutomationProperties.GetName(search);
        }

        void RefreshCommands()
        {
            commandLanguage = app.State.Options.Language;
            Language = System.Windows.Markup.XmlLanguage.GetLanguage(UiLang.Culture.Name);
            FontFamily = Brand.Font;
            search.FontFamily = hint.FontFamily = Brand.Mono;
            commandTheme = Theme.Key;
            clearSearch.Content = Glyph("close", Muted, 12);
            undoButton.Background = B(Rail);
            leftHandle.Localize();
            rightHandle.Localize();
            search.FontWeight = hint.FontWeight = Brand.MonoWeight;
            AutomationProperties.SetName(search, UiLang.Pick("搜索任务、清单或标签", "Search tasks, lists or tags"));
            UpdateSearchHint();
            string clear = UiLang.Pick("清空搜索", "Clear search");
            clearSearch.ToolTip = clear;
            AutomationProperties.SetName(clearSearch, clear);
            string add = UiLang.Pick("新建任务", "New Task");
            addTask.Content = ActionLabel("plus", add, true);
            addTask.ToolTip = add + "  Ctrl+N";
            AutomationProperties.SetName(addTask, add);
            pageNumbers.Clear();
        }

        public void RefreshView()
        {
            if (DeferDateJumpRefresh()) return;
            if (app.IsEditingItem) { refreshAfterEditor = true; return; }
            if (sidebarDrag.DeferRefresh()) return;
            if (rebuilding) return;
            if (searchRefresh != null) { searchRefresh.Abort(); searchRefresh = null; }
            refreshAfterEditor = false;
            rebuilding = true;
            try
            {
                var options = app.State.Options;
                bool appearanceChanged = commandTheme != Theme.Key || options.Language != commandLanguage || FontFamily != Brand.Font;
                if (appearanceChanged) RefreshCommands();
                addTask.Background = Personalization.Current.AccentBrush;
                double factor = TextScale.Apply(shell, options.FontScalePercent);
                var host = VisualTreeHelper.GetParent(shell) as FrameworkElement;
                double available = host == null ? 0 : host.ActualWidth;
                if (available <= 0) available = ActualWidth > 0 ? ActualWidth : Width;
                available /= factor;
                bool newIndex = UpdateIndex(DateTime.Now);
                bool sidebarLayoutChanged = compact != (available < 940) || narrow != (available < 610);
                compact = available < 940; narrow = available < 610;
                if (!narrow) navExpanded = false;
                if (newIndex || appearanceChanged) aside = null;
                string savedSort = options.TaskSort;
                if (configuredSort != savedSort) { sort = configuredSort = savedSort; pageNumbers.Clear(); }
                if (view == "list" && (listId == null || !listsById.ContainsKey(listId))) { view = "all"; listId = null; }
                string query = search.Text.Trim();
                if (view != "completed" || query.Length != 0) bulkIds = null;
                string pageKey = view + "|" + listId + "|" + query + "|" + (view == "calendar" ? options.CalendarView + "|" + (options.CalendarView == "month" ? month.ToString("yyyyMM") : selected.ToString("yyyyMMdd")) : "");
                double offset = pageKey == lastPageKey && contentScroll != null ? contentScroll.VerticalOffset : 0;
                double horizontal = pageKey == lastPageKey && timelineHorizontal != null ? timelineHorizontal.HorizontalOffset : 0;
            if (lastPageKey != pageKey) {
                pageNumbers.Clear();
                revealWeekDay = view == "calendar" && options.CalendarView == "week";
            }
                lastPageKey = pageKey; agendaHeading = null; timelineHorizontal = null; timelineClock = null;
                bool calendarPage = view == "calendar" && query.Length == 0;
                bool singleColumn = compact || (calendarPage ? options.CalendarView != "month" : !options.ShowTaskAside);
                if (page.ColumnDefinitions.Count == 0) page.ColumnDefinitions.Add(Star());
                if (singleColumn && page.ColumnDefinitions.Count > 1) page.ColumnDefinitions.RemoveAt(1);
                if (!singleColumn && page.ColumnDefinitions.Count == 1) page.ColumnDefinitions.Add(new ColumnDefinition());
                LayoutSidebars(available);
                Grid.SetColumnSpan(sideFrame, navExpanded ? 2 : 1);
                sideFrame.HorizontalAlignment = navExpanded ? HorizontalAlignment.Left : HorizontalAlignment.Stretch;
                sideFrame.Width = navExpanded ? 185 : Double.NaN;
                shade.Visibility = navExpanded ? Visibility.Visible : Visibility.Collapsed;
                if (newIndex || appearanceChanged || sidebarLayoutChanged || sidebarExpanded != navExpanded || sidebarSession != Accounts.Current) {
                    double navOffset = listScroll == null ? 0 : listScroll.VerticalOffset;
                    sidebarExpanded = navExpanded; BuildSidebar();
                    if (navOffset > 0 && listScroll != null) listScroll.ScrollToVerticalOffset(navOffset);
                } else {
                    foreach (var pair in workspaceSelection) pair.Value(query.Length == 0 && pair.Key == view);
                    foreach (var pair in listSelection) pair.Value(query.Length == 0 && view == "list" && pair.Key == listId);
                }
                bool keepAside = !singleColumn && !calendarPage && asideMonth == month && asideSelected == selected && asideSundayFirst == options.SundayFirst;
                for (int i = page.Children.Count - 1; i >= 0; i--)
                    if (!keepAside || page.Children[i] != aside) page.Children.RemoveAt(i);
                if (query.Length == 0 && view == "calendar") BuildCalendarPage(); else BuildTasksPage(query);
                if (timelineClock == null || selected != DateTime.Today) locateCurrentTime = false;
                if (offset > 0) contentScroll.ScrollToVerticalOffset(offset);
                if (horizontal > 0 && timelineHorizontal != null) timelineHorizontal.ScrollToHorizontalOffset(horizontal);
            }
            finally { rebuilding = false; }
        }

        internal void ResumeEditorRefresh()
        {
            if (refreshAfterEditor) RefreshView();
        }

        void BuildSidebar()
        {
            workspaceSelection.Clear(); listSelection.Clear();
            sidebarDrag.SetPageNavigation(null, null);
            sidebarDrag.Scroll = null;
            sidebar.Children.Clear(); sidebar.LastChildFill = true;
            if (narrow && !navExpanded)
            {
                var actions = new StackPanel { Margin = new Thickness(3, 9, 3, 0) };
                actions.Children.Add(Brand.Mark(30));
                var reveal = Btn(Glyph("all", Theme.SideIcon, 21), delegate { navExpanded = true; RefreshView(); }, UiLang.Pick("打开导航与清单", "Open navigation and lists"));
                SideButton(reveal);
                reveal.Height = 34; reveal.Margin = new Thickness(0, 7, 0, 0); actions.Children.Add(reveal);
                var label = Text(UiLang.Pick("导航", "Menu"), 11, Theme.SideIcon, true); label.HorizontalAlignment = HorizontalAlignment.Center;
                actions.Children.Add(Btn(label, delegate { navExpanded = true; RefreshView(); }, UiLang.Pick("导航", "Menu")));
                var settings = Btn(Glyph("settings", Theme.SideIcon, 20), delegate { app.OpenSettings(); }, UiLang.Pick("设置", "Settings")); settings.Height = 40;
                SideButton(settings);
                var account = AccountButton(true);
                DockPanel.SetDock(account, Dock.Bottom); sidebar.Children.Add(account);
                DockPanel.SetDock(settings, Dock.Bottom); sidebar.Children.Add(settings); sidebar.Children.Add(actions); listScroll = null;
                return;
            }
            if (navExpanded)
            {
                var close = Btn(Text(UiLang.Pick("收起导航  ×", "Close menu  ×"), 12, Ink, true), delegate { navExpanded = false; RefreshView(); }, UiLang.Pick("收起导航", "Close menu"));
                close.HorizontalContentAlignment = HorizontalAlignment.Right; close.Padding = new Thickness(6, 8, 12, 0);
                DockPanel.SetDock(close, Dock.Top); sidebar.Children.Add(close);
            }
            var brand = Columns(40, -1);
            brand.Margin = new Thickness(16, 22, 8, 22);
            brand.Children.Add(Brand.Mark(38));
            var wordmark = Text("CKYTODO", TightSidebar ? 17 : 20, Ink, true); wordmark.Margin = new Thickness(6, 0, 0, 0);
            Put(brand, wordmark, 0, 1); DockPanel.SetDock(brand, Dock.Top); sidebar.Children.Add(brand);

            var bottom = new StackPanel { Margin = new Thickness(12, 8, 12, 12) };
            bottom.Children.Add(Line(new Thickness(3, 2, 3, 8), Theme.SideEdge));
            var widgetNode = Columns(27, -1, 26);
            widgetNode.Children.Add(Glyph("widget", Theme.SideIcon, 17)); Put(widgetNode, Text(UiLang.En && TightSidebar ? "Widget" : UiLang.Pick("桌面小组件", "Desktop widget"), 13, Ink), 0, 1);
            bool widgetVisible = app.State.WidgetVisible;
            var indicator = Surface(widgetVisible ? Lime : Theme.SideRule, 0);
            indicator.Height = 14;
            indicator.Padding = new Thickness(3, 0, 3, 0);
            var thumb = Surface(Theme.Shadow, 0);
            thumb.Width = thumb.Height = 8;
            thumb.VerticalAlignment = VerticalAlignment.Center;
            thumb.HorizontalAlignment = widgetVisible ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            indicator.Child = thumb;
            Put(widgetNode, indicator, 0, 2);
            var toggle = Btn(widgetNode, delegate { app.SetWidget(!app.State.WidgetVisible); },
                widgetVisible ? UiLang.Pick("隐藏桌面小组件", "Hide desktop widget") : UiLang.Pick("显示桌面小组件", "Show desktop widget"));
            SideButton(toggle);
            toggle.Padding = new Thickness(6, 8, 6, 8);
            bottom.Children.Add(toggle);
            bottom.Children.Add(Nav("settings", UiLang.Pick("设置", "Settings"), false, null, delegate { app.OpenSettings(); }));
            bottom.Children.Add(AccountButton(false));
            DockPanel.SetDock(bottom, Dock.Bottom); sidebar.Children.Add(bottom);

            var menu = new StackPanel { Margin = new Thickness(12, 0, 12, 0) };
            menu.Children.Add(SideLabel(UiLang.Pick("工作空间", "Workspace")));
            bool active = search.Text.Trim().Length == 0;
            foreach (string id in app.State.Options.WorkspaceOrder)
            {
                string title;
                switch (id) {
                    case "today": title = UiLang.Pick("今日待办", "Today"); break;
                    case "upcoming": title = UiLang.Pick("未来七天", "Next 7 Days"); break;
                    case "important": title = UiLang.Pick("重要任务", "Important"); break;
                    case "all": title = UiLang.Pick("全部任务", "All Tasks"); break;
                    case "completed": title = UiLang.Pick("已完成", "Completed"); break;
                    case "calendar": title = UiLang.Pick("日历", "Calendar"); break;
                    default: continue;
                }
                int? count = id == "calendar" ? (int?)null : workspaceCounts[id];
                menu.Children.Add(sidebarDrag.Row(Nav(id, title, active && view == id, count, delegate { Go(id); }, null, paint => workspaceSelection[id] = paint), true, id));
            }
            menu.Children.Add(Line(new Thickness(6, 16, 6, 13), Theme.SideEdge));
            var listTitle = Columns(-1, 28); listTitle.Margin = new Thickness(0, 0, 0, 5);
            listTitle.Children.Add(SideLabel(UiLang.Pick("我的清单", "My Lists")));
            var addList = Btn(Glyph("plus", Theme.SideIcon, 14), delegate { app.EditList(); }, UiLang.Pick("新建清单  Ctrl+Shift+N", "New List  Ctrl+Shift+N"));
            SideButton(addList);
            Put(listTitle, addList, 0, 1); menu.Children.Add(listTitle);
            Paged(menu, app.State.Lists.Count, UiLang.Pick("清单导航", "My Lists"), 30, delegate(Panel parent, int start, int end) {
                listSelection.Clear();
                for (int i = start; i < end; i++) {
                    var l = app.State.Lists[i]; int count = tasksByList[l.Id].Count(e => !e.Done);
                    parent.Children.Add(sidebarDrag.Row(Nav(null, UiLang.ListName(l), search.Text.Trim().Length == 0 && view == "list" && l.Id == listId, count,
                        delegate { Go("list", l.Id); }, l.Color, paint => listSelection[l.Id] = paint), false, l.Id));
                }
            }, true);
            listScroll = Scroll(menu, true); sidebar.Children.Add(listScroll); sidebarDrag.Scroll = listScroll;
        }
        Button AccountButton(bool collapsed)
        {
            var session = Accounts.Current;
            sidebarSession = session;
            var name = AccountWindow.DisplayName(session);
            var avatar = AccountArt.Image(session == null ? 0 : session.Avatar, collapsed ? 26 : 32);
            sidebarAvatar = avatar;
            var button = Btn(collapsed ? avatar : null, delegate {
                AccountWindow.ShowProfile(this, delegate {
                    if (session != null && sidebarSession == session) sidebarAvatar.Source = AccountArt.Bitmap(session.Avatar);
                });
            },
                AccountWindow.TitleLabel + " · " + name);
            AutomationProperties.SetAutomationId(button, "AccountProfile");
            SideButton(button);
            button.Margin = collapsed ? new Thickness(3, 4, 3, 8) : new Thickness(0, 7, 0, 0);
            button.Padding = collapsed ? new Thickness(0, 6, 0, 6) : new Thickness(7, 6, 5, 6);
            if (!collapsed) {
                var content = Columns(32, -1, 13);
                button.Content = content;
                content.Children.Add(avatar);
                var labels = new StackPanel { Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
                labels.Children.Add(Text(name, 13, Ink, true));
                labels.Children.Add(Text(session == null || session.IsOffline ? AccountWindow.SignInLabel :
                    AccountWindow.Kind(session), 11, Link));
                Put(content, labels, 0, 1);
                Put(content, Glyph("right", Theme.SideIcon, 13), 0, 2);
            }
            return button;
        }
        static Grid SideLabel(string label)
        {
            var band = Columns(-2, -1);
            band.Margin = new Thickness(3, 3, 5, 6);
            var labelFrame = Surface(Theme.SideLabel, 0);
            labelFrame.Padding = new Thickness(5, 2, 5, 2);
            labelFrame.Child = MonoText(label, 12, Ink, true);
            band.Children.Add(labelFrame);
            var rule = Line(new Thickness(0), Theme.SideRule); rule.VerticalAlignment = VerticalAlignment.Center;
            Put(band, rule, 0, 1);
            return band;
        }
        static Border Line(Thickness margin, string color = null)
        {
            var line = Surface(color ?? Rule, 0); line.Height = 1; line.Margin = margin; return line;
        }
        static void SideButton(Button button)
        {
            button.Template = ButtonChrome.Navigation;
            button.Background = B(Theme.SideKey);
            button.BorderBrush = B(Theme.SideEdge);
        }
        Button Nav(string glyph, string title, bool current, int? count, Action action, string color = null, Action<Action<bool>> register = null)
        {
            // Leave room for “Next 7 Days” with a count badge.
            bool tight = UiLang.En && TightSidebar;
            var btn = Btn(null, action, title);
            btn.Padding = tight ? new Thickness(4, 0, 4, 0) : new Thickness(8, 0, 6, 0);
            btn.Height = 36;
            SideButton(btn);
            btn.Margin = new Thickness(0, 1, 0, 1);
            bool? painted = null;
            Action<bool> paint = delegate(bool selectedRow) {
                if (painted == selectedRow) return;
                painted = selectedRow;
                var node = Columns(tight ? 23 : 27, -1, -2);
                if (glyph != null) node.Children.Add(Glyph(glyph, selectedRow ? Theme.OnAccent : Theme.SideIcon, 17));
                else { var swatch = Surface(color ?? Brand.Accent, 1, selectedRow ? Theme.OnAccent : Theme.SideIcon, new Thickness(1)); swatch.Width = swatch.Height = 11; node.Children.Add(swatch); }
                var caption = glyph != null ? MonoText(title, tight ? 12 : 13, selectedRow ? Theme.OnAccent : Ink, selectedRow) :
                    Text(title, 13, selectedRow ? Theme.OnAccent : Ink, selectedRow);
                if (glyph == null && !selectedRow && Brand.HasEnglish(title)) caption.FontWeight = FontWeights.SemiBold;
                Put(node, caption, 0, 1);
                if (app.State.Options.SidebarCounts && count.GetValueOrDefault() > 0) {
                    var n = Number(count.Value.ToString(), 11, selectedRow ? Link : Ink, true);
                    var badge = Surface(selectedRow ? Theme.SideKey : Theme.SideBadge, 2);
                    int pad = tight ? 4 : 6;
                    badge.Padding = new Thickness(pad, 1, pad, 1); badge.Child = n;
                    badge.VerticalAlignment = VerticalAlignment.Center; Put(node, badge, 0, 2);
                }
                btn.Template = selectedRow ? ButtonChrome.Selected : ButtonChrome.Navigation;
                btn.Content = node; btn.Background = B(selectedRow ? Violet : Theme.SideKey);
                btn.BorderBrush = B(selectedRow ? Ink : Theme.SideEdge);
            };
            paint(current); if (register != null) register(paint); return btn;
        }
        void BuildTasksPage(string query)
        {
            var body = new StackPanel { Margin = new Thickness(compact ? 19 : 27, 20, compact ? 19 : 26, 24) };
            contentScroll = Scroll(body);
            TodoList list = null; if (listId != null) listsById.TryGetValue(listId, out list);
            string title = query.Length > 0 ? UiLang.Pick("搜索结果", "Search Results") : view == "list" && list != null ? UiLang.ListName(list) :
                view == "today" ? UiLang.Pick("今日待办", "Today") : view == "upcoming" ? UiLang.Pick("未来七天", "Next 7 Days") : view == "important" ? UiLang.Pick("重要任务", "Important") : view == "completed" ? UiLang.Pick("已完成", "Completed") : UiLang.Pick("全部任务", "All Tasks");
            var records = GetTaskPage(query);
            if (records.Count == 0) bulkIds = null;
            if (bulkIds == null) {
                selectAll = moveSelected = null;
                selectedCount = null;
                page.Children.Add(contentScroll);
            }
            else ShowBulkBar(records.Count);
            var heading = Columns(-1, -2); var headline = Text(title, 30, Ink, true);
            if (view == "list") { headline.TextWrapping = TextWrapping.Wrap; headline.TextTrimming = TextTrimming.None; }
            heading.Children.Add(headline);
            if (view == "list" && list != null && query.Length == 0) Put(heading, ActionButton("edit", UiLang.Pick("编辑清单", "Edit List"), delegate { app.EditList(list.Id); }), 0, 1);
            if (view == "completed" && query.Length == 0 && records.Count > 0 && bulkIds == null)
                Put(heading, ActionButton("trash", UiLang.Pick("批量删除", "Bulk delete"), BeginBulk), 0, 1);
            body.Children.Add(heading);
            string caption = query.Length > 0 ? "“" + query + "”  ·  " + (UiLang.En ? UiLang.Count(records.Count, "result", "results") : records.Count + UiLang.Zh(" 项结果")) :
                view == "today" ? UiLang.Date(DateTime.Today) + "  ·  " + Weekday(DateTime.Today) :
                view == "upcoming" ? ShortDate(DateTime.Today) + UiLang.Pick(" 至 ", " – ") + ShortDate(DateTime.Today.AddDays(6)) :
                view == "list" && list != null && list.Due.HasValue ? UiLang.Pick("清单截止  ·  ", "List due  ·  ") + DueLabel(list.Due, list.Timed) :
                UiLang.En ? UiLang.Count(records.Count, "task", "tasks") : records.Count + UiLang.Zh(" 项任务");
            var subtitle = MonoText(caption, UiLang.En ? 12 : 13, Soft); subtitle.TextWrapping = TextWrapping.Wrap; subtitle.TextTrimming = TextTrimming.None;
            subtitle.Margin = new Thickness(0, 4, 0, 20); body.Children.Add(subtitle);
            bool showProgress = view == "today" && query.Length == 0 && app.State.Options.ShowTodayProgress;
            if (showProgress) body.Children.Add(DayCard());

            var toolsRow = Columns(-1, -2); toolsRow.Margin = new Thickness(0, showProgress ? 18 : 4, 0, 8);
            toolsRow.Children.Add(SectionHeading(query.Length > 0 ? UiLang.Pick("匹配条目", "Matches") : view == "today" ? UiLang.Pick("任务安排", "My tasks") : UiLang.Pick("任务", "Tasks")));
            var sortButton = ActionButton("sort", sort == "priority" ? UiLang.Pick("按重要性", "Priority") : sort == "created" ? UiLang.Pick("按创建时间", "Date created") : UiLang.Pick("按截止时间", "Due date"), delegate { });
            sortButton.Padding = new Thickness(8, 4, 8, 4);
            var orderMenu = OptionsMenu();
            string[] keys = { "due", "priority", "created" }; string[] options = { UiLang.Pick("按截止时间", "Due date"), UiLang.Pick("按重要性", "Priority"), UiLang.Pick("按创建时间", "Date created") };
            for (int j = 0; j < keys.Length; j++) { string key = keys[j]; var item = new MenuItem { Header = options[j], IsCheckable = true, IsChecked = sort == key }; item.Click += delegate { sort = key; RefreshView(); }; orderMenu.Items.Add(item); }
            sortButton.Click += delegate { orderMenu.PlacementTarget = sortButton; orderMenu.Placement = PlacementMode.Bottom; orderMenu.IsOpen = true; };
            Put(toolsRow, sortButton, 0, 1); body.Children.Add(toolsRow);

            if (records.Count == 0)
            {
                string message = query.Length > 0 ? UiLang.Pick("没有找到匹配的条目", "No matching items") : view == "completed" ? UiLang.Pick("还没有已完成的任务", "No completed tasks yet") : view == "important" ? UiLang.Pick("还没有标记为重要的任务", "No important tasks yet") : view == "upcoming" ? UiLang.Pick("未来七天暂无截止事项", "Nothing due in the next 7 days") : view == "today" ? UiLang.Pick("今天的安排是空的", "Nothing due today") : UiLang.Pick("清单里还没有任务", "No tasks yet");
                body.Children.Add(Empty(message, query.Length > 0 ? UiLang.Pick("清空搜索", "Clear search") : view == "completed" || view == "important" ? UiLang.Pick("查看全部任务", "View all tasks") : UiLang.Pick("添加任务", "Add task"),
                    delegate { if (query.Length > 0) search.Clear(); else if (view == "completed" || view == "important") Go("all"); else NewTask(); }));
            }
            else foreach (var section in records.Sections) AddSection(body, section.Title, section.Rows, records.Search);
            if (!compact && app.State.Options.ShowTaskAside) {
                bool sunday = app.State.Options.SundayFirst;
                if (aside == null || asideMonth != month || asideSelected != selected || asideSundayFirst != sunday) {
                    aside = BuildAside(); asideMonth = month; asideSelected = selected; asideSundayFirst = sunday;
                }
                if (aside.Parent == null) Put(page, aside, 0, 1);
            }
        }
        static string ProgressInk { get { return Theme.Ink; } }

        Grid DayCard()
        {
            var card = new Grid();
            AutomationProperties.SetAutomationId(card, "TodayProgressCard");
            var shadow = Surface(Theme.Shadow, 4);
            shadow.Margin = new Thickness(4, 4, 0, 0);
            shadow.IsHitTestVisible = false;
            card.Children.Add(shadow);

            var face = Surface(Theme.Hero, 4, Theme.Outline, new Thickness(2));
            face.Height = 155; face.Margin = new Thickness(0, 0, 4, 4); card.Children.Add(face);
            var columns = Columns(-1, -1); face.Child = columns;
            if (Theme.Dark) columns.Background = DuskSky.Wide;
            var copy = new StackPanel();
            copy.Children.Add(Text(UiLang.Pick("今日进度", "Today’s progress"), 14, ProgressInk, true));
            var values = new StackPanel { Orientation = Orientation.Horizontal };
            AutomationProperties.SetAutomationId(values, "TodayProgressValues");
            values.Children.Add(Number(todayDone.ToString(), 48, ProgressInk, true));
            var slash = Number("/", 25, Soft); slash.Margin = new Thickness(4, 4, 4, 0); values.Children.Add(slash);
            values.Children.Add(Number(todayTotal.ToString(), 35, ProgressInk, true));
            var suffix = Text(UiLang.Pick("项完成", "done"), 12, ProgressInk, true); suffix.VerticalAlignment = VerticalAlignment.Bottom;
            suffix.Margin = new Thickness(7, 0, 0, 8); values.Children.Add(suffix);
            copy.Children.Add(new Viewbox { Child = values, MaxWidth = 290, HorizontalAlignment = HorizontalAlignment.Left,
                StretchDirection = StretchDirection.DownOnly });

            double ratio = todayTotal == 0 ? 0 : (double)todayDone / todayTotal;
            var meter = Columns(110, -2); meter.Margin = new Thickness(0, 5, 0, 0); copy.Children.Add(meter);
            var track = Surface(Theme.SideKey, 0, ProgressInk, new Thickness(1)); track.Height = 11;
            AutomationProperties.SetAutomationId(track, "TodayProgressTrack");
            var segments = new Grid();
            segments.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(ratio, GridUnitType.Star) });
            segments.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1-ratio, GridUnitType.Star) });
            var fill = Surface(Personalization.Current.Meter, 0); AutomationProperties.SetAutomationId(fill, "TodayProgressFill");
            segments.Children.Add(fill); track.Child = segments; meter.Children.Add(track);
            var percent = Number(Math.Round(100 * ratio, MidpointRounding.AwayFromZero) + "%", 13, ProgressInk, true);
            percent.Margin = new Thickness(8, 0, 0, 0); Put(meter, percent, 0, 1);

            // Each half scales into its own column, including at large text sizes.
            columns.Children.Add(new Viewbox { Child = copy, StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(19, 8, 0, 8) });
            var art = new Viewbox { Child = CalendarArt(), MaxWidth = 267, MaxHeight = 147, Stretch = Stretch.Uniform,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center,
                Margin = new Thickness(0, 0, 9, 0), IsHitTestVisible = false };
            AutomationProperties.SetAutomationId(art, "TodayProgressArt"); Put(columns, art, 0, 1);
            return card;
        }

        static Canvas CalendarArt()
        {
            var art = new Canvas { Width = 260, Height = 155 };
            string pen = Theme.Shadow;
            if (!Theme.Dark) art.Children.Add(Shape("M33 35 H226 M22 57 H243 M12 79 H252 M21 101 H245 M31 123 H228 M48 22 V136 M72 14 V143 M96 12 V145 M120 8 V146 M144 8 V146 M168 12 V145 M192 14 V143 M216 22 V136", null, Theme.ArtGrid));
            art.Children.Add(Shape("M57 122 L170 150 L222 121 L113 98 Z", Theme.ArtShadow));
            art.Children.Add(Shape("M100 22 L209 45 L180 136 L70 115 Z", pen, pen, 2.5));
            art.Children.Add(Shape("M98 18 L205 41 L176 132 L68 111 Z", Theme.ArtSpine, pen, 2.5));
            art.Children.Add(Shape("M91 17 L195 39 L168 129 L61 106 Z", Theme.Dark ? "#CDBCE2" : Theme.SideBadge, pen, 2.5));
            art.Children.Add(Shape("M84 15 L187 37 L159 125 L54 103 Z", Theme.Dark ? "#FFF6E9" : Paper, pen, 2.7));
            art.Children.Add(Shape("M84 15 L187 37 L180 59 L77 37 Z", Theme.Dark ? Theme.Meter : Theme.ArtHeader, pen, 2.7));
            art.Children.Add(Shape("M101 12 L96 27 M124 17 L119 32 M147 22 L142 37 M170 26 L165 41", null, pen, 5));
            art.Children.Add(Shape("M82 50 L128 60 M78 63 L113 71 M74 75 L102 81 M70 87 L93 92", null, Theme.Dark ? "#9B92BB" : Theme.SideRule, 3.5));
            art.Children.Add(Shape("M104 78 L117 73 L128 88 L161 63 L171 73 L125 111 Z", pen, pen, 2.7));
            art.Children.Add(Shape("M101 74 L114 69 L126 84 L159 59 L168 68 L123 106 Z", Theme.Marker, pen, 2.7));
            art.Children.Add(Shape("M47 32 L50 41 L59 44 L50 47 L47 56 L44 47 L35 44 L44 41 Z", "#FFFFFF", pen, 1.7));
            art.Children.Add(Shape("M222 80 H227 V88 H235 V93 H227 V101 H222 V93 H214 V88 H222 Z", Theme.Marker, pen, 1.5));
            art.Children.Add(Shape("M39 96 H45 V102 H39 Z M199 17 H205 V23 H199 Z", Theme.Dark ? Theme.Link : Theme.ArtHeader));
            return art;
        }
        static Border Empty(string text, string actionLabel, Action action)
        {
            var frame = Surface(CardPaper, 4, Rule, new Thickness(1)); frame.Padding = new Thickness(10, 17, 10, 17);
            var content = new StackPanel { HorizontalAlignment = HorizontalAlignment.Center }; frame.Child = content;
            var art = new Canvas { Width = 64, Height = 45, HorizontalAlignment = HorizontalAlignment.Center, IsHitTestVisible = false };
            art.Children.Add(Shape("M11 11 H29 L34 16 H55 V37 H11 Z", Ink, Ink, 2));
            art.Children.Add(Shape("M8 9 H26 L31 14 H52 V35 H8 Z", Theme.Hero, Ink, 2));
            art.Children.Add(Shape("M17 22 L20 8 L44 12 L41 25 Z", CardPaper, Ink, 1.7));
            art.Children.Add(Shape("M8 35 L14 19 H58 L52 35 Z", Theme.SectionFill, Ink, 2));
            art.Children.Add(Shape("M47 4 H52 M49.5 1.5 V6.5", null, Theme.Mono ? Theme.Meter : Theme.Arcade ? Theme.Hover : Violet, 2)); content.Children.Add(art);
            var label = Text(text, 15, Ink, true); label.HorizontalAlignment = HorizontalAlignment.Center; label.Margin = new Thickness(0, 4, 0, 8); content.Children.Add(label);
            var button = ActionButton(actionLabel == UiLang.Pick("添加任务", "Add task") ? "plus" : actionLabel == UiLang.Pick("清空搜索", "Clear search") ? "close" : "right", actionLabel, action);
            button.HorizontalAlignment = HorizontalAlignment.Center; content.Children.Add(button); return frame;
        }
        void AddSection(Panel parent, string title, List<Entry> group, TaskQuery query)
        {
            if (group.Count == 0) return;
            if (title != null)
            {
                var label = MonoText(title + "   " + group.Count, 12, title == UiLang.Pick("已逾期", "Overdue") ? Urgent : Soft, true);
                label.Margin = new Thickness(0, 5, 0, 7); parent.Children.Add(label);
            }
            Paged(parent, group.Count, title ?? (view == "calendar" ? UiLang.Pick("当日安排", "Agenda") : UiLang.Pick("任务", "Tasks")), 24, delegate(Panel container, int start, int end) {
                var frame = Surface(CardPaper, 1, Theme.Outline, new Thickness(1)); frame.Margin = new Thickness(0, 0, 0, 12);
                var rows = new StackPanel(); frame.Child = rows;
                for (int i = start; i < end; i++) { if (i > start) rows.Children.Add(Line(new Thickness(10, 0, 10, 0))); rows.Children.Add(TaskRow(group[i], query)); }
                container.Children.Add(ShadowBox(frame, 2));
            });
        }
        void Paged(Panel parent, int count, string key, int size, Action<Panel, int, int> render, bool navigation = false)
        {
            if (count <= size) { render(parent, 0, count); return; }
            int pages = (count - 1) / size + 1;
            int current = 0;
            if (navigation) current = listPage; else pageNumbers.TryGetValue(key, out current);
            current = Math.Min(current, pages - 1);
            var bar = Columns(28, -1, 28); bar.Margin = new Thickness(1, 3, 1, 8);
            var position = Number("", 12, Ink, true); position.HorizontalAlignment = HorizontalAlignment.Center;
            Put(bar, position, 0, 1);
            var items = new StackPanel(); parent.Children.Add(bar); parent.Children.Add(items);
            Action update = null;
            var prev = Btn(Glyph("left", Ink, 14), delegate { current--; update(); }, key + UiLang.Pick("上一页", " · Previous page"));
            var next = Btn(Glyph("right", Ink, 14), delegate { current++; update(); }, key + UiLang.Pick("下一页", " · Next page"));
            foreach (var b in new[] { prev, next }) {
                if (navigation) SideButton(b);
                else { b.Template = ButtonChrome.Small; b.Background = B(CardPaper); }
                b.Height = 26;
            }
            bar.Children.Add(prev); Put(bar, next, 0, 2);
            update = delegate {
                current = Math.Max(0, Math.Min(current, pages - 1));
                if (navigation) listPage = current; else pageNumbers[key] = current;
                position.Text = (current + 1) + " / " + pages;
                prev.IsEnabled = current > 0; prev.Opacity = prev.IsEnabled ? 1 : .4;
                next.IsEnabled = current < pages - 1; next.Opacity = next.IsEnabled ? 1 : .4;
                int start = current * size; items.Children.Clear(); render(items, start, Math.Min(count, start + size));
            };
            if (navigation) {
                sidebarDrag.PageButton(prev, -1); sidebarDrag.PageButton(next, 1);
                sidebarDrag.SetPageNavigation(direction => {
                    int destination = current + direction;
                    if (destination < 0 || destination >= pages) return false;
                    current = destination; update(); return true;
                }, items);
            }
            update();
        }
        FrameworkElement TaskRow(Entry entry, TaskQuery query)
        {
            bool dense = app.State.Options.CompactRows;
            bool selecting = bulkIds != null && entry.Task != null && entry.Done;
            var row = Columns(28, -1, 30); row.Margin = new Thickness(9, dense ? 1 : 4, 7, dense ? 1 : 4);
            if (!selecting && entry.Task != null)
            {
                var check = Btn(entry.Done ? Glyph("check", Theme.OnAccent, 14) : null, delegate { ToggleRow(entry.Task); },
                    entry.Done ? UiLang.Pick("重新打开 ", "Reopen ") + entry.Title : UiLang.Pick("完成 ", "Complete ") + entry.Title);
                check.Template = ButtonChrome.Check;
                check.Background = B(entry.Done ? Violet : CardPaper);
                check.HorizontalContentAlignment = HorizontalAlignment.Center;
                row.Children.Add(check);
            }
            else if (entry.Task == null) row.Children.Add(Glyph("list", entry.Color, 18));
            var details = new StackPanel { Margin = new Thickness(4, dense ? 2 : 5, 2, dense ? 2 : 5) };
            var title = Text(entry.Title, 15, entry.Done && !selecting ? Muted : Ink, true); title.TextWrapping = TextWrapping.Wrap; title.TextTrimming = TextTrimming.None;
            if (entry.Done && !selecting) title.TextDecorations = TextDecorations.Strikethrough; details.Children.Add(title);
            if (query != null) {
                var excerpt = query.Preview(entry);
                if (!String.IsNullOrEmpty(excerpt)) {
                    var hintLine = Text(excerpt, 12, Link);
                    hintLine.ToolTip = excerpt;
                    hintLine.Margin = new Thickness(0, 2, 0, 0);
                    details.Children.Add(hintLine);
                }
            }
            var meta = new WrapPanel { Margin = new Thickness(0, dense ? 1 : 4, 0, 0) };
            if (entry.List != null && (entry.Task == null || app.State.Options.ShowTaskList))
            {
                var chip = Surface(Rail, 2); chip.Padding = new Thickness(5, 1, 6, 1); chip.Margin = new Thickness(0, 0, 8, 0);
                var panel = new StackPanel { Orientation = Orientation.Horizontal };
                var marker = Surface(entry.Color, 1, Ink, new Thickness(0.8)); marker.Width = marker.Height = 8;
                panel.Children.Add(marker);
                var tag = MonoText(entry.Task == null ? (entry.Due.HasValue ? UiLang.Pick("清单截止", "List due") : UiLang.Pick("清单", "List")) : UiLang.ListName(entry.List), 11, Soft);
                tag.MaxWidth = 145; tag.TextWrapping = TextWrapping.Wrap; tag.TextTrimming = TextTrimming.None;
                tag.Margin = new Thickness(4, 0, 0, 0); panel.Children.Add(tag); chip.Child = panel; meta.Children.Add(chip);
            }
            if (entry.Due.HasValue) { var d = Number((entry.Overdue ? UiLang.Pick("逾期 · ", "Overdue · ") : "") + DueLabel(entry.Due, entry.Timed), 11, entry.Overdue ? Urgent : Soft, entry.Overdue); d.Margin = new Thickness(0, 0, 9, 0); meta.Children.Add(d); }
            if (entry.Task != null && entry.Task.Priority == 2) { var high = Surface(Theme.Dark || Theme.Mono || Theme.Arcade ? Theme.DangerFill : "#FCE2E9", 2); high.Padding = new Thickness(5, 0, 5, 0); high.Child = MonoText(UiLang.Pick("紧急", "Urgent"), 11, Urgent, true); high.Margin = new Thickness(0, 0, 7, 0); meta.Children.Add(high); }
            if (entry.Task != null && entry.Task.Steps.Count > 0) {
                var steps = entry.Task.Steps;
                var progress = MonoText(UiLang.Pick("子步骤 ", "Steps ") + steps.Count(s => s.Done) + "/" + steps.Count, 11, Soft);
                progress.Margin = new Thickness(0, 0, 8, 0);
                meta.Children.Add(progress);
            }
            if (app.State.Options.ShowTaskTags && entry.Task != null && !String.IsNullOrWhiteSpace(entry.Task.Tags)) {
                var tags = MonoText(entry.Task.Tags, 11, Muted); tags.MaxWidth = 155; tags.TextWrapping = TextWrapping.Wrap;
                tags.TextTrimming = TextTrimming.None; meta.Children.Add(tags);
            }
            if (meta.Children.Count > 0) details.Children.Add(meta);
            if (selecting) return BulkRow(entry.Task, row, details);
            Put(row, Btn(details, delegate { OpenEntry(entry); }, UiLang.Pick("编辑 ", "Edit ") + entry.Title), 0, 1);
            if (entry.Task != null)
            {
                var star = Btn(Glyph("important", entry.Task.Priority == 0 ? Muted : Link, 16), delegate { app.ToggleImportant(entry.Task.Id); }, entry.Task.Priority == 0 ? UiLang.Pick("标为重要", "Mark as important") : UiLang.Pick("取消重要标记", "Remove importance"));
                star.Width = star.Height = 27; star.Template = ButtonChrome.Tiny; star.Background = B(entry.Task.Priority > 0 ? Theme.ImportantFill : CardPaper); Put(row, star, 0, 2);
            }
            return row;
        }
        void OpenEntry(Entry entry) { if (entry.Task != null) app.EditTask(entry.Task.Id); else app.EditList(entry.List.Id); }

        static Grid SectionHeading(string title)
        {
            var heading = Columns(-2, -1);
            var ticket = Surface(Theme.SectionFill, 0, Theme.Outline, new Thickness(1));
            ticket.Padding = new Thickness(8, 3, 8, 3);
            ticket.Child = Text(title, 15, Ink, true);
            heading.Children.Add(ticket);
            var rule = Line(new Thickness(0, 0, 5, 0), ControlLine);
            rule.VerticalAlignment = VerticalAlignment.Center;
            Put(heading, rule, 0, 1);
            return heading;
        }

        FrameworkElement BuildAside()
        {
            var frame = Surface(Rail, 0, ControlLine, new Thickness(1, 0, 0, 0));
            var contents = new StackPanel { Margin = new Thickness(17, 24, 17, 20) };
            frame.Child = Scroll(contents);
            contents.Children.Add(SectionHeading(UiLang.Pick("日历速览", "Calendar")));
            var card = Surface(CardPaper, 1, Theme.Outline, new Thickness(1)); card.Margin = new Thickness(0, 12, 1, 0); card.Padding = new Thickness(6, 7, 6, 6);
            var dates = new StackPanel(); card.Child = dates; contents.Children.Add(ShadowBox(card, 2));
            var monthBar = MonthBar(true); monthBar.Margin = new Thickness(3, 0, 1, 6); dates.Children.Add(monthBar);
            dates.Children.Add(MonthGrid(true));
            var open = Btn(Text(UiLang.Pick("查看完整日历  →", "Open calendar  →"), 12, Link, true), delegate { Go("calendar"); }, UiLang.Pick("查看完整日历", "Open calendar")); open.Template = ButtonChrome.Small; open.Background = B(Lavender); open.Margin = new Thickness(0, 8, 0, 0); open.Padding = new Thickness(8, 5, 8, 5); open.HorizontalAlignment = HorizontalAlignment.Left; contents.Children.Add(open);
            var nextHeading = SectionHeading(UiLang.Pick("即将截止", "Upcoming")); nextHeading.Margin = new Thickness(0, 18, 0, 4); contents.Children.Add(nextHeading);
            var next = upcomingPreview;
            if (next.Count == 0) { var note = Text(UiLang.Pick("暂无即将截止的事项", "No upcoming deadlines"), 12, Soft); note.Margin = new Thickness(0, 12, 0, 4); contents.Children.Add(note); }
            foreach (var entry in next)
            {
                var e = entry; var item = Columns(13, -1); var dot = Surface(e.Color, 1, Ink, new Thickness(0.8)); dot.Width = dot.Height = 8; dot.VerticalAlignment = VerticalAlignment.Top; dot.Margin = new Thickness(0, 7, 0, 0); item.Children.Add(dot);
                var copy = new StackPanel { Margin = new Thickness(3, 0, 0, 0) }; copy.Children.Add(Text(e.Title, 13, Ink, true));
                var when = Number((e.Task == null ? UiLang.Pick("清单截止  ·  ", "List due  ·  ") : "") + DueLabel(e.Due, e.Timed), 11, Soft); when.Margin = new Thickness(0, 3, 0, 0); copy.Children.Add(when); Put(item, copy, 0, 1);
                var button = Btn(item, delegate { OpenEntry(e); }, UiLang.Pick("编辑 ", "Edit ") + e.Title); button.Margin = new Thickness(0, 6, 0, 0); button.Padding = new Thickness(0, 4, 1, 4); contents.Children.Add(button);
            }
            return frame;
        }
        Grid MonthBar(bool mini)
        {
            var bar = Columns(-1, mini ? 23 : 31, mini ? 23 : 31, mini ? 0 : (UiLang.En ? 70 : 56));
            string period = UiLang.Month(month);
            if (mini) bar.Children.Add(Text(period, 13, Ink, true)); else bar.Children.Add(JumpDateHeading(period, 20));
            var prev = Btn(Glyph("left", Soft, 14), delegate { ChangeMonth(-1); }, UiLang.Pick("上个月", "Previous month")); prev.Height = mini ? 25 : 30; Put(bar, prev, 0, 1);
            var next = Btn(Glyph("right", Soft, 14), delegate { ChangeMonth(1); }, UiLang.Pick("下个月", "Next month")); Put(bar, next, 0, 2);
            prev.IsEnabled = month != DateTime.MinValue;
            next.IsEnabled = month != FirstOfMonth(DateTime.MaxValue);
            foreach (var b in new[] { prev, next }) { b.Template = ButtonChrome.Tiny; b.Background = B(CardPaper); b.Margin = new Thickness(1, 1, 1, 1); }
            if (!mini)
            {
                var today = Btn(Text(UiLang.Pick("今天", "Today"), 12, Link, true), delegate { SelectDate(DateTime.Today); }, UiLang.Pick("回到今天", "Go to today")); today.Background = B(Lavender); today.Template = ButtonChrome.Small; today.HorizontalContentAlignment = HorizontalAlignment.Center; today.Margin = new Thickness(5, 1, 0, 1); Put(bar, today, 0, 3);
            }
            return bar;
        }
        Border DateStamp(DateTime day, string label, double size, string plainInk)
        {
            bool active = HasActiveDeadline(day), today = day == DateTime.Today;
            var stamp = Surface(active ? TaskGreen : today ? Violet : "#00000000", 0,
                today ? Link : active ? TaskGreenInk : null,
                today ? new Thickness(1, 1, 1, 3) : active ? new Thickness(1) : new Thickness(0));
            stamp.HorizontalAlignment = HorizontalAlignment.Center;
            stamp.VerticalAlignment = VerticalAlignment.Center;
            stamp.Padding = new Thickness(3, 0, 3, 0);
            stamp.Child = CenterText(label, size, active ? TaskGreenInk : today ? Theme.OnAccent : plainInk, true);
            string status = today ? UiLang.Pick("今天", "Today") : "";
            if (active) status += (today ? " · " : "") + UiLang.Pick("有待办截止", "Tasks due");
            AutomationProperties.SetAutomationId(stamp, "DateStamp" + day.ToString("yyyyMMdd", CultureInfo.InvariantCulture));
            AutomationProperties.SetItemStatus(stamp, status);
            if (status.Length > 0) stamp.ToolTip = status;
            return stamp;
        }

        FrameworkElement MonthGrid(bool mini)
        {
            int firstWeekday = (int)WorkspaceOptions.FirstWeekday(app.State.Options);
            var grid = new Grid(); for (int i = 0; i < 7; i++) grid.ColumnDefinitions.Add(Star());
            if (!mini) AutomationProperties.SetAutomationId(grid, "MonthGrid");
            grid.RowDefinitions.Add(new RowDefinition { Height = new GridLength(mini ? 23 : 27) });
            for (int i = 0; i < 7; i++)
            {
                var strip = Surface(Lavender, 0, ControlLine, new Thickness(0, 0, 0, 1)); var label = MonoText(Week[(firstWeekday + i) % 7], mini ? 10 : 12, Ink, true); label.HorizontalAlignment = HorizontalAlignment.Center; strip.Child = label; Put(grid, strip, 0, i);
            }
            int leadingDays = ((int)month.DayOfWeek - firstWeekday + 7) % 7;
            int days = DateTime.DaysInMonth(month.Year, month.Month);
            int weeks = (leadingDays + days + 6) / 7;
            for (int w = 0; w < weeks; w++)
            {
                grid.RowDefinitions.Add(new RowDefinition { Height = mini ? new GridLength(27) : new GridLength(1, GridUnitType.Star) });
                for (int i = 0; i < 7; i++)
                {
                    DateTime d;
                    if (!WorkspaceOptions.TryCalendarDay(month, w * 7 + i - leadingDays, out d)) continue;
                    List<Entry> daily; dated.TryGetValue(d, out daily);
                    var items = mini ? null : CalendarItems(d);
                    bool chosen = d == selected, inside = d.Month == month.Month;
                    bool weekend = inside && app.State.Options.HighlightWeekends &&
                        (d.DayOfWeek == DayOfWeek.Saturday || d.DayOfWeek == DayOfWeek.Sunday);
                    var stamp = DateStamp(d, d.Day.ToString(), mini ? 12 : 14, chosen ? Link : inside ? Ink : Muted);
                    stamp.MinWidth = mini ? 22 : 26;
                    stamp.MinHeight = mini ? 20 : 22;
                    FrameworkElement face;
                    if (mini)
                    {
                        if (chosen) {
                            var outline = Surface(Lavender, 0, Link, new Thickness(1));
                            outline.Margin = new Thickness(0, 1, 0, 1); outline.Child = stamp; face = outline;
                        } else if (weekend) {
                            var tint = Surface(Personalization.Current.Weekend, 0);
                            tint.Child = stamp; face = tint;
                        } else face = stamp;
                    }
                    else
                    {
                        var cell = Surface(chosen ? Lavender : weekend ? Personalization.Current.Weekend : inside ? CardPaper : Paper, 0, chosen ? Link : Rule,
                            chosen ? new Thickness(2) : new Thickness(i == 0 ? 0 : 1, 1, 0, 0));
                        var content = new Grid { Margin = new Thickness(4, 3, 4, 2), ClipToBounds = true }; content.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto }); content.RowDefinitions.Add(new RowDefinition()); cell.Child = content;
                        stamp.HorizontalAlignment = HorizontalAlignment.Left; content.Children.Add(stamp);
                        if (items.Count > 0)
                        {
                            AddMonthPreview(content,items);
                        }
                        face = cell;
                    }
                    string dayLabel = UiLang.Date(d) + (daily == null ? UiLang.Pick(" · 无截止事项", " · Nothing due") :
                        " · " + (UiLang.En ? UiLang.Count(daily.Count, "deadline", "deadlines") : daily.Count + UiLang.Zh(" 项截止")));
                    int meetings = mini ? 0 : items.Count(x => x.Event != null);
                    if (meetings > 0) dayLabel += " · " + (UiLang.En ? UiLang.Count(meetings, "event", "events") : meetings + UiLang.Zh(" 项日程"));
                    var button = Btn(face, delegate { SelectDate(d); }, dayLabel);
                    var status = AutomationProperties.GetItemStatus(stamp);
                    if (chosen) status = (status.Length > 0 ? status + " · " : "") + UiLang.Pick("已选择", "Selected");
                    AutomationProperties.SetItemStatus(button, status);
                    button.VerticalContentAlignment = VerticalAlignment.Stretch; Put(grid, button, w + 1, i);
                }
            }
            return grid;
        }
    }
}
