using Fuju.Typography;

namespace Fuju.Editor;

/// <summary>
/// The editor's text laid out by Fuju's public <see cref="TextLayout"/>, as the core's text boxes lay theirs out: shaped
/// with font fallback, bidirectional runs and grapheme clusters as caret stops, tabs at the editor's stops, wrapped at
/// the view's width when the editor wraps. Shaping is lazy: only the lines in view, and those a caret or a query
/// reaches, are shaped, and the others count at an estimated height. Every line is one line height tall, so the text is
/// a column of rows: row <c>r</c> is <c>r</c> line heights from the top.
/// </summary>
internal sealed class EditorText
{
    private readonly DocumentTextSource _source;
    private readonly TextLayout _layout;
    private TextLayoutOptions _options;
    private bool _laidOut;

    public EditorText(CodeDocument document)
    {
        _source = new DocumentTextSource(document);
        _layout = new TextLayout(_source);
        _layout.UseLazyShaping();
    }

    public TextLayout Layout => _layout;

    public DocumentTextSource Source => _source;

    /// <summary>The window's text system; null while the editor is in no window.</summary>
    public ITextSystem? TextSystem { get; set; }

    public FontId Font { get; set; }

    public float Size { get; set; } = 14;

    /// <summary>The OpenType features the text is shaped with.</summary>
    public FontFeatures? Features { get; set; }

    /// <summary>A space's advance: the unit of tab stops and of the room kept after the widest line.</summary>
    public float SpaceAdvance { get; set; } = 7;

    public int TabSize { get; set; } = 4;

    /// <summary>The width lines wrap at; infinity for no wrapping.</summary>
    public float WrapWidth { get; set; } = float.PositiveInfinity;

    public float LineHeight { get; set; } = 20;

    /// <summary>How many times a line was shaped, for tests that bound the work.</summary>
    internal int ShapedCount => _source.ShapedCount;

    /// <summary>Whether the text is laid out, so that its geometry can be asked.</summary>
    public bool IsReady => _laidOut;

    /// <summary>The widest line shaped so far.</summary>
    public float Widest => _laidOut ? _layout.Width : 0;

    /// <summary>The number of rows: the lines of every line of the document, wrapped, the unshaped ones estimated.</summary>
    public int TotalRows => _laidOut ? Math.Max(1, (int)Math.Round(_layout.TotalHeight / LineHeight)) : _source.ParagraphCount;

    public void SetDocument(CodeDocument document)
    {
        _source.Document = document;
        _layout.SetSource(_source);
    }

    /// <summary>Everything about the layout changed: the font, the tab size, the wrap width. It is laid out afresh.</summary>
    public void Clear() => _layout.InvalidateAll();

    /// <summary>
    /// Follows a change of the document: the lines it touched are laid out again, the others keep theirs, and so does a
    /// composition the change left in place.
    /// </summary>
    public void OnChanged(in DocumentChange change, Composition? composition)
    {
        int composed = _source.ComposedParagraph, covered = _source.CoveredLines, added = _source.AddedParagraphs;
        Show(composition);
        if (change.IsReset)
        {
            _layout.InvalidateAll();
            return;
        }

        int first = change.FirstLine, last = first + change.RemovedLines, moved = change.InsertedLines - change.RemovedLines;
        if (composed >= 0 && last >= composed)
        {
            if (first >= composed + covered)
            {
                first += added;
            }
            else
            {
                // On the lines the composition is on: they are read from the document again.
                first = Math.Min(first, composed);
                int lines = Math.Max(last, composed + covered - 1) - first + 1;
                _layout.EditParagraphs(first, lines + added, lines + moved + _source.AddedParagraphs, 0);
                return;
            }
        }

        _layout.EditParagraphs(first, change.RemovedLines + 1, change.InsertedLines + 1, change.Start - _source.Document.GetLineStart(change.FirstLine));
    }

