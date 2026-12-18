import AppKit
import CoreText
import CryptoKit
import Darwin
import WebKit

// A device-local catalog. Only content digests are used to address files.
struct LocalFonts: Codable {
    private(set) var imported = [String: String]()
    private(set) var selected = [String: String]()

    private static let badFont = MacError.message("请选择有效的 TTF 或 OTF 字体。", "Choose a valid TTF or OTF font.")
    private static let missing = MacError.message("字体文件不可用，请重新导入。", "Font unavailable. Import it again.")
    private static let maxCatalogBytes = 1024 * 1024
    private static func digest(_ data: Data) -> String {
        SHA256.hash(data: data).map { String(format: "%02x", Int($0)) }.joined()
    }

    private static func catalog(_ storage: PlannerFiles) -> URL {
        storage.directory.appendingPathComponent("fonts.json")
    }

    static func load(_ storage: PlannerFiles) throws -> LocalFonts {
        let url = catalog(storage)
        guard FileManager.default.fileExists(atPath: url.path) else { return LocalFonts() }
        let data = try PlannerFiles.readData(url, limit: maxCatalogBytes, privateFile: true)
        return try JSONDecoder().decode(LocalFonts.self, from: data)
    }

    private func save(_ storage: PlannerFiles) throws {
        let bytes = try JSONEncoder().encode(self)
        guard bytes.count <= Self.maxCatalogBytes else {
            throw MacError.message("字体库已满，请先移除不用的字体。", "The font library is full. Remove an unused font first.")
        }
        try PlannerFiles.writePrivate(bytes, to: Self.catalog(storage))
    }

    private func file(_ id: String, in storage: PlannerFiles) throws -> URL {
        guard id.utf8.count == 64, id.utf8.allSatisfy({ (48...57).contains($0) || (97...102).contains($0) }) else {
            throw Self.missing
        }
        return storage.directory.appendingPathComponent("font-\(id).sfnt")
    }

    func read(_ id: String, in storage: PlannerFiles, widget: Bool = false) throws -> Data {
        guard imported[id] != nil, !widget || selected.values.contains(id) else { throw Self.missing }
        let data = try PlannerFiles.readData(file(id, in: storage), limit: PlannerFiles.maxFont, privateFile: true)
        guard Self.digest(data) == id else { throw Self.missing }
        return data
    }

    mutating func add(_ url: URL, to storage: PlannerFiles) throws -> String {
        guard ["ttf", "otf"].contains(url.pathExtension.lowercased()) else { throw Self.badFont }
        let data: Data
        do { data = try PlannerFiles.readData(url, limit: PlannerFiles.maxFont) }
        catch MacError.tooLarge {
            throw MacError.message("字体文件最大为 64 MiB。", "Choose a font no larger than 64 MiB.")
        }
        guard data.count >= 12, data.starts(with: [0, 1, 0, 0]) || data.starts(with: "OTTO".utf8) || data.starts(with: "true".utf8),
              let provider = CGDataProvider(data: data as CFData), let font = CGFont(provider), font.numberOfGlyphs > 0 else {
            throw Self.badFont
        }
        let face = CTFontCreateWithGraphicsFont(font, 14, nil, nil)
        let name = (CTFontCopyFullName(face) as String).components(separatedBy: .controlCharacters)
            .joined().trimmingCharacters(in: .whitespacesAndNewlines)
        guard !name.isEmpty else { throw Self.badFont }
        let id = Self.digest(data)
        let destination = try file(id, in: storage)
        let isNew = !FileManager.default.fileExists(atPath: destination.path)
        try PlannerFiles.writePrivate(data, to: destination)
        imported[id] = String(name.prefix(160))
        do { try save(storage) }
        catch {
            if isNew { unlink(destination.path) }
            throw error
        }
        return id
    }

    mutating func select(_ id: String, language: MacLanguage, installed: [String], in storage: PlannerFiles) throws {
        if id.hasPrefix("system:") {
            guard installed.contains(String(id.dropFirst(7))) else { throw Self.missing }
        } else if !id.isEmpty {
            _ = try read(id, in: storage)
        }
        selected[language.rawValue] = id.isEmpty ? nil : id
        try save(storage)
    }

