using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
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
                    var pictures = new List<string>();
                    var created = Choose(w => {
                        Check(!Visible(w, "AccountProvider.google"), "providers start collapsed without cloud configuration");
                        Click(w, "AccountProvidersToggle");
                        foreach (var id in new[] { "google", "apple", "custom:wechat", "facebook", "phone" }) {
                            var button = Find<Button>(w, "AccountProvider." + id);
                            Check(button.IsVisible && !button.IsEnabled && ToolTipService.GetShowOnDisabled(button), "inactive provider " + id);
                        }
                        Click(w, "AccountProvidersToggle");
                        Check(!Visible(w, "AccountProvider.phone"), "providers collapse on request");
                        Find<ComboBox>(w, "AccountLanguage").SelectedIndex = 2;
                        Check(w.Title.StartsWith("Sign in"), "English sign-in");
                        Find<ComboBox>(w, "AccountLanguage").SelectedIndex = 1;
                        Check(w.Title.StartsWith("登入或註冊"), "Traditional Chinese sign-in");
                        Find<ComboBox>(w, "AccountLanguage").SelectedIndex = 0;
                        LeaveWithSecret(w, () => Click(w, "AccountRegisterTab"), "switching tabs");
                        Click(w, "AccountAvatar4");
                        for (int page = 0; page < 4; page++) {
                            if (page > 0) Click(w, "AccountAvatarNext");
                            var avatars = AvatarPage(w, page);
                            pictures.AddRange(avatars.Select(Picture));
                        }
                        Check(pictures.Distinct().Count() == 24, "all 24 avatar designs are distinct");
                        for (int page = 2; page >= 0; page--) {
                            Click(w, "AccountAvatarPrevious");
                            AvatarPage(w, page);
                        }
                        Check(Selected(w, 4), "browsing other pages keeps the selected avatar");
                        Find<TextBox>(w, "AccountName").Text = "Kit 16";
                        Reveal(w, "AccountPassword", "sample only");
                        Reveal(w, "AccountConfirmPassword", "wrong value");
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
                        Click(w, "AccountPasswordReveal");
                        var exposed = Find<TextBox>(w, "AccountPasswordVisible");
                        Check(exposed.IsVisible && exposed.Text == "wrong value", "login password visible on request");
                        Click(w, "AccountSubmit");
                        Wait(() => password.IsEnabled);
                        Check(w.IsVisible && password.Password == "" && exposed.Text == "" && Find<TextBlock>(w, "AccountStatus").IsVisible,
                            "failed sign-in clears masked and plain passwords without closing");
                        Check(password.IsVisible && !exposed.IsVisible, "failed sign-in masks the next attempt");
                        password.Password = "sample only";
                        Click(w, "AccountSubmit");
                        Wait(() => !w.IsVisible);
                    });
                    Check((string)Value(created, "DirectoryPath") == (string)Value(signedIn, "DirectoryPath"), "same user workspace");
                    Check((int)Value(signedIn, "Avatar") == 4, "original avatar ID round trips");
                    Accounts.GetMethod("Select", Hidden).Invoke(null, new[] { signedIn });
                    bool switched = false;
                    Accounts.GetField("SwitchRequested", Hidden).SetValue(null, new Action(() => switched = true));
                    var main = new MainWindow(planner) { WindowStartupLocation = WindowStartupLocation.Manual, Left = -15000,
                        Top = -15000, Width = 1040, Height = 720, ShowInTaskbar = false, ShowActivated = false };
                    main.Show(); main.UpdateLayout();
                    var profileButton = Find<Button>(main, "AccountProfile");
                    Check(Walk(profileButton).OfType<TextBlock>().Any(b => b.Text == "Kit 16") && Picture(profileButton) == pictures[4],
                        "user name and avatar in sidebar");
                    Modal(() => Click(main, "AccountProfile"), w => {
                        Check(Find<TextBlock>(w, "AccountDisplayName").Text == "Kit 16" && Find<TextBlock>(w, "AccountStorage").Text.Length > 0,
                            "profile storage status");
                        Click(w, "AccountChangeAvatar");
                        Check(Selected(w, 4), "profile opens on the current avatar");
                        Click(w, "AccountAvatarNext");
                        Click(w, "AccountAvatar8");
                        Click(w, "AccountAvatarRandom");
                        var random = Walk(w).OfType<Button>().Single(b => b.IsVisible &&
                            AutomationProperties.GetAutomationId(b).StartsWith("AccountAvatar") &&
                            !String.IsNullOrEmpty(AutomationProperties.GetItemStatus(b)));
                        int choice = pictures.IndexOf(Picture(random));
                        Check(choice >= 0 && choice != 8 && Selected(w, choice), "random picks a different, visible avatar");
                        AvatarPage(w, choice / 6);
                        Click(w, "AccountCancelAvatar");
                        Check(!Visible(w, "AccountSaveAvatar") && Visible(w, "AccountChangeAvatar"), "cancel restores profile");
                        Click(w, "AccountClose");
                    });
                    Check(!switched, "closing profile does not switch");
                    Check(Picture(Find<Button>(main, "AccountProfile")) == pictures[4], "cancel leaves sidebar unchanged");
                    SaveAvatar(main, 4, 23, pictures);
                    Check(!switched, "changing avatar does not switch accounts");
                    main.Width = 690; main.Height = 530;
                    Check(planner.UpdateOptions(o => o.FontScalePercent = 150), "larger type");
                    main.RefreshView(); main.UpdateLayout();
                    var compact = Find<Button>(main, "AccountProfile");
                    Check(compact.Content is Image && Picture(compact) == pictures[23], "compact avatar");
                    Modal(() => Click(main, "AccountProfile"), w => Click(w, "AccountSwitch"));
                    Check(switched, "account switch requested explicitly");
                    var offline = Choose(w => Click(w, "AccountOffline"));
                    Check((bool)Value(offline, "IsOffline") && (string)Value(offline, "DirectoryPath") == Path.Combine(root, "Dayfold"),
                        "original offline space");
                    Accounts.GetMethod("Select", Hidden).Invoke(null, new[] { offline });
                    main.RefreshView(); main.UpdateLayout();
                    switched = false;
                    SaveAvatar(main, (int)Value(offline, "Avatar"), 7, pictures);
                    Modal(() => Click(main, "AccountProfile"), w => {
                        Click(w, "AccountChangeAvatar");
                        Check(Selected(w, 7), "open saved avatar page");
                        Click(w, "AccountAvatar9");
                        w.Close();
                    });
                    Check(!switched && Picture(Find<Button>(main, "AccountProfile")) == pictures[7], "window close discards edits");
                    Accounts.GetMethod("Select", Hidden).Invoke(null, new object[] { null });
                    Accounts.GetMethod("Initialize", Hidden).Invoke(null, new object[] { root });
                    var again = Choose(w => {
                        Find<TextBox>(w, "AccountName").Text = "Kit 16";
                        Find<PasswordBox>(w, "AccountPassword").Password = "sample only";
                        Click(w, "AccountSubmit");
                        Wait(() => !w.IsVisible);
                    });
                    Check((int)Value(again, "Avatar") == 23, "changed local avatar survives a new sign-in");
                    var reopened = Choose(w => Click(w, "AccountOffline"));
                    Check((int)Value(reopened, "Avatar") == 7, "offline avatar is independent and persisted");
                    Accounts.GetField("enabled", Hidden).SetValue(null, new[] { "phone" });
                    Check(Choose(w => {
                        w.Width = w.MinWidth;
                        Check(Visible(w, "AccountProvider.phone"), "configured providers shown by default");
                        Check(!Find<Button>(w, "AccountProvider.google").IsEnabled, "partial provider configuration");
                        Click(w, "AccountProvider.phone");
                        Find<TextBox>(w, "AccountPhone").Text = "invalid";
                        Click(w, "AccountSendCode");
                        Check(Find<TextBlock>(w, "AccountStatus").IsVisible, "reject invalid phone number locally");
                        Click(w, "AccountBack");
                        LeaveWithSecret(w, w.Close, "closing sign-in");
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

        static void LeaveWithSecret(Window w, Action leave, string action)
        {
            var secret = Find<PasswordBox>(w, "AccountPassword");
            secret.Password = "temporary value";
            Click(w, "AccountPasswordReveal");
            var plain = Find<TextBox>(w, "AccountPasswordVisible");
            Check(plain.IsVisible && plain.Text == secret.Password, "visible password before " + action);
            leave();
            Check(secret.Password == "" && plain.Text == "" && !plain.CanUndo, "clear passwords when " + action);
        }

        static void Reveal(Window w, string field, string sample)
        {
            var secret = Find<PasswordBox>(w, field);
            Check(secret.IsVisible && !Visible(w, field + "Visible"), "masked by default " + field);
            secret.Password = sample + "!";
            Click(w, field + "Reveal");
            var plain = Find<TextBox>(w, field + "Visible");
            Check(plain.IsVisible && !secret.IsVisible && plain.Text == sample + "!", "reveal " + field);
            plain.Text = sample;
            Click(w, field + "Reveal");
            Check(secret.IsVisible && !plain.IsVisible && secret.Password == sample, "keep edits after masking " + field);
            Check(plain.Text == "" && !plain.CanUndo, "no plaintext or undo history after hiding " + field);
        }

        static Button[] AvatarPage(Window w, int page)
        {
            var all = Enumerable.Range(0, 24).Select(i => "AccountAvatar" + i).ToArray();
            var choices = Walk(w).OfType<Button>().Where(b => b.IsVisible && all.Contains(AutomationProperties.GetAutomationId(b))).ToArray();
            Check(choices.Select(b => AutomationProperties.GetAutomationId(b)).SequenceEqual(all.Skip(page * 6).Take(6)),
                "exactly six visible avatar IDs on page " + page);
            return choices;
        }

        static bool Selected(Window w, int avatar)
        {
            var choice = Find<Button>(w, "AccountAvatar" + avatar);
            return choice.IsVisible && !String.IsNullOrEmpty(AutomationProperties.GetItemStatus(choice));
        }

        static string Picture(Button button)
        {
            // Compare the image itself at a common size across picker and sidebar.
            var image = Walk(button).OfType<Image>().Single(i => i.IsVisible);
            var drawing = new DrawingVisual();
            using (var dc = drawing.RenderOpen()) dc.DrawImage(image.Source, new Rect(0, 0, 48, 48));
            var bitmap = new RenderTargetBitmap(48, 48, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(drawing);
            var pixels = new byte[48 * 48 * 4];
            bitmap.CopyPixels(pixels, 48 * 4, 0);
            Check(pixels.Any(p => p != 0), "nonempty avatar image");
            return Convert.ToBase64String(pixels);
        }

        static void SaveAvatar(Window main, int current, int next, List<string> pictures)
        {
            Modal(() => Click(main, "AccountProfile"), w => {
                Click(w, "AccountChangeAvatar");
                Check(Selected(w, current), "saved avatar is initially selected");
                for (int page = current / 6; page < next / 6; page++) Click(w, "AccountAvatarNext");
                Click(w, "AccountAvatar" + next);
                Check(Selected(w, next), "new avatar marked selected");
                Click(w, "AccountSaveAvatar");
                Wait(() => Visible(w, "AccountChangeAvatar"));
                Click(w, "AccountClose");
            });
            Check(Picture(Find<Button>(main, "AccountProfile")) == pictures[next], "sidebar updates after save");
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
            Check(button.IsEnabled && button.IsVisible, "enabled and visible " + id);
            button.RaiseEvent(new RoutedEventArgs(Button.ClickEvent));
            w.UpdateLayout();
        }

        static bool Visible(Window w, string id)
        {
            w.UpdateLayout();
            return Walk(w).OfType<FrameworkElement>().Any(b => b.IsVisible && AutomationProperties.GetAutomationId(b) == id);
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
