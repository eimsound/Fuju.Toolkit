namespace Fuju.Editor;

/// <summary>
/// XML and HTML: tags, attributes and their values, comments, CDATA sections, declarations and processing
/// instructions, entities; in HTML, the content of <c>script</c> and <c>style</c> elements as JavaScript and CSS.
/// </summary>
/// <remarks>
/// The state's low four bits are where the line starts (text, a comment, inside a tag, a CDATA section, an attribute's
/// value, a declaration); the next two say whether the tag being read, or the content, is a script's or a style's; the
/// bits above the low byte are the embedded grammar's own state.
/// </remarks>
internal sealed class MarkupGrammar(bool html) : SyntaxGrammar
{
    private const int Text = 0;
    private const int Comment = 1;
    private const int InTag = 2;
    private const int CData = 3;
    private const int ValueDouble = 4;
    private const int ValueSingle = 5;
    private const int Declaration = 6;

    private const int NoEmbed = 0;
    private const int Script = 1;
    private const int Style = 2;

    private static int Pack(int mode, int embed, int sub) => mode | (embed << 4) | (sub << 8);

    public override int Tokenize(ReadOnlySpan<char> line, int state, TokenWriter tokens)
    {
        int mode = state & 0xF;
        int embed = (state >> 4) & 0x3;
        int sub = state >> 8;
        int i = 0;
        while (true)
        {
            switch (mode)
            {
                case Comment:
                    if (!Until(line, ref i, "-->", TokenKind.Comment, tokens))
                        return Pack(Comment, NoEmbed, 0);
                    mode = Text;
                    continue;
                case CData:
                    if (!Until(line, ref i, "]]>", TokenKind.String, tokens))
                        return Pack(CData, NoEmbed, 0);
                    mode = Text;
                    continue;
                case Declaration:
                    if (!Until(line, ref i, ">", TokenKind.Preprocessor, tokens))
                        return Pack(Declaration, NoEmbed, 0);
                    mode = Text;
                    continue;
                case ValueDouble or ValueSingle:
                {
                    char quote = mode == ValueDouble ? '"' : '\'';
                    int close = line[i..].IndexOf(quote);
                    if (close < 0)
                    {
                        tokens.Add(i, line.Length - i, TokenKind.String);
                        return Pack(mode, embed, 0);
                    }

                    tokens.Add(i, close + 1, TokenKind.String);
                    i += close + 1;
                    mode = InTag;
                    continue;
                }

                case InTag:
                    if (TagRest(line, ref i, ref mode, ref embed, tokens))
                        return Pack(mode, embed, 0);
                    if (embed != NoEmbed)
                        sub = 0; // The script's or style's content starts afresh.
                    continue;
            }

            // Text, or a script's or style's content.
            if (i >= line.Length)
                return Pack(Text, embed, sub);
            if (embed != NoEmbed)
            {
                string closing = embed == Script ? "</script" : "</style";
                int close = line[i..].IndexOf(closing, StringComparison.OrdinalIgnoreCase);
                int end = close < 0 ? line.Length : i + close;
                SyntaxGrammar grammar = embed == Script ? SyntaxLanguage.JavaScript.Grammar : SyntaxLanguage.Css.Grammar;
                int saved = tokens.Offset;
                tokens.Offset = saved + i;
                sub = grammar.Tokenize(line[i..end], sub, tokens);
                tokens.Offset = saved;
                if (close < 0)
                    return Pack(Text, embed, sub);
                embed = NoEmbed;
                sub = 0;
                i = end;
            }

            if (!TextUntilMarkup(line, ref i, tokens))
                return Pack(Text, NoEmbed, 0);

            // At a '<'.
            int start = i;
            if (Scan.At(line, i, "<!--"))
            {
                tokens.Add(i, 4, TokenKind.Comment);
                i += 4;
                mode = Comment;
            }
            else if (Scan.At(line, i, "<![CDATA["))
            {
                tokens.Add(i, 9, TokenKind.Preprocessor);
                i += 9;
                mode = CData;
            }
            else if (i + 1 < line.Length && line[i + 1] is '!' or '?')
            {
                mode = Declaration;
            }
            else
            {
                i++;
                if (i < line.Length && line[i] == '/')
                    i++;
                tokens.Add(start, i - start, TokenKind.Punctuation);
                int nameStart = i;
                i = Name(line, i);
                tokens.Add(nameStart, i - nameStart, TokenKind.Tag);
                ReadOnlySpan<char> name = line[nameStart..i];
                bool closing = i - start - name.Length == 2;
                embed = html && !closing
                    ? name.Equals("script", StringComparison.OrdinalIgnoreCase) ? Script
                    : name.Equals("style", StringComparison.OrdinalIgnoreCase) ? Style : NoEmbed
                    : NoEmbed;
                mode = InTag;
            }
        }
    }

