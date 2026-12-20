using System;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Markup;
using System.Windows.Media;
using System.Windows.Threading;

namespace Dayfold
{
    internal sealed class AccountWindow : Window
    {
        enum Page { Login, Register, Phone, Profile }

        readonly StackPanel body = new StackPanel();
        readonly ScrollViewer scroll;
        readonly TextBlock status = new TextBlock { TextWrapping = TextWrapping.Wrap, VerticalAlignment = VerticalAlignment.Center };
        readonly Button cancel;
        readonly Border notice;
        readonly DispatcherTimer countdown = new DispatcherTimer { Interval = TimeSpan.FromSeconds(1) };
        TextBox username, phone;
        PasswordBox password, confirm, code;
        Button send;
        int avatar;
        string sentTo;
        DateTime retryAt;
        CancellationTokenSource pending;
        AccountSession selected;
        Page page;

        internal static AccountSession Choose()
        {
            var dialog = new AccountWindow(null);
            return dialog.ShowDialog() == true ? dialog.selected : null;
        }

        internal static void ShowProfile(Window owner)
        {
            if (new AccountWindow(owner).ShowDialog() == true) Accounts.Switch();
        }

        static string T(string zh, string hant, string en) { return UiLang.En ? en : UiLang.Traditional ? hant : zh; }
        internal static string TitleLabel { get { return T("账号", "帳號", "Account"); } }
        internal static string SignInLabel { get { return T("登录或注册", "登入或註冊", "Sign in or register"); } }
        internal static string DisplayName(AccountSession session)
        {
            return session == null || session.IsOffline ? T("离线空间", "離線空間", "Offline workspace") : session.Name;
        }
        internal static string Kind(AccountSession session)
        {
            if (session == null || session.IsOffline) return T("未登录", "尚未登入", "Signed out");
            return session.IsCloud ? T("云端账号", "雲端帳號", "Cloud account") : T("本机账号", "本機帳號", "Local account");
        }

        AccountWindow(Window owner)
        {
            bool profile = owner != null;
            if (profile) Owner = owner;
            var area = WindowWorkArea.For(owner);
            var root = new DockPanel { Background = DialogTheme.Canvas };
            var parent = profile ? owner.Content as FrameworkElement : null;
            double scale = parent == null ? 1 : parent.LayoutTransform.Value.M11;
            if (scale != 1) root.LayoutTransform = new ScaleTransform(scale, scale);
            Width = Math.Min(area.Width, (profile ? 416 : 462) * scale);
            MinWidth = Math.Min(area.Width, 336 * scale);
            MinHeight = Math.Min(area.Height, 265 * scale);
            MaxHeight = area.Height;
            WindowWorkArea.Track(this, size => {
                MinWidth = Math.Min(size.Width, 336 * scale);
                MinHeight = Math.Min(size.Height, 265 * scale);
                MaxHeight = size.Height;
            });
            SizeToContent = SizeToContent.Height;
            WindowStartupLocation = profile ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            ResizeMode = ResizeMode.CanResizeWithGrip;
            ShowInTaskbar = !profile;
            Background = DialogTheme.Canvas; Foreground = DialogTheme.Ink;
            UseLayoutRounding = true;
            FontSize = 13;
            TextOptions.SetTextFormattingMode(this, TextFormattingMode.Display);
            cancel = DialogTheme.Button("", DialogTheme.Surface, DialogTheme.Ink);
            cancel.Margin = new Thickness(10, 0, 0, 0);
            cancel.Click += delegate { CancelRequest(); };
            AutomationProperties.SetAutomationId(cancel, "AccountCancel");
            AutomationProperties.SetAutomationId(status, "AccountStatus");
            var message = new DockPanel();
            DockPanel.SetDock(cancel, Dock.Right); message.Children.Add(cancel);
            message.Children.Add(status);
            notice = new Border { Background = DialogTheme.Lavender, BorderBrush = DialogTheme.Line,
                BorderThickness = new Thickness(0, 1, 0, 0), Padding = new Thickness(22, 10, 22, 12),
                Child = message, Visibility = Visibility.Collapsed };
            DockPanel.SetDock(notice, Dock.Bottom); root.Children.Add(notice);
            scroll = DialogTheme.VerticalScroll(body, false);
            root.Children.Add(scroll);
            Content = root;
            countdown.Tick += delegate { UpdateCountdown(); };
            PreviewKeyDown += delegate(object sender, KeyEventArgs e) {
                if (e.Key != Key.Escape) return;
                e.Handled = true;
                if (pending != null) CancelRequest();
                else if (page == Page.Phone) Build(Page.Login);
                else Close();
            };
            Closed += delegate { countdown.Stop(); CancelRequest(); ClearSecrets(); };
            Build(profile ? Page.Profile : Page.Login);
        }

