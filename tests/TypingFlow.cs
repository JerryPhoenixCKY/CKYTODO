using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;
using System.Windows.Threading;

namespace Dayfold.Tests
{
    // Run on an interactive desktop. All input is confined to the test-owned foreground dialog.
    internal static class TypingFlow
    {
        static Application app;
        static Window owner, dialog;
        static Exception error;
        static IntPtr handle;
        static bool imeExercised;
        static Planner planner;

        [STAThread]
        static int Main(string[] args)
        {
            bool imeOnly = args.Contains("--ime-only");
            bool refreshOnly = args.Contains("--refresh-only");
            var state = AppState.Fresh();
            for (int i = 0; i < 350; i++)
                state.Lists.Add(new TodoList { Id = "list" + i, Title = "清单 " + i, Color = "#7041CB" });
            for (int i = 0; i < 12000; i++) state.Tasks.Add(new TodoItem { Title = "本地测试任务 " + i, Due = DateTime.Today });
            state.WidgetVisible = false;
            state.Options.RemindersEnabled = false;
            var directory = Path.Combine(Path.GetTempPath(), "CKYTODO-Typing-" + Guid.NewGuid().ToString("N"));
            var store = new Store(directory);
            var priorForeground = GetForegroundWindow();
            app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            try
            {
                store.Save(state);
                planner = new Planner(store);
                planner.Start(false);
                owner = app.MainWindow;
                app.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(async delegate {
                    try
                    {
                        dialog = app.Windows.OfType<Window>().Single(w => w != owner && w.IsVisible);
                        handle = new WindowInteropHelper(dialog).Handle;
                        dialog.Activate();
                        ActivateTestWindow();
                        await Until(() => GetForegroundWindow() == handle, "test window foreground");
                        TextBox title = Field("任务名称");
                        Require(title.IsKeyboardFocused, "initial title focus");
                        if (imeOnly) { await ChineseIme(title); CloseDraft(); }
                        else await TestFields(title, refreshOnly);
                    }
                    catch (Exception e) { error = e; if (dialog != null && dialog.IsVisible) CloseDraft(); }
                }));
                planner.EditTask();
                if (error != null) throw error;
                if (!imeOnly && !refreshOnly)
                {
                    var draft = store.Load().Tasks.Single(t => t.Title.StartsWith("计划review"));
                    Require(draft.Tags == "#校对", "saved tags: " + draft.Tags);
                    Require(draft.Notes.Replace("\r\n", "\n") == "第一行\n第二行", "saved multiline notes: " + draft.Notes);
                    Require(draft.Steps.Select(s => s.Title).SequenceEqual(new[] { "检查", "归档" }),
                        "saved steps: " + string.Join(" / ", draft.Steps.Select(s => s.Title)));
                    Console.WriteLine("PASS  Native keyboard path for title, notes, steps, tags, focus and explicit save");
                }
                return 0;
            }
            catch (Exception e) { Console.Error.WriteLine(e); return 1; }
            finally
            {
                var active = GetForegroundWindow();
                bool restore = active == handle || (owner != null && active == new WindowInteropHelper(owner).Handle);
                if (planner != null) planner.Dispose();
                app.Shutdown();
                if (restore && priorForeground != IntPtr.Zero && IsWindow(priorForeground)) SetForegroundWindow(priorForeground);
                if (Directory.Exists(directory))
                {
                    foreach (string file in Directory.GetFiles(directory)) File.Delete(file);
                    Directory.Delete(directory);
                }
            }
        }

