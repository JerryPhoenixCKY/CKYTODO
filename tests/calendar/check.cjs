const assert = require("node:assert/strict");
const fs = require("node:fs");
const path = require("node:path");
require("../../mac/web/calendar-zones.js");
require("../../mac/web/calendar-engine.js");
const {read, validate} = globalThis.CKCalendar;
const fixture = fs.readFileSync(path.join(__dirname, "course.ics"), "utf8");
const expected = fs.readFileSync(path.join(__dirname, "expected.tsv"), "utf8").trim().split(/\r?\n/).slice(1);
function stamp(date, utc) {
    const getter = part => date["get" + (utc ? "UTC" : "") + part]();
    const pad = n => String(n).padStart(2, "0");
    return getter("FullYear") + "-" + pad(getter("Month")+1) + "-" + pad(getter("Date")) + " " +
        pad(getter("Hours")) + ":" + pad(getter("Minutes"));
}
const sample = fs.readFileSync(path.join(__dirname, "../../docs/examples/spring-timetable.ics"), "utf8");
assert.match(sample, /^(?:[^\r\n]+\r\n)+$/, "The downloadable timetable must use CRLF, including its final line");
sample.split("\r\n").forEach((line,i) =>
    assert(Buffer.byteLength(line,"utf8") <= 75, "Timetable line over 75 octets at " + (i+1)));
const timetable = read(sample, new Date(2027,0,1), new Date(2028,0,1));
const rows = timetable.map(e => [
    e.allDay ? "date" : "utc", e.title, e.location, stamp(e.start,!e.allDay), stamp(e.end,!e.allDay)
].join("\t"));
const wanted = fs.readFileSync(path.join(__dirname,"spring-timetable.tsv"), "utf8").trim().split(/\r?\n/).slice(1);
assert.deepEqual(rows.sort(), wanted.sort(), "Downloadable spring timetable");

const march = read(fixture, new Date("2026-03-02T00:00Z"), new Date("2026-03-30T00:00Z"));
const actual = march.map(e => {
    const type = e.allDay ? "date" : e.title === "Floating midnight" ? "local" : "utc";
    return [type,e.title,stamp(e.start,type==="utc"),stamp(e.end,type==="utc")].join("\t");
});
assert.deepEqual(actual.sort(), expected.sort());
assert.equal(march.find(e => e.title === "Signals, part II").description, "First\nSecond");
assert.equal(march.find(e => e.title === "Signals, part II").location, "Lab;3");
assert(read(fixture,new Date(2026,2,13),new Date(2026,2,14)).some(e=>e.allDay));
assert(!read(fixture,new Date(2026,2,14),new Date(2026,2,15)).some(e=>e.allDay));
const fall = read(fixture,new Date(2026,9,30),new Date(2026,10,3));
assert.equal(fall.find(e=>e.title==="Fall fold").start.toISOString(),"2026-11-01T05:30:00.000Z");
const event = lines => ["BEGIN:VCALENDAR","VERSION:2.0","BEGIN:VEVENT","UID:edge",...lines,"END:VEVENT","END:VCALENDAR"].join("\r\n");
for (const lines of [
    ["DTSTART:20260231T090000"],
    ["DTSTART;TZID=No/Such_Zone:20260301T090000"],
    ["DTSTART:20260301T090000","RRULE:FREQ=SECONDLY"],
    ["DTSTART:20260301T090000","RRULE:FREQ=YEARLY;BYYEARDAY=1"],
    ["DTSTART:20260301T090000","DURATION:P999999999D"]
]) assert.throws(()=>validate(event(lines)));
assert.throws(()=>validate(fixture.slice(0,fixture.lastIndexOf("END:VCALENDAR"))));
assert.throws(()=>validate("<html></html>"));
validate("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nEND:VCALENDAR\r\n");
const old = event(["DTSTART:18000106T100000Z","RRULE:FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE;UNTIL=99991231T235959Z"]);
assert.equal(read(old,new Date(2026,2,2),new Date(2026,2,30)).length,4);
const birthday = event(["DTSTART;VALUE=DATE:20260303","RDATE:20260304Z"]);
assert.equal(read(birthday,new Date(2026,2,3),new Date(2026,2,5)).filter(e=>e.allDay).length,2);
const workshops=event(["DTSTART;VALUE=DATE:20260302","RRULE:FREQ=MONTHLY;BYDAY=1MO,-1FR,WE,1MO;COUNT=6"]);
assert.deepEqual(read(workshops,new Date(2026,2,1),new Date(2026,3,1)).map(e=>e.start.getDate()),[2,4,11,18,25,27]);
const prefix="FREQ=WEEKLY;COUNT=", atLimit=prefix+"1".padStart(16384-prefix.length,"0");
validate(event(["DTSTART:20260302T090000","RRULE:"+atLimit]));
assert.throws(()=>validate(event(["DTSTART:20260302T090000","RRULE:"+atLimit+"0"])),/16,384/);
const endOfCalendar = event(["DTSTART:99991220T090000","RRULE:FREQ=DAILY;UNTIL=99991231T235959Z"]);
assert.equal(read(endOfCalendar,new Date(9999,11,24),new Date(9999,11,31)).length,7);
const impossible = event(["DTSTART:19900101T080000Z","RRULE:FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=30;COUNT=5000"]);
assert.equal(read(impossible,new Date(2026,2,2),new Date(2026,2,30)).length,0);
assert.throws(()=>validate(event(["DTSTART:20260301T090000Z","RDATE;VALUE=PERIOD:20260303T080000Z/PT2H"])));
const separate = fs.readFileSync(path.join(__dirname,"separate-calendars.ics"),"utf8").replace(/\r?\n/g,"\r");
const imported = read(separate,new Date(2027,1,7),new Date(2027,1,17));
assert.deepEqual(imported.map(e=>stamp(e.start,true)).sort(),["2027-02-08 01:00","2027-02-08 12:30","2027-02-15 01:00"]);
assert.throws(()=>validate(separate+"\rBEGIN:VCALENDAR"));
assert.throws(()=>validate(separate+"\r"+event(["DTSTART;TZID=示例时区:20270208T090000"])));
assert.throws(()=>validate(separate.replace("BEGIN:STANDARD","BEGIN:DAYLIGHT").replace("END:STANDARD","END:DAYLIGHT")));
console.log("iCalendar JS passed: downloadable timetable ("+timetable.length+" occurrences), DST, civil duration, exceptions, bounds, malformed inputs.");
