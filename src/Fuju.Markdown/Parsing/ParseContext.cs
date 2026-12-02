namespace Fuju.Markdown;

/// <summary>The extensions of GitHub Flavored Markdown beyond CommonMark, each of which the parser can leave out (the spec's tests of CommonMark run without them).</summary>
[Flags]
internal enum MarkdownExtensions
{
    /// <summary>CommonMark alone.</summary>
    None = 0,

    /// <summary>Tables.</summary>
    Tables = 1 << 0,

    /// <summary>Task list items: <c>[ ]</c> and <c>[x]</c> at the start of a list item.</summary>
    TaskLists = 1 << 1,

    /// <summary>Strikethrough with <c>~</c> and <c>~~</c>.</summary>
    Strikethrough = 1 << 2,

    /// <summary>Bare web addresses (<c>www.</c>, <c>http://</c>, <c>https://</c>) and email addresses become links.</summary>
    Autolinks = 1 << 3,

    /// <summary>Raw HTML's disallowed tags (<c>&lt;script&gt;</c>, <c>&lt;style&gt;</c> and others) are escaped when rendered as HTML.</summary>
    TagFilter = 1 << 4,

    /// <summary>Everything GitHub Flavored Markdown adds.</summary>
    Gfm = Tables | TaskLists | Strikethrough | Autolinks | TagFilter,
}

/// <summary>What one parse of a document shares between its blocks: the extensions and the link reference definitions.</summary>
internal sealed class ParseContext
{
    public ParseContext(MarkdownExtensions extensions)
    {
        Extensions = extensions;
    }

    /// <summary>The extensions in effect.</summary>
    public MarkdownExtensions Extensions { get; }

    /// <summary>The link reference definitions found so far.</summary>
    public ReferenceMap References { get; } = new();

    /// <summary>Whether an extension is in effect.</summary>
    public bool Has(MarkdownExtensions extension) => (Extensions & extension) == extension;
}
