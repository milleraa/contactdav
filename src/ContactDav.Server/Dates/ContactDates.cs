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

/// <summary>
/// A contact date. <see cref="EventKey"/> is the stable identity of a custom date
/// (stored in the vCard as a grouped X-CONTACTDAV-EVENTKEY property): event UIDs
/// and hrefs stay stable when dates are reordered or one of several is deleted.
/// </summary>
public sealed record ContactDate(ContactDateKind Kind, string? Label, DateValue Date, string? EventKey = null);

public static class ContactDates
{
    public const string AppleAnniversaryLabel = "_$!<Anniversary>!$_";
    public const string EventKeyProperty = "X-CONTACTDAV-EVENTKEY";

    public static IReadOnlyList<ContactDate> Extract(VCard card)
    {
        var labels = GroupValues(card, "X-ABLABEL");
        var keys = GroupValues(card, EventKeyProperty);
        // Prefer the standard anniversary property over the legacy Apple representation.
        var hasStandardAnniversary = card.Get("ANNIVERSARY").Any(p => DateValue.Parse(p.RawValue) is not null);
        var seen = new HashSet<ContactDateKind>();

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
                if (seen.Add(kind))
                    result.Add(new ContactDate(kind, null, date));
            }
            else if (p.Name.Equals("X-ABDATE", StringComparison.OrdinalIgnoreCase))
            {
                var date = DateValue.Parse(p.RawValue);
                if (date is null) continue;
                if (p.Group is not null && labels.TryGetValue(p.Group, out var label) &&
                    label == AppleAnniversaryLabel)
                {
                    if (!hasStandardAnniversary && seen.Add(ContactDateKind.Anniversary))
                        result.Add(new ContactDate(ContactDateKind.Anniversary, null, date));
                }
                else if (p.Group is not null && labels.TryGetValue(p.Group, out var customLabel))
                {
                    result.Add(new ContactDate(
                        ContactDateKind.Custom, customLabel, date,
                        p.Group is not null && keys.TryGetValue(p.Group, out var key) ? key : null));
                }
                else
                {
                    result.Add(new ContactDate(ContactDateKind.Custom, null, date,
                        p.Group is not null && keys.TryGetValue(p.Group, out var key2) ? key2 : null));
                }
            }
        }
        return result;
    }

    public static void Write(VCard card, IReadOnlyList<ContactDate> dates)
    {
        var oldDateGroups = card.Get("X-ABDATE")
            .Where(p => p.Group is not null)
            .Select(p => p.Group!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        var oldLabels = GroupValues(card, "X-ABLABEL");
        var oldKeys = GroupValues(card, EventKeyProperty);

        // remove only the existing DATE groups; X-ABLABEL groups of phones/addresses stay untouched
        card.RemoveAll(p => p.Name.Equals("X-ABDATE", StringComparison.OrdinalIgnoreCase) ||
            p.Group is not null &&
            oldDateGroups.Contains(p.Group) &&
            (p.Name.Equals("X-ABLABEL", StringComparison.OrdinalIgnoreCase) ||
             p.Name.Equals(EventKeyProperty, StringComparison.OrdinalIgnoreCase)));
        card.Remove("BDAY");
        card.Remove("ANNIVERSARY");

        var isV4 = card.TextOf("VERSION")?.StartsWith('4') == true;
        var freeGroups = new Queue<string>(oldDateGroups);
        var usedKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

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
                    WriteDatePair(card, freeGroups, d.Date, AppleAnniversaryLabel, eventKey: null);
                    break;

                default:
                    // reuse the old key when the label matches (the UI round-trips dates by value)
                    var key = d.EventKey;
                    if (key is null && d.Label is not null)
                    {
                        foreach (var (group, label) in oldLabels)
                        {
                            if (oldDateGroups.Contains(group) &&
                                label == d.Label &&
                                oldKeys.TryGetValue(group, out var candidate) &&
                                !usedKeys.Contains(candidate))
                            {
                                key = candidate;
                                break;
                            }
                        }
                    }
                    key ??= NewEventKey();
                    usedKeys.Add(key);
                    WriteDatePair(card, freeGroups, d.Date, d.Label, key);
                    break;
            }
        }
    }

    /// <summary>
    /// Reuses event keys from a previous card version for incoming custom dates without keys
    /// (matched by label), so that UID stability survives even clients that drop
    /// unknown X- properties. Call before <see cref="AssignMissingEventKeys"/>.
    /// </summary>
    public static void AdoptEventKeys(VCard newCard, VCard oldCard)
    {
        var oldLabels = GroupValues(oldCard, "X-ABLABEL");
        var oldKeys = GroupValues(oldCard, EventKeyProperty);
        var oldDateGroups = oldCard.Get("X-ABDATE")
            .Where(p => p.Group is not null)
            .Select(p => p.Group!)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var usedKeys = new HashSet<string>(
            GroupValues(newCard, EventKeyProperty).Values, StringComparer.OrdinalIgnoreCase);
        var newLabels = GroupValues(newCard, "X-ABLABEL");

        foreach (var dateProp in newCard.Get("X-ABDATE").ToList())
        {
            if (dateProp.Group is not { } group)
                continue;
            if (usedKeys.Count > 0 && oldKeys.TryGetValue(group, out var own) && usedKeys.Contains(own))
                continue; // the incoming card already carries its key
            if (!newLabels.TryGetValue(group, out var label) || label == AppleAnniversaryLabel)
                continue;
            foreach (var (oldGroup, oldLabel) in oldLabels)
            {
                if (!oldDateGroups.Contains(oldGroup) || oldLabel != label)
                    continue;
                if (oldKeys.TryGetValue(oldGroup, out var key) && usedKeys.Add(key))
                {
                    newCard.AddText(EventKeyProperty, group, key);
                    break;
                }
            }
        }
    }

    /// <summary>
    /// Surgical: adds X-CONTACTDAV-EVENTKEY to custom dates (grouped X-ABDATE without an
    /// Apple-anniversary label) that have none. Applied to incoming DAV PUTs so that
    /// event UIDs are stable regardless of which client created the card.
    /// </summary>
    public static void AssignMissingEventKeys(VCard card)
    {
        var labels = GroupValues(card, "X-ABLABEL");
        var keys = GroupValues(card, EventKeyProperty);
        // materialize: card.AddText below mutates the underlying list
        foreach (var dateProp in card.Get("X-ABDATE").ToList())
        {
            if (dateProp.Group is not { } group || keys.ContainsKey(group))
                continue;
            if (labels.TryGetValue(group, out var label) && label == AppleAnniversaryLabel)
                continue; // anniversaries use the fixed annv- prefix
            card.AddText(EventKeyProperty, group, NewEventKey());
            keys[group] = "";
        }
    }

    static void WriteDatePair(VCard card, Queue<string> freeGroups, DateValue date, string? label, string? eventKey)
    {
        var group = freeGroups.Count > 0 ? freeGroups.Dequeue() : NewGroupName(card);
        card.AddText("X-ABDATE", group, date.ToVCardValue());
        if (label is not null)
            card.AddText("X-ABLABEL", group, label);
        if (eventKey is not null)
            card.AddText(EventKeyProperty, group, eventKey);
    }

    static Dictionary<string, string> GroupValues(VCard card, string propertyName)
    {
        var map = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        foreach (var p in card.Get(propertyName).Where(p => p.Group is not null))
            map.TryAdd(p.Group!, p.TextValue);
        return map;
    }

    static string NewEventKey() => $"cd{Guid.NewGuid():N}"[..12];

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
