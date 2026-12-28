using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;

namespace Dayfold
{
    internal sealed class AccountSession
    {
        public readonly string Name, DirectoryPath;
        public int Avatar;
        public readonly bool IsOffline;
        internal readonly AccountSync Sync;
        public bool IsCloud { get { return Sync != null; } }
        public string Status {
            get {
                if (IsCloud) return Sync.Status;
                if (IsOffline) return UiLang.Pick("离线空间 · 本机共享", "Offline workspace · Shared on this PC");
                return UiLang.Pick("本机账号 · 数据保存在此电脑", "Local account · Saved on this PC");
            }
        }

        internal AccountSession(string directory, string name, int avatar, bool offline = false, AccountSync sync = null)
        {
            DirectoryPath = directory; Name = name; Avatar = avatar; IsOffline = offline; Sync = sync;
            var file = Path.Combine(directory, "avatar.txt");
            try {
                if (!File.Exists(file) || new FileInfo(file).Length > 2) return;
                var text = File.ReadAllText(file);
                int saved;
                if (int.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out saved) &&
                    AccountArt.Valid(saved) && text == saved.ToString(CultureInfo.InvariantCulture)) Avatar = saved;
            } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        internal void SaveAvatar(int id)
        {
            if (!AccountArt.Valid(id)) throw new ArgumentOutOfRangeException("id");
            if (id == Avatar) return;
            Directory.CreateDirectory(DirectoryPath);
            Accounts.AtomicText(Path.Combine(DirectoryPath, "avatar.txt"), id.ToString(CultureInfo.InvariantCulture));
            Avatar = id;
        }
    }

    internal static class Accounts
    {
        sealed class Settings
        {
            public string url { get; set; }
            public string publishableKey { get; set; }
            public string[] providers { get; set; }
        }

        static string root, legacy, project, device;
        static AccountApi api;
        static string[] enabled = new string[0];
        internal static string[] Providers { get { return (string[])enabled.Clone(); } }
        internal static AccountSession Current { get; private set; }
        internal static Action SwitchRequested;
        internal static void Switch() { if (SwitchRequested != null) SwitchRequested(); }

        internal static void Initialize(string localAppData)
        {
            legacy = Path.Combine(localAppData, "Dayfold");
            root = Path.Combine(localAppData, "CKYTODO", "Accounts");
            device = Path.Combine(root, "device.txt");
            enabled = new string[0]; api = null;
            string culture = CultureInfo.CurrentUICulture.Name;
            UiLang.Select(culture == "zh-TW" || culture == "zh-HK" || culture == "zh-MO" ? UiLang.Hant :
                culture.StartsWith("zh", StringComparison.OrdinalIgnoreCase) ? "zh" : "en");
            try {
                if (File.Exists(device) && new FileInfo(device).Length <= 64)
                    UiLang.Select(File.ReadAllLines(device)[0]);
            } catch (Exception) { /* Only a language preference. */ }
            try {
                using (var reader = new StreamReader(typeof(Accounts).Assembly.GetManifestResourceStream("accounts.json"))) {
                    var cfg = new JavaScriptSerializer().Deserialize<Settings>(reader.ReadToEnd());
                    if (cfg.providers == null || cfg.providers.Length == 0) return;
                    var candidate = new AccountApi(cfg.url, cfg.publishableKey);
                    project = LocalAccount.Digest(new Uri(cfg.url).GetLeftPart(UriPartial.Authority));
                    enabled = new[] { "google", "apple", "custom:wechat", "facebook", "phone" }.Intersect(cfg.providers).ToArray();
                    api = candidate;
                }
            } catch (Exception) { enabled = new string[0]; api = null; }
        }

        // Store only language and whether the unprotected legacy space may start in the background.
        internal static bool AllowOfflineStartup()
        {
            if (!File.Exists(device)) return !Directory.Exists(root) && File.Exists(Path.Combine(legacy, "planner.xml"));
            try { return new FileInfo(device).Length <= 64 && File.ReadAllLines(device).Skip(1).FirstOrDefault() == "offline"; }
            catch (Exception) { return false; }
        }

        internal static void Select(AccountSession session)
        {
            Current = session;
            try {
                Directory.CreateDirectory(root);
                AtomicText(device, UiLang.Code + "\n" + (session != null && session.IsOffline ? "offline" : "locked"));
            } catch (IOException) { } catch (UnauthorizedAccessException) { }
        }

