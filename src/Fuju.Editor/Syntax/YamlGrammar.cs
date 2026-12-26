namespace Fuju.Editor;

/// <summary>YAML mappings, sequences, node properties and scalars, one document of a stream at a time.</summary>
internal sealed class YamlGrammar : SyntaxGrammar
{
    public static readonly YamlGrammar Instance = new();

    // The low three bits distinguish quotes and blocks. Above them is the nesting depth of flow collections,
    // or a block's minimum indentation until its first non-empty line fixes the indentation for the rest.
    private const int Single = 1, Double = 2, Pending = 3, Block = 4;

    public override int Tokenize(ReadOnlySpan<char> line, int state, TokenWriter tokens)
    {
        int mode = state & 7;
        int depth = state >> 3;
        // A tab after the indentation is part of a block's text.
        int i = line.IndexOfAnyExcept(' ');
        if (i < 0)
            return state;

        if (i == 0 && (Scan.At(line, 0, "---") || Scan.At(line, 0, "...")) && Separated(line, 3))
        {
            tokens.Add(0, 3, TokenKind.Preprocessor);
            depth = 0;
            i = 3;
        }
        else if (mode is Pending or Block)
        {
            if (i >= depth)
            {
                tokens.Add(0, line.Length, TokenKind.String);
                return mode == Pending ? (i << 3) | Block : state;
            }

            depth = 0;
        }
        else if (mode is Single or Double)
        {
            i = 0;
            if (!Quoted(line, ref i, mode == Single ? '\'' : '"', true, tokens))
                return state;
        }

        // In "- key: |" the key's column sets the parent indentation. In "- |" the dash's does.
        i = Scan.SkipSpace(line, i);
        int parent = 0;
        int key = i;
        while (i < line.Length)
        {
            int start = i;
            char c = line[i++];
            switch (c)
            {
                case '#':
                    tokens.Add(start, line.Length - start, TokenKind.Comment);
                    return depth << 3;
                case '%' when start == 0:
                    while (i < line.Length && !Comment(line, i))
                        i++;
                    tokens.Add(start, i - start, TokenKind.Preprocessor);
                    break;
                case '[' or '{':
                    depth++;
                    tokens.Add(start, 1, TokenKind.Punctuation);
                    break;
                case ']' or '}':
                    depth = Math.Max(0, depth - 1);
                    tokens.Add(start, 1, TokenKind.Punctuation);
                    break;
                case ',' when depth > 0:
                    tokens.Add(start, 1, TokenKind.Punctuation);
                    break;
                case '-' or '?' when Separated(line, i):
                    parent = start;
                    key = Scan.SkipSpace(line, i);
                    tokens.Add(start, 1, TokenKind.Punctuation);
                    break;
                case ':' when depth > 0 || Separated(line, i):
                    parent = key;
                    tokens.Add(start, 1, TokenKind.Punctuation);
                    break;
                case '&' or '*' or '!':
                    if (c == '!' && i < line.Length && line[i] == '<')
                    {
                        int end = line[i..].IndexOf('>');
                        i = end < 0 ? line.Length : i + end + 1;
                    }
                    else
                    {
                        while (i < line.Length && !char.IsWhiteSpace(line[i]) && !FlowSeparator(line[i]))
                            i++;
                    }

                    tokens.Add(start, i - start, c == '!' ? TokenKind.Tag : c == '&' ? TokenKind.Type : TokenKind.Link);
                    break;
                case '\'' or '"':
                    i = start;
                    if (!Quoted(line, ref i, c, false, tokens))
                        return (depth << 3) | (c == '\'' ? Single : Double);
                    break;
                case '|' or '>' when depth == 0:
                    return BlockHeader(line, start, parent, tokens);
                default:
                    // A plain scalar can include spaces, apostrophes, URL fragments and colons.
                    while (i < line.Length && !EndsPlain(line, i, depth > 0))
                        i++;
                    ReadOnlySpan<char> text = line[start..i].TrimEnd();
                    bool property = i < line.Length && line[i] == ':';
                    tokens.Add(start, text.Length, property ? TokenKind.Property : Scalar(text));
                    break;
            }

            i = Scan.SkipSpace(line, i);
        }

        return depth << 3;
    }

