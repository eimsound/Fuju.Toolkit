namespace Fuju.Editor;

/// <summary>
/// Markdown: headings, quotes, list markers, thematic breaks, emphasis, inline code, links and addresses, escapes,
/// HTML comments, and fenced code, coloured as its language where the editor knows it.
/// </summary>
/// <remarks>
/// The state's low four bits are where the line starts (normal text, a fenced block, an HTML comment); for a fenced
/// block the next four are the block's language (see <see cref="SyntaxLanguage.FenceIndex"/>), the next four its fence's
/// length, the next bit whether the fence is of tildes, and the bits from 16 the embedded grammar's own state.
/// </remarks>
internal sealed class MarkdownGrammar : SyntaxGrammar
{
    public static readonly MarkdownGrammar Instance = new();

    private const int Normal = 0;
    private const int Fenced = 1;
    private const int HtmlComment = 2;

    public override int Tokenize(ReadOnlySpan<char> line, int state, TokenWriter tokens)
    {
        int mode = state & 0xF;
        if (mode == Fenced)
            return FencedLine(line, state, tokens);
        int i = 0;
        if (mode == HtmlComment)
        {
            int close = line.IndexOf("-->", StringComparison.Ordinal);
            if (close < 0)
            {
                tokens.Add(0, line.Length, TokenKind.Comment);
                return HtmlComment;
            }

            i = close + 3;
            tokens.Add(0, i, TokenKind.Comment);
            return Inline(line, i, tokens);
        }

        int indent = Scan.SkipSpace(line, 0);
        if (indent >= line.Length)
            return Normal;
        char first = line[indent];

        // A fence opens a code block: three or more backticks or tildes, then the language.
        if (indent < 4 && first is '`' or '~')
        {
            int run = Run(line, indent, first);
            if (run >= 3 && (first == '~' || line[(indent + run)..].IndexOf('`') < 0))
            {
                tokens.Add(indent, run, TokenKind.Punctuation);
                int nameStart = Scan.SkipSpace(line, indent + run);
                int nameEnd = nameStart;
                while (nameEnd < line.Length && !char.IsWhiteSpace(line[nameEnd]))
                    nameEnd++;
                tokens.Add(nameStart, line.Length - nameStart, TokenKind.Type);
                int language = SyntaxLanguage.FenceIndex(line[nameStart..nameEnd]);
                SyntaxGrammar? grammar = SyntaxLanguage.FenceGrammar(language);
                int sub = grammar?.InitialState ?? 0;
                return Fenced | (language << 4) | (Math.Min(run, 15) << 8) | (first == '~' ? 1 << 12 : 0) | (sub << 16);
            }
        }

        if (indent < 4 && first == '#')
        {
            int hashes = Run(line, indent, '#');
            if (hashes <= 6 && (indent + hashes == line.Length || line[indent + hashes] == ' '))
            {
                tokens.Add(indent, line.Length - indent, TokenKind.Heading);
                return Normal;
            }
        }

        if (indent < 4 && first is '-' or '*' or '_' && IsThematicBreak(line[indent..], first))
        {
            tokens.Add(indent, line.Length - indent, TokenKind.Punctuation);
            return Normal;
        }

        if (indent < 4 && first == '=' && Run(line, indent, '=') == line.TrimEnd().Length - indent)
        {
            tokens.Add(indent, line.Length - indent, TokenKind.Heading); // A setext heading's underline.
            return Normal;
        }

        i = indent;
        while (i < line.Length && line[i] == '>')
        {
            tokens.Add(i, 1, TokenKind.Punctuation);
            i = Scan.SkipSpace(line, i + 1);
        }

        if (i < line.Length && line[i] is '-' or '*' or '+' && i + 1 < line.Length && line[i + 1] == ' ')
        {
            tokens.Add(i, 1, TokenKind.Punctuation);
            i += 2;
        }
        else if (i < line.Length && char.IsAsciiDigit(line[i]))
        {
            int digits = i;
            while (digits < line.Length && char.IsAsciiDigit(line[digits]))
                digits++;
            if (digits < line.Length - 1 && line[digits] is '.' or ')' && line[digits + 1] == ' ')
            {
                tokens.Add(i, digits + 1 - i, TokenKind.Punctuation);
                i = digits + 2;
            }
        }

        return Inline(line, i, tokens);
    }

    private static int FencedLine(ReadOnlySpan<char> line, int state, TokenWriter tokens)
    {
        int language = (state >> 4) & 0xF;
        int fence = (state >> 8) & 0xF;
        char fenceChar = (state & (1 << 12)) != 0 ? '~' : '`';
        int indent = Scan.SkipSpace(line, 0);
        if (indent < 4 && indent < line.Length && line[indent] == fenceChar)
        {
            int run = Run(line, indent, fenceChar);
            if (run >= fence && Scan.SkipSpace(line, indent + run) == line.Length)
            {
                tokens.Add(indent, run, TokenKind.Punctuation);
                return Normal;
            }
        }

        SyntaxGrammar? grammar = SyntaxLanguage.FenceGrammar(language);
        if (grammar is null)
        {
            tokens.Add(0, line.Length, TokenKind.Code);
            return state;
        }

        int sub = grammar.Tokenize(line, state >> 16, tokens);
        return (state & 0xFFFF) | (sub << 16);
    }