        internal static void AtomicText(string path, string content)
        {
            string temp = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try {
                File.WriteAllText(temp, content, new UTF8Encoding(false));
                if (File.Exists(path)) File.Replace(temp, path, null);
                else File.Move(temp, path);
            } finally { if (File.Exists(temp)) File.Delete(temp); }
        }

        internal static AccountSession Offline()
        {
            return new AccountSession(legacy, UiLang.Pick("离线空间", "Offline workspace"), 0, true);
        }

        internal static Task<AccountSession> RegisterAsync(string name, string password, int avatar, CancellationToken token)
        {
            return LocalAccount.OpenAsync(root, name, password, avatar, token);
        }

        internal static Task<AccountSession> LoginAsync(string name, string password, CancellationToken token)
        {
            return LocalAccount.OpenAsync(root, name, password, null, token);
        }

        static AccountApi Service(string provider)
        {
            if (api == null || !enabled.Contains(provider))
                throw new InvalidOperationException(UiLang.Pick("此登录方式尚未启用。", "This sign-in method is not enabled."));
            return api;
        }

        internal static async Task<AccountSession> SignInAsync(string provider, CancellationToken token)
        {
            var user = await Service(provider).SignInAsync(provider, token);
            return await CloudAsync(user, token);
        }

        internal static Task SendCodeAsync(string phone, CancellationToken token)
        {
            return Service("phone").SendCodeAsync(phone, token);
        }

        internal static async Task<AccountSession> VerifyAsync(string phone, string code, CancellationToken token)
        {
            var user = await Service("phone").VerifyAsync(phone, code, token);
            return await CloudAsync(user, token);
        }

        static async Task<AccountSession> CloudAsync(CloudUser user, CancellationToken token)
        {
            string id = Guid.ParseExact(user.Id, "D").ToString("N");
            string path = Path.Combine(root, "cloud", project, id);
            var sync = new AccountSync(new Store(path), api, user);
            Exception failure;
            try {
                await sync.OpenAsync(token);
                token.ThrowIfCancellationRequested();
                return new AccountSession(path, user.Name, Convert.ToInt32(id.Substring(0, 2), 16) % 6, false, sync);
            } catch (Exception error) { failure = error; }
            await sync.CloseAsync(true);
            System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(failure).Throw();
            throw new InvalidOperationException();
        }
    }

    internal static class LocalAccount
    {
        const int Iterations = 600000;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        static readonly SemaphoreSlim gate = new SemaphoreSlim(1, 1);

        sealed class Profile
        {
            public int Version { get; set; }
            public string Id { get; set; }
            public string Name { get; set; }
            public int Avatar { get; set; }
            public string Salt { get; set; }
            public string Hash { get; set; }
        }

        internal static string Digest(string input)
        {
            using (var sha = SHA256.Create())
                return BitConverter.ToString(sha.ComputeHash(Utf8.GetBytes(input))).Replace("-", "").ToLowerInvariant();
        }

        static string Key(string name)
        {
            return Digest(name.Normalize(NormalizationForm.FormKC).Trim().ToUpperInvariant());
        }

        [DllImport("bcrypt.dll", CharSet = CharSet.Unicode, ExactSpelling = true)]
        static extern int BCryptOpenAlgorithmProvider(out IntPtr handle, string algorithm, string implementation, uint flags);
        [DllImport("bcrypt.dll")]
        static extern int BCryptDeriveKeyPBKDF2(IntPtr provider, byte[] secret, int length, byte[] salt, int saltLength,
            ulong iterations, [Out] byte[] key, int keyLength, uint flags);
        [DllImport("bcrypt.dll")]
        static extern int BCryptCloseAlgorithmProvider(IntPtr handle, uint flags);

        // Windows CNG performs the same PBKDF2-HMAC-SHA256 as CommonCrypto on macOS.
        static byte[] Derive(string password, byte[] salt)
        {
            var bytes = Utf8.GetBytes(password);
            IntPtr provider = IntPtr.Zero;
            const uint hmac = 0x00000008;
            try {
                var key = new byte[32];
                if (BCryptOpenAlgorithmProvider(out provider, "SHA256", null, hmac) != 0 ||
                    BCryptDeriveKeyPBKDF2(provider, bytes, bytes.Length, salt, salt.Length, Iterations, key, key.Length, 0) != 0)
                    throw new CryptographicException();
                return key;
            } finally {
                Array.Clear(bytes, 0, bytes.Length);
                if (provider != IntPtr.Zero) BCryptCloseAlgorithmProvider(provider, 0);
            }
        }

