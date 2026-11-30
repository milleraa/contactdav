using ContactDav.Server.VCards;

namespace ContactDav.Server.Dates;

public enum ContactDateKind { Birthday, Anniversary, Custom }

public sealed record DateValue(int? Year, int Month, int Day)
{
    /// <summary>Reference year for dates without a known year; 1904 is leap, so Feb 29 works.</summary>
    public const int ReferenceYear = 1904;

    /// <summary>
    /// Parses vCard date forms: YYYY-MM-DD, YYYYMMDD, --MMDD, MMDD,
    /// and date-time values (truncated at 'T').
    /// </summary>
    public static DateValue? Parse(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
            return null;
        var v = raw.Trim();
        var t = v.IndexOf('T');
        if (t > 0)
            v = v[..t];

        if (v.StartsWith("--"))
        {
            var md = v[2..].Replace("-", "");
            if (md.Length == 4 && int.TryParse(md[..2], out var m) && int.TryParse(md[2..], out var d))
                return new DateValue(null, m, d);
            return null;
        }

        v = v.Replace("-", "");
        if (v.Length == 8 && int.TryParse(v[..4], out var y) && int.TryParse(v[4..6], out var m2) && int.TryParse(v[6..], out var d2))
            return new DateValue(y, m2, d2);
        if (v.Length == 4 && int.TryParse(v[..2], out var m3) && int.TryParse(v[2..], out var d3))
            return new DateValue(null, m3, d3);
        return null;
    }

    public string ToVCardValue() =>
        Year is int y ? $"{y:0000}-{Month:00}-{Day:00}" : $"--{Month:00}{Day:00}";
}

public sealed record ContactDate(ContactDateKind Kind, string? Label, DateValue Date);

public static class ContactDates
{
    const string AppleAnniversaryLabel = "_$!<Anniversary>!$_";

    public static IReadOnlyList<ContactDate> Extract(VCard card)
    {
        var labels = card.Get("X-ABLABEL")
            .Where(p => p.Group is not null)
            .GroupBy(p => p.Group!, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(g => g.Key, g => g.First().TextValue, StringComparer.OrdinalIgnoreCase);

        var result = new List<ContactDate>();
        foreach (var p in card.Properties)
        {
            if (p.Name.Equals("BDAY", StringComparison.OrdinalIgnoreCase) ||
                p.Name.Equals("ANNIVERSARY", StringComparison.OrdinalIgnoreCase))
            {
                var date = DateValue.Parse(p.RawValue);
                if (date is null) continue;
                var kind = p.Name.Equals("BDAY", StringComparison.OrdinalIgnoreCase)
                    ? ContactDateKind.Birthday
                    : ContactDateKind.Anniversary;
                result.Add(new ContactDate(kind, null, date));
            }
            else if (p.Name.Equals("X-ABDATE", StringComparison.OrdinalIgnoreCase))
            {
                var date = DateValue.Parse(p.RawValue);
                if (date is null) continue;
                if (p.Group is not null && labels.TryGetValue(p.Group, out var label) &&
                    label == AppleAnniversaryLabel)
                {
                    result.Add(new ContactDate(ContactDateKind.Anniversary, null, date));
                }
                else if (p.Group is not null && labels.TryGetValue(p.Group, out var customLabel))
                {
                    result.Add(new ContactDate(ContactDateKind.Custom, customLabel, date));
                }
                else
                {
                    result.Add(new ContactDate(ContactDateKind.Custom, null, date));
                }
            }
        }
        return result;
    }

    public static void Write(VCard card, IReadOnlyList<ContactDate> dates)
    {
        card.Remove("BDAY");
        card.Remove("ANNIVERSARY");
        card.Remove("X-ABDATE");
        card.Remove("X-ABLABEL");

        var isV4 = card.TextOf("VERSION")?.StartsWith('4') == true;

        foreach (var d in dates)
        {
            switch (d.Kind)
            {
                case ContactDateKind.Birthday:
                    card.Set("BDAY", d.Date.ToVCardValue());
                    break;

                case ContactDateKind.Anniversary when isV4 && d.Date.Year is not null:
                    card.Set("ANNIVERSARY", d.Date.ToVCardValue());
                    break;

                case ContactDateKind.Anniversary:
                    WriteDateLabelPair(card, d.Date, AppleAnniversaryLabel);
                    break;

                default:
                    WriteDateLabelPair(card, d.Date, d.Label);
                    break;
            }
        }
    }

    static void WriteDateLabelPair(VCard card, DateValue date, string? label)
    {
        var group = NewGroupName(card);
        card.AddText("X-ABDATE", group, date.ToVCardValue());
        if (label is not null)
            card.AddText("X-ABLABEL", group, label);
    }

    static string NewGroupName(VCard card)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in card.Properties.Where(p => p.Group is not null))
            used.Add(p.Group!);
        for (var n = 1; ; n++)
        {
            var candidate = $"item{n}";
            if (!used.Contains(candidate))
                return candidate;
        }
    }
}
