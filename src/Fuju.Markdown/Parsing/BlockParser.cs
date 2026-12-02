using System.Text;

namespace Fuju.Markdown;

/// <summary>
/// The block phase: splits text into CommonMark's (and GitHub Flavored Markdown's) block structure, line by line.
/// </summary>
/// <remarks>
/// Each line is matched against the open blocks from the document down (a quote's <c>&gt;</c>, an item's
/// indentation); then the blocks the line starts are opened; then what is left of it is added to the deepest open
/// block, or continues a paragraph lazily. Open blocks the line did not match are closed, and a closed block's node is
/// added to its container's. This is the reference algorithm of cmark (whose choices it follows where cmark and
/// commonmark.js differ); a line costs its length and the number of open containers it is in.
/// </remarks>
internal sealed class BlockParser
{
    /// <summary>The indentation, in columns, that makes a line indented code.</summary>
    public const int CodeIndent = 4;

    private readonly ParseContext _context;
    private readonly List<MarkdownBlock> _output;
    private readonly DocumentBuilder _document;
    private readonly List<CellSpan> _cells = [];

    // The deepest open block, the one that was before this line, and the deepest block this line matched.
    private BlockBuilder _tip;
    private BlockBuilder _oldTip;
    private BlockBuilder _lastMatched;
    private bool _allClosed;

    // The line's number, whether the offset is on a tab partly consumed as indentation, and the column of
    // NextNonspace. Columns count from the line's start, a tab advancing to the next multiple of 4.
    private int _lineNumber;
    private bool _partiallyConsumedTab;
    private int _nextNonspaceColumn;

    // Where the last failed look for a thematic break on the line stopped: one starting before it fails there too, so
    // a line of nested list markers is not scanned again for each.
    private int _thematicBreakKill;

    private BlockParser(string text, int start, ParseContext context, List<MarkdownBlock> output)
    {
        Text = text;
        _context = context;
        _output = output;
        _document = new DocumentBuilder(start);
        _tip = _oldTip = _lastMatched = _document;
    }

    /// <summary>
    /// Parses the text from <paramref name="start"/> to <paramref name="end"/> as a whole document and appends its
    /// top-level blocks to <paramref name="output"/>.
    /// </summary>
    /// <param name="text">The document's text; positions of the blocks are indices into it.</param>
    /// <param name="start">Where parsing starts: 0, or the start of a line at which the document's block structure is
    /// back at its top level (every earlier block closed), so that what follows parses as if the text began there.</param>
    /// <param name="end">Where the text ends; the end of a document, which closes every block still open.</param>
    /// <param name="context">The extensions, and the map the link reference definitions found are added to.</param>
    /// <param name="output">Receives the top-level blocks, whose <see cref="MarkdownBlock.Parent"/> is null.</param>
    /// <remarks>
    /// Paragraphs, headings and table cells get their <see cref="InlineSource"/>; their inlines are parsed later.
    /// </remarks>
    public static void Parse(string text, int start, int end, ParseContext context, List<MarkdownBlock> output)
    {
        var parser = new BlockParser(text, start, context, output);
        int position = start;
        while (position < end)
        {
            int lineEnd = text.AsSpan(position, end - position).IndexOfAny('\n', '\r');
            lineEnd = lineEnd < 0 ? end : position + lineEnd;
            parser.ParseLine(position, lineEnd);
            position = lineEnd;
            if (position < end)
                position += text[position] == '\r' && position + 1 < end && text[position + 1] == '\n' ? 2 : 1;
        }

        while (parser._tip != parser._document)
            parser.CloseBlock(parser._tip);
    }

    /// <summary>The document's text.</summary>
    public string Text { get; }

    /// <summary>The parse's extensions and references.</summary>
    public ParseContext Context => _context;

    /// <summary>Where the current line ends in <see cref="Text"/>, before its line break.</summary>
    public int LineEnd { get; private set; }

    /// <summary>The parser's place in the line: what is before it has been taken by the blocks it matched or opened.</summary>
    public int Offset { get; private set; }

    /// <summary>The column of <see cref="Offset"/>.</summary>
    public int Column { get; private set; }

    /// <summary>The first character from <see cref="Offset"/> that is not a space or a tab (<see cref="LineEnd"/> if none).</summary>
    public int NextNonspace { get; private set; }

    /// <summary>The columns from <see cref="Offset"/> to <see cref="NextNonspace"/>.</summary>
    public int Indent { get; private set; }

    /// <summary>Whether <see cref="Indent"/> makes the rest of the line indented code.</summary>
    public bool Indented => Indent >= CodeIndent;

