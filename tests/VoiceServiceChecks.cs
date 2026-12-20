using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Net;
using System.Net.Sockets;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using Dayfold;

// All credentials, PCM and AI responses are synthetic. No microphone or external service is contacted.
static class VoiceServiceChecks
{
    static readonly Assembly App = Assembly.Load("CKYTODO");
    static readonly Type Config = App.GetType("Dayfold.VoiceConfig", true);
    static readonly Type Recorder = App.GetType("Dayfold.VoiceRecorder", true);
    static readonly Type Service = App.GetType("Dayfold.VoiceService", true);
    const string SpeechSecret = "test-transcription-secret", ChatSecret = "test-chat-secret";

    static object Invoke(object target, string name, params object[] args)
    {
        var flags = BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Static | BindingFlags.Instance;
        Type type = target as Type ?? target.GetType();
        try { return type.GetMethod(name, flags).Invoke(target is Type ? null : target, args); }
        catch (TargetInvocationException e) { throw e.InnerException; }
    }

    static void Set(object cfg, string field, object value) { Config.GetField(field).SetValue(cfg, value); }
    static object Get(object cfg, string field) { return Config.GetField(field).GetValue(cfg); }
    static void Require(bool pass, string reason) { if (!pass) throw new Exception(reason); }

    static void Reject(Action run, string reason, string marker = "")
    {
        try { run(); }
        catch (InvalidOperationException e) {
            Require(!e.Message.Contains(SpeechSecret) && !e.Message.Contains(ChatSecret) &&
                !e.Message.Contains("sensitive") && e.Message.Contains(marker), "unsafe or wrong failure: " + reason);
            return;
        }
        throw new Exception("expected rejection: " + reason);
    }

    static byte[] FinishCapture(byte[] input)
    {
        var recorder = (IAsyncVoiceRecorder)Activator.CreateInstance(Recorder);
        var flags = BindingFlags.Instance | BindingFlags.NonPublic;
        Recorder.GetField("pcm", flags).SetValue(recorder, input);
        Recorder.GetField("length", flags).SetValue(recorder, input.Length);
        var pending = recorder.StopAsync();
        recorder.Dispose();
        try { return pending.GetAwaiter().GetResult(); }
        finally { Require(input.All(b => b == 0), "PCM buffer left behind after capture"); }
    }

    static void AudioChecks()
    {
        // The soft first/last syllables are >300 ms away from the louder bursts.
        const int frame = 640;
        var input = new byte[200 * frame];
        for (int i = 0; i < input.Length; i += 2) {
            int n = i / frame;
            int level = n == 50 || n == 149 ? 80 :
                (n >= 70 && n < 90) || (n >= 115 && n < 130) ? (n % 2 == 0 ? 1000 : 3000) : 0;
            int sample = i % 160 < 80 ? level : -level;
            input[i] = (byte)sample; input[i + 1] = (byte)(sample >> 8);
        }
        var wave = FinishCapture((byte[])input.Clone());
        Require(wave.Length == 44 + 130 * frame && BitConverter.ToInt32(wave, 4) == wave.Length - 8 &&
            BitConverter.ToInt32(wave, 40) == wave.Length - 44, "edge padding and WAV lengths");
        for (int i = 0; i < 130 * frame; i += 2)
            Require(BitConverter.ToInt16(wave, 44 + i) == 3 * BitConverter.ToInt16(input, 35 * frame + i),
                "preserve soft edges, pauses and relative levels");
        input[75 * frame] = 0; input[75 * frame + 1] = 128;
        wave = FinishCapture((byte[])input.Clone());
        Require(wave.Skip(44).SequenceEqual(input.Skip(35 * frame).Take(130 * frame)), "never clip full-scale audio");
        var noise = new byte[frame * 80];
        for (int i = frame * 30; i < frame * 50; i += 2) {
            int level = i < 40 * frame ? 4 : 8;
            noise[i + 1] = (byte)(i % 4 == 0 ? level : -level);
        }
        Require(FinishCapture((byte[])noise.Clone()).Skip(44).SequenceEqual(noise), "no noise boost");
        Reject(() => FinishCapture(new byte[32000]), "all-zero microphone capture");
    }

