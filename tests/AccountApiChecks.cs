using System;
using System.Net;
using System.Net.Http;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using System.Threading;
using System.Threading.Tasks;

// All HTTPS requests terminate in a fake handler. Only a loopback callback
// socket is opened. No real browser, phone, account, user data or service.
static class AccountApiChecks
{
    static readonly Type Api = Assembly.Load("CKYTODO").GetType("Dayfold.AccountApi", true);
    const string Origin = "https://project.example.test";
    const string Key = "sb_publishable_0123456789Test";
    const string Id = "a4edc668-5a60-4b47-be71-fc3cfa872b2d";
    const string Tokens = "{\"access_token\":\"probe-access\",\"refresh_token\":\"probe-refresh\",\"expires_in\":3600,\"user\":{\"id\":\"" + Id + "\"}}";

    static void Check(bool ok, string why) { if (!ok) throw new Exception(why); }

    static object Create(string url, string key, HttpClient client, Action<Uri> open)
    {
        try {
            return Activator.CreateInstance(Api, BindingFlags.Instance | BindingFlags.NonPublic, null,
                new object[] { url, key, client, open }, null);
        } catch (TargetInvocationException e) { throw e.InnerException; }
    }

    static object Call(object api, string method, params object[] args)
    {
        Task task;
        try { task = (Task)Api.GetMethod(method + "Async").Invoke(api, args); }
        catch (TargetInvocationException e) { throw e.InnerException; }
        task.GetAwaiter().GetResult();
        var result = task.GetType().GetProperty("Result");
        return result == null ? null : result.GetValue(task);
    }

    static object Field(object value, string field) { return value.GetType().GetField(field).GetValue(value); }

    static void Reject(Action action)
    {
        try { action(); }
        catch (InvalidOperationException e) {
            Check(!e.ToString().Contains("probe-") && !e.ToString().Contains(Key), "credentials in error");
            return;
        }
        throw new Exception("unexpected account success");
    }

