using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Reflection;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using System.Web.Script.Serialization;
using Dayfold;

static class AccountChecks
{
    const BindingFlags Flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance | BindingFlags.Static;
    static Type TypeOf(string name) { return typeof(Store).Assembly.GetType("Dayfold." + name, true); }
    static readonly Type Accounts = TypeOf("Accounts");
    static readonly CancellationToken None = CancellationToken.None;
    static void Check(bool ok, string reason) { if (!ok) throw new Exception(reason); }
    static object Call(object target, string method, params object[] args)
    {
        object result;
        try { result = (target as Type ?? target.GetType()).GetMethod(method, Flags).Invoke(target is Type ? null : target, args); }
        catch (TargetInvocationException e) { throw e.InnerException; }
        var task = result as Task;
        if (task == null) return result;
        task.GetAwaiter().GetResult();
        var property = task.GetType().GetProperty("Result");
        return property == null ? null : property.GetValue(task);
    }
    static object New(string name, params object[] args) {
        return Activator.CreateInstance(TypeOf(name), Flags, null, args, null);
    }
    static string Field(object o, string name) { return (string)o.GetType().GetField(name, Flags).GetValue(o); }
    static Store Storage(object session) { return new Store(Field(session, "DirectoryPath")); }
    static void Reject(Action action) {
        try { action(); } catch (InvalidOperationException) { return; }
        throw new Exception("Invalid login accepted");
    }
    static AppState Data(string title) {
        var data = AppState.Fresh();
        data.Tasks.Add(new TodoItem { Title = title, ListId = "inbox" });
        data.Tasks.Add(new TodoItem { Title = title + "-deleted", ListId = "inbox" });
        data.MoveToTrash(new[] {data.Tasks.Last().Id}, DateTime.UtcNow, false);
        return data;
    }

    static void Local(string temp)
    {
        const string password = "Tést-测试-987";
        var old = new Store(Path.Combine(temp, "Dayfold"));
        old.Save(Data("offline-only"));
        var bytes = File.ReadAllBytes(old.DataFile);
        Call(Accounts, "Initialize", temp);
        Check((bool)Call(Accounts, "AllowOfflineStartup"), "legacy widget migration");
        var offline = Call(Accounts, "Offline");
        Check(old.DataFile == Storage(offline).DataFile, "legacy path");
        Reject(() => Call(Accounts, "RegisterAsync", "x", "short", 0, None));
        Reject(() => Call(Accounts, "RegisterAsync", "x\nbad", password, 0, None));
        Reject(() => Call(Accounts, "RegisterAsync", "x", password, 24, None));
        Reject(() => Call(Accounts, "RegisterAsync", "x", password, -1, None));
        var cancelled = new CancellationToken(true);
        try { Call(Accounts, "RegisterAsync", "cancelled", password, 0, cancelled); throw new Exception("ignored cancellation"); }
        catch (OperationCanceledException) { }
        var a = Call(Accounts, "RegisterAsync", "  Étude  ", password, 3, None);
        Call(Accounts, "Select", a);
        Check(!(bool)Call(Accounts, "AllowOfflineStartup"), "locked account must not leak offline widget");
        var first = Storage(a);
        Check(first.Load().Tasks.Count == 0, "new account inherited legacy tasks");
        first.Save(Data("private A"));
        var voice = TypeOf("VoiceConfig");
        string setting = (string)voice.GetProperty("AccountFile", Flags).GetValue(null);
        Check(setting == Path.Combine(first.DirectoryPath, "voice.dpapi"), "voice profile not scoped");
        Reject(() => Call(Accounts, "RegisterAsync", "E\u0301TUDE", password, 0, None));
        Reject(() => Call(Accounts, "LoginAsync", "Étude", "wrong-pass", None));
        var b = Call(Accounts, "RegisterAsync", @"..\..\Bob", password, 23, None);
        var second = Storage(b);
        Call(Accounts, "Select", b);
        Check(second.DirectoryPath.StartsWith(Path.Combine(temp, "CKYTODO", "Accounts", "local") + Path.DirectorySeparatorChar)
            && !second.DirectoryPath.Contains("Bob") && first.DataFile != second.DataFile, "username influenced folder");
        Check((string)voice.GetProperty("AccountFile", Flags).GetValue(null) != setting, "shared voice secret");
        Check(second.Load().Tasks.Count == 0 && second.Load().Trash.Count == 0, "leaked tasks");
        second.Save(Data("private B"));
        Call(Accounts, "Select", new object[] { null });
        Call(Accounts, "Initialize", temp);
        var again = Call(Accounts, "LoginAsync", "étude", password, None);
        Check(Field(again,"Name") == "Étude" && (int)again.GetType().GetField("Avatar",Flags).GetValue(again) == 3, "profile persistence");
        var avatar = again.GetType().GetField("Avatar", Flags);
        Check((int)avatar.GetValue(Call(Accounts, "LoginAsync", @"..\..\Bob", password, None)) == 23, "last avatar login");
        var avatarPath = Path.Combine(first.DirectoryPath, "avatar.txt");
        Call(again, "SaveAvatar", 20);
        Check(File.ReadAllText(avatarPath) == "20" && (int)avatar.GetValue(b) == 23, "avatar scoped to account");
        try { Call(again, "SaveAvatar", 24); throw new Exception("unknown avatar accepted"); }
        catch (ArgumentOutOfRangeException) { }
        Check((int)avatar.GetValue(again) == 20 && File.ReadAllText(avatarPath) == "20", "invalid avatar overwrote selection");
        foreach (var invalid in new[] { "", "24", "-1", "04", "3\n", "123" }) {
            File.WriteAllText(avatarPath, invalid);
            var session = New("AccountSession", first.DirectoryPath, "Étude", 3, false, null);
            Check((int)avatar.GetValue(session) == 3, "damaged avatar override");
        }
        Check((int)avatar.GetValue(Call(Accounts, "LoginAsync", "étude", password, None)) == 3, "damaged override blocks login");
        Check(Storage(again).Load().Tasks.Single().Title == "private A" && Storage(again).Load().Trash.Single().Title == "private A-deleted"
            && Store.Read(first.DataFile + ".bak").Tasks.Single().Title == "private A"
            && second.Load().Tasks.Single().Title == "private B", "cross-account save");
        Check(File.ReadAllBytes(old.DataFile).SequenceEqual(bytes), "legacy changed");
        var records = Directory.GetFiles(Path.GetDirectoryName(first.DirectoryPath), "*.json").Select(File.ReadAllText).ToList();
        Check(records.Count == 2 && records.All(r => !r.Contains(password)), "password or unexpected records");
        var hashes = records.Select(r => new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(r)["Hash"]);
        Check(hashes.Distinct().Count() == 2, "different accounts shared a password hash");
        var profile = new JavaScriptSerializer().Deserialize<Dictionary<string,object>>(records[0]);
        using (var reference = new System.Security.Cryptography.Rfc2898DeriveBytes(Encoding.UTF8.GetBytes(password),
            Convert.FromBase64String((string)profile["Salt"]), 600000, System.Security.Cryptography.HashAlgorithmName.SHA256))
            Check(Convert.ToBase64String(reference.GetBytes(32)) == (string)profile["Hash"], "Windows password verifier compatibility");
        Call(Accounts, "Select", offline);
        Check((bool)Call(Accounts, "AllowOfflineStartup"), "explicit offline choice lost");
    }

