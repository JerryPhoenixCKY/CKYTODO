using System;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;
using System.Windows.Threading;

namespace Dayfold
{
    internal static class WindowWorkArea
    {
        // A monitor work rectangle is in device pixels. Window sizes are in WPF DIPs.
        internal static Size For(Window window)
        {
            IntPtr hwnd = IntPtr.Zero;
            for (var target = window; target != null && hwnd == IntPtr.Zero; target = target.Owner)
                hwnd = new WindowInteropHelper(target).Handle;
            NativePoint cursor;
            IntPtr monitor = hwnd != IntPtr.Zero ? MonitorFromWindow(hwnd, 2) :
                (GetCursorPos(out cursor) ? MonitorFromPoint(cursor, 2) : MonitorFromWindow(IntPtr.Zero, 1));
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (monitor != IntPtr.Zero && GetMonitorInfo(monitor, ref info))
            {
                uint x = 0, y = 0;
                if (hwnd != IntPtr.Zero)
                    try { x = y = GetDpiForWindow(hwnd); } catch (EntryPointNotFoundException) { }
                if (x == 0)
                    try { if (GetDpiForMonitor(monitor, 0, out x, out y) != 0) x = y = 0; }
                    catch (DllNotFoundException) { } catch (EntryPointNotFoundException) { }
                if (x > 0 && y > 0)
                    return new Size((info.Work.Right - info.Work.Left) * 96.0 / x, (info.Work.Bottom - info.Work.Top) * 96.0 / y);
            }
            return SystemParameters.WorkArea.Size;
        }

        internal static void Track(Window window, Action<Size> changed)
        {
            Size previous = Size.Empty;
            bool pending = false, closed = false;
            Action schedule = delegate {
                if (pending || closed) return;
                pending = true;
                window.Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate {
                    pending = false;
                    if (closed) return;
                    Size current = For(window);
                    if (current == previous) return;
                    previous = current;
                    changed(current);
                }));
            };
            window.SourceInitialized += delegate {
                var source = HwndSource.FromHwnd(new WindowInteropHelper(window).Handle);
                source.AddHook(delegate(IntPtr hwnd, int message, IntPtr wParam, IntPtr lParam, ref bool handled) {
                    // Position, DPI, display configuration, or working-area settings have changed.
                    if (message == 0x47 || message == 0x2E0 || message == 0x7E || message == 0x1A) schedule();
                    return IntPtr.Zero;
                });
                schedule();
            };
            window.Closed += delegate { closed = true; };
        }

        [StructLayout(LayoutKind.Sequential)] struct NativePoint { internal int X, Y; }
        [StructLayout(LayoutKind.Sequential)] struct NativeRect { internal int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] struct MonitorInfo { internal int Size; internal NativeRect Bounds, Work; internal uint Flags; }
        [DllImport("user32.dll")] static extern IntPtr MonitorFromWindow(IntPtr hwnd, uint flags);
        [DllImport("user32.dll")] static extern IntPtr MonitorFromPoint(NativePoint point, uint flags);
        [DllImport("user32.dll")] static extern bool GetCursorPos(out NativePoint point);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll")] static extern uint GetDpiForWindow(IntPtr hwnd);
        [DllImport("shcore.dll")] static extern int GetDpiForMonitor(IntPtr monitor, int type, out uint x, out uint y);
    }
}
