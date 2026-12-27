namespace Fuju.Editor;

/// <summary>YAML mappings, sequences, node properties and scalars, one document of a stream at a time.</summary>
internal sealed class YamlGrammar : SyntaxGrammar
{
    public static readonly YamlGrammar Instance = new();

    // A flow collection keeps its enclosing block's indentation throughout. Keep common states small
    // enough for Markdown's fenced code, which saves only the low 16 bits of the embedded state.
    private const int Normal = 0, Single = 1, Double = 2, Pending = 3, Block = 4, Plain = 5, Node = 6, StringTag = 7;

    private static int State(int mode, int minimum, int depth = 0) =>
        depth < 64 && minimum < 64
            ? mode | (depth << 3) | (minimum << 9)
            : int.MinValue | mode | (Math.Min(depth, 0x3FFF) << 3) | (Math.Min(minimum, 0x3FFF) << 17);

    public override int Tokenize(ReadOnlySpan<char> line, int state, TokenWriter tokens)
    {
        int mode = state & 7;
        int depth = (state >> 3) & (state < 0 ? 0x3FFF : 63);
        int minimum = (state & int.MaxValue) >> (state < 0 ? 17 : 9);
        // A tab after the indentation is part of a block's text.
        int i = line.IndexOfAnyExcept(' ');
        if (i < 0)
            return state;

        if (i == 0 && (Scan.At(line, 0, "---") || Scan.At(line, 0, "...")) && Separated(line, 3))
        {
            tokens.Add(0, 3, TokenKind.Preprocessor);
            mode = depth = minimum = 0;
            i = 3;
        }
        else if (mode is Pending or Block && i >= minimum)
        {
            tokens.Add(0, line.Length, TokenKind.String);
            return mode == Pending ? State(Block, i) : state;
        }
        else if (i < minimum)
        {
            // A sibling starts a new node even if the previous quote or collection is still open.
            // A collection's closing delimiter can line up with the enclosing key.
            if (depth == 0 || line[i] is not (']' or '}' or '#'))
                depth = minimum = 0;
            mode = Normal;
        }

        if (mode is Single or Double)
        {
            i = 0;
            if (!Quoted(line, ref i, mode == Single ? '\'' : '"', true, tokens))
                return state;
            mode = Normal;
        }
        else if (mode == Plain)
        {
            // Indicators such as an apostrophe or '>' are text after the first line of a plain scalar.
            i = Scan.SkipSpace(line, i);
            if (i == line.Length)
                return state;
            if (line[i] != '#' && !(depth > 0 && FlowSeparator(line[i])))
            {
                int end = PlainEnd(line, i, depth > 0);
                if (end == line.Length || line[end] != ':')
                {
                    tokens.Add(i, line[i..end].TrimEnd().Length, TokenKind.String);
                    if (end == line.Length)
                        return state;
                    i = end;
                }
            }
            mode = Normal;
        }

        // In "- key: |" the key's column sets the parent indentation. In "- |" the dash's does.
        i = Scan.SkipSpace(line, i);
        int key = i;
        while (i < line.Length)
        {
            int start = i;
            char c = line[i++];
            switch (c)
            {
                case '#':
                    tokens.Add(start, line.Length - start, TokenKind.Comment);
                    i = line.Length;
                    break;
                case '%' when start == 0:
                    while (i < line.Length && !Comment(line, i))
                        i++;
                    tokens.Add(start, line[..i].TrimEnd().Length, TokenKind.Preprocessor);
                    break;
                case '[' or '{':
                    mode = Normal;
                    depth++;
                    tokens.Add(start, 1, TokenKind.Punctuation);
                    break;
                case ']' or '}':
                    mode = Normal;
                    depth = Math.Max(0, depth - 1);
                    tokens.Add(start, 1, TokenKind.Punctuation);
                    break;
                case ',' when depth > 0:
                    mode = Normal;
                    tokens.Add(start, 1, TokenKind.Punctuation);
                    break;
                case '-' or '?' when Separated(line, i):
                    if (depth == 0)
                        minimum = start + 1;
                    key = Scan.SkipSpace(line, i);
                    mode = Node;
                    tokens.Add(start, 1, TokenKind.Punctuation);
                    break;
                case ':' when depth > 0 || Separated(line, i):
                    if (depth == 0)
                        minimum = key + 1;
                    mode = Node;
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

                    if (c == '!')
                        mode = line[start..i] is "!!str" or "!<tag:yaml.org,2002:str>" ? StringTag : Node;
                    else if (c == '*')
                        mode = Normal;
                    tokens.Add(start, i - start, c == '!' ? TokenKind.Tag : c == '&' ? TokenKind.Type : TokenKind.Link);
                    break;
                case '\'' or '"':
                    i = start;
                    if (!Quoted(line, ref i, c, false, tokens))
                        return State(c == '\'' ? Single : Double, minimum, depth);
                    mode = Normal;
                    break;
                case '|' or '>' when depth == 0:
                    // The document root has a parent indentation of -1, so its content can start at column zero.
                    return BlockHeader(line, start, minimum - 1, tokens);
                default:
                    // A plain scalar can include spaces, apostrophes, URL fragments and colons.
                    i = PlainEnd(line, start, depth > 0);
                    ReadOnlySpan<char> text = line[start..i].TrimEnd();
                    bool property = i < line.Length && line[i] == ':';
                    tokens.Add(start, text.Length, property ? TokenKind.Property : mode == StringTag ? TokenKind.String : Scalar(text));
                    mode = i == line.Length ? Plain : Normal;
                    break;
            }

            i = Scan.SkipSpace(line, i);
        }

        return depth == 0 && mode == Normal ? 0 : State(mode, minimum, depth);
    }

    private static int PlainEnd(ReadOnlySpan<char> line, int start, bool flow)
    {
        int i = start + 1;
        while (i < line.Length && !EndsPlain(line, i, flow))
            i++;
        return i;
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
        return indent == 0 ? State(Pending, parent + 1) : State(Block, parent + indent);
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
            int end = EscapeEnd(line[..i], j);
            tokens.Add(j, end - j, TokenKind.Escape);
            start = end;
            j = end - 1;
        }

        tokens.Add(start, i - start, kind);
        return closed;
    }

    private static bool IsEscape(ReadOnlySpan<char> line, int i, char quote) =>
        quote == '"' ? line[i] == '\\' : Scan.At(line, i, "''");

    private static int EscapeEnd(ReadOnlySpan<char> line, int i)
    {
        if (++i == line.Length)
            return i;
        int digits = line[i++] switch { 'x' => 2, 'u' => 4, 'U' => 8, _ => 0 };
        while (digits-- > 0 && i < line.Length && char.IsAsciiHexDigit(line[i]))
            i++;
        return i;
    }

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
