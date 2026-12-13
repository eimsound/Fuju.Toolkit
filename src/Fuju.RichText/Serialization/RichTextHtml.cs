using System.Globalization;
using System.Net;
using System.Text;

namespace Fuju.RichText;

/// <summary>
/// Rich text to HTML, and from a safe subset of HTML: what a rich text editor pastes from a web page or another editor.
/// </summary>
/// <remarks>
/// <para>
/// Writing gives paragraphs (<c>p</c>, <c>h1</c> to <c>h6</c>, <c>ul</c> and <c>ol</c> with their items nested by
/// level) with their alignment, indents and spacing as inline styles, and runs as <c>strong</c>, <c>em</c>, <c>u</c>,
/// <c>s</c>, <c>a</c> and <c>span</c> with the font, size and colours as inline styles. Text is escaped.
/// </para>
/// <para>
/// Reading keeps only text and formatting: the elements above and their usual synonyms (<c>b</c>, <c>i</c>,
/// <c>ins</c>, <c>del</c>, <c>strike</c>, <c>font</c>, <c>div</c>, <c>blockquote</c>, <c>pre</c>, <c>code</c>,
/// <c>br</c>), the style properties above, and links whose address is <c>http</c>, <c>https</c> or <c>mailto</c>.
/// Scripts, styles, frames, forms, embedded objects and their content are dropped, as are event handlers and every
/// other attribute; other elements give their text. Images become objects only through the reader's image function.
/// </para>
/// </remarks>
public static class RichTextHtml
{
    /// <summary>Writes a document as an HTML fragment (no <c>html</c> or <c>body</c> element).</summary>
    public static string Write(RichTextDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Write(document.ToFragment());
    }

    /// <summary>Writes a fragment as an HTML fragment.</summary>
    public static string Write(RichTextFragment fragment)
    {
        ArgumentNullException.ThrowIfNull(fragment);
        return HtmlWriter.Write(fragment);
    }

    /// <summary>Reads HTML, keeping only its text and formatting (see the remarks).</summary>
    /// <param name="html">The HTML: a document or a fragment.</param>
    /// <param name="image">
    /// Makes the object of an image from its address and description, or returns <see langword="null"/> to show the
    /// description as text (the default): reading makes no network or file access of its own.
    /// </param>
    public static RichTextFragment Read(string html, Func<string, string, InlineObject?>? image = null)
    {
        ArgumentNullException.ThrowIfNull(html);
        return new HtmlReader(image).Read(Fragment(html));
    }

    // Browsers and Word put a whole document on the clipboard with the copied part between these comments (CF_HTML,
    // https://learn.microsoft.com/windows/win32/dataxchg/html-clipboard-format); head, meta and style are dropped by the reader.
    private static string Fragment(string html)
    {
        const string start = "<!--StartFragment-->", end = "<!--EndFragment-->";
        int a = html.IndexOf(start, StringComparison.OrdinalIgnoreCase);
        if (a < 0)
            return html;
        a += start.Length;
        int b = html.IndexOf(end, a, StringComparison.OrdinalIgnoreCase);
        return b < 0 ? html[a..] : html[a..b];
    }
}