    mutating func remove(_ id: String, in storage: PlannerFiles) throws {
        guard imported[id] != nil else { throw Self.missing }
        guard !selected.values.contains(id) else {
            throw MacError.message("字体正在使用，请先切换字体。", "This font is in use. Switch fonts first.")
        }
        let url = try file(id, in: storage)
        imported.removeValue(forKey: id)
        try save(storage)
        // Never follow aliases, directories or filenames from the catalog.
        if unlink(url.path) != 0 && errno != ENOENT { throw NSError(domain: NSPOSIXErrorDomain, code: Int(errno)) }
    }
}

extension MacHost {
    private var installedFamilies: [String] {
        NSFontManager.shared.availableFontFamilies.filter { !$0.hasPrefix(".") }
    }

    func sendFonts(to view: WKWebView) {
        let storage = files!
        let main = view === mainView
        fileQueue.async {
            do {
                let library = try LocalFonts.load(storage)
                DispatchQueue.main.async { self.publishFonts(library, to: view) }
            } catch {
                if main {
                    DispatchQueue.main.async { self.send(view, ["type": "fontError", "message": self.describe(error)]) }
                }
            }
        }
    }

    private func publishFonts(_ library: LocalFonts, to view: WKWebView, focus: String? = nil, partial: Bool = false) {
        var event: [String: Any] = ["type": "fontCatalog", "selected": library.selected]
        if view === mainView {
            event["imported"] = library.imported
            event["installed"] = installedFamilies
            event["focus"] = focus
            event["partial"] = partial
        }
        send(view, event)
    }

    func changeFont(_ action: String, _ payload: [String: Any], sources: [URL] = []) {
        let id = payload["id"] as? String ?? ""
        let locale = language
        let installed = installedFamilies
        let storage = files!
        fileQueue.async {
            do {
                var library = try LocalFonts.load(storage)
                var focus: String?, failure: Error?
                switch action {
                case "importFont":
                    for url in sources {
                        do {
                            var candidate = library
                            let added = try autoreleasepool { try candidate.add(url, to: storage) }
                            library = candidate
                            if focus == nil { focus = added }
                        } catch { failure = error }
                    }
                    if focus == nil, let error = failure { throw error }
                case "selectFont":
                    guard payload["language"] as? String == locale.rawValue, payload["id"] is String else {
                        throw MacError.message("界面语言已更改，请重新选择。", "Language changed. Choose the font again.")
                    }
                    try library.select(id, language: locale, installed: installed, in: storage)
                case "removeFont": try library.remove(id, in: storage)
                default: return
                }
                let snapshot = library, preview = focus, partial = failure != nil
                DispatchQueue.main.async {
                    self.publishFonts(snapshot, to: self.mainView, focus: preview, partial: partial)
                    if action == "selectFont" && self.cardReady { self.publishFonts(snapshot, to: self.cardView) }
                }
            } catch {
                DispatchQueue.main.async {
                    self.send(self.mainView, ["type": "fontError", "message": self.describe(error)])
                }
            }
        }
    }

    // Keep WKWebView's read access confined to its bundle. Send one bounded
    // block per acknowledgement instead of a single large base64 message.
    func readFont(_ payload: [String: Any], for web: WKWebView) {
        let widget = web === cardView
        guard let id = payload["id"] as? String, let token = payload["token"] as? String,
              token.utf8.count <= 80 else { return }
        let role = widget ? "widget" : (payload["preview"] as? Bool == true ? "preview" : "active")
        let storage = files!
        fontRequests[role] = token
        fileQueue.async {
            do {
                let library = try LocalFonts.load(storage)
                let data = try library.read(id, in: storage, widget: widget)
                DispatchQueue.main.async { self.sendBlock(data, offset: 0, token: token, role: role, to: web) }
            } catch {
                DispatchQueue.main.async {
                    self.send(web, ["type": "fontError", "token": token, "message": self.describe(error)])
                }
            }
        }
    }

    private func sendBlock(_ data: Data, offset: Int, token: String, role: String, to view: WKWebView) {
        guard fontRequests[role] == token else { return }
        let end = min(data.count, offset + 768 * 1024)
        send(view, ["type": "fontBlock", "token": token, "offset": offset, "size": data.count,
                    "data": data[offset..<end].base64EncodedString()]) {
            if end < data.count { self.sendBlock(data, offset: end, token: token, role: role, to: view) }
        }
    }
}
