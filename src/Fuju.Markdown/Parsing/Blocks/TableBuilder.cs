namespace Fuju.Markdown;

/// <summary>Where a table cell's content is in a line, as the row's pipes split it.</summary>
internal readonly struct CellSpan(int start, int end, bool hasEscapedPipe)
{
    /// <summary>Where the content starts in the document's text, after its leading whitespace.</summary>
    public int Start { get; } = start;

    /// <summary>Where the content ends, before its trailing whitespace.</summary>
    public int End { get; } = end;

    /// <summary>Whether the content has a <c>\|</c>, which stands for a <c>|</c> in the cell.</summary>
    public bool HasEscapedPipe { get; } = hasEscapedPipe;
}

/// <summary>
/// A table (GitHub Flavored Markdown): a header row and a delimiter row, then a body row on each line until a blank
/// line or the start of another block.
/// </summary>
internal sealed class TableBuilder : BlockBuilder
{
    /// <summary>
    /// How many empty cells may be added to rows short of cells before the table takes no more rows, as in cmark-gfm:
    /// a wide header over many one-cell rows would otherwise make a tree far larger than its text.
    /// </summary>
    private const int MaxFilledCells = 0x80000;

    private readonly Table _node = new();
    private readonly List<CellSpan> _cells = [];
    private int _filledCells;

    /// <summary>Opens a table at its delimiter row, with its header row's cells.</summary>
    public TableBuilder(string text, TableAlignment[] alignments, int headerStart, int headerEnd, List<CellSpan> headerCells, int sourceEnd)
        : base(headerStart, sourceEnd)
    {
        _node.AlignmentArray = alignments;
        _node.RowList.Add(MakeRow(text, headerStart, headerEnd, headerCells, alignments.Length, isHeader: true));
    }

    public override bool AcceptsLines => true;

    public override LineMatch Match(BlockParser parser) =>
        !parser.Blank && _filledCells <= MaxFilledCells && ParseRow(parser.Text, parser.NextNonspace, parser.LineEnd, _cells) > 0
            ? LineMatch.Matched
            : LineMatch.NotMatched;

    public override void AddLine(BlockParser parser)
    {
        int start = parser.Offset;
        int count = ParseRow(parser.Text, start, parser.LineEnd, _cells);
        if (count == 0)
            return;
        _filledCells += Math.Max(0, _node.AlignmentArray.Length - count);
        _node.RowList.Add(MakeRow(parser.Text, start, parser.LineEnd, _cells, _node.AlignmentArray.Length, isHeader: false));
        SourceEnd = parser.LineEnd;
    }

    public override MarkdownBlock Close(BlockParser parser)
    {
        _node.SourceStart = SourceStart;
        _node.SourceEnd = SourceEnd;
        return _node;
    }

    /// <summary>A row of <paramref name="columns"/> cells: those past the table's columns are left out, missing ones are empty.</summary>
    private static TableRow MakeRow(string text, int start, int end, List<CellSpan> cells, int columns, bool isHeader)
    {
        var row = new TableRow { IsHeader = isHeader, SourceStart = start, SourceEnd = end };
        for (int i = 0; i < columns; i++)
        {
            if (i >= cells.Count)
            {
                row.CellList.Add(new TableCell { SourceStart = end, SourceEnd = end });
                continue;
            }

            CellSpan span = cells[i];
            var cell = new TableCell { SourceStart = span.Start, SourceEnd = span.End };
            if (span.End > span.Start)
            {
                string content = BlockParser.Content(text, span.Start, span.End);
                if (span.HasEscapedPipe)
                    content = content.Replace("\\|", "|", StringComparison.Ordinal);
                cell.Source = new InlineSource(content, span.Start);
            }

            row.CellList.Add(cell);
        }

        return row;
    }

    /// <summary>
    /// Splits a line into cells at its pipes (not those after a backslash, which escapes them as it escapes any ASCII
    /// punctuation): an optional pipe at the start and at the end, and cells, possibly empty, between pipes. Returns
    /// the number of cells, put in <paramref name="cells"/>.
    /// </summary>
    public static int ParseRow(string text, int start, int end, List<CellSpan> cells)
    {
        cells.Clear();
        int i = start;
        if (i < end && text[i] == '|')
            i = SkipSpace(text, i + 1, end);
        while (i < end)
        {
            int cellStart = i;
            bool escaped = false;
            while (i < end && text[i] != '|')
            {
                if (text[i] == '\\' && i + 1 < end && BlockText.IsAsciiPunctuation(text[i + 1]))
                {
                    escaped |= text[i + 1] == '|';
                    i++;
                }

                i++;
            }

            int contentStart = cellStart;
            int contentEnd = i;
            while (contentStart < contentEnd && IsSpace(text[contentStart]))
                contentStart++;
            while (contentEnd > contentStart && IsSpace(text[contentEnd - 1]))
                contentEnd--;
            cells.Add(new CellSpan(contentStart, contentEnd, escaped));

            // Past the pipe and the spaces after it; a pipe at the end of the line closes the last cell.
            if (i < end)
                i = SkipSpace(text, i + 1, end);
        }

        return cells.Count;
    }

    /// <summary>
    /// Reads a delimiter row (<c>| :-- | :-: | --: |</c>): cells of at least one <c>-</c>, with an optional <c>:</c> on
    /// either side, between pipes. Returns each column's alignment, or null when the line is not one.
    /// </summary>
    public static TableAlignment[]? ParseDelimiterRow(string text, int start, int end)
    {
        var alignments = new List<TableAlignment>();
        int i = start;
        if (i < end && text[i] == '|')
            i++;
        while (true)
        {
            i = SkipSpace(text, i, end);
            bool left = i < end && text[i] == ':';
            if (left)
                i++;
            int dashes = i;
            while (i < end && text[i] == '-')
                i++;
            if (i == dashes)
                return null;
            bool right = i < end && text[i] == ':';
            if (right)
                i++;
            alignments.Add(left && right ? TableAlignment.Center : left ? TableAlignment.Left : right ? TableAlignment.Right : TableAlignment.None);
            i = SkipSpace(text, i, end);
            if (i == end)
                break;
            if (text[i] != '|')
                return null;
            i = SkipSpace(text, i + 1, end);
            if (i == end)
                break;
        }

        return [.. alignments];
    }

    private static int SkipSpace(string text, int i, int end)
    {
        while (i < end && IsSpace(text[i]))
            i++;
        return i;
    }

    private static bool IsSpace(char c) => c is ' ' or '\t' or '\v' or '\f';
}
