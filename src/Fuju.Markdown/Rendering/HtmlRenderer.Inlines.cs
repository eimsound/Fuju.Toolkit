using System.Text;

namespace Fuju.Markdown;

internal sealed partial class HtmlRenderer
{
    // Inlines are walked with a stack of their own rather than by recursion: emphasis can nest as deep as text is long.
    private readonly Stack<(IReadOnlyList<MarkdownInline> Inlines, int Next, string Close)> _inlineStack = new();

    private partial void RenderInlines(IReadOnlyList<MarkdownInline> inlines)
    {
        int bottom = _inlineStack.Count;
        IReadOnlyList<MarkdownInline> list = inlines;
        int next = 0;
        string close = "";
        while (true)
        {
            if (next == list.Count)
            {
                _out.Append(close);
                if (_inlineStack.Count == bottom)
                    return;
                (list, next, close) = _inlineStack.Pop();
                continue;
            }

            MarkdownInline inline = list[next++];
            string? childrenClose = null;
            switch (inline)
            {
                case TextInline text:
                    WriteEscaped(text.Text);
                    break;
                case LineBreakInline lineBreak:
                    _out.Append(lineBreak.IsHard ? "<br />\n" : "\n");
                    break;
                case CodeInline code:
                    _out.Append("<code>");
                    WriteEscaped(code.Code);
                    _out.Append("</code>");
                    break;
                case HtmlInline html:
                    WriteRawHtml(html.Html);
                    break;
                case EmphasisInline:
                    _out.Append("<em>");
                    childrenClose = "</em>";
                    break;
                case StrongInline:
                    _out.Append("<strong>");
                    childrenClose = "</strong>";
                    break;
                case StrikethroughInline:
                    _out.Append("<del>");
                    childrenClose = "</del>";
                    break;
                case LinkInline link:
                    _out.Append("<a href=\"");
                    WriteHref(link.Url);
                    if (link.Title.Length > 0)
                    {
                        _out.Append("\" title=\"");
                        WriteEscaped(link.Title);
                    }

                    _out.Append("\">");
                    childrenClose = "</a>";
                    break;
                case ImageInline image:
                    _out.Append("<img src=\"");
                    WriteHref(image.Url);
                    _out.Append("\" alt=\"");
                    RenderPlain(image.Children);
                    if (image.Title.Length > 0)
                    {
                        _out.Append("\" title=\"");
                        WriteEscaped(image.Title);
                    }

                    _out.Append("\" />");
                    break;
            }

            if (childrenClose is not null)
            {
                _inlineStack.Push((list, next, close));
                list = ((ContainerInline)inline).Children;
                next = 0;
                close = childrenClose;
            }
        }
    }

    /// <summary>Renders inlines as plain text, as an image's description is in its <c>alt</c>: their text only, line breaks as spaces.</summary>
    private void RenderPlain(IReadOnlyList<MarkdownInline> inlines)
    {
        var stack = new Stack<(IReadOnlyList<MarkdownInline> Inlines, int Next)>();
        IReadOnlyList<MarkdownInline> list = inlines;
        int next = 0;
        while (true)
        {
            if (next == list.Count)
            {
                if (stack.Count == 0)
                    return;
                (list, next) = stack.Pop();
                continue;
            }

            switch (list[next++])
            {
                case TextInline text:
                    WriteEscaped(text.Text);
                    break;
                case CodeInline code:
                    WriteEscaped(code.Code);
                    break;
                case HtmlInline html:
                    WriteEscaped(html.Html);
                    break;
                case LineBreakInline:
                    _out.Append(' ');
                    break;
                case ContainerInline container:
                    stack.Push((list, next));
                    list = container.Children;
                    next = 0;
                    break;
            }
        }
    }

    /// <summary>
    /// Writes a link's destination as cmark's houdini does: characters safe in a URL as they are, <c>&amp;</c> and
    /// <c>'</c> as HTML references, everything else percent-encoded as UTF-8.
    /// </summary>
    private void WriteHref(string url)
    {
        Span<byte> bytes = stackalloc byte[4];
        for (int i = 0; i < url.Length; i++)
        {
            char c = url[i];
            if (c < 0x80 && IsHrefSafe(c))
            {
                _out.Append(c);
            }
            else if (c == '&')
            {
                _out.Append("&amp;");
            }
            else if (c == '\'')
            {
                _out.Append("&#x27;");
            }
            else
            {
                Rune rune;
                if (char.IsHighSurrogate(c) && i + 1 < url.Length && char.IsLowSurrogate(url[i + 1]))
                    rune = new Rune(c, url[++i]);
                else if (!Rune.TryCreate(c, out rune))
                    rune = Rune.ReplacementChar;
                int length = rune.EncodeToUtf8(bytes);
                foreach (byte b in bytes[..length])
                    _out.Append('%').Append("0123456789ABCDEF"[b >> 4]).Append("0123456789ABCDEF"[b & 0xF]);
            }
        }
    }

    /// <summary>Whether cmark leaves an ASCII character as it is in a destination: letters, digits and <c>-_.+!*(),%#@?=;:/$~</c>.</summary>
    private static bool IsHrefSafe(char c) =>
        char.IsAsciiLetterOrDigit(c) || c is '-' or '_' or '.' or '+' or '!' or '*' or '(' or ')' or ',' or '%' or '#' or
            '@' or '?' or '=' or ';' or ':' or '/' or '$' or '~';
}
