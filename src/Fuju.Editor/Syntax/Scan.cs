namespace Fuju.Editor;

/// <summary>Character classes and small scanners the built-in grammars share.</summary>
internal static class Scan
{
    public static bool IsIdentifierStart(char c) => char.IsLetter(c) || c == '_' || c == '$';

    public static bool IsIdentifierPart(char c) => char.IsLetterOrDigit(c) || c == '_' || c == '$';

    /// <summary>The end of the identifier starting at <paramref name="i"/>.</summary>
    public static int Identifier(ReadOnlySpan<char> line, int i)
    {
        while (i < line.Length && IsIdentifierPart(line[i]))
            i++;
        return i;
    }

    /// <summary>Whether a number starts at <paramref name="i"/>: a digit, or a point before a digit.</summary>
    public static bool StartsNumber(ReadOnlySpan<char> line, int i) =>
        char.IsAsciiDigit(line[i]) || (line[i] == '.' && i + 1 < line.Length && char.IsAsciiDigit(line[i + 1]));

    /// <summary>The end of the number starting at <paramref name="i"/>: digits, letters (radix prefixes, suffixes, hex digits), separators, a point and an exponent's sign.</summary>
    public static int Number(ReadOnlySpan<char> line, int i)
    {
        bool hex = i + 1 < line.Length && line[i] == '0' && (line[i + 1] is 'x' or 'X');
        while (i < line.Length)
        {
            char c = line[i];
            if (char.IsAsciiLetterOrDigit(c) || c == '_')
            {
                i++;
                if (!hex && c is 'e' or 'E' && i < line.Length && line[i] is '+' or '-')
                    i++;
                continue;
            }

            if (c == '.' && i + 1 < line.Length && char.IsAsciiDigit(line[i + 1]))
            {
                i++;
                continue;
            }

            break;
        }

        return i;
    }

    /// <summary>The first index at or after <paramref name="i"/> that is not white space.</summary>
    public static int SkipSpace(ReadOnlySpan<char> line, int i)
    {
        while (i < line.Length && char.IsWhiteSpace(line[i]))
            i++;
        return i;
    }

    /// <summary>Whether <paramref name="text"/> occurs at <paramref name="i"/>.</summary>
    public static bool At(ReadOnlySpan<char> line, int i, string text) =>
        i + text.Length <= line.Length && line.Slice(i, text.Length).SequenceEqual(text);

    /// <summary>
    /// The end of a backslash escape starting at <paramref name="i"/> (the backslash): the character after it, with the
    /// hex digits of <c>\x</c>, <c>\u</c> and <c>\U</c>.
    /// </summary>
    public static int Escape(ReadOnlySpan<char> line, int i)
    {
        i++;
        if (i >= line.Length)
            return i;
        char kind = line[i++];
        int digits = kind switch { 'x' => 4, 'u' => 4, 'U' => 8, _ => 0 };
        if (kind == 'u' && i < line.Length && line[i] == '{')
        {
            int close = line[i..].IndexOf('}');
            return close < 0 ? line.Length : i + close + 1;
        }

        while (digits-- > 0 && i < line.Length && char.IsAsciiHexDigit(line[i]))
            i++;
        return i;
    }

    public static bool IsOperator(char c) => c is '+' or '-' or '*' or '/' or '%' or '=' or '&' or '|' or '^' or '!' or '<' or '>' or '?' or ':' or '~';

    public static bool IsPunctuation(char c) => c is '(' or ')' or '[' or ']' or '{' or '}' or ';' or ',' or '.';

    /// <summary>A set of words looked up by span, without allocating.</summary>
    public static HashSet<string>.AlternateLookup<ReadOnlySpan<char>> Words(params string[] words) =>
        new HashSet<string>(words, StringComparer.Ordinal).GetAlternateLookup<ReadOnlySpan<char>>();
}
