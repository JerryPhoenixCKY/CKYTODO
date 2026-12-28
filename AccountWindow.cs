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
        enum Page { Login, Register, Phone, Profile, EditAvatar }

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

        Action avatarSaved;
        internal static void ShowProfile(Window owner, Action onAvatarSaved)
        {
            if (new AccountWindow(owner) { avatarSaved = onAvatarSaved }.ShowDialog() == true) Accounts.Switch();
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
            Width = Math.Min(area.Width, (profile ? 462 : 528) * scale);
            MinWidth = Math.Min(area.Width, 336 * scale);
            MinHeight = Math.Min(area.Height, 265 * scale);
            MaxHeight = area.Height;
            WindowWorkArea.Track(this, size => {
                MinWidth = Math.Min(size.Width, 336 * scale);
                MaxWidth = Math.Min(size.Width, 690 * scale);
                MinHeight = Math.Min(size.Height, 265 * scale);
                MaxHeight = size.Height;
            });
            MaxWidth = Math.Min(area.Width, 690 * scale);
            SizeToContent = SizeToContent.Height;
            SizeChanged += delegate(object sender, SizeChangedEventArgs e) {
                if (!IsLoaded || SizeToContent != SizeToContent.Height || !e.HeightChanged ||
                    e.PreviousSize.Height == 0 || WindowState != WindowState.Normal) return;
                double y = Top + (e.PreviousSize.Height - e.NewSize.Height) * .5;
                var work = SystemParameters.WorkArea;
                if (work.Contains(Left + ActualWidth / 2, Top + e.PreviousSize.Height / 2))
                    y = Math.Max(work.Top, Math.Min(y, work.Bottom - ActualHeight));
                Top = y;
            };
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
                else if (page == Page.EditAvatar) Build(Page.Profile);
                else Close();
            };
            Closed += delegate { countdown.Stop(); CancelRequest(); ClearSecrets(); };
            Deactivated += delegate { if (maskPasswords != null) maskPasswords(); };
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
            if (click != null) button.Click += delegate { if (button.IsEnabled) click(); };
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

        const string UserIcon = "M5 2H11V8H5Z M2 15V11H4V10H12V11H14V15";
        const string LockIcon = "M3 7H13V14H3Z M5 7V3H6V2H10V3H11V7 M8 10V12";
        const string EyeIcon = "M1 8L4 4H12L15 8L12 12H4Z M7 7H9V9H7Z";
        const string DiceIcon = "M2 2H14V14H2Z M4 5H6 M7 8H9 M10 11H12";
        const string OfflineIcon = "M2 3H14V12H2Z M1 14H15 M6 7L8 9L11 6";

        static FrameworkElement Glyph(string path, Brush brush)
        {
            var icon = new System.Windows.Shapes.Path { Data = Geometry.Parse(path), Stroke = brush, StrokeThickness = 1.5,
                Width = 16, Height = 16, VerticalAlignment = VerticalAlignment.Center, IsHitTestVisible = false };
            return icon;
        }

        static Button Flat(string label, string id, Action action)
        {
            var button = Command(label, id, action);
            button.Template = ButtonChrome.Inline;
            button.Background = Brushes.Transparent;
            button.Foreground = DialogTheme.Link;
            button.BorderThickness = new Thickness(0);
            button.Padding = new Thickness(4);
            button.MinHeight = 28;
            return button;
        }

        static readonly ControlTemplate AccountInput = (ControlTemplate)XamlReader.Parse(@"
<ControlTemplate xmlns='http://schemas.microsoft.com/winfx/2006/xaml/presentation'
    xmlns:x='http://schemas.microsoft.com/winfx/2006/xaml' TargetType='Control'>
    <Border x:Name='Frame' Background='{TemplateBinding Background}' BorderBrush='{TemplateBinding BorderBrush}' BorderThickness='1'>
        <ScrollViewer x:Name='PART_ContentHost' Focusable='False'/>
    </Border>
    <ControlTemplate.Triggers>
        <Trigger Property='IsKeyboardFocused' Value='True'>
            <Setter TargetName='Frame' Property='BorderBrush' Value='{DynamicResource CKYTODO.Field.Link}'/>
            <Setter TargetName='Frame' Property='BorderThickness' Value='2'/>
        </Trigger>
    </ControlTemplate.Triggers>
</ControlTemplate>");

        static Grid Field(Control input, string icon, string hint)
        {
            var field = new Grid { MinHeight = 40 };
            var picture = Glyph(icon, DialogTheme.Link);
            picture.HorizontalAlignment = HorizontalAlignment.Left;
            picture.Margin = new Thickness(12, 0, 0, 0);
            input.Template = AccountInput;
            input.Padding = new Thickness(36, 4, input is PasswordBox ? 42 : 10, 4);
            field.Children.Add(input);
            field.Children.Add(picture);
            var prompt = Text(hint, 13, false, DialogTheme.Muted);
            prompt.Margin = new Thickness(42, 4, input.Padding.Right, 4);
            prompt.TextWrapping = TextWrapping.NoWrap;
            prompt.TextTrimming = TextTrimming.CharacterEllipsis;
            prompt.IsHitTestVisible = false;
            field.Children.Add(prompt);
            var box = input as TextBox;
            if (box != null) {
                box.TextChanged += delegate { prompt.Visibility = box.Text.Length == 0 ? Visibility.Visible : Visibility.Collapsed; };
                if (box.Text.Length > 0) prompt.Visibility = Visibility.Collapsed;
            } else {
                var secret = (PasswordBox)input;
                secret.PasswordChanged += delegate {
                    using (var value = secret.SecurePassword)
                        prompt.Visibility = value.Length == 0 ? Visibility.Visible : Visibility.Collapsed;
                };
            }
            return field;
        }

        readonly System.Collections.Generic.Dictionary<PasswordBox, TextBox> revealed =
            new System.Collections.Generic.Dictionary<PasswordBox, TextBox>();

        Grid PasswordField(PasswordBox secret, string hint)
        {
            var field = Field(secret, LockIcon, hint);
            string id = AutomationProperties.GetAutomationId(secret);
            var plain = Input(id + "Visible", AutomationProperties.GetName(secret), secret.MaxLength);
            plain.Template = AccountInput;
            plain.Padding = secret.Padding;
            plain.IsUndoEnabled = false;
            plain.Visibility = Visibility.Collapsed;
            plain.TextChanged += delegate { if (plain.Visibility == Visibility.Visible) secret.Password = plain.Text; };
            revealed.Add(secret, plain);
            field.Children.Insert(1, plain);

            var eye = Flat("", id + "Reveal", null);
            eye.Width = 34; eye.Margin = new Thickness(0, 4, 5, 4);
            eye.HorizontalAlignment = HorizontalAlignment.Right;
            Action<bool> show = visible => {
                string label = visible ? T("隐藏密码", "隱藏密碼", "Hide password") : T("显示密码", "顯示密碼", "Show password");
                AutomationProperties.SetName(eye, label);
                eye.ToolTip = label;
                eye.Content = Glyph(EyeIcon + (visible ? " M2 1L14 15" : ""), DialogTheme.Link);
                if (visible) plain.Text = secret.Password;
                secret.Visibility = visible ? Visibility.Collapsed : Visibility.Visible;
                plain.Visibility = visible ? Visibility.Visible : Visibility.Collapsed;
                if (!visible) plain.Clear();
            };
            show(false);
            maskPasswords += delegate { if (plain.Visibility == Visibility.Visible) show(false); };
            eye.Click += delegate {
                bool open = plain.Visibility != Visibility.Visible;
                show(open);
                if (open) { plain.Focus(); plain.CaretIndex = plain.Text.Length; }
                else secret.Focus();
            };
            secret.PasswordChanged += delegate {
                if (plain.Visibility == Visibility.Visible && plain.Text != secret.Password) plain.Text = secret.Password;
            };
            field.Children.Add(eye);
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
            button.MinHeight = 45;
            parent.Children.Add(button);
        }

        void Build(Page next)
        {
            if (pending != null) return;
            countdown.Stop();
            ClearSecrets();
            maskPasswords = null;
            revealed.Clear();
            password = confirm = code = null;
            page = next;
            notice.Visibility = Visibility.Collapsed;
            body.Children.Clear();
            scroll.ScrollToTop();
            FontFamily = cancel.FontFamily = Brand.Font;
            FontWeight = Brand.BodyWeight;
            Language = XmlLanguage.GetLanguage(UiLang.Culture.Name);
            cancel.Content = UiLang.Pick("取消", "Cancel");
            bool profile = page == Page.Profile || page == Page.EditAvatar;
            Title = (profile ? TitleLabel : SignInLabel) + " · CKYTODO";
            var form = new StackPanel { Margin = new Thickness(24, 18, 24, profile ? 22 : 12) };
            if (profile) Profile(form);
            else {
                Header();
                if (page == Page.Phone) PhoneForm(form);
                else { LocalForm(form); Providers(form); }
            }
            body.Children.Add(form);
            if (!profile) Footer();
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
            var art = new Image { Stretch = Stretch.Uniform,
                Source = new System.Windows.Media.Imaging.BitmapImage(new Uri("pack://application:,,,/CKYTODO;component/brand/account-sky.png")) };
            RenderOptions.SetBitmapScalingMode(art, BitmapScalingMode.NearestNeighbor);
            AutomationProperties.SetName(art, "CKYTODO");
            body.Children.Add(new Border { Child = art, BorderBrush = DialogTheme.Ink, BorderThickness = new Thickness(0, 0, 0, 2) });
        }

        void Footer()
        {
            var row = new DockPanel { Margin = new Thickness(19, 10, 20, 12), LastChildFill = false };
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
            if (page != Page.Phone) {
                var offline = Flat(T("进入离线空间", "進入離線空間", "Offline workspace"), "AccountOffline",
                    delegate { Run(T("正在打开…", "正在開啟…", "Opening…"), token => Task.FromResult(Accounts.Offline())); });
                var link = new DockPanel();
                link.Children.Add(Glyph(OfflineIcon, DialogTheme.Link));
                var caption = Text(AutomationProperties.GetName(offline), 13, true, DialogTheme.Link);
                caption.Margin = new Thickness(8, 0, 0, 0);
                link.Children.Add(caption);
                offline.Content = link;
                row.Children.Add(offline);
            }
            body.Children.Add(new Border { Child = row, Background = DialogTheme.Lavender,
                BorderBrush = DialogTheme.Line, BorderThickness = new Thickness(0, 1, 0, 0) });
        }

        void LocalForm(Panel form)
        {
            bool create = page == Page.Register;
            var tabs = new UniformGrid { Rows = 1, Columns = 2 };
            var login = Command(T("本机登录", "本機登入", "Local sign in"), "AccountLoginTab", delegate { if (create) Build(Page.Login); }, !create);
            var register = Command(T("注册本机账号", "註冊本機帳號", "Register"), "AccountRegisterTab", delegate { if (!create) Build(Page.Register); }, create);
            foreach (var tab in new[] { login, register }) {
                tab.MinHeight = 36;
                tab.Padding = new Thickness(4);
                tab.FontSize = 14;
                if (tab == (create ? register : login)) AutomationProperties.SetItemStatus(tab, UiLang.Pick("已选中", "Selected"));
                else {
                    tab.Template = ButtonChrome.Inline;
                    tab.BorderThickness = new Thickness(0);
                    tab.Foreground = DialogTheme.Muted;
                    tab.Background = Brushes.Transparent;
                }
                tabs.Children.Add(tab);
            }
            form.Children.Add(new Border { Child = tabs, Background = DialogTheme.Lavender, Padding = new Thickness(2),
                BorderBrush = DialogTheme.Line, BorderThickness = new Thickness(1) });
            if (create) form.Children.Add(Avatars());
            string name = T("用户名", "使用者名稱", "Username");
            Label(form, name);
            string previous = username == null ? "" : username.Text;
            username = Input("AccountName", name, 32);
            username.Text = previous;
            form.Children.Add(Field(username, UserIcon, T("输入用户名", "輸入使用者名稱", "Enter your username")));
            string pass = T("密码", "密碼", "Password");
            Label(form, pass);
            password = Secret("AccountPassword", pass, 128);
            form.Children.Add(PasswordField(password, create ? T("8–128 个字符", "8–128 個字元", "8–128 characters") :
                T("输入密码", "輸入密碼", "Enter your password")));
            if (create) {
                string again = T("确认密码", "確認密碼", "Confirm password");
                Label(form, again);
                confirm = Secret("AccountConfirmPassword", again, 128);
                form.Children.Add(PasswordField(confirm, T("再次输入密码", "再次輸入密碼", "Repeat your password")));
            }
            var submit = Command(create ? T("创建本机账号", "建立本機帳號", "Create local account") :
                T("登录", "登入", "Sign in"), "AccountSubmit", Submit, true);
            var action = new StackPanel { Orientation = Orientation.Horizontal };
            var title = Text(AutomationProperties.GetName(submit), 15, true, DialogTheme.OnAccent);
            title.Margin = new Thickness(0, 0, 10, 0);
            action.Children.Add(title);
            action.Children.Add(Glyph("M1 8H14 M8 2L14 8L8 14", DialogTheme.OnAccent));
            submit.Content = action;
            submit.Template = ButtonChrome.Primary;
            AddPrimary(form, submit);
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

        static readonly Random RandomAvatar = new Random();
        FrameworkElement Avatars(Image profile = null)
        {
            const int size = AccountArt.PageSize, count = AccountArt.Count / size;
            var groups = new[] { T("经典伙伴", "經典夥伴", "Classics"), T("动物乐园", "動物樂園", "Animals"),
                T("点心时间", "點心時間", "Snacks"), T("奇幻星球", "奇幻星球", "Fantasy") };
            var panel = new StackPanel { Margin = new Thickness(0, profile == null ? 12 : 0, 0, 0) };
            AutomationProperties.SetName(panel, T("选择头像", "選擇頭像", "Choose an avatar"));
            var row = new DockPanel { Margin = new Thickness(0, 0, 0, 5) };
            var choices = new UniformGrid { Columns = size, Rows = 1, Margin = new Thickness(-2, 0, -2, 0) };
            var faces = new Image[size];
            var badges = new Border[size];
            var selected = AccountArt.Image(avatar, 24);
            selected.Margin = new Thickness(0, 0, 7, 0);
            var chosenName = Text("", 12, true, DialogTheme.Link);
            chosenName.Margin = new Thickness(0, 0, 7, 0);
            chosenName.TextWrapping = TextWrapping.NoWrap;
            chosenName.TextTrimming = TextTrimming.CharacterEllipsis;
            var label = Text("", 13, true);
            var number = Text("", 12, true, DialogTheme.Link);
            number.Margin = new Thickness(7, 0, 7, 0);
            var actions = new StackPanel { Orientation = Orientation.Horizontal };
            int group = avatar / size;
            Action refresh = delegate {
                selected.Source = AccountArt.Bitmap(avatar);
                chosenName.Text = AccountArt.Name(avatar);
                if (profile != null) profile.Source = selected.Source;
                label.Text = groups[group];
                number.Text = (group + 1) + " / " + count;
                for (int i = 0; i < size; i++) {
                    int id = group * size + i;
                    var choice = (Button)choices.Children[i];
                    var name = AccountArt.Name(id);
                    faces[i].Source = AccountArt.Bitmap(id);
                    badges[i].Visibility = id == avatar ? Visibility.Visible : Visibility.Hidden;
                    choice.ToolTip = name;
                    choice.Background = id == avatar ? DialogTheme.Purple : DialogTheme.Surface;
                    choice.Template = id == avatar ? ButtonChrome.Command : ButtonChrome.Small;
                    AutomationProperties.SetAutomationId(choice, "AccountAvatar" + id);
                    AutomationProperties.SetName(choice, name);
                    AutomationProperties.SetItemStatus(choice, id == avatar ? UiLang.Pick("已选中", "Selected") : "");
                }
            };
            for (int i = 0; i < size; i++) {
                int index = i;
                var option = Command("", "", delegate { avatar = group * size + index; refresh(); });
                var tile = new Grid();
                faces[i] = AccountArt.Image(i, 48);
                badges[i] = new Border {
                    Background = DialogTheme.Paint("#CEFF77"), BorderBrush = DialogTheme.Paint("#2E184B"),
                    BorderThickness = new Thickness(1), Margin = new Thickness(0, 0, -3, -3),
                    HorizontalAlignment = HorizontalAlignment.Right, VerticalAlignment = VerticalAlignment.Bottom,
                    Child = new System.Windows.Shapes.Path { Data = Geometry.Parse("M2 6L5 9L11 2"), StrokeThickness = 2,
                        Stroke = DialogTheme.Paint("#2E184B"), Width = 13, Height = 12 }
                };
                tile.Children.Add(faces[i]); tile.Children.Add(badges[i]);
                option.Content = tile;
                option.HorizontalContentAlignment = HorizontalAlignment.Stretch;
                option.VerticalContentAlignment = VerticalAlignment.Stretch;
                option.Margin = new Thickness(2, 0, 2, 0);
                option.Height = 64;
                option.Padding = new Thickness(4);
                choices.Children.Add(option);
            }
            choices.SizeChanged += delegate {
                int side = Math.Max(18, Math.Min(48, (int)choices.ActualWidth / size - 18));
                for (int i = 0; i < size; i++) {
                    faces[i].Width = faces[i].Height = side;
                    ((Button)choices.Children[i]).Height = side + 16;
                }
                chosenName.Visibility = choices.ActualWidth < 356 ? Visibility.Collapsed : Visibility.Visible;
            };
            var dice = Flat(T("随机头像", "隨機頭像", "Random avatar"), "AccountAvatarRandom", delegate {
                avatar = (avatar + RandomAvatar.Next(1, AccountArt.Count)) % AccountArt.Count;
                group = avatar / size;
                refresh();
            });
            dice.Content = Glyph(DiceIcon, DialogTheme.Link);
            dice.Margin = new Thickness(0, 0, 5, 0);
            var prev = Command(T("上一组", "上一組", "Previous set"), "AccountAvatarPrevious",
                delegate { group = (group + count - 1) % count; refresh(); });
            var next = Command(T("下一组", "下一組", "Next set"), "AccountAvatarNext",
                delegate { group = (group + 1) % count; refresh(); });
            prev.Content = Glyph("M10 3L5 8L10 13", DialogTheme.Ink);
            next.Content = Glyph("M6 3L11 8L6 13", DialogTheme.Ink);
            foreach (var button in new[] { dice, prev, next }) {
                button.MinHeight = 28; button.Width = 29; button.Padding = new Thickness(2);
                button.ToolTip = AutomationProperties.GetName(button);
            }
            actions.Children.Add(prev); actions.Children.Add(label);
            label.Margin = new Thickness(7, 0, 0, 0);
            actions.Children.Add(number); actions.Children.Add(next);
            DockPanel.SetDock(actions, Dock.Right); row.Children.Add(actions);
            if (profile == null) row.Children.Add(selected);
            row.LastChildFill = false;
            row.Children.Add(chosenName);
            row.Children.Add(dice);
            panel.Children.Add(row); panel.Children.Add(choices);
            refresh();
            return panel;
        }

        void Providers(Panel form)
        {
            string[] enabled = Accounts.Providers;
            bool available = enabled.Length > 0;
            string disabled = T("未启用", "未啟用", "Not enabled");
            var row = new UniformGrid { Columns = 5, Margin = new Thickness(-2, 5, -2, 0) };
            string caption = T("其他登录方式", "其他登入方式", "Other sign-in options");
            if (!available) {
                row.Visibility = Visibility.Collapsed;
                var toggle = Flat(caption + " · " + disabled, "AccountProvidersToggle", null);
                toggle.Margin = new Thickness(0, 10, 0, 0);
                var line = new StackPanel { Orientation = Orientation.Horizontal };
                line.Children.Add(Text(AutomationProperties.GetName(toggle), 12, false, DialogTheme.Muted));
                var arrow = Glyph("M3 6L8 11L13 6", DialogTheme.Muted);
                arrow.Margin = new Thickness(6, 0, 0, 0);
                arrow.RenderTransformOrigin = new Point(.5, .5);
                line.Children.Add(arrow);
                toggle.Content = line;
                toggle.Click += delegate {
                    bool open = row.Visibility == Visibility.Collapsed;
                    row.Visibility = open ? Visibility.Visible : Visibility.Collapsed;
                    arrow.RenderTransform = new RotateTransform(open ? 180 : 0);
                    AutomationProperties.SetItemStatus(toggle, open ? T("已展开", "已展開", "Expanded") : T("已收起", "已收合", "Collapsed"));
                };
                form.Children.Add(toggle);
            } else Label(form, caption);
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
            var picture = AccountArt.Image(session == null ? 0 : session.Avatar, 72);
            row.Children.Add(new Border { Child = picture, BorderBrush = DialogTheme.Ink, BorderThickness = new Thickness(2),
                VerticalAlignment = VerticalAlignment.Center });
            if (page != Page.EditAvatar && session != null) {
                var edit = Command(T("更换头像", "更換頭像", "Change avatar"), "AccountChangeAvatar", delegate { Build(Page.EditAvatar); });
                edit.VerticalAlignment = VerticalAlignment.Center;
                edit.Margin = new Thickness(7, 0, 0, 0);
                DockPanel.SetDock(edit, Dock.Right); row.Children.Add(edit);
            }
            var identity = new StackPanel { Margin = new Thickness(16, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center };
            var name = Text(DisplayName(session), 19, true);
            AutomationProperties.SetAutomationId(name, "AccountDisplayName");
            identity.Children.Add(name);
            identity.Children.Add(Text(Kind(session), 12, false, DialogTheme.Link));
            row.Children.Add(identity);
            body.Children.Add(new Border { Child = row, Background = DialogTheme.Selected, BorderBrush = DialogTheme.Ink,
                BorderThickness = new Thickness(0, 0, 0, 1) });
            if (page == Page.EditAvatar && session != null) {
                avatar = session.Avatar;
                form.Children.Add(Avatars(picture));
                var controls = new UniformGrid { Rows = 1, Columns = 2, Margin = new Thickness(0, 18, 0, 0) };
                var undo = Command(UiLang.Pick("取消", "Cancel"), "AccountCancelAvatar", delegate { Build(Page.Profile); });
                var save = Command(T("保存头像", "儲存頭像", "Save avatar"), "AccountSaveAvatar", delegate {
                    try {
                        session.SaveAvatar(avatar);
                    } catch (Exception error) {
                        if (!(error is System.IO.IOException || error is UnauthorizedAccessException)) throw;
                        Error(T("无法保存头像，请检查存储空间和写入权限。", "無法儲存頭像，請檢查儲存空間和寫入權限。",
                            "Cannot save avatar. Check free space and write access."));
                        return;
                    }
                    if (avatarSaved != null) avatarSaved();
                    Build(Page.Profile);
                }, true);
                undo.Margin = new Thickness(0, 0, 4, 0); save.Margin = new Thickness(4, 0, 0, 0);
                controls.Children.Add(undo); controls.Children.Add(save);
                form.Children.Add(controls);
                return;
            }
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

        Action maskPasswords;
        void ClearSecrets()
        {
            if (maskPasswords != null) maskPasswords();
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
            var secret = input as PasswordBox;
            if (secret != null && revealed.ContainsKey(secret) && revealed[secret].IsVisible) input = revealed[secret];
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
    }
}
