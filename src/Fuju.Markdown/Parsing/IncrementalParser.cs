namespace Fuju.Markdown;

/// <summary>
/// Parses a document that changes, most often by growing at its end as text streams in, parsing again only the part
/// a change can reach and keeping the block objects of everything else, so that what shows them keeps its nodes.
/// </summary>
/// <remarks>
/// <para>
/// <b>What is parsed again.</b> CommonMark's block structure at the start of a top-level block depends on nothing
/// before it: every earlier block is closed, so the text from there parses as if the document began there. A change
/// at index <c>p</c> is parsed again from the start of the block before the top-level block it falls in (or follows),
/// since a change inside a block can join its first lines to the block before (a heading marker removed, a table's
/// delimiter row broken). Text added at the end is parsed again from the last block alone, unless it extends that
/// block's first line. Every block before the restart is kept as it is, object
/// and all; link reference definitions from the restart on are dropped and found again, and when the definitions
/// change, the kept blocks' inlines are parsed again, since a link in them may now resolve differently.
/// </para>
/// <para>
/// <b>Text still arriving</b> (<see cref="Update"/> with <c>complete</c> false). The document's last leaf is parsed as
/// open-ended (<see cref="InlineParser.Parse"/>): constructs open at its end are shown as they will most likely end.
/// Two kinds of line are held back until the next line break settles what they are: an unfinished last line made only
/// of block markers (<c>-</c>, <c>=</c>, <c>#</c>, <c>`</c>, <c>&gt;</c>, a number and <c>.</c>, ...), which may become a
/// thematic break, a setext underline, a fence or a list item; and, with tables on, the last line of a paragraph
/// that starts with <c>|</c>, which becomes a table's header if a delimiter row follows. When the text is complete,
/// it is parsed exactly as CommonMark and GitHub Flavored Markdown say.
/// </para>
/// <para>
/// <b>Identity.</b> A block parsed again that has the same kind and starts at the same index as a block of the previous
/// parse is that block: the old object is kept and takes the new one's content (recursively for containers), and its
/// <see cref="MarkdownNode.Version"/> rises when its content changed.
/// </para>
/// </remarks>
internal sealed class IncrementalParser
{
    private readonly ParseContext _context;
    private readonly List<MarkdownBlock> _blocks = [];
    private readonly List<MarkdownBlock> _parsed = [];
    private readonly List<MarkdownBlock> _oldTail = [];
    private string _text = "";
    private bool _complete = true;

    public IncrementalParser(MarkdownExtensions extensions) => _context = new ParseContext(extensions);

    /// <summary>The top-level blocks of the last parse.</summary>
    public IReadOnlyList<MarkdownBlock> Blocks => _blocks;

    /// <summary>The text of the last parse.</summary>
    public string Text => _text;

    /// <summary>
    /// The end of the text that the blocks show: the text's length, less a line held back while the text is still
    /// arriving (see the remarks).
    /// </summary>
    public int VisibleEnd { get; private set; }

    /// <summary>The index of the first top-level block the last update parsed again; the blocks before it were kept.</summary>
    public int FirstChanged { get; private set; }

    /// <summary>The parse's context, with its link reference definitions.</summary>
    internal ParseContext Context => _context;

    /// <summary>Parses the document again after its text changed.</summary>
    /// <param name="text">The whole new text.</param>
    /// <param name="complete">Whether the text is complete; false while it is still arriving.</param>
    public void Update(string text, bool complete)
    {
        ArgumentNullException.ThrowIfNull(text);
        string old = _text;
        int common = old.AsSpan().CommonPrefixLength(text);
        if (common == old.Length && common == text.Length && complete == _complete)
            return;

        // A text that becomes complete parses again from where open-ended parsing can differ: its last block.
        int changed = common;
        if (complete != _complete)
            changed = Math.Min(changed, _blocks.Count > 0 ? _blocks[^1].SourceStart : 0);
        else if (!complete)
            changed = Math.Min(changed, VisibleEnd); // A line held back is parsed again with what follows it.

        int first = RestartBlock(old, text, changed, appended: common == old.Length);

        // A table's header line was the last line of the paragraph above it (an indented one is no code there), so the
        // text does not parse from the table's start as it did: from the block before it.
        while (first > 0 && _blocks[first] is Table)
            first--;
        int restart = first < _blocks.Count ? LineStart(old, _blocks[first].SourceStart) : 0; // A block may start after its indentation.
        restart = Math.Min(restart, LineStart(text, Math.Min(changed, text.Length)));

        // Definitions after the kept blocks belong to a paragraph that may go on into the change: from the first of them.
        int definition = _context.References.FirstStartFrom(first > 0 ? _blocks[first - 1].SourceEnd : 0);
        if (definition < restart)
            restart = LineStart(old, definition);

        _text = text;
        _complete = complete;

        int definitions = _context.References.Count;
        _context.References.RemoveFrom(restart);
        bool definitionsChanged = _context.References.Count != definitions;

        // Blocks from the restart on are parsed again; those before it are kept.
        int end = text.Length;
        _parsed.Clear();
        int before = _context.References.Count;
        BlockParser.Parse(text, restart, end, _context, _parsed);
        if (!complete)
        {
            int held = HeldBackStart(text, restart, _parsed);
            if (held < end)
            {
                end = held;
                _context.References.RemoveFrom(restart);
                _parsed.Clear();
                BlockParser.Parse(text, restart, end, _context, _parsed);
            }
        }

        definitionsChanged |= _context.References.Count != before;
        VisibleEnd = end;

        for (int i = 0; i < _parsed.Count; i++)
            MarkdownParser.ParseInlines(_parsed[i], _context, openEnded: !complete && i == _parsed.Count - 1);

        if (definitionsChanged)
        {
            for (int i = 0; i < first; i++)
            {
                MarkdownParser.ParseInlines(_blocks[i], _context, openEnded: false);
                BlockReconciler.Touch(_blocks[i]);
            }
        }

        // A new block of the same kind starting where an old one did is the old one.
        _oldTail.Clear();
        for (int i = first; i < _blocks.Count; i++)
            _oldTail.Add(_blocks[i]);
        _blocks.RemoveRange(first, _blocks.Count - first);
        BlockReconciler.ReconcileList(_oldTail, _parsed, _blocks, parent: null);
        FirstChanged = first;
    }

