using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.Diagnostics;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Interop;

namespace Dayfold
{
    internal static class WindowActivation
    {
        internal static void GrantToRunningInstance()
        {
            using (var current = Process.GetCurrentProcess())
            {
                string executable = current.MainModule.FileName;
                DateTime earliest = DateTime.MaxValue;
                int owner = 0;
                foreach (var process in Process.GetProcessesByName(current.ProcessName))
                {
                    using (process)
                    {
                        try
                        {
                            if (process.Id == current.Id || process.SessionId != current.SessionId) continue;
                            if (!String.Equals(process.MainModule.FileName, executable, StringComparison.OrdinalIgnoreCase)) continue;
                            var started = process.StartTime;
                            if (started < earliest) { earliest = started; owner = process.Id; }
                        }
                        catch (InvalidOperationException) { /* A simultaneous launch may have already exited. */ }
                        catch (Win32Exception) { /* Processes that cannot be identified are ineligible. */ }
                    }
                }
                if (owner != 0) AllowSetForegroundWindow(owner);
            }
        }

        internal static bool CanNavigate(Window window)
        {
            var handle = new WindowInteropHelper(window).Handle;
            return handle != IntPtr.Zero && IsWindowEnabled(handle) && !window.OwnedWindows.Cast<Window>().Any(w => w.IsVisible);
        }

        internal static void Restore(Window window, bool followPointer = false)
        {
            window.Dispatcher.VerifyAccess();
            if (window.Dispatcher.HasShutdownStarted || window.Dispatcher.HasShutdownFinished) return;
            var application = Application.Current;
            if (application != null && application.Dispatcher == window.Dispatcher &&
                !application.Windows.Cast<Window>().Contains(window)) return;
            Window target = window;
            for (;;)
            {
                var owned = target.OwnedWindows.Cast<Window>().LastOrDefault(w => w.IsVisible);
                if (owned == null) break;
                target = owned;
            }
            IntPtr main = new WindowInteropHelper(window).Handle;
            IntPtr dialog = target == window ? IntPtr.Zero : new WindowInteropHelper(target).Handle;
            MoveToCurrentDesktop(main, dialog);
            if (!window.IsVisible)
            {
                try { window.Show(); }
                catch (InvalidOperationException e)
                {
                    // WPF also rejects Show() after Close(); a shortcut can
                    // already be queued when the owning window exits.
                    if (new WindowInteropHelper(window).Handle != IntPtr.Zero && !window.Dispatcher.HasShutdownStarted) throw;
                    Diagnostics.Record("WindowActivation.ClosedWindow", e);
                    return;
                }
            }
            main = new WindowInteropHelper(window).Handle;
            if (!IsWindow(main) || window.Dispatcher.HasShutdownStarted) return;
            RestoreBounds(main, followPointer);
            if (dialog != IntPtr.Zero && (!target.IsVisible || !IsWindow(dialog)))
            {
                target = window;
                dialog = IntPtr.Zero;
            }
            if (dialog != IntPtr.Zero) RestoreBounds(dialog, followPointer);

            // A native owner-modal dialog (such as OpenFileDialog) takes precedence too.
            IntPtr active = dialog == IntPtr.Zero ? main : dialog;
            if (!IsWindowEnabled(active))
            {
                IntPtr popup = GetLastActivePopup(active);
                uint processId;
                GetWindowThreadProcessId(popup, out processId);
                if (popup != active && IsWindowVisible(popup) && processId == GetCurrentProcessId())
                {
                    MoveToCurrentDesktop(popup, IntPtr.Zero);
                    RestoreBounds(popup, followPointer);
                    SetForegroundWindow(popup);
                }
                return;
            }
            if (IsWindow(active) && target.IsVisible && !window.Dispatcher.HasShutdownStarted && !target.Activate())
                SetForegroundWindow(active);
        }

        private static void RestoreBounds(IntPtr window, bool followPointer)
        {
            if (window == IntPtr.Zero) return;
            // SW_RESTORE also restores the previous maximized state when appropriate.
            if (IsIconic(window)) ShowWindow(window, 9);
            IntPtr previous = IntPtr.Zero;
            try
            {
                // Keep HWND rects, monitor work areas, and SetWindowPos in physical pixels.
                previous = SetThreadDpiAwarenessContext(new IntPtr(-4)); // PER_MONITOR_AWARE_V2
                if (previous == IntPtr.Zero) previous = SetThreadDpiAwarenessContext(new IntPtr(-3));
            }
            catch (EntryPointNotFoundException) { /* On older builds the manifest selects the DPI context. */ }
            try { FitWindow(window, followPointer); }
            finally { if (previous != IntPtr.Zero) SetThreadDpiAwarenessContext(previous); }
        }