    private static bool Separated(ReadOnlySpan<char> line, int i) => i == line.Length || char.IsWhiteSpace(line[i]);

    private static bool Comment(ReadOnlySpan<char> line, int i) => line[i] == '#' && char.IsWhiteSpace(line[i - 1]);

    private static bool FlowSeparator(char c) => c is ',' or '[' or ']' or '{' or '}';

    private static bool EndsPlain(ReadOnlySpan<char> line, int i, bool flow)
    {
        if (line[i] == ':')
            return Separated(line, i + 1) || (flow && FlowSeparator(line[i + 1]));
        return Comment(line, i) || (flow && FlowSeparator(line[i]));
    }

    private static int BlockHeader(ReadOnlySpan<char> line, int start, int parent, TokenWriter tokens)
    {
        int i = start + 1;
        int indent = 0;
        while (i < line.Length && line[i] is '+' or '-' or >= '1' and <= '9')
        {
            if (char.IsAsciiDigit(line[i]))
                indent = line[i] - '0';
            i++;
        }

        int end = i;
        i = Scan.SkipSpace(line, end);
        if (i < line.Length && !Comment(line, i))
        {
            tokens.Add(start, line.Length - start, TokenKind.Invalid);
            return 0;
        }

        tokens.Add(start, end - start, TokenKind.Operator);
        if (i < line.Length)
            tokens.Add(i, line.Length - i, TokenKind.Comment);
        return indent == 0 ? ((parent + 1) << 3) | Pending : ((parent + indent) << 3) | Block;
    }

    private static bool Quoted(ReadOnlySpan<char> line, ref int i, char quote, bool continued, TokenWriter tokens)
    {
        int start = i;
        if (!continued)
            i++;
        int content = i;
        bool closed = false;
        while (i < line.Length)
        {
            if (IsEscape(line, i, quote))
                i = Math.Min(i + 2, line.Length);
            else if (line[i++] == quote)
            {
                closed = true;
                break;
            }
        }

        int next = Scan.SkipSpace(line, i);
        TokenKind kind = closed && next < line.Length && line[next] == ':' ? TokenKind.Property : TokenKind.String;
        for (int j = content; j < i; j++)
        {
            if (!IsEscape(line, j, quote))
                continue;
            tokens.Add(start, j - start, kind);
            int end = quote == '\'' ? j + 2 : Scan.Escape(line[..i], j);
            if (end > j + 4 && line[j + 1] == 'x')
                end = j + 4; // YAML's \x takes just two hex digits.
            tokens.Add(j, end - j, TokenKind.Escape);
            start = end;
            j = end - 1;
        }

        tokens.Add(start, i - start, kind);
        return closed;
    }

    private static bool IsEscape(ReadOnlySpan<char> line, int i, char quote) =>
        quote == '"' ? line[i] == '\\' : Scan.At(line, i, "''");

    private static TokenKind Scalar(ReadOnlySpan<char> text)
    {
        if (text is "true" or "True" or "TRUE" or "false" or "False" or "FALSE" or "null" or "Null" or "NULL" or "~")
            return TokenKind.Constant;
        if (text[0] is '+' or '-')
            text = text[1..];
        if (text is ".inf" or ".Inf" or ".INF" or ".nan" or ".NaN" or ".NAN")
            return TokenKind.Number;
        if (text.Length > 2 && text[0] == '0' && text[1] is 'x' or 'o')
        {
            foreach (char c in text[2..])
                if (text[1] == 'x' ? !char.IsAsciiHexDigit(c) : c is < '0' or > '7')
                    return TokenKind.String;
            return TokenKind.Number;
        }

        int i = 0;
        bool digits = Digits(text, ref i);
        if (i < text.Length && text[i] == '.')
        {
            i++;
            digits |= Digits(text, ref i);
        }

        if (i < text.Length && text[i] is 'e' or 'E')
        {
            i++;
            if (i < text.Length && text[i] is '+' or '-')
                i++;
            digits &= Digits(text, ref i);
        }

        return digits && i == text.Length ? TokenKind.Number : TokenKind.String;
    }

    private static bool Digits(ReadOnlySpan<char> text, ref int i)
    {
        int start = i;
        while (i < text.Length && char.IsAsciiDigit(text[i]))
            i++;
        return i > start;
    }
}