    sealed class Fake : HttpMessageHandler
    {
        internal string challenge;
        internal string failure, snapshot = "{\"revision\":0,\"xml\":null}", result = "1";
        internal int calls, verified, logouts;
        internal bool wrongUser, redirect, stall;

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            calls++;
            if (stall) await Task.Delay(Timeout.Infinite, token);
            if (redirect) return new HttpResponseMessage(HttpStatusCode.Redirect) {
                Headers = { Location = new Uri("https://elsewhere.example.test") }, Content = new StringContent("probe-secret")
            };
            try {
                string path = request.RequestUri.PathAndQuery;
                string body = request.Content == null ? "" : await request.Content.ReadAsStringAsync();
                Check(request.RequestUri.GetLeftPart(UriPartial.Authority) == Origin &&
                    String.Join("", request.Headers.GetValues("apikey")) == Key &&
                    request.Headers.CacheControl.NoStore && request.RequestUri.Query.IndexOf("probe-") < 0, "origin, headers, URL");
                bool authenticated = path == "/auth/v1/user" || path.StartsWith("/rest/") || path.StartsWith("/auth/v1/logout");
                Check(authenticated ? request.Headers.Authorization.ToString() == "Bearer probe-access" :
                    request.Headers.Authorization == null, "wrong bearer");
                Check(request.Method == (path == "/auth/v1/user" ? HttpMethod.Get : HttpMethod.Post), "method");
                string reply;
                switch (path) {
                    case "/auth/v1/otp":
                        Check(body.Contains("+14155550100") && body.Contains("\"channel\":\"sms\""), "phone"); reply = "{}"; break;
                    case "/auth/v1/verify":
                        Check(body.Contains("\"token\":\"123456\"") && body.Contains("\"type\":\"sms\""), "OTP"); reply = Tokens; break;
                    case "/auth/v1/token?grant_type=refresh_token":
                        Check(body.Contains("\"refresh_token\":\"probe-refresh\""), "refresh"); reply = Tokens; break;
                    case "/auth/v1/token?grant_type=pkce":
                        string verifier = Regex.Match(body, "\"code_verifier\":\"([a-zA-Z0-9_-]{43})\"").Groups[1].Value;
                        using (var hash = SHA256.Create()) {
                            string actual = Convert.ToBase64String(hash.ComputeHash(Encoding.ASCII.GetBytes(verifier)))
                                .TrimEnd('=').Replace('+', '-').Replace('/', '_');
                            Check(challenge == actual && body.Contains("\"auth_code\":\"sample-code\""), "PKCE binding");
                        }
                        reply = Tokens; break;
                    case "/auth/v1/user":
                        verified++;
                        reply = "{\"id\":\"" + (wrongUser ? Guid.NewGuid().ToString() : Id.ToUpperInvariant()) +
                            "\",\"user_metadata\":{\"full_name\":\"  Adele  \",\"avatar_url\":\"javascript:void(0)\"}}";
                        break;
                    case "/auth/v1/logout?scope=local": logouts++; return new HttpResponseMessage(HttpStatusCode.NoContent);
                    case "/rest/v1/rpc/ckytodo_read": Check(body == "{}", "RPC read body"); reply = snapshot; break;
                    case "/rest/v1/rpc/ckytodo_write":
                        Check(body.Contains("\"expected_revision\":0") && body.Contains("\"document\":"), "RPC write body");
                        reply = result; break;
                    default: throw new Exception("unknown API path");
                }
                return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(reply, Encoding.UTF8, "application/json") };
            } catch (Exception e) { failure = e.Message; throw; }
        }
    }

    static void Browser(Uri callback, string host, string path, bool expected)
    {
        using (var tcp = new TcpClient("127.0.0.1", callback.Port)) {
            tcp.ReceiveTimeout = 4000;
            var stream = tcp.GetStream();
            byte[] data = Encoding.ASCII.GetBytes("GET " + path + " HTTP/1.1\r\nHost: " + host + "\r\n\r\n");
            stream.Write(data, 0, 8);
            stream.Write(data, 8, data.Length - 8);
            var buffer = new byte[2048];
            string reply = Encoding.UTF8.GetString(buffer, 0, stream.Read(buffer, 0, buffer.Length));
            Check(reply.StartsWith(expected ? "HTTP/1.1 200" : "HTTP/1.1 404") &&
                !reply.Contains("sample-code") && !reply.Contains("probe-"), "browser acknowledgement");
        }
    }

    static void Main()
    {
        var fake = new Fake();
        using (var mock = new HttpClient(fake))
        using (var timeout = new CancellationTokenSource(15000)) {
            var token = timeout.Token;
            Task browser = null;
            Action<Uri> open = url => {
                Check(url.GetLeftPart(UriPartial.Path) == Origin + "/auth/v1/authorize" &&
                    url.Query.Contains("code_challenge_method=s256") && !url.Query.Contains("code_verifier") &&
                    !url.AbsoluteUri.Contains(Key), "browser URL");
                fake.challenge = Regex.Match(url.Query, "code_challenge=([^&]+)").Groups[1].Value;
                var target = new Uri(Uri.UnescapeDataString(Regex.Match(url.Query, "redirect_to=([^&]+)").Groups[1].Value));
                Check(target.Host == "127.0.0.1" && target.Scheme == "http" && Regex.IsMatch(target.AbsolutePath, "^/ckytodo/[a-zA-Z0-9_-]{43}$"), "loopback URL");
                browser = Task.Run(() => {
                    string path = target.AbsolutePath + "?code=sample-code";
                    Browser(target, "incorrect.test", path, false);
                    Browser(target, target.Authority, "/unknown?code=wrong", false);
                    Browser(target, target.Authority, path + "&code=other", false);
                    Browser(target, target.Authority, path, true);
                });
            };
            try {
                foreach (string url in new[] { "http://project.example.test", Origin + "/login", Origin + "?token=x",
                    "https://user@project.example.test", "https://127.0.0.1" }) Reject(() => Create(url, Key, mock, open));
                Reject(() => Create(Origin, "sb_secret_probe-secret", mock, open));
                Reject(() => Create(Origin, "eyJhbGciOiJIUzI1NiJ9.eyJyb2xlIjoic2VydmljZV9yb2xlIn0.signature", mock, open));
                Create(Origin, "eyJhbGciOiJIUzI1NiJ9.eyJyb2xlIjoiYW5vbiJ9.signature", mock, open);
                object api = Create(Origin + "/", Key, mock, open);
                Reject(() => Call(api, "SignIn", "custom:other", token));
                Reject(() => Call(api, "SendCode", "123", token));
                Reject(() => Call(api, "Verify", "+14155550100", "a12345", token));
                Reject(() => Call(api, "Read", "bad\r\nheader", token));
                Reject(() => Call(api, "Write", "probe-access", 0L, new string('字', 3000000), token));
                Check(fake.calls == 0 && browser == null, "invalid input reached network");
                Call(api, "SendCode", "+1 415-555-0100", token);
                var user = Call(api, "Verify", "+14155550100", "123456", token);
                Check((string)Field(user, "Id") == Id && (string)Field(user, "Name") == "Adele" &&
                    (string)Field(user, "AvatarUrl") == "" && (DateTime)Field(user, "ExpiresAt") > DateTime.UtcNow, "profile");
                foreach (var provider in new[] { "google", "apple", "facebook", "custom:wechat" }) {
                    Call(api, "SignIn", provider, token);
                    browser.GetAwaiter().GetResult();
                }
                Call(api, "Refresh", "probe-refresh", token);
                Check(fake.verified == 6, "every session checked with /user");
                fake.wrongUser = true;
                Reject(() => Call(api, "Refresh", "probe-refresh", token));
                fake.wrongUser = false;
                Check(Field(Call(api, "Read", "probe-access", token), "Xml") == null, "empty account");
                fake.snapshot = "{\"revision\":1,\"xml\":\"<tasks/>\"}";
                Check((string)Field(Call(api, "Read", "probe-access", token), "Xml") == "<tasks/>", "cloud read");
                fake.snapshot = "{\"revision\":7,\"xml\":null}";
                Reject(() => Call(api, "Read", "probe-access", token));
                Check((long)Call(api, "Write", "probe-access", 0L, "<tasks/>", token) == 1, "new revision");
                fake.result = "-1";
                Check((long)Call(api, "Write", "probe-access", 0L, "<tasks/>", token) == -1, "revision conflict");
                Call(api, "Logout", "probe-access", token);
                Check(fake.logouts == 1, "local logout");
                fake.redirect = true;
                Reject(() => Call(api, "Read", "probe-access", token));
                fake.redirect = false;
                fake.stall = true;
                using (var cancel = new CancellationTokenSource(100)) {
                    try { Call(api, "Read", "probe-access", cancel.Token); throw new Exception("uncancelled request"); }
                    catch (OperationCanceledException) { }
                }
                using (var cancel = new CancellationTokenSource(100)) {
                    object unattended = Create(Origin, Key, mock, ignored => { });
                    try { Call(unattended, "SignIn", "google", cancel.Token); throw new Exception("uncancelled callback"); }
                    catch (OperationCanceledException) { }
                }
            } finally { Check(fake.failure == null, fake.failure); }
        }
        Console.WriteLine("Passed account endpoint, OAuth loopback PKCE, SMS, sessions, revision checks and cancellation.");
    }
}
