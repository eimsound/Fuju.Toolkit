namespace Fuju.Editor;

/// <summary>Which language of the C family a <see cref="CLikeGrammar"/> reads.</summary>
internal enum CLikeDialect : byte
{
    CSharp,
    JavaScript,
    TypeScript,
}

/// <summary>
/// C#, JavaScript and TypeScript: comments, strings with their escapes, numbers, keywords, constants, types (a name that
/// starts with a capital) and functions (a name before an opening parenthesis), operators and punctuation; C#'s
/// preprocessor lines and verbatim, raw and interpolated strings; JavaScript's template literals and regular expressions.
/// </summary>
/// <remarks>
/// The state is <see cref="Normal"/>, <see cref="BlockComment"/>, <see cref="Verbatim"/> (a C# verbatim string),
/// <see cref="Template"/> (a JavaScript template literal), or <see cref="Raw"/> with the count of the raw string's
/// quotes above the low byte.
/// </remarks>
internal sealed class CLikeGrammar(CLikeDialect dialect) : SyntaxGrammar
{
    private const int Normal = 0;
    private const int BlockComment = 1;
    private const int Verbatim = 2;
    private const int Template = 3;
    private const int Raw = 4;
    private const int InterpolatedVerbatim = 5;

    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> s_csharpKeywords = Scan.Words(
        "abstract", "as", "base", "bool", "break", "byte", "case", "catch", "char", "checked", "class", "const", "continue",
        "decimal", "default", "delegate", "do", "double", "else", "enum", "event", "explicit", "extern", "finally", "fixed",
        "float", "for", "foreach", "goto", "if", "implicit", "in", "int", "interface", "internal", "is", "lock", "long",
        "namespace", "new", "object", "operator", "out", "override", "params", "private", "protected", "public", "readonly",
        "ref", "return", "sbyte", "sealed", "short", "sizeof", "stackalloc", "static", "string", "struct", "switch", "this",
        "throw", "try", "typeof", "uint", "ulong", "unchecked", "unsafe", "ushort", "using", "virtual", "void", "volatile",
        "while", "add", "and", "async", "await", "dynamic", "file", "get", "global", "init", "nameof", "nint", "not", "nuint",
        "or", "partial", "record", "remove", "required", "scoped", "set", "unmanaged", "value", "var", "when", "where", "with",
        "yield", "field", "notnull", "from", "select", "orderby", "ascending", "descending", "group", "into", "join", "let",
        "on", "equals", "by");

    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> s_javaScriptKeywords = Scan.Words(
        "break", "case", "catch", "class", "const", "continue", "debugger", "default", "delete", "do", "else", "export",
        "extends", "finally", "for", "function", "if", "import", "in", "instanceof", "let", "new", "return", "super", "switch",
        "this", "throw", "try", "typeof", "var", "void", "while", "with", "yield", "async", "await", "of", "static", "get",
        "set", "from", "as");

    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> s_typeScriptKeywords = Scan.Words(
        "interface", "type", "enum", "implements", "declare", "readonly", "private", "protected", "public", "abstract",
        "namespace", "module", "keyof", "infer", "is", "asserts", "satisfies", "override", "unique", "any", "unknown", "never",
        "string", "number", "boolean", "symbol", "bigint", "object");

    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> s_csharpConstants = Scan.Words("true", "false", "null");

    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> s_javaScriptConstants =
        Scan.Words("true", "false", "null", "undefined", "NaN", "Infinity");

    /// <summary>Words after which a slash starts a regular expression rather than dividing.</summary>
    private static readonly HashSet<string>.AlternateLookup<ReadOnlySpan<char>> s_beforeRegex =
        Scan.Words("return", "typeof", "case", "do", "else", "in", "of", "new", "delete", "void", "throw", "yield", "await");

    private bool IsCSharp => dialect == CLikeDialect.CSharp;

