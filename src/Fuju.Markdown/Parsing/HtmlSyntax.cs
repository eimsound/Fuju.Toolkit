namespace Fuju.Markdown;

/// <summary>
/// What starts with <c>&lt;</c> inside text: autolinks (<c>&lt;https://…&gt;</c>, <c>&lt;a@b.c&gt;</c>) and raw HTML
/// (an open or closing tag, a comment, a processing instruction, a declaration, CDATA), as CommonMark 0.31.2 defines them.
/// </summary>
/// <remarks>
/// A scan starts at the <c>&lt;</c> and returns the index after the construct, <see cref="LinkSyntax.NoMatch"/>, or
/// <see cref="LinkSyntax.Partial"/> when the text ends while it could still become one.
/// </remarks>
internal sealed class HtmlSyntax
{
    private const int NoMatch = LinkSyntax.NoMatch;
    private const int Partial = LinkSyntax.Partial;

    private static readonly string[] s_terminators = ["-->", "?>", "]]>", ">", "\"", "'"];

    private readonly string _text;
    private readonly int _end;

    // For each terminator, a search already made: from _searchedFrom on, the first occurrence is at _foundAt (-1: none),
    // so that scans of many constructs left open do not search the rest of the text again each time.
    private readonly int[] _searchedFrom = [int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue, int.MaxValue];
    private readonly int[] _foundAt = new int[6];

    /// <summary>Creates the scanner of a text that ends at <paramref name="end"/>.</summary>
    public HtmlSyntax(string text, int end)
    {
        _text = text;
        _end = end;
    }

    /// <summary>Scans a URI autolink: <c>&lt;</c>, a scheme of 2 to 32 characters, <c>:</c>, no spaces, <c>&lt;</c> or <c>&gt;</c>, then <c>&gt;</c>.</summary>
    public int ScanUriAutolink(int start)
    {
        int i = start + 1;
        if (i >= _end)
            return Partial;
        if (!char.IsAsciiLetter(_text[i]))
            return NoMatch;
        i++;
        while (i < _end && i - start - 1 < 32 && (char.IsAsciiLetterOrDigit(_text[i]) || _text[i] is '+' or '.' or '-'))
            i++;
        if (i >= _end)
            return Partial;
        int schemeLength = i - start - 1;
        if (_text[i] != ':' || schemeLength < 2)
            return NoMatch;
        for (i++; i < _end; i++)
        {
            char c = _text[i];
            if (c == '>')
                return i + 1;
            if (c <= ' ' || c == '<')
                return NoMatch;
        }

        return Partial;
    }

    /// <summary>Scans an email autolink: <c>&lt;</c>, an address as HTML's email inputs accept it, <c>&gt;</c>.</summary>
    public int ScanEmailAutolink(int start)
    {
        int i = start + 1;
        while (i < _end && IsEmailLocalChar(_text[i]))
            i++;
        if (i >= _end)
            return Partial;
        if (i == start + 1 || _text[i] != '@')
            return NoMatch;
        i++;
        while (true)
        {
            int labelStart = i;
            if (i >= _end)
                return Partial;
            if (!char.IsAsciiLetterOrDigit(_text[i]))
                return NoMatch;
            while (i < _end && (char.IsAsciiLetterOrDigit(_text[i]) || _text[i] == '-'))
                i++;
            if (i - labelStart > 63)
                return NoMatch;
            if (i >= _end)
                return Partial;
            if (_text[i - 1] == '-')
                return NoMatch;
            if (_text[i] == '>')
                return i + 1;
            if (_text[i] != '.')
                return NoMatch;
            i++;
        }
    }

    private static bool IsEmailLocalChar(char c) =>
        char.IsAsciiLetterOrDigit(c) || c is '.' or '!' or '#' or '$' or '%' or '&' or '\'' or '*' or '+' or '/' or '=' or
            '?' or '^' or '_' or '`' or '{' or '|' or '}' or '~' or '-';

