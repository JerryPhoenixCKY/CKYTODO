import AppKit
import CryptoKit
import Foundation
import Network
import Security

struct CloudUser: Codable {
    let id, name, avatarUrl, accessToken, refreshToken: String
    let expiresAt: Date
}

struct CloudSnapshot: Decodable {
    let revision: Int64
    let xml: String?
}

private let invalidCloud = MacError.message("账号或云端数据无效，请重试。", "Invalid account or cloud data. Please retry.")
private let failedSignIn = MacError.message("浏览器登录未完成，请检查服务配置后重试。",
                                            "Browser sign-in did not finish. Check the service configuration and retry.")

private extension Data {
    var pkceString: String {
        base64EncodedString().replacingOccurrences(of: "+", with: "-")
            .replacingOccurrences(of: "/", with: "_").replacingOccurrences(of: "=", with: "")
    }
}

private func nonce() throws -> String {
    var bytes = [UInt8](repeating: 0, count: 32)
    guard SecRandomCopyBytes(kSecRandomDefault, bytes.count, &bytes) == errSecSuccess else { throw failedSignIn }
    return Data(bytes).pkceString
}

private final class BlockAccountRedirects: NSObject, URLSessionTaskDelegate, @unchecked Sendable {
    func urlSession(_ session: URLSession, task: URLSessionTask, willPerformHTTPRedirection response: HTTPURLResponse,
                    newRequest request: URLRequest, completionHandler: @escaping (URLRequest?) -> Void) {
        completionHandler(nil)
    }
}

final class AccountAPI {
    private let origin: String
    private let publicKey: String
    private static let maxXML = 8 * 1024 * 1024
    private typealias Object = [String: Any]
    #if CKY_SELF_TEST
    var testProtocol: URLProtocol.Type?
    var testBrowser: ((URL) -> Bool)?
    #endif

