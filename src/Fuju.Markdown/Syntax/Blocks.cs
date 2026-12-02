namespace Fuju.Markdown;

/// <summary>A block of a Markdown document: a leaf (a paragraph, a heading, code) or a container of blocks (a list, a quote).</summary>
public abstract class MarkdownBlock : MarkdownNode
{
    private protected MarkdownBlock()
    {
    }

    /// <summary>The container the block is in, or <see langword="null"/> for a block at the top of the document.</summary>
    public ContainerBlock? Parent { get; internal set; }
}

/// <summary>A block that holds other blocks: a block quote, a list or a list item.</summary>
public abstract class ContainerBlock : MarkdownBlock
{
    internal readonly List<MarkdownBlock> ChildList = [];

    private protected ContainerBlock()
    {
    }

    /// <summary>The blocks inside, in the document's order.</summary>
    public IReadOnlyList<MarkdownBlock> Children => ChildList;

    internal void Add(MarkdownBlock child)
    {
        child.Parent = this;
        ChildList.Add(child);
    }
}

/// <summary>A block whose content is inline text: a paragraph or a heading.</summary>
public abstract class InlineBlock : MarkdownBlock
{
    internal List<MarkdownInline> InlineList = [];

    private protected InlineBlock()
    {
    }

    /// <summary>The inline content.</summary>
    public IReadOnlyList<MarkdownInline> Inlines => InlineList;

    /// <summary>The raw inline source the parser gathered for the block; parsed into <see cref="Inlines"/>.</summary>
    internal InlineSource? Source { get; set; }
}

/// <summary>A block quote: lines that start with <c>&gt;</c>.</summary>
public sealed class BlockQuote : ContainerBlock
{
    internal BlockQuote()
    {
    }
}

/// <summary>A list: bullet items (<c>-</c>, <c>+</c>, <c>*</c>) or ordered items (<c>1.</c>, <c>1)</c>).</summary>
public sealed class ListBlock : ContainerBlock
{
    internal ListBlock()
    {
    }

    /// <summary>Whether the items are numbered.</summary>
    public bool IsOrdered { get; internal set; }

    /// <summary>The number of the first item of an ordered list; 1 for a bullet list.</summary>
    public int Start { get; internal set; } = 1;

    /// <summary>The marker character: <c>-</c>, <c>+</c> or <c>*</c> for bullets, <c>.</c> or <c>)</c> after the numbers.</summary>
    public char Delimiter { get; internal set; }

    /// <summary>
    /// Whether the list is tight: no blank line between its items or between blocks inside them, so that their
    /// paragraphs are shown without the space between paragraphs.
    /// </summary>
    public bool IsTight { get; internal set; } = true;
}

/// <summary>An item of a <see cref="ListBlock"/>, which may be a task (GitHub Flavored Markdown's <c>[ ]</c> and <c>[x]</c>).</summary>
public sealed class ListItem : ContainerBlock
{
    internal ListItem()
    {
    }

    /// <summary>
    /// For a task list item, whether it is checked; <see langword="null"/> for an item that is not a task.
    /// </summary>
    public bool? TaskChecked { get; internal set; }

    /// <summary>The index in the document's text of the task marker's opening bracket, or -1 for an item that is not a task.</summary>
    public int TaskMarkerStart { get; internal set; } = -1;
}

/// <summary>A paragraph.</summary>
public sealed class Paragraph : InlineBlock
{
    internal Paragraph()
    {
    }
}

/// <summary>A heading, from <c>#</c> marks before it (ATX) or a line of <c>=</c> or <c>-</c> under it (setext).</summary>
public sealed class Heading : InlineBlock
{
    internal Heading()
    {
    }

    /// <summary>The level, 1 to 6.</summary>
    public int Level { get; internal set; }

    /// <summary>Whether the heading is underlined (setext) rather than marked with <c>#</c> (ATX).</summary>
    public bool IsSetext { get; internal set; }
}

/// <summary>A thematic break: a line of <c>---</c>, <c>***</c> or <c>___</c>.</summary>
public sealed class ThematicBreak : MarkdownBlock
{
    internal ThematicBreak()
    {
    }
}

/// <summary>A code block: fenced with <c>```</c> or <c>~~~</c>, or indented by four spaces.</summary>
public sealed class CodeBlock : MarkdownBlock
{
    internal CodeBlock()
    {
    }

    /// <summary>Whether the block is fenced rather than indented.</summary>
    public bool IsFenced { get; internal set; }

    /// <summary>The fence's info string, with escapes and entities resolved; empty when there is none.</summary>
    public string Info { get; internal set; } = "";

    /// <summary>The first word of <see cref="Info"/>, by convention the language of the code; empty when there is none.</summary>
    public string Language
    {
        get
        {
            string info = Info;
            int end = info.AsSpan().IndexOfAny(' ', '\t');
            return end < 0 ? info : info[..end];
        }
    }

    /// <summary>The code, every line ending with a line break.</summary>
    public string Code { get; internal set; } = "";

    /// <summary>
    /// Whether a fenced block has its closing fence. A fenced block without one runs to the end of its container, which
    /// for text still arriving means that more code may follow.
    /// </summary>
    public bool IsClosed { get; internal set; }
}

/// <summary>A block of raw HTML.</summary>
public sealed class HtmlBlock : MarkdownBlock
{
    internal HtmlBlock()
    {
    }

    /// <summary>The HTML, every line ending with a line break.</summary>
    public string Html { get; internal set; } = "";
}

/// <summary>How a table column's cells are aligned (GitHub Flavored Markdown's <c>:--</c>, <c>:-:</c> and <c>--:</c>).</summary>
public enum TableAlignment : byte
{
    /// <summary>No alignment given: the start of the line.</summary>
    None,

    /// <summary>The start (<c>:--</c>).</summary>
    Left,

    /// <summary>The centre (<c>:-:</c>).</summary>
    Center,

    /// <summary>The end (<c>--:</c>).</summary>
    Right,
}

/// <summary>A table (GitHub Flavored Markdown): a header row, a delimiter row that sets the columns' alignment, and body rows.</summary>
public sealed class Table : MarkdownBlock
{
    internal readonly List<TableRow> RowList = [];
    internal TableAlignment[] AlignmentArray = [];

    internal Table()
    {
    }

    /// <summary>Each column's alignment; its length is the number of columns.</summary>
    public IReadOnlyList<TableAlignment> Alignments => AlignmentArray;

    /// <summary>The rows, the header row first.</summary>
    public IReadOnlyList<TableRow> Rows => RowList;
}

/// <summary>A row of a <see cref="Table"/>.</summary>
public sealed class TableRow : MarkdownNode
{
    internal readonly List<TableCell> CellList = [];

    internal TableRow()
    {
    }

    /// <summary>Whether the row is the table's header.</summary>
    public bool IsHeader { get; internal set; }

    /// <summary>The cells, as many as the table has columns.</summary>
    public IReadOnlyList<TableCell> Cells => CellList;
}

/// <summary>A cell of a <see cref="TableRow"/>, whose content is inline text.</summary>
public sealed class TableCell : MarkdownNode
{
    internal List<MarkdownInline> InlineList = [];

    internal TableCell()
    {
    }

    /// <summary>The inline content.</summary>
    public IReadOnlyList<MarkdownInline> Inlines => InlineList;

    /// <summary>The raw inline source of the cell; parsed into <see cref="Inlines"/>.</summary>
    internal InlineSource? Source { get; set; }
}
