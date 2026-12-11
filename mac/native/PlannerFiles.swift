import Foundation
import Darwin

enum MacError: LocalizedError {
    case message(String)
    case tooLarge
    var errorDescription: String? {
        switch self {
        case .message(let text): return text
        case .tooLarge: return "文件过大，无法导入。"
        }
    }
}

// The app and all its web views share one writer. An exclusive lock also covers
// direct launches of the executable outside Launch Services.
final class PlannerFiles {
    let directory: URL
    let primary: URL
    let backup: URL
    let font: URL
    private let lockFD: Int32
    static let maxXML = 64 * 1024 * 1024
    static let maxFont = 16 * 1024 * 1024

    init(directory: URL) throws {
        self.directory = directory
        primary = directory.appendingPathComponent("planner.xml")
        backup = directory.appendingPathComponent("planner.xml.bak")
        font = directory.appendingPathComponent("LemiPixel.ttf")
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true,
                                                attributes: [.posixPermissions: 0o700])
        let handle = open(directory.appendingPathComponent(".lock").path, O_RDWR | O_CREAT | O_CLOEXEC, 0o600)
        guard handle >= 0 else { throw MacError.message("无法打开数据目录。") }
        guard flock(handle, LOCK_EX | LOCK_NB) == 0 else {
            close(handle)
            throw MacError.message("另一个 CKYTODO 进程正在使用此数据目录。")
        }
        lockFD = handle
    }

    deinit { close(lockFD) }

    static func readData(_ url: URL, limit: Int) throws -> Data {
        let file = try FileHandle(forReadingFrom: url)
        defer { try? file.close() }
        guard try file.seekToEnd() <= UInt64(limit) else { throw MacError.tooLarge }
        try file.seek(toOffset: 0)
        let data = try file.read(upToCount: limit + 1) ?? Data()
        guard data.count <= limit else { throw MacError.tooLarge }
        return data
    }

    static func decodeXML(_ data: Data) throws -> String {
        if data.starts(with: [0xff, 0xfe]) || data.starts(with: [0xfe, 0xff]) {
            if let text = String(data: data, encoding: .utf16) { return text }
        } else if let text = String(data: data, encoding: .utf8) {
            return text.hasPrefix("\u{feff}") ? String(text.dropFirst()) : text
        }
        throw MacError.message("文件的文字编码无法读取。")
    }

    private func diskXML(_ url: URL) throws -> String? {
        guard FileManager.default.fileExists(atPath: url.path) else { return nil }
        do { return try Self.decodeXML(Self.readData(url, limit: Self.maxXML)) }
        catch MacError.tooLarge { return "<UnsupportedCKYTODOFileSize/>" }
        catch is MacError { return "<" }
        // Read permission and I/O errors propagate. They must never be mistaken for a new user.
    }

    func read() throws -> (xml: String?, backup: String?) {
        return (try diskXML(primary), try diskXML(backup))
    }

    private func archive(_ url: URL, reason: String) throws {
        let target = directory.appendingPathComponent(reason + "-" + UUID().uuidString + ".xml")
        try FileManager.default.copyItem(at: url, to: target)
    }

    func save(_ xml: String, recovery: Bool, restore: Bool) throws {
        let data = Data(xml.utf8)
        guard !data.isEmpty, data.count <= Self.maxXML else { throw MacError.message("数据超过支持的 64 MiB。") }
        let fm = FileManager.default
        let havePrimary = fm.fileExists(atPath: primary.path)
        let haveBackup = fm.fileExists(atPath: backup.path)
        if restore || recovery {
            if havePrimary { try archive(primary, reason: recovery ? "damaged" : "before-restore") }
            if restore && haveBackup { try archive(backup, reason: "before-restore-backup") }
        }
        if !recovery && !restore && havePrimary {
            let previous = try Self.readData(primary, limit: Self.maxXML)
            try previous.write(to: backup, options: .atomic)
        } else if !haveBackup {
            try data.write(to: backup, options: .atomic)
        }
        try data.write(to: primary, options: .atomic)
    }
}