        private static void FitWindow(IntPtr window, bool followPointer)
        {
            RectI rect;
            if (!GetWindowRect(window, out rect)) return;
            var source = MonitorFromRect(ref rect, 2); // MONITOR_DEFAULTTONEAREST
            var monitor = followPointer ? ActivationMonitor() : source;
            var info = new MonitorInfo { Size = Marshal.SizeOf(typeof(MonitorInfo)) };
            if (monitor == IntPtr.Zero || !GetMonitorInfo(monitor, ref info)) return;
            var work = info.Work;
            if (work.Right <= work.Left || work.Bottom <= work.Top) return;
            bool maximized = IsZoomed(window);
            // A maximized HWND normally extends past the work area by its invisible border.
            if (maximized && source == monitor) return;
            if (maximized) ShowWindow(window, 9);
            try
            {
                if (source != monitor)
                {
                    // Move first so WPF can scale itself for the destination monitor's DPI.
                    SetWindowPos(window, IntPtr.Zero, work.Left, work.Top, 0, 0, 0x15); // NOSIZE | NOZORDER | NOACTIVATE
                }
                if (!GetWindowRect(window, out rect)) return;
                RectI placement = FitRect(rect, work, followPointer || source != monitor);
                if (placement.Left != rect.Left || placement.Top != rect.Top || placement.Right != rect.Right || placement.Bottom != rect.Bottom)
                    SetWindowPos(window, IntPtr.Zero, placement.Left, placement.Top, placement.Right - placement.Left, placement.Bottom - placement.Top, 0x14);
            }
            finally { if (maximized) ShowWindow(window, 3); }
        }

        private static IntPtr ActivationMonitor()
        {
            PointI pointer;
            if (GetCursorPos(out pointer) || GetPhysicalCursorPos(out pointer)) return MonitorFromPoint(pointer, 2);
            // A non-input desktop can temporarily deny cursor queries. A shortcut should
            // still reveal the app on the foreground screen, or the primary screen.
            IntPtr foreground = GetForegroundWindow();
            return foreground != IntPtr.Zero ? MonitorFromWindow(foreground, 1) : MonitorFromPoint(new PointI(), 1);
        }

        private static RectI FitRect(RectI rect, RectI work, bool center)
        {
            int width = Math.Max(1, rect.Right - rect.Left), height = Math.Max(1, rect.Bottom - rect.Top);
            width = Math.Min(width, work.Right - work.Left);
            height = Math.Min(height, work.Bottom - work.Top);
            int left = center ? work.Left + (work.Right - work.Left - width) / 2 : Math.Max(work.Left, Math.Min(rect.Left, work.Right - width));
            int top = center ? work.Top + (work.Bottom - work.Top - height) / 2 : Math.Max(work.Top, Math.Min(rect.Top, work.Bottom - height));
            return new RectI { Left = left, Top = top, Right = left + width, Bottom = top + height };
        }

        private static void MoveToCurrentDesktop(IntPtr main, IntPtr dialog)
        {
            if (main == IntPtr.Zero) return;
            IVirtualDesktopManager manager = null;
            try
            {
                manager = (IVirtualDesktopManager)new VirtualDesktopManager();
                bool moveMain = OnAnotherDesktop(manager, main);
                bool moveDialog = dialog != IntPtr.Zero && OnAnotherDesktop(manager, dialog);
                if (!moveMain && !moveDialog) return;
                Guid desktop;
                if (!FindActiveDesktop(manager, out desktop)) return;
                if (moveMain) manager.MoveWindowToDesktop(main, ref desktop);
                if (moveDialog) manager.MoveWindowToDesktop(dialog, ref desktop);
            }
            catch (COMException e) { Diagnostics.Record("WindowActivation.VirtualDesktop", e); }
            catch (InvalidCastException e) { Diagnostics.Record("WindowActivation.DesktopInterface", e); }
            finally { if (manager != null) Marshal.ReleaseComObject(manager); }
        }

        private static bool OnAnotherDesktop(IVirtualDesktopManager manager, IntPtr window)
        {
            bool current;
            return manager.IsWindowOnCurrentVirtualDesktop(window, out current) == 0 && !current;
        }

        private static bool ReadCurrentDesktop(IVirtualDesktopManager manager, IntPtr candidate, out Guid desktop)
        {
            bool current;
            desktop = Guid.Empty;
            return candidate != IntPtr.Zero && manager.IsWindowOnCurrentVirtualDesktop(candidate, out current) == 0 && current &&
                manager.GetWindowDesktopId(candidate, out desktop) == 0 && desktop != Guid.Empty;
        }

