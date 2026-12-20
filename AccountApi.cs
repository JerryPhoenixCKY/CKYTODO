using System;
using System.Diagnostics;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Net.Sockets;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using JsonMap = System.Collections.Generic.Dictionary<string, object>;

namespace Dayfold
{
    internal sealed class CloudUser
    {
        public string Id, Name, AvatarUrl, AccessToken, RefreshToken;
        public DateTime ExpiresAt;
    }

    internal sealed class CloudSnapshot
    {
        public long Revision;
        public string Xml;
    }

    internal sealed class AccountApi
    {
        const int MaxXml = 8 * 1024 * 1024;
        static readonly UTF8Encoding Utf8 = new UTF8Encoding(false, true);
        static readonly HttpClient Client = new HttpClient(new HttpClientHandler {
            AllowAutoRedirect = false, UseCookies = false, UseDefaultCredentials = false
        }) { Timeout = Timeout.InfiniteTimeSpan };

        readonly HttpClient client;
        readonly Action<Uri> launch;
        readonly string origin, publicKey;

        internal AccountApi(string url, string publishableKey)
            : this(url, publishableKey, Client, OpenBrowser) { }

        AccountApi(string url, string publishableKey, HttpClient client, Action<Uri> launch)
        {
            Uri root;
            if (url == null || url.Length > 512 || !Regex.IsMatch(url, @"\Ahttps://[a-zA-Z0-9.-]+(?::443)?/?\z") ||
                !Uri.TryCreate(url, UriKind.Absolute, out root) || root.HostNameType != UriHostNameType.Dns ||
                root.IsLoopback || !DnsName(root.Host) || !PublicKey(publishableKey))
                throw new InvalidOperationException(UiLang.Pick("请检查云端项目地址和公开密钥。", "Check the project URL and publishable key."));
            origin = root.GetLeftPart(UriPartial.Authority);
            publicKey = publishableKey;
            this.client = client;
            this.launch = launch;
        }

        static bool DnsName(string host)
        {
            string[] labels = host.Split('.');
            return host.Length <= 253 && labels.Length >= 2 &&
                labels.All(s => s.Length > 0 && s.Length <= 63 && s[0] != '-' && s[s.Length - 1] != '-') &&
                Regex.IsMatch(labels.Last(), @"\A[a-zA-Z][a-zA-Z0-9-]*\z");
        }

        static JavaScriptSerializer Json()
        {
            return new JavaScriptSerializer { RecursionLimit = 24, MaxJsonLength = 6 * MaxXml + 4096 };
        }

        static bool PublicKey(string key)
        {
            if (String.IsNullOrEmpty(key) || key.Length > 4096) return false;
            if (Regex.IsMatch(key, @"\Asb_publishable_[a-zA-Z0-9_-]{10,}\z")) return true;
            // A legacy anon JWT may also be used as a project key. This check
            // rejects server-side roles; it never authenticates a user.
            if (!Regex.IsMatch(key, @"\AeyJ[a-zA-Z0-9_-]+\.[a-zA-Z0-9_-]+\.[a-zA-Z0-9_-]+\z")) return false;
            try {
                string payload = key.Split('.')[1].Replace('-', '+').Replace('_', '/');
                payload += new string('=', (4 - payload.Length % 4) % 4);
                return Field(Json().DeserializeObject(Utf8.GetString(Convert.FromBase64String(payload))), "role") == "anon";
            } catch (Exception) { return false; }
        }

        static string Field(object json, string name)
        {
            object value;
            var obj = json as JsonMap;
            return obj != null && obj.TryGetValue(name, out value) ? value as string : null;
        }

        static long Number(object value)
        {
            if (value is int) return (int)value;
            if (value is long) return (long)value;
            throw Invalid();
        }

        static InvalidOperationException Invalid()
        {
            return new InvalidOperationException(UiLang.Pick("账号或云端数据无效，请重试。", "Invalid account or cloud data. Please retry."));
        }

        static string Token(string value)
        {
            if (String.IsNullOrEmpty(value) || value.Length > 16384 || !Regex.IsMatch(value, @"\A[a-zA-Z0-9._~+-]+={0,2}\z")) throw Invalid();
            return value;
        }