        static async Task TestFields(TextBox title, bool refreshOnly)
        {
            string burst = "计划review" + new string('a', 180) + new string('测', 40);
            var elapsed = Stopwatch.StartNew();
            SendText(burst);
            var publish = typeof(Planner).GetMethod("Publish", BindingFlags.Instance | BindingFlags.NonPublic);
            var refresh = Stopwatch.StartNew();
            publish.Invoke(planner, null);
            owner.UpdateLayout();
            refresh.Stop();
            await Until(() => title.Text == burst, "228-character native input burst");
            Console.WriteLine("Delivered {0} characters in {1} ms; concurrent refresh/layout took {2} ms (12,000 tasks due today, 354 lists).",
                burst.Length, elapsed.ElapsedMilliseconds, refresh.ElapsedMilliseconds);
            if (refreshOnly) { CloseDraft(); return; }
            KeyStroke(0x08);
            await Until(() => title.Text == burst.Substring(0, burst.Length - 1), "title backspace");
            KeyStroke(0x0D);
            await Task.Delay(100);
            Require(dialog.IsVisible && title.IsKeyboardFocused, "Enter in a title must not submit the whole draft");
            KeyStroke(0x09);
            await Task.Delay(75);
            Require(!title.IsKeyboardFocused && dialog.IsVisible, "Tab leaves the title inside the editor");

            var notes = Focus("备注");
            SendText("第一行"); KeyStroke(0x0D); SendText("第二行!");
            await Until(() => notes.Text == "第一行\r\n第二行!", "multiline return");
            KeyStroke(0x08); await Until(() => notes.Text.EndsWith("第二行"), "multiline backspace");
            Walk(dialog).OfType<Button>().Single(b => Equals(b.Content, "＋ 添加子步骤")).RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            dialog.UpdateLayout();
            var first = Field("子步骤名称");
            Require(first.IsKeyboardFocused, "added step gets focus");
            SendText("检查"); KeyStroke(0x0D);
            await Until(() => Keyboard.FocusedElement is TextBox && Keyboard.FocusedElement != first, "Enter advances to the next step");
            SendText("归档");
            var second = (TextBox)Keyboard.FocusedElement;
            await Until(() => second.Text == "归档", "new step receives text");
            var tags = Focus("标签");
            SendText("#校对"); await Until(() => tags.Text == "#校对", "tags");

            title.Focus(); title.CaretIndex = title.Text.Length;
            await ChineseIme(title);
            if (!imeExercised) Console.WriteLine("NOTE  Chinese IME composition was not available on this Windows input profile.");
            AtomicKeys(new[] { Event(0x11, 0, 0), Event(0x0D, 0, 0), Event(0x0D, 0, 2), Event(0x11, 0, 2) });
            await Until(() => !dialog.IsVisible, "Ctrl+Enter submits after Pinyin input");
        }

        static async Task ChineseIme(TextBox title)
        {
            var profiles = (IProfiles)Activator.CreateInstance(Type.GetTypeFromCLSID(new Guid("33C53A50-F456-4884-B049-85FD643ECFED")));
            var keyboardCategory = new Guid("34745C63-B2F0-4784-8B67-5E12C8701A31");
            Profile previous;
            int hr = profiles.GetActiveProfile(ref keyboardCategory, out previous);
            if (hr != 0) { Console.WriteLine("SKIP  Active keyboard profile unavailable: 0x{0:X8}", hr); return; }
            var cls = new Guid("81D4E9C9-1D3B-41BC-9E6C-4B40BF79E35E");
            var id = new Guid("FA550B04-5AD7-411F-A5AC-CA038EC515D7");
            int compositions = 0;
            TextCompositionEventHandler started = delegate { compositions++; };
            var oldOpen = InputMethod.Current.ImeState;
            try
            {
                // FORPROCESS does not select or enable any system-wide or persisted default profile.
                hr = profiles.ActivateProfile(1, 0x0804, ref cls, ref id, IntPtr.Zero, 0x10000000);
                if (hr != 0) { Console.WriteLine("SKIP  Microsoft Pinyin unavailable for this process: 0x{0:X8}", hr); return; }
                InputMethod.Current.ImeState = InputMethodState.On;
                await Task.Delay(200);
                ActivateTestWindow(); title.Focus();
                await Until(() => GetFocus() == handle && GetForegroundWindow() == handle, "Pinyin focus after activation");
                title.AddHandler(TextCompositionManager.PreviewTextInputStartEvent, started, true);
                string prefix = title.Text;
                foreach (var key in "NIHAO") { KeyStroke(key); await Task.Delay(45); }
                await Task.Delay(225);
                Console.WriteLine("TSF composition starts: {0}; composing text: {1}", compositions, title.Text.Substring(Math.Min(prefix.Length, title.Text.Length)));
                if (compositions == 0)
                {
                    Console.WriteLine("SKIP  No TSF composition event observed for Microsoft Pinyin.");
                    return;
                }
                KeyStroke(0x20);
                await Until(() => dialog.IsVisible && title.IsKeyboardFocused && title.Text.Skip(prefix.Length).Any(IsHan), "Pinyin candidate commit");
                string committed = title.Text;
                foreach (var key in "CESHI") { KeyStroke(key); await Task.Delay(35); }
                await Task.Delay(150);
                Require(compositions >= 2, "second Pinyin composition started");
                KeyStroke(0x0D);
                await Task.Delay(150);
                Require(dialog.IsVisible && title.IsKeyboardFocused && title.Text.Length > committed.Length, "IME Return does not submit task");
                imeExercised = true;
                Console.WriteLine("PASS  Microsoft Pinyin produced “{0}”; composition Return kept the modal open.", committed.Substring(prefix.Length));
            }
            finally
            {
                title.RemoveHandler(TextCompositionManager.PreviewTextInputStartEvent, started);
                if (hr == 0)
                {
                    profiles.ActivateProfile(previous.Type, previous.Language, ref previous.ClassId, ref previous.ProfileId, previous.Layout, 0x10000000);
                    InputMethod.Current.ImeState = oldOpen;
                }
                Marshal.ReleaseComObject(profiles);
            }
        }

