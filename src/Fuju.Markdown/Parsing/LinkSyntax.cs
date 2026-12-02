using System.Text;

namespace Fuju.Markdown;

/// <summary>
/// The parts of links and link reference definitions: labels, destinations and titles, scanned in text from a start
/// index to an end index.
/// </summary>
/// <remarks>
/// A scan returns the index after what it matched, <see cref="NoMatch"/>, or <see cref="Partial"/> when the text ends
/// while what it scanned could still become a match: the start of a construct that text still arriving may finish.
/// </remarks>
internal static class LinkSyntax
{
    /// <summary>What a scan returns when the text does not match.</summary>
    public const int NoMatch = -1;

    /// <summary>What a scan returns when the text ends before the construct does.</summary>
    public const int Partial = -2;

    /// <summary>The most characters a link label may hold between its brackets.</summary>
    public const int MaxLabelLength = 999;

    /// <summary>The deepest nesting of parentheses a destination may have.</summary>
    private const int MaxDestinationParentheses = 32;

    /// <summary>
    /// Scans a link label at <paramref name="start"/> (a <c>[</c>): up to the first <c>]</c> that is not escaped,
    /// with no <c>[</c> that is not escaped, at most <see cref="MaxLabelLength"/> characters between the brackets.
    /// </summary>
    public static int ScanLabel(string text, int start, int end)
    {
        int i = start + 1;
        while (i < end)
        {
            if (i - start - 1 > MaxLabelLength)
                return NoMatch;
            char c = text[i];
            if (c == '\\' && i + 1 < end && Escapes.IsAsciiPunctuation(text[i + 1]))
                i += 2;
            else if (c == '[')
                return NoMatch;
            else if (c == ']')
                return i - start - 1 > MaxLabelLength ? NoMatch : i + 1;
            else
                i++;
        }

        return i - start - 1 > MaxLabelLength ? NoMatch : Partial;
    }

    /// <summary>
    /// Scans a link destination at <paramref name="start"/>: <c>&lt;…&gt;</c>, or text without spaces or control
    /// characters whose parentheses are balanced or escaped.
    /// </summary>
    /// <param name="text">The text.</param>
    /// <param name="start">Where the destination starts.</param>
    /// <param name="end">Where the text ends.</param>
    /// <param name="valueStart">Where the destination's characters start (after a <c>&lt;</c>).</param>
    /// <param name="valueEnd">Where they end (before a <c>&gt;</c>); for a partial scan, where the text ends.</param>
    /// <param name="endIsLineEnd">Whether the end of the text ends a destination without brackets, as a line end does.</param>
    /// <returns>
    /// The index after the destination; a destination without brackets may be empty. <see cref="Partial"/> when the
    /// text ends inside it.
    /// </returns>
    public static int ScanDestination(string text, int start, int end, bool endIsLineEnd, out int valueStart, out int valueEnd)
    {
        if (start < end && text[start] == '<')
        {
            valueStart = start + 1;
            int i = valueStart;
            while (i < end)
            {
                char c = text[i];
                if (c == '>')
                {
                    valueEnd = i;
                    return i + 1;
                }

                if (c == '\\' && i + 1 < end && Escapes.IsAsciiPunctuation(text[i + 1]))
                    i += 2;
                else if (c is '\n' or '<')
                {
                    valueEnd = i;
                    return NoMatch;
                }
                else
                    i++;
            }

            valueEnd = end;
            return Partial;
        }

        valueStart = start;
        int depth = 0;
        int j = start;
        while (j < end)
        {
            char c = text[j];
            if (c == '\\' && j + 1 < end && Escapes.IsAsciiPunctuation(text[j + 1]))
            {
                j += 2;
            }
            else if (c == '(')
            {
                if (++depth > MaxDestinationParentheses)
                {
                    valueEnd = j;
                    return NoMatch;
                }

                j++;
            }
            else if (c == ')')
            {
                if (depth == 0)
                    break;
                depth--;
                j++;
            }
            else if (c <= ' ' || c == '\u007F')
            {
                break;
            }
            else
            {
                j++;
            }
        }

        valueEnd = j;
        if (j >= end && !endIsLineEnd)
            return Partial;
        return depth == 0 ? j : NoMatch;
    }

    /// <summary>Scans a link title at <paramref name="start"/>: text in <c>"…"</c>, <c>'…'</c> or <c>(…)</c>.</summary>
    public static int ScanTitle(string text, int start, int end)
    {
        if (start >= end)
            return NoMatch;
        char open = text[start];
        char close = open switch
        {
            '"' => '"',
            '\'' => '\'',
            '(' => ')',
            _ => '\0',
        };
        if (close == '\0')
            return NoMatch;

        int i = start + 1;
        while (i < end)
        {
            char c = text[i];
            if (c == '\\' && i + 1 < end && Escapes.IsAsciiPunctuation(text[i + 1]))
                i += 2;
            else if (c == close)
                return i + 1;
            else if (open == '(' && c == '(')
                return NoMatch;
            else
                i++;
        }

        return Partial;
    }

    /// <summary>Skips spaces and tabs.</summary>
    public static int SkipSpacesAndTabs(string text, int i, int end)
    {
        while (i < end && text[i] is ' ' or '\t')
            i++;
        return i;
    }

    /// <summary>Skips spaces and tabs with at most one line ending among them.</summary>
    public static int SkipSpacesAndOneLineEnding(string text, int i, int end)
    {
        i = SkipSpacesAndTabs(text, i, end);
        if (i < end && text[i] == '\n')
            i = SkipSpacesAndTabs(text, i + 1, end);
        return i;
    }

    /// <summary>Skips ASCII whitespace, line endings included.</summary>
    public static int SkipWhitespace(string text, int i, int end)
    {
        while (i < end && Escapes.IsAsciiWhitespace(text[i]))
            i++;
        return i;
    }

    /// <summary>
    /// Normalizes a link label's text (without its brackets) as CommonMark matches labels: Unicode case folded, spaces,
    /// tabs and line endings at its ends removed and those inside collapsed to one space. Empty for a label of
    /// whitespace only.
    /// </summary>
    public static string NormalizeLabel(ReadOnlySpan<char> label)
    {
        label = label.Trim(" \t\n\r");
        var builder = new StringBuilder(label.Length);
        bool space = false;
        int i = 0;
        while (i < label.Length)
        {
            char c = label[i];
            if (c is ' ' or '\t' or '\n' or '\r')
            {
                space = true;
                i++;
                continue;
            }

            if (space)
            {
                builder.Append(' ');
                space = false;
            }

            if (Rune.DecodeFromUtf16(label[i..], out Rune rune, out int consumed) != System.Buffers.OperationStatus.Done)
                rune = Rune.ReplacementChar;
            CaseFolding.Append(builder, rune);
            i += consumed;
        }

        return builder.ToString();
    }
}
