namespace Fuju.Markdown;

/// <summary>How an open block takes the start of a line (see <see cref="BlockBuilder.Match"/>).</summary>
internal enum LineMatch : byte
{
    /// <summary>The line continues the block; matching goes on with the block's open child.</summary>
    Matched,

    /// <summary>The line does not continue the block, which closes unless the line continues a paragraph lazily.</summary>
    NotMatched,

    /// <summary>
    /// Nothing else is done with the line: it was a closing code fence, which closed its block, or a second blank line
    /// in a list.
    /// </summary>
    LineDone,
}

/// <summary>
/// A block while the block parser has it open: what it needs to decide whether a line continues it, and the content it
/// gathers. Closing it makes its node.
/// </summary>
internal abstract class BlockBuilder
{
    protected BlockBuilder(int sourceStart, int sourceEnd)
    {
        SourceStart = sourceStart;
        SourceEnd = sourceEnd;
    }

    /// <summary>The container the block is in; null for the document.</summary>
    public ContainerBuilder? Parent { get; set; }

    /// <summary>Where the block starts in the document's text.</summary>
    public int SourceStart { get; set; }

    /// <summary>Where the block ends in the document's text, so far: the end of the last line that is part of it.</summary>
    public int SourceEnd { get; set; }

    /// <summary>Whether the block is still open: lines may still continue it.</summary>
    public bool IsOpen { get; set; } = true;

    /// <summary>
    /// Whether the last line the block saw was blank (as cmark counts them: not in a fenced code block or a quote's
    /// marker line). A list is loose when an item, or a block in an item followed by another, ends with a blank line.
    /// </summary>
    public bool LastLineBlank { get; set; }

    /// <summary>Whether a list's tightness check has looked at the block already (see <see cref="ListBuilder"/>).</summary>
    public bool LastLineChecked { get; set; }

    /// <summary>Whether lines are added to the block as its content: a paragraph, code, HTML, a table.</summary>
    public virtual bool AcceptsLines => false;

    /// <summary>
    /// Whether new blocks are looked for on a line that continues this block: not for code and HTML blocks, whose
    /// lines are their content whatever they hold.
    /// </summary>
    public virtual bool TriesBlockStarts => true;

    /// <summary>Whether the block can hold <paramref name="child"/>.</summary>
    public virtual bool CanContain(BlockBuilder child) => false;

    /// <summary>
    /// Takes what continues the block from the start of the line (a quote's <c>&gt;</c>, an item's indentation), moving
    /// the parser's offset past it, and says whether the line continues the block.
    /// </summary>
    public abstract LineMatch Match(BlockParser parser);

    /// <summary>Adds the rest of the line, from the parser's offset, to the block's content.</summary>
    public virtual void AddLine(BlockParser parser)
    {
    }

    /// <summary>Makes the block's node once the block has closed, or returns null when the block turned out to be nothing.</summary>
    public abstract MarkdownBlock? Close(BlockParser parser);
}

/// <summary>An open block that holds blocks: the document, a quote, a list, an item.</summary>
internal abstract class ContainerBuilder(int sourceStart, int sourceEnd) : BlockBuilder(sourceStart, sourceEnd)
{
    /// <summary>The blocks in it, the last of which may still be open.</summary>
    public List<BlockBuilder> Children { get; } = [];

    /// <summary>The last block in it, or null when it is empty.</summary>
    public BlockBuilder? LastChild => Children.Count == 0 ? null : Children[^1];

    /// <summary>The node the closed blocks in it are added to; null for the document, whose blocks go to the output.</summary>
    public abstract ContainerBlock? Node { get; }

    public override bool CanContain(BlockBuilder child) => child is not ItemBuilder;

    /// <summary>Ends the container at its last line or its last block's, whichever is later.</summary>
    protected void ExtendToLastChild()
    {
        if (LastChild is { } last && last.SourceEnd > SourceEnd)
            SourceEnd = last.SourceEnd;
    }
}

/// <summary>The document: it holds the top-level blocks and is never matched or closed.</summary>
internal sealed class DocumentBuilder(int start) : ContainerBuilder(start, start)
{
    public override ContainerBlock? Node => null;

    public override LineMatch Match(BlockParser parser) => LineMatch.Matched;

    public override MarkdownBlock? Close(BlockParser parser) => null;
}

/// <summary>A block quote: each line it continues starts with <c>&gt;</c>.</summary>
internal sealed class QuoteBuilder(int sourceStart, int sourceEnd) : ContainerBuilder(sourceStart, sourceEnd)
{
    private readonly BlockQuote _node = new();

    public override ContainerBlock Node => _node;

    public override LineMatch Match(BlockParser parser)
    {
        if (parser.Indented || parser.CharAt(parser.NextNonspace) != '>')
            return LineMatch.NotMatched;
        parser.AdvanceToNextNonspace();
        parser.AdvanceOffset(1, columns: false);
        if (BlockParser.IsSpaceOrTab(parser.CharAt(parser.Offset)))
            parser.AdvanceOffset(1, columns: true);
        return LineMatch.Matched;
    }

    public override MarkdownBlock Close(BlockParser parser)
    {
        ExtendToLastChild();
        _node.SourceStart = SourceStart;
        _node.SourceEnd = SourceEnd;
        return _node;
    }
}