/// <summary>Writes HTML.</summary>
internal static class HtmlWriter
{
    public static string Write(RichTextFragment fragment)
    {
        List<FragmentParagraphs.Item> items = FragmentParagraphs.Read(fragment);
        var output = new StringBuilder();
        var lists = new List<ListKind>(); // The open lists, by level.
        foreach (FragmentParagraphs.Item item in items)
        {
            ParagraphFormat format = item.Format;
            int depth = format.List == ListKind.None ? 0 : Math.Clamp(format.ListLevel, 0, 15) + 1;
            while (lists.Count > depth || (lists.Count == depth && depth > 0 && lists[^1] != format.List))
            {
                output.Append(lists[^1] == ListKind.Bullet ? "</ul>" : "</ol>");
                lists.RemoveAt(lists.Count - 1);
            }

            while (lists.Count < depth)
            {
                output.Append(format.List == ListKind.Bullet ? "<ul>" : "<ol>");
                lists.Add(format.List);
            }

            string tag = depth > 0 ? "li" : format.HeadingLevel > 0 ? "h" + Math.Clamp(format.HeadingLevel, 1, 6).ToString(CultureInfo.InvariantCulture) : "p";
            output.Append('<').Append(tag);
            string style = ParagraphStyle(format);
            if (style.Length > 0)
                output.Append(" style=\"").Append(style).Append('"');
            if (format.Direction != TextDirection.Auto)
                output.Append(" dir=\"").Append(format.Direction == TextDirection.RightToLeft ? "rtl" : "ltr").Append('"');
            output.Append('>');
            if (item.IsEmpty)
                output.Append("<br>");
            foreach (FragmentParagraphs.Piece piece in item.Pieces)
                WritePiece(output, piece);
            output.Append("</").Append(tag).Append('>');
        }

        for (int i = lists.Count - 1; i >= 0; i--)
            output.Append(lists[i] == ListKind.Bullet ? "</ul>" : "</ol>");
        return output.ToString();
    }

    private static string ParagraphStyle(ParagraphFormat f)
    {
        var style = new StringBuilder();
        if (f.Alignment != ParagraphAlignment.Start)
            style.Append("text-align:").Append(f.Alignment switch { ParagraphAlignment.Center => "center", ParagraphAlignment.End => "end", _ => "justify" }).Append(';');
        if (f.StartIndent != 0)
            style.Append("margin-inline-start:").Append(Px(f.StartIndent)).Append(';');
        if (f.EndIndent != 0)
            style.Append("margin-inline-end:").Append(Px(f.EndIndent)).Append(';');
        if (f.SpaceBefore != 0)
            style.Append("margin-top:").Append(Px(f.SpaceBefore)).Append(';');
        if (f.SpaceAfter != 0)
            style.Append("margin-bottom:").Append(Px(f.SpaceAfter)).Append(';');
        if (f.LineSpacing != 1)
            style.Append("line-height:").Append(f.LineSpacing.ToString(CultureInfo.InvariantCulture)).Append(';');
        return style.ToString();
    }

    private static string Px(float value) => value.ToString(CultureInfo.InvariantCulture) + "px";

    private static void WritePiece(StringBuilder output, FragmentParagraphs.Piece piece)
    {
        CharacterFormat f = piece.Format;
        if (f.Object is { } value)
        {
            output.Append(value.ToHtml());
            return;
        }

        var closers = new Stack<string>();
        if (f.Link is { } link)
        {
            output.Append("<a href=\"").Append(Escape(link, attribute: true)).Append("\">");
            closers.Push("</a>");
        }

        var style = new StringBuilder();
        if (f.FontFamily is { } family)
            style.Append("font-family:").Append(Escape(family.Contains(' ') ? $"'{family}'" : family, attribute: true)).Append(';');
        if (f.FontSize > 0)
            style.Append("font-size:").Append(Px(f.FontSize)).Append(';');
        if (f.Foreground is { } color)
            style.Append("color:").Append(Hex(color)).Append(';');
        if (f.Background is { } background)
            style.Append("background-color:").Append(Hex(background)).Append(';');
        if (style.Length > 0)
        {
            output.Append("<span style=\"").Append(style).Append("\">");
            closers.Push("</span>");
        }

        Open(f.Bold, "strong");
        Open(f.Italic, "em");
        Open(f.Underline, "u");
        Open(f.Strikethrough, "s");
        foreach (char c in piece.Text)
        {
            if (c == RichTextDocument.LineBreak)
                output.Append("<br>");
            else
                EscapeChar(output, c, attribute: false);
        }

        while (closers.Count > 0)
            output.Append(closers.Pop());

        void Open(bool on, string tag)
        {
            if (!on)
                return;
            output.Append('<').Append(tag).Append('>');
            closers.Push("</" + tag + ">");
        }
    }

