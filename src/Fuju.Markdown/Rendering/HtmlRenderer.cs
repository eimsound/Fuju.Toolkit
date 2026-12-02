using System.Text;

namespace Fuju.Markdown;

/// <summary>
/// Writes parsed Markdown as HTML, exactly as the CommonMark reference implementation (cmark, cmark-gfm) does: what
/// the spec's examples are checked against, and the HTML a copy of rendered Markdown puts on the clipboard.
/// </summary>
internal sealed partial class HtmlRenderer
{
    private readonly StringBuilder _out = new();
    private readonly ParseContext _context;

    private HtmlRenderer(ParseContext context) => _context = context;

    /// <summary>Renders blocks as HTML.</summary>
    public static string Render(IReadOnlyList<MarkdownBlock> blocks, ParseContext context)
    {
        var renderer = new HtmlRenderer(context);
        foreach (MarkdownBlock block in blocks)
            renderer.RenderBlock(block, tight: false);
        return renderer._out.ToString();
    }

    /// <summary>Parses a whole document and renders it as HTML.</summary>
    public static string Render(string markdown, MarkdownExtensions extensions)
    {
        var context = new ParseContext(extensions);
        return Render(MarkdownParser.Parse(markdown, context), context);
    }

    /// <summary>Writes text with <c>&amp;</c>, <c>&lt;</c>, <c>&gt;</c> and <c>"</c> escaped.</summary>
    private void WriteEscaped(ReadOnlySpan<char> text)
    {
        foreach (char c in text)
        {
            switch (c)
            {
                case '&': _out.Append("&amp;"); break;
                case '<': _out.Append("&lt;"); break;
                case '>': _out.Append("&gt;"); break;
                case '"': _out.Append("&quot;"); break;
                default: _out.Append(c); break;
            }
        }
    }

    /// <summary>Writes a newline unless the output is empty or already ends with one, as cmark's <c>cr()</c>.</summary>
    private void Cr()
    {
        if (_out.Length > 0 && _out[^1] != '\n')
            _out.Append('\n');
    }

    /// <summary>Renders a block; <paramref name="tight"/> when it is directly inside an item of a tight list.</summary>
    private partial void RenderBlock(MarkdownBlock block, bool tight);

    /// <summary>Renders inlines.</summary>
    private partial void RenderInlines(IReadOnlyList<MarkdownInline> inlines);
}