    /// <summary>Text up to the next <c>&lt;</c>, with its entities; whether one was found.</summary>
    private static bool TextUntilMarkup(ReadOnlySpan<char> line, ref int i, TokenWriter tokens)
    {
        while (i < line.Length)
        {
            char c = line[i];
            if (c == '<')
                return true;
            if (c == '&')
            {
                int semicolon = line[i..].IndexOf(';');
                if (semicolon > 1 && semicolon < 12)
                {
                    tokens.Add(i, semicolon + 1, TokenKind.Escape);
                    i += semicolon + 1;
                    continue;
                }
            }

            i++;
        }

        return false;
    }

    /// <summary>
    /// Reads a tag's attributes up to its end; true if the line ends inside the tag (the mode then says where), false at
    /// the closing <c>&gt;</c> (the mode is text again).
    /// </summary>
    private static bool TagRest(ReadOnlySpan<char> line, ref int i, ref int mode, ref int embed, TokenWriter tokens)
    {
        while (i < line.Length)
        {
            char c = line[i];
            if (char.IsWhiteSpace(c))
            {
                i++;
                continue;
            }

            if (c == '>' || (c == '/' && i + 1 < line.Length && line[i + 1] == '>') || (c == '?' && i + 1 < line.Length && line[i + 1] == '>'))
            {
                int length = c == '>' ? 1 : 2;
                tokens.Add(i, length, TokenKind.Punctuation);
                i += length;
                if (length == 2)
                    embed = NoEmbed; // A self-closed script has no content.
                mode = Text;
                return false;
            }

            if (c is '"' or '\'')
            {
                int close = line[(i + 1)..].IndexOf(c);
                if (close < 0)
                {
                    tokens.Add(i, line.Length - i, TokenKind.String);
                    mode = c == '"' ? ValueDouble : ValueSingle;
                    i = line.Length;
                    return true;
                }

                tokens.Add(i, close + 2, TokenKind.String);
                i += close + 2;
                continue;
            }

            if (c == '=')
            {
                tokens.Add(i++, 1, TokenKind.Operator);
                continue;
            }

            int start = i;
            i = Name(line, i);
            if (i == start)
                i++;
            tokens.Add(start, i - start, TokenKind.Attribute);
        }

        mode = InTag;
        return true;
    }

    private static bool Until(ReadOnlySpan<char> line, ref int i, string end, TokenKind kind, TokenWriter tokens)
    {
        int close = line[i..].IndexOf(end, StringComparison.Ordinal);
        if (close < 0)
        {
            tokens.Add(i, line.Length - i, kind);
            i = line.Length;
            return false;
        }

        tokens.Add(i, close + end.Length, kind);
        i += close + end.Length;
        return true;
    }

    private static int Name(ReadOnlySpan<char> line, int i)
    {
        while (i < line.Length && (char.IsLetterOrDigit(line[i]) || line[i] is '-' or '_' or ':' or '.'))
            i++;
        return i;
    }
}
