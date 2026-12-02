using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;

namespace Dayfold.Tests
{
    // Run as a separate STA process. Only this test process's widget HWND is
    // destroyed. Do not restart Explorer or activate any existing application.
    internal static class WidgetChecks
    {
        static readonly Assembly AppAssembly = typeof(Planner).Assembly;
        static readonly Type WidgetType = AppAssembly.GetType("Dayfold.DesktopWidget", true);
        static object widget;

        [STAThread]
        static int Main(string[] args)
        {
            var application = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            var isolated = new Store(Path.Combine(Path.GetTempPath(), "CKYTODO-WidgetChecks-" + Guid.NewGuid().ToString("N")));
            try
            {
                using (var planner = new Planner(isolated))
                {
                    widget = Activator.CreateInstance(WidgetType, new object[] { planner });
                    for (int i = 0; i < 20; i++)
                    {
                        Run("SetVisible", true);
                        HwndSource source = FindWidget();
                        Check(source != null && IsWindowVisible(source.Handle), "visible desktop surface");
                        Check(GetForegroundWindow() != source.Handle && (GetWindowLong(source.Handle, -20) & 0x08000008) == 0x08000000,
                            "nonactivating non-topmost widget");
                        string owner = ClassOf(GetParent(source.Handle));
                        Check(owner == "Progman" || owner == "WorkerW", "Explorer owns the widget");
                        IntPtr handle = source.Handle;
                        Run("SetVisible", false);
                        Check(!IsWindow(handle), "hide releases the native handle");
                    }
                    Run("SetVisible", true);
                    var empty = FindWidget();
                    Check(TextIn(empty).Contains("暂无待办"), "empty agenda");
                    // Destroy only an independently verified HWND of this process.
                    uint pid;
                    GetWindowThreadProcessId(empty.Handle, out pid);
                    Check(pid == Process.GetCurrentProcess().Id && DestroyWindow(empty.Handle), "simulate source loss");
                    Run("RefreshView");
                    Run("SetVisible", true);
                    Check(FindWidget() != null, "recreates the widget after native destruction");
                    VerifyDragRefresh(planner);
                    VerifyWidgetOptions(planner);

                    var firstDay = DateTime.Today.AddDays(-1);
                    planner.State.Lists[0].Due = firstDay.AddHours(7);
                    for (int i = 19999; i >= 0; i--)
                        planner.State.Tasks.Add(new TodoItem {
                            Id = "widget-" + i, ListId = "inbox", Title = "测试 " + i,
                            Due = firstDay.AddDays(2 + i % 25), Priority = i % 3,
                            Created = firstDay.AddSeconds(i), Done = i % 10 == 0
                        });
                    for (int i = 0; i < 5; i++) Run("RefreshView");
                    HwndSource full = FindWidget();
                    var labels = TextIn(full);
                    Check(labels.Contains("18001") && labels.Contains(planner.State.Lists[0].Title), "count and list deadline");
                    var displayed = labels.Where(t => t.StartsWith("测试 ", StringComparison.Ordinal)).ToArray();
                    var expected = planner.State.Tasks.Where(t => !t.Done).OrderBy(t => t.Due)
                        .ThenByDescending(t => t.Priority).ThenBy(t => t.Created).ThenBy(t => t.Title).Take(3).Select(t => t.Title);
                    Check(displayed.SequenceEqual(expected), "first four entries match the full ordering");
                    VerifyRendering(full, args.Length == 0 ? null : args[0]);

                    planner.State.WidgetX = double.PositiveInfinity;
                    planner.State.WidgetY = double.NaN;
                    Run("RestorePosition");
                    RectPx bounds;
                    Check(GetWindowRect(full.Handle, out bounds) && bounds.Right > bounds.Left && bounds.Bottom > bounds.Top, "recover invalid position");
                    Run("ShutdownWidget");
                    Run("ShutdownWidget");
                    Run("SetVisible", true);
                    Run("RefreshView");
                    Run("RevealOnCurrentDisplay");
                    Check(FindWidget() == null, "shutdown cannot resurrect a window");
                    var closed = new Window();
                    closed.Close();
                    AppAssembly.GetType("Dayfold.WindowActivation", true).GetMethod("Restore", BindingFlags.Static | BindingFlags.NonPublic)
                        .Invoke(null, new object[] { closed, true });
                    Check(!closed.IsVisible, "late activation of a closed window");
                }
                Console.WriteLine("PASS  Explorer host recovery, drag refresh, agenda settings, small-screen scroll, 20,000 tasks, actual rendered typeface and logo, and shutdown.");
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
            finally
            {
                if (widget != null) Run("ShutdownWidget");
                application.Shutdown();
                if (Directory.Exists(isolated.DirectoryPath))
                {
                    foreach (var file in Directory.GetFiles(isolated.DirectoryPath)) File.Delete(file);
                    Directory.Delete(isolated.DirectoryPath);
                }
            }
        }

        static void VerifyWidgetOptions(Planner planner)
        {
            var state = planner.State;
            var originalOptions = state.Options;
            var originalTasks = state.Tasks;
            var originalLists = state.Lists;
            var today = DateTime.Today;
            try
            {
                var options = state.Options = new AppOptions();
                Check(options.WidgetRows == 4 && options.WidgetScope == "all" && !options.WidgetImportantOnly &&
                    options.WidgetListDeadlines, "backward-compatible widget defaults");
                options.WidgetRows = 10;
                state.Lists = new List<TodoList> {
                    new TodoList { Id = "inbox", Title = "收集箱", Color = "#A882FF" },
                    new TodoList { Id = "l0", Title = "W#list0", Due = today, Color = "#A882FF" },
                    new TodoList { Id = "l6", Title = "W#list6", Due = today.AddDays(6).AddHours(15), Color = "#A882FF" }
                };
                state.Tasks = new List<TodoItem>();
                Action<string, DateTime?, int> add = (name, due, priority) => state.Tasks.Add(
                    new TodoItem { Id = name, ListId = "inbox", Title = "W#" + name, Due = due, Priority = priority });
                add("old", today.AddDays(-1), 1); add("midnight", today, 2); add("tonight", today.AddHours(23), 0);
                add("tomorrow", today.AddDays(1), 0); add("six", today.AddDays(6).AddHours(23), 1);
                add("seven", today.AddDays(7), 2); add("undated", null, 1); add("done", today, 2);
                state.Tasks.Last().Done = true;

                ExpectItems(9, "old", "midnight", "tonight", "tomorrow", "six", "seven", "undated", "list0", "list6");
                options.WidgetScope = "today";
                ExpectItems(3, "midnight", "tonight", "list0");
                options.WidgetScope = "week";
                ExpectItems(6, "midnight", "tonight", "tomorrow", "six", "list0", "list6");
                options.WidgetImportantOnly = true;
                ExpectItems(2, "midnight", "six");
                options.WidgetScope = "all";
                options.WidgetRows = 1;
                ExpectItems(5, "old");
                options.WidgetRows = 10;
                options.WidgetListDeadlines = false;
                options.WidgetImportantOnly = false;
                ExpectItems(7, "old", "midnight", "tonight", "tomorrow", "six", "seven", "undated");
                for (int i = 0; i < 6; i++) add("extra" + i, today.AddDays(2 + i), 0);
                Run("RefreshView");
                Check(TextIn(FindWidget()).Count(t => t.StartsWith("W#", StringComparison.Ordinal)) == 10,
                    "ten-row cap");

                // Constrain the actual widget visual while leaving the user's
                // displays and desktop settings untouched.
                var root = (FrameworkElement)FindWidget().RootVisual;
                root.Width = 286;
                root.MaxHeight = 260;
                root.Measure(new Size(286, 260));
                root.Arrange(new Rect(0, 0, 286, 260));
                root.UpdateLayout();
                var scroll = Visuals(root).OfType<ScrollViewer>().Single();
                Check(scroll.ScrollableHeight > 0 && scroll.ViewportHeight > 0, "small display scrolls the agenda");
                var footer = Visuals(root).OfType<Button>().First(b => Object.Equals(b.Content, "收起"));
                Check(footer.TranslatePoint(new Point(0, 0), root).Y + footer.ActualHeight <= root.ActualHeight, "footer stays inside the work area");
                scroll.ScrollToEnd();
                root.UpdateLayout();
                Check(scroll.VerticalOffset > 0 && footer.IsVisible, "last rows remain reachable");
            }
            finally
            {
                state.Options = originalOptions;
                state.Tasks = originalTasks;
                state.Lists = originalLists;
                Run("RefreshView");
            }
        }

        static void ExpectItems(int count, params string[] names)
        {
            Run("RefreshView");
            var labels = TextIn(FindWidget());
            var found = labels.Where(t => t.StartsWith("W#", StringComparison.Ordinal)).Select(t => t.Substring(2));
            Check(labels.Contains(count.ToString("D2")) && found.OrderBy(s => s).SequenceEqual(names.OrderBy(s => s)), "filtered preview and total");
        }

        static void VerifyDragRefresh(Planner planner)
        {
            var original = FindWidget().RootVisual;
            var header = Visuals(original).OfType<Border>().First(b => b.Cursor == Cursors.SizeAll);
            // Simulate capture loss in-process without taking control of the user's mouse.
            var dragging = WidgetType.GetField("dragging", BindingFlags.NonPublic | BindingFlags.Instance);
            Visual published = null;
            Action publish = delegate { Run("RefreshView"); published = FindWidget().RootVisual; };
            planner.Changed += publish;
            try
            {
                dragging.SetValue(widget, true);
                planner.State.Tasks.Add(new TodoItem { Id = "drag", ListId = "inbox", Title = "拖动中更新" });
                Run("RefreshView");
                Check(ReferenceEquals(original, FindWidget().RootVisual), "preserve the captured header during drag");
                header.RaiseEvent(new MouseEventArgs(Mouse.PrimaryDevice, Environment.TickCount) { RoutedEvent = Mouse.LostMouseCaptureEvent });
                Check(published != null && ReferenceEquals(published, FindWidget().RootVisual) &&
                    TextIn(FindWidget()).Contains("拖动中更新"), "one refresh publishes the latest state after drag");
            }
            finally
            {
                planner.Changed -= publish;
                dragging.SetValue(widget, false);
                planner.State.Tasks.Clear();
            }
        }

        static void VerifyRendering(HwndSource source, string previewPath)
        {
            var root = (FrameworkElement)source.RootVisual;
            root.UpdateLayout();
            Matrix device = source.CompositionTarget.TransformToDevice;
            var image = new RenderTargetBitmap((int)Math.Ceiling(root.ActualWidth * device.M11),
                (int)Math.Ceiling(root.ActualHeight * device.M22), 96 * device.M11, 96 * device.M22, PixelFormats.Pbgra32);
            image.Render(root);
            var pixels = new byte[image.PixelWidth * image.PixelHeight * 4];
            image.CopyPixels(pixels, image.PixelWidth * 4, 0);
            int purple = 0;
            for (int p = 0; p < pixels.Length; p += 4)
                if (pixels[p] == 255 && pixels[p + 1] == 130 && pixels[p + 2] == 168 && pixels[p + 3] == 255) purple++;
            Check(purple > 40, "rasterized primary purple");
            var title = Visuals(root).OfType<TextBlock>().First(t => t.Text == "CKYTODO");
            var drawing = VisualTreeHelper.GetDrawing(title);
            var runs = Glyphs(drawing).ToList();
            Check(runs.Count != 0 && runs.All(g => g.GlyphIndices.Count > 0 && g.GlyphIndices.All(index => index != 0)),
                "all CKYTODO letters are rendered with readable glyphs");
            string localFont = Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
                "CKYTODO", "Fonts", "LemiPixel.ttf");
            bool lemiAvailable = File.Exists(localFont) ||
                Fonts.SystemFontFamilies.Any(f => f.FamilyNames.Values.Any(IsLemi));
            bool lemiRendered = runs.All(g => IsLemi(g.GlyphTypeface.FontUri.ToString()) ||
                g.GlyphTypeface.FamilyNames.Values.Any(IsLemi));
            Check(lemiAvailable == lemiRendered, lemiAvailable ? "uses the local pixel typeface" : "uses a readable system fallback");
            Console.WriteLine("Rendered widget face: " + string.Join(", ", runs.Select(g => g.GlyphTypeface.FamilyNames.Values.First()).Distinct()));
            Check(Visuals(root).OfType<Image>().Any(i => i.Source is BitmapSource && ((BitmapSource)i.Source).PixelWidth > 0), "decoded logo resource");
            if (previewPath != null)
            {
                var encoder = new PngBitmapEncoder();
                encoder.Frames.Add(BitmapFrame.Create(image));
                using (var file = File.Create(previewPath)) encoder.Save(file);
            }
        }

