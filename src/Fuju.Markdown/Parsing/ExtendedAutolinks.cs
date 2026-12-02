using System.Text;

namespace Fuju.Markdown;

/// <summary>
/// GitHub Flavored Markdown's extended autolinks: bare <c>www.</c> addresses, <c>http://</c>, <c>https://</c> and
/// <c>ftp://</c> URLs, and email addresses (with <c>mailto:</c> and <c>xmpp:</c>), matched as cmark-gfm matches them.
/// </summary>
internal static class ExtendedAutolinks
{
    /// <summary>
    /// Whether a <c>www.</c> autolink may start at <paramref name="i"/>: <c>www.</c> there, at the start of the text or
    /// after whitespace, <c>*</c>, <c>_</c>, <c>~</c> or <c>(</c>.
    /// </summary>
    public static bool CanStartWww(string text, int i, int end) =>
        i + 4 <= end && string.CompareOrdinal(text, i, "www.", 0, 4) == 0 &&
        (i == 0 || Escapes.IsAsciiWhitespace(text[i - 1]) || text[i - 1] is '*' or '_' or '~' or '(');

    /// <summary>Whether a URL autolink may have its <c>:</c> at <paramref name="i"/>: <c>://</c> there.</summary>
    public static bool CanBeUrlColon(string text, int i, int end) =>
        i + 4 <= end && text[i + 1] == '/' && text[i + 2] == '/';

    /// <summary>Matches a <c>www.</c> autolink at <paramref name="start"/>; returns its length, or 0.</summary>
    public static int MatchWww(string text, int start, int end)
    {
        if (!CanStartWww(text, start, end))
            return 0;
        int length = CheckDomain(text, start, end, allowShort: false);
        if (length == 0)
            return 0;
        length = ExtendToSpace(text, start, end, length);
        return TrimEnd(text, start, length);
    }

    /// <summary>
    /// Matches a URL autolink whose scheme is the <paramref name="rewind"/> letters before the <c>:</c> at
    /// <paramref name="colon"/>; returns the length from the <c>:</c> on, or 0.
    /// </summary>
    public static int MatchUrl(string text, int colon, int end, int rewind)
    {
        if (!CanBeUrlColon(text, colon, end) || !HasSafeScheme(text, colon - rewind, end))
            return 0;
        int domain = CheckDomain(text, colon + 3, end, allowShort: true);
        if (domain == 0)
            return 0;
        int length = ExtendToSpace(text, colon, end, 3 + domain);
        return TrimEnd(text, colon, length);
    }

    private static bool HasSafeScheme(string text, int start, int end)
    {
        foreach (string scheme in (ReadOnlySpan<string>)["http://", "https://", "ftp://"])
        {
            if (end - start > scheme.Length && text.AsSpan(start, scheme.Length).Equals(scheme, StringComparison.OrdinalIgnoreCase) &&
                IsValidHostChar(text, start + scheme.Length, end))
            {
                return true;
            }
        }

        return false;
    }

    private static int ExtendToSpace(string text, int start, int end, int length)
    {
        while (start + length < end && !Escapes.IsAsciiWhitespace(text[start + length]) && text[start + length] != '<')
            length++;
        return length;
    }

    /// <summary>Whether the character at <paramref name="i"/> may be in a host name: neither whitespace nor punctuation.</summary>
    private static bool IsValidHostChar(string text, int i, int end)
    {
        if (Rune.DecodeFromUtf16(text.AsSpan(i, end - i), out Rune rune, out _) != System.Buffers.OperationStatus.Done)
            return false;
        return !Escapes.IsUnicodeWhitespace(rune.Value) && !Escapes.IsUnicodePunctuation(rune.Value);
    }

    /// <summary>
    /// The length of the domain at <paramref name="start"/> (counted from its second character, as cmark-gfm does), or
    /// 0 when it is not valid: an underscore in its last two segments, or without a dot unless
    /// <paramref name="allowShort"/>.
    /// </summary>
    private static int CheckDomain(string text, int start, int end, bool allowShort)
    {
        int size = end - start;
        int dots = 0, underscoresBefore = 0, underscores = 0;
        int i;
        for (i = 1; i < size - 1; i++)
        {
            char c = text[start + i];
            if (c == '\\' && i < size - 2)
                c = text[start + ++i];
            if (c == '_')
            {
                underscores++;
            }
            else if (c == '.')
            {
                underscoresBefore = underscores;
                underscores = 0;
                dots++;
            }
            else if (c > 0x7F)
            {
                // cmark-gfm reads the domain byte by byte: a valid character beyond ASCII ends it after its first byte.
                if (IsValidHostChar(text, start + i, end))
                    i++;
                break;
            }
            else if (!IsValidHostChar(text, start + i, end) && c != '-')
            {
                break;
            }
        }

        if ((underscoresBefore > 0 || underscores > 0) && dots <= 10)
            return 0;
        return allowShort || dots > 0 ? i : 0;
    }

