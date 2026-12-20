using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Dayfold
{
    // One queue, token pair and revision cursor per authenticated workspace.
    // A closed session can never read the next account's credentials or planner.
    internal sealed class AccountSync
    {
        readonly Store store;
        readonly AccountApi api;
        CloudUser user;
        readonly string cursor;
        readonly object gate = new object();
        readonly CancellationTokenSource lifetime = new CancellationTokenSource();
        Task worker;
        bool queued, closed;
        long revision;
        string uploaded;
        enum State { Pending, Saved, Offline, Conflict, Large }
        volatile State state;

        internal AccountSync(Store storage, AccountApi client, CloudUser owner)
        {
            store = storage; api = client; user = owner;
            cursor = Path.Combine(store.DirectoryPath, "cloud.state");
        }

        internal string Status {
            get {
                switch (state) {
                    case State.Saved: return UiLang.Pick("已同步到云端", "Synced to cloud");
                    case State.Offline: return UiLang.Pick("已保存在本机 · 等待重试", "Saved locally · Waiting to retry");
                    case State.Conflict: return UiLang.Pick("云端有更新 · 已保留本机更改，请重新登录处理", "Cloud changed · Local edits kept. Sign in again to resolve.");
                    case State.Large: return UiLang.Pick("超过 8 MiB · 仅保存于本机", "Over 8 MiB · Saved locally only");
                    default: return UiLang.Pick("正在同步…", "Syncing…");
                }
            }
        }

        void Remember(long number, string digest)
        {
            Accounts.AtomicText(cursor, number.ToString(CultureInfo.InvariantCulture) + "\n" + digest);
            revision = number; uploaded = digest; state = State.Saved;
        }

        internal async Task OpenAsync(CancellationToken token)
        {
            var snapshot = await api.ReadAsync(user.AccessToken, token);
            token.ThrowIfCancellationRequested();
            Directory.CreateDirectory(store.DirectoryPath);
            if (File.Exists(cursor) && new FileInfo(cursor).Length <= 128) {
                string[] saved = File.ReadAllLines(cursor);
                long number;
                if (saved.Length == 2 && Int64.TryParse(saved[0], NumberStyles.None, CultureInfo.InvariantCulture, out number) &&
                    saved[1].Length == 64) { revision = number; uploaded = saved[1]; }
            }
            var local = File.Exists(store.DataFile) || File.Exists(store.DataFile + ".bak") ? store.Load() : null;
            var digest = local == null ? null : LocalAccount.Digest(Store.CloudDocument(local));
            if (snapshot.Revision == revision && (local != null || snapshot.Xml == null)) {
                state = digest == uploaded ? State.Saved : State.Pending;
                return;
            }
            if (snapshot.Xml == null || snapshot.Revision < revision) {
                state = State.Conflict;
                return;
            }
            // Validate remote XML with the same limits as a local restore before touching disk.
            var incoming = Store.ReadCloud(snapshot.Xml);
            foreach (var source in incoming.ScheduleSources) {
                var match = local == null ? null : local.ScheduleSources.FirstOrDefault(s => s.Id == source.Id);
                source.Url = match == null ? "" : match.Url;
            }
            var incomingDigest = LocalAccount.Digest(Store.CloudDocument(incoming));
            if (digest != incomingDigest) {
                if (local != null && digest != uploaded) {
                    state = State.Conflict;
                    if (Application.Current == null || MessageBox.Show(
                        UiLang.Pick("本机和云端都有更改。将本机副本另存到账号文件夹并载入云端版本吗？选择“否”将保留本机版本并暂停同步。",
                            "Both copies changed. Archive this computer’s copy in your account folder and load the cloud version? Choose No to keep this copy and pause sync."),
                        "CKYTODO", MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
                    Store.Write(Path.Combine(store.DirectoryPath, "Conflict-" + Guid.NewGuid().ToString("N") + ".xml"), local, false);
                }
                token.ThrowIfCancellationRequested();
                store.Save(incoming);
            }
            Remember(snapshot.Revision, incomingDigest);
        }

        internal void Queue()
        {
            lock (gate) {
                if (closed || state == State.Conflict || !File.Exists(store.DataFile)) return;
                queued = true;
                state = State.Pending;
                if (worker == null) worker = Task.Run((Func<Task>)RunAsync);
            }
        }

        async Task RunAsync()
        {
            var token = lifetime.Token;
            while (true) {
                lock (gate) {
                    if (!queued || token.IsCancellationRequested || state == State.Conflict) { worker = null; return; }
                    queued = false;
                }
                try {
                    await Task.Delay(280, token).ConfigureAwait(false);
                    string xml = Store.CloudDocument(Store.Read(store.DataFile));
                    string digest = LocalAccount.Digest(xml);
                    if (digest == uploaded) { state = State.Saved; continue; }
                    if (System.Text.Encoding.UTF8.GetByteCount(xml) > 8388608) { state = State.Large; continue; }
                    if (user.ExpiresAt <= DateTime.UtcNow.AddMinutes(2)) {
                        var fresh = await api.RefreshAsync(user.RefreshToken, token).ConfigureAwait(false);
                        if (fresh.Id != user.Id) throw new InvalidDataException();
                        user = fresh;
                    }
                    long next = await api.WriteAsync(user.AccessToken, revision, xml, token).ConfigureAwait(false);
                    token.ThrowIfCancellationRequested();
                    if (next < 0) state = State.Conflict;
                    else Remember(next, digest);
                } catch (OperationCanceledException) {
                    if (token.IsCancellationRequested) return;
                    state = State.Offline;
                } catch (Exception) { state = State.Offline; }
                if (state == State.Offline && !token.IsCancellationRequested) {
                    try { await Task.Delay(TimeSpan.FromSeconds(30), token).ConfigureAwait(false); }
                    catch (OperationCanceledException) { return; }
                    lock (gate) { queued = !closed; }
                }
            }
        }

        internal async Task CloseAsync(bool logout)
        {
            Task pending;
            lock (gate) {
                if (closed) return;
                closed = true; pending = worker;
            }
            if (pending != null && state != State.Offline)
                await Task.WhenAny(pending, Task.Delay(2500)).ConfigureAwait(false);
            lifetime.Cancel();
            if (logout) {
                using (var timeout = new CancellationTokenSource(2500)) {
                    try { await api.LogoutAsync(user.AccessToken, timeout.Token).ConfigureAwait(false); }
                    catch (Exception) { /* No session tokens are persisted on this device. */ }
                }
            }
        }
    }
}