        static TextBlock Text(string label, double size = 13, bool bold = false, Brush ink = null)
        {
            return new TextBlock { Text = label, FontSize = size, TextWrapping = TextWrapping.Wrap,
                FontWeight = bold ? FontWeights.Bold : Brand.BodyWeight, Foreground = ink ?? DialogTheme.Ink,
                VerticalAlignment = VerticalAlignment.Center };
        }

        static Button Command(string label, string id, Action click, bool primary = false)
        {
            var button = DialogTheme.Button(label, primary ? DialogTheme.Purple : DialogTheme.Surface, DialogTheme.Ink);
            AutomationProperties.SetAutomationId(button, id);
            AutomationProperties.SetName(button, label);
            button.MinHeight = 36;
            button.Click += delegate { if (button.IsEnabled) click(); };
            return button;
        }

        static TextBox Input(string id, string label, int limit)
        {
            var field = new TextBox { MaxLength = limit, MinHeight = 37, FontSize = 14, Padding = new Thickness(9, 4, 9, 4),
                VerticalContentAlignment = VerticalAlignment.Center, Style = DialogTheme.Style("Input"),
                Background = DialogTheme.Surface, Foreground = DialogTheme.Ink, BorderBrush = DialogTheme.FieldLine,
                CaretBrush = DialogTheme.Link, SelectionBrush = DialogTheme.Purple, SelectionOpacity = .3 };
            AutomationProperties.SetAutomationId(field, id);
            AutomationProperties.SetName(field, label);
            return field;
        }

        static PasswordBox Secret(string id, string label, int limit)
        {
            var field = new PasswordBox { MinHeight = 37, MaxLength = limit, FontSize = 14,
                Padding = new Thickness(9, 4, 9, 4), VerticalContentAlignment = VerticalAlignment.Center,
                Background = DialogTheme.Surface, Foreground = DialogTheme.Ink, BorderBrush = DialogTheme.FieldLine,
                BorderThickness = new Thickness(1), CaretBrush = DialogTheme.Link };
            field.GotKeyboardFocus += delegate { field.BorderBrush = DialogTheme.Link; field.BorderThickness = new Thickness(2); };
            field.LostKeyboardFocus += delegate { field.BorderBrush = DialogTheme.FieldLine; field.BorderThickness = new Thickness(1); };
            AutomationProperties.SetAutomationId(field, id);
            AutomationProperties.SetName(field, label);
            return field;
        }

        static void Label(Panel parent, string caption)
        {
            var label = Text(caption, 13, true);
            label.Margin = new Thickness(0, 13, 0, 6);
            parent.Children.Add(label);
        }

        static void AddPrimary(Panel parent, Button button)
        {
            button.IsDefault = true;
            button.Margin = new Thickness(0, 18, 0, 0);
            button.MinHeight = 41;
            parent.Children.Add(button);
        }

        void Build(Page next)
        {
            if (pending != null) return;
            countdown.Stop();
            ClearSecrets();
            page = next;
            notice.Visibility = Visibility.Collapsed;
            body.Children.Clear();
            scroll.ScrollToTop();
            FontFamily = cancel.FontFamily = Brand.Font;
            FontWeight = Brand.BodyWeight;
            Language = XmlLanguage.GetLanguage(UiLang.Culture.Name);
            cancel.Content = UiLang.Pick("取消", "Cancel");
            Title = (page == Page.Profile ? TitleLabel : SignInLabel) + " · CKYTODO";
            var form = new StackPanel { Margin = new Thickness(24, 18, 24, 22) };
            if (page == Page.Profile) {
                Profile(form);
            } else {
                Header();
                if (page == Page.Phone) PhoneForm(form);
                else {
                    LocalForm(form);
                    Providers(form);
                    var offline = Command(T("使用离线空间", "使用離線空間", "Use offline workspace"), "AccountOffline",
                        delegate { Run(T("正在打开…", "正在開啟…", "Opening…"), token => Task.FromResult(Accounts.Offline())); });
                    offline.Margin = new Thickness(0, 16, 0, 0);
                    offline.Background = DialogTheme.Tint;
                    form.Children.Add(offline);
                }
            }
            body.Children.Add(form);
            var focus = page == Page.Phone ? phone : username;
            if (focus != null) {
                Dispatcher.BeginInvoke(DispatcherPriority.Loaded, new Action(delegate {
                    if (!focus.IsVisible || !focus.IsEnabled) return;
                    focus.Focus();
                    if (focus == phone) focus.CaretIndex = focus.Text.Length;
                    else focus.SelectAll();
                }));
            }
        }