    static void Storage()
    {
        string dir = Path.Combine(Path.GetTempPath(), "CKY-Voice-" + Guid.NewGuid().ToString("N"));
        string path = Path.Combine(dir, "test.dpapi");
        try {
            var cfg = Invoke(Config, "LoadFrom", path);
            Require((bool)Get(cfg, "Shared"), "expected shared account by default");
            Reject(() => Invoke(cfg, "Validate", true), "missing key");
            Set(cfg, "SpeechKey", SpeechSecret);
            Set(cfg, "ChatUrl", "https://example.invalid/api/");
            Set(cfg, "ChatKey", ChatSecret);
            Set(cfg, "Shared", false);
            Invoke(cfg, "SaveTo", path);
            byte[] initial = File.ReadAllBytes(path);
            string stored = Encoding.UTF8.GetString(initial);
            Require(!stored.Contains(SpeechSecret) && !stored.Contains(ChatSecret) &&
                !stored.Contains("example.invalid"), "plain text in saved config");
            cfg = Invoke(Config, "LoadFrom", path);
            Invoke(cfg, "Validate", false);
            Require((string)Get(cfg, "SpeechKey") == SpeechSecret && (string)Get(cfg, "ChatKey") == ChatSecret, "DPAPI roundtrip");
            Set(cfg, "ChatUrl", "https://other.invalid/v1");
            Reject(() => Invoke(cfg, "Validate", false), "old provider key reused");
            Reject(() => Invoke(cfg, "SaveTo", path), "old provider key persisted at new URL");
            Set(cfg, "ChatKey", "new-key");
            Invoke(cfg, "SaveTo", path);
            Require(Directory.GetFiles(dir).Length == 1 && (string)Get(Invoke(Config, "LoadFrom", path), "ChatKey") == "new-key", "atomic replace");
            initial[initial.Length / 2] ^= 1;
            File.WriteAllBytes(path, initial);
            Reject(() => Invoke(Config, "LoadFrom", path), "tampered config");
            Invoke(Config, "ClearAt", path);
            Require(!File.Exists(path), "settings not cleared");
            var partial = Activator.CreateInstance(Config);
            Set(partial, "SpeechUrl", ""); Set(partial, "SpeechModel", "");
            Set(partial, "Shared", false); Set(partial, "ChatKey", ChatSecret);
            Invoke(partial, "SaveTo", path);
            Invoke(partial, "Validate", false);
            Reject(() => Invoke(partial, "Validate", true), "incomplete speech config");

            // A pre-format account must retain both credentials and custom model IDs.
            var legacy = "{\"SpeechUrl\":\"https://api.openai.com/\",\"SpeechKey\":\"" + SpeechSecret +
                "\",\"SpeechModel\":\"recording-1\",\"ChatUrl\":\"https://example.invalid/api/\",\"ChatKey\":\"" +
                ChatSecret + "\",\"ChatModel\":\"task-1\",\"Shared\":false}";
            File.WriteAllBytes(path, ProtectedData.Protect(Encoding.UTF8.GetBytes(legacy),
                Encoding.UTF8.GetBytes("CKYTODO/voice/v1"), DataProtectionScope.CurrentUser));
            cfg = Invoke(Config, "LoadFrom", path);
            Require((string)Get(cfg, "SpeechFormat") == "transcribe" && (string)Get(cfg, "ChatFormat") == "chat" &&
                (string)Get(cfg, "SpeechKey") == SpeechSecret && (string)Get(cfg, "ChatKey") == ChatSecret &&
                (string)Get(cfg, "SpeechUrl") == "https://api.openai.com/v1" && (string)Get(cfg, "ChatUrl") == "https://example.invalid/api" &&
                (string)Get(cfg, "SpeechModel") == "recording-1" && (string)Get(cfg, "ChatModel") == "task-1", "legacy account migration");
            Set(cfg, "SpeechUrl", "https://api.openai.com/v1/audio/transcriptions/");
            Set(cfg, "ChatUrl", "https://example.invalid/api/chat/completions");
            Invoke(cfg, "Validate", true); Invoke(cfg, "Validate", false);
            Invoke(cfg, "SaveTo", path);
            cfg = Invoke(Config, "LoadFrom", path);
            Require((string)Get(cfg, "SpeechUrl") == "https://api.openai.com/v1" &&
                (string)Get(cfg, "ChatUrl") == "https://example.invalid/api", "normalized saved URLs");
            Set(cfg, "ChatFormat", "anthropic");
            Set(cfg, "ChatUrl", "https://api.anthropic.com/v1/messages");
            Reject(() => Invoke(cfg, "Validate", false), "changed format with saved key");
            Reject(() => Invoke(cfg, "SaveTo", path), "persisting old key after format switch");
            Set(cfg, "ChatKey", "new-chat-key");
            Set(cfg, "SpeechFormat", "gemini"); Set(cfg, "SpeechModel", "");
            Set(cfg, "SpeechUrl", "https://generativelanguage.googleapis.com/v1beta/models/voice-test:generateContent");
            Set(cfg, "SpeechKey", "new-speech-key");
            Invoke(cfg, "SaveTo", path);
            cfg = Invoke(Config, "LoadFrom", path);
            Require((string)Get(cfg, "ChatFormat") == "anthropic" && (string)Get(cfg, "ChatUrl") == "https://api.anthropic.com/v1" &&
                (string)Get(cfg, "SpeechFormat") == "gemini" && (string)Get(cfg, "SpeechModel") == "voice-test" &&
                (string)Get(cfg, "SpeechUrl") == "https://generativelanguage.googleapis.com/v1beta", "format roundtrip");
        } finally {
            if (File.Exists(path)) File.Delete(path);
            if (Directory.Exists(dir)) Directory.Delete(dir);
        }
    }