    /// <summary>Whether the rest of the line from <see cref="Offset"/> is blank.</summary>
    public bool Blank { get; private set; }

    /// <summary>The character at <paramref name="index"/> of the current line, or -1 at or past its end.</summary>
    public int CharAt(int index) => index < LineEnd ? Text[index] : -1;

    /// <summary>Whether a character (or -1, the end of the line) is a space or a tab.</summary>
    public static bool IsSpaceOrTab(int c) => c is ' ' or '\t';

    /// <summary>Whether text from <paramref name="start"/> to <paramref name="end"/> is only spaces and tabs.</summary>
    public static bool IsBlank(string text, int start, int end)
    {
        for (int i = start; i < end; i++)
        {
            if (!IsSpaceOrTab(text[i]))
                return false;
        }

        return true;
    }

    /// <summary>A block's content as a string, with U+0000 replaced by U+FFFD as CommonMark requires.</summary>
    public static string Content(string text, int start, int end) => text[start..end].Replace('\0', '�');

    /// <summary>A block's content as a string, with U+0000 replaced by U+FFFD as CommonMark requires.</summary>
    public static string Content(StringBuilder builder) => builder.Replace('\0', '�').ToString();

    /// <summary>Moves <see cref="Offset"/> to <see cref="NextNonspace"/>.</summary>
    public void AdvanceToNextNonspace()
    {
        Offset = NextNonspace;
        Column = _nextNonspaceColumn;
        _partiallyConsumedTab = false;
    }

    /// <summary>
    /// Moves <see cref="Offset"/> on by <paramref name="count"/> characters or, with <paramref name="columns"/>, by
    /// <paramref name="count"/> columns, which may leave a tab partly consumed.
    /// </summary>
    public void AdvanceOffset(int count, bool columns)
    {
        while (count > 0 && Offset < LineEnd)
        {
            if (Text[Offset] == '\t')
            {
                int toTabStop = 4 - Column % 4;
                if (columns)
                {
                    _partiallyConsumedTab = toTabStop > count;
                    int advance = Math.Min(toTabStop, count);
                    Column += advance;
                    if (!_partiallyConsumedTab)
                        Offset++;
                    count -= advance;
                }
                else
                {
                    _partiallyConsumedTab = false;
                    Column += toTabStop;
                    Offset++;
                    count--;
                }
            }
            else
            {
                _partiallyConsumedTab = false;
                Offset++;
                Column++;
                count--;
            }
        }
    }

    /// <summary>
    /// Appends the rest of the line from <see cref="Offset"/> and a line break to a block's content; what is left of a
    /// partly consumed tab is written as spaces.
    /// </summary>
    public void AppendRestOfLine(StringBuilder content)
    {
        int start = Offset;
        if (_partiallyConsumedTab)
        {
            start++;
            content.Append(' ', 4 - Column % 4);
        }

        content.Append(Text, start, LineEnd - start).Append('\n');
    }

    /// <summary>
    /// Adds the (blank) line to the deepest open block if it is code or HTML, whose content blank lines are part of;
    /// for a line that is otherwise left as it is (see <see cref="ListBuilder.Match"/>).
    /// </summary>
    public void AddLineToCodeOrHtml()
    {
        if (_tip is CodeBuilder or HtmlBuilder)
            _tip.AddLine(this);
    }

    /// <summary>Closes a block, which must be the deepest open one, and adds its node to its container's.</summary>
    public void CloseBlock(BlockBuilder block)
    {
        block.IsOpen = false;
        ContainerBuilder parent = block.Parent!;
        MarkdownBlock? node = block.Close(this);
        if (node is null)
        {
            parent.Children.RemoveAt(parent.Children.Count - 1);
            if (parent is ItemBuilder item)
                item.HadContent = true;
        }
        else if (parent.Node is { } container)
            container.Add(node);
        else
            _output.Add(node);
        _tip = parent;
    }

    // Finds the first character from the offset that is not a space or a tab. The one found last stays valid while
    // the offset has not passed it, so deep containers do not scan the same indentation again.
    private void FindNextNonspace()
    {
        if (NextNonspace <= Offset)
        {
            int i = Offset;
            int column = Column;
            while (i < LineEnd)
            {
                char c = Text[i];
                if (c == ' ')
                    column++;
                else if (c == '\t')
                    column += 4 - column % 4;
                else
                    break;
                i++;
            }

            NextNonspace = i;
            _nextNonspaceColumn = column;
        }

        Blank = NextNonspace == LineEnd;
        Indent = _nextNonspaceColumn - Column;
    }