        void Header()
        {
            var row = new DockPanel { Margin = new Thickness(22, 16, 22, 16) };
            var language = new ComboBox { ItemsSource = new[] { "简体中文", "繁體中文", "English" },
                SelectedIndex = UiLang.En ? 2 : UiLang.Traditional ? 1 : 0, Width = 111, Height = 33,
                VerticalAlignment = VerticalAlignment.Center, FontSize = 12, Foreground = DialogTheme.Ink,
                Background = DialogTheme.Surface, Style = DialogTheme.Style("Choice"), ItemContainerStyle = DialogTheme.Style("ChoiceItem") };
            AutomationProperties.SetAutomationId(language, "AccountLanguage");
            AutomationProperties.SetName(language, UiLang.Pick("语言 / Language", "Language"));
            language.SelectionChanged += delegate {
                if (language.SelectedIndex < 0 || pending != null) return;
                string locale = new[] { "zh", "zh-Hant", "en" }[language.SelectedIndex];
                if (locale == UiLang.Code) return;
                UiLang.Select(locale);
                Build(page);
            };
            DockPanel.SetDock(language, Dock.Right); row.Children.Add(language);
            row.Children.Add(Brand.Mark(40));
            var wordmark = Text("CKYTODO", 22, true);
            wordmark.Margin = new Thickness(10, 0, 4, 0);
            row.Children.Add(wordmark);
            body.Children.Add(new Border { Child = row, Background = DialogTheme.Selected,
                BorderBrush = DialogTheme.Ink, BorderThickness = new Thickness(0, 0, 0, 1) });
        }

        void LocalForm(Panel form)
        {
            bool create = page == Page.Register;
            var tabs = new UniformGrid { Rows = 1, Columns = 2 };
            var login = Command(T("登录", "登入", "Sign in"), "AccountLoginTab", delegate { if (create) Build(Page.Login); }, !create);
            var register = Command(T("注册", "註冊", "Register"), "AccountRegisterTab", delegate { if (!create) Build(Page.Register); }, create);
            login.Margin = new Thickness(0, 0, 4, 0);
            register.Margin = new Thickness(4, 0, 0, 0);
            tabs.Children.Add(login); tabs.Children.Add(register);
            form.Children.Add(tabs);
            string name = T("本机用户名", "本機使用者名稱", "Local username");
            Label(form, name);
            string previous = username == null ? "" : username.Text;
            username = Input("AccountName", name, 32);
            username.Text = previous;
            form.Children.Add(username);
            string pass = T("密码", "密碼", "Password");
            Label(form, create ? T("密码 · 至少 8 位", "密碼 · 至少 8 個字元", "Password · 8 or more characters") : pass);
            password = Secret("AccountPassword", pass, 128);
            form.Children.Add(password);
            if (create) {
                string again = T("确认密码", "確認密碼", "Confirm password");
                Label(form, again);
                confirm = Secret("AccountConfirmPassword", again, 128);
                form.Children.Add(confirm);
                Label(form, T("选择头像", "選擇頭像", "Choose an avatar"));
                form.Children.Add(Avatars());
            }
            AddPrimary(form, Command(create ? T("创建本机账号", "建立本機帳號", "Create local account") :
                T("登录本机账号", "登入本機帳號", "Sign in locally"), "AccountSubmit", Submit, true));
        }

        void Submit()
        {
            string name = username.Text.Trim();
            if (name.Length == 0) { Error(T("请输入用户名。", "請輸入使用者名稱。", "Enter your username."), username); return; }
            if (password.Password.Length < 8) {
                Error(T("密码至少需要 8 位。", "密碼至少需要 8 個字元。", "Enter at least 8 characters."), password); return;
            }
            if (page == Page.Register && password.Password != confirm.Password) {
                confirm.Clear(); Error(T("两次输入的密码不一致。", "兩次輸入的密碼不一致。", "The passwords do not match."), confirm); return;
            }
            if (page == Page.Register) Run(T("正在创建账号…", "正在建立帳號…", "Creating account…"),
                token => Accounts.RegisterAsync(name, password.Password, avatar, token));
            else Run(T("正在登录…", "正在登入…", "Signing in…"),
                token => Accounts.LoginAsync(name, password.Password, token));
        }

