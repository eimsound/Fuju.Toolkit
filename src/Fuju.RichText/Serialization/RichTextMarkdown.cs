using System.Text;
using Fuju.Markdown;
using MdParagraph = Fuju.Markdown.Paragraph;

namespace Fuju.RichText;

/// <summary>
/// Rich text to and from Markdown (GitHub Flavored Markdown), for the part of it both can say: headings, paragraphs,
/// bulleted and numbered lists with their levels, bold, italic, strikethrough, underline (as inline <c>&lt;u&gt;</c>),
/// links, code (a monospaced run), line breaks and images.
/// </summary>
/// <remarks>
/// What Markdown cannot say is left out when writing: alignment, indents, spacing, fonts other than code, sizes,
/// colours, and empty paragraphs. Text written from a document of the subset reads back as the same document. Reading
/// uses Fuju.Markdown's parser; block quotes become indented paragraphs, code blocks monospaced paragraphs, tables a
/// paragraph per row with tabs between cells, and raw HTML its text.
/// </remarks>
public static class RichTextMarkdown
{
    /// <summary>The font family code is written in, and read as: the text system's monospaced family.</summary>
    public const string CodeFontFamily = "monospace";

    /// <summary>Writes a document as Markdown.</summary>
    public static string Write(RichTextDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Write(document.ToFragment());
    }

    /// <summary>Writes a fragment as Markdown.</summary>
    public static string Write(RichTextFragment fragment)
    {
        ArgumentNullException.ThrowIfNull(fragment);
        return MarkdownWriter.Write(fragment);
    }

    /// <summary>Reads Markdown as rich text.</summary>
    /// <param name="markdown">The Markdown.</param>
    /// <param name="image">
    /// Makes the object of an image from its address and description, or returns <see langword="null"/> to show the
    /// description as text (the default): reading makes no network or file access of its own.
    /// </param>
    public static RichTextFragment Read(string markdown, Func<string, string, InlineObject?>? image = null)
    {
        ArgumentNullException.ThrowIfNull(markdown);
        return new MarkdownReader(image).Read(markdown);
    }
}

/// <summary>Writes the Markdown subset.</summary>
internal static class MarkdownWriter
{
    public static string Write(RichTextFragment fragment)
    {
        List<FragmentParagraphs.Item> items = FragmentParagraphs.Read(fragment);
        int[] numbers = FragmentParagraphs.Numbers(items);
        var output = new StringBuilder();
        bool previousList = false;
        bool any = false;
        for (int i = 0; i < items.Count; i++)
        {
            FragmentParagraphs.Item item = items[i];
            ParagraphFormat format = item.Format;
            if (item.IsEmpty && format.List == ListKind.None)
                continue; // Markdown has no empty paragraph.
            bool list = format.List != ListKind.None;
            if (any)
                output.Append(list && previousList ? "\n" : "\n\n");
            any = true;
            previousList = list;

            string indent = "";
            if (list)
            {
                indent = new string(' ', 4 * Math.Max(0, format.ListLevel));
                output.Append(indent);
                string marker = format.List == ListKind.Bullet ? "- " : numbers[i].ToString(System.Globalization.CultureInfo.InvariantCulture) + ". ";
                output.Append(marker);
                indent += new string(' ', marker.Length);
            }
            else if (format.HeadingLevel > 0)
            {
                output.Append('#', Math.Clamp(format.HeadingLevel, 1, 6)).Append(' ');
            }

            WriteInlines(output, item.Pieces, indent, atLineStart: !list && format.HeadingLevel == 0);
        }

        return output.ToString();
    }

    private static void WriteInlines(StringBuilder output, List<FragmentParagraphs.Piece> pieces, string indent, bool atLineStart)
    {
        int i = 0;
        while (i < pieces.Count)
        {
            // A link's pieces go inside one [ ]( ).
            string? link = pieces[i].Format.Link;
            int end = i + 1;
            while (end < pieces.Count && pieces[end].Format.Link == link)
                end++;
            if (link is not null)
                output.Append('[');
            WriteStyled(output, pieces, i, end, indent, atLineStart && link is null);
            if (link is not null)
                output.Append("](").Append(EscapeUrl(link)).Append(')');
            atLineStart = false;
            i = end;
        }
    }

    private const int Bold = 0, Italic = 1, Strike = 2, Underline = 3;
    private static readonly string[] s_open = ["**", "*", "~~", "<u>"];
    private static readonly string[] s_close = ["**", "*", "~~", "</u>"];