    private void ParseLine(int lineStart, int lineEnd)
    {
        _lineNumber++;
        LineEnd = lineEnd;
        Offset = lineStart;
        Column = 0;
        NextNonspace = lineStart;
        _partiallyConsumedTab = false;
        _thematicBreakKill = lineStart;
        _oldTip = _tip;

        // Match the open blocks, from the document down, until one does not take the line.
        BlockBuilder container = _document;
        while (container is ContainerBuilder parent && parent.LastChild is { IsOpen: true } child)
        {
            FindNextNonspace();
            LineMatch match = child.Match(this);
            if (match == LineMatch.LineDone)
                return;
            if (match == LineMatch.NotMatched)
                break;
            container = child;
        }

        _allClosed = container == _oldTip;
        _lastMatched = container;

        // Open the blocks the line starts, each inside the last.
        bool lineConsumed = false;
        while (container.TriesBlockStarts)
        {
            FindNextNonspace();
            BlockStart start = Indented || MayStartBlock(CharAt(NextNonspace)) ? TryBlockStarts(container) : BlockStart.None;
            if (start == BlockStart.None)
            {
                AdvanceToNextNonspace();
                break;
            }

            container = _tip;
            if (start == BlockStart.LineConsumed)
            {
                lineConsumed = true;
                break;
            }

            if (start == BlockStart.Leaf)
                break;
        }

        // A blank line marks the block it ends in (and the last block before it) for the lists' tightness, as cmark
        // does; it does not count in fenced code, after a quote's marker, or as the first line of an empty item.
        if (Blank && container is ContainerBuilder { LastChild: { } last })
            last.LastLineBlank = true;
        container.LastLineBlank = Blank && !(container is QuoteBuilder || container is CodeBuilder { IsFenced: true } ||
            (container is ItemBuilder item && item.Children.Count == 0 && item.StartLine == _lineNumber));
        for (ContainerBuilder? ancestor = container.Parent; ancestor is not null; ancestor = ancestor.Parent)
            ancestor.LastLineBlank = false;

        if (lineConsumed)
            return;

        // A lazy continuation line: text that goes on with a paragraph inside blocks the line did not match.
        if (!_allClosed && !Blank && _tip is ParagraphBuilder)
        {
            _tip.AddLine(this);
            return;
        }

        CloseUnmatchedBlocks();
        if (container.AcceptsLines)
            container.AddLine(this);
        else if (Offset < LineEnd && !Blank)
            StartParagraph(container);
    }

    private void CloseUnmatchedBlocks()
    {
        if (_allClosed)
            return;
        while (_oldTip != _lastMatched)
        {
            BlockBuilder parent = _oldTip.Parent!;
            CloseBlock(_oldTip);
            _oldTip = parent;
        }

        _allClosed = true;
    }

    /// <summary>Opens a block as the deepest one, closing open blocks that cannot hold it.</summary>
    private void AddChild(BlockBuilder child)
    {
        while (!_tip.CanContain(child))
            CloseBlock(_tip);
        var parent = (ContainerBuilder)_tip;
        child.Parent = parent;
        parent.Children.Add(child);
        _tip = child;
    }

    /// <summary>Opens and at once closes a block complete on its line.</summary>
    private void AddFinishedLeaf(MarkdownBlock node)
    {
        AddChild(new FinishedLeafBuilder(node));
        CloseBlock(_tip);
    }

    private void StartParagraph(BlockBuilder container)
    {
        // A task list item's marker, [ ], [x] or [X] and a space or tab, at the start of the item's first line.
        if (container is ItemBuilder { Children.Count: 0 } item && item.StartLine == _lineNumber && _context.Has(MarkdownExtensions.TaskLists))
        {
            int i = Offset;
            if (CharAt(i) == '[' && CharAt(i + 1) is ' ' or 'x' or 'X' && CharAt(i + 2) == ']' && CharAt(i + 3) is ' ' or '\t')
            {
                item.Item.TaskChecked = Text[i + 1] != ' ';
                item.Item.TaskMarkerStart = i;
                AdvanceOffset(3, columns: false);
                if (IsBlank(Text, Offset, LineEnd))
                    return;
            }
        }

        AddChild(new ParagraphBuilder());
        _tip.AddLine(this);
    }

    // The characters a block other than indented code can start with; a line starting otherwise is text.
    private static bool MayStartBlock(int c) => c is '#' or '`' or '~' or '*' or '+' or '_' or '=' or '<' or '>' or '-'
        or '|' or ':' or (>= '0' and <= '9');

