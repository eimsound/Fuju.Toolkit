using static Fuju.UI;

namespace Fuju.Markdown;

/// <summary>
/// A table: a grid of its cells, as wide as its content needs, scrolling sideways where it is wider than the view.
/// Each cell keeps its text node across updates, so that a table streamed in row by row keeps the rows it has.
/// </summary>
internal sealed class TableView(RenderContext context, MarkdownBlock block, Scope? parent) : BlockView(context, block, parent)
{
    /// <summary>The widest a cell's text runs before it wraps. Ours: about sixty characters of body text.</summary>
    private const float MaxCellWidth = 360;

    private StackLayout? _host;
    private GridLayout? _grid;
    private int _columns = -1;
    private readonly List<Cell> _cells = [];
    private readonly List<Node> _nodes = [];

    protected override bool RevealsText => true;

    protected override Node Build()
    {
        _host = Stack();
        return ScrollView(_host, ScrollAxes.Horizontal);
    }

    protected override void Update()
    {
        var table = (Table)Block;
        int columns = table.Alignments.Count;
        if (columns != _columns)
        {
            _columns = columns;
            _cells.Clear();
            var tracks = new GridTrack[columns];
            Array.Fill(tracks, GridTrack.Auto);
            if (_grid is not null)
                _host!.Detach(_grid);
            _grid = Grid(tracks)
                .Border(1, MarkdownStyles.CardBorder)
                .CornerRadius(MarkdownStyles.CardRadius)
                .Clip();
            _host!.ReplaceChildren([_grid]);
        }

        int rows = table.Rows.Count;
        int needed = rows * columns;
        bool layoutChanged = needed != _cells.Count;
        if (needed < _cells.Count)
        {
            for (int i = needed; i < _cells.Count; i++)
                _grid!.Detach(_cells[i].Node);
            _cells.RemoveRange(needed, _cells.Count - needed);
        }

        for (int r = 0; r < rows; r++)
        {
            TableRow row = table.Rows[r];
            bool last = r == rows - 1;
            for (int c = 0; c < columns; c++)
            {
                int index = r * columns + c;
                if (index == _cells.Count)
                    _cells.Add(new Cell(Context, row.IsHeader, table.Alignments[c], c, r));
                Cell cell = _cells[index];
                cell.SetLast(last);
                cell.Update(c < row.Cells.Count ? row.Cells[c].Inlines : []);
            }
        }

        if (layoutChanged)
        {
            _nodes.Clear();
            foreach (Cell cell in _cells)
                _nodes.Add(cell.Node);
            _grid!.ReplaceChildren(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_nodes));
        }
    }

    private sealed class Cell
    {
        private readonly InlineText _inlines;
        private bool? _last;

        public Cell(RenderContext context, bool header, TableAlignment alignment, int column, int row)
        {
            Node = Text(Array.Empty<TextSpan>())
                .Wrap()
                .MaxWidth(MaxCellWidth)
                .TextAlign(alignment switch
                {
                    TableAlignment.Center => TextAlignment.Center,
                    TableAlignment.Right => TextAlignment.End,
                    _ => TextAlignment.Start,
                })
                .Padding(new Insets(MarkdownStyles.CardPadding, 6))
                .Cell(column, row);
            if (header)
                Node.FontWeight(600).Background(MarkdownStyles.TableHeaderBackground);
            _inlines = new InlineText(Node, context);
        }

        public TextNode Node { get; }

        public void SetLast(bool last)
        {
            if (_last == last)
                return;
            _last = last;
            Node.Border(new Insets(0, 0, 0, last ? 0 : 1), MarkdownStyles.CardBorder);
        }

        public void Update(IReadOnlyList<MarkdownInline> inlines) => _inlines.Update(inlines);
    }
}
