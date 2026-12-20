import Foundation
import Security

enum VoiceFormat: String, Codable {
    case transcribe, chat, responses, anthropic, deepseek, gemini

    func path(model: String) -> String {
        switch self {
        case .transcribe: return "/audio/transcriptions"
        case .chat, .deepseek: return "/chat/completions"
        case .responses: return "/responses"
        case .anthropic: return "/messages"
        case .gemini: return "/models/\(model):generateContent"
        }
    }

    // Model identifiers normally travel in JSON. Gemini embeds its ID in the URL.
    func modelID(_ input: String) -> String? {
        var id = input
        if self == .gemini && id.hasPrefix("models/") { id.removeFirst("models/".count) }
        guard !id.isEmpty, id.utf16.count <= 256,
              id.rangeOfCharacter(from: .whitespacesAndNewlines) == nil,
              id.rangeOfCharacter(from: .controlCharacters) == nil else { return nil }
        if self == .gemini {
            guard id != ".", id != "..", id.utf8.allSatisfy({ byte in
                switch byte {
                case 48...57, 65...90, 97...122, 45, 46, 95: return true
                default: return false
                }
            }) else { return nil }
        }
        return id
    }

    func authorize(_ request: inout URLRequest, key: String) {
        switch self {
        case .anthropic:
            request.setValue("2023-06-01", forHTTPHeaderField: "anthropic-version")
            if !key.isEmpty { request.setValue(key, forHTTPHeaderField: "x-api-key") }
        case .gemini:
            if !key.isEmpty { request.setValue(key, forHTTPHeaderField: "x-goog-api-key") }
        default:
            if !key.isEmpty { request.setValue("Bearer " + key, forHTTPHeaderField: "Authorization") }
        }
    }
}

struct VoiceSettings: Codable {
    var speechUrl = "https://api.openai.com/v1", speechModel = "gpt-transcribe", speechKey = ""
    var chatUrl = "https://api.openai.com/v1", chatModel = "gpt-5.4-mini", chatKey = ""
    var speechFormat = VoiceFormat.transcribe, chatFormat = VoiceFormat.chat
    var shared = true

    init() {}

    // Pre-provider Keychain items used OpenAI transcription and Chat Completions.
    init(from decoder: Decoder) throws {
        let values = try decoder.container(keyedBy: CodingKeys.self)
        speechFormat = try values.decodeIfPresent(VoiceFormat.self, forKey: .speechFormat) ?? .transcribe
        chatFormat = try values.decodeIfPresent(VoiceFormat.self, forKey: .chatFormat) ?? .chat
        speechUrl = try values.decode(String.self, forKey: .speechUrl)
        speechKey = try values.decode(String.self, forKey: .speechKey)
        speechModel = try values.decode(String.self, forKey: .speechModel)
        chatUrl = try values.decode(String.self, forKey: .chatUrl)
        chatKey = try values.decode(String.self, forKey: .chatKey)
        chatModel = try values.decode(String.self, forKey: .chatModel)
        shared = try values.decode(Bool.self, forKey: .shared)
    }

    // Whitelist what can go back through WebKit. The Codable form lives only in Keychain.
    var display: [String: Any] {
        let speech = try? Self.base(speechUrl, format: speechFormat)
        let chat = try? Self.base(chatUrl, format: chatFormat)
        return ["canTranscribe": (try? endpoint(speech: true)) != nil, "canParse": (try? endpoint(speech: false)) != nil,
                "speechFormat": speechFormat.rawValue, "chatFormat": chatFormat.rawValue,
                "speechUrl": speech?.url ?? speechUrl, "speechModel": speechModel, "hasSpeechKey": !speechKey.isEmpty,
                "chatUrl": chat?.url ?? chatUrl, "chatModel": chatModel, "hasChatKey": !chatKey.isEmpty, "shared": shared]
    }

    private static let badURL = MacError.message(
        "请填写 HTTPS 基础地址或对应接口地址，不含账号或查询参数。仅本机可用 HTTP。",
        "Use an HTTPS base URL or matching endpoint without credentials or query parameters. HTTP is limited to loopback.")
    private static let badFormat = MacError.message("接口格式不匹配，请检查服务地址和共用设置。",
                                                    "Check the API format, endpoint and shared credentials setting.")
    private static let badModel = MacError.message("请检查模型 ID，最多 256 个字符，不能包含空格或换行。",
                                                   "Check the model ID. Use up to 256 characters without spaces or line breaks.")
    private static let badKey = MacError.message("请检查 API 密钥，不要包含空格或换行。",
                                                 "Check your API key for spaces or line breaks.")