    public override int Tokenize(ReadOnlySpan<char> line, int state, TokenWriter tokens)
    {
        int i = 0;
        switch (state & 0xFF)
        {
            case BlockComment:
                i = EndOfBlockComment(line, 0, tokens, out bool closed);
                if (!closed)
                    return BlockComment;
                break;
            case Verbatim or InterpolatedVerbatim:
                i = VerbatimString(line, 0, tokens, (state & 0xFF) == InterpolatedVerbatim, out bool ended);
                if (!ended)
                    return state;
                break;
            case Raw:
            {
                int quotes = state >> 8;
                int close = FindQuotes(line, 0, quotes);
                if (close < 0)
                {
                    tokens.Add(0, line.Length, TokenKind.String);
                    return state;
                }

                i = close + quotes;
                tokens.Add(0, i, TokenKind.String);
                break;
            }

            case Template:
                i = TemplateLiteral(line, 0, tokens, out bool done);
                if (!done)
                    return Template;
                break;
        }

        if (IsCSharp && i == 0)
        {
            int first = Scan.SkipSpace(line, 0);
            if (first < line.Length && line[first] == '#')
            {
                int comment = line[first..].IndexOf("//", StringComparison.Ordinal);
                int end = comment < 0 ? line.Length : first + comment;
                tokens.Add(first, end - first, TokenKind.Preprocessor);
                if (comment >= 0)
                    tokens.Add(end, line.Length - end, TokenKind.Comment);
                return Normal;
            }
        }

        return Code(line, i, line.Length, tokens);
    }

