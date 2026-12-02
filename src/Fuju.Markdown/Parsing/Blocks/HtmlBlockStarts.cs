namespace Fuju.Markdown;

/// <summary>CommonMark's seven kinds of HTML block: how each starts, and how the first five end.</summary>
internal static class HtmlBlockStarts
{
    private static readonly string[] s_rawTextNames = ["pre", "script", "style", "textarea"];

    private static readonly HashSet<string> s_blockNames = new(StringComparer.OrdinalIgnoreCase)
    {
        "address", "article", "aside", "base", "basefont", "blockquote", "body", "caption", "center", "col", "colgroup",
        "dd", "details", "dialog", "dir", "div", "dl", "dt", "fieldset", "figcaption", "figure", "footer", "form",
        "frame", "frameset", "h1", "h2", "h3", "h4", "h5", "h6", "head", "header", "hr", "html", "iframe", "legend",
        "li", "link", "main", "menu", "menuitem", "nav", "noframes", "ol", "optgroup", "option", "p", "param", "search",
        "section", "summary", "table", "tbody", "td", "tfoot", "th", "thead", "title", "tr", "track", "ul",
    };

    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> s_blockNameLookup =
        s_blockNames.GetAlternateLookup<ReadOnlySpan<char>>();

    /// <summary>
    /// The kind (1 to 7) of the HTML block that <paramref name="line"/> (from its first non-space character, a
    /// <c>&lt;</c>) starts, or 0 when it starts none. Kind 7, a lone complete tag, cannot interrupt a paragraph, so it is
    /// only recognised when <paramref name="allowKind7"/>.
    /// </summary>
    public static int Match(ReadOnlySpan<char> line, bool allowKind7)
    {
        if (line.Length < 2 || line[0] != '<')
            return 0;
        ReadOnlySpan<char> rest = line[1..];

        // 1: <pre, <script, <style, <textarea, then whitespace, > or the end of the line.
        foreach (string name in s_rawTextNames)
        {
            if (StartsWithIgnoreCase(rest, name) && (rest.Length == name.Length || rest[name.Length] is '>' || IsWhitespace(rest[name.Length])))
                return 1;
        }

        if (rest.StartsWith("!--"))
            return 2;
        if (rest[0] == '?')
            return 3;
        if (rest[0] == '!' && rest.Length > 1 && char.IsAsciiLetter(rest[1]))
            return 4;
        if (rest.StartsWith("![CDATA["))
            return 5;

        // 6: a block-level tag's name, opening or closing, then whitespace, the end of the line, > or />.
        ReadOnlySpan<char> tag = rest[0] == '/' ? rest[1..] : rest;
        int nameLength = 0;
        while (nameLength < tag.Length && char.IsAsciiLetterOrDigit(tag[nameLength]))
            nameLength++;
        if (nameLength > 0 && s_blockNameLookup.Contains(tag[..nameLength]))
        {
            ReadOnlySpan<char> after = tag[nameLength..];
            if (after.Length == 0 || IsWhitespace(after[0]) || after[0] == '>' || after.StartsWith("/>"))
                return 6;
        }

        // 7: a complete opening or closing tag and nothing else but whitespace.
        if (allowKind7)
        {
            int end = rest[0] == '/' ? ScanClosingTag(line) : ScanOpeningTag(line);
            if (end > 0 && IsAllWhitespace(line[end..]))
                return 7;
        }

        return 0;
    }

    /// <summary>Whether a line of an HTML block of kind 1 to 5 holds the kind's end marker.</summary>
    public static bool IsEnd(int kind, ReadOnlySpan<char> line) => kind switch
    {
        1 => ContainsIgnoreCase(line, "</pre>") || ContainsIgnoreCase(line, "</script>") ||
             ContainsIgnoreCase(line, "</style>") || ContainsIgnoreCase(line, "</textarea>"),
        2 => line.Contains("-->", StringComparison.Ordinal),
        3 => line.Contains("?>", StringComparison.Ordinal),
        4 => line.Contains('>'),
        5 => line.Contains("]]>", StringComparison.Ordinal),
        _ => false,
    };

    /// <summary>The length of the opening tag at the start of <paramref name="s"/>, or 0 when there is none.</summary>
    private static int ScanOpeningTag(ReadOnlySpan<char> s)
    {
        int i = ScanTagName(s, 1);
        if (i < 0)
            return 0;
        while (true)
        {
            // An attribute: whitespace, a name, and an optional value.
            int j = SkipWhitespace(s, i);
            if (j == i || j >= s.Length || !(char.IsAsciiLetter(s[j]) || s[j] is '_' or ':'))
                break;
            j++;
            while (j < s.Length && (char.IsAsciiLetterOrDigit(s[j]) || s[j] is '_' or '.' or ':' or '-'))
                j++;
            i = j;

            int k = SkipWhitespace(s, j);
            if (k < s.Length && s[k] == '=')
            {
                k = SkipWhitespace(s, k + 1);
                int valueEnd = ScanAttributeValue(s, k);
                if (valueEnd < 0)
                    return 0;
                i = valueEnd;
            }
        }

        i = SkipWhitespace(s, i);
        if (i < s.Length && s[i] == '/')
            i++;
        return i < s.Length && s[i] == '>' ? i + 1 : 0;
    }

    /// <summary>The length of the closing tag at the start of <paramref name="s"/>, or 0 when there is none.</summary>
    private static int ScanClosingTag(ReadOnlySpan<char> s)
    {
        int i = ScanTagName(s, 2);
        if (i < 0)
            return 0;
        i = SkipWhitespace(s, i);
        return i < s.Length && s[i] == '>' ? i + 1 : 0;
    }

    /// <summary>The end of a tag name (a letter, then letters, digits and <c>-</c>) at <paramref name="start"/>, or -1.</summary>
    private static int ScanTagName(ReadOnlySpan<char> s, int start)
    {
        if (start >= s.Length || !char.IsAsciiLetter(s[start]))
            return -1;
        int i = start + 1;
        while (i < s.Length && (char.IsAsciiLetterOrDigit(s[i]) || s[i] == '-'))
            i++;
        return i;
    }

    /// <summary>The end of an attribute value (unquoted, or in single or double quotes) at <paramref name="start"/>, or -1.</summary>
    private static int ScanAttributeValue(ReadOnlySpan<char> s, int start)
    {
        if (start >= s.Length)
            return -1;
        char quote = s[start];
        if (quote is '"' or '\'')
        {
            int close = s[(start + 1)..].IndexOf(quote);
            return close < 0 ? -1 : start + 1 + close + 1;
        }

        int i = start;
        while (i < s.Length && !IsWhitespace(s[i]) && s[i] is not ('\0' or '"' or '\'' or '=' or '<' or '>' or '`'))
            i++;
        return i == start ? -1 : i;
    }

    private static int SkipWhitespace(ReadOnlySpan<char> s, int i)
    {
        while (i < s.Length && IsWhitespace(s[i]))
            i++;
        return i;
    }

    private static bool IsWhitespace(char c) => c is ' ' or '\t' or '\n' or '\r' or '\f' or '\v';

    private static bool IsAllWhitespace(ReadOnlySpan<char> s)
    {
        foreach (char c in s)
        {
            if (!IsWhitespace(c))
                return false;
        }

        return true;
    }

    private static bool StartsWithIgnoreCase(ReadOnlySpan<char> s, string value) =>
        s.StartsWith(value, StringComparison.OrdinalIgnoreCase);

    private static bool ContainsIgnoreCase(ReadOnlySpan<char> s, string value) =>
        s.Contains(value, StringComparison.OrdinalIgnoreCase);
}