    private static func valid(_ value: String, limit: Int) -> Bool {
        value.utf8.count <= limit && value.utf8.allSatisfy { (33...126).contains($0) }
    }

    static func isLocal(_ host: String) -> Bool {
        ["127.0.0.1", "::1", "[::1]", "localhost"].contains(host.lowercased())
    }

    private func validateFormats() throws {
        guard speechFormat == .transcribe || speechFormat == .gemini, chatFormat != .transcribe,
              !shared || (speechFormat == .transcribe && (chatFormat == .chat || chatFormat == .responses)) ||
                (speechFormat == .gemini && chatFormat == .gemini) else { throw Self.badFormat }
    }

    private static func base(_ address: String, format: VoiceFormat) throws -> (url: String, model: String) {
        guard !address.isEmpty else { return ("", "") }
        guard valid(address, limit: 1024), !address.contains("\\"), !address.contains("%"), !address.contains("@"),
              var parts = URLComponents(string: address), let host = parts.host?.lowercased(), !host.isEmpty,
              parts.user == nil, parts.password == nil, parts.query == nil, parts.fragment == nil,
              (1...65535).contains(parts.port ?? 443), let scheme = parts.scheme?.lowercased(),
              scheme == "https" || (scheme == "http" && isLocal(host)),
              let parsed = parts.url, parsed.host?.lowercased() == host,
              !parts.path.split(separator: "/").contains(where: { $0 == "." || $0 == ".." }) else { throw badURL }
        var path = parts.path
        while path.hasSuffix("/") { path.removeLast() }
        var model = ""
        let suffixes = ["/audio/transcriptions", "/chat/completions", "/responses", "/messages"]
        let lowered = path.lowercased()
        if let suffix = suffixes.first(where: { lowered.hasSuffix($0) }) {
            guard format.path(model: "") == suffix else { throw badFormat }
            path.removeLast(suffix.count)
        } else if lowered.hasSuffix(":generatecontent") {
            guard format == .gemini, let prefix = path.range(of: "/models/", options: [.backwards, .caseInsensitive]),
                  let id = format.modelID(String(path[prefix.upperBound...].dropLast(":generateContent".count))) else {
                throw badFormat
            }
            model = id
            path = String(path[..<prefix.lowerBound])
        } else if lowered.hasSuffix("/models") {
            path.removeLast("/models".count)
        }
        while path.hasSuffix("/") { path.removeLast() }
        let remainder = path.lowercased()
        guard !suffixes.contains(where: { remainder.hasSuffix($0) }), !remainder.hasSuffix("/models"),
              !remainder.hasSuffix(":generatecontent"), !remainder.hasSuffix(":streamgeneratecontent") else {
            throw badFormat
        }
        if path.isEmpty {
            if host == "api.openai.com" || host == "api.anthropic.com" { path = "/v1" }
            else if host == "generativelanguage.googleapis.com" { path = "/v1beta" }
        }
        parts.scheme = scheme
        if parts.host != host { parts.host = host }
        parts.path = path
        guard let url = parts.string, !url.contains("%"), url.utf8.count <= 1024 else { throw badURL }
        return (url, model)
    }

    private static func credential(_ input: String, base: String, savedBase: String, savedFormat: VoiceFormat, savedKey: String) throws -> String {
        guard valid(input, limit: 4096), !base.isEmpty || input.isEmpty else { throw badKey }
        if let previous = try? Self.base(savedBase, format: savedFormat), previous.url == base {
            return input.isEmpty ? savedKey : input
        }
        if !input.isEmpty && input == savedKey {
            throw MacError.message("地址已改变，请先清除旧密钥再保存。", "The address changed. Clear the old key before reusing it.")
        }
        return input
    }