        static bool IsHan(char c) { return c >= '\u3400' && c <= '\u9fff'; }
        static TextBox Focus(string name)
        {
            var field = Field(name); field.BringIntoView(); field.Focus();
            Require(field.IsKeyboardFocused, name + " keyboard focus"); return field;
        }
        static void CloseDraft()
        {
            dialog.Close();
            if (!dialog.IsVisible) return;
            dialog.UpdateLayout();
            Walk(dialog).OfType<Button>().Single(b => AutomationProperties.GetAutomationId(b) == "DiscardConfirm")
                .RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
        }
        static TextBox Field(string name) { return Walk(dialog).OfType<TextBox>().First(f => AutomationProperties.GetName(f) == name); }
        static IEnumerable<DependencyObject> Walk(DependencyObject node)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(node); i++)
            {
                var child = VisualTreeHelper.GetChild(node, i); yield return child;
                foreach (var nested in Walk(child)) yield return nested;
            }
        }
        static async Task Until(Func<bool> check, string label)
        {
            var clock = Stopwatch.StartNew();
            while (!check() && clock.ElapsedMilliseconds < 3000) await Task.Delay(15);
            Require(check(), label);
        }
        static void Require(bool ok, string label) { if (!ok) throw new InvalidOperationException(label); }

        static void SendText(string text)
        {
            var input = new List<NativeInput>();
            foreach (char c in text) { input.Add(Event(0, c, 4)); input.Add(Event(0, c, 6)); }
            AtomicKeys(input.ToArray());
        }
        static void KeyStroke(int key) { AtomicKeys(new[] { Event(key, 0, 0), Event(key, 0, 2) }); }
        static NativeInput Event(int key, int scan, int flags)
        {
            return new NativeInput { Type = 1, Union = new InputUnion { Keyboard = new KeyboardInput {
                Key = (ushort)key, Scan = (ushort)scan, Flags = (uint)flags } } };
        }
        static void AtomicKeys(NativeInput[] data)
        {
            Require(dialog.IsVisible && GetForegroundWindow() == handle && GetFocus() == handle,
                "test-owned dialog lost native keyboard focus; refusing to send input");
            Require(SendInput((uint)data.Length, data, Marshal.SizeOf(typeof(NativeInput))) == data.Length, "native input accepted");
        }
        static void ActivateTestWindow()
        {
            if (GetForegroundWindow() == handle || SetForegroundWindow(handle)) return;
            uint id;
            uint foreground = GetWindowThreadProcessId(GetForegroundWindow(), out id);
            uint ui = GetCurrentThreadId();
            if (foreground != 0 && foreground != ui && AttachThreadInput(ui, foreground, true))
            {
                try { SetForegroundWindow(handle); }
                finally { AttachThreadInput(ui, foreground, false); }
            }
        }
        [StructLayout(LayoutKind.Sequential)] struct NativeInput { public uint Type; public InputUnion Union; }
        [StructLayout(LayoutKind.Explicit)] struct InputUnion
        {
            [FieldOffset(0)] public KeyboardInput Keyboard; [FieldOffset(0)] public MouseInput Mouse;
        }
        [StructLayout(LayoutKind.Sequential)] struct KeyboardInput { public ushort Key, Scan; public uint Flags, Time; public IntPtr Extra; }
        [StructLayout(LayoutKind.Sequential)] struct MouseInput { public int X, Y; public uint Data, Flags, Time; public IntPtr Extra; }
        [DllImport("user32.dll", SetLastError=true)] static extern uint SendInput(uint count, [In] NativeInput[] inputs, int size);
        [DllImport("user32.dll")] static extern IntPtr GetForegroundWindow();
        [DllImport("user32.dll")] static extern IntPtr GetFocus();
        [DllImport("user32.dll")] static extern bool SetForegroundWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern bool IsWindow(IntPtr hwnd);
        [DllImport("user32.dll")] static extern uint GetWindowThreadProcessId(IntPtr hwnd, out uint process);
        [DllImport("kernel32.dll")] static extern uint GetCurrentThreadId();
        [DllImport("user32.dll")] static extern bool AttachThreadInput(uint ui, uint foreground, bool attach);

        [StructLayout(LayoutKind.Sequential)] struct Profile
        {
            public int Type; public ushort Language; public Guid ClassId, ProfileId, Category; public IntPtr Substitute;
            public uint Caps; public IntPtr Layout; public uint Flags;
        }
        [ComImport, InterfaceType(ComInterfaceType.InterfaceIsIUnknown), Guid("71C6E74C-0F28-11D8-A82A-00065B84435C")]
        interface IProfiles
        {
            [PreserveSig] int ActivateProfile(int type, ushort language, ref Guid cls, ref Guid profile, IntPtr layout, uint flags);
            void DeactivateProfile(); void GetProfile(); void EnumProfiles(); void ReleaseInputProcessor();
            void RegisterProfile(); void UnregisterProfile();
            [PreserveSig] int GetActiveProfile(ref Guid category, out Profile profile);
        }
    }
}
