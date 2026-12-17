using System;
using System.IO;
using System.Linq;
using System.Globalization;
using Dayfold;

static class CalendarChecks
{
    static void Check(bool ok, string message)
    {
        if (!ok) throw new InvalidOperationException(message);
    }
    static string Stamp(DateTime d, bool utc)
    {
        return (utc ? d.ToUniversalTime() : d).ToString("yyyy-MM-dd HH:mm", CultureInfo.InvariantCulture);
    }
    static string Event(params string[] lines)
    {
        return "BEGIN:VCALENDAR\r\nVERSION:2.0\r\nBEGIN:VEVENT\r\nUID:edge\r\n" +
            string.Join("\r\n", lines) + "\r\nEND:VEVENT\r\nEND:VCALENDAR\r\n";
    }
    static void Invalid(string text)
    {
        try { CalendarEngine.Validate(text); }
        catch (FormatException) { return; }
        throw new InvalidOperationException("Expected invalid input to fail.");
    }
    static void Main(string[] args)
    {
        var timetable = CalendarEngine.Read(File.ReadAllText(args[1]),new DateTime(2027,1,1),new DateTime(2028,1,1));
        var rows = timetable.Select(e => string.Join("\t",e.AllDay ? "date" : "utc",e.Title,e.Location,
            Stamp(e.Start,!e.AllDay),Stamp(e.End,!e.AllDay))).OrderBy(x=>x,StringComparer.Ordinal);
        var wanted = File.ReadAllLines(Path.Combine(args[0],"spring-timetable.tsv")).Skip(1).OrderBy(x=>x,StringComparer.Ordinal);
        Check(wanted.SequenceEqual(rows),"Downloadable spring timetable mismatch. Actual:\n"+string.Join("\n",rows));

        string fixture = File.ReadAllText(Path.Combine(args[0],"course.ics"));
        var expected = File.ReadAllLines(Path.Combine(args[0],"expected.tsv")).Skip(1).OrderBy(x=>x,StringComparer.Ordinal);
        var march = CalendarEngine.Read(fixture,new DateTime(2026,3,2,0,0,0,DateTimeKind.Utc).ToLocalTime(),
            new DateTime(2026,3,30,0,0,0,DateTimeKind.Utc).ToLocalTime());
        var actual = march.Select(e => {
            string type = e.AllDay ? "date" : e.Title == "Floating midnight" ? "local" : "utc";
            return string.Join("\t",type,e.Title,Stamp(e.Start,type=="utc"),Stamp(e.End,type=="utc"));
        }).OrderBy(x=>x,StringComparer.Ordinal);
        Check(expected.SequenceEqual(actual),"Fixture mismatch. Actual:\n"+string.Join("\n",actual));
        var lecture = march.First(e=>e.Title=="Signals, part II");
        Check(lecture.Description=="First\nSecond" && lecture.Location=="Lab;3","Folded lines / escaped text.");
        Check(CalendarEngine.Read(fixture,new DateTime(2026,3,13),new DateTime(2026,3,14)).Any(e=>e.AllDay),"Middle of all-day span.");
        Check(!CalendarEngine.Read(fixture,new DateTime(2026,3,14),new DateTime(2026,3,15)).Any(e=>e.AllDay),"Exclusive end.");
        var fall = CalendarEngine.Read(fixture,new DateTime(2026,10,30),new DateTime(2026,11,3));
        Check(Stamp(fall.Single(e=>e.Title=="Fall fold").Start,true)=="2026-11-01 05:30","Ambiguous time must use the first occurrence.");
        Invalid(Event("DTSTART:20260231T090000"));
        Invalid(Event("DTSTART;TZID=No/Such_Zone:20260301T090000"));
        Invalid(Event("DTSTART:20260301T090000","RRULE:FREQ=SECONDLY"));
        Invalid(Event("DTSTART:20260301T090000","RRULE:FREQ=YEARLY;BYYEARDAY=1"));
        Invalid(Event("DTSTART:20260301T090000","DURATION:P999999999D"));
        Invalid(fixture.Substring(0,fixture.LastIndexOf("END:VCALENDAR",StringComparison.Ordinal)));
        Invalid("<html></html>");
        CalendarEngine.Validate("BEGIN:VCALENDAR\r\nVERSION:2.0\r\nEND:VCALENDAR\r\n");
        string old = Event("DTSTART:18000106T100000Z","RRULE:FREQ=WEEKLY;INTERVAL=2;BYDAY=MO,WE;UNTIL=99991231T235959Z");
        Check(CalendarEngine.Read(old,new DateTime(2026,3,2),new DateTime(2026,3,30)).Count==4,"Fast-forward old recurring events.");
        string birthday = Event("DTSTART;VALUE=DATE:20260303","RDATE:20260304Z");
        Check(CalendarEngine.Read(birthday,new DateTime(2026,3,3),new DateTime(2026,3,5)).Count(e=>e.AllDay)==2,"Legacy Google birthday dates.");
        string workshops = Event("DTSTART;VALUE=DATE:20260302","RRULE:FREQ=MONTHLY;BYDAY=1MO,-1FR,WE,1MO;COUNT=6");
        var dates = CalendarEngine.Read(workshops,new DateTime(2026,3,1),new DateTime(2026,4,1)).Select(e=>e.Start.Day);
        Check(dates.SequenceEqual(new[]{2,4,11,18,25,27}),"First Monday, last Friday and every Wednesday, with a duplicated selector.");
        const string prefix = "FREQ=WEEKLY;COUNT=";
        string atLimit = prefix + "1".PadLeft(16384-prefix.Length,'0');
        CalendarEngine.Validate(Event("DTSTART:20260302T090000","RRULE:"+atLimit));
        Invalid(Event("DTSTART:20260302T090000","RRULE:"+atLimit+"0"));
        string endOfCalendar = Event("DTSTART:99991220T090000","RRULE:FREQ=DAILY;UNTIL=99991231T235959Z");
        Check(CalendarEngine.Read(endOfCalendar,new DateTime(9999,12,24),new DateTime(9999,12,31)).Count==7,"Year 9999 date bound.");
        string impossible = Event("DTSTART:19900101T080000Z","RRULE:FREQ=YEARLY;BYMONTH=2;BYMONTHDAY=30;COUNT=5000");
        Check(CalendarEngine.Read(impossible,new DateTime(2026,3,2),new DateTime(2026,3,30)).Count==0,"Impossible filter returned an occurrence.");
        Invalid(Event("DTSTART:20260301T090000Z","RDATE;VALUE=PERIOD:20260303T080000Z/PT2H"));
        string separate = File.ReadAllText(Path.Combine(args[0],"separate-calendars.ics")).Replace("\r\n","\n").Replace('\n','\r');
        var imported = CalendarEngine.Read(separate,new DateTime(2027,2,7),new DateTime(2027,2,17));
        Check(imported.Select(e=>Stamp(e.Start,true)).OrderBy(x=>x).SequenceEqual(new[]{"2027-02-08 01:00","2027-02-08 12:30","2027-02-15 01:00"}),
            "Independent calendars must preserve their own UID, time zone and cancellation scope.");
        Invalid(separate+"\rBEGIN:VCALENDAR");
        Invalid(separate+"\r"+Event("DTSTART;TZID=示例时区:20270208T090000"));
        Invalid(separate.Replace("BEGIN:STANDARD","BEGIN:DAYLIGHT").Replace("END:STANDARD","END:DAYLIGHT"));
        Console.WriteLine("iCalendar Windows passed: downloadable timetable ("+timetable.Count+" occurrences), DST, civil duration, exceptions, bounds, malformed inputs.");
    }
}
