import Foundation
import CoreFoundation
import Security
import CryptoKit
import Darwin

struct AccountProfile {
    let kind: String
    let id: String
    let name: String
    var avatar: Int
    let directory: URL

    private var avatarFile: URL { directory.appendingPathComponent("avatar.txt") }

    // The registration value (or original cloud default) stays intact. Overrides
    // belong to this Mac and never enter the account registry or planner XML.
    var storedAvatar: Int {
        guard let bytes = try? PlannerFiles.readData(avatarFile, limit: 2, privateFile: true),
              let id = Int(String(decoding: bytes, as: UTF8.self)), AccountStore.avatarIDs.contains(id),
              bytes.elementsEqual(String(id).utf8) else {
            return AccountStore.avatarIDs.contains(avatar) ? avatar : 0
        }
        return id
    }

    func saveAvatar(_ id: Int) throws {
        guard AccountStore.avatarIDs.contains(id) else { throw AccountStore.invalid }
        try PlannerFiles.writePrivate(Data(String(id).utf8), to: avatarFile)
    }

    static func offline(_ root: URL) -> AccountProfile {
        AccountProfile(kind: "offline", id: "", name: "", avatar: 0, directory: root)
    }

    static func cloud(_ root: URL, project: String, user: CloudUser) throws -> AccountProfile {
        guard let uid = UUID(uuidString: user.id) else { throw AccountStore.invalid }
        guard let origin = URL(string: project)?.host else { throw AccountStore.invalid }
        let id = "cloud-" + AccountStore.digest(origin.lowercased() + "/" + uid.uuidString)
        let folder = try AccountStore.directory("Cloud", in: root)
        let label = user.name.trimmingCharacters(in: .whitespacesAndNewlines)
        return AccountProfile(kind: "cloud", id: id, name: String(label.prefix(64)),
                              avatar: Int(uid.uuid.0) % 6, directory: try AccountStore.directory(id, in: folder))
    }
}

enum AccountStore {
    static let avatarIDs = 0..<24

    static func avatarID(_ value: Any?) -> Int? {
        guard let number = value as? NSNumber, CFGetTypeID(number) != CFBooleanGetTypeID(),
              let id = number as? Int, avatarIDs.contains(id) else { return nil }
        return id
    }

    static let invalid = MacError.message("无法安全打开账号，请检查账号数据。", "Cannot safely open this account. Check its local files.")
    private static let incorrect = MacError.message("用户名或密码错误。", "Incorrect username or password.")
    private struct Local: Codable {
        let id: UUID
        let name: String
        let avatar: Int
        let salt: Data
        let verifier: Data
    }

    static func digest(_ text: String) -> String {
        SHA256.hash(data: Data(text.utf8)).map { String(format: "%02x", $0) }.joined()
    }

    static func directory(_ name: String, in root: URL) throws -> URL {
        let url = root.appendingPathComponent(name, isDirectory: true)
        if mkdir(url.path, 0o700) != 0 && errno != EEXIST { throw invalid }
        var info = stat()
        guard lstat(url.path, &info) == 0, info.st_mode & mode_t(S_IFMT) == mode_t(S_IFDIR),
              info.st_uid == geteuid() else { throw invalid }
        return url
    }

    private static func derive(_ password: String, salt: Data) throws -> Data {
        guard salt.count == 16 else { throw invalid }
        var bytes = Array(password.utf8), output = [UInt8](repeating: 0, count: 32)
        defer { bytes.withUnsafeMutableBufferPointer { $0.update(repeating: 0) } }
        guard cky_password(bytes, bytes.count, Array(salt), &output) == 0 else { throw invalid }
        return Data(output)
    }

    static func local(root: URL, username: String, password: String, create: Bool, avatar: Int) throws -> AccountProfile {
        let name = username.trimmingCharacters(in: .whitespacesAndNewlines).precomposedStringWithCanonicalMapping
        guard (1...32).contains(name.utf16.count), name.rangeOfCharacter(from: .controlCharacters) == nil,
              (8...128).contains(password.utf16.count), avatarIDs.contains(avatar) else {
            throw MacError.message("用户名需 1–32 个字符，密码需 8–128 个字符。",
                                   "Use 1–32 characters for the username and 8–128 for the password.")
        }
        let folder = try directory("Local", in: root)
        let url = folder.appendingPathComponent("accounts.json")
        let fd = open(folder.appendingPathComponent(".registry.lock").path, O_RDWR | O_CREAT | O_NOFOLLOW | O_CLOEXEC, 0o600)
        guard fd >= 0 else { throw invalid }
        defer { close(fd) }
        guard flock(fd, LOCK_EX | LOCK_NB) == 0 else { throw invalid }
        var users = [Local]()
        do {
            let data = try PlannerFiles.readData(url, limit: 1024 * 1024, privateFile: true)
            users = try JSONDecoder().decode([Local].self, from: data)
        } catch let error as NSError where error.domain == NSPOSIXErrorDomain && error.code == Int(ENOENT) {
            // New installation.
        } catch { throw invalid }

        let saved = users.first { $0.name.caseInsensitiveCompare(name) == .orderedSame }
        let record: Local
        if create {
            guard saved == nil else { throw MacError.message("此用户名已存在，请登录。", "This username is taken. Sign in instead.") }
            var salt = [UInt8](repeating: 0, count: 16)
            guard SecRandomCopyBytes(kSecRandomDefault, salt.count, &salt) == errSecSuccess else { throw invalid }
            record = Local(id: UUID(), name: name, avatar: avatar, salt: Data(salt), verifier: try derive(password, salt: Data(salt)))
            users.append(record)
            let encoded = try JSONEncoder().encode(users)
            guard encoded.count <= 1024 * 1024 else { throw invalid }
            try PlannerFiles.writePrivate(encoded, to: url)
        } else {
            let candidate = try derive(password, salt: saved?.salt ?? Data(repeating: 0, count: 16))
            guard let found = saved, found.verifier.count == 32,
                  cky_password_matches(Array(candidate), Array(found.verifier)) != 0 else { throw incorrect }
            record = found
        }
        let id = record.id.uuidString.lowercased()
        return AccountProfile(kind: "local", id: id, name: record.name, avatar: record.avatar,
                              directory: try directory(id, in: folder))
    }
}

struct AccountConfig: Decodable {
    let url: String
    let publishableKey: String
    let providers: [String]

    static func load() -> (config: AccountConfig, api: AccountAPI)? {
        guard let file = Bundle.main.url(forResource: "accounts", withExtension: "json"),
              let data = try? PlannerFiles.readData(file, limit: 16_384),
              let config = try? JSONDecoder().decode(Self.self, from: data),
              !config.providers.isEmpty,
              Set(config.providers).isSubset(of: ["google", "apple", "custom:wechat", "facebook", "phone"]),
              let api = try? AccountAPI(url: config.url, publishableKey: config.publishableKey) else { return nil }
        return (config, api)
    }
}