    /// <summary>Scans raw HTML: an open tag, a closing tag, a comment, a processing instruction, a declaration or CDATA.</summary>
    public int ScanHtml(int start)
    {
        int i = start + 1;
        if (i >= _end)
            return Partial;
        char c = _text[i];
        if (c == '!')
        {
            if (i + 1 >= _end)
                return Partial;
            char d = _text[i + 1];
            if (d == '-')
            {
                if (i + 2 >= _end)
                    return Partial;
                if (_text[i + 2] != '-')
                    return NoMatch;
                // <!-->, <!---> and <!-- … --> all end at the first --> after the <!.
                return After(Find(0, i + 1), 3);
            }

            if (d == '[')
            {
                const string cdata = "[CDATA[";
                for (int k = 0; k < cdata.Length; k++)
                {
                    if (i + 1 + k >= _end)
                        return Partial;
                    if (_text[i + 1 + k] != cdata[k])
                        return NoMatch;
                }

                return After(Find(2, i + 1 + cdata.Length), 3);
            }

            if (char.IsAsciiLetter(d))
                return After(Find(3, i + 2), 1);
            return NoMatch;
        }

        if (c == '?')
            return After(Find(1, i + 1), 2);
        if (c == '/')
            return ScanClosingTag(start);
        if (char.IsAsciiLetter(c))
            return ScanOpenTag(start);
        return NoMatch;
    }

    private static int After(int found, int length) => found < 0 ? Partial : found + length;

    /// <summary>Scans an open tag: <c>&lt;</c>, a tag name, attributes, optional whitespace, an optional <c>/</c>, <c>&gt;</c>.</summary>
    public int ScanOpenTag(int start)
    {
        int i = ScanTagName(start + 1);
        if (i < 0)
            return i;
        while (true)
        {
            int afterSpace = SkipWhitespace(i);
            if (afterSpace >= _end)
                return Partial;
            char c = _text[afterSpace];
            if (c == '>')
                return afterSpace + 1;
            if (c == '/')
            {
                if (afterSpace + 1 >= _end)
                    return Partial;
                return _text[afterSpace + 1] == '>' ? afterSpace + 2 : NoMatch;
            }

            if (afterSpace == i || !(char.IsAsciiLetter(c) || c is '_' or ':'))
                return NoMatch;

            // The attribute's name, then an optional value.
            i = afterSpace + 1;
            while (i < _end && (char.IsAsciiLetterOrDigit(_text[i]) || _text[i] is '_' or '.' or ':' or '-'))
                i++;
            int beforeValue = SkipWhitespace(i);
            if (beforeValue >= _end)
                return Partial;
            if (_text[beforeValue] != '=')
                continue;
            int value = SkipWhitespace(beforeValue + 1);
            if (value >= _end)
                return Partial;
            char quote = _text[value];
            if (quote is '"' or '\'')
            {
                int close = Find(quote == '"' ? 4 : 5, value + 1);
                if (close < 0)
                    return Partial;
                i = close + 1;
            }
            else
            {
                i = value;
                while (i < _end && !(Escapes.IsAsciiWhitespace(_text[i]) || _text[i] is '"' or '\'' or '=' or '<' or '>' or '`'))
                    i++;
                if (i == value)
                    return NoMatch;
            }
        }
    }

    /// <summary>Scans a closing tag: <c>&lt;/</c>, a tag name, optional whitespace, <c>&gt;</c>.</summary>
    public int ScanClosingTag(int start)
    {
        if (start + 1 >= _end)
            return Partial;
        if (_text[start + 1] != '/')
            return NoMatch;
        int i = ScanTagName(start + 2);
        if (i < 0)
            return i;
        i = SkipWhitespace(i);
        if (i >= _end)
            return Partial;
        return _text[i] == '>' ? i + 1 : NoMatch;
    }

    /// <summary>Scans a tag name: an ASCII letter, then ASCII letters, digits and hyphens.</summary>
    private int ScanTagName(int i)
    {
        if (i >= _end)
            return Partial;
        if (!char.IsAsciiLetter(_text[i]))
            return NoMatch;
        i++;
        while (i < _end && (char.IsAsciiLetterOrDigit(_text[i]) || _text[i] == '-'))
            i++;
        return i;
    }

    private int SkipWhitespace(int i)
    {
        while (i < _end && Escapes.IsAsciiWhitespace(_text[i]))
            i++;
        return i;
    }

    /// <summary>The index of the first occurrence of terminator <paramref name="terminator"/> at or after <paramref name="from"/>, or -1.</summary>
    private int Find(int terminator, int from)
    {
        if (_searchedFrom[terminator] <= from && (_foundAt[terminator] < 0 || _foundAt[terminator] >= from))
            return _foundAt[terminator];
        int found = from >= _end ? -1 : _text.AsSpan(from, _end - from).IndexOf(s_terminators[terminator], StringComparison.Ordinal);
        if (found >= 0)
            found += from;
        _searchedFrom[terminator] = from;
        _foundAt[terminator] = found;
        return found;
    }
}
