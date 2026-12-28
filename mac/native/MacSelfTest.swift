#if CKY_SELF_TEST
import AppKit
import WebKit

// Installed only in the isolated self-test's URLSession. Exercise Foundation's
// real data delegate without contacting a campus service or resolving a host.
final class ScheduleFixtureProtocol: URLProtocol, @unchecked Sendable {
    private static let lock = NSLock()
    private static var requests = 0
    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }

    override func startLoading() {
        guard let url = request.url, url.host == "calendar.example.test", url.scheme == "https" else {
            client?.urlProtocol(self, didFailWithError: URLError(.unsupportedURL))
            return
        }
        var status = 200, chunks = [Data]()
        switch url.path {
        case "/semester":
            Self.lock.lock()
            Self.requests += 1
            let first = Self.requests == 1
            Self.lock.unlock()
            if first {
                chunks = [Data("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nPRODID:-//CKYTODO//QA//EN\r\nBEGIN:VEVENT\r\n".utf8),
                          Data("UID:semester\r\nDTSTAMP:20260101T000000Z\r\nDTSTART;VALUE=DATE:20300107\r\nSUMMARY:订阅讲座\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n".utf8)]
            } else { status = 503 }
        case "/oversize":
            chunks = [Data(repeating: 65, count: 1024 * 1024), Data(repeating: 66, count: 1024 * 1024 + 1)]
        case "/partial":
            status = 206
        case "/voice/audio/transcriptions":
            if request.httpMethod == "POST", request.value(forHTTPHeaderField: "Authorization") == "Bearer speech-probe",
               request.value(forHTTPHeaderField: "x-api-key") == nil, request.value(forHTTPHeaderField: "Cookie") == nil {
                chunks = [Data("{\"text\":".utf8), Data("\"明天练琴\"}".utf8)]
            } else { status = 401 }
        case "/voice/oversize":
            chunks = [Data(repeating: 65, count: 512 * 1024), Data([66])]
        case "/voice/pending":
            return // No response until the client cancels its task.
        case "/voice/chat/completions":
            if request.httpMethod == "POST", request.value(forHTTPHeaderField: "Authorization") == "Bearer parse-probe" {
                chunks = [Data(#"{"choices":[{"message":{"content":"{\"title\":\"练琴\"}"}}]}"#.utf8)]
            } else { status = 401 }
        case "/voice/models":
            if request.httpMethod == "GET", request.value(forHTTPHeaderField: "x-api-key") == "parse-probe",
               request.value(forHTTPHeaderField: "anthropic-version") == "2023-06-01",
               request.value(forHTTPHeaderField: "Authorization") == nil {
                chunks = [Data(#"{"data":[{"id":"custom:α"},{"id":"custom:α"},{"id":"a parse"},{"id":"leak-parse-probe"}]}"#.utf8)]
            } else { status = 401 }
        default:
            status = 404
        }
        guard let response = HTTPURLResponse(url: url, statusCode: status, httpVersion: "HTTP/1.1",
                                             headerFields: ["Content-Type": "text/calendar"]) else {
            client?.urlProtocol(self, didFailWithError: URLError(.badServerResponse))
            return
        }
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        for data in chunks { client?.urlProtocol(self, didLoad: data) }
        client?.urlProtocolDidFinishLoading(self)
    }

    override func stopLoading() {}
}

extension MacHost {
    func scheduleSelfTest() {
        var proposed = URLRequest(url: URL(string: "https://cdn.example.test/class.ics#week")!)
        for header in ["Authorization", "Cookie", "Referer"] {
            proposed.setValue("fixture", forHTTPHeaderField: header)
        }
        guard let next = ScheduleDownload.redirectedRequest(proposed),
              next.url?.absoluteString == "https://cdn.example.test/class.ics",
              next.httpMethod == "GET", !next.httpShouldHandleCookies,
              next.cachePolicy == .reloadIgnoringLocalCacheData,
              next.value(forHTTPHeaderField: "Cache-Control")?.contains("no-store") == true,
              ["Authorization", "Cookie", "Referer"].allSatisfy({ next.value(forHTTPHeaderField: $0) == nil }),
              ScheduleDownload.redirectedRequest(URLRequest(url: URL(string: "http://cdn.example.test/class.ics")!)) == nil else {
            failTest("Subscription redirect privacy policy")
        }
        DispatchQueue.main.asyncAfter(deadline: .now() + 110) {
            self.failTest("Timed out waiting for WebKit or the native store. Main ready: \(self.mainReady), widget ready: \(self.cardReady).")
        }
        Task { @MainActor in
            do {
                guard let root = self.testFolder, self.testing else { self.failTest("Missing isolated test folder") }
                try await Task.detached { try Self.verifyAccounts(root) }.value
                try await AccountAPIChecks.run()
                self.verifyVoice()
            } catch { self.failTest("Account checks: " + self.describe(error)) }
        }
    }

    private nonisolated static func verifyAccounts(_ root: URL) throws {
        let password = "isolated-test-✅"
        func local(_ name: String, _ create: Bool, _ value: String = "isolated-test-✅", avatar: Int = 4) throws -> AccountProfile {
            try AccountStore.local(root: root, username: name, password: value, create: create, avatar: avatar)
        }
        let first = try local("Ada", true), second = try local("李明", true, avatar: 23)
        let login = try local(" ada ", false)
        guard first.id == login.id, login.name == "Ada", login.avatar == 4, first.id != second.id,
              UUID(uuidString: first.id) != nil, first.directory != root,
              (try? local("ADA", true)) == nil, (try? local("Ada", false, "wrong password")) == nil,
              (try? local("Guest", true, "123")) == nil, (try? local("Guest", true, avatar: 24)) == nil,
              second.storedAvatar == 23, login.storedAvatar == 4 else { throw AccountStore.invalid }
        let index = first.directory.deletingLastPathComponent().appendingPathComponent("accounts.json")
        let contents = try PlannerFiles.readData(index, limit: 16_384, privateFile: true)
        let records = try JSONSerialization.jsonObject(with: contents) as? [[String: Any]]
        guard let rows = records, rows.count == 2, let salt = rows[0]["salt"] as? String,
              salt != rows[1]["salt"] as? String, Data(base64Encoded: salt)?.count == 16,
              contents.range(of: Data(password.utf8)) == nil else { throw AccountStore.invalid }
        let offline = AccountProfile.offline(root)
        let invalidAvatars: [Any] = [-1, 24, 2.5, true, "0", NSNull()]
        guard invalidAvatars.allSatisfy({ AccountStore.avatarID($0) == nil }),
              (0..<24).allSatisfy({ AccountStore.avatarID($0) == $0 }) else { throw AccountStore.invalid }
        try first.saveAvatar(22)
        try offline.saveAvatar(6)
        guard (try? first.saveAvatar(24)) == nil, (try? first.saveAvatar(-1)) == nil,
              login.storedAvatar == 22, AccountProfile.offline(root).storedAvatar == 6, second.storedAvatar == 23,
              try PlannerFiles.readData(index, limit: 16_384, privateFile: true) == contents else { throw AccountStore.invalid }
        for corrupt in ["", "24", "-1", "04", "3\n", "123"] {
            try PlannerFiles.writePrivate(Data(corrupt.utf8), to: first.directory.appendingPathComponent("avatar.txt"))
            guard first.storedAvatar == 4 else { throw AccountStore.invalid }
        }
        let a = try PlannerFiles(directory: first.directory), b = try PlannerFiles(directory: second.directory)
        try a.save("<test/>", recovery: false, restore: false)
        try PlannerFiles.writePrivate(Data("private".utf8), to: a.font)
        let empty = try b.read()
        guard empty.xml == nil, empty.backup == nil, !FileManager.default.fileExists(atPath: b.font.path),
              try a.read().xml == "<test/>" else { throw AccountStore.invalid }
        let known = CloudBaseline(revision: 2, digest: "previous")
        guard known.action(local: "edited", remote: "other", version: 3) == .conflict,
              known.action(local: "previous", remote: "other", version: 3) == .pull,
              known.action(local: "edited", remote: "previous", version: 2) == .push,
              known.action(local: "edited", remote: "edited", version: 3) == .accept,
              known.action(local: "previous", remote: nil, version: 0) == .conflict,
              CloudBaseline(revision: 0, digest: nil).action(local: "unsynced", remote: "other", version: 1) == .conflict
        else { throw AccountStore.invalid }
    }

    private func verifyVoicePCM() throws {
        func wave(_ samples: [Int16], padded: Bool = false) -> Data {
            let count = samples.count * 2
            var wav = Data("RIFF".utf8)
            withUnsafeBytes(of: UInt32(36 + count + (padded ? 10 : 0)).littleEndian) { wav.append(contentsOf: $0) }
            wav.append(contentsOf: "WAVEfmt ".utf8)
            wav.append(contentsOf: [16, 0, 0, 0, 1, 0, 1, 0, 128, 62, 0, 0, 0, 125, 0, 0, 2, 0, 16, 0])
            if padded {
                wav.append(contentsOf: "JUNK".utf8)
                wav.append(contentsOf: [1, 0, 0, 0, 255, 0])
            }
            wav.append(contentsOf: "data".utf8)
            withUnsafeBytes(of: UInt32(count).littleEndian) { wav.append(contentsOf: $0) }
            samples.withUnsafeBytes { wav.append(contentsOf: $0) }
            return wav
        }
        let frame = 320
        var input = [Int16](repeating: 0, count: frame * 200)
        for i in input.indices {
            let n = i / frame
            let level: Int16
            if n == 50 || n == 149 { level = 80 }
            else if (70..<90).contains(n) || (115..<130).contains(n) { level = n % 2 == 0 ? 1000 : 3000 }
            else { continue }
            input[i] = i % 80 < 40 ? level : -level
        }
        let keep = (35 * frame)..<(165 * frame)
        guard try VoicePCM.prepare(wave(input, padded: true)) == wave(input[keep].map { $0 * 3 }) else {
            failTest("PCM gain, edge padding, quiet syllables and interior pauses")
        }
        input[75 * frame] = .min
        guard try VoicePCM.prepare(wave(input)) == wave(Array(input[keep])) else { failTest("Full-scale PCM clipping") }
        var noise = [Int16](repeating: 0, count: frame * 80)
        for i in (30 * frame)..<(50 * frame) {
            let level: Int16 = i < 40 * frame ? 1024 : 2048
            noise[i] = i % 2 == 0 ? level : -level
        }
        var malformed = wave(input, padded: true)
        malformed[43] = 255  // JUNK chunk larger than file
        var stereo = wave(input)
        stereo[22] = 2
        guard try VoicePCM.prepare(wave(noise)) == wave(noise),
              try VoicePCM.prepare(malformed) == malformed, try VoicePCM.prepare(stereo) == stereo,
              (try? VoicePCM.prepare(wave([Int16](repeating: 0, count: 16_000), padded: true))) == nil else {
            failTest("PCM noise, unknown formats, malformed WAV and digital silence")
        }
    }

    private func verifyVoice() {
        do {
            try verifyVoicePCM()
            let fields: [String: Any] = ["shared": false, "speechUrl": "https://speech.example.test/v1/",
                "speechModel": "transcribe", "speechKey": "speech-probe", "chatModel": "draft",
                "chatUrl": "https://calendar.example.test/voice", "chatKey": "parse-probe"]
            let settings = try VoiceSettings().edited(fields)
            let changed = try settings.edited(settings.display.merging(["speechUrl": "https://other.example.test"]) { _, new in new })
            let local = try settings.edited(["shared": true, "speechUrl": "http://127.0.0.1:8080/v1", "chatModel": "draft"])
            guard settings.display["speechKey"] == nil, settings.display["chatKey"] == nil,
                  changed.speechKey.isEmpty, changed.chatKey == "parse-probe",
                  changed.display["canTranscribe"] as? Bool == false,
                  local.chatKey.isEmpty, local.display["canParse"] as? Bool == true else {
                failTest("Voice Keychain exposure or endpoint binding")
            }
            for address in ["http://127.0.0.1.example.test", "http://localhost@example.test",
                            "https://example.test?token=fake", "https://example.test/chat/completions", "file:///tmp"] {
                if (try? settings.edited(["speechUrl": address])) != nil { failTest("Unsafe voice URL") }
            }
            var audio = Data("RIFF....WAVE".utf8)
            audio.append(Data(repeating: 0, count: 32000))
            guard let clock = ISO8601DateFormatter().date(from: "2027-03-14T04:30:00Z"),
                  let eastern = TimeZone(identifier: "America/New_York") else { failTest("Voice clock setup") }
            let dated = try VoiceAPI.taskPrompt("{{NOW}}|{{DAYS}}", now: clock, timeZone: eastern)
            guard dated.hasPrefix("2027-03-13 Saturday 23:30:00 -05:00|2027-03-13 Saturday (6) 星期六, 2027-03-14 Sunday (0) 星期日, 2027-03-15 Monday (1) 星期一, "),
                  dated.hasSuffix("2027-03-26 Friday (5) 星期五"), dated.components(separatedBy: ", ").count == 14 else {
                failTest("Voice calendar through daylight saving time")
            }
            let speech = try VoiceAPI.transcription(settings, wav: audio)
            for model in ["gpt-transcribe", "gpt-4o-transcribe", "gpt-4o-mini-transcribe", "whisper-1", "gpt-4o-transcribe-diarize", "custom"] {
                for host in ["api.openai.com", "api.openai.com.example.test"] {
                    let probe = try settings.edited(["speechUrl": "https://\(host)/v1", "speechModel": model, "speechKey": "probe"])
                    let multipart = try VoiceAPI.transcription(probe, wav: audio).httpBody ?? Data()
                    let supported = host == "api.openai.com" && model.hasSuffix("-transcribe")
                    guard (multipart.range(of: Data("name=\"prompt\"".utf8)) != nil) == supported,
                          multipart.range(of: Data("name=\"language\"".utf8)) == nil else { failTest("Voice hint compatibility") }
                }
            }
            let chat = try VoiceAPI.parse(settings, text: "明天练琴")
            let body = try JSONSerialization.jsonObject(with: chat.httpBody ?? Data()) as? [String: Any]
            let messages = body?["messages"] as? [[String: String]]
            let transcript = try VoiceAPI.text(Data(#"{"text":" 明天练琴 "}"#.utf8), format: .transcribe, speech: true)
            guard speech.url?.absoluteString == "https://speech.example.test/v1/audio/transcriptions",
                  speech.value(forHTTPHeaderField: "Authorization") == "Bearer speech-probe",
                  speech.httpBody?.range(of: Data("name=\"language\"".utf8)) == nil,
                  speech.httpBody?.range(of: audio) != nil, !speech.httpShouldHandleCookies,
                  messages?.count == 2, messages?.first?["content"]?.contains("{{NOW}}") == false,
                  messages?.first?["content"]?.contains("{{DAYS}}") == false,
                  messages?.first?["content"]?.contains("Monday (1) 星期一") == true,
                  messages?.last?["content"] == transcript, body?["model"] as? String == "draft",
                  !chat.httpShouldHandleCookies, (try? VoiceAPI.text(Data("{}".utf8), format: .chat, speech: false)) == nil else {
                failTest("Voice request or response format")
            }
            try verifyVoiceProviders(settings, audio: audio)
            for phrase in ["Review notes every Monday at nine.", "每周一早上九点复习。", "每週一早上九點複習。"] {
                let reply = try JSONSerialization.data(withJSONObject: ["text": phrase])
                let dictated = try VoiceAPI.text(reply, format: .transcribe, speech: true)
                let parse = try VoiceAPI.parse(settings, text: dictated)
                let payload = try JSONSerialization.jsonObject(with: parse.httpBody ?? Data()) as? [String: Any]
                let parts = payload?["messages"] as? [[String: String]]
                guard parts?.last?["content"] == phrase else { failTest("Dictation language changed before extraction") }
            }
            let candidate = try settings.edited(["shared": false, "chatFormat": "anthropic",
                "chatUrl": "https://calendar.example.test/voice/messages"], listingSpeech: false)
            let models = try candidate.endpoint(speech: false, models: true)
            guard models.httpBody == nil, !models.httpShouldHandleCookies else { failTest("Voice discovery request") }
            let sameHost = try VoiceSettings().edited(["speechUrl": "https://calendar.example.test/voice",
                                                      "speechModel": "transcribe", "speechKey": "speech-probe"])
            try verifyVoiceTransport(speech: VoiceAPI.transcription(sameHost, wav: audio), chat: chat,
                                     models: models, local: local.endpoint(speech: false))
        } catch { failTest("Voice setup or prompt missing") }
    }

    private func verifyVoiceTransport(speech: URLRequest, chat: URLRequest, models: URLRequest, local: URLRequest) {
        let sessions = VoiceSessions(protocolClasses: [ScheduleFixtureProtocol.self])
        let api = sessions.session(for: speech), discovery = sessions.session(for: models)
        let loopback = sessions.session(for: local)
        guard sessions.session(for: chat) === api, discovery !== api, loopback !== api,
              loopback.configuration.connectionProxyDictionary?.isEmpty == true,
              api.configuration.timeoutIntervalForResource == chat.timeoutInterval,
              discovery.configuration.timeoutIntervalForResource == models.timeoutInterval,
              [api, discovery, loopback].allSatisfy({ session in
                  let config = session.configuration
                  return !config.httpShouldSetCookies && config.httpCookieStorage == nil &&
                      config.urlCredentialStorage == nil && config.urlCache == nil
              }) else { failTest("Voice session reuse, isolation or deadline") }

        // Mix cancellable and failing requests with two differently authenticated
        // uploads on the same origin, plus discovery on its own deadline.
        let pending = DispatchGroup()
        @discardableResult
        func probe(_ request: URLRequest, _ accepts: @escaping (Result<Data, Error>) -> Bool) -> URLSessionDataTask {
            pending.enter()
            let upload = VoiceUpload { result in
                let ok = accepts(result)
                DispatchQueue.main.async {
                    guard ok else { self.failTest("Voice transport fixture \(request.url?.path ?? "")") }
                    pending.leave()
                }
            }
            return upload.send(request, sessions: sessions)
        }
        var request = chat
        request.url = URL(string: "https://calendar.example.test/voice/pending")
        let cancelled = probe(request) { (try? $0.get()) == nil }
        probe(models) { (try? VoiceAPI.models($0.get(), format: .anthropic, key: "parse-probe", host: models.url?.host)) == ["custom:α"] }
        probe(speech) { (try? VoiceAPI.text($0.get(), format: .transcribe, speech: true)) == "明天练琴" }
        cancelled.cancel()
        request.url = URL(string: "https://calendar.example.test/voice/oversize")
        probe(request) { result in
            guard case .failure(let error) = result else { return false }
            return error.localizedDescription == VoiceAPI.invalidResponse.localizedDescription
        }
        request = chat
        request.setValue(nil, forHTTPHeaderField: "Authorization")
        probe(request) { (try? $0.get()) == nil }
        probe(chat) { (try? VoiceAPI.text($0.get(), format: .chat, speech: false)) == #"{"title":"练琴"}"# }
        pending.notify(queue: .main) {
            guard sessions.session(for: chat) === api else { self.failTest("Voice pool discarded a warm session") }
            self.waitForPages()
        }
    }

    private func verifyVoiceProviders(_ saved: VoiceSettings, audio: Data) throws {
        let legacy = #"{"speechUrl":"https://api.openai.com","speechModel":"whisper-1","speechKey":"probe","chatUrl":"","chatModel":"legacy","chatKey":"","shared":true}"#
        let migrated = try JSONDecoder().decode(VoiceSettings.self, from: Data(legacy.utf8))
        let responses = try migrated.edited(["speechUrl": "https://api.openai.com/v1/audio/transcriptions/",
            "speechModel": "whisper-1", "chatFormat": "responses", "chatModel": "gateway/小模型:1"])
        let restored = try JSONDecoder().decode(VoiceSettings.self, from: JSONEncoder().encode(responses))
        let request = try VoiceAPI.parse(restored, text: "task")
        let body = try JSONSerialization.jsonObject(with: request.httpBody ?? Data()) as? [String: Any]
        guard migrated.chatFormat == .chat, migrated.speechFormat == .transcribe,
              migrated.display["speechUrl"] as? String == "https://api.openai.com/v1",
              restored.speechKey == "probe", restored.chatFormat == .responses,
              request.url?.absoluteString == "https://api.openai.com/v1/responses",
              request.value(forHTTPHeaderField: "Authorization") == "Bearer probe",
              body?["store"] as? Bool == false, body?["input"] as? String == "task",
              body?["model"] as? String == "gateway/小模型:1", body?["instructions"] is String else {
            failTest("Voice settings migration or Responses format")
        }
        let claude = try saved.edited(["shared": false, "chatFormat": "anthropic",
            "chatUrl": "https://api.anthropic.com", "chatModel": "custom", "chatKey": "probe"])
        let messages = try VoiceAPI.parse(claude, text: "task")
        let content = try JSONSerialization.jsonObject(with: messages.httpBody ?? Data()) as? [String: Any]
        guard messages.url?.absoluteString == "https://api.anthropic.com/v1/messages",
              messages.value(forHTTPHeaderField: "x-api-key") == "probe",
              messages.value(forHTTPHeaderField: "Authorization") == nil,
              (content?["messages"] as? [[String: String]])?.first?["role"] == "user",
              content?["max_tokens"] as? Int == 4096, content?["system"] is String else {
            failTest("Anthropic request")
        }
        let deepseek = try saved.edited(["shared": false, "chatFormat": "deepseek",
            "chatUrl": "https://api.deepseek.com/chat/completions", "chatModel": "custom", "chatKey": "probe"])
        let deep = try VoiceAPI.parse(deepseek, text: "task")
        guard deep.url?.absoluteString == "https://api.deepseek.com/chat/completions",
              deep.value(forHTTPHeaderField: "Authorization") == "Bearer probe" else { failTest("DeepSeek request") }

        let google = try saved.edited(["shared": true, "speechFormat": "gemini", "chatFormat": "gemini",
            "speechUrl": "https://generativelanguage.googleapis.com/models/audio-id:generateContent",
            "speechKey": "google", "chatModel": "models/chat-id"])
        let recording = try VoiceAPI.transcription(google, wav: audio)
        let draft = try VoiceAPI.parse(google, text: "task")
        let inline = try JSONSerialization.jsonObject(with: recording.httpBody ?? Data()) as? [String: Any]
        let first = (inline?["contents"] as? [[String: Any]])?.first
        let part = (first?["parts"] as? [[String: Any]])?.last
        let media = part?["inlineData"] as? [String: String]
        guard recording.url?.path == "/v1beta/models/audio-id:generateContent",
              draft.url?.path == "/v1beta/models/chat-id:generateContent",
              draft.value(forHTTPHeaderField: "x-goog-api-key") == "google",
              recording.value(forHTTPHeaderField: "Authorization") == nil,
              media?["mimeType"] == "audio/wav", media?["data"] == audio.base64EncodedString() else {
            failTest("Gemini multimodal request")
        }
        let samples: [(VoiceFormat, String)] = [
            (.deepseek, #"{"choices":[{"message":{"reasoning_content":"skip","content":"answer"}}]}"#),
            (.responses, #"{"output":[{"type":"reasoning"},{"type":"message","content":[{"type":"output_text","text":"answer"}]}]}"#),
            (.anthropic, #"{"content":[{"type":"thinking","text":"skip"},{"type":"text","text":"answer"}],"stop_reason":"end_turn"}"#),
            (.gemini, #"{"candidates":[{"finishReason":"STOP","content":{"parts":[{"thought":true,"text":"skip"},{"text":"answer"}]}}]}"#)
        ]
        for (format, data) in samples {
            let answer = try VoiceAPI.text(Data(data.utf8), format: format, speech: false)
            if answer != "answer" { failTest("Unexpected provider reply") }
        }
        let incomplete = Data(#"{"status":"incomplete","output_text":"partial"}"#.utf8)
        let truncated = Data(#"{"stop_reason":"max_tokens","content":[{"type":"text","text":"partial"}]}"#.utf8)
        let reflected = Data(#"{"text":"unsafe speech-probe"}"#.utf8)
        guard (try? VoiceAPI.text(incomplete, format: .responses, speech: false)) == nil,
              (try? VoiceAPI.text(reflected, format: .transcribe, speech: true, key: "speech-probe")) == nil,
              (try? VoiceAPI.text(truncated, format: .anthropic, speech: false)) == nil else { failTest("Truncated API response") }
        let catalog = Data(#"{"models":[{"name":"models/embedding","supportedGenerationMethods":["embedContent"]},{"name":"models/good","supportedGenerationMethods":["generateContent"]},{"name":"../bad"}]}"#.utf8)
        let openAI = Data(#"{"data":[{"id":"gpt-test"},{"id":"whisper-1"},{"id":"gpt-transcribe"},{"id":"gpt-transcribe-diarize"}]}"#.utf8)
        let many = try JSONSerialization.data(withJSONObject: ["data": (0..<300).map { ["id": "test-\($0)"] }])
        guard try VoiceAPI.models(catalog, format: .gemini, key: "", host: nil) == ["good"],
              try VoiceAPI.models(openAI, format: .transcribe, key: "", host: "api.openai.com") == ["whisper-1", "gpt-transcribe"],
              try VoiceAPI.models(many, format: .chat, key: "", host: nil).count == 256 else { failTest("Model discovery bounds") }
        let invalid: [[String: Any]] = [
            ["speechFormat": "chat"], ["chatFormat": "anthropic", "shared": true],
            ["speechUrl": "https://example.test/../v1"], ["speechUrl": "https://example.test/a%2Fb"],
            ["speechUrl": "https://other.example.test", "speechKey": "speech-probe"],
            ["speechUrl": "https://example.test/models/models"], ["chatModel": "bad\nid"],
            ["chatModel": String(repeating: "😀", count: 129)],
            ["speechFormat": "gemini", "chatFormat": "gemini", "speechModel": "../bad"]
        ]
        for fields in invalid where (try? saved.edited(fields)) != nil { failTest("Unsafe voice provider configuration") }
        let changed = try saved.edited(["speechUrl": "https://other.example.test"], listingSpeech: true)
        guard (try? changed.endpoint(speech: true, models: true)) == nil else { failTest("Discovery key crossed origins") }
    }

    private func waitForPages() {
        guard mainReady && cardReady else {
            DispatchQueue.main.asyncAfter(deadline: .now() + 0.15) { self.waitForPages() }
            return
        }
        guard isBundledPage(mainView.url, in: mainView), isBundledPage(cardView.url, in: cardView),
              !isBundledPage(mainView.url, in: cardView), !isBundledPage(nil, in: mainView),
              canSendCommand("openMain", from: cardView),
              canSendCommand("fontRead", from: mainView), canSendCommand("fontRead", from: cardView),
              ["setLogin", "importBackup", "exportBackup", "fetchSchedule", "importFont", "selectFont", "removeFont", "openData", "widgetConfig",
               "switchAccount", "accountAvatar", "cloudRetry", "cloudUseLocal", "cloudUseRemote",
               "voiceConfig", "voiceSave", "voiceClear", "voiceModels", "voiceStart", "voiceStop", "voiceParse", "voiceCancel"].allSatisfy({
                  canSendCommand($0, from: mainView) && !canSendCommand($0, from: cardView)
              }) else { failTest("Unexpected document or widget command permissions.") }
        guard card.level.rawValue < NSWindow.Level.normal.rawValue, !card.canBecomeKey,
              card.collectionBehavior.contains(.canJoinAllSpaces),
              NSApp.mainMenu != nil, statusItem != nil else { failTest("Missing desktop or menu integration.") }
        guard let display = NSScreen.screens.first else { failTest("Missing interactive display.") }
        let x = Int(display.visibleFrame.minX - display.frame.minX) + 32
        let y = Int(display.frame.maxY - display.visibleFrame.maxY) + 32
        let seed = """
        await CKHost.change(s => {
            const listID = 'native-qa-list';
            s.lists.push({id:listID,title:'Native QA list',color:'#a882ff',due:null,hasDueTime:false});
            const t = CKModel.newTask(s, listID, null);
            t.id='native-qa-task'; t.title='Native QA task';
            t.due=CKModel.localISO(new Date(Date.now()-60000)); t.hasDueTime=true; t.reminderMinutes=0;
            s.tasks.push(t); s.widgetVisible=true;
            s.widgetX=\(x); s.widgetY=\(y);
            Object.assign(s.options,{widgetWidthDip:220,widgetHeightDip:160,fontScalePercent:150});
        });
        await CKHost.flush();
        return CKHost.state.tasks.some(t=>t.id==='native-qa-task');
        """
        evaluate(seed, in: mainView) { value in
            guard value as? Bool == true else { self.failTest("Task write was not acknowledged.") }
            self.tick()
            self.checkWidget(attempts: 40)
        }
    }

    private func checkWidget(attempts: Int) {
        let probe = """
        const today = document.querySelector('#dots .now');
        return Boolean(CKHost.state?.tasks.some(t=>t.id==='native-qa-task' && t.reminderSent)
          && document.body.textContent.includes('Native QA task') && today
          && getComputedStyle(today).backgroundColor === 'rgb(168, 130, 255)');
        """
        evaluate(probe, in: cardView) { value in
            if value as? Bool != true {
                guard attempts > 0 else { self.failTest("Widget task, reminder acknowledgement or current-day marker missing.") }
                DispatchQueue.main.asyncAfter(deadline: .now()+0.2) { self.checkWidget(attempts: attempts-1) }
                return
            }
            do {
                let committed = try self.files.read()
                guard committed.xml?.contains("Native QA task") == true,
                      committed.backup?.contains("Native QA task") == true else { self.failTest("Missing primary or rotated backup.") }
                try self.checkPrivateFiles()
            } catch { self.failTest(error.localizedDescription) }
            if let work = NSScreen.screens.first?.visibleFrame {
                guard abs(self.card.frame.minX-work.minX-32) <= 1.5,
                      abs(self.card.frame.maxY-work.maxY+32) <= 1.5 else {
                    self.failTest("The native widget did not restore its saved top-left position.")
                }
            }
            self.checkWidgetCalendar(attempts: 40)
        }
    }

    private func checkWidgetCalendar(attempts: Int) {
        let geometry = """
        const box=s=>{const r=document.querySelector(s).getBoundingClientRect();return [r.x,r.y,r.width,r.height];};
        const date=box('#date'),caption=box('.date-caption'),map=box('#dots');
        const center=r=>r[1]+r[3]/2;
        return {width:innerWidth,height:innerHeight,hidden:document.hidden,fixed:document.documentElement.classList.contains('fixed-height'),
            inlineHeader:date[0]+date[2]<caption[0] && caption[0]+caption[2]<map[0]
                && Math.abs(center(date)-center(map))<1 && Math.abs(center(caption)-center(map))<1,
            day:date,map:box('#dots i[data-day]'),drag:caption,bar:box('.bar'),add:box('#add'),card:box('#card')};
        """
        evaluate(geometry, in: cardView) { result in
            guard let rects = result as? [String: Any], let container = self.card.contentView else {
                self.failTest("Missing compact widget geometry.")
            }
            container.layoutSubtreeIfNeeded()
            let web = self.cardView!
            func hit(_ name: String) -> NSView? {
                guard let box = rects[name] as? [NSNumber], box.count == 4 else { return nil }
                let x = box[0].doubleValue + box[2].doubleValue/2
                let y = box[1].doubleValue + box[3].doubleValue/2
                let webPoint = NSPoint(x: web.bounds.minX+x, y: web.isFlipped ? web.bounds.minY+y : web.bounds.maxY-y)
                // NSView.hitTest takes a point in the receiver's superview coordinates.
                return container.hitTest(web.convert(webPoint, to: container.superview))
            }
            func hitsWeb(_ view: NSView?) -> Bool { view === web || view?.isDescendant(of: web) == true }
            func describe(_ view: NSView?) -> String {
                guard let view = view else { return "nil" }
                return "\(type(of: view))[\(view.identifier?.rawValue ?? "-")] frame=\(view.frame) bounds=\(view.bounds) flipped=\(view.isFlipped)"
            }
            let day = hit("day"), map = hit("map"), drag = hit("drag"), add = hit("add")
            guard (rects["width"] as? NSNumber)?.intValue == 220, rects["inlineHeader"] as? Bool == true,
                  hitsWeb(day), hitsWeb(map), hitsWeb(add),
                  drag?.identifier?.rawValue == "WidgetDragHandle" else {
                guard attempts > 0 else {
                    let children = container.subviews.map { describe($0) }.joined(separator: " | ")
                    let panel = self.card!
                    self.failTest("""
                    Compact native drag handle or calendar button missed its target.
                    CSS \(rects)
                    Panel frame=\(panel.frame) shown=\(panel.isVisible) occlusion=\(panel.occlusionState.rawValue) key=\(panel.isKeyWindow) scale=\(panel.backingScaleFactor)
                    Content \(describe(container)) parent=\(describe(container.superview))
                    Children \(children)
                    Hits day=\(describe(day)) map=\(describe(map)) drag=\(describe(drag)) add=\(describe(add))
                    """)
                }
                DispatchQueue.main.asyncAfter(deadline: .now()+0.1) { self.checkWidgetCalendar(attempts: attempts-1) }
                return
            }
            self.evaluate("const first=document.querySelector('#dots i[data-day]'); first.click(); return first.dataset.day", in: self.cardView) { day in
                guard let day = day as? String else { self.failTest("Missing widget calendar day.") }
                let verify = """
                const active=()=>document.querySelector('.calendar-pane .day.selected')?.dataset.date;
                for(let i=0;i<60 && active()!=='\(day)';i++)await new Promise(r=>setTimeout(r,50));
                if(active()!=='\(day)')throw Error('Widget date did not reach the main calendar');
                await CKHost.change(s=>Object.assign(s,CKModel.fresh())); await CKHost.flush();
                CKMain.action('today'); return true;
                """
                self.evaluate(verify, in: self.mainView) { _ in self.checkLanguage(.en) }
            }
        }
    }

    private func checkLanguage(_ target: MacLanguage) {
        let originalItem = statusItem
        let select = """
        if (!document.querySelector('#sheet').open) CKMain.action('settings');
        const selector = '#sheet [data-language="\(target.rawValue)"]';
        document.querySelector(selector).click();
        await CKHost.flush();
        for (let n=0; n<60; n++) {
            if (CKHost.state.options.language === '\(target.rawValue)' &&
                document.querySelector(selector)?.getAttribute('aria-pressed') === 'true') return true;
            await new Promise(r=>setTimeout(r,50));
        }
        return false;
        """
        evaluate(select, in: mainView) { saved in
            let expected = target == .traditional ? "新增任務" : target("新建任务", "New Task")
            guard saved as? Bool == true, self.language == target,
                  self.statusItem === originalItem,
                  self.statusItem?.menu?.item(withTitle: expected) != nil,
                  NSApp.mainMenu?.items.contains(where: { $0.submenu?.item(withTitle: expected) != nil }) == true,
                  self.card.title == target("CKYTODO 小组件", "CKYTODO Widget"),
                  self.xml?.contains("<Language>\(target.rawValue)</Language>") == true else {
                self.failTest("Language was not synchronized across settings, menus, widget and disk.")
            }
            let widget = "return CKHost.state.options.language === '\(target.rawValue)'"
            self.evaluate(widget, in: self.cardView) { value in
                guard value as? Bool == true else { self.failTest("Language not propagated to the desktop widget.") }
                if target == .en { self.checkLanguage(.traditional); return }
                if target == .traditional { self.checkLanguage(.zh); return }
                self.evaluate("document.querySelector('#sheet [data-close]').click(); return true", in: self.mainView) { _ in
                    self.runExtraChecks()
                }
            }
        }
    }

    private func checkPrivateFiles() throws {
        let root = files.directory.appendingPathComponent("storage-checks")
        let store = try PlannerFiles(directory: root)
        try checkFonts(store)
        let fm = FileManager.default
        let original = "<snapshot>first</snapshot>", restored = "<snapshot>second</snapshot>"
        try store.save(original, recovery: false, restore: false)
        try store.save(restored, recovery: false, restore: true)
        let entries = try fm.contentsOfDirectory(at: root, includingPropertiesForKeys: nil)
        let snapshots = entries.filter { $0.lastPathComponent.hasPrefix("before-restore") }
        guard snapshots.count == 2 else { failTest("Missing pre-restore snapshots.") }
        for file in snapshots + [store.primary, store.backup] {
            let attributes = try fm.attributesOfItem(atPath: file.path)
            let content = try PlannerFiles.readData(file, limit: 512)
            guard (attributes[.posixPermissions] as? NSNumber)?.intValue == 0o600,
                  content == Data((file == store.primary ? restored : original).utf8)
            else { failTest("Private store snapshot permissions or contents changed.") }
        }
        let withTrash = "<snapshot><Trash>expired</Trash></snapshot>"
        try store.save(withTrash, recovery: false, restore: false, cleanBackup: withTrash)
        let moved = try store.read()
        guard moved.xml == withTrash, moved.backup == withTrash else { failTest("Backup missed the deletion.") }
        try store.save(restored, recovery: false, restore: true, archiveXML: original, cleanBackup: original)
        let clean = try store.read()
        guard clean.xml == restored, clean.backup == original else { failTest("Backup cleanup failed.") }
        let newFiles = try fm.contentsOfDirectory(at: root, includingPropertiesForKeys: nil)
        let cleaned = newFiles.filter { $0.lastPathComponent.hasPrefix("before-restore") && !snapshots.contains($0) }
        guard cleaned.count == 2 else { failTest("Missing sanitized snapshots.") }
        for file in cleaned {
            let data = try PlannerFiles.readData(file, limit: 512)
            guard data == Data(original.utf8) else { failTest("A restore archive retained deleted data.") }
        }
        do {
            _ = try PlannerFiles.readData(root, limit: 512)
            failTest("A directory was accepted as an import file.")
        } catch MacError.message(_, _) { /* expected */ }
        let emptyDirectory = root.appendingPathComponent("existing-folder")
        try fm.createDirectory(at: emptyDirectory, withIntermediateDirectories: false)
        do {
            try PlannerFiles.writePrivate(Data(original.utf8), to: emptyDirectory)
            failTest("A directory was replaced by a backup export.")
        } catch let e as NSError where e.domain == NSPOSIXErrorDomain { /* expected */ }
        let leftovers = try fm.contentsOfDirectory(atPath: root.path)
        guard !leftovers.contains(where: { $0.hasSuffix(".tmp") }) else { failTest("A failed export left temporary data.") }
    }

    private func checkFonts(_ store: PlannerFiles) throws {
        guard let sample = Bundle.main.url(forResource: "SpaceMono-Regular", withExtension: "ttf", subdirectory: "web/fonts")
        else { failTest("Missing embedded font.") }
        var fonts = try LocalFonts.load(store)
        let id = try fonts.add(sample, to: store)
        let repeated = try fonts.add(sample, to: store)
        guard id == repeated, fonts.imported.count == 1 else { failTest("Duplicate local font.") }
        do {
            _ = try fonts.read(id, in: store, widget: true)
            failTest("Widget could load unselected font.")
        } catch MacError.message(_, _) { }
        try fonts.select(id, language: .traditional, installed: [], in: store)
        let invalid = store.directory.appendingPathComponent("invalid.otf")
        try Data("OTTO".utf8).write(to: invalid)
        do {
            _ = try fonts.add(invalid, to: store)
            failTest("Invalid font accepted.")
        } catch MacError.message(_, _) { }
        do {
            try fonts.remove(id, in: store)
            failTest("Active font removed.")
        } catch MacError.message(_, _) { }
        fonts = try LocalFonts.load(store)
        let original = try Data(contentsOf: sample)
        guard fonts.selected == ["zh-Hant": id], try fonts.read(id, in: store, widget: true) == original
        else { failTest("Local font selection failed to persist.") }
        try fonts.select("", language: .traditional, installed: [], in: store)
        try fonts.remove(id, in: store)
        guard try LocalFonts.load(store).imported.isEmpty else { failTest("Font still present after removal.") }
    }

    private func runExtraChecks() {
        let args = CommandLine.arguments
        if let flag = args.firstIndex(of: "--self-test"),
           let url = Bundle.main.url(forResource: "NativeSelfTest", withExtension: "js") {
            do {
                let stamp = DateFormatter()
                stamp.locale = Locale(identifier: "en_US_POSIX")
                stamp.dateFormat = "yyyyMMdd"
                let day = stamp.string(from: Date())
                let timetable = [
                    "BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//CKYTODO//QA//EN", "BEGIN:VEVENT",
                    "UID:qa-lecture@ckytodo", "DTSTAMP:20260101T000000Z", "DTSTART:\(day)T100000",
                    "DTEND:\(day)T113000", "RRULE:FREQ=WEEKLY;COUNT=2", "SUMMARY:音乐基础",
                    "LOCATION:教室 A", "END:VEVENT", "END:VCALENDAR"
                ].joined(separator: "\r\n")
                let plain = files.directory.appendingPathComponent("课表.ics")
                try timetable.write(to: plain, atomically: true, encoding: .utf8)
                testScheduleSelections = [plain] + args.dropFirst(flag + 1).map { URL(fileURLWithPath: $0) }
                let script = try String(contentsOf: url, encoding: .utf8)
                evaluate(script, in: mainView) { result in
                    if let ok = result as? Bool, !ok { self.failTest("Application-level fixture returned false.") }
                    self.finishTest()
                }
            } catch { failTest(error.localizedDescription) }
        } else { failTest("Missing bundled test fixture.") }
    }

    private func evaluate(_ script: String, in view: WKWebView, then next: @escaping (Any?) -> Void) {
        view.callAsyncJavaScript(script, arguments: [:], in: nil, in: .page) { result in
            switch result {
            case .success(let value): next(value)
            case .failure(let error): self.failTest("\(error) \((error as NSError).userInfo)")
            }
        }
    }

    private func finishTest() {
        guard let root = testFolder, root.deletingLastPathComponent().standardizedFileURL == FileManager.default.temporaryDirectory.standardizedFileURL,
              root.lastPathComponent.hasPrefix("CKYTODO-QA-") else { failTest("Unexpected self-test data directory.") }
        do { try FileManager.default.removeItem(at: root) } catch { failTest(error.localizedDescription) }
        print("PASS  Real WKWebViews, native menus, desktop-level window, native write/backup, reminder acknowledgement, task and widget synchronization.")
        exit(0)
    }
}
#endif