    /// <summary>
    /// The index of the first top-level block to parse again for a change at <paramref name="changed"/> of the old text.
    /// </summary>
    private int RestartBlock(string old, string text, int changed, bool appended)
    {
        // The last block starting at or before the change.
        int k = -1;
        for (int i = _blocks.Count - 1; i >= 0; i--)
        {
            if (_blocks[i].SourceStart <= changed)
            {
                k = i;
                break;
            }
        }

        if (k < 0)
            return 0;

        // A change inside a block can join its first lines to the block before: a heading marker removed, or a table's
        // delimiter row broken so that its header line continues the paragraph above. Text added at the end changes the
        // block's first line only when it extends that line.
        if (!appended)
            return Math.Max(0, k - 1);
        int firstLineEnd = old.IndexOf('\n', _blocks[k].SourceStart);
        if (firstLineEnd < 0)
            firstLineEnd = old.Length;
        bool firstLineKept = changed > firstLineEnd || (changed == firstLineEnd && firstLineEnd < text.Length && text[firstLineEnd] == '\n');
        return firstLineKept ? k : Math.Max(0, k - 1);
    }

    /// <summary>
    /// Where the text held back starts, or the text's length when nothing is: an unfinished last line of block markers
    /// only, or (tables on) a paragraph's last line that starts with <c>|</c>.
    /// </summary>
    private int HeldBackStart(string text, int restart, List<MarkdownBlock> parsed)
    {
        int lastLine = LineStart(text, text.Length);
        if (lastLine < text.Length && lastLine >= restart && IsMarkersOnly(text.AsSpan(lastLine)))
            return lastLine;

        if (_context.Has(MarkdownExtensions.Tables) && LastLeaf(parsed) is Paragraph paragraph)
        {
            int end = paragraph.SourceEnd;
            int lineStart = LineStart(text, end > 0 && end <= text.Length && text[end - 1] == '\n' ? end - 1 : end);
            if (lineStart >= restart && lineStart >= paragraph.SourceStart && StartsWithPipe(text.AsSpan(lineStart)))
                return lineStart;
        }

        return text.Length;
    }

    private static MarkdownBlock? LastLeaf(List<MarkdownBlock> blocks)
    {
        MarkdownBlock? block = blocks.Count > 0 ? blocks[^1] : null;
        while (block is ContainerBlock { Children.Count: > 0 } container)
            block = container.Children[^1];
        return block;
    }

    /// <summary>Whether an unfinished line is only whitespace and characters that start or mark blocks.</summary>
    private static bool IsMarkersOnly(ReadOnlySpan<char> line)
    {
        bool any = false;
        foreach (char c in line)
        {
            if (c is ' ' or '\t')
                continue;
            if (c is '-' or '=' or '*' or '_' or '#' or '>' or '+' or '`' or '~' or '|' or ':' or '.' or ')' or (>= '0' and <= '9'))
            {
                any = true;
                continue;
            }

            return false;
        }

        return any;
    }

    private static bool StartsWithPipe(ReadOnlySpan<char> line)
    {
        int i = 0;
        while (i < line.Length && i < 3 && line[i] == ' ')
            i++;
        return i < line.Length && line[i] == '|';
    }

    /// <summary>The start of the line that index <paramref name="index"/> is on.</summary>
    private static int LineStart(string text, int index)
    {
        if (index <= 0)
            return 0;
        int i = text.LastIndexOf('\n', Math.Min(index, text.Length) - 1);
        return i + 1;
    }
}
