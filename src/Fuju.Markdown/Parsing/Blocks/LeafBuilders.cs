using System.Text;

namespace Fuju.Markdown;

/// <summary>
/// A paragraph: lines of text, which become a setext heading when underlined, a table's header when a delimiter row
/// follows (GitHub Flavored Markdown), or nothing when they are only link reference definitions.
/// </summary>
internal sealed class ParagraphBuilder() : BlockBuilder(0, 0)
{
    // Each line's start (after its leading whitespace) and end (before its line break) in the document's text.
    private readonly List<int> _lineStarts = [];
    private readonly List<int> _lineEnds = [];

    /// <summary>The level of the setext heading the paragraph became, or 0 while it is a paragraph.</summary>
    public int SetextLevel { get; set; }

    /// <summary>
    /// Whether a delimiter row under the paragraph failed to make it a table (its last line does not have as many cells),
    /// after which it is not tried again, as in cmark-gfm.
    /// </summary>
    public bool TableVisited { get; set; }

    /// <summary>The number of lines.</summary>
    public int LineCount => _lineStarts.Count;

    public override bool AcceptsLines => true;

    public override LineMatch Match(BlockParser parser) => parser.Blank ? LineMatch.NotMatched : LineMatch.Matched;

    public override void AddLine(BlockParser parser)
    {
        string text = parser.Text;
        int start = parser.Offset;
        int end = parser.LineEnd;
        while (start < end && BlockParser.IsSpaceOrTab(text[start]))
            start++;
        if (_lineStarts.Count == 0)
            SourceStart = start;
        _lineStarts.Add(start);
        _lineEnds.Add(end);
        SourceEnd = end;
    }

    /// <summary>Where the last line starts and ends in the document's text.</summary>
    public (int Start, int End) LastLine => (_lineStarts[^1], _lineEnds[^1]);

    /// <summary>Takes the last line away (the header of a table that starts under it).</summary>
    public void RemoveLastLine()
    {
        _lineStarts.RemoveAt(_lineStarts.Count - 1);
        _lineEnds.RemoveAt(_lineEnds.Count - 1);
        if (_lineEnds.Count > 0)
            SourceEnd = _lineEnds[^1];
    }

    /// <summary>
    /// Takes the link reference definitions at the start of the paragraph into the context's references and removes
    /// them from its lines, which may leave none.
    /// </summary>
    public void ResolveDefinitions(BlockParser parser)
    {
        if (_lineStarts.Count == 0 || parser.Text[_lineStarts[0]] != '[')
            return;
        InlineSource source = BuildSource(parser.Text);
        int consumed = LinkReferenceDefinitions.Parse(source, parser.Context);
        if (consumed <= 0)
            return;

        // Drop the lines the definitions span; a definition ends at the end of a line.
        int removed = 0;
        while (removed < _lineStarts.Count)
        {
            int lineStart = source.LineStart(removed);
            int lineEnd = removed + 1 < source.LineCount ? source.LineStart(removed + 1) - 1 : source.Text.Length;
            if (consumed < lineEnd)
            {
                _lineStarts[removed] += Math.Max(0, consumed - lineStart);
                break;
            }

            removed++;
        }

        _lineStarts.RemoveRange(0, removed);
        _lineEnds.RemoveRange(0, removed);
        if (_lineStarts.Count > 0)
            SourceStart = _lineStarts[0];
    }

    public override MarkdownBlock? Close(BlockParser parser)
    {
        if (SetextLevel == 0)
            ResolveDefinitions(parser);
        if (_lineStarts.Count == 0)
            return null;

        InlineBlock node = SetextLevel == 0 ? new Paragraph() : new Heading { Level = SetextLevel, IsSetext = true };
        node.Source = BuildSource(parser.Text);
        node.SourceStart = _lineStarts[0];
        node.SourceEnd = SourceEnd;
        return node;
    }

    /// <summary>The lines joined by <c>\n</c>, the last without its trailing whitespace.</summary>
    private InlineSource BuildSource(string text)
    {
        int count = _lineStarts.Count;
        int lastEnd = _lineEnds[count - 1];
        while (lastEnd > _lineStarts[count - 1] && BlockParser.IsSpaceOrTab(text[lastEnd - 1]))
            lastEnd--;
        if (count == 1)
            return new InlineSource(BlockParser.Content(text, _lineStarts[0], lastEnd), _lineStarts[0]);

        var builder = new StringBuilder();
        var starts = new int[count];
        var sourceStarts = new int[count];
        for (int i = 0; i < count; i++)
        {
            if (i > 0)
                builder.Append('\n');
            starts[i] = builder.Length;
            sourceStarts[i] = _lineStarts[i];
            int end = i == count - 1 ? lastEnd : _lineEnds[i];
            builder.Append(text, _lineStarts[i], end - _lineStarts[i]);
        }

        return new InlineSource(BlockParser.Content(builder), starts, sourceStarts);
    }
}

