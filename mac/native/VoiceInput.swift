import AVFoundation
import Foundation

private final class VoiceCapture: NSObject, AVAudioRecorderDelegate {
    private let directory: URL
    private let recorder: AVAudioRecorder
    private var closed = false
    var interrupted: (() -> Void)?

    init(in root: URL) throws {
        let dir = root.appendingPathComponent("CKYTODO-" + UUID().uuidString)
        try FileManager.default.createDirectory(at: dir, withIntermediateDirectories: false, attributes: [.posixPermissions: 0o700])
        directory = dir
        do {
            let options: [String: Any] = [AVFormatIDKey: kAudioFormatLinearPCM, AVSampleRateKey: 16_000,
                AVNumberOfChannelsKey: 1, AVLinearPCMBitDepthKey: 16, AVLinearPCMIsFloatKey: false,
                AVLinearPCMIsBigEndianKey: false]
            recorder = try AVAudioRecorder(url: dir.appendingPathComponent("task.wav"), settings: options)
        } catch {
            try? FileManager.default.removeItem(at: dir)
            throw error
        }
        super.init()
        recorder.delegate = self
    }

    func start() -> Bool { recorder.record(forDuration: 300) }

    func finish() throws -> Data {
        defer { discard() }
        recorder.delegate = nil
        recorder.stop()
        return try PlannerFiles.readData(recorder.url, limit: 10_000_000, privateFile: true)
    }

    func discard() {
        guard !closed else { return }
        closed = true
        recorder.delegate = nil
        recorder.stop()
        try? FileManager.default.removeItem(at: directory)
    }

    deinit { discard() }

    func audioRecorderDidFinishRecording(_ recorder: AVAudioRecorder, successfully flag: Bool) {
        // A successful five-minute stop waits for an explicit upload or cancel.
        if !flag { interrupted?() }
    }

    func audioRecorderEncodeErrorDidOccur(_ recorder: AVAudioRecorder, error: Error?) { interrupted?() }
}

final class VoiceInput {
    private let testing: Bool
    private let language: () -> MacLanguage
    private let emit: ([String: Any]) -> Void
    private let settingsQueue = DispatchQueue(label: "CKYTODO.voice.settings", qos: .userInitiated)
    private let store: VoiceKeychain
    private var capture: VoiceCapture?
    private var stoppedAt: Date?
    private var target: VoiceSettings?
    private var pendingAudio: (request: URLRequest, format: VoiceFormat, key: String)?
    private var active: UUID?
    private var task: URLSessionDataTask?
    private let recordingError = MacError.message("录音失败，请检查麦克风和系统权限。", "Could not record. Check the microphone and permissions.")

    init(testing: Bool, profile: String, language: @escaping () -> MacLanguage, emit: @escaping ([String: Any]) -> Void) {
        self.testing = testing
        self.store = VoiceKeychain(profile: profile)
        self.language = language
        self.emit = emit
    }

    private func fail(_ id: String, _ error: Error, retry: Bool = false) {
        let reason = (error as? MacError) ?? .message("语音输入失败，请重试。", "Voice input failed. Try again.")
        emit(["type": "voiceResult", "id": id, "ok": false, "retry": retry,
              "message": reason.description(in: language())])
    }

    func cancel(notify: Bool = false, reason: MacError? = nil) {
        guard notify || active != nil || capture != nil || pendingAudio != nil else { return }
        active = nil
        task?.cancel()
        task = nil
        capture?.discard()
        capture = nil
        target = nil
        pendingAudio = nil
        if notify {
            var event: [String: Any] = ["type": "voiceCancelled"]
            if let reason = reason { event["message"] = reason.description(in: language()) }
            emit(event)
        }
    }

