using System.Globalization;
using System.Text;

namespace Fuju.Markdown;

/// <summary>
/// CommonMark's backslash escapes and entity and numeric character references, and the character classes the inline
/// syntax is defined with.
/// </summary>
internal static class Escapes
{
    /// <summary>Whether a character is ASCII punctuation, the characters a backslash escapes.</summary>
    public static bool IsAsciiPunctuation(char c) =>
        c is >= '!' and <= '/' or >= ':' and <= '@' or >= '[' and <= '`' or >= '{' and <= '~';

    /// <summary>Whether a character is an ASCII letter or digit.</summary>
    public static bool IsAsciiAlphanumeric(char c) => char.IsAsciiLetterOrDigit(c);

    /// <summary>Whether a character is ASCII whitespace as cmark counts it: space, tab, line feed, vertical tab, form feed, carriage return.</summary>
    public static bool IsAsciiWhitespace(char c) => c is ' ' or '\t' or '\n' or '\v' or '\f' or '\r';

    /// <summary>Whether a code point is Unicode whitespace: the Zs category, tab, line feed, form feed or carriage return.</summary>
    public static bool IsUnicodeWhitespace(int c) =>
        c is '\t' or '\n' or '\f' or '\r' or ' ' ||
        (c > 0x7F && Rune.IsValid(c) && Rune.GetUnicodeCategory(new Rune(c)) == UnicodeCategory.SpaceSeparator);

    /// <summary>Whether a code point is Unicode punctuation: the P (punctuation) or S (symbol) categories.</summary>
    public static bool IsUnicodePunctuation(int c)
    {
        if (c < 0x80)
            return IsAsciiPunctuation((char)c);
        if (!Rune.IsValid(c))
            return false;
        switch (Rune.GetUnicodeCategory(new Rune(c)))
        {
            case UnicodeCategory.ConnectorPunctuation:
            case UnicodeCategory.DashPunctuation:
            case UnicodeCategory.OpenPunctuation:
            case UnicodeCategory.ClosePunctuation:
            case UnicodeCategory.InitialQuotePunctuation:
            case UnicodeCategory.FinalQuotePunctuation:
            case UnicodeCategory.OtherPunctuation:
            case UnicodeCategory.MathSymbol:
            case UnicodeCategory.CurrencySymbol:
            case UnicodeCategory.ModifierSymbol:
            case UnicodeCategory.OtherSymbol:
                return true;
            default:
                return false;
        }
    }

    /// <summary>
    /// Matches an entity or numeric character reference at <paramref name="start"/> (a <c>&amp;</c>) and returns its
    /// length, 0 when there is none, with the characters it stands for.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">The index of the <c>&amp;</c>.</param>
    /// <param name="end">Where the text ends.</param>
    /// <param name="value">The characters, or empty when there is no reference.</param>
    /// <param name="partial">Whether the text from <paramref name="start"/> to <paramref name="end"/>, without a reference, is the start of one.</param>
    public static int MatchReference(ReadOnlySpan<char> text, int start, int end, out string value, out bool partial)
    {
        value = "";
        partial = false;
        int i = start + 1;
        if (i >= end)
        {
            partial = true;
            return 0;
        }

        if (text[i] == '#')
        {
            i++;
            bool hex = i < end && (text[i] == 'x' || text[i] == 'X');
            if (hex)
                i++;
            int digitsStart = i;
            int maxDigits = hex ? 6 : 7;
            int code = 0;
            while (i < end && i - digitsStart < maxDigits && (hex ? char.IsAsciiHexDigit(text[i]) : char.IsAsciiDigit(text[i])))
            {
                code = code * (hex ? 16 : 10) + HexValue(text[i]);
                i++;
            }

            if (i >= end)
            {
                partial = i - digitsStart <= maxDigits;
                return 0;
            }

            if (i == digitsStart || text[i] != ';')
                return 0;
            value = code == 0 || code > 0x10FFFF || code is >= 0xD800 and <= 0xDFFF ? "�" : char.ConvertFromUtf32(code);
            return i + 1 - start;
        }

        int nameStart = i;
        while (i < end && i - nameStart < HtmlEntities.MaxNameLength && char.IsAsciiLetterOrDigit(text[i]))
            i++;
        if (i >= end)
        {
            partial = i - nameStart <= HtmlEntities.MaxNameLength && (i == nameStart || char.IsAsciiLetter(text[nameStart]));
            return 0;
        }

        if (i == nameStart || text[i] != ';' || !HtmlEntities.TryGet(text[nameStart..i], out string? characters))
            return 0;
        value = characters;
        return i + 1 - start;
    }

    private static int HexValue(char c) => c <= '9' ? c - '0' : (c | 0x20) - 'a' + 10;

    /// <summary>
    /// Resolves the backslash escapes and the entity and numeric character references of text: what a link's
    /// destination and title and a fenced code block's info string are made of.
    /// </summary>
    public static string Unescape(ReadOnlySpan<char> text) => Resolve(text, backslashes: true);

    /// <summary>Resolves the entity and numeric character references of text, as in an autolink.</summary>
    public static string DecodeEntities(ReadOnlySpan<char> text) => Resolve(text, backslashes: false);

    private static string Resolve(ReadOnlySpan<char> text, bool backslashes)
    {
        int first = backslashes ? text.IndexOfAny('\\', '&') : text.IndexOf('&');
        if (first < 0)
            return text.ToString();

        var builder = new StringBuilder(text.Length);
        builder.Append(text[..first]);
        int i = first;
        while (i < text.Length)
        {
            char c = text[i];
            if (backslashes && c == '\\' && i + 1 < text.Length && IsAsciiPunctuation(text[i + 1]))
            {
                builder.Append(text[i + 1]);
                i += 2;
            }
            else if (c == '&' && MatchReference(text, i, text.Length, out string value, out _) is > 0 and int length)
            {
                builder.Append(value);
                i += length;
            }
            else
            {
                builder.Append(c);
                i++;
            }
        }

        return builder.ToString();
    }
}