    private enum BlockStart : byte
    {
        None,
        Container,
        Leaf,
        LineConsumed,
    }

    private BlockStart TryBlockStarts(BlockBuilder container)
    {
        if (TryBlockQuote())
            return BlockStart.Container;
        if (TryAtxHeading() || TryFencedCode())
            return BlockStart.LineConsumed;
        if (TryHtmlBlock(container))
            return BlockStart.Leaf;
        if (TrySetextHeading(container) || TryThematicBreak())
            return BlockStart.LineConsumed;
        if (TryListItem(container))
            return BlockStart.Container;
        if (TryIndentedCode())
            return BlockStart.Leaf;
        if (_context.Has(MarkdownExtensions.Tables) && TryTable(container))
            return BlockStart.LineConsumed;
        return BlockStart.None;
    }

    private bool TryBlockQuote()
    {
        if (Indented || CharAt(NextNonspace) != '>')
            return false;
        AdvanceToNextNonspace();
        int start = Offset;
        AdvanceOffset(1, columns: false);
        if (IsSpaceOrTab(CharAt(Offset)))
            AdvanceOffset(1, columns: true);
        CloseUnmatchedBlocks();
        AddChild(new QuoteBuilder(start, LineEnd));
        return true;
    }

    private bool TryAtxHeading()
    {
        int start = NextNonspace;
        if (Indented || CharAt(start) != '#')
            return false;
        int level = 0;
        while (CharAt(start + level) == '#')
            level++;
        if (level > 6 || !(CharAt(start + level) is -1 or ' ' or '\t'))
            return false;

        int contentStart = start + level;
        while (contentStart < LineEnd && IsSpaceOrTab(Text[contentStart]))
            contentStart++;
        int contentEnd = TrimEnd(contentStart, LineEnd);

        // A closing sequence of #s, alone or after a space or tab, is not content.
        int hashes = contentEnd;
        while (hashes > contentStart && Text[hashes - 1] == '#')
            hashes--;
        if (hashes < contentEnd && (hashes == contentStart || IsSpaceOrTab(Text[hashes - 1])))
            contentEnd = TrimEnd(contentStart, hashes);

        CloseUnmatchedBlocks();
        AddFinishedLeaf(new Heading
        {
            Level = level,
            Source = contentEnd > contentStart ? new InlineSource(Content(Text, contentStart, contentEnd), contentStart) : null,
            SourceStart = start,
            SourceEnd = LineEnd,
        });
        return true;
    }

    private bool TryFencedCode()
    {
        int start = NextNonspace;
        int c = CharAt(start);
        if (Indented || c is not ('`' or '~'))
            return false;
        int length = 0;
        while (CharAt(start + length) == c)
            length++;
        if (length < 3)
            return false;
        ReadOnlySpan<char> info = Text.AsSpan(start + length, LineEnd - start - length);
        if (c == '`' && info.Contains('`'))
            return false;

        CloseUnmatchedBlocks();
        AddChild(new CodeBuilder(start, LineEnd, (char)c, length, NextNonspace - Offset, BlockText.Unescape(info.Trim()).Replace('\0', '�')));
        return true;
    }

    private bool TryHtmlBlock(BlockBuilder container)
    {
        if (Indented || CharAt(NextNonspace) != '<')
            return false;
        bool mayBeLazy = !_allClosed && !Blank && _tip is ParagraphBuilder;
        int kind = HtmlBlockStarts.Match(Text.AsSpan(NextNonspace, LineEnd - NextNonspace), allowKind7: container is not ParagraphBuilder && !mayBeLazy);
        if (kind == 0)
            return false;

        // The indentation is part of the HTML.
        CloseUnmatchedBlocks();
        AddChild(new HtmlBuilder(Offset, kind));
        return true;
    }

    private bool TrySetextHeading(BlockBuilder container)
    {
        int start = NextNonspace;
        int c = CharAt(start);
        if (Indented || container is not ParagraphBuilder paragraph || c is not ('=' or '-'))
            return false;
        int i = start;
        while (CharAt(i) == c)
            i++;
        if (!IsBlank(Text, i, LineEnd))
            return false;

        // Lines that are only link reference definitions are not a heading's content; the line is then read as
        // something else (a thematic break, or text).
        CloseUnmatchedBlocks();
        paragraph.ResolveDefinitions(this);
        if (paragraph.LineCount == 0)
            return false;
        paragraph.SetextLevel = c == '=' ? 1 : 2;
        paragraph.SourceEnd = LineEnd;
        CloseBlock(paragraph);
        return true;
    }

