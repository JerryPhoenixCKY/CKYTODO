import Foundation
import Darwin

// The UI chooses the language only when it presents the error. File and
// network work can finish after the user has changed languages.
enum MacLanguage: String {
    case zh, en
    case traditional = "zh-Hant"

    func callAsFunction(_ chinese: String, _ english: String) -> String {
        switch self {
        case .zh: return chinese
        case .en: return english
        case .traditional: return Self.traditionalLabels?.label(chinese) ?? chinese
        }
    }

    // The same authored vocabulary is bundled for both WebKit views and the native menus.
    private static let traditionalLabels: TraditionalLabels? = {
        guard let url = Bundle.main.url(forResource: "zh-hant", withExtension: "js", subdirectory: "web"),
              let source = try? String(contentsOf: url, encoding: .utf8),
              let start = source.firstIndex(of: "{"), let end = source.lastIndex(of: "}"), start < end,
              let table = try? JSONDecoder().decode(TraditionalLabels.Table.self, from: Data(source[start...end].utf8))
        else { return nil }
        return TraditionalLabels(table)
    }()

    private struct TraditionalLabels {
        struct Table: Decodable {
            let from: String
            let to: String
            let phrases: [String: String]
        }
        let characters: [Character: Character]
        let phrases: [(key: String, value: String)]

        init(_ table: Table) {
            characters = Dictionary(zip(table.from, table.to), uniquingKeysWith: { first, _ in first })
            phrases = table.phrases.filter { !$0.key.isEmpty }.sorted { $0.key.count > $1.key.count }
        }

        func label(_ text: String) -> String {
            var result = "", rest = text[...]
            while let c = rest.first {
                if let match = phrases.first(where: { rest.hasPrefix($0.key) }) {
                    result += match.value
                    rest = rest.dropFirst(match.key.count)
                } else {
                    result.append(characters[c] ?? c)
                    rest = rest.dropFirst()
                }
            }
            return result
        }
    }
}

enum MacError: LocalizedError {
    case message(String, String)
    case tooLarge
    var errorDescription: String? { description(in: .zh) }