        private static bool FindActiveDesktop(IVirtualDesktopManager manager, out Guid desktop)
        {
            // The public desktop manager identifies a desktop by a top-level window.
            // Prefer our own new, nonactivating window to applications pinned across desktops.
            IntPtr probe = CreateWindowEx(0x08000080, "STATIC", "", 0x80000000U, -32000, -32000, 1, 1,
                IntPtr.Zero, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
            if (probe != IntPtr.Zero)
            {
                try
                {
                    ShowWindow(probe, 4); // SW_SHOWNOACTIVATE; the tool window has no taskbar button.
                    if (ReadCurrentDesktop(manager, probe, out desktop)) return true;
                }
                finally { DestroyWindow(probe); }
            }
            if (ReadCurrentDesktop(manager, GetForegroundWindow(), out desktop)) return true;
            // COM may fail mid-enumeration when Explorer restarts. Run those
            // calls in managed code rather than unwinding an EnumWindows callback.
            var candidates = new List<IntPtr>();
            EnumWindows(delegate(IntPtr candidate, IntPtr unused) {
                if (IsWindowVisible(candidate)) candidates.Add(candidate);
                return true;
            }, IntPtr.Zero);
            foreach (var candidate in candidates)
                if (ReadCurrentDesktop(manager, candidate, out desktop)) return true;
            desktop = Guid.Empty;
            return false;
        }

        [ComImport, Guid("AA509086-5CA9-4C25-8F95-589D3C07B48A")]
        private class VirtualDesktopManager { }

        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("A5CD92FF-29BE-454C-8D04-D82879FB3F1B")]
        private interface IVirtualDesktopManager
        {
            [PreserveSig] int IsWindowOnCurrentVirtualDesktop(IntPtr window, [MarshalAs(UnmanagedType.Bool)] out bool current);
            [PreserveSig] int GetWindowDesktopId(IntPtr window, out Guid desktop);
            [PreserveSig] int MoveWindowToDesktop(IntPtr window, ref Guid desktop);
        }

        [StructLayout(LayoutKind.Sequential)] private struct RectI { internal int Left, Top, Right, Bottom; }
        [StructLayout(LayoutKind.Sequential)] private struct PointI { internal int X, Y; }
        [StructLayout(LayoutKind.Sequential)] private struct MonitorInfo { internal int Size; internal RectI Bounds, Work; internal int Flags; }
        private delegate bool EnumWindowsProc(IntPtr window, IntPtr state);

        [DllImport("user32.dll")] private static extern bool AllowSetForegroundWindow(int process);
        [DllImport("user32.dll")] private static extern bool SetForegroundWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] private static extern IntPtr GetLastActivePopup(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindowEnabled(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern uint GetWindowThreadProcessId(IntPtr window, out uint process);
        [DllImport("kernel32.dll")] private static extern uint GetCurrentProcessId();
        [DllImport("user32.dll")] private static extern bool IsIconic(IntPtr window);
        [DllImport("user32.dll")] private static extern bool IsZoomed(IntPtr window);
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out PointI cursor);
        [DllImport("user32.dll")] private static extern bool GetPhysicalCursorPos(out PointI cursor);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromWindow(IntPtr window, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromPoint(PointI point, uint flags);
        [DllImport("user32.dll")] private static extern IntPtr SetThreadDpiAwarenessContext(IntPtr context);
        [DllImport("user32.dll")] private static extern bool IsWindowVisible(IntPtr window);
        [DllImport("user32.dll")] private static extern bool ShowWindow(IntPtr window, int command);
        [DllImport("user32.dll")] private static extern bool GetWindowRect(IntPtr window, out RectI rect);
        [DllImport("user32.dll")] private static extern IntPtr MonitorFromRect(ref RectI rect, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern bool GetMonitorInfo(IntPtr monitor, ref MonitorInfo info);
        [DllImport("user32.dll")] private static extern bool SetWindowPos(IntPtr window, IntPtr after, int x, int y, int width, int height, uint flags);
        [DllImport("user32.dll", CharSet = CharSet.Unicode)] private static extern IntPtr CreateWindowEx(uint exStyle, string className, string title, uint style, int x, int y, int width, int height, IntPtr parent, IntPtr menu, IntPtr instance, IntPtr param);
        [DllImport("user32.dll")] private static extern bool DestroyWindow(IntPtr window);
        [DllImport("user32.dll")] private static extern bool EnumWindows(EnumWindowsProc callback, IntPtr state);
    }
}
