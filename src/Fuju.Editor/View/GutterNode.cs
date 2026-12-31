using Fuju.Accessibility;
using Fuju.Editing;
using Fuju.Input;
using Fuju.Platform;
using Fuju.Typography;

namespace Fuju.Editor;

/// <summary>
/// The line numbers beside the text, at the editor's start edge: painted for the rows in sight from glyphs of the ten
/// digits shaped once, so scrolling repaints them without allocating. A press selects the line, a drag the lines it
/// crosses.
/// </summary>
internal sealed class GutterNode : Node
{
    private readonly CodeEditorNode _editor;
    private readonly ShapedGlyph[] _digits = new ShapedGlyph[10];
    private float _digitAdvance = 8;
    private bool _hasDigits;
    private int _anchorLine = -1;

    public GutterNode(CodeEditorNode editor)
    {
        _editor = editor;
        this.OnPointerPressed(OnPressed).Draggable(OnDrag, pointers: DragPointers.Mouse | DragPointers.Pen);
        _edge = new EdgeScroller(this, SelectToWindowPoint);
    }

    private readonly EdgeScroller _edge;

    /// <summary>Whether a press or a drag on the numbers is selecting lines.</summary>
    public bool IsSelecting => _anchorLine >= 0;

    public void ShapeDigits(ITextSystem system, FontId font, float size)
    {
        var buffer = new GlyphBuffer(16);
        // Tabular figures, so that every digit takes the same advance whatever the family.
        system.ShapeRun("0123456789", new ShapingRun(0, 10, font, size, 0, null, FontFeatures.TabularFigures), buffer);
        ReadOnlySpan<ShapedGlyph> glyphs = buffer.Glyphs;
        _hasDigits = glyphs.Length == 10;
        if (_hasDigits)
        {
            for (int i = 0; i < 10; i++)
            {
                _digits[i] = glyphs[i];
                _digits[i].X = 0;
                _digits[i].Cluster = 0;
            }
        }

        _digitAdvance = buffer.RunCount > 0 ? buffer.RunWidths[0] / 10 : size * 0.6f;
        InvalidatePaint();
    }

    public void InvalidateLayoutFromEditor() => _editor.UpdateGutterWidth();

    /// <summary>Wide enough for the largest line number (at least two digits), with padding at each side.</summary>
    public float PreferredWidth(float padding) => (Digits(_editor.Model.Document.Rope.LineCount) * _digitAdvance) + (2 * padding);

    internal static int Digits(int number) => Math.Max(2, number < 10 ? 1 : (int)Math.Floor(Math.Log10(number)) + 1);

    /// <inheritdoc/>
    protected override Size MeasureContent(LayoutPass pass, in Constraints constraints, in Edges padding) => constraints.Constrain(default);

    /// <inheritdoc/>
    protected override void PaintContent(PaintContext context)
    {
        Theme theme = context.Theme;
        Color normal = theme.Get(EditorTokens.LineNumber), current = theme.Get(EditorTokens.CurrentLineNumber);
        CodeDocument document = _editor.Model.Document;
        float scrollY = _editor.ScrollView.ScrollOffset.Y;
        float right = Bounds.Width - CodeEditorNode.GutterPadding;
        EditorModel model = _editor.Model;
        DocumentTextSource source = _editor.Text.Source;
        _editor.Surface.VisibleRows(out int first, out int last);
        Span<ShapedGlyph> glyphs = stackalloc ShapedGlyph[10];
        if (context.PushClip(new Rect(0, 0, Bounds.Width, Bounds.Height), default))
        {
            for (int row = first; row <= last; row++)
            {
                int line = _editor.Text.LineAt(row, out int rowInLine);
                if (rowInLine != 0)
                    continue;
                float top = _editor.RowTop(row) - scrollY;
                if (!document.Diagnostics.IsEmpty)
                    PaintDiagnostics(context, document, source.LineOf(line), top);
                if (!_hasDigits)
                    continue;
                int number = line + 1;
                int count = 0;
                for (int n = number; n > 0 || count == 0; n /= 10)
                    count++;
                for (int i = count - 1, n = number; i >= 0; i--, n /= 10)
                {
                    glyphs[i] = _digits[n % 10];
                    glyphs[i].X = i * _digitAdvance;
                }

                bool isCurrent = false;
                for (int i = 0; i < model.Selections.Count; i++)
                {
                    int caretLine = source.ParagraphOf(model.ShownSelection(i).Caret);
                    if (caretLine == line)
                    {
                        isCurrent = true;
                        break;
                    }
                }

                float baseline = top + ((_editor.LineHeight - (_editor.Ascent + _editor.Descent)) / 2) + _editor.Ascent;
                context.DrawGlyphs(glyphs[..count], new Point(right - (count * _digitAdvance), baseline), _editor.FontSize, isCurrent ? current : normal);
            }

            context.PopClip();
        }
    }