    private static string Hex(Color color) => color.A == 255
        ? $"#{color.R:x2}{color.G:x2}{color.B:x2}"
        : $"rgba({color.R},{color.G},{color.B},{(color.A / 255f).ToString("0.###", CultureInfo.InvariantCulture)})";

    internal static string Escape(string text, bool attribute)
    {
        var output = new StringBuilder(text.Length);
        foreach (char c in text)
            EscapeChar(output, c, attribute);
        return output.ToString();
    }

    private static void EscapeChar(StringBuilder output, char c, bool attribute)
    {
        switch (c)
        {
            case '&': output.Append("&amp;"); break;
            case '<': output.Append("&lt;"); break;
            case '>': output.Append("&gt;"); break;
            case '"' when attribute: output.Append("&quot;"); break;
            case '\u00A0': output.Append("&nbsp;"); break;
            default: output.Append(c); break;
        }
    }
}

/// <summary>Reads the safe subset of HTML: a tokenizer of tags and text, and a stack of the formats open.</summary>
internal sealed class HtmlReader(Func<string, string, InlineObject?>? image)
{
    private static readonly HashSet<string> s_dropped = ["script", "style", "head", "title", "template", "iframe", "object", "embed",
        "noscript", "svg", "math", "textarea", "select", "button", "frameset", "frame", "applet", "canvas", "audio", "video", "form"];

    private static readonly HashSet<string> s_void = ["br", "img", "hr", "meta", "link", "input", "col", "area", "base", "wbr", "source", "param", "track"];

    private readonly RichTextBuilder _builder = new();
    private readonly List<OpenElement> _stack = [];
    private bool _started;
    private bool _pendingParagraph;
    private bool _space; // White space seen and not yet written.
    private CharacterFormat? _spaceFormat; // The format of the text the white space followed: the space belongs to it, as in CSS.
    private int _pre;

    private CharacterFormat Format => _stack.Count > 0 ? _stack[^1].Format : CharacterFormat.Default;

    private ParagraphFormat Paragraph => _stack.Count > 0 ? _stack[^1].Paragraph : ParagraphFormat.Default;

    public RichTextFragment Read(string html)
    {
        int i = 0;
        int textStart = 0;
        while (i < html.Length)
        {
            if (html[i] != '<')
            {
                i++;
                continue;
            }

            Text(html.AsSpan(textStart, i - textStart));
            if (html.AsSpan(i).StartsWith("<!--", StringComparison.Ordinal))
            {
                int close = html.IndexOf("-->", i + 4, StringComparison.Ordinal);
                i = close < 0 ? html.Length : close + 3;
                textStart = i;
                continue;
            }

            int end = TagEnd(html, i);
            if (end < 0)
            {
                // A lone '<' is text.
                textStart = i;
                i++;
                continue;
            }

            ReadOnlySpan<char> tag = html.AsSpan(i + 1, end - i - 1);
            i = end + 1;
            textStart = i;
            if (tag.IsEmpty || tag[0] == '!' || tag[0] == '?')
                continue;
            bool closing = tag[0] == '/';
            if (closing)
                tag = tag[1..];
            int nameEnd = 0;
            while (nameEnd < tag.Length && (char.IsAsciiLetterOrDigit(tag[nameEnd]) || tag[nameEnd] == '-'))
                nameEnd++;
            string name = tag[..nameEnd].ToString().ToLowerInvariant();
            if (name.Length == 0)
                continue;
            if (!closing && s_dropped.Contains(name))
            {
                // Skip to the element's end, content and all.
                int close = html.IndexOf("</" + name, i, StringComparison.OrdinalIgnoreCase);
                if (close < 0)
                    i = html.Length;
                else
                {
                    int after = html.IndexOf('>', close);
                    i = after < 0 ? html.Length : after + 1;
                }

                textStart = i;
                continue;
            }

            if (closing)
                Close(name);
            else
                Open(name, tag[nameEnd..], selfClosing: tag.Length > 0 && tag[^1] == '/');
        }

        Text(html.AsSpan(textStart));
        return _builder.ToFragment();
    }