        static bool IsLemi(string name)
        {
            return name.IndexOf("Lemi", StringComparison.OrdinalIgnoreCase) >= 0 ||
                name.IndexOf("乐米", StringComparison.Ordinal) >= 0;
        }

        static IEnumerable<GlyphRun> Glyphs(Drawing drawing)
        {
            var run = drawing as GlyphRunDrawing;
            if (run != null) yield return run.GlyphRun;
            var group = drawing as DrawingGroup;
            if (group != null)
                foreach (Drawing child in group.Children)
                    foreach (var nested in Glyphs(child)) yield return nested;
        }

        static List<string> TextIn(HwndSource source)
        {
            var root = (FrameworkElement)source.RootVisual;
            root.UpdateLayout();
            return Visuals(root).OfType<TextBlock>().Select(t => t.Text).ToList();
        }

        static IEnumerable<DependencyObject> Visuals(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++)
            {
                var child = VisualTreeHelper.GetChild(parent, i);
                yield return child;
                foreach (var item in Visuals(child)) yield return item;
            }
        }

        static HwndSource FindWidget()
        {
            return PresentationSource.CurrentSources.OfType<HwndSource>().SingleOrDefault(s => {
                if (s.IsDisposed || s.Handle == IntPtr.Zero) return false;
                var text = new StringBuilder(128);
                GetWindowText(s.Handle, text, text.Capacity);
                return text.ToString() == "CKYTODO 小组件";
            });
        }

        static void Run(string name, params object[] args) { WidgetType.GetMethod(name).Invoke(widget, args); }
        static void Check(bool pass, string name) { if (!pass) throw new InvalidOperationException(name); }
        static string ClassOf(IntPtr handle)
        {
            var name = new StringBuilder(128);
            GetClassName(handle, name, name.Capacity);
            return name.ToString();
        }
        [StructLayout(LayoutKind.Sequential)] struct RectPx { public int Left, Top, Right, Bottom; }
        [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr handle, out RectPx rect);
        [DllImport("user32.dll")] static extern IntPtr GetParent(IntPtr handle);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr handle);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr handle);
        [DllImport("user32.dll")] static extern bool DestroyWindow(IntPtr handle);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr handle, out uint process);
        [DllImport("user32.dll", EntryPoint = "GetWindowLongW")] static extern int GetWindowLong(IntPtr handle, int option);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetWindowText(IntPtr handle, StringBuilder text, int capacity);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern int GetClassName(IntPtr handle, StringBuilder text, int capacity);
    }
}
