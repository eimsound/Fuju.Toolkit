namespace Fuju.Editor;

/// <summary>JSON and JSONC: keys as properties, strings with their escapes, numbers, <c>true</c>, <c>false</c> and <c>null</c>, punctuation and comments.</summary>
internal sealed class JsonGrammar : SyntaxGrammar
{
    public static readonly JsonGrammar Instance = new();

    private const int BlockComment = 1;

    public override int Tokenize(ReadOnlySpan<char> line, int state, TokenWriter tokens)
    {
        int i = 0;
        if (state == BlockComment)
        {
            int close = line.IndexOf("*/", StringComparison.Ordinal);
            if (close < 0)
            {
                tokens.Add(0, line.Length, TokenKind.Comment);
                return BlockComment;
            }

            i = close + 2;
            tokens.Add(0, i, TokenKind.Comment);
        }

        while (i < line.Length)
        {
            char c = line[i];
            int start = i;
            if (char.IsWhiteSpace(c))
            {
                i++;
            }
            else if (c == '/' && i + 1 < line.Length && line[i + 1] == '/')
            {
                tokens.Add(i, line.Length - i, TokenKind.Comment);
                return 0;
            }
            else if (c == '/' && i + 1 < line.Length && line[i + 1] == '*')
            {
                int close = line[(i + 2)..].IndexOf("*/", StringComparison.Ordinal);
                if (close < 0)
                {
                    tokens.Add(i, line.Length - i, TokenKind.Comment);
                    return BlockComment;
                }

                i += close + 4;
                tokens.Add(start, i - start, TokenKind.Comment);
            }
            else if (c == '"')
            {
                i = String(line, i, tokens);
            }
            else if (c == '-' || Scan.StartsNumber(line, i))
            {
                i = Scan.Number(line, i + 1);
                tokens.Add(start, i - start, TokenKind.Number);
            }
            else if (char.IsAsciiLetter(c))
            {
                i = Scan.Identifier(line, i);
                ReadOnlySpan<char> word = line[start..i];
                bool constant = word is "true" or "false" or "null";
                tokens.Add(start, i - start, constant ? TokenKind.Constant : TokenKind.Invalid);
            }
            else
            {
                tokens.Add(i, 1, c is '{' or '}' or '[' or ']' or ',' or ':' ? TokenKind.Punctuation : TokenKind.Invalid);
                i++;
            }
        }

        return 0;
    }

    /// <summary>A string: a property if a colon follows it, else a value.</summary>
    private static int String(ReadOnlySpan<char> line, int start, TokenWriter tokens)
    {
        int end = start + 1;
        while (end < line.Length && line[end] != '"')
            end += line[end] == '\\' ? 2 : 1;
        end = Math.Min(line.Length, end + 1);
        int next = Scan.SkipSpace(line, end);
        TokenKind kind = next < line.Length && line[next] == ':' ? TokenKind.Property : TokenKind.String;
        int run = start;
        for (int i = start + 1; i < end - 1; i++)
        {
            if (line[i] != '\\')
                continue;
            tokens.Add(run, i - run, kind);
            int escape = Math.Min(end, Scan.Escape(line, i));
            tokens.Add(i, escape - i, TokenKind.Escape);
            run = escape;
            i = escape - 1;
        }

        tokens.Add(run, end - run, kind);
        return end;
    }
}
