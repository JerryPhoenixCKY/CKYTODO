import Foundation
import Darwin

enum ScheduleArchive {
    static let fileLimit = 16 * 1024 * 1024
    static let calendarLimit = 2 * 1024 * 1024
    private static let unreadable = MacError.message("无法读取 ZIP 压缩包，请重新下载后再导入。", "The ZIP archive could not be read. Download it again and retry the import.")
    private static let oversized = MacError.message("压缩包中的日历内容合计最多为 2 MiB。", "The combined calendar data in a ZIP archive cannot exceed 2 MiB.")

    // The seekable ZIP reader builds its directory at open time. Check the
    // directory structure and limit its entry count before that allocation.
    private static func checkDirectory(_ bytes: UnsafeRawBufferPointer) throws {
        func uint16(_ offset: Int) -> Int { Int(bytes[offset]) | Int(bytes[offset + 1]) << 8 }
        func uint32(_ offset: Int) -> Int { uint16(offset) | uint16(offset + 2) << 16 }
        guard bytes.count >= 22 else { throw unreadable }
        let tail = bytes.count - 22
        for end in stride(from: tail, through: max(0, tail - 65535), by: -1) {
            guard uint32(end) == 0x06054b50, uint16(end + 20) == tail - end else { continue }
            let count = uint16(end + 10)
            guard uint32(end + 4) == 0, uint16(end + 8) == count else { throw unreadable }
            guard count <= 2048 else { throw MacError.message("ZIP 压缩包最多可包含 2048 个条目。", "A ZIP archive can contain up to 2,048 entries.") }
            var offset = uint32(end + 16)
            guard offset + uint32(end + 12) == end else { throw unreadable }
            for _ in 0..<count {
                guard offset + 46 <= end, uint32(offset) == 0x02014b50 else { throw unreadable }
                offset += 46 + uint16(offset + 28) + uint16(offset + 30) + uint16(offset + 32)
            }
            guard offset == end else { throw unreadable }
            return
        }
        throw unreadable
    }

    static func read(_ url: URL) throws -> String {
        let bytes: Data
        do { bytes = try PlannerFiles.readData(url, limit: fileLimit) }
        catch MacError.tooLarge { throw MacError.message("课表压缩包最多可导入 16 MiB。", "Timetable ZIP files cannot exceed 16 MiB.") }
        // Keep the underlying memory alive while libarchive seeks through the ZIP.
        return try bytes.withUnsafeBytes { (buffer: UnsafeRawBufferPointer) -> String in
            try checkDirectory(buffer)
            // libarchive converts header names through the thread locale.
            // Cocoa processes can still have the POSIX locale for C APIs.
            guard let locale = cky_archive_locale() else { throw unreadable }
            let previousLocale = uselocale(locale)
            defer { uselocale(previousLocale); freelocale(locale) }
            guard let address = buffer.baseAddress, let reader = archive_read_new() else { throw unreadable }
            defer { archive_read_free(reader) }
            guard archive_read_support_format_zip_seekable(reader) == CKArchiveOK,
                  archive_read_open_memory(reader, address, buffer.count) == CKArchiveOK else { throw unreadable }
            var members = [String]()
            var count = 0, totalRaw = 0, totalText = 0
            var scratch = [UInt8](repeating: 0, count: 8192)
            while true {
                var entry: OpaquePointer?
                let status = archive_read_next_header(reader, &entry)
                if status == CKArchiveEOF { break }
                guard status == CKArchiveOK, let entry = entry else { throw unreadable }
                count += 1
                guard count <= 2048 else { throw MacError.message("ZIP 压缩包最多可包含 2048 个条目。", "A ZIP archive can contain up to 2,048 entries.") }
                guard let path = archive_entry_pathname_utf8(entry) ?? archive_entry_pathname(entry) else { throw unreadable }
                let parts = String(cString: path).split { $0 == "/" || $0 == "\\" }
                guard archive_entry_filetype(entry) == S_IFREG, let name = parts.last,
                      name.lowercased().hasSuffix(".ics"),
                      !parts.contains(where: { ($0.hasPrefix(".") && $0 != ".") || $0.lowercased() == "__macosx" }) else {
                    guard archive_read_data_skip(reader) == CKArchiveOK else { throw unreadable }
                    continue
                }
                guard members.count < 128 else { throw MacError.message("单个 ZIP 最多可导入 128 个 ICS 文件。", "A single ZIP archive can contain up to 128 ICS files.") }
                guard archive_entry_is_encrypted(entry) == 0 else { throw MacError.message("请先使用未加密的课表 ZIP 文件。", "Choose a timetable ZIP file without encryption.") }
                guard archive_entry_size(entry) <= Int64(calendarLimit - totalRaw) else { throw oversized }
                var data = Data()
                while true {
                    let size = scratch.withUnsafeMutableBytes { archive_read_data(reader, $0.baseAddress, $0.count) }
                    guard size >= 0 else { throw unreadable }
                    if size == 0 { break }
                    guard size <= calendarLimit - totalRaw else { throw oversized }
                    totalRaw += size
                    data.append(contentsOf: scratch.prefix(size))
                }
                let text = try PlannerFiles.decodeXML(data)
                    .replacingOccurrences(of: "\r\n", with: "\n")
                    .replacingOccurrences(of: "\r", with: "\n")
                    .trimmingCharacters(in: CharacterSet(charactersIn: "\n"))
                guard text.prefix("BEGIN:VCALENDAR\n".count).uppercased() == "BEGIN:VCALENDAR\n",
                      text.suffix("\nEND:VCALENDAR".count).uppercased() == "\nEND:VCALENDAR" else {
                    throw MacError.message("压缩包中有不完整的 ICS 文件，未导入日程。", "The ZIP contains an incomplete ICS file. No events were imported.")
                }
                totalText += text.utf8.count + (members.isEmpty ? 0 : 1)
                guard totalText <= calendarLimit else { throw oversized }
                members.append(text)
            }
            guard !members.isEmpty else { throw MacError.message("ZIP 压缩包中没有可导入的 ICS 文件。", "The ZIP archive contains no importable ICS files.") }
            return members.joined(separator: "\n")
        }
    }
}
