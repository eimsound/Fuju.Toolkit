using System.Globalization;
using System.Text;

namespace Fuju.Markdown;

/// <summary>Text helpers of the block phase: resolving the escapes and character references of a fence's info string.</summary>
internal static class BlockText
{
    /// <summary>
    /// Resolves backslash escapes of ASCII punctuation and character references (<c>&amp;#35;</c>, <c>&amp;#x23;</c>,
    /// named ones) in text, as CommonMark does in an info string.
    /// </summary>
    public static string Unescape(ReadOnlySpan<char> text)
    {
        int first = text.IndexOfAny('\\', '&');
        if (first < 0)
            return text.ToString();

        var result = new StringBuilder(text.Length);
        result.Append(text[..first]);
        int i = first;
        while (i < text.Length)
        {
            char c = text[i];
            if (c == '\\' && i + 1 < text.Length && IsAsciiPunctuation(text[i + 1]))
            {
                result.Append(text[i + 1]);
                i += 2;
            }
            else if (c == '&' && TryDecodeReference(text[i..], out string? decoded, out int length))
            {
                result.Append(decoded);
                i += length;
            }
            else
            {
                result.Append(c);
                i++;
            }
        }

        return result.ToString();
    }

    /// <summary>Whether a character is ASCII punctuation, which a backslash escapes.</summary>
    public static bool IsAsciiPunctuation(char c) =>
        c is >= '!' and <= '/' or >= ':' and <= '@' or >= '[' and <= '`' or >= '{' and <= '~';

    /// <summary>
    /// Decodes the character reference at the start of <paramref name="text"/> (which starts with <c>&amp;</c>): a
    /// decimal or hexadecimal numeric reference, or a named one; <paramref name="length"/> is how much it spans.
    /// </summary>
    private static bool TryDecodeReference(ReadOnlySpan<char> text, out string? decoded, out int length)
    {
        decoded = null;
        length = 0;
        if (text.Length < 3)
            return false;

        if (text[1] == '#')
        {
            bool hex = text[2] is 'x' or 'X';
            int digitsStart = hex ? 3 : 2;
            int maxDigits = hex ? 6 : 7;
            int end = digitsStart;
            while (end < text.Length && end - digitsStart < maxDigits && (hex ? char.IsAsciiHexDigit(text[end]) : char.IsAsciiDigit(text[end])))
                end++;
            if (end == digitsStart || end >= text.Length || text[end] != ';')
                return false;
            int code = int.Parse(text[digitsStart..end], hex ? NumberStyles.AllowHexSpecifier : NumberStyles.None, CultureInfo.InvariantCulture);
            decoded = code == 0 || code > 0x10FFFF || (code >= 0xD800 && code <= 0xDFFF) ? "�" : char.ConvertFromUtf32(code);
            length = end + 1;
            return true;
        }

        int nameEnd = 1;
        while (nameEnd < text.Length && nameEnd <= 32 && char.IsAsciiLetterOrDigit(text[nameEnd]))
            nameEnd++;
        if (nameEnd == 1 || nameEnd >= text.Length || text[nameEnd] != ';' || !char.IsAsciiLetter(text[1]))
            return false;
        if (!TryGetNamedReference(text[1..nameEnd], out decoded))
            return false;
        length = nameEnd + 1;
        return true;
    }

    /// <summary>
    /// The characters of a named character reference. Named references are not resolved by the block phase on its own:
    /// the table of HTML's names is the inline phase's, and a name not found is left as written.
    /// </summary>
    private static bool TryGetNamedReference(ReadOnlySpan<char> name, out string? characters)
    {
        _ = name;
        characters = null;
        return false;
    }
}
