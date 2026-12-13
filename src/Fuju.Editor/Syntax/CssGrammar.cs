namespace Fuju.Editor;

/// <summary>
/// CSS: selectors (elements as tags, classes and ids as types, pseudo-classes), at-rules, property names, values (numbers
/// with their units, colours, strings, functions), comments and punctuation.
/// </summary>
/// <remarks>
/// The state's low bit says whether a block comment is open; the rest is the depth of the braces open, so that a line
/// inside a rule reads names before a colon as properties.
/// </remarks>
internal sealed class CssGrammar : SyntaxGrammar
{
    public static readonly CssGrammar Instance = new();

    private const int InComment = 1;

    public override int Tokenize(ReadOnlySpan<char> line, int state, TokenWriter tokens)
    {
        int depth = state >> 1;
        int i = 0;
        if ((state & InComment) != 0)
        {
            int close = line.IndexOf("*/", StringComparison.Ordinal);
            if (close < 0)
            {
                tokens.Add(0, line.Length, TokenKind.Comment);
                return state;
            }

            i = close + 2;
            tokens.Add(0, i, TokenKind.Comment);
        }

        bool value = false; // After a property's colon, up to its semicolon.
        while (i < line.Length)
        {
            char c = line[i];
            int start = i;
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (c == '/' && i + 1 < line.Length && line[i + 1] == '*')
            {
                int close = line[(i + 2)..].IndexOf("*/", StringComparison.Ordinal);
                if (close < 0)
                {
                    tokens.Add(i, line.Length - i, TokenKind.Comment);
                    return (depth << 1) | InComment;
                }

                i += close + 4;
                tokens.Add(start, i - start, TokenKind.Comment);
                continue;
            }

            if (c is '"' or '\'')
            {
                int close = line[(i + 1)..].IndexOf(c);
                i = close < 0 ? line.Length : i + close + 2;
                tokens.Add(start, i - start, TokenKind.String);
                continue;
            }

            if (c == '{')
            {
                depth++;
                value = false;
                tokens.Add(i++, 1, TokenKind.Punctuation);
                continue;
            }

            if (c == '}')
            {
                depth = Math.Max(0, depth - 1);
                value = false;
                tokens.Add(i++, 1, TokenKind.Punctuation);
                continue;
            }

            if (c == '@')
            {
                i = Name(line, i + 1);
                tokens.Add(start, i - start, TokenKind.Preprocessor);
                continue;
            }

            bool inRule = depth > 0 && !IsNestedSelector(line, i);
            if (inRule && !value)
            {
                if (IsNameStart(c))
                {
                    i = Name(line, i);
                    tokens.Add(start, i - start, TokenKind.Property);
                    continue;
                }

                if (c == ':')
                {
                    value = true;
                    tokens.Add(i++, 1, TokenKind.Punctuation);
                    continue;
                }
            }

            if (inRule && value)
            {
                if (c == ';')
                {
                    value = false;
                    tokens.Add(i++, 1, TokenKind.Punctuation);
                    continue;
                }

                if (c == '#' || Scan.StartsNumber(line, i) || (c is '-' or '+' && i + 1 < line.Length && Scan.StartsNumber(line, i + 1)))
                {
                    i = Name(line, i + 1);
                    if (i < line.Length && line[i] == '%')
                        i++;
                    tokens.Add(start, i - start, TokenKind.Number);
                    continue;
                }

                if (IsNameStart(c))
                {
                    i = Name(line, i);
                    bool function = i < line.Length && line[i] == '(';
                    bool important = start > 0 && line[start - 1] == '!';
                    tokens.Add(start, i - start, function ? TokenKind.Function : important ? TokenKind.Keyword : TokenKind.Constant);
                    continue;
                }

                tokens.Add(i++, 1, c is ',' or '(' or ')' ? TokenKind.Punctuation : TokenKind.Operator);
                continue;
            }

            // A selector.
            if (c is '.' or '#' && i + 1 < line.Length && IsNameStart(line[i + 1]))
            {
                i = Name(line, i + 1);
                tokens.Add(start, i - start, TokenKind.Type);
                continue;
            }

            if (c == ':')
            {
                i++;
                if (i < line.Length && line[i] == ':')
                    i++;
                i = Name(line, i);
                tokens.Add(start, i - start, TokenKind.Keyword);
                continue;
            }

            if (IsNameStart(c))
            {
                i = Name(line, i);
                tokens.Add(start, i - start, TokenKind.Tag);
                continue;
            }

            tokens.Add(i++, 1, c is ',' or ';' or '(' or ')' or '[' or ']' ? TokenKind.Punctuation : TokenKind.Operator);
        }

        return depth << 1;
    }

    private static bool IsNameStart(char c) => char.IsLetter(c) || c is '-' or '_';

    private static int Name(ReadOnlySpan<char> line, int i)
    {
        while (i < line.Length && (char.IsLetterOrDigit(line[i]) || line[i] is '-' or '_'))
            i++;
        return i;
    }

    /// <summary>Whether a nested rule's selector (CSS nesting: <c>&amp;:hover {</c>, <c>.a {</c>) starts here: a brace follows on the line before any semicolon.</summary>
    private static bool IsNestedSelector(ReadOnlySpan<char> line, int i)
    {
        ReadOnlySpan<char> rest = line[i..];
        int brace = rest.IndexOf('{');
        if (brace < 0)
            return false;
        int semicolon = rest.IndexOf(';');
        return semicolon < 0 || semicolon > brace;
    }
}
