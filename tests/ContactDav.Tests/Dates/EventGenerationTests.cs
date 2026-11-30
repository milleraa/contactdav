using System.Text;
using ContactDav.Server.Dates;
using ContactDav.Server.VCards;
using Xunit;

namespace ContactDav.Tests.Dates;

public class EventGenerationTests
{
    [Fact]
    public void Events_FromContactDates()
    {
        var events = BirthdayCalendar.EventsFor(
            contactId: "abc.vcf",
            contactUid: "uid-77",
            displayName: "Иван Петров",
        [
            new ContactDate(ContactDateKind.Birthday, null, new(1990, 5, 20)),
            new ContactDate(ContactDateKind.Custom, "Свадьба", new(2014, 6, 1)),
        ]);

        Assert.Equal(2, events.Count);
        var bday = events[0];
        Assert.Equal("bday-uid-77@contactdav", bday.Uid);
        Assert.Equal("bday-abc.vcf.ics", bday.FileName);
        Assert.Equal(ContactDateKind.Birthday, bday.Kind);
        Assert.Equal("День рождения: Иван Петров", bday.Summary);
        Assert.Equal(new DateValue(1990, 5, 20), bday.Date);

        var custom = events[1];
        Assert.Equal("custom1-uid-77@contactdav", custom.Uid);
        Assert.Equal("custom1-abc.vcf.ics", custom.FileName);
        Assert.Equal("Свадьба: Иван Петров", custom.Summary);
    }

    [Fact]
    public void Events_MultipleCustomDates_GetSequentialIndex()
    {
        var events = BirthdayCalendar.EventsFor("x.vcf", "uid-1", "Имя",
        [
            new ContactDate(ContactDateKind.Custom, "А", new(2020, 1, 1)),
            new ContactDate(ContactDateKind.Custom, "Б", new(2020, 2, 2)),
        ]);
        Assert.Equal(["custom1-uid-1@contactdav", "custom2-uid-1@contactdav"], events.Select(e => e.Uid));
    }

    [Fact]
    public void Ics_ContainsYearlyRruleAndEscapesSummary()
    {
        var e = BirthdayCalendar.EventsFor("a.vcf", "uid-9", "Иванов;Иван", [new(ContactDateKind.Birthday, null, new(1990, 5, 20))])[0];
        var ics = BirthdayCalendar.ComposeIcs(e, dtstamp: new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));

        Assert.Contains("BEGIN:VCALENDAR\r\nVERSION:2.0\r\n", ics);
        Assert.Contains("BEGIN:VEVENT\r\n", ics);
        Assert.Contains("UID:bday-uid-9@contactdav\r\n", ics);
        Assert.Contains("DTSTAMP:20261130T120000Z\r\n", ics);
        Assert.Contains("DTSTART;VALUE=DATE:19900520\r\n", ics);
        Assert.Contains("RRULE:FREQ=YEARLY\r\n", ics);
        Assert.Contains("SUMMARY:День рождения: Иванов\\;Иван\r\n", ics);
        Assert.Contains("TRANSP:TRANSPARENT\r\n", ics);
        Assert.EndsWith("END:VEVENT\r\nEND:VCALENDAR\r\n", ics);
    }

    [Fact]
    public void Ics_FoldsLongCyrillicLinesTo75Octets()
    {
        var longName = "Иван" + new string('в', 100);
        var e = BirthdayCalendar.EventsFor("a.vcf", "uid-10", longName, [new(ContactDateKind.Birthday, null, new(1990, 5, 20))])[0];
        var ics = BirthdayCalendar.ComposeIcs(e, new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));

        foreach (var line in ics.Split("\r\n"))
            Assert.True(Encoding.UTF8.GetByteCount(line) <= 75, $"line exceeds 75 octets: {line[..Math.Min(40, line.Length)]}…");

        // Unfolding restores the original summary
        var lines = ics.Split("\r\n");
        var summaryIdx = Array.FindIndex(lines, l => l.StartsWith("SUMMARY"));
        Assert.True(summaryIdx >= 0);
        var summary = lines[summaryIdx]["SUMMARY:".Length..];
        for (var i = summaryIdx + 1; i < lines.Length && lines[i].StartsWith(' '); i++)
            summary += lines[i][1..];
        Assert.Contains(longName, VCardText.Unescape(summary));
    }

    [Fact]
    public void Ics_DateWithoutYear_UsesReferenceYear1904()
    {
        var e = BirthdayCalendar.EventsFor("a.vcf", "uid-11", "Имя", [new(ContactDateKind.Birthday, null, new(null, 5, 2))])[0];
        var ics = BirthdayCalendar.ComposeIcs(e, new DateTimeOffset(2026, 11, 30, 12, 0, 0, TimeSpan.Zero));
        Assert.Contains("DTSTART;VALUE=DATE:19040502\r\n", ics);
    }

    [Fact]
    public void OccursInRange_MatchesSameYear()
    {
        var e = BirthdayCalendar.EventsFor("a.vcf", "u", "Имя", [new(ContactDateKind.Birthday, null, new(1990, 5, 20))])[0];
        Assert.True(BirthdayCalendar.OccursInRange(e, new DateOnly(2026, 5, 1), new DateOnly(2026, 6, 30)));
        Assert.False(BirthdayCalendar.OccursInRange(e, new DateOnly(2026, 6, 1), new DateOnly(2026, 6, 30)));
        Assert.False(BirthdayCalendar.OccursInRange(e, new DateOnly(2026, 5, 21), new DateOnly(2026, 6, 20)));
    }

    [Fact]
    public void OccursInRange_Feb29OnlyInLeapYears()
    {
        var e = BirthdayCalendar.EventsFor("a.vcf", "u", "Имя", [new(ContactDateKind.Birthday, null, new(2000, 2, 29))])[0];
        Assert.False(BirthdayCalendar.OccursInRange(e, new DateOnly(2027, 2, 1), new DateOnly(2027, 3, 31)));
        Assert.True(BirthdayCalendar.OccursInRange(e, new DateOnly(2028, 2, 1), new DateOnly(2028, 3, 31)));
    }

    [Fact]
    public void OccursInRange_OpenEndedWindowSkipsNonLeapCentury()
    {
        var e = BirthdayCalendar.EventsFor("a.vcf", "u", "Name", [new(ContactDateKind.Birthday, null, new(2096, 2, 29))])[0];
        var from = new DateOnly(2096, 3, 1);
        Assert.False(BirthdayCalendar.OccursInRange(e, from, new DateOnly(2104, 2, 28)));
        Assert.True(BirthdayCalendar.OccursInRange(e, from, DateOnly.MaxValue));
    }

    [Fact]
    public void OccursInRange_WindowSpanningNewYear()
    {
        var e = BirthdayCalendar.EventsFor("a.vcf", "u", "Имя", [new(ContactDateKind.Birthday, null, new(1990, 1, 15))])[0];
        Assert.True(BirthdayCalendar.OccursInRange(e, new DateOnly(2026, 12, 1), new DateOnly(2027, 1, 31)));
    }

    [Fact]
    public void OccursInRange_RespectsDtStartYear()
    {
        var e = BirthdayCalendar.EventsFor("a.vcf", "u", "Имя", [new(ContactDateKind.Custom, "Работа", new(2030, 5, 20))])[0];
        Assert.False(BirthdayCalendar.OccursInRange(e, new DateOnly(2026, 5, 1), new DateOnly(2026, 6, 30)));
    }
}