    // Discovery validates only the selected endpoint and never writes its settings.
    func edited(_ fields: [String: Any], listingSpeech: Bool? = nil) throws -> VoiceSettings {
        func value(_ name: String) -> String {
            (fields[name] as? String ?? "").trimmingCharacters(in: .whitespacesAndNewlines)
        }
        var next = VoiceSettings()
        next.shared = fields["shared"] as? Bool ?? true
        guard let speech = VoiceFormat(rawValue: fields["speechFormat"] as? String ?? "transcribe"),
              let chat = VoiceFormat(rawValue: fields["chatFormat"] as? String ?? "chat") else { throw Self.badFormat }
        next.speechFormat = speech
        next.chatFormat = chat
        try next.validateFormats()
        var speechID = value("speechModel"), chatID = value("chatModel")
        if listingSpeech != false || next.shared {
            let base = try Self.base(value("speechUrl"), format: speech)
            next.speechUrl = base.url
            if next.shared { next.chatUrl = base.url }
            if speechID.isEmpty { speechID = base.model }
            next.speechKey = try Self.credential(value("speechKey"), base: base.url,
                                                savedBase: speechUrl, savedFormat: speechFormat, savedKey: speechKey)
        }
        if !next.shared && listingSpeech != true {
            let base = try Self.base(value("chatUrl"), format: chat)
            next.chatUrl = base.url
            if chatID.isEmpty { chatID = base.model }
            next.chatKey = try Self.credential(value("chatKey"), base: base.url,
                                              savedBase: chatUrl, savedFormat: chatFormat, savedKey: chatKey)
        }
        if listingSpeech == nil {
            guard let speechModel = speechID.isEmpty ? "" : speech.modelID(speechID),
                  let chatModel = chatID.isEmpty ? "" : chat.modelID(chatID) else { throw Self.badModel }
            next.speechModel = speechModel
            next.chatModel = chatModel
        }
        return next
    }

    func key(speech: Bool) -> String { speech || shared ? speechKey : chatKey }

    func endpoint(speech: Bool, models: Bool = false) throws -> URLRequest {
        try validateFormats()
        let format = speech ? speechFormat : chatFormat
        let base = try Self.base(speech || shared ? speechUrl : chatUrl, format: speech || shared ? speechFormat : chatFormat)
        let key = self.key(speech: speech)
        let name = speech ? speechModel : chatModel
        let model = format.modelID(name.isEmpty ? base.model : name)
        guard models || model != nil else { throw Self.badModel }
        let path = models ? "/models" : format.path(model: model ?? "")
        guard !base.url.isEmpty, let url = URL(string: base.url + path), let host = url.host else { throw Self.badURL }
        guard Self.valid(key, limit: 4096) else { throw Self.badKey }
        guard !key.isEmpty || Self.isLocal(host) else {
            throw MacError.message("请先在语音设置中填写 API 密钥。", "Add your API key in Voice settings first.")
        }
        var request = URLRequest(url: url, cachePolicy: .reloadIgnoringLocalCacheData, timeoutInterval: models ? 25 : 120)
        request.httpMethod = models ? "GET" : "POST"
        request.httpShouldHandleCookies = false
        request.setValue("no-store", forHTTPHeaderField: "Cache-Control")
        request.setValue("application/json", forHTTPHeaderField: "Accept")
        format.authorize(&request, key: key)
        return request
    }
}

// One local item binds each secret to its exact provider URL in a single update.
final class VoiceKeychain {
    private let item: [String: Any]

    init(profile: String) {
        item = [kSecClass as String: kSecClassGenericPassword,
                kSecAttrService as String: "io.github.jerryphoenixcky.ckytodo.voice",
                kSecAttrAccount as String: profile.isEmpty ? "CKYTODO" : "CKYTODO." + profile]
    }
    private let failure = MacError.message("无法读取或更新语音设置，请检查“钥匙串访问”权限。",
                                            "Could not access Voice settings. Check Keychain permissions.")

    func read() throws -> VoiceSettings {
        var query = item
        query[kSecReturnData as String] = true
        var result: CFTypeRef?
        let status = SecItemCopyMatching(query as CFDictionary, &result)
        if status == errSecItemNotFound { return VoiceSettings() }
        guard status == errSecSuccess, let data = result as? Data,
              let settings = try? JSONDecoder().decode(VoiceSettings.self, from: data) else { throw failure }
        return settings
    }

    func write(_ settings: VoiceSettings) throws {
        let data = try JSONEncoder().encode(settings)
        let changes = [kSecValueData as String: data]
        var status = SecItemUpdate(item as CFDictionary, changes as CFDictionary)
        if status == errSecItemNotFound {
            var fields = item
            fields[kSecValueData as String] = data
            status = SecItemAdd(fields as CFDictionary, nil)
        }
        guard status == errSecSuccess else { throw failure }
    }

    func clear() throws {
        let status = SecItemDelete(item as CFDictionary)
        guard status == errSecSuccess || status == errSecItemNotFound else { throw failure }
    }
}
