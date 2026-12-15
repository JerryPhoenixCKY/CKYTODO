using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;

namespace Dayfold
{
    internal static class CalendarZip
    {
        const int MaxArchiveBytes = 16 * 1024 * 1024;
        const int MaxEntries = 2048, MaxCalendars = 128;

        sealed class EntryInfo
        {
            public uint Checksum;
            public ushort Flags, Method;
        }

        internal static string Read(Stream stream, CancellationToken token)
        {
            if (stream.Length > MaxArchiveBytes) throw new InvalidDataException(UiLang.Pick("课表压缩包最多可导入 16 MiB。", "The timetable ZIP file cannot exceed 16 MiB."));
            token.ThrowIfCancellationRequested();
            var info = DirectoryInfo(stream);
            stream.Position = 0;
            using (var archive = new ZipArchive(stream, ZipArchiveMode.Read, true)) {
                if (archive.Entries.Count != info.Length) throw Damaged();
                var output = new StringBuilder();
                int calendars = 0, expandedBytes = 0, outputBytes = 0;
                for (int i = 0; i < info.Length; i++) {
                    token.ThrowIfCancellationRequested();
                    var entry = archive.Entries[i];
                    if (!IsCalendar(entry)) continue;
                    if (++calendars > MaxCalendars) throw new InvalidDataException(UiLang.Pick("一个 ZIP 最多可包含 128 个日历文件。", "A ZIP file can contain up to 128 calendar files."));
                    if ((info[i].Flags & 0x41) != 0) throw new InvalidDataException(UiLang.Pick("课表含加密的日历文件，请选择未加密的 ZIP。", "This timetable contains encrypted files. Choose an unencrypted ZIP file."));
                    if (info[i].Method != 0 && info[i].Method != 8)
                        throw new InvalidDataException(UiLang.Pick("请使用标准 ZIP 的存储或 Deflate 压缩方式导出课表。", "Export the timetable as a ZIP using Store or Deflate compression."));
                    if (entry.Length > ScheduleTransfer.MaxBytes - expandedBytes) throw TooLarge();
                    int length = (int)entry.Length;
                    var bytes = new byte[length];
                    using (var input = entry.Open()) {
                        int offset = 0;
                        while (offset < length) {
                            token.ThrowIfCancellationRequested();
                            int count = input.Read(bytes, offset, Math.Min(8192, length - offset));
                            if (count == 0) throw Damaged();
                            offset += count;
                        }
                        if (input.ReadByte() != -1 || Checksum(bytes) != info[i].Checksum) throw Damaged();
                    }
                    expandedBytes += length;
                    string text = ScheduleTransfer.DecodeCalendar(bytes, length)
                        .Replace("\r\n", "\n").Replace('\r', '\n').Trim('\n');
                    outputBytes += Encoding.UTF8.GetByteCount(text) + (calendars == 1 ? 0 : 1);
                    if (outputBytes > ScheduleTransfer.MaxBytes) throw TooLarge();
                    if (calendars > 1) output.Append('\n');
                    output.Append(text);
                }
                if (calendars == 0) throw new InvalidDataException(UiLang.Pick("这个 ZIP 中没有可导入的 .ics 日历文件。", "No .ics calendar files were found in this ZIP."));
                string combined = output.ToString();
                CalendarEngine.Validate(combined);
                return combined;
            }
        }

        static bool IsCalendar(ZipArchiveEntry entry)
        {
            int unixType = (entry.ExternalAttributes >> 16) & 0xf000;
            if ((unixType != 0 && unixType != 0x8000) || (entry.ExternalAttributes & 0x10) != 0) return false;
            string name = entry.FullName.Replace('\\', '/');
            return name.EndsWith(".ics", StringComparison.OrdinalIgnoreCase) &&
                !name.Split('/').Any(part => (part != "." && part.StartsWith(".", StringComparison.Ordinal)) ||
                    String.Equals(part, "__MACOSX", StringComparison.OrdinalIgnoreCase));
        }

