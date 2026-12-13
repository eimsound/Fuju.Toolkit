namespace Fuju.Editor;

/// <summary>Matching brackets, outside strings and comments, within a bounded distance.</summary>
internal sealed partial class EditorModel
{
    /// <summary>How many lines a search for a matching bracket looks through before it gives up.</summary>
    internal const int BracketSearchLines = 2000;

    private readonly TokenWriter _scanTokens = new();

    /// <summary>
    /// The bracket beside a caret (the one after it first, else the one before it) and the bracket that matches it;
    /// false if neither is a bracket outside strings and comments, or its match is not near.
    /// </summary>
    public bool FindMatchingBracket(int caret, out int bracket, out int match)
    {
        bracket = match = -1;
        string brackets = _language.Brackets;
        if (brackets.Length == 0)
            return false;
        Rope rope = _document.Rope;
        if (caret < rope.Length && TryMatch(caret, out match))
        {
            bracket = caret;
            return true;
        }

        if (caret > 0 && TryMatch(caret - 1, out match))
        {
            bracket = caret - 1;
            return true;
        }

        return false;

        bool TryMatch(int at, out int found)
        {
            found = -1;
            char c = rope[at];
            int index = brackets.IndexOf(c);
            if (index < 0 || !IsCode(at))
                return false;
            found = index % 2 == 0 ? Scan(at, c, brackets[index + 1], forward: true) : Scan(at, c, brackets[index - 1], forward: false);
            return found >= 0;
        }
    }

    /// <summary>The bracket a closing one would close, searching back from before an offset; -1 if none is near.</summary>
    private int FindOpening(char closing, int before)
    {
        int index = _language.Brackets.IndexOf(closing);
        if (index < 1 || index % 2 == 0)
            return -1;
        return Scan(before, closing, _language.Brackets[index - 1], forward: false, startInside: true);
    }

    /// <summary>Whether the character at an offset is code: not in a string, comment, regular expression or code span.</summary>
    private bool IsCode(int offset)
    {
        int line = LineOf(offset);
        States.Tokenize(line, _scanTokens);
        TokenKind kind = _scanTokens.KindAt(offset - LineStart(line));
        return !IsQuoted(kind);
    }

    private static bool IsQuoted(TokenKind kind) => kind is TokenKind.String or TokenKind.Escape or TokenKind.Comment or TokenKind.Regex or TokenKind.Code;

    /// <summary>
    /// Walks from a bracket (or, <paramref name="startInside"/>, from an offset already inside the pair) to the bracket
    /// of the other kind that balances it, counting only brackets in code.
    /// </summary>
    private int Scan(int from, char self, char other, bool forward, bool startInside = false)
    {
        int depth = startInside ? 1 : 0;
        int line = LineOf(Math.Min(from, _document.Rope.Length));
        int limit = forward ? Math.Min(_document.Rope.LineCount - 1, line + BracketSearchLines) : Math.Max(0, line - BracketSearchLines);
        for (; forward ? line <= limit : line >= limit; line += forward ? 1 : -1)
        {
            States.Tokenize(line, _scanTokens);
            int start = LineStart(line);
            ReadOnlySpan<char> text = _document.LineSpan(line);
            ReadOnlySpan<Token> tokens = _scanTokens.Tokens;
            int first, last;
            if (forward)
            {
                first = from >= start ? from - start : 0;
                last = text.Length - 1;
            }
            else
            {
                first = from - start <= text.Length ? from - start - (startInside ? 1 : 0) : text.Length - 1;
                last = 0;
            }

            if (!forward && from - start > text.Length)
                first = text.Length - 1;
            int step = forward ? 1 : -1;
            int t = forward ? 0 : tokens.Length - 1;
            for (int i = first; forward ? i <= last : i >= last; i += step)
            {
                char c = text[i];
                if (c != self && c != other)
                    continue;

                // The token at i, moving along the line's tokens in step.
                if (forward)
                {
                    while (t < tokens.Length && tokens[t].Start + tokens[t].Length <= i)
                        t++;
                }
                else
                {
                    while (t >= 0 && tokens[t].Start > i)
                        t--;
                }

                bool inToken = t >= 0 && t < tokens.Length && i >= tokens[t].Start && i < tokens[t].Start + tokens[t].Length;
                if (inToken && IsQuoted(tokens[t].Kind))
                    continue;
                depth += c == self ? 1 : -1;
                if (depth == 0)
                    return start + i;
            }

            from = forward ? int.MinValue : int.MaxValue;
        }

        return -1;
    }
}