        static string Phone(string raw)
        {
            var phone = (raw ?? "").Trim().Replace(" ", "").Replace("-", "");
            if (!Regex.IsMatch(phone, @"\A\+[1-9][0-9]{6,14}\z"))
                throw new InvalidOperationException(UiLang.Pick("请输入含国家或地区代码的手机号。", "Enter a phone number including its country code."));
            return phone;
        }

        public async Task SendCodeAsync(string phone, CancellationToken token)
        {
            await Request("/auth/v1/otp", new { phone = Phone(phone), channel = "sms", create_user = true }, null, token).ConfigureAwait(false);
        }

        public Task<CloudUser> VerifyAsync(string phone, string code, CancellationToken token)
        {
            if (!Regex.IsMatch(code ?? "", @"\A[0-9]{4,10}\z"))
                throw new InvalidOperationException(UiLang.Pick("请输入短信验证码。", "Enter the SMS verification code."));
            return Authenticate("/auth/v1/verify", new { phone = Phone(phone), token = code, type = "sms" }, token);
        }

        public Task<CloudUser> RefreshAsync(string refreshToken, CancellationToken token)
        {
            return Authenticate("/auth/v1/token?grant_type=refresh_token", new { refresh_token = Token(refreshToken) }, token);
        }

        public async Task LogoutAsync(string accessToken, CancellationToken token)
        {
            await Request("/auth/v1/logout?scope=local", new { }, Token(accessToken), token).ConfigureAwait(false);
        }

        async Task<CloudUser> Authenticate(string path, object body, CancellationToken token)
        {
            var issued = await Request(path, body, null, token).ConfigureAwait(false) as JsonMap;
            string access = Token(Field(issued, "access_token")), refresh = Token(Field(issued, "refresh_token"));
            object lifetime, claimed;
            long seconds = issued.TryGetValue("expires_in", out lifetime) ? Number(lifetime) : 3600;
            if (seconds <= 0 || seconds > 604800) throw Invalid();
            var expires = DateTime.UtcNow.AddSeconds(seconds);
            var verified = await Request("/auth/v1/user", null, access, token).ConfigureAwait(false) as JsonMap;
            Guid id, candidate;
            object anonymous;
            string uid = Field(verified, "id");
            if (uid == null || uid.Length != 36 || !Guid.TryParseExact(uid, "D", out id) || id == Guid.Empty ||
                (verified.TryGetValue("is_anonymous", out anonymous) && !Object.Equals(anonymous, false)) ||
                (issued.TryGetValue("user", out claimed) && (!Guid.TryParseExact(Field(claimed, "id"), "D", out candidate) || candidate != id)))
                throw Invalid();
            object metadata;
            verified.TryGetValue("user_metadata", out metadata);
            var name = new[] { "full_name", "name", "preferred_username", "user_name", "nickname" }
                .Select(k => (Field(metadata, k) ?? "").Trim())
                .FirstOrDefault(n => n.Length > 0 && n.Length <= 64 && !Regex.IsMatch(n, @"[\p{Cc}\p{Cf}\p{Zl}\p{Zp}]"));
            string avatar = Field(metadata, "avatar_url") ?? Field(metadata, "picture");
            Uri picture;
            if (String.IsNullOrEmpty(avatar) || avatar.Length > 2048 || !Uri.TryCreate(avatar, UriKind.Absolute, out picture) ||
                picture.Scheme != "https" || picture.IsLoopback || !String.IsNullOrEmpty(picture.UserInfo) ||
                picture.HostNameType != UriHostNameType.Dns || !DnsName(picture.Host) || avatar.Any(Char.IsControl)) avatar = "";
            return new CloudUser { Id = id.ToString("D"), Name = name ?? "CKYTODO", AvatarUrl = avatar,
                AccessToken = access, RefreshToken = refresh, ExpiresAt = expires };
        }

        public async Task<CloudSnapshot> ReadAsync(string accessToken, CancellationToken token)
        {
            var data = await Request("/rest/v1/rpc/ckytodo_read", new { }, Token(accessToken), token, 2 * MaxXml + 4096).ConfigureAwait(false) as JsonMap;
            object revision, xml;
            if (data == null || !data.TryGetValue("revision", out revision) || !data.TryGetValue("xml", out xml)) throw Invalid();
            long current = Number(revision);
            if (current == 0 && xml == null) return new CloudSnapshot();
            if (current < 1 || !ValidDocument(xml as string)) throw Invalid();
            return new CloudSnapshot { Revision = current, Xml = (string)xml };
        }