        static bool Matches(byte[] supplied, byte[] saved)
        {
            if (saved.Length != 32) return false;
            int diff = 0;
            for (int i = 0; i < 32; i++) diff |= saved[i] ^ supplied[i];
            return diff == 0;
        }

        internal static async Task<AccountSession> OpenAsync(string root, string input, string password, int? avatar, CancellationToken token)
        {
            string name = (input ?? "").Trim();
            if (name.Length == 0 || name.Length > 32 || name.Any(c => Char.IsControl(c) ||
                Char.GetUnicodeCategory(c) == UnicodeCategory.Format) || (avatar.HasValue && !AccountArt.Valid(avatar.Value)))
                throw new InvalidOperationException(UiLang.Pick("用户名应为 1 到 32 个可见字符。", "Enter a username of 1 to 32 visible characters."));
            if (String.IsNullOrWhiteSpace(password) || password.Length < 8 || password.Length > 128)
                throw new InvalidOperationException(UiLang.Pick("密码应为 8 到 128 个字符。", "Use 8 to 128 characters for the password."));
            await gate.WaitAsync(token).ConfigureAwait(false);
            try {
                return await Task.Run(() => {
                    string folder = Path.Combine(root, "local");
                    string key = Key(name);
                    string path = Path.Combine(folder, key + ".json");
                    var json = new JavaScriptSerializer { MaxJsonLength = 2048, RecursionLimit = 4 };
                    var profile = new Profile();
                    var salt = new byte[16];
                    if (avatar.HasValue) {
                        if (File.Exists(path)) throw new InvalidOperationException(UiLang.Pick("此用户名已注册，请登录或换一个名字。", "Username taken. Sign in or choose another name."));
                        using (var random = RandomNumberGenerator.Create()) random.GetBytes(salt);
                        profile.Version = 1;
                        profile.Name = name; profile.Avatar = avatar.Value;
                        profile.Id = Guid.NewGuid().ToString("N");
                        profile.Salt = Convert.ToBase64String(salt);
                        var derived = Derive(password, salt);
                        try { profile.Hash = Convert.ToBase64String(derived); }
                        finally { Array.Clear(derived, 0, derived.Length); }
                        token.ThrowIfCancellationRequested();
                        Directory.CreateDirectory(folder);
                        // A concurrent registration must never replace another user's verifier.
                        string tmp = Path.Combine(folder, profile.Id + ".tmp");
                        try {
                            File.WriteAllText(tmp, json.Serialize(profile), Utf8);
                            File.Move(tmp, path);
                        } finally { if (File.Exists(tmp)) File.Delete(tmp); }
                    } else {
                        bool found = File.Exists(path);
                        if (found) {
                            if (new FileInfo(path).Length > 4096) throw new InvalidDataException();
                            profile = json.Deserialize<Profile>(File.ReadAllText(path, Utf8));
                            Guid id;
                            if (profile == null || profile.Version != 1 || !Guid.TryParseExact(profile.Id,"N",out id) ||
                                profile.Name == null || Key(profile.Name) != key || !AccountArt.Valid(profile.Avatar))
                                throw new InvalidDataException();
                            salt = Convert.FromBase64String(profile.Salt);
                            if (salt.Length != 16) throw new InvalidDataException();
                        }
                        var derived = Derive(password, salt);
                        try {
                            token.ThrowIfCancellationRequested();
                            if (!found || !Matches(derived, Convert.FromBase64String(profile.Hash)))
                                throw new InvalidOperationException(UiLang.Pick("用户名或密码不正确。", "Incorrect username or password."));
                        } finally { Array.Clear(derived, 0, derived.Length); }
                    }
                    return new AccountSession(Path.Combine(folder, profile.Id), profile.Name, profile.Avatar);
                }, token).ConfigureAwait(false);
            } catch (OperationCanceledException) { throw; }
            catch (InvalidOperationException) { throw; }
            catch (Exception) {
                throw new InvalidOperationException(UiLang.Pick("无法访问本机账号，请检查账号文件和目录权限。", "Could not access this local profile. Check the account files and permissions."));
            } finally { gate.Release(); }
        }
    }
}