    func command(_ name: String, _ payload: [String: Any], visible: Bool) {
        if name == "voiceCancel" { cancel(); return }
        guard let id = payload["id"] as? String, !id.isEmpty, id.utf8.count <= 128 else { return }
        if !visible && ["voiceStart", "voiceStop", "voiceParse", "voiceModels"].contains(name) {
            cancel(notify: true)
            fail(id, recordingError)
            return
        }
        if testing {
            // A native smoke run must never touch the user's microphone, network or Keychain.
            if name == "voiceConfig" {
                emit(["type": "voiceResult", "id": id, "ok": true, "config": VoiceSettings().display])
            } else { fail(id, recordingError) }
            return
        }
        if name == "voiceConfig" || name == "voiceSave" || name == "voiceClear" {
            if name != "voiceConfig" { cancel(notify: true) }
            let fields = payload["config"] as? [String: Any]
            settingsQueue.async { [store] in
                let result = Result { () throws -> VoiceSettings in
                    if name == "voiceClear" { try store.clear(); return VoiceSettings() }
                    let current = try store.read()
                    if name == "voiceConfig" { return current }
                    guard let fields = fields else { throw VoiceAPI.invalidResponse }
                    let settings = try current.edited(fields)
                    try store.write(settings)
                    return settings
                }
                DispatchQueue.main.async {
                    switch result {
                    case .success(let settings):
                        self.emit(["type": "voiceResult", "id": id, "ok": true, "config": settings.display])
                    case .failure(let error): self.fail(id, error)
                    }
                }
            }
            return
        }

        guard active == nil, (capture != nil || pendingAudio != nil) == (name == "voiceStop") else {
            fail(id, MacError.message("请先结束当前操作，再重试。", "Finish the current operation and try again."))
            return
        }
        let token = UUID()
        active = token
        if name == "voiceStop" {
            // A retry reuses the exact request, including its original destination.
            if pendingAudio != nil { sendAudio(id: id, token: token); return }
            do {
                guard let capture = capture, let settings = target else { throw recordingError }
                stoppedAt = Date()
                let wav = try capture.finish()
                self.capture = nil
                target = nil
                // Analyse and encode even a five-minute recording off the UI thread.
                settingsQueue.async {
                    let request = Result { try VoiceAPI.transcription(settings, wav: VoicePCM.prepare(wav)) }
                    DispatchQueue.main.async {
                        guard self.active == token else { return }
                        switch request {
                        case .success(let value):
                            self.pendingAudio = (value, settings.speechFormat, settings.speechKey)
                            self.sendAudio(id: id, token: token)
                        case .failure(let error): self.cancel(); self.fail(id, error)
                        }
                    }
                }
            } catch { cancel(); fail(id, error) }
            return
        }

        let text = payload["text"] as? String ?? ""
        settingsQueue.async { [store] in
            let result = Result { try store.read() }
            DispatchQueue.main.async {
                guard self.active == token else { return }
                do {
                    let settings = try result.get()
                    if name == "voiceStart" {
                        _ = try settings.endpoint(speech: true)
                        _ = try settings.endpoint(speech: false)
                        self.start(settings, id: id, token: token)
                    } else if name == "voiceModels" {
                        guard let speech = payload["speech"] as? Bool,
                              let fields = payload["config"] as? [String: Any] else { throw VoiceAPI.invalidResponse }
                        let candidate = try settings.edited(fields, listingSpeech: speech)
                        let request = try candidate.endpoint(speech: speech, models: true)
                        let format = speech ? candidate.speechFormat : candidate.chatFormat
                        let key = candidate.key(speech: speech)
                        let host = request.url?.host
                        self.send(request, id: id, token: token) { data in
                            ["models": try VoiceAPI.models(data, format: format, key: key, host: host)]
                        }
                    } else if name == "voiceParse" {
                        let request = try VoiceAPI.parse(settings, text: text, now: self.stoppedAt ?? Date())
                        let key = settings.key(speech: false)
                        self.send(request, id: id, token: token) { [format = settings.chatFormat] data in
                            ["text": try VoiceAPI.text(data, format: format, speech: false, key: key)]
                        }
                    } else { throw VoiceAPI.invalidResponse }
                } catch { self.cancel(); self.fail(id, error) }
            }
        }
    }

    private func start(_ settings: VoiceSettings, id: String, token: UUID) {
        AVCaptureDevice.requestAccess(for: .audio) { allowed in
            DispatchQueue.main.async {
                guard self.active == token else { return }
                guard allowed else {
                    self.cancel()
                    self.fail(id, MacError.message("请在「系统设置 → 隐私与安全性 → 麦克风」允许 CKYTODO 录音。",
                                                  "Allow CKYTODO in System Settings → Privacy & Security → Microphone."))
                    return
                }
                guard let capture = try? VoiceCapture(in: FileManager.default.temporaryDirectory), capture.start() else {
                    self.cancel()
                    self.fail(id, self.recordingError)
                    return
                }
                capture.interrupted = { [weak self, weak capture] in
                    DispatchQueue.main.async {
                        guard let self = self, let capture = capture, self.capture === capture else { return }
                        self.cancel(notify: true, reason: self.recordingError)
                    }
                }
                self.capture = capture
                self.target = settings
                self.active = nil
                self.emit(["type": "voiceResult", "id": id, "ok": true])
            }
        }
    }

    private func sendAudio(id: String, token: UUID) {
        guard let audio = pendingAudio else { cancel(); fail(id, recordingError); return }
        send(audio.request, id: id, token: token) { [format = audio.format, key = audio.key] data in
            ["text": try VoiceAPI.text(data, format: format, speech: true, key: key)]
        }
    }

    private func send(_ request: URLRequest, id: String, token: UUID, decode: @escaping (Data) throws -> [String: Any]) {
        let upload = VoiceUpload { data in
            let result = Result { try decode(data.get()) }
            DispatchQueue.main.async {
                guard self.active == token else { return }
                self.active = nil
                self.task = nil
                switch result {
                case .success(var event):
                    self.pendingAudio = nil
                    event["type"] = "voiceResult"
                    event["id"] = id
                    event["ok"] = true
                    self.emit(event)
                case .failure(let error): self.fail(id, error, retry: self.pendingAudio != nil)
                }
            }
        }
        task = upload.send(request)
    }
}