    sealed class Remote : HttpMessageHandler
    {
        public string xml;
        public long revision;
        public int writes;
        public bool fail;
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var json = new JavaScriptSerializer();
            var payload = json.Deserialize<Dictionary<string,object>>(await request.Content.ReadAsStringAsync());
            Check(request.Headers.Authorization.Parameter == "account-test", "unexpected bearer");
            string body;
            if (request.RequestUri.AbsolutePath.EndsWith("ckytodo_read")) body = json.Serialize(new {revision,xml});
            else {
                if (fail) throw new HttpRequestException();
                writes++;
                if (Convert.ToInt64(payload["expected_revision"]) != revision) body = "-1";
                else { xml = (string)payload["document"]; body = (++revision).ToString(); }
            }
            return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") };
        }
    }

    static void Sync(string temp)
    {
        var fake = new Remote();
        var api = New("AccountApi","https://accounts.example.test","sb_publishable_0123456789abc",new HttpClient(fake),null);
        var user = New("CloudUser");
        user.GetType().GetField("AccessToken").SetValue(user,"account-test");
        user.GetType().GetField("ExpiresAt").SetValue(user,DateTime.UtcNow.AddHours(1));
        var pc = new Store(Path.Combine(temp,"cloud-A"));
        var laptop = new Store(Path.Combine(temp,"cloud-B"));
        Func<Store,object> open = storage => {
            var sync = New("AccountSync",storage,api,user);
            Call(sync,"OpenAsync",None);
            return sync;
        };
        Action<object> flush = sync => { Call(sync,"Queue"); Call(sync,"CloseAsync",false); };
        object first = open(pc);
        var data = Data("cloud");
        data.ScheduleSources.Add(new ScheduleSource { Id="sample", Name="Private", Url="https://example.test/private-token",
            Content="BEGIN:VCALENDAR\r\nVERSION:2.0\r\nEND:VCALENDAR\r\n" });
        pc.Save(data);
        flush(first);
        Check(fake.revision == 1 && !fake.xml.Contains("private-token") && fake.xml.Contains("cloud-deleted"), "cloud export");
        object other = open(laptop);
        Check(laptop.Load().Tasks.Single().Title == "cloud", "second device pull");
        var newer = Data("newer");
        laptop.Save(newer);
        flush(other);
        Check(fake.revision == 2, "remote update");
        var clean = open(pc);
        Check(pc.Load().Tasks.Single().Title == "newer", "did not pull the new revision");
        fake.revision++;
        pc.Save(Data("keep-local"));
        flush(clean);
        Check(!fake.xml.Contains("keep-local") && fake.revision == 3, "stale revision replaced other user's work");
        flush(open(pc));
        Check(pc.Load().Tasks.Single().Title == "keep-local" && fake.writes == 3, "conflict retry destroyed data");
        var retry = open(laptop);
        fake.fail = true;
        laptop.Save(Data("offline-edit"));
        flush(retry);
        fake.fail = false;
        flush(open(laptop));
        Check(fake.xml.Contains("offline-edit") && fake.revision == 4, "unsent edit lost on retry");
        fake.xml = "<!DOCTYPE x><x/>"; fake.revision++;
        try { open(laptop); throw new Exception("accepted invalid XML"); } catch (InvalidDataException) { }
        Check(laptop.Load().Tasks.Single().Title == "offline-edit", "bad download damaged local state");
    }
    static void Main()
    {
        string path = Path.Combine(Path.GetTempPath(), "ckytodo-accounts-" + Guid.NewGuid().ToString("N"));
        try {
            Local(path); Sync(path);
            Console.WriteLine("PASS  Local accounts, offline migration, scoped tasks, backups, Trash and voice, cloud pull, conflict, retry, invalid XML");
        } finally {
            if (Directory.Exists(path)) Directory.Delete(path, true);
        }
    }
}