    init(url: String, publishableKey: String) throws {
        guard url.utf8.count <= 512,
              url.range(of: #"\Ahttps://[a-zA-Z0-9.-]+(?::443)?/?\z"#, options: .regularExpression) != nil,
              let root = URL(string: url), let host = root.host, Self.dnsName(host),
              Self.acceptsKey(publishableKey) else {
            throw MacError.message("请检查云端项目地址和公开密钥。", "Check the project URL and publishable key.")
        }
        origin = "https://" + host.lowercased()
        publicKey = publishableKey
    }

    private static func dnsName(_ host: String) -> Bool {
        let labels = host.components(separatedBy: ".")
        return labels.count >= 2 && host.utf8.count <= 253 && labels.allSatisfy {
            (1...63).contains($0.utf8.count) && !$0.hasPrefix("-") && !$0.hasSuffix("-")
        } && labels.last?.range(of: #"\A[A-Za-z][A-Za-z0-9-]*\z"#, options: .regularExpression) != nil
    }

    private static func acceptsKey(_ key: String) -> Bool {
        guard key.utf8.count <= 4096 else { return false }
        if key.range(of: #"\Asb_publishable_[a-zA-Z0-9_-]{10,}\z"#, options: .regularExpression) != nil { return true }
        // Legacy public anon key only. The server, never this claim, authenticates a user.
        guard key.range(of: #"\AeyJ[a-zA-Z0-9_-]+\.[a-zA-Z0-9_-]+\.[a-zA-Z0-9_-]+\z"#, options: .regularExpression) != nil else { return false }
        var body = key.components(separatedBy: ".")[1].replacingOccurrences(of: "-", with: "+").replacingOccurrences(of: "_", with: "/")
        body += String(repeating: "=", count: (4 - body.count % 4) % 4)
        guard let payload = Data(base64Encoded: body), let json = try? JSONSerialization.jsonObject(with: payload) as? Object else { return false }
        return json["role"] as? String == "anon"
    }

    private func token(_ raw: String?) throws -> String {
        guard let raw = raw, raw.utf8.count <= 16_384,
              raw.range(of: #"\A[a-zA-Z0-9._~+-]+={0,2}\z"#, options: .regularExpression) != nil else { throw invalidCloud }
        return raw
    }

    private func number(_ raw: String) throws -> String {
        let phone = raw.trimmingCharacters(in: .whitespacesAndNewlines)
            .replacingOccurrences(of: " ", with: "").replacingOccurrences(of: "-", with: "")
        guard phone.range(of: #"\A\+[1-9][0-9]{6,14}\z"#, options: .regularExpression) != nil else {
            throw MacError.message("请输入含国家或地区代码的手机号。", "Enter a phone number including its country code.")
        }
        return phone
    }

    func sendCode(_ phone: String) async throws {
        _ = try await request("/auth/v1/otp", ["phone": number(phone), "channel": "sms", "create_user": true])
    }

    func verify(_ phone: String, _ code: String) async throws -> CloudUser {
        guard code.range(of: #"\A[0-9]{4,10}\z"#, options: .regularExpression) != nil else {
            throw MacError.message("请输入短信验证码。", "Enter the SMS verification code.")
        }
        return try await authenticate("/auth/v1/verify", ["phone": number(phone), "token": code, "type": "sms"])
    }

    func refresh(_ refreshToken: String) async throws -> CloudUser {
        try await authenticate("/auth/v1/token?grant_type=refresh_token", ["refresh_token": token(refreshToken)])
    }

    func logout(_ accessToken: String) async throws {
        _ = try await request("/auth/v1/logout?scope=local", [:], accessToken)
    }

    func signIn(_ provider: String) async throws -> CloudUser {
        guard ["google", "facebook", "apple", "custom:wechat"].contains(provider) else { throw invalidCloud }
        try Task.checkCancellation()
        let verifier = try nonce()
        let challenge = Data(SHA256.hash(data: Data(verifier.utf8))).pkceString
        let callback = try AccountCallback(origin, provider, challenge)
        #if CKY_SELF_TEST
        callback.testBrowser = testBrowser
        #endif
        let code = try await callback.wait()
        return try await authenticate("/auth/v1/token?grant_type=pkce", ["auth_code": code, "code_verifier": verifier])
    }

    private func authenticate(_ path: String, _ body: Object) async throws -> CloudUser {
        let response = try await request(path, body)
        guard let issued = try? JSONSerialization.jsonObject(with: response) as? Object else { throw invalidCloud }
        let access = try token(issued["access_token"] as? String)
        let refresh = try token(issued["refresh_token"] as? String)
        let lifetime = issued["expires_in"] as? Int ?? 3600
        guard (1...604_800).contains(lifetime) else { throw invalidCloud }
        let expiry = Date().addingTimeInterval(TimeInterval(lifetime))
        let profile = try await request("/auth/v1/user", nil, access)
        guard let verified = try? JSONSerialization.jsonObject(with: profile) as? Object,
              let raw = verified["id"] as? String, raw.utf8.count == 36, let id = UUID(uuidString: raw),
              verified["is_anonymous"] == nil || verified["is_anonymous"] as? Bool == false,
              id.uuidString != "00000000-0000-0000-0000-000000000000" else { throw invalidCloud }
        if let claimed = issued["user"] {
            guard let other = (claimed as? Object)?["id"] as? String, UUID(uuidString: other) == id else { throw invalidCloud }
        }
        let metadata = verified["user_metadata"] as? Object ?? [:]
        let name = ["full_name", "name", "preferred_username", "user_name", "nickname"].compactMap {
            (metadata[$0] as? String)?.trimmingCharacters(in: .whitespacesAndNewlines)
        }.first { (1...64).contains($0.utf16.count) && $0.rangeOfCharacter(from: .controlCharacters.union(.newlines)) == nil }
        let avatar = metadata["avatar_url"] as? String ?? metadata["picture"] as? String ?? ""
        var picture = ""
        if avatar.utf8.count <= 2048, let url = URL(string: avatar), url.scheme == "https",
           url.user == nil, url.password == nil, let host = url.host, Self.dnsName(host),
           avatar.rangeOfCharacter(from: .controlCharacters) == nil { picture = avatar }
        return CloudUser(id: id.uuidString.lowercased(), name: name ?? "CKYTODO", avatarUrl: picture,
                         accessToken: access, refreshToken: refresh, expiresAt: expiry)
    }

    private func validDocument(_ xml: String) -> Bool {
        !xml.isEmpty && xml.utf8.count <= Self.maxXML && xml.rangeOfCharacter(from: .whitespacesAndNewlines.inverted) != nil
    }

    func read(_ accessToken: String) async throws -> CloudSnapshot {
        let data = try await request("/rest/v1/rpc/ckytodo_read", [:], accessToken, limit: 2 * Self.maxXML + 4096)
        guard let result = try? JSONDecoder().decode(CloudSnapshot.self, from: data) else { throw invalidCloud }
        if let xml = result.xml {
            guard result.revision > 0, validDocument(xml) else { throw invalidCloud }
        } else {
            guard result.revision == 0, let object = try? JSONSerialization.jsonObject(with: data) as? Object,
                  object["xml"] is NSNull else { throw invalidCloud }
        }
        return result
    }

    func write(_ accessToken: String, _ revision: Int64, _ xml: String) async throws -> Int64 {
        guard revision >= 0, revision < Int64.max, validDocument(xml) else { throw invalidCloud }
        let data = try await request("/rest/v1/rpc/ckytodo_write", ["expected_revision": revision, "document": xml], accessToken)
        guard let next = try? JSONDecoder().decode(Int64.self, from: data), next == -1 || next == revision + 1 else { throw invalidCloud }
        return next
    }

    private func request(_ path: String, _ body: Object?, _ bearer: String? = nil, limit: Int = 512 * 1024) async throws -> Data {
        try Task.checkCancellation()
        guard let url = URL(string: origin + path) else { throw invalidCloud }
        var request = URLRequest(url: url)
        request.httpMethod = body == nil ? "GET" : "POST"
        request.setValue(publicKey, forHTTPHeaderField: "apikey")
        request.setValue("no-store", forHTTPHeaderField: "Cache-Control")
        if let value = bearer { request.setValue("Bearer " + (try token(value)), forHTTPHeaderField: "Authorization") }
        if let body = body {
            request.setValue("application/json", forHTTPHeaderField: "Content-Type")
            guard let encoded = try? JSONSerialization.data(withJSONObject: body) else { throw invalidCloud }
            request.httpBody = encoded
        }
        let config = URLSessionConfiguration.ephemeral
        config.httpShouldSetCookies = false
        config.httpCookieStorage = nil
        config.urlCredentialStorage = nil
        config.urlCache = nil
        config.timeoutIntervalForResource = 45
        config.timeoutIntervalForRequest = 30
        #if CKY_SELF_TEST
        if let fixture = testProtocol { config.protocolClasses = [fixture] }
        #endif
        let session = URLSession(configuration: config, delegate: BlockAccountRedirects(), delegateQueue: nil)
        defer { session.invalidateAndCancel() }
        var status = 0
        do {
            let (bytes, response) = try await session.bytes(for: request)
            status = (response as? HTTPURLResponse)?.statusCode ?? 0
            guard (200...299).contains(status), status != 206, response.expectedContentLength <= Int64(limit) else { throw invalidCloud }
            var data = Data()
            if response.expectedContentLength > 0 { data.reserveCapacity(Int(response.expectedContentLength)) }
            for try await byte in bytes {
                guard data.count < limit else { throw invalidCloud }
                data.append(byte)
            }
            try Task.checkCancellation()
            return data
        } catch {
            // Do not let transport diagnostics or response bodies reach WebKit.
            try Task.checkCancellation()
            if status == 429 { throw MacError.message("操作过于频繁，请稍后重试。", "Too many requests. Retry later.") }
            if path == "/auth/v1/verify", [400, 403, 422].contains(status) {
                throw MacError.message("验证码无效或已过期。", "Invalid or expired verification code.")
            }
            if status == 401 || status == 403 || (path.hasSuffix("=refresh_token") && status == 400) {
                throw MacError.message("授权无效或已过期，请重新登录。", "Authorization expired or invalid. Sign in again.")
            }
            throw MacError.message("无法完成云端请求，请检查服务配置和网络。", "Cloud request failed. Check the service settings and network.")
        }
    }
}

// One listener per attempt. The callback nonce binds the browser return to
// this operation. Only the code is exchanged, together with its PKCE verifier.
// All callbacks and cancellation are serialized on the main dispatch queue.
private final class AccountCallback: @unchecked Sendable {
    private let origin, provider, challenge, path: String
    private let listener: NWListener
    private var waitForCode: CheckedContinuation<String, Error>?
    private var cancelled = false
    private var host = ""
    private var pending = [ObjectIdentifier: NWConnection]()
    #if CKY_SELF_TEST
    var testBrowser: ((URL) -> Bool)?
    #endif

    init(_ origin: String, _ provider: String, _ challenge: String) throws {
        self.origin = origin
        self.provider = provider
        self.challenge = challenge
        path = "/ckytodo/" + (try nonce())
        let config = NWParameters.tcp
        config.requiredInterfaceType = .loopback
        config.requiredLocalEndpoint = .hostPort(host: "127.0.0.1", port: .any)
        guard let local = try? NWListener(using: config) else { throw failedSignIn }
        listener = local
    }

    func wait() async throws -> String {
        defer { listener.cancel() }
        return try await withTaskCancellationHandler(operation: {
            try await withCheckedThrowingContinuation { continuation in
                DispatchQueue.main.async {
                    self.waitForCode = continuation
                    if self.cancelled { self.finish(.failure(CancellationError())); return }
                    self.listener.newConnectionHandler = { [weak self] connection in
                        guard let self = self, self.waitForCode != nil, self.pending.count < 6 else { connection.cancel(); return }
                        self.pending[ObjectIdentifier(connection)] = connection
                        connection.start(queue: .main)
                        self.receive(connection, Data())
                        DispatchQueue.main.asyncAfter(deadline: .now() + 3) { [weak self, weak connection] in
                            if let connection = connection { self?.close(connection) }
                        }
                    }
                    self.listener.stateUpdateHandler = { [weak self] state in
                        guard let self = self else { return }
                        switch state {
                        case .ready: DispatchQueue.main.async { self.authorize() }
                        case .failed: self.finish(.failure(failedSignIn))
                        default: break
                        }
                    }
                    self.listener.start(queue: .main)
                    DispatchQueue.main.asyncAfter(deadline: .now() + 180) { [weak self] in self?.finish(.failure(failedSignIn)) }
                }
            }
        }, onCancel: {
            DispatchQueue.main.async {
                self.cancelled = true
                self.finish(.failure(CancellationError()))
            }
        })
    }

    @MainActor private func authorize() {
        guard waitForCode != nil, host.isEmpty, let port = listener.port else { return }
        host = "127.0.0.1:\(port.rawValue)"
        var parts = URLComponents(string: origin + "/auth/v1/authorize")
        parts?.queryItems = [URLQueryItem(name: "provider", value: provider),
                             URLQueryItem(name: "redirect_to", value: "http://" + host + path),
                             URLQueryItem(name: "code_challenge_method", value: "s256"),
                             URLQueryItem(name: "code_challenge", value: challenge)]
        guard let url = parts?.url else { finish(.failure(failedSignIn)); return }
        #if CKY_SELF_TEST
        guard testBrowser?(url) == true else { finish(.failure(failedSignIn)); return }
        #else
        guard NSWorkspace.shared.open(url) else { finish(.failure(failedSignIn)); return }
        #endif
    }

    private func finish(_ result: Result<String, Error>) {
        guard let continuation = waitForCode else { return }
        waitForCode = nil
        for connection in pending.values { connection.cancel() }
        pending.removeAll()
        continuation.resume(with: result)
    }

    private func close(_ connection: NWConnection) {
        pending[ObjectIdentifier(connection)] = nil
        connection.cancel()
    }

    private func receive(_ connection: NWConnection, _ prefix: Data) {
        connection.receive(minimumIncompleteLength: 1, maximumLength: 8192 - prefix.count) { [weak self] chunk, _, complete, error in
            guard let self = self, self.pending[ObjectIdentifier(connection)] != nil else { return }
            guard let chunk = chunk, !chunk.isEmpty, error == nil else { self.close(connection); return }
            let buffer = prefix + chunk
            guard let end = buffer.range(of: Data("\r\n\r\n".utf8)) else {
                if complete || buffer.count >= 8192 { self.close(connection) }
                else { self.receive(connection, buffer) }
                return
            }
            let request = String(decoding: buffer[..<end.lowerBound], as: UTF8.self)
            let code = self.parse(request)
            let status = code == nil ? "404 Not Found" : "200 OK"
            let reply = "HTTP/1.1 \(status)\r\nCache-Control: no-store\r\nContent-Type: text/plain; charset=utf-8\r\n" +
                "Referrer-Policy: no-referrer\r\nContent-Security-Policy: default-src 'none'\r\nConnection: close\r\n\r\n" +
                (code == nil ? "" : "请返回 CKYTODO 查看登录结果，可以关闭此页面。\nReturn to CKYTODO to finish signing in. You may close this tab.")
            connection.send(content: Data(reply.utf8), completion: .contentProcessed { [weak self] _ in
                self?.close(connection)
                if let code = code { self?.finish(code.isEmpty ? .failure(failedSignIn) : .success(code)) }
            })
        }
    }

    private func parse(_ input: String) -> String? {
        let lines = input.components(separatedBy: "\r\n")
        let hosts = lines.dropFirst().filter { $0.lowercased().hasPrefix("host:") }
        let first = lines[0].components(separatedBy: " ")
        guard !host.isEmpty, hosts.count == 1, hosts[0].dropFirst(5).trimmingCharacters(in: .whitespaces) == host,
              first.count == 3, first[0] == "GET", first[2] == "HTTP/1.1", first[1].hasPrefix(path + "?") else { return nil }
        let query = String(first[1].dropFirst(path.count + 1))
        if query.hasPrefix("error=") { return "" }
        guard query.range(of: #"\Acode=[a-zA-Z0-9._~-]{1,1024}\z"#, options: .regularExpression) != nil else { return nil }
        return String(query.dropFirst(5))
    }
}