        UniformGrid Avatars()
        {
            var choices = new UniformGrid { Columns = 6, Rows = 1, Margin = new Thickness(-2) };
            var names = new[] { T("小猫", "小貓", "Cat"), T("青蛙", "青蛙", "Frog"), T("小熊", "小熊", "Bear"),
                T("机器人", "機器人", "Robot"), T("兔子", "兔子", "Bunny"), T("小鸡", "小雞", "Chick") };
            Action update = delegate {
                for (int i = 0; i < choices.Children.Count; i++) {
                    var choice = (Button)choices.Children[i];
                    choice.Background = i == avatar ? DialogTheme.Purple : DialogTheme.Surface;
                    choice.Template = i == avatar ? ButtonChrome.Selected : ButtonChrome.Small;
                    AutomationProperties.SetItemStatus(choice, i == avatar ? UiLang.Pick("已选中", "Selected") : "");
                }
            };
            for (int i = 0; i < names.Length; i++) {
                int id = i;
                var option = Command(names[i], "AccountAvatar" + i, delegate { avatar = id; update(); });
                option.Content = Avatar(i, 32);
                option.ToolTip = names[i];
                option.Margin = new Thickness(2);
                option.Height = 50;
                option.Padding = new Thickness(2);
                choices.Children.Add(option);
            }
            update();
            return choices;
        }

        void Providers(Panel form)
        {
            string[] enabled = Accounts.Providers;
            bool available = enabled.Length > 0;
            string disabled = T("未启用", "未啟用", "Not enabled");
            var title = new DockPanel { Margin = new Thickness(0, 18, 0, 8) };
            title.Children.Add(Text(T("其他登录方式", "其他登入方式", "Other sign-in methods"), 12, true, DialogTheme.Soft));
            title.Children.Add(new Border { Background = DialogTheme.Line, Height = 1, Margin = new Thickness(9, 0, 9, 0) });
            if (!available) {
                var state = Text(T("云服务未启用", "雲端服務未啟用", "Cloud sign-in is off"), 12, false, DialogTheme.Muted);
                DockPanel.SetDock(state, Dock.Right); title.Children.Insert(0, state);
            }
            form.Children.Add(title);
            var row = new UniformGrid { Columns = 5, Margin = new Thickness(-2) };
            row.SizeChanged += delegate { row.Columns = row.ActualWidth < 365 ? 3 : 5; };
            foreach (var id in new[] { "google", "apple", "custom:wechat", "facebook", "phone" }) {
                var name = id == "google" ? "Google" : id == "apple" ? "Apple" : id == "custom:wechat" ? UiLang.Pick("微信", "WeChat") :
                    id == "facebook" ? "Facebook" : T("手机号", "手機號碼", "Phone");
                var option = Command(name, "AccountProvider." + id, delegate {
                    if (id == "phone") Build(Page.Phone);
                    else Run(T("请在浏览器完成登录…", "請在瀏覽器完成登入…", "Complete sign-in in your browser…"),
                        token => Accounts.SignInAsync(id, token));
                });
                option.FontSize = 12;
                option.Margin = new Thickness(2);
                option.Padding = new Thickness(3, 4, 3, 4);
                option.MinHeight = 32;
                option.IsEnabled = enabled.Contains(id);
                if (!option.IsEnabled) {
                    option.Cursor = Cursors.Arrow; option.ToolTip = disabled;
                    ToolTipService.SetShowOnDisabled(option, true);
                    AutomationProperties.SetItemStatus(option, disabled);
                }
                row.Children.Add(option);
            }
            form.Children.Add(row);
        }