        // ZipArchive on .NET Framework inflates entry data, but does not expose its CRC or
        // encryption flags. Read those fields from the central directory before opening entries.
        static EntryInfo[] DirectoryInfo(Stream stream)
        {
            const int footerSize = 22, headerSize = 46;
            if (stream.Length < footerSize) throw Damaged();
            int tailSize = (int)Math.Min(footerSize + UInt16.MaxValue, stream.Length);
            long tailPosition = stream.Seek(-tailSize, SeekOrigin.End);
            using (var reader = new BinaryReader(stream, Encoding.UTF8, true)) {
                var tail = reader.ReadBytes(tailSize);
                int end = tail.Length - footerSize;
                while (end >= 0 && (BitConverter.ToUInt32(tail, end) != 0x06054b50 ||
                    BitConverter.ToUInt16(tail, end + 20) != tail.Length - end - footerSize)) end--;
                if (end < 0) throw Damaged();
                int count = BitConverter.ToUInt16(tail, end + 10);
                if (BitConverter.ToUInt32(tail, end + 4) != 0 || BitConverter.ToUInt16(tail, end + 8) != count)
                    throw new InvalidDataException(UiLang.Pick("请将课表保存为单个 ZIP 文件后导入。", "Save the timetable as a single ZIP file before importing it."));
                if (count > MaxEntries) throw new InvalidDataException(UiLang.Pick("一个 ZIP 最多可包含 2048 个文件或目录。", "A ZIP file can contain up to 2,048 files and folders."));
                long size = BitConverter.ToUInt32(tail, end + 12), start = BitConverter.ToUInt32(tail, end + 16);
                long limit = start + size;
                if (limit > tailPosition + end) throw Damaged();
                stream.Position = start;
                var info = new EntryInfo[count];
                for (int i = 0; i < count; i++) {
                    if (stream.Position + headerSize > limit || reader.ReadUInt32() != 0x02014b50) throw Damaged();
                    stream.Position += 4;
                    var entry = new EntryInfo { Flags = reader.ReadUInt16(), Method = reader.ReadUInt16() };
                    stream.Position += 4;
                    entry.Checksum = reader.ReadUInt32();
                    stream.Position += 8;
                    int variable = reader.ReadUInt16() + reader.ReadUInt16() + reader.ReadUInt16();
                    stream.Position += 12L + variable;
                    if (stream.Position > limit) throw Damaged();
                    info[i] = entry;
                }
                // ZipArchive enumerates consecutive file headers. Validate the actual
                // directory boundary before letting it allocate entry objects.
                if (stream.Position < limit) {
                    if (limit - stream.Position < 6 || reader.ReadUInt32() != 0x05054b50) throw Damaged();
                    int signatureBytes = reader.ReadUInt16();
                    if (signatureBytes != limit - stream.Position) throw Damaged();
                    stream.Position = limit;
                }
                if (stream.Position + 4 <= tailPosition + end && reader.ReadUInt32() == 0x02014b50) throw Damaged();
                return info;
            }
        }

        static readonly uint[] CrcTable = MakeCrcTable();
        static uint[] MakeCrcTable()
        {
            var table = new uint[256];
            for (uint i = 0; i < table.Length; i++) {
                uint c = i;
                for (int bit = 0; bit < 8; bit++)
                    c = (c & 1) == 0 ? c >> 1 : (c >> 1) ^ 0xedb88320u;
                table[i] = c;
            }
            return table;
        }

        static uint Checksum(byte[] bytes)
        {
            uint crc = UInt32.MaxValue;
            foreach (byte b in bytes) crc = (crc >> 8) ^ CrcTable[(crc ^ b) & 255];
            return ~crc;
        }

        static InvalidDataException Damaged() { return new InvalidDataException(UiLang.Pick("ZIP 课表不完整或校验失败，请重新下载。", "The timetable ZIP is incomplete or corrupted. Download it again.")); }
        static InvalidDataException TooLarge() { return new InvalidDataException(UiLang.Pick("ZIP 中所有日历解压后合计最多可导入 2 MiB。", "The combined size of all calendars in the ZIP cannot exceed 2 MiB after extraction.")); }
    }
}