    func description(in language: MacLanguage) -> String {
        switch self {
        case .message(let zh, let en): return language(zh, en)
        case .tooLarge: return language("文件过大，无法导入。", "The file is too large to import.")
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
    static let maxFont = 64 * 1024 * 1024

    init(directory: URL) throws {
        self.directory = directory
        primary = directory.appendingPathComponent("planner.xml")
        backup = directory.appendingPathComponent("planner.xml.bak")
        font = directory.appendingPathComponent("LemiPixel.ttf")
        try FileManager.default.createDirectory(at: directory, withIntermediateDirectories: true,
                                                attributes: [.posixPermissions: 0o700])
        let handle = open(directory.appendingPathComponent(".lock").path, O_RDWR | O_CREAT | O_CLOEXEC | O_NOFOLLOW, 0o600)
        guard handle >= 0 else { throw MacError.message("无法打开数据目录。", "The data folder could not be opened.") }
        guard flock(handle, LOCK_EX | LOCK_NB) == 0 else {
            close(handle)
            throw MacError.message("另一个 CKYTODO 进程正在使用此数据目录。", "Another copy of CKYTODO is using this data folder.")
        }
        lockFD = handle
    }

    deinit { close(lockFD) }

    private static func fileError() -> NSError {
        NSError(domain: NSPOSIXErrorDomain, code: Int(errno))
    }

    private static func openRegular(_ url: URL, privateFile: Bool) throws -> (FileHandle, Int64) {
        let flags = O_RDONLY | O_CLOEXEC | O_NONBLOCK | (privateFile ? O_NOFOLLOW : 0)
        let fd = open(url.path, flags)
        guard fd >= 0 else { throw fileError() }
        let file = FileHandle(fileDescriptor: fd, closeOnDealloc: true)
        var info = stat()
        guard fstat(fd, &info) == 0 else { throw fileError() }
        guard info.st_mode & mode_t(S_IFMT) == mode_t(S_IFREG) else { throw MacError.message("请选择普通文件。", "Choose a regular file.") }
        return (file, info.st_size)
    }

    static func readData(_ url: URL, limit: Int, privateFile: Bool = false) throws -> Data {
        let (file, size) = try openRegular(url, privateFile: privateFile)
        defer { try? file.close() }
        guard size >= 0, size <= Int64(limit) else { throw MacError.tooLarge }
        var data = Data()
        data.reserveCapacity(Int(size))
        while let chunk = try file.read(upToCount: min(256 * 1024, limit - data.count + 1)), !chunk.isEmpty {
            guard chunk.count <= limit - data.count else { throw MacError.tooLarge }
            data.append(chunk)
        }
        return data
    }

    static func decodeXML(_ data: Data) throws -> String {
        if data.starts(with: [0xff, 0xfe]) || data.starts(with: [0xfe, 0xff]) {
            if let text = String(data: data, encoding: .utf16) { return text }
        } else if let text = String(data: data, encoding: .utf8) {
            return text.hasPrefix("\u{feff}") ? String(text.dropFirst()) : text
        }
        throw MacError.message("文件的文字编码无法读取。", "The file uses an unsupported text encoding.")
    }

    private func diskXML(_ url: URL) throws -> String? {
        let data: Data
        do { data = try Self.readData(url, limit: Self.maxXML, privateFile: true) }
        catch let e as NSError where e.domain == NSPOSIXErrorDomain && e.code == Int(ENOENT) { return nil }
        catch MacError.tooLarge { return "<UnsupportedCKYTODOFileSize/>" }
        // Only invalid contents are recoverable; permission and file-type errors leave the store untouched.
        do { return try Self.decodeXML(data) } catch { return "<" }
    }

    func read() throws -> (xml: String?, backup: String?) {
        return (try diskXML(primary), try diskXML(backup))
    }

    private func archive(_ url: URL, reason: String, sanitized: String? = nil) throws {
        let target = directory.appendingPathComponent(reason + "-" + UUID().uuidString + ".xml")
        let (input, size) = try Self.openRegular(url, privateFile: true)
        defer { try? input.close() }
        if let sanitized = sanitized {
            try Self.writePrivate(Data(sanitized.utf8), to: target)
            return
        }
        try Self.replacePrivately(at: target) { output in
            var copied: Int64 = 0
            while let chunk = try input.read(upToCount: 256 * 1024), !chunk.isEmpty {
                copied += Int64(chunk.count)
                guard copied <= size else { throw MacError.message("原数据已变化，请重新恢复。", "The original data changed. Try restoring again.") }
                try output.write(contentsOf: chunk)
            }
            guard copied == size else { throw MacError.message("原数据已变化，请重新恢复。", "The original data changed. Try restoring again.") }
        }
    }

    static func writePrivate(_ data: Data, to target: URL) throws {
        try replacePrivately(at: target) { try $0.write(contentsOf: data) }
    }

    // Create the replacement with owner-only permissions before writing any private contents.
    private static func replacePrivately(at target: URL, write: (FileHandle) throws -> Void) throws {
        let temporary = target.deletingLastPathComponent().appendingPathComponent(".ckytodo-" + UUID().uuidString + ".tmp")
        let fd = open(temporary.path, O_WRONLY | O_CREAT | O_EXCL | O_CLOEXEC, 0o600)
        guard fd >= 0 else { throw fileError() }
        let file = FileHandle(fileDescriptor: fd, closeOnDealloc: true)
        defer { try? file.close(); unlink(temporary.path) }
        try write(file)
        try file.synchronize()
        try file.close()
        guard rename(temporary.path, target.path) == 0 else { throw fileError() }
    }

    func save(_ xml: String, recovery: Bool, restore: Bool,
              archiveXML: String? = nil, cleanBackup: String? = nil) throws {
        let data = Data(xml.utf8)
        guard !data.isEmpty, data.count <= Self.maxXML else { throw MacError.message("数据超过支持的 64 MiB。", "The data exceeds the 64 MiB limit.") }
        for snapshot in [archiveXML, cleanBackup].compactMap({ $0 }) {
            guard !snapshot.isEmpty, snapshot.utf8.count <= Self.maxXML else { throw MacError.tooLarge }
        }
        let fm = FileManager.default
        let havePrimary = fm.fileExists(atPath: primary.path)
        let haveBackup = fm.fileExists(atPath: backup.path)
        if restore || recovery {
            if havePrimary { try archive(primary, reason: recovery ? "damaged" : "before-restore", sanitized: archiveXML) }
            if restore && haveBackup { try archive(backup, reason: "before-restore-backup", sanitized: cleanBackup) }
        }
        if let cleanBackup = cleanBackup {
            // Never rotate purged tasks back into the automatic recovery file.
            try Self.writePrivate(Data(cleanBackup.utf8), to: backup)
        } else if !recovery && !restore && havePrimary {
            let previous = try Self.readData(primary, limit: Self.maxXML, privateFile: true)
            try Self.writePrivate(previous, to: backup)
        } else if !haveBackup {
            try Self.writePrivate(data, to: backup)
        }
        try Self.writePrivate(data, to: primary)
    }
}
