using static Fuju.UI;

namespace Fuju.Markdown;

/// <summary>
/// A table: its cells in columns as wide as their content needs, scrolling sideways where it is wider than the view.
/// Each cell keeps its text node across updates, so that a table streamed in row by row keeps the rows it has.
/// </summary>
internal sealed class TableView(RenderContext context, MarkdownBlock block, Scope? parent) : BlockView(context, block, parent)
{
    /// <summary>The widest a cell's text runs before it wraps. Ours: about sixty characters of body text.</summary>
    private const float MaxCellWidth = 360;

    private StackLayout? _host;
    private TableLayout? _table;
    private int _columns = -1;
    private readonly List<RowBackground> _rows = [];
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
            _rows.Clear();
            _cells.Clear();
            if (_table is not null)
                _host!.Detach(_table);
            _table = new TableLayout(columns)
                .Border(1, MarkdownStyles.CardBorder)
                .CornerRadius(MarkdownStyles.CardRadius)
                .Clip();
            _host!.ReplaceChildren([_table]);
        }

        int rows = table.Rows.Count;
        bool layoutChanged = rows != _rows.Count;
        if (rows < _rows.Count)
        {
            for (int r = rows; r < _rows.Count; r++)
                _table!.Detach(_rows[r].Node);
            for (int i = rows * columns; i < _cells.Count; i++)
                _table!.Detach(_cells[i].Node);
            _rows.RemoveRange(rows, _rows.Count - rows);
            _cells.RemoveRange(rows * columns, _cells.Count - (rows * columns));
        }

        for (int r = 0; r < rows; r++)
        {
            TableRow row = table.Rows[r];
            if (r == _rows.Count)
                _rows.Add(new RowBackground(row.IsHeader));
            _rows[r].SetLast(r == rows - 1);
            for (int c = 0; c < columns; c++)
            {
                int index = r * columns + c;
                if (index == _cells.Count)
                    _cells.Add(new Cell(Context, row.IsHeader, table.Alignments[c]));
                _cells[index].Update(c < row.Cells.Count ? row.Cells[c].Inlines : []);
            }
        }

        if (layoutChanged)
        {
            // The rows' fills and separators first, so that the cells are drawn over them.
            _nodes.Clear();
            foreach (RowBackground background in _rows)
                _nodes.Add(background.Node);
            foreach (Cell cell in _cells)
                _nodes.Add(cell.Node);
            _table!.ReplaceChildren(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_nodes));
        }
    }

    /// <summary>A row's fill (a header's) and the line under it, as wide as the table and as tall as the row.</summary>
    private sealed class RowBackground
    {
        private bool? _last;

        public RowBackground(bool header)
        {
            Node = Stack();
            if (header)
                Node.Background(MarkdownStyles.TableHeaderBackground);
        }

        public StackLayout Node { get; }

        public void SetLast(bool last)
        {
            if (_last == last)
                return;
            _last = last;
            Node.Border(new Insets(0, 0, 0, last ? 0 : 1), MarkdownStyles.CardBorder);
        }
    }

    private sealed class Cell
    {
        private readonly InlineText _inlines;

        public Cell(RenderContext context, bool header, TableAlignment alignment)
        {
            Align align = alignment switch
            {
                TableAlignment.Center => Align.Center,
                TableAlignment.Right => Align.End,
                _ => Align.Start,
            };
            Node = Text(Array.Empty<TextSpan>())
                .Wrap()
                .MaxWidth(MaxCellWidth)
                .TextAlign(alignment switch
                {
                    TableAlignment.Center => TextAlignment.Center,
                    TableAlignment.Right => TextAlignment.End,
                    _ => TextAlignment.Start,
                })
                .AlignSelf(align, Align.Start)
                .Padding(new Insets(MarkdownStyles.CardPadding, 6));
            if (header)
                Node.FontWeight(600);
            _inlines = new InlineText(Node, context);
        }

        public TextNode Node { get; }

        public void Update(IReadOnlyList<MarkdownInline> inlines) => _inlines.Update(inlines);
    }

    /// <summary>
    /// Lays out a table: its children are a background per row, then the cells row by row. Each column is as wide as
    /// its widest cell and each row as tall as its tallest; a cell sits in its column as its alignment says, and a
    /// row's background is measured once the row's size is known, so that it spans the whole row.
    /// </summary>
    /// <remarks>A grid cannot do this: it stretches no child across the content-sized tracks the child itself sizes.</remarks>
    private sealed class TableLayout(int columns) : Layout
    {
        private float[] _widths = [];
        private float[] _heights = [];

        protected override Size Arrange(LayoutChildren children, Constraints constraints)
        {
            int rows = columns == 0 ? 0 : children.Count / (columns + 1);
            if (_widths.Length < columns)
                _widths = new float[columns];
            if (_heights.Length < rows)
                _heights = new float[rows];
            Span<float> widths = _widths.AsSpan(0, columns);
            Span<float> heights = _heights.AsSpan(0, rows);
            widths.Clear();
            heights.Clear();

            for (int r = 0; r < rows; r++)
            {
                for (int c = 0; c < columns; c++)
                {
                    Size size = children[rows + (r * columns) + c].Measure(Constraints.Unbounded);
                    widths[c] = Math.Max(widths[c], size.Width);
                    heights[r] = Math.Max(heights[r], size.Height);
                }
            }

            float width = 0;
            foreach (float w in widths)
                width += w;

            float y = 0;
            for (int r = 0; r < rows; r++)
            {
                LayoutChild background = children[r];
                background.Measure(Constraints.Tight(new Size(width, heights[r])));
                background.Place(0, y);
                float x = 0;
                for (int c = 0; c < columns; c++)
                {
                    LayoutChild cell = children[rows + (r * columns) + c];
                    float offset = (cell.Node.HorizontalSelfAlignment ?? Align.Start) switch
                    {
                        Align.Center => (widths[c] - cell.Size.Width) / 2,
                        Align.End => widths[c] - cell.Size.Width,
                        _ => 0,
                    };
                    cell.Place(x + offset, y);
                    x += widths[c];
                }

                y += heights[r];
            }

            return new Size(width, y);
        }
    }
}
