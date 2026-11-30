using System.Text;

namespace ContactDav.Server.VCards;

/// <summary>
/// RFC 6350/RFC 5545 line folding: physical lines of at most 75 UTF-8 octets,
/// continuation lines prefixed with a single space. Cutting between a backslash
/// and the character it escapes is avoided.
/// </summary>
public static class LineFolding
{
    public static void Append(StringBuilder sb, string line)
    {
        var start = 0;
        var octets = 0;
        var first = true;
        for (var i = 0; i < line.Length;)
        {
            var width = i + 1 < line.Length && char.IsSurrogatePair(line[i], line[i + 1]) ? 2 : 1;
            var cost = Encoding.UTF8.GetByteCount(line.AsSpan(i, width));
            if (octets + cost > (first ? 75 : 74))
            {
                var cut = IsEscapedAt(line, i) ? i - 1 : i;
                AppendSegment(sb, line, start, cut, first);
                first = false;
                start = i = cut;
                octets = 0;
                continue;
            }
            octets += cost;
            i += width;
        }
        AppendSegment(sb, line, start, line.Length, first);
    }

    static void AppendSegment(StringBuilder sb, string line, int start, int end, bool first)
    {
        if (!first)
            sb.Append(' ');
        sb.Append(line.AsSpan(start, end - start)).Append("\r\n");
    }

    static bool IsEscapedAt(string line, int pos)
    {
        var backslashes = 0;
        for (var j = pos - 1; j >= 0 && line[j] == '\\'; j--)
            backslashes++;
        return backslashes % 2 == 1;
    }
}