        void PhoneForm(Panel form)
        {
            var back = Command(T("‹ 返回登录", "‹ 返回登入", "‹ Back to sign in"), "AccountBack", delegate { Build(Page.Login); });
            back.HorizontalAlignment = HorizontalAlignment.Left;
            form.Children.Add(back);
            string phoneLabel = T("手机号 · 含国际区号", "手機號碼 · 含國際區碼", "Phone number with country code");
            Label(form, phoneLabel);
            phone = Input("AccountPhone", phoneLabel, 16);
            phone.Text = sentTo ?? "+";
            form.Children.Add(phone);
            string codeLabel = T("短信验证码", "簡訊驗證碼", "Verification code");
            Label(form, codeLabel);
            var pair = new DockPanel();
            send = Command(T("发送验证码", "傳送驗證碼", "Send code"), "AccountSendCode", SendCode);
            send.Margin = new Thickness(8, 0, 0, 0);
            DockPanel.SetDock(send, Dock.Right); pair.Children.Add(send);
            code = Secret("AccountCode", codeLabel, 10);
            pair.Children.Add(code); form.Children.Add(pair);
            UpdateCountdown();
            AddPrimary(form, Command(T("验证并登录", "驗證並登入", "Verify and sign in"), "AccountVerify", delegate {
                if (phone.Text != sentTo) {
                    Error(T("请先获取此号码的验证码。", "請先取得此號碼的驗證碼。", "Request a code for this number first."), phone); return;
                }
                if (code.Password.Length == 0) {
                    Error(T("请输入验证码。", "請輸入驗證碼。", "Enter your code."), code); return;
                }
                Run(T("正在验证…", "正在驗證…", "Verifying…"), token => Accounts.VerifyAsync(phone.Text, code.Password, token));
            }, true));
        }

        void SendCode()
        {
            string number = phone.Text;
            if (!number.StartsWith("+", StringComparison.Ordinal) || number.Length < 8 || number[1] == '0' ||
                number.Skip(1).Any(c => c < '0' || c > '9')) {
                Error(T("请输入 +、国际区号和手机号，不要加空格。", "請輸入 +、國際區碼與手機號碼，不加空格。",
                    "Use +, country code and phone number without spaces."), phone);
                return;
            }
            Run(T("正在发送…", "正在傳送…", "Sending…"), async token => {
                await Accounts.SendCodeAsync(number, token);
                return null;
            }, delegate {
                sentTo = number;
                retryAt = DateTime.UtcNow.AddSeconds(60);
                UpdateCountdown();
                ShowMessage(T("验证码已发送。", "驗證碼已傳送。", "Code sent."), false);
                code.Clear(); code.Focus();
            });
        }

        void UpdateCountdown()
        {
            int seconds = (int)Math.Ceiling((retryAt - DateTime.UtcNow).TotalSeconds);
            send.IsEnabled = seconds <= 0;
            send.Content = seconds > 0 ? seconds + " s" : AutomationProperties.GetName(send);
            if (seconds > 0) countdown.Start(); else countdown.Stop();
        }

        void Profile(Panel form)
        {
            var session = Accounts.Current;
            bool guest = session == null || session.IsOffline;
            var row = new DockPanel { Margin = new Thickness(23, 19, 23, 19) };
            row.Children.Add(Avatar(session == null ? 0 : session.Avatar, 56));
            var identity = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var name = Text(DisplayName(session), 19, true);
            AutomationProperties.SetAutomationId(name, "AccountDisplayName");
            identity.Children.Add(name);
            identity.Children.Add(Text(Kind(session), 12, false, DialogTheme.Link));
            row.Children.Add(identity);
            body.Children.Add(new Border { Child = row, Background = DialogTheme.Selected, BorderBrush = DialogTheme.Ink,
                BorderThickness = new Thickness(0, 0, 0, 1) });
            var info = Text(guest ? T("此空间由本机用户共享。登录后，离线任务仍会保留在这里。", "這個空間由本機使用者共用。登入後，離線任務仍會保留在這裡。",
                "This workspace is shared on this PC. Your offline tasks stay here when you sign in.") : session.IsCloud ? session.Status :
                T("任务和清单保存在本机。退出后需重新登录。", "任務和清單儲存在本機。登出後需重新登入。",
                    "Tasks and lists stay on this PC.\nSign in again to open this workspace."));
            AutomationProperties.SetAutomationId(info, "AccountStorage");
            form.Children.Add(info);
            var action = guest ? SignInLabel : T("退出登录并切换账号", "登出並切換帳號", "Sign out and switch accounts");
            var change = Command(action, "AccountSwitch", delegate { DialogResult = true; }, true);
            change.Margin = new Thickness(0, 18, 0, 0);
            form.Children.Add(change);
            var back = Command(UiLang.Pick("返回", "Back"), "AccountClose", Close);
            back.Margin = new Thickness(0, 7, 0, 0); form.Children.Add(back);
        }

        void ClearSecrets()
        {
            foreach (var input in new[] { password, confirm, code }) if (input != null) input.Clear();
        }

