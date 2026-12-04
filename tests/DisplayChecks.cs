using System;
using System.Collections.Generic;
using System.IO;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Runtime.Versioning;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Dayfold.Tests
{
    internal static class DisplayChecks
    {
        [StructLayout(LayoutKind.Sequential)] struct Bounds { public int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { public int Size; public Bounds Monitor, Work; public uint Flags; }
        delegate bool VisitMonitor(IntPtr monitor, IntPtr dc, ref Bounds bounds, IntPtr state);
        [DllImport("user32.dll")] static extern bool EnumDisplayMonitors(IntPtr dc, IntPtr clip, VisitMonitor visit, IntPtr state);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll")] static extern bool SetWindowPos(IntPtr window, IntPtr other, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr window);

        [STAThread]
        static int Main()
        {
            var ui = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            string folder = Path.Combine(Path.GetTempPath(), "CKYTODO-Display-" + Guid.NewGuid().ToString("N"));
            MainWindow window = null;
            try {
                var target = typeof(Planner).Assembly.GetCustomAttribute<TargetFrameworkAttribute>();
                if (target == null || target.FrameworkName != ".NETFramework,Version=v4.8")
                    throw new Exception("The distributed entry assembly must opt into modern WPF DPI handling.");
                using (var planner = new Planner(new Store(folder))) {
                    window = new MainWindow(planner) { ShowActivated = false, ShowInTaskbar = false };
                    window.Show();
                    var handle = new WindowInteropHelper(window).Handle;
                    var workAreas = new List<Bounds>();
                    EnumDisplayMonitors(IntPtr.Zero, IntPtr.Zero, delegate(IntPtr m, IntPtr dc, ref Bounds b, IntPtr s) {
                        var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
                        if (GetMonitorInfo(m, ref info)) workAreas.Add(info.Work);
                        return true;
                    }, IntPtr.Zero);
                    if (workAreas.Count == 0) throw new Exception("An interactive Windows monitor is required.");
                    if (workAreas.Count > 1) workAreas.Add(workAreas[0]);
                    var densities = new List<uint>();
                    foreach (var work in workAreas) {
                        // Place one existing HWND wholly on the destination monitor, including on return.
                        int width = Math.Max(1, (work.Right - work.Left) * 3 / 4);
                        int height = Math.Max(1, (work.Bottom - work.Top) * 3 / 4);
                        if (!SetWindowPos(handle, IntPtr.Zero, work.Left, work.Top, width, height, 0x14))
                            throw new Exception("Could not move the test window.");
                        WaitForLayout();
                        uint dpi = GetDpiForWindow(handle);
                        var matrix = PresentationSource.FromVisual(window).CompositionTarget.TransformToDevice;
                        if (dpi == 0 || Math.Abs(matrix.M11 * 96 - dpi) > .1 || Math.Abs(matrix.M22 * 96 - dpi) > .1)
                            throw new Exception("WPF is drawing at a different density from the native window.");
                        densities.Add(dpi);
                        var content = (FrameworkElement)window.Content;
                        var add = FindCreateButton(content);
                        if (add == null || !add.IsVisible || add.ActualWidth <= 0) throw new Exception("Missing new task button.");
                        var box = add.TransformToAncestor(content).TransformBounds(new Rect(add.RenderSize));
                        if (box.Left < -1 || box.Top < -1 || box.Right > content.ActualWidth + 1 || box.Bottom > content.ActualHeight + 1)
                            throw new Exception("New task button clipped after changing monitors.");
                    }
                    Console.WriteLine("PASS  Native window and WPF match at {0} DPI; main actions remain visible.", string.Join(", ", densities));
                }
                return 0;
            } catch (Exception e) { Console.Error.WriteLine(e.Message); return 1; }
            finally {
                if (window != null) window.Close();
                ui.Shutdown();
                if (Directory.Exists(folder)) {
                    foreach (var file in Directory.GetFiles(folder)) File.Delete(file);
                    Directory.Delete(folder);
                }
            }
        }

        static Button FindCreateButton(DependencyObject parent)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(parent); i++) {
                var child = VisualTreeHelper.GetChild(parent, i);
                var button = child as Button;
                if (button != null && AutomationProperties.GetName(button) == "新建任务") return button;
                var nested = FindCreateButton(child);
                if (nested != null) return nested;
            }
            return null;
        }

        static void WaitForLayout()
        {
            var frame = new DispatcherFrame();
            var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(200) };
            timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
            timer.Start(); Dispatcher.PushFrame(frame);
        }
    }
}