    private bool TryThematicBreak()
    {
        int start = NextNonspace;
        int c = CharAt(start);
        if (Indented || c is not ('*' or '-' or '_') || _thematicBreakKill > start)
            return false;
        int count = 0;
        int i = start;
        for (; i < LineEnd; i++)
        {
            if (Text[i] == c)
                count++;
            else if (!IsSpaceOrTab(Text[i]))
                break;
        }

        if (i < LineEnd || count < 3)
        {
            _thematicBreakKill = i;
            return false;
        }

        CloseUnmatchedBlocks();
        AddFinishedLeaf(new ThematicBreak { SourceStart = start, SourceEnd = LineEnd });
        return true;
    }

    private bool TryListItem(BlockBuilder container)
    {
        if (Indent >= CodeIndent)
            return false;
        int start = NextNonspace;
        int c = CharAt(start);
        bool ordered;
        int number = 0;
        int markerEnd;
        if (c is '*' or '+' or '-')
        {
            ordered = false;
            markerEnd = start + 1;
        }
        else if (c is >= '0' and <= '9')
        {
            ordered = true;
            markerEnd = start;
            while (markerEnd - start < 9 && CharAt(markerEnd) is >= '0' and <= '9')
            {
                number = number * 10 + (Text[markerEnd] - '0');
                markerEnd++;
            }

            // Only an ordered list starting at 1 can interrupt a paragraph.
            if (CharAt(markerEnd) is not ('.' or ')') || (container is ParagraphBuilder && number != 1))
                return false;
            markerEnd++;
        }
        else
        {
            return false;
        }

        if (!(CharAt(markerEnd) is -1 or ' ' or '\t'))
            return false;

        // An empty item cannot interrupt a paragraph.
        if (container is ParagraphBuilder && IsBlank(Text, markerEnd, LineEnd))
            return false;

        int markerOffset = Indent;
        int markerLength = markerEnd - start;
        AdvanceToNextNonspace();
        AdvanceOffset(markerLength, columns: false);

        // The content starts after 1 to 4 spaces; with 5 or more (indented code) or none (a blank item), after 1.
        bool spacesStartInTab = _partiallyConsumedTab;
        int spacesStartColumn = Column;
        int spacesStartOffset = Offset;
        while (Column - spacesStartColumn <= 5 && IsSpaceOrTab(CharAt(Offset)))
            AdvanceOffset(1, columns: true);
        int spaces = Column - spacesStartColumn;
        int padding;
        if (spaces >= 5 || spaces < 1 || CharAt(Offset) == -1)
        {
            padding = markerLength + 1;
            Offset = spacesStartOffset;
            Column = spacesStartColumn;
            _partiallyConsumedTab = spacesStartInTab;
            if (spaces > 0)
                AdvanceOffset(1, columns: true);
        }
        else
        {
            padding = markerLength + spaces;
        }

        var marker = new ListMarker(ordered, ordered ? Text[markerEnd - 1] : (char)c, number, markerOffset, padding);
        CloseUnmatchedBlocks();
        if (_tip is not ListBuilder list || !list.Accepts(marker))
            AddChild(new ListBuilder(marker, start, LineEnd));
        AddChild(new ItemBuilder(marker, _lineNumber, start, LineEnd));
        return true;
    }

    private bool TryIndentedCode()
    {
        if (!Indented || _tip is ParagraphBuilder || Blank)
            return false;
        int start = Offset;
        AdvanceOffset(CodeIndent, columns: true);
        CloseUnmatchedBlocks();
        AddChild(new CodeBuilder(start));
        return true;
    }

    private bool TryTable(BlockBuilder container)
    {
        if (Indented || container is not ParagraphBuilder { TableVisited: false, LineCount: > 0 } paragraph)
            return false;
        TableAlignment[]? alignments = TableBuilder.ParseDelimiterRow(Text, NextNonspace, LineEnd);
        if (alignments is null)
            return false;

        // The header is the paragraph's last line, with as many cells as the delimiter row; the lines before it stay
        // a paragraph.
        (int headerStart, int headerEnd) = paragraph.LastLine;
        if (TableBuilder.ParseRow(Text, headerStart, headerEnd, _cells) != alignments.Length)
        {
            paragraph.TableVisited = true;
            return false;
        }

        CloseUnmatchedBlocks();
        paragraph.RemoveLastLine();
        AddChild(new TableBuilder(Text, alignments, headerStart, headerEnd, _cells, LineEnd));
        return true;
    }

    private int TrimEnd(int start, int end)
    {
        while (end > start && IsSpaceOrTab(Text[end - 1]))
            end--;
        return end;
    }
}