    /// <summary>Writes pieces with their emphasis, opening and closing markers as a stack so that they nest.</summary>
    private static void WriteStyled(StringBuilder output, List<FragmentParagraphs.Piece> pieces, int from, int to, string indent, bool atLineStart)
    {
        var stack = new List<int>();
        for (int i = from; i < to; i++)
        {
            FragmentParagraphs.Piece piece = pieces[i];
            CharacterFormat f = piece.Format;
            if (f.Object is { } value)
            {
                CloseAll(output, stack);
                output.Append(value.ToMarkdown());
                atLineStart = false;
                continue;
            }

            bool code = f.FontFamily == RichTextMarkdown.CodeFontFamily;
            Span<bool> wanted = [f.Bold, f.Italic, f.Strikethrough, f.Underline];
            string text = piece.Text;

            // White space at the ends stays outside the markers, where emphasis can open and close.
            int lead = 0, trail = 0;
            while (lead < text.Length && text[lead] == ' ')
                lead++;
            while (trail < text.Length - lead && text[text.Length - 1 - trail] == ' ')
                trail++;
            // Close what this piece does not have, and whatever was opened after it.
            while (stack.Count > 0 && HasUnwanted(stack, wanted))
            {
                output.Append(s_close[stack[^1]]);
                stack.RemoveAt(stack.Count - 1);
            }

            WriteText(output, text.AsSpan(0, lead), indent, ref atLineStart);
            if (text.Length == lead)
                continue;
            for (int m = 0; m < 4; m++)
            {
                if (wanted[m] && !stack.Contains(m))
                {
                    output.Append(s_open[m]);
                    stack.Add(m);
                }
            }

            ReadOnlySpan<char> middle = text.AsSpan(lead, text.Length - lead - trail);
            if (code)
                WriteCode(output, middle);
            else
                WriteText(output, middle, indent, ref atLineStart);
            atLineStart = false;
            if (trail > 0)
            {
                CloseAll(output, stack);
                WriteText(output, text.AsSpan(text.Length - trail), indent, ref atLineStart);
            }
        }

        CloseAll(output, stack);
    }

    private static bool HasUnwanted(List<int> stack, ReadOnlySpan<bool> wanted)
    {
        foreach (int m in stack)
        {
            if (!wanted[m])
                return true;
        }

        return false;
    }

    private static void CloseAll(StringBuilder output, List<int> stack)
    {
        for (int k = stack.Count - 1; k >= 0; k--)
            output.Append(s_close[stack[k]]);
        stack.Clear();
    }

    private static void WriteCode(StringBuilder output, ReadOnlySpan<char> text)
    {
        // A fence of one more backtick than the longest run inside, with spaces where the code starts or ends with one.
        int longest = 0, run = 0;
        foreach (char c in text)
        {
            run = c == '`' ? run + 1 : 0;
            longest = Math.Max(longest, run);
        }

        string fence = new('`', longest + 1);
        bool pad = text.Length > 0 && (text[0] == '`' || text[^1] == '`');
        output.Append(fence);
        if (pad)
            output.Append(' ');
        foreach (char c in text)
            output.Append(c == RichTextDocument.LineBreak ? ' ' : c);
        if (pad)
            output.Append(' ');
        output.Append(fence);
    }

    /// <summary>Text with what Markdown would read as syntax escaped; a line break as a backslash at the line's end.</summary>
    private static void WriteText(StringBuilder output, ReadOnlySpan<char> text, string indent, ref bool atLineStart)
    {
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (c == RichTextDocument.LineBreak)
            {
                output.Append("\\\n").Append(indent);
                atLineStart = true;
                continue;
            }

            if (atLineStart)
            {
                // What would start a block: a heading, a list item, a quote, a thematic break.
                if (c is '#' or '-' or '+' or '>' or '=' || (c == ' ' && i == 0))
                {
                    if (c == ' ')
                    {
                        output.Append("&#32;");
                        atLineStart = false;
                        continue;
                    }

                    output.Append('\\');
                }
                else if (char.IsAsciiDigit(c))
                {
                    int j = i;
                    while (j < text.Length && char.IsAsciiDigit(text[j]))
                        j++;
                    output.Append(text[i..j]);
                    if (j < text.Length && text[j] is '.' or ')')
                        output.Append('\\');
                    i = j - 1;
                    atLineStart = false;
                    continue;
                }
            }

            atLineStart = false;
            if (c is '\\' or '*' or '_' or '~' or '`' or '[' or ']' or '<' or '>' or '!' or '&' or '|')
                output.Append('\\');
            output.Append(c);
        }
    }

    public static string EscapeText(string text)
    {
        var output = new StringBuilder(text.Length);
        bool start = false;
        WriteText(output, text, "", ref start);
        return output.ToString();
    }

    public static string EscapeUrl(string url)
    {
        if (url.AsSpan().IndexOfAny(" ()<>") < 0)
            return url;
        return "<" + url.Replace("<", "%3C").Replace(">", "%3E") + ">";
    }
}

/// <summary>Reads Fuju.Markdown's syntax tree into rich text.</summary>
internal sealed class MarkdownReader(Func<string, string, InlineObject?>? image)
{
    private readonly RichTextBuilder _builder = new();
    private bool _first = true;
    private bool _underline;

    public RichTextFragment Read(string markdown)
    {
        foreach (MarkdownBlock block in MarkdownSyntax.Parse(markdown))
            Block(block, ParagraphFormat.Default, 0);
        return _builder.ToFragment();
    }