    static void Validation()
    {
        var cfg = Activator.CreateInstance(Config);
        foreach (string valid in new[] { "http://localhost:1234/v1", "http://127.0.0.1", "http://[::1]:8888" }) {
            Set(cfg, "SpeechUrl", valid); Invoke(cfg, "Validate", true);
        }
        Set(cfg, "SpeechKey", SpeechSecret);
        foreach (string bad in new[] { "http://example.invalid", "http://localhost.example.invalid:8080", "https://user@example.invalid/",
            "ftp://localhost", "https://example.invalid?key=sensitive", "https://example.invalid/#sensitive",
            "https://example.invalid/v1/chat/completions/", "https://example.invalid/v1/messages/", "https://ex\\ample.invalid",
            "https://example.invalid/models/models", "https://example.invalid/models/v1:generateContent",
            "https://example.invalid/v1/audio/transcriptions/audio/transcriptions", "https://example.invalid/../v1" }) {
            Set(cfg, "SpeechUrl", bad);
            Reject(() => Invoke(cfg, "Validate", true), "invalid URL");
        }
        Set(cfg, "SpeechUrl", "https://example.invalid/v1");
        Set(cfg, "SpeechKey", "abc\r\nHeader: sensitive");
        Reject(() => Invoke(cfg, "Validate", true), "header injection");
        Set(cfg, "SpeechKey", SpeechSecret);
        foreach (string bad in new[] { "", "no space", "a\u0000b", "a\rb", "a\u200Bb", new string('a', 257), "\uD800" }) {
            Set(cfg, "SpeechModel", bad);
            Reject(() => Invoke(cfg, "Validate", true), "invalid model ID");
        }
        foreach (string id in new[] { "qwen/qwen:7b", "自定义/模型-0.1", new string('a', 256) }) {
            Set(cfg, "SpeechModel", id); Invoke(cfg, "Validate", true);
        }
        Require((string)Invoke(Config, "NormalizeUrl", "https://api.anthropic.com/", "anthropic") == "https://api.anthropic.com/v1" &&
            (string)Invoke(Config, "NormalizeUrl", "https://generativelanguage.googleapis.com/", "gemini") == "https://generativelanguage.googleapis.com/v1beta" &&
            (string)Invoke(Config, "NormalizeUrl", "https://api.deepseek.com/chat/completions/", "deepseek") == "https://api.deepseek.com",
            "provider base URLs");
        Require((string)Invoke(Config, "PastedModel", "https://host.invalid/v1beta/models/acme-1:generateContent", "gemini") == "acme-1" &&
            (string)Invoke(Config, "PastedModel", "https://host.invalid/v1beta/models/../acme-1:generateContent", "gemini") == "" &&
            (string)Invoke(Config, "PastedModel", "https://host.invalid/v1beta/models/acme-1:generateContent", "chat") == "",
            "paste Gemini model ID");
        Set(cfg, "ChatFormat", "responses"); Invoke(cfg, "Validate", false);
        foreach (string incompatible in new[] { "anthropic", "deepseek", "gemini", "unknown" }) {
            Set(cfg, "ChatFormat", incompatible);
            Reject(() => Invoke(cfg, "Validate", false), "incompatible shared account");
        }
        Set(cfg, "Shared", false); Set(cfg, "ChatKey", ChatSecret);
        Reject(() => Invoke(cfg, "Validate", false), "unknown format");
        Set(cfg, "SpeechFormat", "chat");
        Reject(() => Invoke(cfg, "Validate", true), "chat endpoint used for speech");
        Set(cfg, "ChatFormat", "transcribe");
        Reject(() => Invoke(cfg, "Validate", false), "speech endpoint used for chat");
        Set(cfg, "ChatFormat", "gemini"); Set(cfg, "SpeechFormat", "gemini");
        Set(cfg, "Shared", true);
        foreach (string bad in new[] { "..", ".", "models/../private", "models/", "a?x", "a%20b", "a\\b", "a:b" }) {
            Set(cfg, "ChatModel", bad);
            Reject(() => Invoke(cfg, "Validate", false), "invalid Gemini ID");
        }
        Set(cfg, "ChatModel", "models/custom-1.0_beta"); Invoke(cfg, "Validate", false);
        Set(cfg, "SpeechUrl", "https://example.invalid/v1/models/unsafe/subpath:generateContent");
        Reject(() => Invoke(cfg, "Validate", false), "invalid Gemini endpoint");
    }

    static string Request(NetworkStream stream, byte[] expectedWave = null)
    {
        stream.ReadTimeout = 5000;
        var header = new StringBuilder();
        while (header.Length < 8192) {
            int next = stream.ReadByte();
            if (next < 0) throw new EndOfStreamException();
            header.Append((char)next);
            if (next == '\n' && header.ToString().EndsWith("\r\n\r\n")) break;
        }
        int size = header.ToString().StartsWith("GET ") ? 0 : -1;
        foreach (string line in header.ToString().Split('\n')) {
            if (line.StartsWith("Content-Length:", StringComparison.OrdinalIgnoreCase))
                size = Int32.Parse(line.Substring(15).Trim(), CultureInfo.InvariantCulture);
        }
        Require(size >= 0 && size < 65536, "unexpected content length");
        byte[] body = new BinaryReader(stream).ReadBytes(size);
        if (expectedWave != null) {
            int start = Encoding.ASCII.GetString(body).IndexOf("RIFF", StringComparison.Ordinal);
            Require(start > 0 && body.Skip(start).Take(expectedWave.Length).SequenceEqual(expectedWave) &&
                Encoding.ASCII.GetString(body, start + expectedWave.Length, 4) == "\r\n--", "multipart WAV bytes changed");
        }
        return header.ToString() + Encoding.UTF8.GetString(body);
    }