    /// <summary>The index of the '&gt;' that ends a tag starting at an index, skipping quoted attribute values.</summary>
    private static int TagEnd(string html, int start)
    {
        if (start + 1 >= html.Length || !(char.IsAsciiLetter(html[start + 1]) || html[start + 1] is '/' or '!' or '?'))
            return -1;
        char quote = '\0';
        for (int i = start + 1; i < html.Length; i++)
        {
            char c = html[i];
            if (quote != '\0')
            {
                if (c == quote)
                    quote = '\0';
            }
            else if (c is '"' or '\'')
                quote = c;
            else if (c == '>')
                return i;
        }

        return -1;
    }

    private void Open(string name, ReadOnlySpan<char> attributes, bool selfClosing)
    {
        CharacterFormat format = Format;
        ParagraphFormat paragraph = Paragraph;
        int level = _stack.Count > 0 ? _stack[^1].ListLevel : -1;
        ListKind list = _stack.Count > 0 ? _stack[^1].List : ListKind.None;
        bool block = false;
        switch (name)
        {
            case "br":
                if (_started && !_pendingParagraph)
                    _builder.AppendLineBreak(format);
                _space = false;
                return;
            case "img":
                string src = Attribute(attributes, "src") ?? "";
                string alt = Attribute(attributes, "alt") ?? "";
                StartIfNeeded();
                if (image?.Invoke(src, alt) is { } value)
                    _builder.AppendObject(value, format);
                else if (alt.Length > 0)
                    _builder.AppendText(alt, format);
                return;
            case "b" or "strong":
                format = format with { Bold = true };
                break;
            case "i" or "em" or "cite" or "dfn":
                format = format with { Italic = true };
                break;
            case "u" or "ins":
                format = format with { Underline = true };
                break;
            case "s" or "strike" or "del":
                format = format with { Strikethrough = true };
                break;
            case "code" or "kbd" or "samp" or "tt":
                format = format with { FontFamily = RichTextMarkdown.CodeFontFamily };
                break;
            case "a":
                if (SafeLink(Attribute(attributes, "href")) is { } href)
                    format = format with { Link = href };
                break;
            case "font":
                if (Attribute(attributes, "color") is { } fontColor && ParseColor(fontColor) is { } c)
                    format = format with { Foreground = c };
                if (Attribute(attributes, "face") is { } face)
                    format = format with { FontFamily = FirstFamily(face) };
                break;
            case "p" or "div" or "section" or "article" or "header" or "footer" or "main" or "nav" or "aside" or "figure" or "address":
                block = true;
                break;
            case "h1" or "h2" or "h3" or "h4" or "h5" or "h6":
                block = true;
                paragraph = paragraph with { HeadingLevel = name[1] - '0' };
                break;
            case "ul" or "ol":
                level++;
                list = name == "ul" ? ListKind.Bullet : ListKind.Numbered;
                break;
            case "li":
                block = true;
                paragraph = paragraph with { List = list == ListKind.None ? ListKind.Bullet : list, ListLevel = Math.Max(0, level) };
                break;
            case "blockquote":
                block = true;
                paragraph = paragraph with { StartIndent = paragraph.StartIndent + RichTextTokens.ListIndent };
                break;
            case "pre":
                block = true;
                format = format with { FontFamily = RichTextMarkdown.CodeFontFamily };
                _pre++;
                break;
            case "hr" or "tr":
                block = true;
                break;
            case "td" or "th":
                if (_started && !_builder.IsParagraphEmpty)
                    _builder.AppendText("\t", format);
                if (name == "th")
                    format = format with { Bold = true };
                break;
        }

        if (Attribute(attributes, "style") is { } style)
            ApplyStyle(style, ref format, ref paragraph);
        if (block)
        {
            if (Attribute(attributes, "align") is { } align)
                paragraph = paragraph with { Alignment = ParseAlignment(align) ?? paragraph.Alignment };
            if (Attribute(attributes, "dir") is { } dir)
                paragraph = paragraph with { Direction = dir.Equals("rtl", StringComparison.OrdinalIgnoreCase) ? TextDirection.RightToLeft : dir.Equals("ltr", StringComparison.OrdinalIgnoreCase) ? TextDirection.LeftToRight : TextDirection.Auto };
            BreakParagraph();
        }

        if (selfClosing || s_void.Contains(name))
        {
            if (block)
                BreakParagraph();
            return;
        }

        _stack.Add(new OpenElement(name, format, paragraph, level, list));
    }