    /// <summary>Emphasis, inline code, links, addresses, escapes and comments from <paramref name="i"/> on.</summary>
    private static int Inline(ReadOnlySpan<char> line, int i, TokenWriter tokens)
    {
        while (i < line.Length)
        {
            char c = line[i];
            int start = i;
            switch (c)
            {
                case '\\' when i + 1 < line.Length && char.IsAsciiLetterOrDigit(line[i + 1]) == false:
                    tokens.Add(i, 2, TokenKind.Escape);
                    i += 2;
                    continue;
                case '`':
                {
                    int run = Run(line, i, '`');
                    int close = FindRun(line, i + run, '`', run);
                    if (close < 0)
                    {
                        i += run;
                        continue;
                    }

                    tokens.Add(i, close + run - i, TokenKind.Code);
                    i = close + run;
                    continue;
                }

                case '*' or '_':
                {
                    int run = Math.Min(Run(line, i, c), 3);
                    if (i + run >= line.Length || char.IsWhiteSpace(line[i + run]))
                    {
                        i += run;
                        continue;
                    }

                    int close = FindRun(line, i + run, c, run);
                    if (close < 0 || char.IsWhiteSpace(line[close - 1]))
                    {
                        i += run;
                        continue;
                    }

                    tokens.Add(i, close + run - i, TokenKind.Emphasis);
                    i = close + run;
                    continue;
                }

                case '[':
                {
                    int closeText = line[i..].IndexOf("](", StringComparison.Ordinal);
                    int closeUrl = closeText < 0 ? -1 : line[(i + closeText)..].IndexOf(')');
                    if (closeUrl < 0)
                    {
                        i++;
                        continue;
                    }

                    int end = i + closeText + closeUrl + 1;
                    tokens.Add(i, 1, TokenKind.Punctuation);
                    tokens.Add(i + 1, closeText - 1, TokenKind.Link);
                    tokens.Add(i + closeText, 2, TokenKind.Punctuation);
                    tokens.Add(i + closeText + 2, end - 1 - (i + closeText + 2), TokenKind.String);
                    tokens.Add(end - 1, 1, TokenKind.Punctuation);
                    i = end;
                    continue;
                }

                case '<':
                {
                    if (Scan.At(line, i, "<!--"))
                    {
                        int close = line[i..].IndexOf("-->", StringComparison.Ordinal);
                        if (close < 0)
                        {
                            tokens.Add(i, line.Length - i, TokenKind.Comment);
                            return HtmlComment;
                        }

                        tokens.Add(i, close + 3, TokenKind.Comment);
                        i += close + 3;
                        continue;
                    }

                    int gt = line[i..].IndexOf('>');
                    if (gt > 1 && line[(i + 1)..(i + gt)].IndexOfAny(' ', '<') < 0)
                    {
                        bool address = line[(i + 1)..(i + gt)].IndexOfAny(':', '@') >= 0;
                        tokens.Add(i, gt + 1, address ? TokenKind.Link : TokenKind.Tag);
                        i += gt + 1;
                        continue;
                    }

                    i++;
                    continue;
                }

                case 'h' when Scan.At(line, i, "http://") || Scan.At(line, i, "https://"):
                {
                    while (i < line.Length && !char.IsWhiteSpace(line[i]) && line[i] is not ')' and not '>')
                        i++;
                    tokens.Add(start, i - start, TokenKind.Link);
                    continue;
                }

                default:
                    i++;
                    continue;
            }
        }

        return Normal;
    }

    private static int Run(ReadOnlySpan<char> line, int i, char c)
    {
        int n = 0;
        while (i + n < line.Length && line[i + n] == c)
            n++;
        return n;
    }

    /// <summary>Where a run of exactly <paramref name="length"/> of a character starts, from <paramref name="i"/>; -1 if none.</summary>
    private static int FindRun(ReadOnlySpan<char> line, int i, char c, int length)
    {
        while (i < line.Length)
        {
            int at = line[i..].IndexOf(c);
            if (at < 0)
                return -1;
            at += i;
            int run = Run(line, at, c);
            if (run == length)
                return at;
            i = at + run;
        }

        return -1;
    }

    private static bool IsThematicBreak(ReadOnlySpan<char> rest, char c)
    {
        int count = 0;
        foreach (char k in rest)
        {
            if (k == c)
                count++;
            else if (k != ' ')
                return false;
        }

        return count >= 3;
    }
}