/// <summary>A code block, fenced or indented.</summary>
internal sealed class CodeBuilder : BlockBuilder
{
    private readonly StringBuilder _code = new();
    private readonly char _fenceChar;
    private readonly int _fenceLength;
    private readonly int _fenceOffset;
    private readonly string _info = "";
    private bool _isClosed;

    // For an indented block, the length of the code up to its last line that is not blank: blank lines at its end are
    // not part of it.
    private int _codeLength;

    /// <summary>Opens a fenced code block at its opening fence.</summary>
    public CodeBuilder(int sourceStart, int sourceEnd, char fenceChar, int fenceLength, int fenceOffset, string info)
        : base(sourceStart, sourceEnd)
    {
        IsFenced = true;
        _fenceChar = fenceChar;
        _fenceLength = fenceLength;
        _fenceOffset = fenceOffset;
        _info = info;
    }

    /// <summary>Opens an indented code block at its first line.</summary>
    public CodeBuilder(int sourceStart)
        : base(sourceStart, sourceStart)
    {
    }

    /// <summary>Whether the block is fenced.</summary>
    public bool IsFenced { get; }

    public override bool AcceptsLines => true;

    public override bool TriesBlockStarts => false;

    public override LineMatch Match(BlockParser parser)
    {
        if (IsFenced)
        {
            if (parser.Indent <= 3 && parser.CharAt(parser.NextNonspace) == _fenceChar && IsClosingFence(parser))
            {
                _isClosed = true;
                SourceEnd = parser.LineEnd;
                parser.CloseBlock(this);
                return LineMatch.LineDone;
            }

            // As many spaces and tabs as were before the opening fence (counted in characters, as cmark does) are taken
            // off each line.
            for (int i = _fenceOffset; i > 0 && BlockParser.IsSpaceOrTab(parser.CharAt(parser.Offset)); i--)
                parser.AdvanceOffset(1, columns: true);
            return LineMatch.Matched;
        }

        if (parser.Indent >= BlockParser.CodeIndent)
            parser.AdvanceOffset(BlockParser.CodeIndent, columns: true);
        else if (parser.Blank)
            parser.AdvanceToNextNonspace();
        else
            return LineMatch.NotMatched;
        return LineMatch.Matched;
    }

    private bool IsClosingFence(BlockParser parser)
    {
        string text = parser.Text;
        int i = parser.NextNonspace;
        int end = parser.LineEnd;
        int runStart = i;
        while (i < end && text[i] == _fenceChar)
            i++;
        if (i - runStart < _fenceLength)
            return false;
        while (i < end && BlockParser.IsSpaceOrTab(text[i]))
            i++;
        return i == end;
    }

    public override void AddLine(BlockParser parser)
    {
        parser.AppendRestOfLine(_code);
        if (IsFenced || !BlockParser.IsBlank(parser.Text, parser.Offset, parser.LineEnd))
        {
            _codeLength = _code.Length;
            SourceEnd = parser.LineEnd;
        }
    }

    public override MarkdownBlock Close(BlockParser parser)
    {
        if (!IsFenced)
            _code.Length = _codeLength;
        return new CodeBlock
        {
            IsFenced = IsFenced,
            Info = _info,
            Code = BlockParser.Content(_code),
            IsClosed = _isClosed,
            SourceStart = SourceStart,
            SourceEnd = SourceEnd,
        };
    }
}

/// <summary>A block of raw HTML, which ends at a blank line or at its kind's end marker.</summary>
internal sealed class HtmlBuilder(int sourceStart, int kind) : BlockBuilder(sourceStart, sourceStart)
{
    private readonly StringBuilder _html = new();

    public override bool AcceptsLines => true;

    public override bool TriesBlockStarts => false;

    public override LineMatch Match(BlockParser parser) =>
        parser.Blank && kind >= 6 ? LineMatch.NotMatched : LineMatch.Matched;

    public override void AddLine(BlockParser parser)
    {
        int offset = parser.Offset;
        parser.AppendRestOfLine(_html);
        SourceEnd = parser.LineEnd;
        if (HtmlBlockStarts.IsEnd(kind, parser.Text.AsSpan(offset, parser.LineEnd - offset)))
            parser.CloseBlock(this);
    }

    public override MarkdownBlock Close(BlockParser parser) =>
        new HtmlBlock { Html = BlockParser.Content(_html), SourceStart = SourceStart, SourceEnd = SourceEnd };
}

/// <summary>
/// A block that is complete on the line it starts on (an ATX heading, a thematic break): it is opened and closed at
/// once, and kept among its container's blocks for the list's tightness.
/// </summary>
internal sealed class FinishedLeafBuilder(MarkdownBlock node) : BlockBuilder(node.SourceStart, node.SourceEnd)
{
    public override LineMatch Match(BlockParser parser) => LineMatch.NotMatched;

    public override MarkdownBlock Close(BlockParser parser) => node;
}