    private void Close(string name)
    {
        int index = _stack.Count - 1;
        while (index >= 0 && _stack[index].Tag != name)
            index--;
        if (index < 0)
            return;
        bool block = IsBlock(name);
        if (name == "pre")
            _pre = Math.Max(0, _pre - 1);
        _stack.RemoveRange(index, _stack.Count - index);
        if (block)
            BreakParagraph();
    }

    private static bool IsBlock(string name) => name is "p" or "div" or "section" or "article" or "header" or "footer" or "main" or "nav"
        or "aside" or "figure" or "address" or "h1" or "h2" or "h3" or "h4" or "h5" or "h6" or "li" or "blockquote" or "pre" or "tr" or "ul" or "ol";

    /// <summary>Ends the paragraph being read, if it has anything; the next text starts another.</summary>
    private void BreakParagraph()
    {
        if (_started)
            _pendingParagraph = true;
        _space = false;
    }

    private void StartIfNeeded()
    {
        if (!_started)
        {
            _builder.CurrentParagraph = Paragraph;
            _started = true;
        }
        else if (_pendingParagraph)
        {
            _builder.AppendParagraph(Paragraph, CharacterFormat.Default);
        }

        _pendingParagraph = false;
    }

    private void Text(ReadOnlySpan<char> raw)
    {
        if (raw.IsEmpty)
            return;
        string text = WebUtility.HtmlDecode(raw.ToString());
        if (_pre > 0)
        {
            StartIfNeeded();
            _builder.AppendText(text.Replace("\r\n", "\n").Replace('\n', RichTextDocument.LineBreak), Format);
            return;
        }

        // White space collapses to one space, none at a paragraph's start.
        var collapsed = new StringBuilder(text.Length);
        foreach (char c in text)
        {
            if (c is ' ' or '\t' or '\n' or '\r' or '\f')
            {
                _space = true;
                continue;
            }

            if (_space && collapsed.Length == 0 && _started && !_pendingParagraph && !_builder.IsParagraphEmpty)
            {
                _builder.AppendText(" ", _spaceFormat ?? Format); // White space left at the end of the text before.
            }
            else if (_space && collapsed.Length > 0)
            {
                collapsed.Append(' ');
            }

            _space = false;
            collapsed.Append(c);
        }

        if (_space)
            _spaceFormat = Format;
        if (collapsed.Length == 0)
            return;
        StartIfNeeded();
        _builder.AppendText(collapsed.ToString(), Format);
    }

    private static string? Attribute(ReadOnlySpan<char> attributes, string name)
    {
        int i = 0;
        while (i < attributes.Length)
        {
            while (i < attributes.Length && (char.IsWhiteSpace(attributes[i]) || attributes[i] == '/'))
                i++;
            int nameStart = i;
            while (i < attributes.Length && !char.IsWhiteSpace(attributes[i]) && attributes[i] is not '=' and not '/' and not '>')
                i++;
            ReadOnlySpan<char> key = attributes[nameStart..i];
            while (i < attributes.Length && char.IsWhiteSpace(attributes[i]))
                i++;
            string? value = null;
            if (i < attributes.Length && attributes[i] == '=')
            {
                i++;
                while (i < attributes.Length && char.IsWhiteSpace(attributes[i]))
                    i++;
                if (i < attributes.Length && attributes[i] is '"' or '\'')
                {
                    char quote = attributes[i++];
                    int start = i;
                    while (i < attributes.Length && attributes[i] != quote)
                        i++;
                    value = attributes[start..i].ToString();
                    i++;
                }
                else
                {
                    int start = i;
                    while (i < attributes.Length && !char.IsWhiteSpace(attributes[i]))
                        i++;
                    value = attributes[start..i].ToString();
                }
            }

            if (key.Equals(name, StringComparison.OrdinalIgnoreCase))
                return value is null ? "" : WebUtility.HtmlDecode(value);
            if (key.IsEmpty)
                i++;
        }

        return null;
    }

