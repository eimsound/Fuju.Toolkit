using Fuju.Input;
using Fuju.Typography;

namespace Fuju.Editor;

/// <summary>
/// The scrolled content of the editor: as large as the whole text, but painting only the rows in sight, in a few chunk
/// nodes of rows each that move as the view scrolls (a chunk in sight is painted again only when its text, the
/// selections or the theme change), under one node that draws the carets (which blinking repaints alone).
/// </summary>
internal sealed class EditorSurface : Layout
{
    private const int ChunkCount = 3;
    private const int MinChunkRows = 48;

    private readonly CodeEditorNode _editor;
    private readonly Chunk[] _chunks = new Chunk[ChunkCount];
    private readonly CaretLayer _carets;
    private int _chunkRows = MinChunkRows;
    private int _firstChunk = -1;

    public EditorSurface(CodeEditorNode editor)
    {
        _editor = editor;
        for (int i = 0; i < ChunkCount; i++)
        {
            _chunks[i] = new Chunk(editor, this);
            AddChild(_chunks[i]);
        }

        _carets = new CaretLayer(editor);
        AddChild(_carets);
        this.Cursor(CursorShape.Text);
        editor.AttachPointer(this);
    }

    internal int ChunkRows => _chunkRows;

    /// <summary>Paints every chunk again (the language, the find matches or the bracket highlight changed).</summary>
    public void InvalidateChunks()
    {
        foreach (Chunk chunk in _chunks)
            chunk.InvalidatePaint();
    }

    /// <summary>Lays out and paints everything again (the font, the wrap width, the whole text).</summary>
    public void InvalidateAll()
    {
        InvalidateOwnLayout();
        InvalidateChunks();
        _carets.InvalidatePaint();
    }

    public void InvalidateCarets() => _carets.InvalidatePaint();

    /// <summary>The node that draws the carets alone, which their blinking repaints.</summary>
    public Node CaretNode => _carets;

    /// <summary>Lays the surface out again: the chunks follow the rows in sight.</summary>
    public void Relayout() => InvalidateOwnLayout();

    public void OnSelectionsChanged()
    {
        InvalidateChunks();
        _carets.InvalidatePaint();
    }

    public void OnTextChanged(in DocumentChange change)
    {
        InvalidateOwnLayout();
        InvalidateChunks();
        _carets.InvalidatePaint();
    }

    /// <summary>A shaped line's rows differ from its estimate: the rows below it move.</summary>
    public void OnRowsChanged()
    {
        InvalidateOwnLayout();
        InvalidateChunks();
        _carets.InvalidatePaint();
    }

    /// <summary>The view scrolled: the chunks move if the rows in sight leave them, and paint again if the columns in sight do.</summary>
    public void OnScrolled()
    {
        VisibleRows(out int first, out int last);
        if (_firstChunk < 0 || first < _firstChunk * _chunkRows || last >= (_firstChunk + ChunkCount) * _chunkRows)
            InvalidateOwnLayout();
        Point offset = _editor.ScrollView.ScrollOffset;
        float width = _editor.ScrollView.ViewportSize.Width;
        foreach (Chunk chunk in _chunks)
        {
            if (offset.X < chunk.PaintedLeft || offset.X + width > chunk.PaintedRight)
                chunk.InvalidatePaint();
        }

        _carets.InvalidatePaint(); // It paints the carets in sight.
    }

    /// <summary>The rows in sight (with one more at each end).</summary>
    internal void VisibleRows(out int first, out int last)
    {
        Point offset = _editor.ScrollView.ScrollOffset;
        float height = _editor.ScrollView.ViewportSize.Height;
        float lineHeight = _editor.LineHeight;
        int total = _editor.Rows.TotalRows(_editor.Model.Document.Rope.LineCount);
        first = Math.Clamp((int)((offset.Y - CodeEditorNode.TopPadding) / lineHeight) - 1, 0, Math.Max(0, total - 1));
        last = Math.Clamp((int)MathF.Ceiling((offset.Y + height - CodeEditorNode.TopPadding) / lineHeight) + 1, 0, Math.Max(0, total - 1));
    }

