using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

namespace Dayfold.Tests
{
    internal static class AccountWindowFlow
    {
        const BindingFlags Hidden = BindingFlags.Static | BindingFlags.NonPublic;
        static readonly Type Accounts = typeof(Planner).Assembly.GetType("Dayfold.Accounts", true);
        static readonly Type Dialog = typeof(Planner).Assembly.GetType("Dayfold.AccountWindow", true);

        [STAThread]
        static int Main()
        {
            var ui = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            string root = Directory.CreateDirectory(Path.Combine(Path.GetTempPath(), "CKYTODO-Login-" + Guid.NewGuid().ToString("N"))).FullName;
            try {
                Accounts.GetMethod("Initialize", Hidden).Invoke(null, new object[] { root });
                Accounts.GetField("enabled", Hidden).SetValue(null, new string[0]);
                var store = new Store(Path.Combine(root, "fixture"));
                var state = AppState.Fresh();
                state.WidgetVisible = false;
                store.Save(state);
                using (var planner = new Planner(store)) {
                    var created = Choose(w => {
                        foreach (var id in new[] { "google", "apple", "custom:wechat", "facebook", "phone" }) {
                            var button = Find<Button>(w, "AccountProvider." + id);
                            Check(!button.IsEnabled && ToolTipService.GetShowOnDisabled(button), "inactive provider " + id);
                        }
                        Find<ComboBox>(w, "AccountLanguage").SelectedIndex = 2;
                        Check(w.Title.StartsWith("Sign in"), "English sign-in");
                        Find<ComboBox>(w, "AccountLanguage").SelectedIndex = 1;
                        Check(w.Title.StartsWith("登入或註冊"), "Traditional Chinese sign-in");
                        Find<ComboBox>(w, "AccountLanguage").SelectedIndex = 0;
                        Click(w, "AccountRegisterTab");
                        var avatars = Walk(w).OfType<Button>().Where(b => AutomationProperties.GetAutomationId(b).StartsWith("AccountAvatar")).ToList();
                        Check(avatars.Count == 6 && avatars.All(b => b.Content is Image), "six pixel avatars");
                        Click(w, "AccountAvatar4");
                        Find<TextBox>(w, "AccountName").Text = "Kit 16";
                        Find<PasswordBox>(w, "AccountPassword").Password = "sample only";
                        Find<PasswordBox>(w, "AccountConfirmPassword").Password = "wrong value";
                        Click(w, "AccountSubmit");
                        Check(w.IsVisible && Find<TextBlock>(w, "AccountStatus").IsVisible, "mismatched password rejected");
                        Find<PasswordBox>(w, "AccountConfirmPassword").Password = "sample only";
                        Click(w, "AccountSubmit");
                        Wait(() => !w.IsVisible);
                    });
                    Check((int)Value(created, "Avatar") == 4 && (string)Value(created, "Name") == "Kit 16", "selected profile");
                    var signedIn = Choose(w => {
                        Find<TextBox>(w, "AccountName").Text = "Kit 16";
                        var password = Find<PasswordBox>(w, "AccountPassword");
                        password.Password = "wrong value";
                        Click(w, "AccountSubmit");
                        Wait(() => password.IsEnabled);
                        Check(w.IsVisible && password.Password == "" && Find<TextBlock>(w, "AccountStatus").IsVisible,
                            "failed sign-in clears the password without closing");
                        password.Password = "sample only";
                        Click(w, "AccountSubmit");
                        Wait(() => !w.IsVisible);
                    });
                    Check((string)Value(created, "DirectoryPath") == (string)Value(signedIn, "DirectoryPath"), "same user workspace");
                    Accounts.GetMethod("Select", Hidden).Invoke(null, new[] { signedIn });
                    bool switched = false;
                    Accounts.GetField("SwitchRequested", Hidden).SetValue(null, new Action(() => switched = true));
                    var main = new MainWindow(planner) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -15000,
                        Top = -15000, Width = 1040, Height = 720, ShowInTaskbar = false, ShowActivated = false };
                    main.Show(); main.UpdateLayout();
                    var profileButton = Find<Button>(main, "AccountProfile");
                    Check(Walk(profileButton).OfType<TextBlock>().Any(b => b.Text == "Kit 16") && Walk(profileButton).OfType<Image>().Any(),
                        "user name and avatar in sidebar");
                    Modal(() => Click(main, "AccountProfile"), w => {
                        Check(Find<TextBlock>(w, "AccountDisplayName").Text == "Kit 16" && Find<TextBlock>(w, "AccountStorage").Text.Length > 0,
                            "profile storage status");
                        Click(w, "AccountClose");
                    });
                    Check(!switched, "closing profile does not switch");
                    main.Width = 690; main.Height = 530;
                    Check(planner.UpdateOptions(o => o.FontScalePercent = 150), "larger type");
                    main.RefreshView(); main.UpdateLayout();
                    Check(Find<Button>(main, "AccountProfile").Content is Image, "compact avatar");
                    Modal(() => Click(main, "AccountProfile"), w => Click(w, "AccountSwitch"));
                    Check(switched, "account switch requested explicitly");
                    var offline = Choose(w => Click(w, "AccountOffline"));
                    Check((bool)Value(offline, "IsOffline") && (string)Value(offline, "DirectoryPath") == Path.Combine(root, "Dayfold"),
                        "original offline space");
                    Accounts.GetField("enabled", Hidden).SetValue(null, new[] { "phone" });
                    Check(Choose(w => {
                        w.Width = w.MinWidth;
                        Check(!Find<Button>(w, "AccountProvider.google").IsEnabled, "partial provider configuration");
                        Click(w, "AccountProvider.phone");
                        Find<TextBox>(w, "AccountPhone").Text = "invalid";
                        Click(w, "AccountSendCode");
                        Check(Find<TextBlock>(w, "AccountStatus").IsVisible, "reject invalid phone number locally");
                        Click(w, "AccountBack");
                        w.Close();
                    }) == null, "closing the welcome window does not sign in");
                    main.Close();
                }
                Console.WriteLine("PASS  Local profile, registration, sign-in, avatars, account switching, offline access and disabled cloud providers");
                return 0;
            } catch (Exception error) { Console.Error.WriteLine(error); return 1; }
            finally {
                ui.Shutdown();
                Directory.Delete(root, true);
            }
        }