        static bool ValidDocument(string xml)
        {
            if (String.IsNullOrWhiteSpace(xml) || xml.Length > MaxXml) return false;
            try { return Utf8.GetByteCount(xml) <= MaxXml; } catch (EncoderFallbackException) { return false; }
        }

        public async Task<long> WriteAsync(string accessToken, long revision, string xml, CancellationToken token)
        {
            if (revision < 0 || revision == Int64.MaxValue || !ValidDocument(xml)) throw Invalid();
            var value = await Request("/rest/v1/rpc/ckytodo_write", new { expected_revision = revision, document = xml },
                                      Token(accessToken), token).ConfigureAwait(false);
            long next = Number(value);
            if (next != -1 && next != revision + 1) throw Invalid();
            return next;
        }

        async Task<object> Request(string path, object body, string bearer, CancellationToken token, int limit = 512 * 1024)
        {
            token.ThrowIfCancellationRequested();
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token))
            using (var request = new HttpRequestMessage(body == null ? HttpMethod.Get : HttpMethod.Post, origin + path)) {
                deadline.CancelAfter(45000);
                int status = 0;
                try {
                    request.Headers.Add("apikey", publicKey);
                    request.Headers.CacheControl = new CacheControlHeaderValue { NoStore = true };
                    if (bearer != null) request.Headers.Authorization = new AuthenticationHeaderValue("Bearer", bearer);
                    if (body != null) {
                        var encoded = await Task.Run(() => Json().Serialize(body), deadline.Token).ConfigureAwait(false);
                        request.Content = new StringContent(encoded, Utf8, "application/json");
                    }
                    using (var response = await client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, deadline.Token).ConfigureAwait(false)) {
                        status = (int)response.StatusCode;
                        if (!response.IsSuccessStatusCode || status == 206) throw Invalid();
                        if (response.Content == null || status == 204) return null;
                        if (response.Content.Headers.ContentLength > limit) throw Invalid();
                        using (var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false))
                        using (deadline.Token.Register(stream.Dispose))
                        using (var buffer = new MemoryStream()) {
                            var chunk = new byte[16384];
                            int count;
                            while ((count = await stream.ReadAsync(chunk, 0, chunk.Length, deadline.Token).ConfigureAwait(false)) > 0) {
                                if (buffer.Length + count > limit) throw Invalid();
                                buffer.Write(chunk, 0, count);
                            }
                            deadline.Token.ThrowIfCancellationRequested();
                            return buffer.Length == 0 ? null : Json().DeserializeObject(Utf8.GetString(buffer.GetBuffer(), 0, (int)buffer.Length));
                        }
                    }
                } catch (Exception) {
                    // Never propagate server payloads, credentials, phone numbers or transport details.
                    token.ThrowIfCancellationRequested();
                    if (status == 429) throw new InvalidOperationException(UiLang.Pick("操作过于频繁，请稍后重试。", "Too many requests. Retry later."));
                    if (path == "/auth/v1/verify" && (status == 400 || status == 403 || status == 422))
                        throw new InvalidOperationException(UiLang.Pick("验证码无效或已过期。", "Invalid or expired verification code."));
                    if (status == 401 || status == 403 || (path.EndsWith("=refresh_token") && status == 400))
                        throw new InvalidOperationException(UiLang.Pick("授权无效或已过期，请重新登录。", "Authorization expired or invalid. Sign in again."));
                    throw new InvalidOperationException(UiLang.Pick("无法完成云端请求，请检查服务配置和网络。", "Cloud request failed. Check the service settings and network."));
                }
            }
        }

        static string Base64Url(byte[] bytes)
        {
            return Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
        }

        static string Nonce()
        {
            byte[] bytes = new byte[32];
            using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
            return Base64Url(bytes);
        }

        static void OpenBrowser(Uri url)
        {
            using (Process.Start(new ProcessStartInfo(url.AbsoluteUri) { UseShellExecute = true })) { }
        }

        public async Task<CloudUser> SignInAsync(string provider, CancellationToken token)
        {
            if (provider != "google" && provider != "facebook" && provider != "apple" && provider != "custom:wechat") throw Invalid();
            token.ThrowIfCancellationRequested();
            string verifier = Nonce(), challenge;
            using (var hash = SHA256.Create()) challenge = Base64Url(hash.ComputeHash(Encoding.ASCII.GetBytes(verifier)));
            string code;
            var server = new TcpListener(IPAddress.Loopback, 0) { ExclusiveAddressUse = true };
            using (var timeout = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                timeout.CancelAfter(180000);
                try {
                    server.Start(4);
                    string host = "127.0.0.1:" + ((IPEndPoint)server.LocalEndpoint).Port.ToString(CultureInfo.InvariantCulture);
                    string path = "/ckytodo/" + Nonce();
                    using (timeout.Token.Register(server.Stop)) {
                        timeout.Token.ThrowIfCancellationRequested();
                        launch(new Uri(origin + "/auth/v1/authorize?provider=" + Uri.EscapeDataString(provider) +
                            "&redirect_to=" + Uri.EscapeDataString("http://" + host + path) +
                            "&code_challenge_method=s256&code_challenge=" + challenge));
                        do {
                            timeout.Token.ThrowIfCancellationRequested();
                            using (var browser = await server.AcceptTcpClientAsync().ConfigureAwait(false))
                                code = await Callback(browser, host, path, timeout.Token).ConfigureAwait(false);
                        } while (code == null);
                        if (code.Length == 0) throw Invalid();
                    }
                } catch (Exception) {
                    token.ThrowIfCancellationRequested();
                    throw new InvalidOperationException(UiLang.Pick("浏览器登录未完成，请检查服务配置后重试。", "Browser sign-in did not finish. Check the service configuration and retry."));
                } finally { server.Stop(); }
            }
            return await Authenticate("/auth/v1/token?grant_type=pkce",
                new { auth_code = code, code_verifier = verifier }, token).ConfigureAwait(false);
        }

        // Never use query parameters as redirect targets. An unrelated local
        // connection (including a speculative browser connection) is ignored.
        static async Task<string> Callback(TcpClient browser, string host, string path, CancellationToken token)
        {
            string code = null;
            using (var deadline = CancellationTokenSource.CreateLinkedTokenSource(token)) {
                deadline.CancelAfter(3000);
                using (deadline.Token.Register(browser.Close)) {
                    try {
                        var stream = browser.GetStream();
                        var bytes = new byte[8192];
                        int used = 0;
                        while (used < bytes.Length) {
                            int n = await stream.ReadAsync(bytes, used, bytes.Length - used, deadline.Token).ConfigureAwait(false);
                            if (n == 0) break;
                            used += n;
                            string input = Encoding.ASCII.GetString(bytes, 0, used);
                            int end = input.IndexOf("\r\n\r\n", StringComparison.Ordinal);
                            if (end < 0) continue;
                            string[] lines = input.Substring(0, end).Split(new[] { "\r\n" }, StringSplitOptions.None);
                            var hosts = lines.Skip(1).Where(s => s.StartsWith("Host:", StringComparison.OrdinalIgnoreCase)).ToArray();
                            string[] request = lines[0].Split(' ');
                            if (hosts.Length != 1 || hosts[0].Substring(5).Trim() != host ||
                                request.Length != 3 || request[0] != "GET" || request[2] != "HTTP/1.1" ||
                                !request[1].StartsWith(path + "?", StringComparison.Ordinal)) break;
                            string query = request[1].Substring(path.Length + 1);
                            if (Regex.IsMatch(query, @"\Acode=[a-zA-Z0-9._~-]{1,1024}\z")) code = query.Substring(5);
                            else if (query.StartsWith("error=", StringComparison.Ordinal)) code = "";
                            break;
                        }
                        var reply = Encoding.UTF8.GetBytes("HTTP/1.1 " + (code == null ? "404 Not Found" : "200 OK") +
                            "\r\nCache-Control: no-store\r\nContent-Type: text/plain; charset=utf-8\r\nReferrer-Policy: no-referrer\r\n" +
                            "Content-Security-Policy: default-src 'none'\r\nConnection: close\r\n\r\n" +
                            (code == null ? "" : UiLang.Pick("请返回 CKYTODO 查看登录结果，可以关闭此页面。", "Return to CKYTODO to finish signing in. You may close this tab.")));
                        await stream.WriteAsync(reply, 0, reply.Length, deadline.Token).ConfigureAwait(false);
                    } catch (IOException) { } catch (ObjectDisposedException) { } catch (OperationCanceledException) { }
                    token.ThrowIfCancellationRequested();
                    return code;
                }
            }
        }
    }
}