    private void StartParagraph(ParagraphFormat format)
    {
        if (_first)
        {
            _builder.CurrentParagraph = format;
            _first = false;
        }
        else
        {
            _builder.AppendParagraph(format, CharacterFormat.Default);
        }
    }

    private void Block(MarkdownBlock block, ParagraphFormat format, int listLevel)
    {
        switch (block)
        {
            case Heading heading:
                StartParagraph(format with { HeadingLevel = Math.Clamp(heading.Level, 1, 6) });
                Inlines(heading.Inlines, CharacterFormat.Default);
                break;
            case MdParagraph paragraph:
                StartParagraph(format);
                Inlines(paragraph.Inlines, CharacterFormat.Default);
                break;
            case ListBlock list:
                foreach (MarkdownBlock child in list.Children)
                {
                    if (child is not ListItem item)
                        continue;
                    var itemFormat = format with { List = list.IsOrdered ? ListKind.Numbered : ListKind.Bullet, ListLevel = listLevel };
                    bool first = true;
                    foreach (MarkdownBlock inner in item.Children)
                    {
                        if (inner is ListBlock nested)
                        {
                            Block(nested, format, listLevel + 1);
                            continue;
                        }

                        // An item's later paragraphs are items of their own: the model's list items are paragraphs.
                        Block(inner, itemFormat, listLevel);
                        first = false;
                    }

                    if (first)
                    {
                        StartParagraph(itemFormat);
                    }
                }

                break;
            case BlockQuote quote:
                foreach (MarkdownBlock child in quote.Children)
                    Block(child, format with { StartIndent = format.StartIndent + RichTextTokens.ListIndent }, listLevel);
                break;
            case CodeBlock code:
                var mono = new CharacterFormat { FontFamily = RichTextMarkdown.CodeFontFamily };
                string text = code.Code.EndsWith('\n') ? code.Code[..^1] : code.Code;
                foreach (string line in text.Split('\n'))
                {
                    StartParagraph(format);
                    _builder.AppendText(line, mono);
                }

                break;
            case Table table:
                foreach (TableRow row in table.Rows)
                {
                    StartParagraph(format);
                    for (int c = 0; c < row.Cells.Count; c++)
                    {
                        if (c > 0)
                            _builder.AppendText("\t", CharacterFormat.Default);
                        Inlines(row.Cells[c].Inlines, row.IsHeader ? new CharacterFormat { Bold = true } : CharacterFormat.Default);
                    }
                }

                break;
            case HtmlBlock html:
                StartParagraph(format);
                _builder.AppendText(html.Html.TrimEnd('\n').Replace('\n', ' '), CharacterFormat.Default);
                break;
        }
    }

    private void Inlines(IReadOnlyList<MarkdownInline> inlines, CharacterFormat format)
    {
        foreach (MarkdownInline inline in inlines)
        {
            CharacterFormat current = _underline ? format with { Underline = true } : format;
            switch (inline)
            {
                case TextInline text:
                    _builder.AppendText(text.Text.Replace('\n', ' '), current);
                    break;
                case CodeInline code:
                    _builder.AppendText(code.Code, current with { FontFamily = RichTextMarkdown.CodeFontFamily });
                    break;
                case StrongInline strong:
                    Inlines(strong.Children, format with { Bold = true });
                    break;
                case EmphasisInline emphasis:
                    Inlines(emphasis.Children, format with { Italic = true });
                    break;
                case StrikethroughInline strike:
                    Inlines(strike.Children, format with { Strikethrough = true });
                    break;
                case LinkInline link:
                    Inlines(link.Children, format with { Link = link.Url });
                    break;
                case ImageInline picture:
                    string alt = PlainText(picture.Children);
                    if (image?.Invoke(picture.Url, alt) is { } value)
                        _builder.AppendObject(value, current);
                    else
                        _builder.AppendText(alt, current);
                    break;
                case LineBreakInline lineBreak:
                    if (lineBreak.IsHard)
                        _builder.AppendLineBreak(current);
                    else
                        _builder.AppendText(" ", current);
                    break;
                case HtmlInline html:
                    string tag = html.Html.Trim().ToLowerInvariant();
                    if (tag is "<u>" or "<ins>")
                        _underline = true;
                    else if (tag is "</u>" or "</ins>")
                        _underline = false;
                    else if (tag.StartsWith("<br", StringComparison.Ordinal))
                        _builder.AppendLineBreak(current);
                    break;
                case ContainerInline container:
                    Inlines(container.Children, format);
                    break;
            }
        }
    }

    private static string PlainText(IReadOnlyList<MarkdownInline> inlines)
    {
        var text = new StringBuilder();
        Collect(inlines, text);
        return text.ToString();

        static void Collect(IReadOnlyList<MarkdownInline> inlines, StringBuilder text)
        {
            foreach (MarkdownInline inline in inlines)
            {
                switch (inline)
                {
                    case TextInline t:
                        text.Append(t.Text);
                        break;
                    case CodeInline c:
                        text.Append(c.Code);
                        break;
                    case ContainerInline container:
                        Collect(container.Children, text);
                        break;
                }
            }
        }
    }
}