    private void PaintDiagnostics(PaintContext context, CodeDocument document, int line, float top)
    {
        int start = document.GetLineStart(line);
        TextAnnotationKind? strongest = null;
        foreach (TextAnnotation item in document.DiagnosticsIn(start, document.LineEnd(line, start) + 1))
        {
            if (item.Kind == TextAnnotationKind.Error)
            {
                strongest = item.Kind;
                break;
            }
            if (strongest is null || item.Kind == TextAnnotationKind.Warning)
                strongest = item.Kind;
        }

        if (strongest is not { } kind)
            return;

        // Ours: one, two or three strokes in the outer padding distinguish severities even in one colour.
        int count = kind == TextAnnotationKind.Error ? 3 : kind == TextAnnotationKind.Warning ? 2 : 1;
        float unit = MathF.Min(CodeEditorNode.GutterPadding / 6, _editor.LineHeight / 6);
        float centre = IsRightToLeft ? Bounds.Width - (CodeEditorNode.GutterPadding / 2) : CodeEditorNode.GutterPadding / 2;
        float y = top + ((_editor.LineHeight - unit) / 2) - ((count - 1) * unit);
        Color color = context.Theme.Get(EditorTokens.Diagnostic(kind));
        for (int i = 0; i < count; i++)
            context.FillRect(new Rect(centre - (2 * unit), y + (2 * unit * i), 4 * unit, unit), color);
    }

    private int LineAt(float y)
    {
        // y is the gutter's own: the text's view beside it scrolls the same rows.
        CodeDocument document = _editor.Model.Document;
        int row = (int)MathF.Floor((y + _editor.ScrollView.ScrollOffset.Y - CodeEditorNode.TopPadding) / _editor.LineHeight);
        int total = _editor.Text.TotalRows;
        return _editor.Text.LineAt(Math.Clamp(row, 0, Math.Max(0, total - 1)), out _);
    }

    private void OnPressed(PointerEventArgs e)
    {
        if (e.Button != PointerButton.Primary)
            return;
        _editor.Model.CommitCompositionAsItStands();
        int line = LineAt(e.Position.Y);
        int anchor = (e.Modifiers & KeyModifiers.Shift) != 0 ? _editor.Model.LineOf(_editor.Model.Primary.Anchor) : line;
        _anchorLine = e.PointerType == PointerType.Touch ? -1 : anchor; // A finger's press is a tap; its drag pans.
        SelectLines(anchor, line);
        e.Handled = true;
    }

    private void OnDrag(DragEventArgs e)
    {
        if (_anchorLine < 0)
            return;
        if (e.Phase is DragPhase.Started or DragPhase.Moved)
        {
            // Beyond the top or the bottom, the text's view scrolls on and the lines follow its edge.
            SelectToWindowPoint(_edge.Track(e.WindowPosition, from: _editor.ScrollView));
            return;
        }

        _edge.Stop();
        _anchorLine = -1;
    }

    private void SelectToWindowPoint(Point window)
    {
        if (_anchorLine >= 0)
            SelectLines(_anchorLine, LineAt(PointFromWindow(window).Y));
    }

    private void SelectLines(int anchorLine, int line)
    {
        EditorModel model = _editor.Model;
        int lineCount = model.Document.Rope.LineCount;
        int first = Math.Min(anchorLine, line), last = Math.Max(anchorLine, line);
        int start = model.LineStart(first);
        int end = last + 1 < lineCount ? model.LineStart(last + 1) : model.Document.Rope.Length;
        if (line < anchorLine)
            model.SetSelection(end, start);
        else
            model.SetSelection(start, end);
    }
}