    /// <summary>A link's address if its scheme is one a document may link to; <see langword="null"/> otherwise (<c>javascript:</c>, <c>data:</c>...).</summary>
    internal static string? SafeLink(string? href)
    {
        if (string.IsNullOrWhiteSpace(href))
            return null;
        href = href.Trim();
        return Uri.TryCreate(href, UriKind.Absolute, out Uri? uri) && uri.Scheme is "http" or "https" or "mailto" ? href : null;
    }

    private static void ApplyStyle(string style, ref CharacterFormat format, ref ParagraphFormat paragraph)
    {
        foreach (string declaration in style.Split(';'))
        {
            int colon = declaration.IndexOf(':');
            if (colon < 0)
                continue;
            string property = declaration[..colon].Trim().ToLowerInvariant();
            string value = declaration[(colon + 1)..].Trim();
            if (value.EndsWith("!important", StringComparison.OrdinalIgnoreCase))
                value = value[..^10].Trim();
            string lower = value.ToLowerInvariant();
            switch (property)
            {
                case "font-weight":
                    format = format with { Bold = lower is "bold" or "bolder" || (int.TryParse(lower, NumberStyles.Integer, CultureInfo.InvariantCulture, out int w) && w >= 600) };
                    break;
                case "font-style":
                    format = format with { Italic = lower is "italic" or "oblique" };
                    break;
                case "text-decoration" or "text-decoration-line":
                    if (lower.Contains("underline", StringComparison.Ordinal))
                        format = format with { Underline = true };
                    if (lower.Contains("line-through", StringComparison.Ordinal))
                        format = format with { Strikethrough = true };
                    if (lower == "none")
                        format = format with { Underline = false, Strikethrough = false };
                    break;
                case "color":
                    if (ParseColor(lower) is { } color)
                        format = format with { Foreground = color };
                    break;
                case "background-color" or "background":
                    if (ParseColor(lower) is { } background)
                        format = format with { Background = background };
                    break;
                case "font-family":
                    format = format with { FontFamily = FirstFamily(value) };
                    break;
                case "font-size":
                    if (Length(lower) is { } size && size > 0)
                        format = format with { FontSize = size };
                    break;
                case "text-align":
                    paragraph = paragraph with { Alignment = ParseAlignment(lower) ?? paragraph.Alignment };
                    break;
                case "margin-left" or "margin-inline-start" or "padding-left":
                    if (Length(lower) is { } start)
                        paragraph = paragraph with { StartIndent = start };
                    break;
                case "margin-right" or "margin-inline-end":
                    if (Length(lower) is { } end)
                        paragraph = paragraph with { EndIndent = end };
                    break;
                case "margin-top":
                    if (Length(lower) is { } top)
                        paragraph = paragraph with { SpaceBefore = top };
                    break;
                case "margin-bottom":
                    if (Length(lower) is { } bottom)
                        paragraph = paragraph with { SpaceAfter = bottom };
                    break;
                case "line-height":
                    if (float.TryParse(lower, NumberStyles.Float, CultureInfo.InvariantCulture, out float multiple) && multiple > 0)
                        paragraph = paragraph with { LineSpacing = multiple };
                    break;
                case "direction":
                    paragraph = paragraph with { Direction = lower == "rtl" ? TextDirection.RightToLeft : TextDirection.LeftToRight };
                    break;
            }
        }
    }

    private static string? FirstFamily(string value)
    {
        string first = value.Split(',')[0].Trim().Trim('"', '\'').Trim();
        return first.Length == 0 ? null : first;
    }

