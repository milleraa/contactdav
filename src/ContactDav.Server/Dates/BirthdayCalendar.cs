using System.Text;
using ContactDav.Server.Localization;
using ContactDav.Server.VCards;

namespace ContactDav.Server.Dates;

public sealed record CalendarEvent(
    string Uid,
    string FileName,
    ContactDateKind Kind,
    string? Label,
    DateValue Date,
    string Summary);

/// <summary>
/// Read-only calendar derived from contact dates: one all-day VEVENT with a
/// YEARLY recurrence per date. Event UIDs are stable (derived from the vCard UID),
/// so renaming a contact or moving a date updates the same event on clients.
/// </summary>
public static class BirthdayCalendar
{
    public static IReadOnlyList<CalendarEvent> EventsFor(
        string contactId, string contactUid, string displayName, IReadOnlyList<ContactDate> dates)
    {
        var events = new List<CalendarEvent>();
        var customIndex = 0;
        foreach (var d in dates)
        {
            string prefix;
            string? label = null;
            string summary;
            switch (d.Kind)
            {
                case ContactDateKind.Birthday:
                    prefix = "bday";
                    summary = AppStrings.BirthdaySummary(displayName);
                    break;
                case ContactDateKind.Anniversary:
                    prefix = "anniv";
                    summary = AppStrings.AnniversarySummary(displayName);
                    break;
                default:
                    label = d.Label;
                    // stable per-date identity: event UID survives reordering/deleting siblings
                    prefix = d.EventKey is { } key ? $"custom-{key}" : $"custom{++customIndex}";
                    summary = $"{d.Label}: {displayName}";
                    break;
            }
            events.Add(new CalendarEvent(
                $"{prefix}-{contactUid}@contactdav",
                $"{prefix}-{contactId}.ics",
                d.Kind,
                label,
                d.Date,
                summary));
        }
        return events;
    }

    public static string ComposeIcs(CalendarEvent e, DateTimeOffset dtstamp)
    {
        var sb = new StringBuilder();
        sb.Append("BEGIN:VCALENDAR\r\nVERSION:2.0\r\n");
        sb.Append("PRODID:-//ContactDav//Contact dates//RU\r\nCALSCALE:GREGORIAN\r\n");
        sb.Append("BEGIN:VEVENT\r\n");
        LineFolding.Append(sb, $"UID:{e.Uid}");
        LineFolding.Append(sb, $"DTSTAMP:{dtstamp.UtcDateTime:yyyyMMdd'T'HHmmss'Z'}");
        LineFolding.Append(sb, $"DTSTART;VALUE=DATE:{StartDate(e.Date):00000000}");
        sb.Append("RRULE:FREQ=YEARLY\r\n");
        LineFolding.Append(sb, $"SUMMARY:{VCardText.Escape(e.Summary)}");
        sb.Append("TRANSP:TRANSPARENT\r\n");
        sb.Append("END:VEVENT\r\nEND:VCALENDAR\r\n");
        return sb.ToString();
    }

    static int StartDate(DateValue date) =>
        (date.Year ?? DateValue.ReferenceYear) * 10000 + date.Month * 100 + date.Day;

    /// <summary>
    /// Yearly recurrence expansion over the query window. Feb 29 events occur
    /// only in leap years; occurrences before the event's first year are ignored.
    /// </summary>
    public static bool OccursInRange(CalendarEvent e, DateOnly from, DateOnly to) =>
        OccurrencesInRange(e, from, to).Any();

    public static IEnumerable<DateOnly> OccurrencesInRange(CalendarEvent e, DateOnly from, DateOnly to)
    {
        var firstYear = e.Date.Year ?? DateValue.ReferenceYear;
        var (month, day) = (e.Date.Month, e.Date.Day);
        // A leap year contains every valid month/day pair.
        if (from > to || month is < 1 or > 12 || day < 1 || day > DateTime.DaysInMonth(2000, month))
            yield break;

        var leapDay = month == 2 && day == 29;
        for (var year = Math.Max(from.Year, firstYear); year <= to.Year; year++)
        {
            if (leapDay && !DateTime.IsLeapYear(year))
                continue;
            var occurrence = new DateOnly(year, month, day);
            if (occurrence >= from && occurrence <= to)
                yield return occurrence;
        }
    }
}
