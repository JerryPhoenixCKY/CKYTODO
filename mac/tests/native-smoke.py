"""Run the bundled WebKit/native tests against generated, synthetic ZIP files."""

from pathlib import Path
from subprocess import run
from tempfile import TemporaryDirectory
from zipfile import ZIP_DEFLATED, ZIP_STORED, ZipFile


def calendar(title, start, end):
    # Classic CR-only records and a shared UID in two independent VCALENDARs.
    lines = ["BEGIN:VCALENDAR", "VERSION:2.0", "PRODID:-//CKYTODO//QA//EN",
             "BEGIN:VEVENT", "UID:class-1", "DTSTAMP:20260101T000000Z",
             "DTSTART:20300109T" + start, "DTEND:20300109T" + end,
             "RRULE:FREQ=WEEKLY;COUNT=2", "SUMMARY:" + title,
             "END:VEVENT", "END:VCALENDAR", ""]
    return "\r".join(lines).encode("utf-8-sig")


def fixtures(folder):
    bundle = folder / "模拟课程.ZIP"
    morning = calendar("合成晨课", "090000", "100000")
    afternoon = calendar("合成午课", "140000", "150000")
    with ZipFile(bundle, "w", ZIP_DEFLATED) as archive:
        archive.writestr("./term/morning.ics", morning)
        archive.writestr("term/第二门.ICS", afternoon)
        archive.writestr("__MACOSX/._morning.ics", b"metadata")
        archive.writestr("term/.hidden.ics", b"metadata")
        archive.writestr("readme.txt", b"plain text")
    incomplete = folder / "incomplete.zip"
    with ZipFile(incomplete, "w", ZIP_DEFLATED) as archive:
        archive.writestr("morning.ics", morning)
        archive.writestr("broken.ics", b"BEGIN:VCALENDAR\rBEGIN:VEVENT\r")
    damaged = folder / "damaged.zip"
    with ZipFile(damaged, "w", ZIP_STORED) as archive:
        archive.writestr("morning.ics", morning)
        archive.writestr("afternoon.ics", afternoon)
    # Change one stored byte without updating its CRC.
    contents = bytearray(damaged.read_bytes())
    contents[contents.index(afternoon) + afternoon.index(b"class-1")] ^= 1
    damaged.write_bytes(contents)
    truncated = folder / "truncated.zip"
    truncated.write_bytes(bundle.read_bytes()[:-22])
    oversized = folder / "large.zip"
    with ZipFile(oversized, "w", ZIP_DEFLATED) as archive:
        archive.writestr("morning.ics", morning)
        archive.writestr("large.ics", b"A" * (2 * 1024 * 1024))
    return [bundle, bundle, incomplete, damaged, truncated, oversized]


if __name__ == "__main__":
    root = Path(__file__).resolve().parents[2]
    with TemporaryDirectory() as temporary:
        folder = Path(temporary)
        run(["bash", root / "mac/build.sh", "--self-test-build", folder], check=True)
        run([folder / "CKYTODO.app/Contents/MacOS/CKYTODO", "--self-test",
             *fixtures(folder)], check=True, timeout=150)