    /// <inheritdoc/>
    protected override Size Arrange(LayoutChildren children, Constraints constraints)
    {
        CodeDocument document = _editor.Model.Document;
        Size viewport = _editor.ScrollView.ViewportSize;
        float lineHeight = _editor.LineHeight;

        // Shape the lines in sight first: wrapped, their rows may differ from the estimates, which moves the rows in sight.
        for (int pass = 0; pass < 3; pass++)
        {
            VisibleRows(out int first, out int last);
            bool changed = false;
            int line = -1;
            for (int row = first; row <= last; row++)
            {
                int at = _editor.Rows.LineAt(row, out _);
                if (at == line)
                    continue;
                line = at;
                LineLayout layout = _editor.Layouts.Get(document, line);
                changed |= _editor.Rows.Set(line, layout.RowCount);
            }

            if (!changed)
                break;
        }

        Size content = _editor.ContentSize();
        float width = MathF.Max(content.Width, viewport.Width);
        float height = MathF.Max(content.Height, viewport.Height);
        int viewportRows = (int)MathF.Ceiling(viewport.Height / MathF.Max(1, lineHeight)) + 2;
        int chunkRows = Math.Max(MinChunkRows, (viewportRows * 2 / 3) + 2);
        if (chunkRows != _chunkRows)
        {
            _chunkRows = chunkRows;
            _firstChunk = -1;
        }

        VisibleRows(out int firstRow, out _);
        int firstChunk = Math.Max(0, (firstRow / _chunkRows) - (firstRow % _chunkRows < _chunkRows / 4 ? 1 : 0));
        if (firstChunk != _firstChunk)
            _firstChunk = firstChunk;

        for (int i = 0; i < children.Count; i++)
        {
            LayoutChild child = children[i];
            if (child.Node is Chunk chunk)
            {
                int index = Array.IndexOf(_chunks, chunk);
                int chunkIndex = _firstChunk + Mod(index - _firstChunk, ChunkCount);
                chunk.Show(chunkIndex * _chunkRows, _chunkRows);
                child.Measure(Constraints.Tight(new Size(width, _chunkRows * lineHeight)));
                child.Place(0, _editor.RowTop(chunkIndex * _chunkRows));
            }
            else
            {
                child.Measure(Constraints.Tight(new Size(width, height)));
                child.Place(0, 0);
            }
        }

        _editor.RevealIfPending();
        return new Size(width, height);
    }

    private static int Mod(int a, int n) => ((a % n) + n) % n;

    /// <summary>Rows of text, painted with their highlights, selections, find matches and glyphs.</summary>
    private sealed class Chunk(CodeEditorNode editor, EditorSurface surface) : Node
    {
        private int _firstRow = -1;
        private int _rowCount;

        public float PaintedLeft { get; private set; }

        public float PaintedRight { get; private set; } = float.PositiveInfinity;

        public void Show(int firstRow, int rowCount)
        {
            if (firstRow == _firstRow && rowCount == _rowCount)
                return;
            _firstRow = firstRow;
            _rowCount = rowCount;
            InvalidatePaint();
        }

        /// <inheritdoc/>
        protected override Size MeasureContent(LayoutPass pass, in Constraints constraints, in Edges padding) => constraints.Constrain(default);

        /// <inheritdoc/>
        protected override void PaintContent(PaintContext context)
        {
            editor.CheckStyle();
            Point offset = editor.ScrollView.ScrollOffset;
            float viewportWidth = editor.ScrollView.ViewportSize.Width;
            PaintedLeft = offset.X - viewportWidth;
            PaintedRight = offset.X + (2 * viewportWidth);
            if (_firstRow < 0)
                return;
            int total = editor.Rows.TotalRows(editor.Model.Document.Rope.LineCount);
            float top = editor.RowTop(_firstRow);
            for (int row = _firstRow; row < _firstRow + _rowCount && row < total; row++)
                RowPainter.Paint(editor, context, row, editor.RowTop(row) - top, PaintedLeft, PaintedRight);
            _ = surface;
        }
    }

    /// <summary>The carets: one for each empty selection, painted alone as they blink.</summary>
    private sealed class CaretLayer(CodeEditorNode editor) : Node
    {
        /// <inheritdoc/>
        protected override Size MeasureContent(LayoutPass pass, in Constraints constraints, in Edges padding) => constraints.Constrain(default);

        /// <inheritdoc/>
        protected override void PaintContent(PaintContext context)
        {
            if (!editor.CaretShown)
                return;
            Color color = context.Theme.Get(EditorTokens.Caret);
            Color shown = editor.CaretVisible && !editor.Model.IsComposing ? color : color.WithAlpha(0);
            float width = MathF.Max(1, MathF.Round(2 * context.Scale) / context.Scale);
            IReadOnlyList<EditorSelection> selections = editor.Model.Selections;
            editor.Surface.VisibleRows(out int first, out int last);
            for (int i = 0; i < selections.Count; i++)
            {
                int row = editor.RowAndX(selections[i].Caret, out float x);
                if (row < first || row > last)
                    continue;
                context.FillRectKeepingPlace(new Rect(CodeEditorNode.TextPadding + x - (width / 2), editor.RowTop(row), width, editor.LineHeight), shown);
            }
        }
    }
}
