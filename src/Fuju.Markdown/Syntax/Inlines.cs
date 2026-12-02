namespace Fuju.Markdown;

/// <summary>An inline of a paragraph, heading or table cell: text, emphasis, a link, code.</summary>
public abstract class MarkdownInline : MarkdownNode
{
    private protected MarkdownInline()
    {
    }
}

/// <summary>An inline that holds other inlines: emphasis, strong emphasis, strikethrough, a link or an image.</summary>
public abstract class ContainerInline : MarkdownInline
{
    internal readonly List<MarkdownInline> ChildList = [];

    private protected ContainerInline()
    {
    }

    /// <summary>The inlines inside.</summary>
    public IReadOnlyList<MarkdownInline> Children => ChildList;
}

/// <summary>Plain text, with escapes and entities resolved.</summary>
public sealed class TextInline : MarkdownInline
{
    internal TextInline(string text) => Text = text;

    /// <summary>The text.</summary>
    public string Text { get; internal set; }
}

/// <summary>A code span: text between backticks.</summary>
public sealed class CodeInline : MarkdownInline
{
    internal CodeInline(string code) => Code = code;

    /// <summary>The code.</summary>
    public string Code { get; internal set; }
}

/// <summary>Emphasis: text between <c>*</c> or <c>_</c>.</summary>
public sealed class EmphasisInline : ContainerInline
{
    internal EmphasisInline()
    {
    }
}

/// <summary>Strong emphasis: text between <c>**</c> or <c>__</c>.</summary>
public sealed class StrongInline : ContainerInline
{
    internal StrongInline()
    {
    }
}

/// <summary>Strikethrough (GitHub Flavored Markdown): text between <c>~</c> or <c>~~</c>.</summary>
public sealed class StrikethroughInline : ContainerInline
{
    internal StrikethroughInline()
    {
    }
}

/// <summary>A link: inline (<c>[text](url "title")</c>), by reference, or an autolink; its children are the link text.</summary>
public sealed class LinkInline : ContainerInline
{
    internal LinkInline()
    {
    }

    /// <summary>The destination, with escapes and entities resolved (not percent-encoded).</summary>
    public string Url { get; internal set; } = "";

    /// <summary>The title, or empty when there is none.</summary>
    public string Title { get; internal set; } = "";

    /// <summary>Whether the link is an autolink: <c>&lt;https://…&gt;</c>, or a bare web or email address (GitHub Flavored Markdown).</summary>
    public bool IsAutolink { get; internal set; }

    /// <summary>Whether an autolink is an email address, whose destination is a <c>mailto:</c> address.</summary>
    public bool IsEmail { get; internal set; }

    /// <summary>
    /// Whether the link is still arriving: text streamed in has its text and the start of its destination, but not yet
    /// its end. Such a link is shown as a link but should not be followed.
    /// </summary>
    public bool IsIncomplete { get; internal set; }
}

/// <summary>An image: <c>![alt](url "title")</c> or by reference; its children are the description, shown as alternative text.</summary>
public sealed class ImageInline : ContainerInline
{
    internal ImageInline()
    {
    }

    /// <summary>The image's address, with escapes and entities resolved (not percent-encoded).</summary>
    public string Url { get; internal set; } = "";

    /// <summary>The title, or empty when there is none.</summary>
    public string Title { get; internal set; } = "";

    /// <summary>Whether the image is still arriving (see <see cref="LinkInline.IsIncomplete"/>).</summary>
    public bool IsIncomplete { get; internal set; }
}

/// <summary>Raw HTML inside text: a tag, a comment, a processing instruction, a declaration or CDATA.</summary>
public sealed class HtmlInline : MarkdownInline
{
    internal HtmlInline(string html) => Html = html;

    /// <summary>The HTML.</summary>
    public string Html { get; internal set; }
}

/// <summary>A line break inside a paragraph: soft (a plain line end) or hard (two spaces or a backslash before it).</summary>
public sealed class LineBreakInline : MarkdownInline
{
    internal LineBreakInline(bool isHard) => IsHard = isHard;

    /// <summary>Whether the break is hard: the line always ends there. A soft break is shown as a space.</summary>
    public bool IsHard { get; }
}
