using System.Text;

namespace ContactDav.Server.VCards;

/// <summary>
/// One vCard property line (after unfolding). <see cref="RawValue"/> is kept exactly
/// as it appears in the source text (no unescaping), so that untouched properties
/// round-trip byte-faithfully. Text properties escape/unescape via <see cref="VCardProperty.TextValue"/>
/// and <see cref="VCard.Set"/>.
/// </summary>
public sealed class VCardProperty(string? group, string name, string rawValue, params (string Name, string Value)[] parameters)
{
    public string? Group { get; } = group;
    public string Name { get; } = name;
    public string RawValue { get; } = rawValue;
    public IReadOnlyList<(string Name, string Value)> Params { get; } = parameters;

    public string? GetParam(string name)
    {
        foreach (var (n, v) in Params)
            if (n.Equals(name, StringComparison.OrdinalIgnoreCase))
                return v;
        return null;
    }

    public string TextValue => VCardText.Unescape(RawValue);

    internal string SerializeLine()
    {
        var sb = new StringBuilder();
        if (Group is not null)
            sb.Append(Group).Append('.');
        sb.Append(Name);
        foreach (var (n, v) in Params)
        {
            sb.Append(';').Append(n).Append('=');
            if (v.Contains(';') || v.Contains(',') || v.Contains(':'))
                sb.Append('"').Append(v).Append('"');
            else
                sb.Append(v);
        }
        sb.Append(':').Append(RawValue);
        return sb.ToString();
    }
}

public static class VCardText
{
    /// <summary>Names whose values are plain text and therefore escaped on write.</summary>
    public static bool IsTextValue(string name)
    {
        var n = name.ToUpperInvariant();
        if (n == "X-ABDATE") return false;
        if (n.StartsWith("X-")) return true;
        return n is "FN" or "NICKNAME" or "NOTE" or "TITLE" or "ROLE" or "LABEL" or "CATEGORIES";
    }

    public static string Escape(string value)
    {
        var sb = new StringBuilder(value.Length + 8);
        foreach (var c in value)
        {
            switch (c)
            {
                case '\\': sb.Append("\\\\"); break;
                case '\n': sb.Append("\\n"); break;
                case '\r': break; // CR is folded away
                case ',': sb.Append("\\,"); break;
                case ';': sb.Append("\\;"); break;
                default: sb.Append(c); break;
            }
        }
        return sb.ToString();
    }

    public static string Unescape(string value)
    {
        if (!value.Contains('\\'))
            return value;
        var sb = new StringBuilder(value.Length);
        for (var i = 0; i < value.Length; i++)
        {
            if (value[i] != '\\' || i == value.Length - 1)
            {
                sb.Append(value[i]);
                continue;
            }
            var next = value[++i];
            sb.Append(next switch
            {
                'n' or 'N' => '\n',
                _ => next,
            });
        }
        return sb.ToString();
    }
}

public sealed class VCard
{
    readonly List<VCardProperty> properties = [];

    public IReadOnlyList<VCardProperty> Properties => properties;

    public IEnumerable<VCardProperty> Get(string name) =>
        properties.Where(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    public VCardProperty? GetFirst(string name) => Get(name).FirstOrDefault();

    public string? TextOf(string name) => GetFirst(name)?.TextValue;

    /// <summary>Removes all properties with this name (grouped or not) and adds one non-grouped property.</summary>
    public void Set(string name, string value, params (string Name, string Value)[] parameters)
    {
        Remove(name);
        AddText(name, null, value, parameters);
    }

    /// <summary>Adds a property, escaping the value first when the property is text-valued.</summary>
    public void AddText(string name, string? group, string value, params (string Name, string Value)[] parameters)
    {
        var raw = VCardText.IsTextValue(name) ? VCardText.Escape(value) : value;
        Add(new VCardProperty(group, name, raw, parameters));
    }

    public void Add(VCardProperty property) => properties.Add(property);

    public void Remove(string name) =>
        properties.RemoveAll(p => p.Name.Equals(name, StringComparison.OrdinalIgnoreCase));

    /// <summary>Removes properties matching the predicate (e.g. a specific group).</summary>
    public void RemoveAll(Predicate<VCardProperty> match) =>
        properties.RemoveAll(match);

    public static VCard Parse(string text)
    {
        var vcard = new VCard();
        foreach (var logical in Unfold(text))
        {
            var prop = ParseLogicalLine(logical);
            if (prop is null || prop.Name.Equals("BEGIN", StringComparison.OrdinalIgnoreCase)
                               || prop.Name.Equals("END", StringComparison.OrdinalIgnoreCase))
                continue;
            vcard.properties.Add(prop);
        }
        return vcard;
    }

    static IEnumerable<string> Unfold(string text)
    {
        string? current = null;
        foreach (var line in text.Split(["\r\n", "\n"], StringSplitOptions.RemoveEmptyEntries))
        {
            if (line.Length == 0)
                continue;
            if (line[0] is ' ' or '\t')
            {
                if (current is not null)
                    current += line[1..]; // strip exactly one leading whitespace char
                continue;
            }
            if (current is not null)
                yield return current;
            current = line;
        }
        if (current is not null)
            yield return current;
    }

    static VCardProperty? ParseLogicalLine(string line)
    {
        var colon = FindUnquoted(line, ':');
        if (colon < 0)
            return null;
        var head = line[..colon];
        var value = line[(colon + 1)..];

        // group prefix: a dot before any ';'/'=' belongs to the group, not to a parameter
        string? group = null;
        var dot = head.IndexOf('.');
        var semicolon = head.IndexOf(';');
        var equals = head.IndexOf('=');
        var groupEnd = new[] { semicolon, equals, head.Length }.Where(i => i >= 0).Min();
        if (dot > 0 && dot < groupEnd)
        {
            group = head[..dot];
            head = head[(dot + 1)..];
        }

        var segments = SplitRespectingQuotes(head, ';');
        var name = segments[0];
        var parameters = new List<(string Name, string Value)>();
        for (var s = 1; s < segments.Count; s++)
        {
            var seg = segments[s];
            var eq = seg.IndexOf('=');
            if (eq < 0)
            {
                parameters.Add((seg, seg)); // vCard 2.1 bare parameter
                continue;
            }
            var pvalue = seg[(eq + 1)..];
            if (pvalue.Length >= 2 && pvalue[0] == '"' && pvalue[^1] == '"')
                pvalue = pvalue[1..^1];
            parameters.Add((seg[..eq], pvalue));
        }

        return new VCardProperty(group, name, value, [.. parameters]);
    }

    static int FindUnquoted(string line, char c)
    {
        var inQuotes = false;
        for (var i = 0; i < line.Length; i++)
        {
            if (line[i] == '"')
                inQuotes = !inQuotes;
            else if (line[i] == c && !inQuotes)
                return i;
        }
        return -1;
    }

    static List<string> SplitRespectingQuotes(string s, char sep)
    {
        var result = new List<string>();
        var inQuotes = false;
        var start = 0;
        for (var i = 0; i < s.Length; i++)
        {
            if (s[i] == '"')
                inQuotes = !inQuotes;
            else if (s[i] == sep && !inQuotes)
            {
                result.Add(s[start..i]);
                start = i + 1;
            }
        }
        result.Add(s[start..]);
        return result;
    }

    public string Serialize()
    {
        var sb = new StringBuilder();
        sb.Append("BEGIN:VCARD\r\n");
        foreach (var p in properties)
            LineFolding.Append(sb, p.SerializeLine());
        sb.Append("END:VCARD\r\n");
        return sb.ToString();
    }
}