    static string Send(object cfg, string field, Func<Task<string>> call, string response, string expected, int status = 200,
        string marker = "", string path = "/v1/", byte[] expectedWave = null)
    {
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try {
            int port = ((IPEndPoint)listener.LocalEndpoint).Port;
            Set(cfg, field, "http://127.0.0.1:" + port + path);
            Task<string> result = call();
            if (!SpinWait.SpinUntil(() => listener.Pending() || result.IsCompleted, 5000) || !listener.Pending()) {
                result.GetAwaiter().GetResult(); throw new Exception("no request");
            }
            using (var client = listener.AcceptTcpClient())
            using (var stream = client.GetStream()) {
                string request = Request(stream, expectedWave);
                byte[] content = Encoding.UTF8.GetBytes(response);
                var headers = "HTTP/1.1 " + status + " Response\r\nContent-Type: application/json\r\nConnection: close\r\n" +
                    (status == 307 ? "Location: http://127.0.0.1:1/other\r\n" : "") +
                    "Content-Length: " + content.Length + "\r\n\r\n";
                byte[] prefix = Encoding.ASCII.GetBytes(headers);
                stream.Write(prefix, 0, prefix.Length);
                stream.Write(content, 0, content.Length);
                if (expected == null) Reject(() => result.GetAwaiter().GetResult(), "bad response", marker);
                else Require(result.GetAwaiter().GetResult() == expected, "wrong response");
                return request;
            }
        } finally { listener.Stop(); }
    }

    static T DraftField<T>(object proposal, string key)
    {
        return (T)proposal.GetType().GetField(key, BindingFlags.Instance | BindingFlags.NonPublic).GetValue(proposal);
    }