        void ShowMessage(string text, bool busy)
        {
            status.Foreground = DialogTheme.Link;
            status.Text = text;
            cancel.Visibility = busy ? Visibility.Visible : Visibility.Collapsed;
            notice.Visibility = Visibility.Visible;
        }

        void Error(string text, Control input = null)
        {
            ShowMessage(text, false);
            status.Foreground = DialogTheme.Error;
            if (input != null) input.Focus();
        }

        void CancelRequest()
        {
            var request = pending;
            if (request == null) return;
            pending = null;
            request.Cancel();
            body.IsEnabled = true;
            notice.Visibility = Visibility.Collapsed;
        }

        async void Run(string progress, Func<CancellationToken, Task<AccountSession>> operation, Action sent = null)
        {
            if (pending != null) return;
            using (var request = new CancellationTokenSource()) {
                pending = request;
                body.IsEnabled = false;
                ShowMessage(progress, true);
                AccountSession result;
                try {
                    var work = operation(request.Token);
                    ClearSecrets();
                    result = await work;
                    if (pending != request) {
                        if (result != null && result.IsCloud) await result.Sync.CloseAsync(true);
                        return;
                    }
                } catch (OperationCanceledException) {
                    if (pending == request) notice.Visibility = Visibility.Collapsed;
                    return;
                } catch (Exception error) {
                    if (pending == request) Error(error is InvalidOperationException ? error.Message :
                        T("登录未完成，请重试。", "登入未完成，請重試。", "Sign-in failed. Try again."));
                    return;
                } finally {
                    if (pending == request) {
                        pending = null;
                        ClearSecrets();
                        body.IsEnabled = true;
                    }
                }
                if (sent != null) { sent(); return; }
                selected = result;
                DialogResult = true;
            }
        }

        static readonly string[] Colors = { "#BDA2FF", "#72E3BF", "#FFB068", "#84CFFF", "#FFA7C3", "#FFE56B" };
        static readonly string[] Faces = {
            ".#......#./.##....##./.#o####o#./.#oooooo#./#oooooooo#/#oo#oo#oo#/#oooooooo#/#o+o##o+o#/.#oooooo#./..######..",
            "..##..##../.#oo##oo#./.#o#oo#o#./.#oooooo#./#oooooooo#/#o#oooo#o#/#oo####oo#/#oooooooo#/.#oooooo#./..######..",
            ".##....##./#oo####oo#/#o#oooo#o#/.#oooooo#./#oooooooo#/#oo#oo#oo#/#ooo++ooo#/#ooo##ooo#/.#oooooo#./..######..",
            "....##..../....##..../..######../.#oooooo#./#o######o#/#o#o##o#o#/#o######o#/.#oooooo#./.#oo++oo#./..######..",
            "..##..##../.#oo##oo#./.#o+##+o#./.#o+##+o#./.#oooooo#./#oooooooo#/#oo#oo#oo#/#o+o##o+o#/.#oooooo#./..######..",
            "....##..../...#+#..../..######../.#oooooo#./#oooooooo#/#oo#oo#oo#/#ooo++ooo#/#ooo++ooo#/.#oooooo#./..######.."
        };
        static readonly DrawingImage[] Art = new DrawingImage[Faces.Length];

        internal static FrameworkElement Avatar(int id, int size)
        {
            if (id < 0 || id >= Faces.Length) id = 0;
            if (Art[id] == null) {
                var picture = new DrawingGroup();
                var dark = DialogTheme.Paint(Brand.Ink);
                var light = DialogTheme.Paint(Brand.Paper);
                var orange = DialogTheme.Paint("#FF8462");
                using (var ink = picture.Open()) {
                    ink.DrawRectangle(DialogTheme.Paint(Colors[id]), null, new Rect(0, 0, 12, 12));
                    string[] rows = Faces[id].Split('/');
                    for (int y = 0; y < rows.Length; y++) {
                        for (int x = 0; x < rows[y].Length; x++) {
                            char pixel = rows[y][x];
                            if (pixel != '.') ink.DrawRectangle(pixel == '#' ? dark : pixel == 'o' ? light : orange,
                                null, new Rect(x + 1, y + 1, 1, 1));
                        }
                    }
                }
                Art[id] = new DrawingImage(picture);
                Art[id].Freeze();
            }
            var image = new Image { Width = size, Height = size, Source = Art[id], IsHitTestVisible = false };
            RenderOptions.SetEdgeMode(image, EdgeMode.Aliased);
            return image;
        }
    }
}