    /// <summary>Tokenizes code from <paramref name="i"/> to <paramref name="end"/>; returns the state the line ends in.</summary>
    private int Code(ReadOnlySpan<char> line, int i, int end, TokenWriter tokens)
    {
        bool regexAllowed = true; // At the start of an expression, a slash starts a regular expression.
        while (i < end)
        {
            char c = line[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            int start = i;
            if (c == '/' && i + 1 < end && line[i + 1] == '/')
            {
                tokens.Add(i, end - i, TokenKind.Comment);
                return Normal;
            }

            if (c == '/' && i + 1 < end && line[i + 1] == '*')
            {
                tokens.Add(i, 2, TokenKind.Comment);
                i = EndOfBlockComment(line, i + 2, tokens, out bool closed);
                if (!closed)
                    return BlockComment;
                continue;
            }

            if (IsCSharp && (c is '"' || (c is '@' or '$' && i + 1 < end && line[i + 1] is '"' or '@' or '$')))
            {
                int afterPrefix = i;
                bool verbatim = false, interpolated = false;
                while (afterPrefix < end && line[afterPrefix] is '@' or '$')
                {
                    verbatim |= line[afterPrefix] == '@';
                    interpolated |= line[afterPrefix] == '$';
                    afterPrefix++;
                }

                if (afterPrefix < end && line[afterPrefix] == '"')
                {
                    int quotes = CountQuotes(line, afterPrefix);
                    if (quotes >= 3)
                    {
                        int close = FindQuotes(line, afterPrefix + quotes, quotes);
                        if (close < 0)
                        {
                            tokens.Add(i, end - i, TokenKind.String);
                            return Raw | (quotes << 8);
                        }

                        tokens.Add(i, close + quotes - i, TokenKind.String);
                        i = close + quotes;
                        regexAllowed = false;
                        continue;
                    }

                    if (verbatim)
                    {
                        tokens.Add(i, afterPrefix + 1 - i, TokenKind.String);
                        i = VerbatimString(line, afterPrefix + 1, tokens, interpolated, out bool ended);
                        if (!ended)
                            return interpolated ? InterpolatedVerbatim : Verbatim;
                        regexAllowed = false;
                        continue;
                    }

                    tokens.Add(i, afterPrefix - i, TokenKind.String);
                    i = QuotedString(line, afterPrefix, '"', tokens, interpolated);
                    regexAllowed = false;
                    continue;
                }
            }

            if (c is '"' or '\'')
            {
                i = QuotedString(line, i, c, tokens, false);
                regexAllowed = false;
                continue;
            }

            if (c == '`' && !IsCSharp)
            {
                tokens.Add(i, 1, TokenKind.String);
                i = TemplateLiteral(line, i + 1, tokens, out bool done);
                if (!done)
                    return Template;
                regexAllowed = false;
                continue;
            }

            if (c == '/' && !IsCSharp && regexAllowed && RegexEnd(line, i, end) is int regexEnd and > 0)
            {
                tokens.Add(i, regexEnd - i, TokenKind.Regex);
                i = regexEnd;
                regexAllowed = false;
                continue;
            }

            if (Scan.StartsNumber(line, i))
            {
                i = Scan.Number(line, i);
                tokens.Add(start, i - start, TokenKind.Number);
                regexAllowed = false;
                continue;
            }

            if (Scan.IsIdentifierStart(c) || (c == '@' && IsCSharp && i + 1 < end && Scan.IsIdentifierStart(line[i + 1])))
            {
                i = Scan.Identifier(line, c == '@' ? i + 1 : i);
                ReadOnlySpan<char> word = line[start..i];
                TokenKind kind = Classify(word, line, i, c == '@');
                tokens.Add(start, i - start, kind);
                regexAllowed = kind == TokenKind.Keyword && s_beforeRegex.Contains(word);
                continue;
            }

            if (Scan.IsOperator(c))
            {
                tokens.Add(i, 1, TokenKind.Operator);
                i++;
                regexAllowed = true;
                continue;
            }

            if (Scan.IsPunctuation(c))
            {
                tokens.Add(i, 1, TokenKind.Punctuation);
                i++;
                regexAllowed = c is not (')' or ']' or '}');
                continue;
            }

            i++;
            regexAllowed = true;
        }

        return Normal;
    }

    private TokenKind Classify(ReadOnlySpan<char> word, ReadOnlySpan<char> line, int after, bool escaped)
    {
        if (!escaped)
        {
            switch (dialect)
            {
                case CLikeDialect.CSharp:
                    if (s_csharpConstants.Contains(word))
                        return TokenKind.Constant;
                    if (s_csharpKeywords.Contains(word))
                        return TokenKind.Keyword;
                    break;
                default:
                    if (s_javaScriptConstants.Contains(word))
                        return TokenKind.Constant;
                    if (s_javaScriptKeywords.Contains(word) || (dialect == CLikeDialect.TypeScript && s_typeScriptKeywords.Contains(word)))
                        return TokenKind.Keyword;
                    break;
            }
        }

        int next = Scan.SkipSpace(line, after);
        if (next < line.Length && line[next] == '(')
            return TokenKind.Function;
        return char.IsUpper(word[0]) ? TokenKind.Type : TokenKind.Text;
    }

    private static int EndOfBlockComment(ReadOnlySpan<char> line, int i, TokenWriter tokens, out bool closed)
    {
        int close = line[i..].IndexOf("*/", StringComparison.Ordinal);
        closed = close >= 0;
        int end = closed ? i + close + 2 : line.Length;
        tokens.Add(i, end - i, TokenKind.Comment);
        return end;
    }

    /// <summary>A string between quotes, with backslash escapes and, if interpolated, holes of code; it ends at the line's end if not closed.</summary>
    private int QuotedString(ReadOnlySpan<char> line, int i, char quote, TokenWriter tokens, bool interpolated)
    {
        int run = i;
        i++;
        while (i < line.Length)
        {
            char c = line[i];
            if (c == quote)
            {
                i++;
                tokens.Add(run, i - run, TokenKind.String);
                return i;
            }

            if (c == '\\')
            {
                tokens.Add(run, i - run, TokenKind.String);
                int end = Scan.Escape(line, i);
                tokens.Add(i, end - i, TokenKind.Escape);
                i = run = end;
                continue;
            }

            if (interpolated && c == '{')
            {
                if (i + 1 < line.Length && line[i + 1] == '{')
                {
                    i += 2;
                    continue;
                }

                tokens.Add(run, i - run, TokenKind.String);
                i = run = Hole(line, i, tokens);
                continue;
            }

            i++;
        }

        tokens.Add(run, i - run, TokenKind.String);
        return i;
    }

    /// <summary>A C# verbatim string's rest: doubled quotes escape a quote; it may go on over several lines.</summary>
    private int VerbatimString(ReadOnlySpan<char> line, int i, TokenWriter tokens, bool interpolated, out bool ended)
    {
        int run = i;
        while (i < line.Length)
        {
            char c = line[i];
            if (c == '"')
            {
                if (i + 1 < line.Length && line[i + 1] == '"')
                {
                    tokens.Add(run, i - run, TokenKind.String);
                    tokens.Add(i, 2, TokenKind.Escape);
                    i = run = i + 2;
                    continue;
                }

                tokens.Add(run, i + 1 - run, TokenKind.String);
                ended = true;
                return i + 1;
            }

            if (interpolated && c == '{' && !(i + 1 < line.Length && line[i + 1] == '{'))
            {
                tokens.Add(run, i - run, TokenKind.String);
                i = run = Hole(line, i, tokens);
                continue;
            }

            i++;
        }

        tokens.Add(run, i - run, TokenKind.String);
        ended = false;
        return i;
    }

    /// <summary>A JavaScript template literal's rest, with its <c>${...}</c> holes; it may go on over several lines.</summary>
    private int TemplateLiteral(ReadOnlySpan<char> line, int i, TokenWriter tokens, out bool done)
    {
        int run = i;
        while (i < line.Length)
        {
            char c = line[i];
            if (c == '`')
            {
                tokens.Add(run, i + 1 - run, TokenKind.String);
                done = true;
                return i + 1;
            }

            if (c == '\\')
            {
                tokens.Add(run, i - run, TokenKind.String);
                int end = Scan.Escape(line, i);
                tokens.Add(i, end - i, TokenKind.Escape);
                i = run = end;
                continue;
            }

            if (c == '$' && i + 1 < line.Length && line[i + 1] == '{')
            {
                tokens.Add(run, i - run, TokenKind.String);
                tokens.Add(i, 1, TokenKind.Punctuation);
                i = run = Hole(line, i + 1, tokens);
                continue;
            }

            i++;
        }

        tokens.Add(run, i - run, TokenKind.String);
        done = false;
        return i;
    }

    /// <summary>A hole of code in a string, from its opening brace to the matching closing one (or the line's end).</summary>
    private int Hole(ReadOnlySpan<char> line, int open, TokenWriter tokens)
    {
        int depth = 0;
        int i = open;
        for (; i < line.Length; i++)
        {
            char c = line[i];
            if (c == '{')
            {
                depth++;
            }
            else if (c == '}' && --depth == 0)
            {
                break;
            }
            else if (c is '"' or '\'' or '`')
            {
                int close = line[(i + 1)..].IndexOf(c);
                if (close < 0)
                    break;
                i += close + 1;
            }
        }

        tokens.Add(open, 1, TokenKind.Punctuation);
        Code(line, open + 1, i, tokens);
        if (i < line.Length)
        {
            tokens.Add(i, 1, TokenKind.Punctuation);
            i++;
        }

        return i;
    }

    /// <summary>The end of a regular expression literal starting at a slash, with its flags; 0 if the line has no closing slash.</summary>
    private static int RegexEnd(ReadOnlySpan<char> line, int i, int end)
    {
        bool inClass = false;
        for (int k = i + 1; k < end; k++)
        {
            char c = line[k];
            if (c == '\\')
            {
                k++;
                continue;
            }

            if (c == '[')
                inClass = true;
            else if (c == ']')
                inClass = false;
            else if (c == '/' && !inClass)
            {
                if (k == i + 1)
                    return 0; // "//" is a comment, handled before.
                k++;
                while (k < end && char.IsAsciiLetter(line[k]))
                    k++;
                return k;
            }
        }

        return 0;
    }

    private static int CountQuotes(ReadOnlySpan<char> line, int i)
    {
        int n = 0;
        while (i + n < line.Length && line[i + n] == '"')
            n++;
        return n;
    }

    /// <summary>Where a run of at least <paramref name="quotes"/> quotes starts, from <paramref name="i"/>; -1 if none.</summary>
    private static int FindQuotes(ReadOnlySpan<char> line, int i, int quotes)
    {
        while (i < line.Length)
        {
            int at = line[i..].IndexOf('"');
            if (at < 0)
                return -1;
            at += i;
            int n = CountQuotes(line, at);
            if (n >= quotes)
                return at + n - quotes;
            i = at + n;
        }

        return -1;
    }
}