/// <summary>A list item's marker as read from its first line.</summary>
internal readonly struct ListMarker(bool isOrdered, char delimiter, int start, int markerOffset, int padding)
{
    /// <summary>Whether the marker is a number.</summary>
    public bool IsOrdered { get; } = isOrdered;

    /// <summary>The bullet (<c>-</c>, <c>+</c>, <c>*</c>) or the character after the number (<c>.</c>, <c>)</c>).</summary>
    public char Delimiter { get; } = delimiter;

    /// <summary>The number of an ordered marker.</summary>
    public int Start { get; } = start;

    /// <summary>The marker's column from where the item's container's content starts.</summary>
    public int MarkerOffset { get; } = markerOffset;

    /// <summary>The marker's width and the spaces after it: with <see cref="MarkerOffset"/>, the item's content's indentation.</summary>
    public int Padding { get; } = padding;
}

/// <summary>A list: items with the same kind of marker.</summary>
internal sealed class ListBuilder : ContainerBuilder
{
    private readonly ListBlock _node;
    private bool _lastLineWasBlank;

    public ListBuilder(ListMarker marker, int sourceStart, int sourceEnd)
        : base(sourceStart, sourceEnd)
    {
        _node = new ListBlock { IsOrdered = marker.IsOrdered, Delimiter = marker.Delimiter, Start = marker.IsOrdered ? marker.Start : 1 };
    }

    public override ContainerBlock Node => _node;

    public override bool CanContain(BlockBuilder child) => child is ItemBuilder;

    /// <summary>Whether an item with <paramref name="marker"/> belongs to this list.</summary>
    public bool Accepts(ListMarker marker) => marker.IsOrdered == _node.IsOrdered && marker.Delimiter == _node.Delimiter;

    // A list goes on as long as its container does; its items decide where it ends. A second blank line in a row
    // changes nothing in the open blocks under the list (the first closed all that a blank line closes), so it is only
    // added to open code or HTML, as cmark does, without matching the list's items: deep lists stay linear.
    public override LineMatch Match(BlockParser parser)
    {
        if (!parser.Blank)
        {
            _lastLineWasBlank = false;
            return LineMatch.Matched;
        }

        if (_lastLineWasBlank && parser.Indent == 0)
        {
            parser.AddLineToCodeOrHtml();
            return LineMatch.LineDone;
        }

        _lastLineWasBlank = true;
        return LineMatch.Matched;
    }

    public override MarkdownBlock Close(BlockParser parser)
    {
        ExtendToLastChild();
        _node.SourceStart = SourceStart;
        _node.SourceEnd = SourceEnd;
        _node.IsTight = IsTight();
        return _node;
    }

    // As cmark: loose when an item other than the last ends with a blank line, or a block in an item ends with one
    // and something follows it in the list.
    private bool IsTight()
    {
        List<BlockBuilder> items = Children;
        for (int i = 0; i < items.Count; i++)
        {
            var item = (ItemBuilder)items[i];
            bool hasNext = i < items.Count - 1;
            if (item.LastLineBlank && hasNext)
                return false;
            List<BlockBuilder> blocks = item.Children;
            for (int j = 0; j < blocks.Count; j++)
            {
                if ((hasNext || j < blocks.Count - 1) && EndsWithBlankLine(blocks[j]))
                    return false;
            }
        }

        return true;
    }

    // Whether the block's last line, through the last items of lists, was blank. A block looked at once is not
    // looked into again, which keeps nested lists linear, as cmark does.
    private static bool EndsWithBlankLine(BlockBuilder block)
    {
        while (!block.LastLineChecked)
        {
            block.LastLineChecked = true;
            if (block is not (ListBuilder or ItemBuilder) || ((ContainerBuilder)block).LastChild is not { } last)
                break;
            block = last;
        }

        return block.LastLineBlank;
    }
}

/// <summary>A list item: the lines after its first are indented to its content.</summary>
internal sealed class ItemBuilder : ContainerBuilder
{
    private readonly ListItem _node = new();
    private readonly int _contentIndent;

    public ItemBuilder(ListMarker marker, int line, int sourceStart, int sourceEnd)
        : base(sourceStart, sourceEnd)
    {
        StartLine = line;
        _contentIndent = marker.MarkerOffset + marker.Padding;
    }

    /// <summary>The number of the line the item starts on.</summary>
    public int StartLine { get; }

    /// <summary>Whether the item had content, though it may have none now (a paragraph of link reference definitions).</summary>
    public bool HadContent { get; set; }

    public override ContainerBlock Node => _node;

    /// <summary>The item's node, for the task marker found at the start of its first paragraph.</summary>
    public ListItem Item => _node;

    public override LineMatch Match(BlockParser parser)
    {
        if (parser.Indent >= _contentIndent)
        {
            parser.AdvanceOffset(_contentIndent, columns: true);
            return LineMatch.Matched;
        }

        // A blank line goes on with an item that has had content; an item that began with a blank line ends at the next.
        if (parser.Blank && (Children.Count > 0 || HadContent))
        {
            parser.AdvanceToNextNonspace();
            return LineMatch.Matched;
        }

        return LineMatch.NotMatched;
    }

    public override MarkdownBlock Close(BlockParser parser)
    {
        ExtendToLastChild();
        _node.SourceStart = SourceStart;
        _node.SourceEnd = SourceEnd;
        return _node;
    }
}