    static void DictationLanguages()
    {
        // This tests the transport and draft, not provider accuracy. The mock returns a
        // known transcript for a half-second test tone encoded by the actual WAV writer.
        var pcm = new byte[16000];
        using (var writer = new BinaryWriter(new MemoryStream(pcm)))
            for (int i = 0; i < pcm.Length / 2; i++) writer.Write((short)(6000 * Math.Sin(2 * Math.PI * 440 * i / 16000)));
        var wave = (byte[])Invoke(Recorder, "Wave", pcm, pcm.Length);
        var language = App.GetType("Dayfold.UiLang", true);
        var draft = App.GetType("Dayfold.VoiceDraft", true);
        var now = new DateTimeOffset(2027, 1, 1, 9, 0, 0, TimeSpan.FromHours(8));
        var samples = new[] {
            new { Text = "Starting January 4th 2027, review notes every other Monday at 3 pm, three times. Put it in Study. It's urgent. Remind me 15 minutes before. Read, then summarize.",
                Title = "Review notes", List = "Study", First = "Read", Second = "Summarize" },
            new { Text = "从2027年1月4日起，隔周一下午三点复习笔记，共三次。放入学习清单，紧急，提前十五分钟提醒。先阅读，再总结。",
                Title = "复习笔记", List = "学习", First = "阅读", Second = "总结" },
            new { Text = "從2027年1月4日起，隔週一下午三點複習筆記，共三次。放入學習清單，緊急，提前十五分鐘提醒。先閱讀，再總結。",
                Title = "複習筆記", List = "學習", First = "閱讀", Second = "總結" }
        };
        foreach (var locale in new[] { "zh", "zh-Hant", "en" }) {
            Invoke(language, "Select", locale);
            string prompt = (string)Invoke(draft, "Prompt", now);
            foreach (bool gemini in new[] { false, true })
            foreach (var sample in samples) {
                string context = locale + " / " + (gemini ? "Gemini" : "OpenAI") + " / " + sample.List;
                var cfg = Activator.CreateInstance(Config);
                Set(cfg, "Shared", false);
                Set(cfg, "SpeechFormat", gemini ? "gemini" : "transcribe");
                Set(cfg, "SpeechModel", "audio-test");
                Set(cfg, "ChatModel", "task-test");
                var speechReply = gemini ? "{\"candidates\":[{\"finishReason\":\"STOP\",\"content\":{\"parts\":[{\"text\":\"" +
                    sample.Text + "\"}]}}]}" : "{\"text\":\"" + sample.Text + "\"}";
                Task<string> speech = null;
                string request = Send(cfg, "SpeechUrl", () => speech =
                    (Task<string>)Invoke(Service, "TranscribeAsync", cfg, wave, CancellationToken.None),
                    speechReply, sample.Text, expectedWave: gemini ? null : wave);
                Require(gemini ? request.Contains(Convert.ToBase64String(wave)) && !request.Contains("\"languageCode\"") &&
                    !request.Contains("\"language\"") : !request.Contains("name=\"language\"") && !request.Contains("name=language"),
                    context + ": speech language must not be pinned to the UI");
                string answer = "{\"title\":\"" + sample.Title + "\",\"list\":\"" + sample.List +
                    "\",\"date\":\"2027-01-04\",\"time\":\"15:00\",\"priority\":2,\"reminderMinutes\":15," +
                    "\"repeat\":\"weekly\",\"interval\":2,\"weekdays\":[1],\"count\":3,\"steps\":[\"" +
                    sample.First + "\",\"" + sample.Second + "\"]}";
                string completion = "{\"choices\":[{\"finish_reason\":\"stop\",\"message\":{\"content\":\"" +
                    answer.Replace("\"", "\\\"") + "\"}}]}";
                Task<string> parse = null;
                request = Send(cfg, "ChatUrl", () => parse =
                    (Task<string>)Invoke(Service, "ParseAsync", cfg, prompt, speech.Result, CancellationToken.None),
                    completion, answer);
                // JavaScriptSerializer escapes some characters, including apostrophes.
                string json = request.Substring(request.IndexOf("\r\n\r\n", StringComparison.Ordinal) + 4);
                var body = (Dictionary<string,object>)Invoke(Service, "ReadObject", Encoding.UTF8.GetBytes(json));
                var messages = ((object[])body["messages"]).Cast<Dictionary<string,object>>().ToArray();
                Require(messages.Length == 2 && (string)messages[0]["content"] == prompt &&
                    (string)messages[1]["content"] == sample.Text && prompt.Contains("2027-01-01 Friday 09:00 +08:00") &&
                    !request.Contains("{{NOW}}") && !request.Contains("RIFF"), context + ": transcript and local clock");
                object proposal = Invoke(draft, "Parse", parse.Result, null);
                Require(DraftField<string>(proposal, "Title") == sample.Title && DraftField<string>(proposal, "ListName") == sample.List &&
                    DraftField<int>(proposal, "Priority") == 2 && DraftField<int>(proposal, "Reminder") == 15 &&
                    DraftField<string[]>(proposal, "Steps").SequenceEqual(new[] { sample.First, sample.Second }),
                    context + ": task details and original script");
                var rule = DraftField<TodoItem>(proposal, "Rule");
                rule.Due = DateTime.ParseExact(DraftField<string>(proposal, "Date") + " " + DraftField<string>(proposal, "Time"),
                    "yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
                var start = new DateTime(2027, 1, 4, 15, 0, 0);
                Require(rule.Repeat == "weekly" && rule.RepeatWeekdays == 2 && rule.RepeatInterval == 2 &&
                    TaskRecurrence.Preview(rule, 5).SequenceEqual(new[] { start, start.AddDays(14), start.AddDays(28) }),
                    context + ": recurring deadlines");
            }
        }
        Invoke(language, "Select", "zh");
        Console.WriteLine("PASS  Mocked English and Mandarin dictation (both scripts), two speech formats, three UI languages");
    }

    static void SpeechHints()
    {
        foreach (var host in new[] { "api.openai.com", "api.openai.com.example.test" })
        foreach (var model in new[] { "gpt-transcribe", "gpt-4o-transcribe", "gpt-4o-mini-transcribe", "whisper-1", "gpt-4o-transcribe-diarize", "custom" }) {
            var cfg = Activator.CreateInstance(Config);
            Set(cfg, "SpeechKey", SpeechSecret); Set(cfg, "SpeechModel", model);
            Set(cfg, "SpeechUrl", "https://" + host + "/v1");
            var endpoint = Invoke(cfg, "Resolve", true, false, false);
            using (var form = (IDisposable)Invoke(Service, "SpeechForm", endpoint, new byte[100])) {
                var read = (Task<string>)form.GetType().GetMethod("ReadAsStringAsync", Type.EmptyTypes).Invoke(form, null);
                string body = read.GetAwaiter().GetResult();
                bool supported = host == "api.openai.com" && model.EndsWith("-transcribe", StringComparison.Ordinal);
                Require(body.Contains("Mandarin, English") == supported && !body.Contains("name=\"language\"") &&
                        !body.Contains("name=language") && !body.Contains(SpeechSecret), "unexpected hint " + host + " " + model);
            }
        }
    }

    static void ReuseConnection()
    {
        var cfg = Activator.CreateInstance(Config);
        Set(cfg, "Shared", false);
        Set(cfg, "SpeechKey", SpeechSecret); Set(cfg, "ChatKey", ChatSecret);
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try {
            string url = "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port + "/v1";
            Set(cfg, "SpeechUrl", url); Set(cfg, "ChatUrl", url);
            var speech = (Task<string>)Invoke(Service, "TranscribeAsync", cfg, new byte[2048], CancellationToken.None);
            Require(SpinWait.SpinUntil(() => listener.Pending(), 5000), "no transcription connection");
            using (var client = listener.AcceptTcpClient())
            using (var stream = client.GetStream()) {
                Action<string> respond = json => {
                    byte[] reply = Encoding.ASCII.GetBytes("HTTP/1.1 200 OK\r\nContent-Type: application/json\r\n" +
                        "Set-Cookie: session=previous\r\nConnection: keep-alive\r\nContent-Length: " + json.Length + "\r\n\r\n" + json);
                    stream.Write(reply, 0, reply.Length);
                };
                string first = Request(stream);
                Require(first.Contains("Bearer " + SpeechSecret) && !first.Contains(ChatSecret) && !first.Contains("name=prompt"), "wrong speech request");
                respond("{\"text\":\"test\"}");
                var chat = (Task<string>)Invoke(Service, "ParseAsync", cfg, "parse", speech.GetAwaiter().GetResult(), CancellationToken.None);
                string second = Request(stream);
                Require(second.Contains("Bearer " + ChatSecret) && !second.Contains(SpeechSecret) && !second.Contains("session=previous"),
                    "credentials or cookies crossed requests");
                respond("{\"choices\":[{\"message\":{\"content\":\"draft\"},\"finish_reason\":\"stop\"}]}");
                Require(chat.GetAwaiter().GetResult() == "draft", "keep-alive extraction");
            }
        } finally { listener.Stop(); }
    }

    static void Wire()
    {
        var cfg = Activator.CreateInstance(Config);
        Set(cfg, "Shared", false);
        Set(cfg, "SpeechKey", SpeechSecret); Set(cfg, "ChatKey", ChatSecret);
        Set(cfg, "SpeechModel", "recording-1"); Set(cfg, "ChatModel", "task-1");
        byte[] pcm = new byte[8192]; pcm[0] = 1; pcm[8000] = 99;
        byte[] wav = (byte[])Invoke(Recorder, "Wave", pcm, 8000);
        Require(wav.Length == 8044 && BitConverter.ToInt32(wav, 4) == 8036 && BitConverter.ToInt32(wav, 24) == 16000 &&
            BitConverter.ToInt32(wav, 40) == 8000 && wav[44] == 1, "wave duration / sample rate");
        using (var idle = (IDisposable)Activator.CreateInstance(Recorder)) {
            Reject(() => Invoke(idle, "Stop"), "stop without recording");
        }
        Func<Task<string>> speech = () => (Task<string>)Invoke(Service, "TranscribeAsync", cfg, wav, CancellationToken.None);
        string request = Send(cfg, "SpeechUrl", speech, "{\"text\":\"每周二下午三点\"}", "每周二下午三点");
        Require(request.StartsWith("POST /v1/audio/transcriptions ") && request.Contains("Bearer " + SpeechSecret) &&
            !request.Contains(ChatSecret) && request.Contains("multipart/form-data") && request.Contains("recording-1") &&
            request.Contains("audio/wav") && request.Contains("RIFF"), "transcription wire format");
        Func<Task<string>> chat = () => (Task<string>)Invoke(Service, "ParseAsync", cfg, "parse task", "每周二下午三点", CancellationToken.None);
        const string answer = "{\"choices\":[{\"message\":{\"content\":\"{\\\"time\\\":\\\"15:00\\\"}\"},\"finish_reason\":\"stop\"}]}";
        request = Send(cfg, "ChatUrl", chat, answer, "{\"time\":\"15:00\"}");
        Require(request.StartsWith("POST /v1/chat/completions ") && request.Contains("Bearer " + ChatSecret) &&
            !request.Contains(SpeechSecret) && request.Contains("application/json") && request.Contains("task-1") &&
            request.Contains("parse task") && request.Contains("每周二下午三点") && !request.Contains("RIFF"), "chat wire format");
        Set(cfg, "Shared", true);
        request = Send(cfg, "SpeechUrl", chat, answer, "{\"time\":\"15:00\"}");
        Require(request.Contains("Bearer " + SpeechSecret) && request.Contains("task-1") && !request.Contains(ChatSecret), "shared account");
        Send(cfg, "SpeechUrl", chat, "sensitive", null, 401, "401");
        Send(cfg, "SpeechUrl", speech, "sensitive", null, 307, "307");
        Send(cfg, "SpeechUrl", chat, "sensitive", null);
        Send(cfg, "SpeechUrl", chat, answer.Replace("stop", "length"), null);
        Send(cfg, "SpeechUrl", speech, "{\"text\":\"" + new string('x', 32001) + "\"}", null);
        Send(cfg, "SpeechUrl", speech, "{\"text\":\"Bearer " + SpeechSecret + "\"}", null);
        Reject(() => ((Task<string>)Invoke(Service, "ParseAsync", cfg, "task", new string('x', 32001), CancellationToken.None)).GetAwaiter().GetResult(), "long transcript");
        Reject(() => ((Task<string>)Invoke(Service, "TranscribeAsync", cfg, new byte[9600045], CancellationToken.None)).GetAwaiter().GetResult(), "long audio");
        var cancelled = (Task<string>)Invoke(Service, "TranscribeAsync", cfg, wav, new CancellationToken(true));
        Require(cancelled.IsCanceled, "cancel before transmission");

        const string responses = "{\"status\":\"completed\",\"output\":[{\"type\":\"reasoning\"}," +
            "{\"type\":\"message\",\"role\":\"assistant\",\"status\":\"completed\"," +
            "\"content\":[{\"type\":\"output_text\",\"text\":\"task\"},{\"type\":\"output_text\",\"text\":\"!\"}]}]}";
        Set(cfg, "ChatFormat", "responses");
        request = Send(cfg, "SpeechUrl", chat, responses, "task!", path: "/v1/audio/transcriptions");
        Require(request.StartsWith("POST /v1/responses ") && request.Contains("Bearer " + SpeechSecret) &&
            request.Contains("\"store\":false") && request.Contains("\"instructions\":\"parse task\"") &&
            request.Contains("\"input\":\"每周二下午三点\"") && !request.Contains(ChatSecret), "shared OpenAI Responses");
        Set(cfg, "Shared", false);
        request = Send(cfg, "ChatUrl", chat, responses, "task!", path: "/v1/responses/");
        Require(request.StartsWith("POST /v1/responses ") && request.Contains("Bearer " + ChatSecret), "Responses URL");
        Send(cfg, "ChatUrl", chat, responses.Replace("completed", "incomplete"), null);
        Send(cfg, "ChatUrl", chat, responses.Replace("output_text", "refusal"), null);

        Set(cfg, "ChatFormat", "deepseek"); Set(cfg, "ChatModel", "qwen/模型:7b");
        request = Send(cfg, "ChatUrl", chat, answer, "{\"time\":\"15:00\"}", path: "/chat/completions/");
        Require(request.StartsWith("POST /chat/completions ") && request.Contains("Bearer " + ChatSecret) &&
            request.Contains("qwen/模型:7b") && request.Contains("parse task"), "DeepSeek / custom model ID");

        const string claude = "{\"stop_reason\":\"end_turn\",\"content\":[{\"type\":\"thinking\",\"text\":\"ignored\"}," +
            "{\"type\":\"text\",\"text\":\"part\"},{\"type\":\"text\",\"text\":\"2\"}]}";
        Set(cfg, "ChatFormat", "anthropic"); Set(cfg, "ChatModel", "claude-test");
        request = Send(cfg, "ChatUrl", chat, claude, "part2", path: "/v1/messages/");
        Require(request.StartsWith("POST /v1/messages ") && request.Contains("x-api-key: " + ChatSecret) &&
            request.Contains("anthropic-version: 2023-06-01") && !request.Contains("Bearer") &&
            request.Contains("\"model\":\"claude-test\"") && request.Contains("\"max_tokens\":4096") &&
            request.Contains("\"system\":\"parse task\"") && request.Contains("每周二下午三点") &&
            !request.Contains(SpeechSecret), "Anthropic Messages");
        Send(cfg, "ChatUrl", chat, claude.Replace("end_turn", "max_tokens"), null);
        Send(cfg, "ChatUrl", chat, claude.Replace("end_turn", "refusal"), null);
        Send(cfg, "ChatUrl", chat, claude.Replace("part", ChatSecret), null);
        Send(cfg, "ChatUrl", chat, ChatSecret, null, 403, "403");

        const string gemini = "{\"candidates\":[{\"finishReason\":\"STOP\",\"content\":{\"parts\":[" +
            "{\"thought\":true,\"text\":\"ignored\"},{\"text\":\"answer\"}]}}]}";
        Set(cfg, "ChatFormat", "gemini"); Set(cfg, "ChatModel", "models/task-1");
        Set(cfg, "SpeechFormat", "gemini"); Set(cfg, "SpeechModel", "recording-1");
        request = Send(cfg, "ChatUrl", chat, gemini, "answer", path: "/v1beta/models/task-1:generateContent/");
        Require(request.StartsWith("POST /v1beta/models/task-1:generateContent ") && request.Contains("x-goog-api-key: " + ChatSecret) &&
            !request.Contains("Bearer") && request.Contains("\"systemInstruction\"") && request.Contains("parse task") &&
            request.Contains("每周二下午三点") && !request.Contains(SpeechSecret), "Gemini task extraction");
        request = Send(cfg, "SpeechUrl", speech, gemini, "answer", path: "/v1beta/models");
        Require(request.StartsWith("POST /v1beta/models/recording-1:generateContent ") && request.Contains("x-goog-api-key: " + SpeechSecret) &&
            !request.Contains("Bearer") && request.Contains("\"inlineData\"") && request.Contains("\"mimeType\":\"audio/wav\"") &&
            request.Contains(Convert.ToBase64String(wav)) && !request.Contains(ChatSecret), "Gemini audio");
        Set(cfg, "Shared", true);
        request = Send(cfg, "SpeechUrl", chat, gemini, "answer", path: "/v1beta/models/recording-1:generateContent");
        Require(request.StartsWith("POST /v1beta/models/task-1:generateContent ") &&
            request.Contains("x-goog-api-key: " + SpeechSecret) && !request.Contains(ChatSecret), "shared Gemini credentials");
        Send(cfg, "SpeechUrl", speech, gemini.Replace("STOP", "MAX_TOKENS"), null);
        Send(cfg, "SpeechUrl", chat, gemini.Replace("STOP", "SAFETY"), null);
        Send(cfg, "SpeechUrl", chat, "{\"candidates\":[]}", null);
        Send(cfg, "SpeechUrl", speech, gemini.Replace("answer", new string('x', 32001)), null);
        Send(cfg, "SpeechUrl", chat, gemini.Replace("answer", new string('x', 64001)), null);
    }

    static async Task<string> Models(object cfg, bool speech, CancellationToken token)
    {
        return String.Join("|", await (Task<string[]>)Invoke(Service, "ModelsAsync", cfg, speech, token));
    }

    static void Discovery()
    {
        var cfg = Activator.CreateInstance(Config);
        Set(cfg, "SpeechKey", SpeechSecret); Set(cfg, "ChatKey", ChatSecret);
        Set(cfg, "ChatModel", ""); Set(cfg, "SpeechModel", "");
        Func<Task<string>> list = () => Models(cfg, false, CancellationToken.None);
        const string data = "{\"data\":[{\"id\":\"qwen/qwen:7b\"},{\"id\":\"bad id\"},{\"id\":\"qwen/qwen:7b\"}," +
            "{\"id\":\"prefix-" + SpeechSecret + "\"},{\"id\":\"自定义\"},null,{}]}";
        string request = Send(cfg, "SpeechUrl", list, data, "qwen/qwen:7b|自定义", path: "/v1/audio/transcriptions");
        Require(request.StartsWith("GET /v1/models ") && request.Contains("Bearer " + SpeechSecret) &&
            !request.Contains(ChatSecret), "shared model discovery");
        Send(cfg, "SpeechUrl", () => Models(cfg, true, CancellationToken.None), data, "qwen/qwen:7b|自定义");
        Require((bool)Invoke(Service, "OpenAiTranscription", "whisper-1") &&
            (bool)Invoke(Service, "OpenAiTranscription", "gpt-4o-mini-transcribe") &&
            !(bool)Invoke(Service, "OpenAiTranscription", "gpt-4o-transcribe-diarize") &&
            !(bool)Invoke(Service, "OpenAiTranscription", "gpt-4o"), "OpenAI speech filter");

        Set(cfg, "Shared", false); Set(cfg, "ChatFormat", "anthropic");
        request = Send(cfg, "ChatUrl", list, "{\"data\":[{\"id\":\"claude-local\"}]}", "claude-local", path: "/v1/messages/");
        Require(request.StartsWith("GET /v1/models ") && request.Contains("x-api-key: " + ChatSecret) &&
            request.Contains("anthropic-version: 2023-06-01") && !request.Contains(SpeechSecret), "Claude discovery");
        Send(cfg, "ChatUrl", list, "{\"data\":[{\"id\":\"" + ChatSecret + "\"}]}", null);
        Send(cfg, "ChatUrl", list, "{\"data\":[]}", null);
        Send(cfg, "ChatUrl", list, "sensitive", null, 307, "307");
        Send(cfg, "ChatUrl", list, "sensitive", null, 429, "429");
        Send(cfg, "ChatUrl", list, "sensitive", null);

        Set(cfg, "ChatFormat", "gemini");
        request = Send(cfg, "ChatUrl", list, "{\"models\":[{\"name\":\"models/test-id\",\"supportedGenerationMethods\":[\"generateContent\"]}," +
            "{\"name\":\"models/no-text\",\"supportedGenerationMethods\":[\"embedContent\"]},{\"name\":\"models/../test\"}," +
            "{\"name\":\"test-id\"},{\"name\":\"models/other\"}]}", "test-id|other", path: "/v1beta/models/test-id:generateContent");
        Require(request.StartsWith("GET /v1beta/models ") && request.Contains("x-goog-api-key: " + ChatSecret), "Gemini discovery");
        Set(cfg, "ChatFormat", "deepseek");
        var ids = new StringBuilder("{\"data\":["); var expected = new StringBuilder();
        for (int i = 0; i < 300; i++) {
            if (i > 0) ids.Append(',');
            ids.Append("{\"id\":\"model-" + i + "\"}");
            if (i < 256) expected.Append((i > 0 ? "|" : "") + "model-" + i);
        }
        request = Send(cfg, "ChatUrl", list, ids.Append("]}").ToString(), expected.ToString(), path: "/models");
        Require(request.StartsWith("GET /models ") && request.Contains("Bearer " + ChatSecret), "capped DeepSeek discovery");
        var listener = new TcpListener(IPAddress.Loopback, 0);
        listener.Start();
        try {
            Set(cfg, "ChatUrl", "http://127.0.0.1:" + ((IPEndPoint)listener.LocalEndpoint).Port);
            using (var source = new CancellationTokenSource()) {
                var task = Models(cfg, false, source.Token);
                Require(SpinWait.SpinUntil(() => listener.Pending(), 5000), "no discovery request");
                using (var client = listener.AcceptTcpClient()) {
                    Request(client.GetStream());
                    source.Cancel();
                    Require(SpinWait.SpinUntil(() => task.IsCompleted, 5000) && task.IsCanceled, "interrupted discovery");
                }
            }
        } finally { listener.Stop(); }
    }

    static void Main()
    {
        AudioChecks();
        Storage(); Validation(); SpeechHints(); ReuseConnection(); Wire(); Discovery(); DictationLanguages();
        Console.WriteLine("Passed voice migration, encryption, endpoint validation, WAV, all provider formats, discovery and cancellation.");
    }
}
