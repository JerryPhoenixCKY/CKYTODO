#if CKY_SELF_TEST
import CryptoKit
import Foundation
import Network

// This protocol intercepts every cloud request in the test session. The
// simulated browser accesses only the app's ephemeral IPv4 loopback listener.
private final class AccountFixture: URLProtocol, @unchecked Sendable {
    static let key = "sb_publishable_0123456789Test"
    static let uid = "a4edc668-5a60-4b47-be71-fc3cfa872b2d"
    static let lock = NSLock()
    static var checked = 0, challenge = ""
    static var wrongID = false

    override class func canInit(with request: URLRequest) -> Bool { true }
    override class func canonicalRequest(for request: URLRequest) -> URLRequest { request }
    override func stopLoading() {}

    private func body() -> [String: Any] {
        if let data = request.httpBody {
            return (try? JSONSerialization.jsonObject(with: data) as? [String: Any]) ?? [:]
        }
        guard let stream = request.httpBodyStream else { return [:] }
        stream.open()
        defer { stream.close() }
        return (try? JSONSerialization.jsonObject(with: stream) as? [String: Any]) ?? [:]
    }

    override func startLoading() {
        guard let url = request.url, url.scheme == "https", url.host == "project.example.test",
              request.value(forHTTPHeaderField: "apikey") == Self.key,
              request.value(forHTTPHeaderField: "Cache-Control") == "no-store" else { return fail() }
        let needsAccess = url.path == "/auth/v1/user" || url.path == "/auth/v1/logout" || url.path.hasPrefix("/rest/")
        guard request.value(forHTTPHeaderField: "Authorization") == (needsAccess ? "Bearer probe-access" : nil),
              request.httpMethod == (url.path == "/auth/v1/user" ? "GET" : "POST") else { return fail() }
        let data = body()
        let tokens = #"{"access_token":"probe-access","refresh_token":"probe-refresh","expires_in":3600,"user":{"id":"\#(Self.uid)"}}"#
        var text = "{}"
        switch url.path {
        case "/auth/v1/otp":
            guard data["phone"] as? String == "+14155550100", data["channel"] as? String == "sms" else { return fail() }
        case "/auth/v1/verify":
            guard data["token"] as? String == "123456", data["type"] as? String == "sms" else { return fail() }
            text = tokens
        case "/auth/v1/token":
            if url.query == "grant_type=pkce" {
                guard let verifier = data["code_verifier"] as? String, verifier.count == 43,
                      data["auth_code"] as? String == "sample-code" else { return fail() }
                let hash = Data(SHA256.hash(data: Data(verifier.utf8))).base64EncodedString()
                    .replacingOccurrences(of: "=", with: "").replacingOccurrences(of: "/", with: "_").replacingOccurrences(of: "+", with: "-")
                guard hash == Self.lock.withLock({ Self.challenge }) else { return fail() }
            } else if url.query != "grant_type=refresh_token" || data["refresh_token"] as? String != "probe-refresh" { return fail() }
            text = tokens
        case "/auth/v1/user":
            let id = Self.lock.withLock { () -> String in
                Self.checked += 1
                return Self.wrongID ? UUID().uuidString : Self.uid.uppercased()
            }
            text = #"{"id":"\#(id)","user_metadata":{"full_name":" Adele ","avatar_url":"javascript:void(0)"}}"#
        case "/auth/v1/logout":
            guard url.query == "scope=local" else { return fail() }
        case "/rest/v1/rpc/ckytodo_read":
            text = #"{"revision":1,"xml":"<tasks/>"}"#
        case "/rest/v1/rpc/ckytodo_write":
            guard let revision = data["expected_revision"] as? Int, data["document"] as? String == "<tasks/>" else { return fail() }
            text = revision == 1 ? "2" : "-1"
        default: return fail()
        }
        guard let response = HTTPURLResponse(url: url, statusCode: 200, httpVersion: "HTTP/1.1",
                                             headerFields: ["Content-Type": "application/json"]) else { return fail() }
        client?.urlProtocol(self, didReceive: response, cacheStoragePolicy: .notAllowed)
        client?.urlProtocol(self, didLoad: Data(text.utf8))
        client?.urlProtocolDidFinishLoading(self)
    }

