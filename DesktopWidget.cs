using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Dayfold
{
    // Classic desktops can paint a child window. On the newer "raised desktop"
    // Progman has no redirectable surface: an ordinary WPF child can still pass
    // hit testing while none of its pixels appear. Use a composed tool window
    // immediately above its desktop owner on those shells.
    internal sealed class DesktopWidget
    {
        const int CardWidth = 326;
        const int FrameCorner = 1;
        static readonly Brush Ink = Paint("#211A29"), Quiet = Paint("#615869"), Paper = Paint("#FFFCF5"),
            Purple = Paint(Brand.Accent), Link = Paint("#493068"), Lavender = Paint("#EEE5FF"), SelectedFill = Paint("#E9DCFF"),
            White = Brushes.White, Rule = Paint("#CBC3CA"), FieldLine = Paint("#6F6379"), Lilac = Paint("#D6BFFF"),
            DeadlineFill = Paint("#B7E875"), DeadlineInk = Paint("#315326"),
            Overdue = Paint("#92234E"), UrgentFill = Paint("#FAE6ED");
        readonly Planner app;
        readonly DispatcherTimer timer;
        HwndSource source;
        Border card;
        ScrollViewer agendaScroll;
        StackPanel agendaHeading;
        FrameworkElement monthPlot;
        FrameworkElement wordmark;
        Button headerAdd, todayLink;
        Border calendarStrip, agendaSection;
        Grid dateBand;
        TextBlock dayNumber;
        StackPanel dateCaption;
        Button openButton;
        string openCaption;
        ResizeSession resize;
        IntPtr desktop, preferredMonitor;
        bool requested, dragging, stopped, ownedPopup;
        NativePoint dragMouse;
        NativeRect dragWindow;
        double screenX, screenY, lastScaleX, lastScaleY;
        int regionWidth, regionHeight, regionRadius;
        bool positioning, refreshPending;
        Agenda renderedAgenda;
        DateTime renderedAt, nextDeadline;
        string selectedId;
        bool selectedIsList;
        AgendaRow selectedRow;
        readonly Dictionary<TextBlock, Entry> timedLabels = new Dictionary<TextBlock, Entry>();

        public DesktopWidget(Planner app)
        {
            this.app = app;
            screenX = app.State.WidgetX;
            screenY = app.State.WidgetY;
            timer = new DispatcherTimer(DispatcherPriority.Background);
            timer.Interval = TimeSpan.FromSeconds(3);
            timer.Tick += delegate { MaintainDesktop(DateTime.Now); };
        }

        public void SetVisible(bool visible)
        {
            if (stopped || timer.Dispatcher.HasShutdownStarted) return;
            requested = visible;
            if (visible)
            {
                MaintainDesktop(DateTime.Now);
                if (requested && !stopped) timer.Start();
            }
            else
            {
                selectedId = null;
                timer.Stop();
                ReleaseWindow();
            }
        }

        public void ShutdownWidget()
        {
            stopped = true;
            requested = false;
            timer.Stop();
            ReleaseWindow();
        }

        public void RestorePosition()
        {
            resize = null;
            preferredMonitor = IntPtr.Zero;
            screenX = app.State.WidgetX;
            screenY = app.State.WidgetY;
            if (refreshPending || card == null) RefreshView();
            else PositionCard(true);
        }

        public void RevealOnCurrentDisplay()
        {
            if (stopped || timer.Dispatcher.HasShutdownStarted) return;
            NativePoint cursor;
            IntPtr monitor = GetCursorPos(out cursor) ? MonitorFromPoint(cursor, 2) :
                MonitorFromWindow(GetForegroundWindow(), 1);
            if (monitor != IntPtr.Zero)
            {
                var work = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                bool onDisplay = HasPosition() &&
                    MonitorFromPoint(new NativePoint((int)screenX, (int)screenY), 0) == monitor;
                if (onDisplay && GetMonitorInfo(monitor, ref work))
                {
                    NativeRect bounds;
                    int width = CardWidth, height = 1;
                    if (source != null && !source.IsDisposed && GetWindowRect(source.Handle, out bounds))
                    {
                        width = bounds.Right - bounds.Left;
                        height = bounds.Bottom - bounds.Top;
                    }
                    onDisplay = screenX >= work.Work.Left && screenX + width <= work.Work.Right &&
                        screenY >= work.Work.Top && screenY + height <= work.Work.Bottom;
                }
                if (!onDisplay)
                {
                    preferredMonitor = monitor;
                    screenX = screenY = double.NaN;
                }
            }
            app.SetWidget(true);
            if (!requested) return;
            PositionCard(true);
            if (HasPosition()) app.SaveWidgetPosition(screenX, screenY);
        }

        bool HasPosition()
        {
            return screenX >= int.MinValue && screenX <= int.MaxValue &&
                screenY >= int.MinValue && screenY <= int.MaxValue;
        }

        void ReleaseWindow()
        {
            dragging = false;
            if (resize != null) { screenX = resize.Bounds.Left; screenY = resize.Bounds.Top; }
            resize = null;
            HwndSource previous = source;
            source = null;
            card = null;
            agendaScroll = null;
            agendaHeading = null;
            monthPlot = null;
            wordmark = null;
            headerAdd = todayLink = null;
            calendarStrip = null;
            agendaSection = null;
            dateBand = null;
            dayNumber = null;
            dateCaption = null;
            openButton = null;
            selectedRow = null;
            renderedAgenda = null;
            timedLabels.Clear();
            refreshPending = false;
            desktop = IntPtr.Zero;
            ownedPopup = false;
            lastScaleX = lastScaleY = 0;
            regionWidth = regionHeight = regionRadius = 0;
            if (previous != null)
            {
                previous.Disposed -= SourceDisposed;
                previous.DpiChanged -= SourceDpiChanged;
                if (!previous.IsDisposed) previous.Dispose();
            }
        }

        void SourceDisposed(object sender, EventArgs args)
        {
            // Native destruction can happen while Explorer is rebuilding its
            // desktop. The next timer tick will find a new owner.
            if (!ReferenceEquals(sender, source)) return;
            source.Disposed -= SourceDisposed;
            source = null;
            ReleaseWindow();
        }

        void MaintainDesktop(DateTime now)
        {
            if (!requested || stopped || timer.Dispatcher.HasShutdownStarted) return;
            if (source == null || source.IsDisposed || source.CompositionTarget == null || !IsWindow(desktop) ||
                !IsWindow(source.Handle) || GetParent(source.Handle) != desktop ||
                !IsWindowVisible(desktop) ||
                ownedPopup != RequiresDesktopPopup(desktop) ||
                FindWindowEx(desktop, IntPtr.Zero, "SHELLDLL_DefView", null) == IntPtr.Zero)
            {
                ReleaseWindow();
                // Explorer can be absent briefly after a shell restart or a
                // display change. Recreate only after its icon host exists.
                desktop = FindDesktopHost();
                if (desktop == IntPtr.Zero) return;
                try
                {
                    var p = new HwndSourceParameters("CKYTODO 小组件");
                    p.ParentWindow = desktop;
                    ownedPopup = RequiresDesktopPopup(desktop);
                    p.WindowStyle = ownedPopup ? unchecked((int)0x80000000) | 0x02000000 :
                        0x40000000 | 0x04000000 | 0x02000000; // POPUP or CHILD
                    p.ExtendedWindowStyle = 0x08000000 | 0x00000080; // NOACTIVATE, TOOLWINDOW
                    p.Width = p.Height = 1;
                    var start = HasPosition() ? new NativePoint((int)screenX, (int)screenY) : new NativePoint();
                    if (!HasPosition() && preferredMonitor != IntPtr.Zero)
                    {
                        var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                        if (GetMonitorInfo(preferredMonitor, ref info)) start = new NativePoint(info.Work.Left + 1, info.Work.Top + 1);
                    }
                    if (!ownedPopup) ScreenToClient(desktop, ref start);
                    p.PositionX = start.X;
                    p.PositionY = start.Y;
                    p.HwndSourceHook = WidgetProc;
                    source = new HwndSource(p);
                    source.Disposed += SourceDisposed;
                    source.DpiChanged += SourceDpiChanged;
                    // Explorer may have destroyed the owner during CreateWindowEx.
                    if (source.IsDisposed || source.CompositionTarget == null || !IsWindow(source.Handle) ||
                        GetParent(source.Handle) != desktop)
                    {
                        ReleaseWindow();
                        return;
                    }
                    source.SizeToContent = SizeToContent.Manual;
                    source.CompositionTarget.BackgroundColor = ((SolidColorBrush)Link).Color;
                    timer.Interval = TimeSpan.FromSeconds(ownedPopup ? 0.8 : 3);
                    RefreshView();
                }
                catch (Win32Exception e) { RecoverHost(e); }
                catch (ObjectDisposedException e) { RecoverHost(e); }
                catch (COMException e) { RecoverHost(e); }
                return;
            }
            if (dragging || resize != null) return;
            RefreshClock(now);
            PositionCard(false);
        }

        void SourceDpiChanged(object sender, HwndDpiChangedEventArgs args)
        {
            // WPF applies the new device transform after this event returns.
            // A move we initiated reconciles synchronously in PositionCard.
            if (!positioning && !stopped && !timer.Dispatcher.HasShutdownStarted)
                timer.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate {
                    if (sender == source) PositionCard(true);
                }));
        }

        static bool RequiresDesktopPopup(IntPtr host)
        {
            return (GetWindowLong(host, -20) & 0x00200000) != 0; // WS_EX_NOREDIRECTIONBITMAP
        }

        void RecoverHost(Exception error)
        {
            Diagnostics.Record("DesktopWidget.CreateHost", error);
            ReleaseWindow();
        }

        static IntPtr WidgetProc(IntPtr handle, int message, IntPtr wParam, IntPtr lParam, ref bool handled)
        {
            if (message == 0x0021) // WM_MOUSEACTIVATE
            {
                handled = true;
                return new IntPtr(3); // MA_NOACTIVATE; dispatch the click normally
            }
            return IntPtr.Zero;
        }

        static IntPtr FindDesktopHost()
        {
            var progman = FindWindow("Progman", null);
            if (progman != IntPtr.Zero && IsWindowVisible(progman) &&
                FindWindowEx(progman, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return progman;
            var worker = IntPtr.Zero;
            while ((worker = FindWindowEx(IntPtr.Zero, worker, "WorkerW", null)) != IntPtr.Zero)
            {
                if (IsWindowVisible(worker) &&
                    FindWindowEx(worker, IntPtr.Zero, "SHELLDLL_DefView", null) != IntPtr.Zero) return worker;
            }
            return IntPtr.Zero;
        }

        struct Entry : IComparable<Entry>
        {
            public string Id, Title, Category, Color;
            public DateTime? Due;
            public int Priority;
            public bool IsList, Timed;
            public DateTime Created;

            public bool IsOverdue(DateTime now)
            {
                return Due.HasValue && (Timed ? Due.Value < now : Due.Value.Date < now.Date);
            }

            public int CompareTo(Entry other)
            {
                int result = (Due ?? DateTime.MaxValue).CompareTo(other.Due ?? DateTime.MaxValue);
                if (result != 0) return result;
                result = other.Priority.CompareTo(Priority);
                if (result != 0) return result;
                result = Created.CompareTo(other.Created);
                return result != 0 ? result : string.Compare(Title, other.Title, StringComparison.CurrentCulture);
            }
        }

        sealed class Agenda
        {
            readonly DateTime month;
            readonly int rowLimit, dayCount;
            readonly bool importantOnly;
            public readonly string Heading;
            public readonly bool IsFiltered;
            public readonly DayOfWeek FirstWeekday;
            public int Count { get; private set; }
            public readonly List<Entry> Preview;
            public readonly HashSet<int> DueDays = new HashSet<int>();

            public Agenda(DateTime now, AppOptions options)
            {
                month = now;
                rowLimit = Math.Max(1, Math.Min(10, options.WidgetRows));
                dayCount = options.WidgetScope == "today" ? 1 : options.WidgetScope == "week" ? 7 : 0;
                importantOnly = options.WidgetImportantOnly;
                FirstWeekday = WorkspaceOptions.FirstWeekday(options);
                IsFiltered = dayCount > 0 || importantOnly || !options.WidgetListDeadlines;
                Preview = new List<Entry>(rowLimit + 1);
                string range = dayCount == 1 ? UiLang.Pick("今天截止", "Due today") : dayCount == 7 ? UiLang.Pick("未来 7 天", "Next 7 days") : "";
                Heading = range.Length == 0 ? (importantOnly ? UiLang.Pick("重要待办", "Important") : UiLang.Pick("待办日程", "My tasks")) :
                    importantOnly ? range + UiLang.Pick(" · 重要", " · Priority") : range;
            }

            public void Add(Entry entry)
            {
                if (importantOnly && entry.Priority < 1) return;
                if (dayCount > 0)
                {
                    if (!entry.Due.HasValue) return;
                    int daysAhead = (entry.Due.Value.Date - month.Date).Days;
                    if (daysAhead < 0 || daysAhead >= dayCount) return;
                }
                Count++;
                if (entry.Due.HasValue && entry.Due.Value.Year == month.Year && entry.Due.Value.Month == month.Month)
                    DueDays.Add(entry.Due.Value.Day);
                // Keep only the requested rows while still counting and marking
                // every matching deadline in the calendar.
                if (Preview.Count == rowLimit && entry.CompareTo(Preview[rowLimit - 1]) >= 0) return;
                int index = Preview.Count;
                while (index > 0 && entry.CompareTo(Preview[index - 1]) < 0) index--;
                Preview.Insert(index, entry);
                if (Preview.Count > rowLimit) Preview.RemoveAt(rowLimit);
            }

            public bool Matches(Agenda other)
            {
                return other != null && Count == other.Count && Heading == other.Heading && FirstWeekday == other.FirstWeekday &&
                    IsFiltered == other.IsFiltered && DueDays.SetEquals(other.DueDays) && Preview.SequenceEqual(other.Preview);
            }
        }

        Agenda Entries(DateTime now)
        {
            var options = app.State.Options;
            var entries = new Agenda(now, options);
            var lists = app.State.Lists.ToDictionary(l => l.Id);
            if (options.WidgetListDeadlines && !options.WidgetImportantOnly)
                foreach (var list in app.State.Lists.Where(l => l.Due.HasValue))
                    entries.Add(new Entry { IsList = true, Id = list.Id, Title = UiLang.ListName(list), Due = list.Due,
                        Category = UiLang.Pick("清单截止", "List due"), Color = list.Color, Timed = list.Timed });
            foreach (var task in app.State.Tasks.Where(t => !t.Done))
            {
                TodoList list;
                lists.TryGetValue(task.ListId ?? "", out list);
                entries.Add(new Entry { Id = task.Id, Title = task.Title, Priority = task.Priority,
                    Due = task.Due, Timed = task.Timed, Category = list == null ? UiLang.Pick("任务", "Task") : UiLang.ListName(list),
                    Color = list == null ? null : list.Color, Created = task.Created });
            }
            return entries;
        }

        public void RefreshView()
        {
            if (!requested || stopped || timer.Dispatcher.HasShutdownStarted ||
                source == null || source.IsDisposed || source.CompositionTarget == null) return;
            if (dragging || resize != null) { refreshPending = true; return; }
            RefreshAgenda(DateTime.Now);
        }

        void RefreshClock(DateTime now)
        {
            if (now.Date != renderedAt.Date) { RefreshAgenda(now); return; }
            if (now < renderedAt || now > nextDeadline)
            {
                nextDeadline = DateTime.MaxValue;
                foreach (var pair in timedLabels)
                {
                    var entry = pair.Value;
                    bool late = entry.IsOverdue(now);
                    if (late != entry.IsOverdue(renderedAt))
                    {
                        pair.Key.Text = Deadline(entry, now);
                        pair.Key.Foreground = late ? Overdue : Link;
                        pair.Key.FontWeight = late ? FontWeights.Bold : FontWeights.Normal;
                    }
                    if (!late && entry.Due.Value < nextDeadline) nextDeadline = entry.Due.Value;
                }
            }
            renderedAt = now;
        }

        void RefreshAgenda(DateTime now)
        {
            refreshPending = false;
            var entries = Entries(now);
            if (renderedAt.Date == now.Date && entries.Matches(renderedAgenda))
            {
                RefreshClock(now);
                PositionCard(false);
                return;
            }
            renderedAgenda = entries;
            selectedRow = null;
            if (selectedId != null && !entries.Preview.Any(IsSelected)) selectedId = null;
            renderedAt = now;
            nextDeadline = DateTime.MaxValue;
            timedLabels.Clear();
            var stack = new DockPanel();
            var header = BuildHeader(now, entries.DueDays, entries.FirstWeekday);
            agendaHeading = new StackPanel();
            agendaHeading.Children.Add(header);
            DockPanel.SetDock(agendaHeading, Dock.Top);
            stack.Children.Add(agendaHeading);
            var section = new DockPanel { Margin = new Thickness(10, 5, 11, 5) };
            var tally = Label(entries.Count.ToString("D2", UiLang.Culture), 12, Ink, FontWeights.Bold);
            tally.FontFamily = Brand.Digits;
            tally.TextAlignment = TextAlignment.Center;
            var counter = PaperTicket(tally, new Thickness(5, 0, 5, 0), Lilac);
            DockPanel.SetDock(counter, Dock.Right);
            section.Children.Add(counter);
            var heading = Label(entries.Heading, 16, Ink, FontWeights.Bold);
            heading.TextWrapping = TextWrapping.Wrap;
            section.Children.Add(heading);
            agendaSection = new Border { Child = section, Background = Paper, BorderBrush = Ink, BorderThickness = new Thickness(0, 0, 0, 1) };
            AutomationProperties.SetAutomationId(agendaSection, "WidgetAgendaSection");
            agendaHeading.Children.Add(agendaSection);
            var rows = new StackPanel();
            if (entries.Count == 0)
            {
                rows.Children.Add(BuildEmpty(entries.IsFiltered ? UiLang.Pick("暂无符合条件的待办", "No matching tasks") : UiLang.Pick("暂无待办", "No tasks")));
            }
            else
                foreach (var entry in entries.Preview) rows.Children.Add(BuildRow(entry, now));
            var foot = new DockPanel { Background = Paper, Height = 38 };
            var handle = ResizeHandle();
            DockPanel.SetDock(handle, Dock.Right);
            foot.Children.Add(handle);
            var hide = ActionButton(UiLang.Pick("收起", "Hide"), UiLang.Pick("隐藏小组件，可在主窗口或托盘恢复", "Hide the widget. Show it again from CKYTODO or the system tray."), delegate { app.SetWidget(false); }, Ink, true);
            DockPanel.SetDock(hide, Dock.Right);
            hide.Background = Paper;
            hide.BorderBrush = FieldLine; hide.BorderThickness = new Thickness(1);
            hide.Margin = new Thickness(0, 5, 2, 5);
            foot.Children.Add(hide);
            openCaption = entries.Count > entries.Preview.Count && !entries.IsFiltered ?
                UiLang.Pick("查看全部 ", "View all ") + entries.Count + UiLang.Pick(" 项   ↗", "   ↗") : UiLang.Pick("打开 CKYTODO   ↗", "Open CKYTODO   ↗");
            openButton = ActionButton(openCaption, UiLang.Pick("打开 CKYTODO 主窗口", "Open CKYTODO"), app.ShowMain, Ink, true);
            openButton.Background = Purple;
            openButton.BorderBrush = Ink; openButton.BorderThickness = new Thickness(1);
            openButton.FontSize = 12;
            openButton.FontWeight = FontWeights.Bold;
            openButton.Margin = new Thickness(8, 5, 2, 5);
            openButton.HorizontalAlignment = HorizontalAlignment.Left;
            foot.Children.Add(openButton);
            var footer = new Border { Child = foot, BorderBrush = Ink, BorderThickness = new Thickness(0, 2, 0, 0) };
            DockPanel.SetDock(footer, Dock.Bottom);
            stack.Children.Add(footer);
            double scrollOffset = agendaScroll == null ? 0 : agendaScroll.VerticalOffset;
            agendaScroll = new ScrollViewer { Content = rows, VerticalScrollBarVisibility = ScrollBarVisibility.Auto,
                HorizontalScrollBarVisibility = ScrollBarVisibility.Disabled, CanContentScroll = false, Focusable = false };
            stack.Children.Add(agendaScroll);
            card = new Border { Width = CardWidth, Background = Paper, BorderBrush = Ink, BorderThickness = new Thickness(2),
                CornerRadius = new CornerRadius(FrameCorner), Child = stack,
                UseLayoutRounding = true, SnapsToDevicePixels = true };
            card.Language = System.Windows.Markup.XmlLanguage.GetLanguage("zh-CN");
            TextOptions.SetTextFormattingMode(card, TextFormattingMode.Display);
            card.SetValue(System.Windows.Documents.TextElement.FontFamilyProperty, Brand.Font);
            source.RootVisual = card;
            PositionCard(true);
            if (scrollOffset > 0 && agendaScroll != null) agendaScroll.ScrollToVerticalOffset(scrollOffset);
        }

        UIElement BuildHeader(DateTime now, HashSet<int> dueDays, DayOfWeek firstWeekday)
        {
            var inner = new Grid { Background = Purple };
            inner.ColumnDefinitions.Add(new ColumnDefinition());
            inner.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });
            inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            inner.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            var add = headerAdd = ActionButton("+", UiLang.Pick("添加任务", "Add task"), delegate
            {
                app.ShowMain();
                app.EditTask(null, null, DateTime.Today);
            }, Ink, true);
            add.FontSize = 18;
            add.FontWeight = FontWeights.Bold;
            add.Background = Paper;
            add.BorderBrush = Ink; add.BorderThickness = new Thickness(1.5);
            add.Padding = new Thickness(0);
            add.Margin = new Thickness(3, 0, 0, 0);
            add.Width = 26;
            add.Height = 25;
            Grid.SetColumn(add, 1);
            inner.Children.Add(add);
            var brand = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            brand.Children.Add(Brand.Mark(16));
            var wordmarkText = Label("CKYTODO", 13, White, FontWeights.Bold);
            wordmarkText.Margin = new Thickness(5, 0, 1, 0);
            brand.Children.Add(wordmarkText);
            string todayTip = UiLang.Pick("打开今天的日历 · ", "Open today in Calendar · ") + now.ToString(UiLang.Pick("yyyy年M月d日 dddd", "dddd, MMM d, yyyy"), UiLang.Culture);
            var plate = new Border { Child = brand, Background = Ink, Padding = new Thickness(4, 2, 4, 2) };
            wordmark = new Viewbox { Child = plate, Stretch = Stretch.Uniform, StretchDirection = StretchDirection.DownOnly,
                VerticalAlignment = VerticalAlignment.Center, HorizontalAlignment = HorizontalAlignment.Left };
            inner.Children.Add(wordmark);
            var lower = dateBand = new Grid();
            lower.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            lower.ColumnDefinitions.Add(new ColumnDefinition { MaxWidth = 90 });
            todayLink = CalendarLink("WidgetOpenToday", todayTip, null);
            lower.Children.Add(todayLink);
            var identity = new StackPanel { Orientation = Orientation.Horizontal };
            todayLink.Content = new Viewbox { Child = identity, StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Left, VerticalAlignment = VerticalAlignment.Center };
            monthPlot = new Viewbox { Child = PaperTicket(PixelMonth(now, dueDays, firstWeekday), new Thickness(5), Paper),
                MaxWidth = 85, Margin = new Thickness(4, 0, 0, 0), StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Center };
            AutomationProperties.SetName(monthPlot, UiLang.Month(now) + UiLang.Pick("截止分布，选择日期查看日程", " · Choose a day to view its agenda"));
            Grid.SetColumn(monthPlot, 1); lower.Children.Add(monthPlot);
            dayNumber = Label(now.ToString("dd", UiLang.Culture), 56, Ink, FontWeights.Bold);
            dayNumber.FontFamily = Brand.Digits;
            dayNumber.IsHitTestVisible = false;
            dayNumber.HorizontalAlignment = HorizontalAlignment.Left;
            AutomationProperties.SetName(dayNumber, UiLang.Pick("今天 ", "Today ") + UiLang.Date(now));
            identity.Children.Add(dayNumber);
            dateCaption = new StackPanel { VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(10, 0, 0, 2), IsHitTestVisible = false };
            var ym = Label(now.ToString(UiLang.Pick("yyyy / MM", "MMM yyyy"), UiLang.Culture), 12, Ink, FontWeights.SemiBold);
            ym.FontFamily = Brand.Digits;
            dateCaption.Children.Add(ym);
            dateCaption.Children.Add(Label(now.ToString(UiLang.Pick("dddd", "ddd"), UiLang.Culture).ToUpper(UiLang.Culture), 18, Ink, FontWeights.Bold));
            identity.Children.Add(dateCaption);
            calendarStrip = new Border { Child = lower };
            AutomationProperties.SetAutomationId(calendarStrip, "WidgetDateBand");
            inner.Children.Add(calendarStrip);
            var header = new Border { Background = Purple, BorderBrush = Ink, BorderThickness = new Thickness(0, 0, 0, 2),
                Child = inner, Cursor = Cursors.SizeAll, ToolTip = UiLang.Pick("拖动日期区域移动小组件", "Drag the date to move the widget") };
            Point? press = null;
            header.PreviewMouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                press = null;
                if (stopped || source == null || source.IsDisposed ||
                    !GetCursorPos(out dragMouse) || !GetWindowRect(source.Handle, out dragWindow)) return;
                press = e.GetPosition(header);
            };
            header.MouseLeftButtonDown += delegate(object sender, MouseButtonEventArgs e)
            {
                if (!press.HasValue) return;
                dragging = header.CaptureMouse();
                e.Handled = true;
            };
            header.PreviewMouseMove += delegate(object sender, MouseEventArgs e)
            {
                // A date button owns a short click. Taking its capture after the
                // system drag threshold cancels that click and moves the card.
                var link = Mouse.Captured as Button;
                if (!dragging && press.HasValue && e.LeftButton == MouseButtonState.Pressed &&
                    link != null && link.Template == CalendarLinkTemplate)
                {
                    Vector delta = e.GetPosition(header) - press.Value;
                    if (Math.Abs(delta.X) >= SystemParameters.MinimumHorizontalDragDistance ||
                        Math.Abs(delta.Y) >= SystemParameters.MinimumVerticalDragDistance)
                        dragging = header.CaptureMouse();
                }
                NativePoint current;
                if (!dragging || !GetCursorPos(out current)) return;
                screenX = dragWindow.Left + current.X - dragMouse.X;
                screenY = dragWindow.Top + current.Y - dragMouse.Y;
                PositionCard(false);
            };
            header.PreviewMouseLeftButtonUp += delegate(object sender, MouseButtonEventArgs e)
            {
                press = null;
                if (!dragging) return;
                header.ReleaseMouseCapture();
                e.Handled = true;
            };
            header.LostMouseCapture += delegate
            {
                if (!dragging) return;
                dragging = false;
                if (requested && !stopped && !timer.Dispatcher.HasShutdownStarted)
                {
                    app.SaveWidgetPosition(screenX, screenY);
                    if (refreshPending) RefreshView();
                }
            };
            return header;
        }

        // Each pixel represents a real date. The small calendar shows where
        // deadlines cluster without taking space away from the agenda.
        FrameworkElement PixelMonth(DateTime now, HashSet<int> dueDays, DayOfWeek firstWeekday)
        {
            var first = new DateTime(now.Year, now.Month, 1);
            int offset = ((int)first.DayOfWeek + 7 - (int)firstWeekday) % 7;
            const int pitch = 13;
            int days = DateTime.DaysInMonth(now.Year, now.Month);
            int rows = (offset + days + 6) / 7;
            var plot = new Canvas { Width = 7 * pitch, Height = rows * pitch, Background = Brushes.Transparent,
                VerticalAlignment = VerticalAlignment.Center,
                ToolTip = UiLang.Pick("本月截止分布 · 紫色为今天，绿色为截止待办", "Purple marks today. Green marks days with tasks due.") };
            for (int day = 1; day <= days; day++)
            {
                bool today = day == now.Day;
                bool marked = dueDays.Contains(day);
                int size = today ? 11 : marked ? 9 : 3;
                var box = new Border { Width = size, Height = size,
                    Background = today ? Purple : marked ? DeadlineFill : FieldLine,
                    BorderBrush = today ? Ink : DeadlineInk, BorderThickness = new Thickness(today || marked ? 1 : 0),
                    IsHitTestVisible = false };
                if (today && marked)
                    box.Child = new Border { Height = 4, VerticalAlignment = VerticalAlignment.Bottom,
                        Background = DeadlineFill, BorderBrush = DeadlineInk, BorderThickness = new Thickness(0, 1, 0, 0) };
                int index = offset + day - 1;
                Canvas.SetLeft(box, (index % 7) * pitch + (pitch - size) / 2);
                Canvas.SetTop(box, (index / 7) * pitch + (pitch - size) / 2);
                plot.Children.Add(box);
                var date = new DateTime(now.Year, now.Month, day);
                var tip = date.ToString(UiLang.Pick("yyyy年M月d日 dddd", "dddd, MMM d, yyyy"), UiLang.Culture) +
                    (marked ? UiLang.Pick(" · 有截止待办", " · Tasks due") : "") + UiLang.Pick(" · 打开日历", " · Open calendar");
                var hit = CalendarLink("WidgetCalendarDay-" + date.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture), tip, date);
                int left = (index % 7) * pitch, top = (index / 7) * pitch;
                Canvas.SetLeft(hit, left); Canvas.SetTop(hit, top);
                hit.Width = hit.Height = pitch;
                plot.Children.Add(hit);
            }
            return plot;
        }

        static readonly ControlTemplate CalendarLinkTemplate = MakeCalendarLinkTemplate();

        static ControlTemplate MakeCalendarLinkTemplate()
        {
            var face = new FrameworkElementFactory(typeof(Border), "DateSurface");
            face.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            face.AppendChild(new FrameworkElementFactory(typeof(ContentPresenter)));
            var template = new ControlTemplate(typeof(Button)) { VisualTree = face };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, Paint("#25211A29"), "DateSurface"));
            template.Triggers.Add(hover);
            var cellHover = new MultiTrigger();
            cellHover.Conditions.Add(new Condition(UIElement.IsMouseOverProperty, true));
            cellHover.Conditions.Add(new Condition(ContentControl.ContentProperty, null));
            cellHover.Setters.Add(new Setter(Border.BorderThicknessProperty, new Thickness(1), "DateSurface"));
            cellHover.Setters.Add(new Setter(Border.BorderBrushProperty, Link, "DateSurface"));
            template.Triggers.Add(cellHover);
            return template;
        }

        Button CalendarLink(string id, string tip, DateTime? day)
        {
            var link = new Button { Template = CalendarLinkTemplate, Cursor = Cursors.Hand,
                ToolTip = tip, Focusable = false, IsTabStop = false };
            AutomationProperties.SetAutomationId(link, id);
            AutomationProperties.SetName(link, tip);
            link.Click += delegate { app.ShowCalendarDay(day ?? DateTime.Today); };
            return link;
        }

        static System.Windows.Shapes.Path Draw(string shape, Brush stroke, Brush fill, double weight)
        {
            return new System.Windows.Shapes.Path { Data = Geometry.Parse(shape),
                Stroke = stroke, StrokeThickness = weight, Fill = fill,
                StrokeLineJoin = PenLineJoin.Bevel, SnapsToDevicePixels = false };
        }

        UIElement BuildEmpty(string message)
        {
            var body = new DockPanel { Margin = new Thickness(15, 5, 15, 13) };
            var icon = new Grid { Width = 46, Height = 46, Margin = new Thickness(0, 0, 12, 0) };
            icon.Children.Add(Draw("M 7,10 H 32 L 40,18 V 42 H 7 Z", Ink, Ink, 1.5));
            icon.Children.Add(Draw("M 4,7 H 29 L 37,15 V 39 H 4 Z M 29,7 V 15 H 37",
                Ink, Lavender, 1.5));
            icon.Children.Add(Draw("M 12,24 L 17,29 L 27,19", Purple, null, 2.8));
            DockPanel.SetDock(icon, Dock.Left);
            body.Children.Add(icon);
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var description = Label(message, 15, Ink, FontWeights.Bold);
            description.TextWrapping = TextWrapping.Wrap;
            text.Children.Add(description);
            var add = ActionButton(UiLang.Pick("添加任务   ↗", "Add task   ↗"), UiLang.Pick("添加任务", "Add task"), delegate
            {
                app.ShowMain();
                app.EditTask(null, null, DateTime.Today);
            }, Link);
            add.Padding = new Thickness(0, 2, 4, 2);
            add.FontSize = 11;
            add.FontWeight = FontWeights.SemiBold;
            add.HorizontalAlignment = HorizontalAlignment.Left;
            text.Children.Add(add);
            body.Children.Add(text);
            return body;
        }

        sealed class AgendaRow : Border
        {
            internal Button Edit;
            internal FrameworkElement Bookmark;

            internal void MarkSelected(bool selected)
            {
                Background = selected ? SelectedFill : Brushes.Transparent;
                BorderBrush = selected ? Link : Brushes.Transparent;
                Bookmark.Visibility = selected ? Visibility.Visible : Visibility.Hidden;
                AutomationProperties.SetItemStatus(this, selected ? UiLang.Pick("已选", "Selected") : "");
                AutomationProperties.SetItemStatus(Edit, selected ? UiLang.Pick("已选", "Selected") : "");
            }
        }

        bool IsSelected(Entry entry) { return entry.IsList == selectedIsList && entry.Id == selectedId; }

        void OpenEntry(Entry entry, AgendaRow face)
        {
            if (selectedRow != null && selectedRow != face) selectedRow.MarkSelected(false);
            selectedId = entry.Id; selectedIsList = entry.IsList; selectedRow = face;
            face.MarkSelected(true);
            app.ShowMain();
            if (entry.IsList) app.EditList(entry.Id); else app.EditTask(entry.Id);
        }

        UIElement BuildRow(Entry entry, DateTime now)
        {
            var row = new DockPanel { Margin = new Thickness(8, 0, 3, 0) };
            var contents = new Grid();
            contents.Children.Add(row);
            var bookmark = Draw("M 0,0 H 8 V 17 L 4,14 L 0,17 Z", Link, Purple, 1);
            bookmark.HorizontalAlignment = HorizontalAlignment.Left;
            bookmark.VerticalAlignment = VerticalAlignment.Top;
            bookmark.IsHitTestVisible = false;
            contents.Children.Add(bookmark);
            var face = new AgendaRow { Child = contents, Bookmark = bookmark, BorderThickness = new Thickness(1),
                Margin = new Thickness(0, 1, 0, 1) };
            AutomationProperties.SetAutomationId(face, "WidgetAgendaRow");
            AutomationProperties.SetName(face, entry.Title);
            var mark = new Border { Width = 16, Height = 16, BorderThickness = new Thickness(1.5),
                Background = entry.IsList ? Lilac : White, BorderBrush = entry.IsList ? Link : FieldLine };
            if (entry.IsList)
                mark.Child = Draw("M 3,5 H 10 M 3,8 H 10", Ink, null, 1.3);
            var toggle = ActionButton("", entry.IsList ? UiLang.Pick("编辑清单", "Edit list") : UiLang.Pick("完成任务", "Complete task"), delegate
            {
                if (entry.IsList) OpenEntry(entry, face);
                else app.ToggleTask(entry.Id);
            }, Ink);
            toggle.Content = mark;
            AutomationProperties.SetName(toggle, (entry.IsList ? UiLang.Pick("编辑清单 ", "Edit list ") : UiLang.Pick("完成任务 ", "Complete task ")) + entry.Title);
            toggle.Width = 25;
            toggle.Padding = new Thickness(0);
            toggle.VerticalAlignment = VerticalAlignment.Stretch;
            DockPanel.SetDock(toggle, Dock.Left);
            row.Children.Add(toggle);
            var edit = ActionButton("", entry.Title, delegate { OpenEntry(entry, face); }, Ink);
            string fullDate = entry.Due.HasValue
                ? entry.Due.Value.ToString(entry.Timed ? "yyyy-MM-dd HH:mm" : UiLang.Pick("yyyy-MM-dd 全天", "yyyy-MM-dd 'All day'"), UiLang.Culture)
                : UiLang.Pick("无截止日期", "No due date");
            string detail = fullDate + " · " + entry.Category;
            double textScale = TextScale.Factor(app.State.Options.FontScalePercent);
            var tooltipText = Label(entry.Title + "\n" + detail, 13 * textScale, Ink, FontWeights.Normal);
            tooltipText.TextWrapping = TextWrapping.Wrap;
            edit.ToolTip = new ToolTip { Content = tooltipText, MaxWidth = 360, Padding = new Thickness(8, 5, 8, 5),
                FontFamily = Brand.Font, Background = Paper, BorderBrush = Ink, BorderThickness = new Thickness(1) };
            AutomationProperties.SetHelpText(edit, detail);
            face.Edit = edit;
            edit.Padding = new Thickness(3, 5, 1, 5);
            edit.HorizontalContentAlignment = HorizontalAlignment.Stretch;
            var lines = new StackPanel();
            var titleLine = new DockPanel();
            if (entry.Priority > 0)
            {
                var badge = new Border { Background = entry.Priority >= 2 ? UrgentFill : Lavender,
                    BorderBrush = entry.Priority >= 2 ? Overdue : FieldLine, BorderThickness = new Thickness(1),
                    Padding = new Thickness(4, 0, 4, 0),
                    Margin = new Thickness(5, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center,
                    Child = Label(entry.Priority >= 2 ? UiLang.Pick("紧急", "Urgent") : UiLang.Pick("重要", "Important"), 10.5,
                        entry.Priority >= 2 ? Overdue : Link, FontWeights.SemiBold) };
                ((TextBlock)badge.Child).FontFamily = Brand.Mono;
                DockPanel.SetDock(badge, Dock.Right);
                titleLine.Children.Add(badge);
            }
            var title = Label(entry.Title, 13.5, Ink, FontWeights.Bold);
            title.TextWrapping = TextWrapping.Wrap;
            title.TextTrimming = TextTrimming.CharacterEllipsis;
            title.LineStackingStrategy = LineStackingStrategy.BlockLineHeight;
            title.LineHeight = 17;
            title.MaxHeight = 2 * title.LineHeight;
            titleLine.Children.Add(title);
            lines.Children.Add(titleLine);
            var meta = new DockPanel { Margin = new Thickness(0, 3, 0, 0) };
            bool late = entry.IsOverdue(now);
            bool dueToday = entry.Due.HasValue && entry.Due.Value.Date == now.Date;
            var when = Label(Deadline(entry, now), 10.8, late ? Overdue : dueToday ? Link : Quiet,
                late ? FontWeights.Bold : FontWeights.Normal);
            when.FontFamily = Brand.Digits;
            if (entry.Timed && dueToday)
            {
                timedLabels.Add(when, entry);
                if (!late && entry.Due.Value < nextDeadline) nextDeadline = entry.Due.Value;
            }
            DockPanel.SetDock(when, Dock.Left);
            meta.Children.Add(when);
            var dot = new Border { Width = 6, Height = 6, CornerRadius = new CornerRadius(1), Background = ListBrush(entry.Color),
                Margin = new Thickness(8, 0, 4, 0), VerticalAlignment = VerticalAlignment.Center };
            DockPanel.SetDock(dot, Dock.Left);
            meta.Children.Add(dot);
            var category = Label(entry.Category, 10.8, Quiet, FontWeights.Normal);
            category.FontFamily = Brand.Mono;
            category.TextTrimming = TextTrimming.CharacterEllipsis;
            meta.Children.Add(category);
            lines.Children.Add(meta);
            edit.Content = lines;
            row.Children.Add(edit);
            bool selected = IsSelected(entry);
            face.MarkSelected(selected);
            if (selected) selectedRow = face;
            return new Border { Margin = new Thickness(5, 0, 6, 0),
                BorderBrush = Rule, BorderThickness = new Thickness(0, 0, 0, 1), Child = face };
        }

        static string Deadline(Entry entry, DateTime now)
        {
            if (!entry.Due.HasValue) return UiLang.Pick("无截止日期", "No due date");
            DateTime d = entry.Due.Value;
            int offset = (d.Date - now.Date).Days;
            string day = offset == 0 ? UiLang.Pick("今天", "Today") : offset == 1 ? UiLang.Pick("明天", "Tomorrow") :
                d.ToString(d.Year == now.Year ? "M/d" : "yyyy/M/d", UiLang.Culture);
            string stamp = day + " " + (entry.Timed ? d.ToString("HH:mm", UiLang.Culture) : UiLang.Pick("全天", "All day"));
            return entry.IsOverdue(now) ? UiLang.Pick("已逾期 ", "Overdue ") + stamp : stamp;
        }

        static Brush ListBrush(string value)
        {
            if (!string.IsNullOrEmpty(value) && value.Length == 7 && value[0] == '#')
            {
                int rgb;
                if (int.TryParse(value.Substring(1), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out rgb))
                    return new SolidColorBrush(Color.FromRgb((byte)(rgb >> 16), (byte)(rgb >> 8), (byte)rgb));
            }
            return Quiet;
        }

        static Brush Paint(string hex)
        {
            var b = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
            b.Freeze();
            return b;
        }

        static Grid PaperTicket(UIElement content, Thickness padding, Brush face)
        {
            var ticket = new Grid { VerticalAlignment = VerticalAlignment.Center };
            ticket.Children.Add(new Border { Background = Ink, Margin = new Thickness(2, 2, 0, 0) });
            ticket.Children.Add(new Border { Child = content, Padding = padding, Margin = new Thickness(0, 0, 2, 2),
                Background = face, BorderBrush = Ink, BorderThickness = new Thickness(1.5) });
            return ticket;
        }

        static TextBlock Label(string value, double size, Brush color, FontWeight weight)
        {
            return new TextBlock { Text = value, FontSize = size, Foreground = color, FontWeight = weight,
                VerticalAlignment = VerticalAlignment.Center };
        }

        static Button ActionButton(string value, string tip, Action action, Brush fg, bool raised = false)
        {
            var button = new Button { Content = value, ToolTip = tip, Foreground = fg, FontSize = 11, FontFamily = Brand.Font,
                Background = Brushes.Transparent, BorderThickness = new Thickness(0), Padding = new Thickness(7, 2, 7, 2),
                Cursor = Cursors.Hand, Focusable = false, IsTabStop = false };
            AutomationProperties.SetName(button, tip);
            var chrome = new FrameworkElementFactory(typeof(Border));
            chrome.Name = "ButtonSurface";
            chrome.SetBinding(Border.BorderBrushProperty, new System.Windows.Data.Binding("BorderBrush")
                { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            chrome.SetBinding(Border.BorderThicknessProperty, new System.Windows.Data.Binding("BorderThickness")
                { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            chrome.SetBinding(Border.BackgroundProperty, new System.Windows.Data.Binding("Background")
                { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            var presenter = new FrameworkElementFactory(typeof(ContentPresenter));
            presenter.SetBinding(FrameworkElement.MarginProperty, new System.Windows.Data.Binding("Padding")
                { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            presenter.SetBinding(FrameworkElement.HorizontalAlignmentProperty, new System.Windows.Data.Binding("HorizontalContentAlignment")
                { RelativeSource = System.Windows.Data.RelativeSource.TemplatedParent });
            presenter.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            chrome.AppendChild(presenter);
            var template = new ControlTemplate(typeof(Button));
            if (raised)
            {
                var layers = new FrameworkElementFactory(typeof(Grid));
                var shadow = new FrameworkElementFactory(typeof(Border));
                shadow.SetValue(Border.BackgroundProperty, Ink);
                shadow.SetValue(FrameworkElement.MarginProperty, new Thickness(2, 2, 0, 0));
                layers.AppendChild(shadow);
                chrome.SetValue(FrameworkElement.MarginProperty, new Thickness(0, 0, 2, 2));
                layers.AppendChild(chrome);
                template.VisualTree = layers;
            }
            else template.VisualTree = chrome;
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, SelectedFill, "ButtonSurface"));
            template.Triggers.Add(hover);
            var pressed = new Trigger { Property = ButtonBase.IsPressedProperty, Value = true };
            pressed.Setters.Add(new Setter(Border.BackgroundProperty, Purple, "ButtonSurface"));
            if (raised) pressed.Setters.Add(new Setter(FrameworkElement.MarginProperty, new Thickness(2, 2, 0, 0), "ButtonSurface"));
            template.Triggers.Add(pressed);
            button.Template = template;
            button.Click += delegate { action(); };
            return button;
        }

        Thumb ResizeHandle()
        {
            var thumb = new Thumb { Width = 28, Height = 26, Margin = new Thickness(2, 5, 5, 4),
                Cursor = Cursors.SizeNWSE, Focusable = false, IsTabStop = false, Background = Brushes.Transparent,
                ToolTip = UiLang.Pick("拖动调整小组件宽高", "Drag to resize the widget") };
            System.Windows.Automation.AutomationProperties.SetName(thumb, UiLang.Pick("调整小组件大小", "Resize widget"));
            var face = new FrameworkElementFactory(typeof(Border), "Grip");
            face.SetValue(Border.BackgroundProperty, Brushes.Transparent);
            face.SetValue(Border.CornerRadiusProperty, new CornerRadius(2));
            var lines = new FrameworkElementFactory(typeof(System.Windows.Shapes.Path));
            lines.SetValue(System.Windows.Shapes.Path.DataProperty,
                Geometry.Parse("M 2,14 L 14,2 M 7,15 L 15,7 M 12,16 L 16,12"));
            lines.SetValue(System.Windows.Shapes.Shape.StrokeProperty, Quiet);
            lines.SetValue(System.Windows.Shapes.Shape.StrokeThicknessProperty, 1.7);
            lines.SetValue(FrameworkElement.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            lines.SetValue(FrameworkElement.VerticalAlignmentProperty, VerticalAlignment.Center);
            face.AppendChild(lines);
            var template = new ControlTemplate(typeof(Thumb)) { VisualTree = face };
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, Purple, "Grip"));
            template.Triggers.Add(hover);
            thumb.Template = template;
            thumb.DragStarted += delegate {
                NativePoint pointer;
                if (GetCursorPos(out pointer)) BeginResize(pointer.X, pointer.Y);
            };
            thumb.DragDelta += delegate {
                NativePoint pointer;
                if (resize != null && GetCursorPos(out pointer)) PreviewResize(pointer.X, pointer.Y);
            };
            thumb.DragCompleted += delegate(object sender, DragCompletedEventArgs args) { EndResize(args.Canceled); };
            return thumb;
        }

        sealed class ResizeSession
        {
            public NativePoint Pointer;
            public NativeRect Bounds, Work;
            public double DpiX, DpiY;
            public int SavedWidth, SavedHeight, FontScale, Width, Height;
        }

        void BeginResize(int x, int y)
        {
            if (dragging || resize != null || !requested || stopped || source == null ||
                source.IsDisposed || source.CompositionTarget == null) return;
            var session = new ResizeSession();
            if (!GetWindowRect(source.Handle, out session.Bounds)) return;
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            var monitor = MonitorFromWindow(source.Handle, 2);
            if (!GetMonitorInfo(monitor, ref info)) return;
            uint dpiX, dpiY;
            var device = source.CompositionTarget.TransformToDevice;
            bool haveDpi = GetDpiForMonitor(monitor, 0, out dpiX, out dpiY) == 0 && dpiX > 0 && dpiY > 0;
            session.DpiX = haveDpi ? dpiX / 96.0 : device.M11;
            session.DpiY = haveDpi ? dpiY / 96.0 : device.M22;
            if (!(session.DpiX > 0 && session.DpiY > 0)) return;
            session.Work = info.Work;
            session.Pointer = new NativePoint(x, y);
            session.Width = session.SavedWidth = app.State.Options.WidgetWidthDip;
            session.Height = session.SavedHeight = app.State.Options.WidgetHeightDip;
            session.FontScale = app.State.Options.FontScalePercent;
            resize = session;
        }

        static int ResizeAxis(int saved, int pixels, long delta, double dpi, int room, int minDip, int maxDip)
        {
            int max = Math.Max(minDip, Math.Min(maxDip, (int)Math.Floor(room / dpi)));
            int target = (int)Math.Max(minDip, Math.Min(max, Math.Round((pixels + delta) / dpi)));
            // Leave the other axis (including automatic sizing) untouched.
            return delta == 0 || target == (int)Math.Round(pixels / dpi) ? saved : target;
        }

        void PreviewResize(int x, int y)
        {
            var s = resize;
            if (s == null) return;
            int width = ResizeAxis(s.SavedWidth, s.Bounds.Right - s.Bounds.Left, (long)x - s.Pointer.X,
                s.DpiX, s.Work.Right - s.Bounds.Left, AppOptions.MinWidgetWidth, AppOptions.MaxWidgetWidth);
            int height = ResizeAxis(s.SavedHeight, s.Bounds.Bottom - s.Bounds.Top, (long)y - s.Pointer.Y,
                s.DpiY, s.Work.Bottom - s.Bounds.Top, AppOptions.MinWidgetHeight, AppOptions.MaxWidgetHeight);
            if (width == s.Width && height == s.Height) return;
            s.Width = width; s.Height = height;
            PositionCard(true);
        }

        void EndResize(bool canceled)
        {
            var s = resize;
            resize = null;
            if (s == null || !requested || stopped || timer.Dispatcher.HasShutdownStarted) return;
            var options = app.State.Options;
            bool saved = false;
            if (!canceled && options.WidgetWidthDip == s.SavedWidth && options.WidgetHeightDip == s.SavedHeight &&
                options.FontScalePercent == s.FontScale && (s.Width != s.SavedWidth || s.Height != s.SavedHeight))
            {
                // UpdateOptions saves a copy before publishing. A rejected
                // commit leaves the original preferences available for rollback.
                saved = app.UpdateOptions(next => { next.WidgetWidthDip = s.Width; next.WidgetHeightDip = s.Height; });
            }
            if (!saved) { screenX = s.Bounds.Left; screenY = s.Bounds.Top; }
            if (refreshPending) RefreshView();
            else PositionCard(false);
        }

        void PositionCard(bool measure)
        {
            var current = source;
            if (positioning || current == null || current.IsDisposed || current.CompositionTarget == null) return;
            positioning = true;
            try
            {
                var device = current.CompositionTarget.TransformToDevice;
                ApplyPosition(measure);
                // SetWindowPos may synchronously deliver WM_DPICHANGED. WPF changes its
                // transform and applies the suggested (scaled) rectangle before returning.
                if (source == current && !current.IsDisposed && current.CompositionTarget != null &&
                    current.CompositionTarget.TransformToDevice != device) ApplyPosition(true);
            }
            finally { positioning = false; }
        }

        void ApplyPosition(bool measure)
        {
            var current = source;
            if (!requested || stopped || current == null || current.IsDisposed || card == null) return;
            IntPtr handle = current.Handle;
            if (ownedPopup && IsIconic(handle)) ShowWindow(handle, 4); // SHOWNOACTIVATE
            // ShowWindow dispatches window messages synchronously, including
            // shutdown or loss of the shell owner. Recheck this exact source.
            if (current != source || current.IsDisposed || current.CompositionTarget == null || card == null) return;
            var target = current.CompositionTarget;
            NativeRect prev;
            if (!GetWindowRect(handle, out prev)) return;
            int width = prev.Right - prev.Left, height = prev.Bottom - prev.Top;
            bool initial = !HasPosition();
            var proposed = initial ? new NativePoint() : new NativePoint((int)screenX, (int)screenY);
            var work = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            var monitor = initial && preferredMonitor != IntPtr.Zero ? preferredMonitor :
                MonitorFromPoint(proposed, initial ? 1u : 2u);
            if (!GetMonitorInfo(monitor, ref work))
            {
                preferredMonitor = IntPtr.Zero;
                monitor = MonitorFromPoint(proposed, 2);
                if (!GetMonitorInfo(monitor, ref work)) return;
            }
            // A raw HwndSource can keep its original WPF device transform
            // when crossing displays. Size the widget in the destination
            // monitor's DIPs and compensate only for the remaining difference.
            var device = target.TransformToDevice;
            if (!(device.M11 > 0) || !(device.M22 > 0) || double.IsInfinity(device.M11) || double.IsInfinity(device.M22)) return;
            uint dpiX, dpiY;
            bool haveDpi = GetDpiForMonitor(monitor, 0, out dpiX, out dpiY) == 0 && dpiX > 0 && dpiY > 0;
            double monitorScaleX = haveDpi ? dpiX / 96.0 : device.M11;
            double monitorScaleY = haveDpi ? dpiY / 96.0 : device.M22;
            // Always derive the zoom from the saved preference and monitor,
            // never from a transform left by an earlier refresh or DPI change.
            double zoom = TextScale.Factor(app.State.Options.FontScalePercent);
            double scaleX = monitorScaleX * zoom, scaleY = monitorScaleY * zoom;
            double layoutX = scaleX / device.M11, layoutY = scaleY / device.M22;
            int workWidth = work.Work.Right - work.Work.Left, workHeight = work.Work.Bottom - work.Work.Top;
            if (workWidth <= 0 || workHeight <= 0) return;
            int widthDip = resize == null ? app.State.Options.WidgetWidthDip : resize.Width;
            int heightDip = resize == null ? app.State.Options.WidgetHeightDip : resize.Height;
            double fittingWidth = widthDip == 0 ?
                Math.Max(1, Math.Min(CardWidth, Math.Floor(workWidth / scaleX))) :
                Math.Min(widthDip * monitorScaleX, workWidth) / scaleX;
            double fittingHeight = heightDip == 0 ? Math.Max(1, Math.Floor(workHeight / scaleY)) :
                Math.Min(heightDip * monitorScaleY, workHeight) / scaleY;
            double layoutHeight = heightDip == 0 ? double.NaN : fittingHeight;
            if (card.Width != fittingWidth || card.MaxHeight != fittingHeight || !card.Height.Equals(layoutHeight))
            {
                card.Height = layoutHeight;
                FitToWorkArea(fittingWidth, fittingHeight);
                measure = true;
            }
            if (card.LayoutTransform.Value.M11 != layoutX || card.LayoutTransform.Value.M22 != layoutY)
            {
                card.LayoutTransform = new ScaleTransform(layoutX, layoutY);
                measure = true;
            }
            measure |= lastScaleX != scaleX || lastScaleY != scaleY;
            if (measure || width <= 1 || height <= 1)
            {
                card.Measure(new Size(fittingWidth * layoutX, fittingHeight * layoutY));
                width = widthDip == 0 ? Math.Min(workWidth, (int)Math.Ceiling(fittingWidth * scaleX)) :
                    Math.Min(workWidth, (int)Math.Round(widthDip * monitorScaleX));
                height = heightDip == 0 ? Math.Min(workHeight, (int)Math.Ceiling(card.DesiredSize.Height * device.M22)) :
                    Math.Min(workHeight, (int)Math.Round(heightDip * monitorScaleY));
                lastScaleX = scaleX;
                lastScaleY = scaleY;
            }
            int gap = (int)Math.Round(24 * monitorScaleX);
            int x = initial ? work.Work.Right - width - gap : proposed.X;
            int y = initial ? work.Work.Top + gap : proposed.Y;
            x = Math.Max(work.Work.Left, Math.Min(work.Work.Right - width, x));
            y = Math.Max(work.Work.Top, Math.Min(work.Work.Bottom - height, y));
            screenX = x;
            screenY = y;
            var client = new NativePoint(x, y);
            IntPtr preceding = IntPtr.Zero;
            bool reposition;
            if (ownedPopup)
            {
                // Windows keeps an owned popup above its owner. HWND_BOTTOM
                // therefore puts us directly above Progman, even when the
                // adjacent HWND belongs to an elevated or protected process.
                // Using that foreign HWND as hWndInsertAfter can return access
                // denied and leave a newly created widget permanently hidden.
                preceding = new IntPtr(1); // HWND_BOTTOM
                reposition = GetWindow(handle, 2) != desktop; // GW_HWNDNEXT
            }
            else
            {
                if (!ScreenToClient(desktop, ref client)) return;
                reposition = GetWindow(handle, 3) != IntPtr.Zero;
            }
            bool move = prev.Left != x || prev.Top != y;
            bool size = width != prev.Right - prev.Left || height != prev.Bottom - prev.Top;
            bool show = !IsWindowVisible(handle);
            if (move || size || reposition || show)
            {
                uint flags = 0x0010 | 0x0200; // NOACTIVATE, NOOWNERZORDER
                if (!move) flags |= 0x0002; // NOMOVE
                if (!size) flags |= 0x0001; // NOSIZE
                if (!reposition) flags |= 0x0004; // NOZORDER
                if (show) flags |= 0x0040; // SHOWWINDOW
                if (!SetWindowPos(handle, preceding, client.X, client.Y, width, height, flags)) return;
            }
            int radius = (int)Math.Round(2 * FrameCorner * scaleX);
            if ((width != regionWidth || height != regionHeight || radius != regionRadius) &&
                current == source && !current.IsDisposed && IsWindow(handle))
            {
                IntPtr region = CreateRoundRectRgn(0, 0, width + 1, height + 1, radius, radius);
                if (region == IntPtr.Zero) return;
                if (SetWindowRgn(handle, region, true) == 0) DeleteObject(region);
                else { regionWidth = width; regionHeight = height; regionRadius = radius; }
            }
        }

        void FitToWorkArea(double width, double height)
        {
            card.Width = width;
            card.MaxHeight = height;
            bool narrow = width < 260;
            openButton.Content = narrow ? UiLang.Pick("打开", "Open") : openCaption;
            bool shortHeader = height < 135;
            wordmark.Visibility = agendaSection.Visibility = shortHeader ? Visibility.Collapsed : Visibility.Visible;
            // A very short card shares one header row with the add button, leaving the first task visible.
            Grid.SetRow(calendarStrip, shortHeader ? 0 : 1);
            Grid.SetColumnSpan(calendarStrip, shortHeader ? 1 : 2);
            AutomationProperties.SetAutomationId(todayLink, shortHeader ? "WidgetOpenTodayCompact" : "WidgetOpenToday");
            bool compact = width < 225;
            wordmark.Margin = compact ? new Thickness(6, 3, 0, 2) : new Thickness(11, 7, 0, 1);
            headerAdd.Margin = shortHeader ? new Thickness(2, 2, 4, 2) : compact ? new Thickness(0, 3, 6, 2) : new Thickness(0, 7, 11, 1);
            headerAdd.Width = shortHeader ? 21 : 26;
            headerAdd.Height = shortHeader ? 21 : 25;
            dateBand.Margin = shortHeader ? new Thickness(4, 1, 0, 2) :
                compact ? new Thickness(5, 0, 5, 5) : new Thickness(11, 1, 11, 7);
            dayNumber.FontSize = shortHeader ? 25 : compact ? 36 : 56;
            dateCaption.Margin = new Thickness(compact ? 3 : 10, 0, 0, 2);
            monthPlot.MaxHeight = shortHeader ? 32 : double.PositiveInfinity;
            agendaHeading.Measure(new Size(Math.Max(1, width - 5), double.PositiveInfinity));
            // Preserve the pinned header when there is room for a full task row
            // below it. On shorter displays scroll the heading with the tasks;
            // the open/hide controls still stay pinned at the bottom.
            bool shortDisplay = height < agendaHeading.DesiredSize.Height + 38 + 50 + 5;
            var parent = (Panel)agendaHeading.Parent;
            var destination = shortDisplay ? (Panel)agendaScroll.Content : (Panel)agendaScroll.Parent;
            if (parent != destination)
            {
                parent.Children.Remove(agendaHeading);
                destination.Children.Insert(0, agendaHeading);
            }
        }

        [StructLayout(LayoutKind.Sequential)] struct NativePoint
        {
            public int X, Y;
            public NativePoint(int x, int y) { X = x; Y = y; }
        }
        [StructLayout(LayoutKind.Sequential)] struct NativeRect { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public NativeRect Monitor, Work; public int Flags; }
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindow(string cls, string title);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern IntPtr FindWindowEx(IntPtr parent, IntPtr after, string cls, string title);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr hwnd);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr hwnd, int index);
        [DllImport("user32.dll")] static extern bool IsIconic(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool ShowWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr hwnd);
        [DllImport("user32.dll")] static extern IntPtr GetWindow(IntPtr hwnd, int command);
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr hwnd, out NativeRect rect);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr hwnd, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out NativePoint p);
        [DllImport("user32.dll")] static extern bool ScreenToClient(IntPtr hwnd, ref NativePoint p);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(NativePoint point, uint mode);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr handle, uint mode);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint dpiX, out uint dpiY);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("gdi32.dll")] static extern IntPtr CreateRoundRectRgn(int l, int t, int r, int b, int ellipseW, int ellipseH);
        [DllImport("user32.dll")] static extern int SetWindowRgn(IntPtr hwnd, IntPtr region, bool redraw);
        [DllImport("gdi32.dll")] static extern bool DeleteObject(IntPtr obj);
    }
}