        static object Value(object session, string field) { return session.GetType().GetField(field).GetValue(session); }

        static object Choose(Action<Window> inspect)
        {
            object result = null;
            Modal(() => result = Dialog.GetMethod("Choose", Hidden).Invoke(null, null), inspect);
            return result;
        }

        static void Modal(Action show, Action<Window> inspect)
        {
            Exception failure = null;
            Application.Current.Dispatcher.BeginInvoke(DispatcherPriority.ApplicationIdle, new Action(delegate {
                var w = Application.Current.Windows.Cast<Window>().Single(x => x.IsVisible && x.GetType() == Dialog);
                try {
                    w.Left = w.Top = -15000;
                    w.UpdateLayout();
                    inspect(w);
                    Check(!w.IsVisible, "account dialog closed");
                } catch (Exception error) { failure = error; if (w.IsVisible) w.Close(); }
            }));
            show();
            if (failure != null) throw new InvalidOperationException("Account window check failed", failure);
        }

        static void Wait(Func<bool> done)
        {
            var deadline = DateTime.UtcNow.AddSeconds(25);
            while (!done()) {
                Check(DateTime.UtcNow < deadline, "account operation timed out");
                var frame = new DispatcherFrame();
                var timer = new DispatcherTimer { Interval = TimeSpan.FromMilliseconds(15) };
                timer.Tick += delegate { timer.Stop(); frame.Continue = false; };
                timer.Start();
                Dispatcher.PushFrame(frame);
            }
        }

        static void Click(Window w, string id)
        {
            var button = Find<Button>(w, id);
            Check(button.IsEnabled, "enabled " + id);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            w.UpdateLayout();
        }

        static T Find<T>(Window w, string id) where T : FrameworkElement
        {
            w.UpdateLayout();
            return Walk(w).OfType<T>().Single(b => AutomationProperties.GetAutomationId(b) == id);
        }

        static IEnumerable<DependencyObject> Walk(DependencyObject root)
        {
            for (int i = 0; i < VisualTreeHelper.GetChildrenCount(root); i++) {
                var child = VisualTreeHelper.GetChild(root, i);
                yield return child;
                foreach (var item in Walk(child)) yield return item;
            }
        }

        static void Check(bool ok, string label) { if (!ok) throw new InvalidOperationException(label); }
    }
}