    private func fail() { client?.urlProtocol(self, didFailWithError: URLError(.badServerResponse)) }
}

enum AccountAPIChecks {
    private static let failure = MacError.message("账号网络自检失败。", "Account API test failed.")

    private static func open(_ url: URL) -> Bool {
        let items = URLComponents(url: url, resolvingAgainstBaseURL: false)?.queryItems ?? []
        func item(_ key: String) -> String? { items.first { $0.name == key }?.value }
        guard url.scheme == "https", url.host == "project.example.test", url.path == "/auth/v1/authorize",
              item("provider") == "custom:wechat", item("code_challenge_method") == "s256",
              item("code_verifier") == nil, let challenge = item("code_challenge"), challenge.count == 43,
              !url.absoluteString.contains(AccountFixture.key), let redirect = item("redirect_to"),
              let callback = URL(string: redirect + "?code=sample-code"), callback.host == "127.0.0.1",
              callback.scheme == "http", let rawPort = callback.port, let port = NWEndpoint.Port(rawValue: UInt16(rawPort)),
              callback.path.hasPrefix("/ckytodo/"),
              callback.path.count == 52 else { return false }
        AccountFixture.lock.withLock { AccountFixture.challenge = challenge }
        let client = NWConnection(host: "127.0.0.1", port: port, using: .tcp)
        let request = "GET \(callback.path)?code=sample-code HTTP/1.1\r\nHost: 127.0.0.1:\(rawPort)\r\nConnection: close\r\n\r\n"
        client.start(queue: .main)
        client.send(content: Data(request.utf8), completion: .contentProcessed { error in
            if error != nil { client.cancel(); return }
            client.receive(minimumIncompleteLength: 1, maximumLength: 2048) { _, _, _, _ in client.cancel() }
        })
        DispatchQueue.main.asyncAfter(deadline: .now() + 4) { client.cancel() }
        return true
    }

    static func run() async throws {
        let root = "https://project.example.test"
        guard (try? AccountAPI(url: "http://project.example.test", publishableKey: AccountFixture.key)) == nil,
              (try? AccountAPI(url: root + "/login", publishableKey: AccountFixture.key)) == nil,
              (try? AccountAPI(url: root, publishableKey: "sb_secret_never_use_this")) == nil else { throw failure }
        let api = try AccountAPI(url: root, publishableKey: AccountFixture.key)
        api.testProtocol = AccountFixture.self
        api.testBrowser = open
        AccountFixture.lock.withLock { AccountFixture.checked = 0; AccountFixture.wrongID = false }
        try await api.sendCode("+1 415-555-0100")
        let user = try await api.verify("+14155550100", "123456")
        guard user.id == AccountFixture.uid, user.name == "Adele", user.avatarUrl.isEmpty, user.expiresAt > Date() else { throw failure }
        _ = try await api.refresh(user.refreshToken)
        let browser = Task { try await api.signIn("custom:wechat") }
        let timer = Task {
            try await Task.sleep(nanoseconds: 8_000_000_000)
            browser.cancel()
        }
        defer { timer.cancel() }
        _ = try await browser.value
        guard AccountFixture.lock.withLock({ AccountFixture.checked }) == 3 else { throw failure }
        AccountFixture.lock.withLock { AccountFixture.wrongID = true }
        guard (try? await api.refresh(user.refreshToken)) == nil else { throw failure }
        let snapshot = try await api.read(user.accessToken)
        guard let xml = snapshot.xml, snapshot.revision == 1, xml == "<tasks/>",
              try await api.write(user.accessToken, 1, xml) == 2,
              try await api.write(user.accessToken, 0, xml) == -1 else { throw failure }
        try await api.logout(user.accessToken)
        api.testBrowser = { _ in true }
        let cancelled = Task { try await api.signIn("google") }
        cancelled.cancel()
        do { _ = try await cancelled.value; throw failure } catch is CancellationError { }
    }
}
#endif
