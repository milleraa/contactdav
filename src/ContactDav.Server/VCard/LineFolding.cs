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
        for (var i = 0; i < line.Length; i++)
        {
            var c = line[i];
            // byte cost: surrogate pairs count once as 4 octets
            var cost = char.IsHighSurrogate(c) ? 4 : Encoding.UTF8.GetByteCount([c]);
            if (octets + cost > 74 || i == line.Length - 1)
            {
                var cutEnd = i == line.Length - 1 ? line.Length : i;
                // never cut between a backslash and the character it escapes
                while (cutEnd > start && IsEscapedAt(line, cutEnd))
                    cutEnd--;
                if (cutEnd == start) cutEnd = Math.Min(start + 1, line.Length);
                if (!first)
                    sb.Append(' ');
                first = false;
                sb.Append(line[start..cutEnd]).Append("\r\n");
                start = cutEnd;
                octets = 0;
                // re-process current char at new segment start
                i = start - 1;
                continue;
            }
            octets += cost;
        }
    }

    static bool IsEscapedAt(string line, int pos)
    {
        var backslashes = 0;
        for (var j = pos - 1; j >= 0 && line[j] == '\\'; j--)
            backslashes++;
        return backslashes % 2 == 1;
    }
}
