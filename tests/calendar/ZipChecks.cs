using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Text;
using System.Threading;
using Dayfold;

static class ZipChecks
{
    static void Check(bool condition, string message)
    {
        if (!condition) throw new InvalidOperationException(message);
    }

    static string Calendar(string title)
    {
        return "BEGIN:VCALENDAR\rVERSION:2.0\rBEGIN:VEVENT\rUID:test\rSUMMARY:" + title +
            "\rDTSTART:20260202T090000\rRRULE:FREQ=WEEKLY;COUNT=3\rEND:VEVENT\rEND:VCALENDAR\r";
    }

    static void Add(ZipArchive archive, string name, string text)
    {
        var bytes = Encoding.UTF8.GetBytes(text);
        using (var writer = archive.CreateEntry(name).Open()) writer.Write(bytes, 0, bytes.Length);
    }

    static byte[] Zip(Action<ZipArchive> populate)
    {
        using (var buffer = new MemoryStream()) {
            using (var archive = new ZipArchive(buffer, ZipArchiveMode.Create, true)) populate(archive);
            return buffer.ToArray();
        }
    }

    static string Import(string path, byte[] data)
    {
        File.WriteAllBytes(path, data);
        return ScheduleTransfer.FromFile(path, CancellationToken.None);
    }

    static void Reject(string path, byte[] data, string test)
    {
        try { Import(path, data); }
        catch (InvalidDataException) { return; }
        catch (FormatException) { return; }
        throw new InvalidOperationException("Accepted invalid archive: " + test);
    }

    static void Main()
    {
        string stem = Path.Combine(Path.GetTempPath(), "CKY-zip-" + Guid.NewGuid().ToString("N"));
        string path = stem + ".ZiP", plain = stem + ".ics";
        try {
            string first = Calendar("Lecture"), second = Calendar("Seminar");
            var valid = Zip(archive => {
                Add(archive, "./semester/lecture.ICS", "\uFEFF" + first);
                Add(archive, "seminar.ics", second.Replace("\r", "\r\n"));
                Add(archive, "__MACOSX/lectures.ics", "ignored");
                Add(archive, "folder/._info.ics", "ignored");
                Add(archive, ".metadata/file.ics", "ignored");
                Add(archive, "readme.txt", "ignored");
            });
            var expected = (first + second.TrimEnd('\r')).Replace('\r', '\n');
            string text = Import(path, valid);
            Check(text == expected && ScheduleTransfer.FromFile(path, CancellationToken.None) == text, "Nested archive or repeat import.");
            var events = CalendarEngine.Read(text, new DateTime(2026, 2, 1), new DateTime(2026, 3, 1));
            Check(events.Count == 6 && events.Count(e => e.Title == "Lecture") == 3, "Independent calendars with recurring events sharing a UID.");
            File.WriteAllText(plain, first);
            Check(ScheduleTransfer.FromFile(plain, CancellationToken.None) == first, "Direct ICS import.");
            Reject(path, Zip(archive => Add(archive, "readme.txt", "hello")), "no calendars");
            Reject(path, Zip(archive => { Add(archive, "good.ics", first); Add(archive, "bad.ics", "broken"); }), "one malformed member");
            Reject(path, valid.Take(valid.Length - 1).ToArray(), "truncated");
            // Alter metadata on an otherwise readable ZIP to exercise integrity/encryption checks.
            int header = (int)BitConverter.ToUInt32(valid, valid.Length - 6);
            var corrupt = (byte[])valid.Clone();
            corrupt[header + 16] ^= 1;
            Reject(path, corrupt, "CRC");
            var protectedEntry = (byte[])valid.Clone();
            protectedEntry[header + 8] |= 1;
            Reject(path, protectedEntry, "encryption");
            Reject(path, Zip(archive => {
                for (int i = 0; i < 129; i++) Add(archive, i + ".ics", first);
            }), "calendar count");
            Reject(path, Zip(archive => {
                for (int i = 0; i < 2049; i++) archive.CreateEntry(i + ".txt");
            }), "entry count");
            Reject(path, Zip(archive => {
                string large = Calendar(new string('X', 1024 * 1024));
                Add(archive, "1.ics", large); Add(archive, "2.ics", large);
            }), "expanded size");
            Reject(path, new byte[16 * 1024 * 1024 + 1], "archive size");
            Console.WriteLine("Calendar ZIP Windows passed: file dispatch, canonical text, recurrence, metadata, limits and all-or-nothing errors.");
        } finally {
            File.Delete(path);
            File.Delete(plain);
        }
    }
}