    /// <summary>Shows what is composed now, the document unchanged.</summary>
    public void OnComposed(Composition? composition)
    {
        int composed = _source.ComposedParagraph, covered = _source.CoveredLines;
        Show(composition);
        if (composed >= 0)
            _layout.EditParagraphs(composed, 1, _source.ComposedParagraph >= 0 ? 1 : covered, 0);
        else if (composition is not null)
            _layout.EditParagraphs(_source.ComposedParagraph, _source.CoveredLines, 1, 0);
    }

    private void Show(Composition? composition)
    {
        if (composition is { } shown)
            _source.Compose(shown);
        else
            _source.EndComposition();
    }

    /// <summary>Shapes the lines in a view (layout coordinates) and lays out what changed; whether the rows moved.</summary>
    public bool LayOut(double top, double bottom)
    {
        if (TextSystem is not { } system)
            return false;
        bool wrap = float.IsFinite(WrapWidth);
        var options = new TextLayoutOptions(Font, Size)
        {
            Features = Features,
            Direction = TextDirection.LeftToRight, // Code reads left to right; a line of right-to-left text keeps its runs' order inside.
            MaxWidth = wrap ? WrapWidth : float.PositiveInfinity,
            Wrapping = wrap ? TextWrapping.Wrap : TextWrapping.NoWrap,
            LineHeight = LineHeight,
            TabWidth = SpaceAdvance * TabSize,
            SpacingTrim = TextSpacingTrim.SpaceAll, // Code keeps every full-width mark its square, so columns line up.
        };
        if (options != _options)
        {
            _options = options;
            _layout.InvalidateAll();
        }

        int rows = TotalRows;
        _layout.SetViewRange(top, bottom);
        _layout.Layout(system, options);
        _laidOut = true;
        return TotalRows != rows;
    }

    /// <summary>The line (paragraph) shown on a row, and which of its rows that is.</summary>
    public int LineAt(int row, out int rowInLine)
    {
        if (!_laidOut)
        {
            rowInLine = 0;
            return Math.Clamp(row, 0, _source.ParagraphCount - 1);
        }

        double y = (row + 0.5) * LineHeight;
        int line = _layout.ParagraphAtY(y);
        rowInLine = Math.Max(0, (int)((y - _layout.ParagraphTop(line)) / LineHeight));
        return line;
    }

    /// <summary>The row a line starts on.</summary>
    public int RowOf(int line) => _laidOut ? (int)Math.Round(_layout.ParagraphTop(line) / LineHeight) : line;

    /// <summary>A line's layout, shaped now if it is not.</summary>
    public ParagraphLayout Line(int line) => _layout.Paragraph(line);

    /// <summary>The number of rows a line wraps into, shaping it.</summary>
    public int RowsOf(int line) => _laidOut ? Math.Max(1, _layout.Paragraph(line).LineCount) : 1;

    /// <summary>The caret at an offset: its row and its x within the text.</summary>
    public int RowAndX(int offset, out float x)
    {
        if (!_laidOut)
        {
            int line = _source.ParagraphOf(offset);
            x = (offset - _source.ParagraphStart(line)) * SpaceAdvance;
            return line;
        }

        Rect caret = _layout.CaretRect(new TextPosition(offset));
        x = caret.X;
        return (int)Math.Round(caret.Y / LineHeight);
    }

    /// <summary>
    /// The offset nearest a point of the text (x from the text's left, y from its top). At the end of a wrapped row, the
    /// offset before its last character, so that the caret stays on the row: the editor's offsets carry no affinity.
    /// </summary>
    public int OffsetAt(Point point) => _laidOut ? OnRow(_layout.HitTest(point)) : 0;

    /// <summary>A position as an offset that shows on the same row: one before a wrapped row's end.</summary>
    public static int OnRow(TextPosition position) => position.IsUpstream && position.Index > 0 ? position.Index - 1 : position.Index;
}