    /// <summary>
    /// Trims what ends a matched link but is not part of it: trailing punctuation, a <c>)</c> without its
    /// <c>(</c>, what looks like an entity reference; returns the length left.
    /// </summary>
    public static int TrimEnd(string text, int start, int length)
    {
        int opening = 0, closing = 0;
        for (int i = 0; i < length; i++)
        {
            char c = text[start + i];
            if (c == '<')
            {
                length = i;
                break;
            }

            if (c == '(')
                opening++;
            else if (c == ')')
                closing++;
        }

        while (length > 0)
        {
            switch (text[start + length - 1])
            {
                case ')':
                    if (closing <= opening)
                        return length;
                    closing--;
                    length--;
                    break;
                case '?' or '!' or '.' or ',' or ':' or '*' or '_' or '~' or '\'' or '"':
                    length--;
                    break;
                case ';':
                    int entity = length - 2;
                    while (entity > 0 && char.IsAsciiLetter(text[start + entity]))
                        entity--;
                    if (entity < length - 2 && text[start + entity] == '&')
                        length = entity;
                    else
                        length--;
                    break;
                default:
                    return length;
            }
        }

        return length;
    }

    /// <summary>
    /// Finds the next email autolink (with an optional <c>mailto:</c> or <c>xmpp:</c>) in text, as cmark-gfm's
    /// post-processing of text does, from <paramref name="from"/> on.
    /// </summary>
    /// <param name="s">The text.</param>
    /// <param name="from">Where to search from; nothing before it is part of the link.</param>
    /// <param name="linkStart">Where the link starts.</param>
    /// <param name="linkEnd">Where the link ends.</param>
    /// <param name="mailto">Whether the destination is the address with <c>mailto:</c> before it.</param>
    /// <param name="isXmpp">Whether the address is an <c>xmpp:</c> one.</param>
    /// <returns>Whether a link was found.</returns>
    public static bool FindEmail(string s, int from, out int linkStart, out int linkEnd, out bool mailto, out bool isXmpp)
    {
        int start = from;
        int offset = 0;
        int remaining = s.Length - from;
        linkStart = linkEnd = 0;
        while (true)
        {
            mailto = true;
            isXmpp = false;
            int dots = 0;
            if (offset >= remaining)
                return false;
            int at = s.IndexOf('@', start + offset, remaining - offset);
            if (at < 0)
                return false;
            int maxRewind = at - (start + offset);

        FoundAt:
            int rewind;
            for (rewind = 0; rewind < maxRewind; rewind++)
            {
                char c = s[start + offset + maxRewind - rewind - 1];
                if (char.IsAsciiLetterOrDigit(c) || c is '.' or '+' or '-' or '_')
                    continue;
                if (c == ':')
                {
                    int atIndex = start + offset + maxRewind;
                    if (IsProtocol(s, "mailto:", atIndex, rewind, maxRewind))
                    {
                        mailto = false;
                        continue;
                    }

                    if (IsProtocol(s, "xmpp:", atIndex, rewind, maxRewind))
                    {
                        mailto = false;
                        isXmpp = true;
                        continue;
                    }
                }

                break;
            }

            if (rewind == 0)
            {
                offset += maxRewind + 1;
                continue;
            }

            int length;
            for (length = 1; length < remaining - offset - maxRewind; length++)
            {
                char c = s[start + offset + maxRewind + length];
                if (char.IsAsciiLetterOrDigit(c))
                    continue;
                if (c == '@')
                {
                    // Another @: the address is searched for again from the character after the first.
                    offset += maxRewind + 1;
                    maxRewind = length - 1;
                    goto FoundAt;
                }

                if (c == '.' && length < remaining - offset - maxRewind - 1 &&
                    char.IsAsciiLetterOrDigit(s[start + offset + maxRewind + length + 1]))
                {
                    dots++;
                }
                else if (c == '/' && isXmpp)
                {
                }
                else if (c is not '-' and not '_')
                {
                    break;
                }
            }

            char last = s[start + offset + maxRewind + length - 1];
            if (length < 2 || dots == 0 || (!char.IsAsciiLetter(last) && last != '.'))
            {
                offset += maxRewind + length;
                continue;
            }

            length = TrimEnd(s, start + offset + maxRewind, length);
            if (length == 0)
            {
                offset += maxRewind + 1;
                continue;
            }

            linkStart = start + offset + maxRewind - rewind;
            linkEnd = start + offset + maxRewind + length;
            return true;
        }
    }

    /// <summary>Whether <paramref name="protocol"/> ends just before the address's local part, with no letter or digit before it.</summary>
    private static bool IsProtocol(string s, string protocol, int at, int rewind, int maxRewind)
    {
        int length = protocol.Length;
        if (length > maxRewind - rewind)
            return false;
        if (string.CompareOrdinal(s, at - rewind - length, protocol, 0, length) != 0)
            return false;
        if (length == maxRewind - rewind)
            return true;
        return !char.IsAsciiLetterOrDigit(s[at - rewind - length - 1]);
    }
}