    private static ParagraphAlignment? ParseAlignment(string value) => value.Trim().ToLowerInvariant() switch
    {
        "left" or "start" => ParagraphAlignment.Start,
        "center" or "middle" => ParagraphAlignment.Center,
        "right" or "end" => ParagraphAlignment.End,
        "justify" => ParagraphAlignment.Justify,
        _ => null,
    };

    /// <summary>A CSS length in logical pixels: px, pt (4/3 px) or em (16 px, the browsers' default size).</summary>
    private static float? Length(string value)
    {
        float scale = 1;
        if (value.EndsWith("px", StringComparison.Ordinal))
            value = value[..^2];
        else if (value.EndsWith("pt", StringComparison.Ordinal))
        {
            value = value[..^2];
            scale = 4f / 3f;
        }
        else if (value.EndsWith("em", StringComparison.Ordinal))
        {
            value = value[..^2];
            scale = 16;
        }

        return float.TryParse(value, NumberStyles.Float, CultureInfo.InvariantCulture, out float n) ? n * scale : null;
    }

    /// <summary>A CSS colour: <c>#rgb</c>, <c>#rrggbb</c>, <c>#rrggbbaa</c>, <c>rgb()</c>, <c>rgba()</c>, or one of the sixteen basic names.</summary>
    internal static Color? ParseColor(string value)
    {
        value = value.Trim().ToLowerInvariant();
        if (value.StartsWith('#'))
        {
            ReadOnlySpan<char> hex = value.AsSpan(1);
            if (!uint.TryParse(hex, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out uint n))
                return null;
            return hex.Length switch
            {
                3 => Color.Argb(0xFF000000 | ((n >> 8 & 0xF) * 0x110000) | ((n >> 4 & 0xF) * 0x1100) | ((n & 0xF) * 0x11)),
                6 => Color.Argb(0xFF000000 | n),
                8 => Color.Argb((n << 24) | (n >> 8)),
                _ => null,
            };
        }

        if (value.StartsWith("rgb", StringComparison.Ordinal))
        {
            int open = value.IndexOf('('), close = value.IndexOf(')');
            if (open < 0 || close < open)
                return null;
            string[] parts = value[(open + 1)..close].Split([',', ' ', '/'], StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length < 3)
                return null;
            Span<float> c = stackalloc float[4];
            c[3] = 1;
            for (int i = 0; i < Math.Min(4, parts.Length); i++)
            {
                string part = parts[i];
                bool percent = part.EndsWith('%');
                if (!float.TryParse(percent ? part[..^1] : part, NumberStyles.Float, CultureInfo.InvariantCulture, out float v))
                    return null;
                c[i] = percent ? v / 100 * (i < 3 ? 255 : 1) : v;
            }

            return Color.Argb(((uint)Math.Clamp(c[3] * 255, 0, 255) << 24) | ((uint)Math.Clamp(c[0], 0, 255) << 16) | ((uint)Math.Clamp(c[1], 0, 255) << 8) | (uint)Math.Clamp(c[2], 0, 255));
        }

        uint? named = value switch
        {
            "black" => 0x000000, "silver" => 0xC0C0C0, "gray" or "grey" => 0x808080, "white" => 0xFFFFFF, "maroon" => 0x800000,
            "red" => 0xFF0000, "purple" => 0x800080, "fuchsia" => 0xFF00FF, "green" => 0x008000, "lime" => 0x00FF00,
            "olive" => 0x808000, "yellow" => 0xFFFF00, "navy" => 0x000080, "blue" => 0x0000FF, "teal" => 0x008080, "aqua" => 0x00FFFF,
            _ => null,
        };
        return named is { } rgb ? Color.Argb(0xFF000000 | rgb) : null;
    }

    /// <summary>An element open while reading: its name and the formats inside it.</summary>
    private readonly struct OpenElement(string tag, CharacterFormat format, ParagraphFormat paragraph, int listLevel, ListKind list)
    {
        public string Tag { get; } = tag;

        public CharacterFormat Format { get; } = format;

        public ParagraphFormat Paragraph { get; } = paragraph;

        public int ListLevel { get; } = listLevel;

        public ListKind List { get; } = list;
    }
}
