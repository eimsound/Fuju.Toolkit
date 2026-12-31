using Fuju.Accessibility;
using Fuju.Typography;

namespace Fuju.Editor;

/// <summary>
/// What assistive technology sees: a multi-line text input with its selection and whether it is read-only, and its text
/// line by line through Fuju's public <see cref="Accessibility.SemanticText"/>: the rows near the view, wrapped as the
/// editor shows them, and the lines holding the selection's ends, so that a screen reader reads by character, word and
/// line and shows where each is, in a document of any length.
/// </summary>
public sealed partial class CodeEditorNode
{
    private EditorSemanticText? _semanticText;

    /// <inheritdoc/>
    protected override SemanticRole SemanticRoleHint => SemanticRole.MultilineTextInput;

    /// <inheritdoc/>
    protected override SemanticText? SemanticText => _semanticText ??= new EditorSemanticText(this);

    /// <inheritdoc/>
    protected override void DescribeSemantics(SemanticsBuilder semantics)
    {
        EditorSelection s = _model.ShownPrimary;
        semantics.RoleDescription(EditorStrings.Current.RoleDescription)
            .TextSelection(s.Anchor, s.Caret)
            .ReadOnly(IsReadOnly);
        if (_shownDiagnostic is not null)
            semantics.Description(_diagnosticMessage!.Content);
        semantics.Actions(IsReadOnly
            ? SemanticActions.SetTextSelection
            : SemanticActions.SetTextSelection | SemanticActions.SetValue | SemanticActions.ReplaceSelectedText);
    }

    /// <summary>The lines changed where the editor's own layout does not run: an edit, a scroll, the view resized.</summary>
    private void InvalidateSemanticText() => _semanticText?.Invalidate();

    /// <inheritdoc/>
    protected override bool PerformSemanticAction(in SemanticActionRequest request)
    {
        switch (request.Action)
        {
            case SemanticAction.SetTextSelection:
                _model.SelectShown(Math.Max(0, request.SelectionAnchor), Math.Max(0, request.SelectionFocus));
                RevealCaret();
                return true;
            case SemanticAction.SetValue when !IsReadOnly && request.Text is { } text:
                _model.Replace(0, _model.Document.Rope.Length, text, selectAfter: true);
                return true;
            case SemanticAction.ReplaceSelectedText when !IsReadOnly && request.Text is { } text:
                _model.CommitCompositionAsItStands();
                EditorSelection s = _model.Primary;
                _model.Replace(s.Start, s.End, text, selectAfter: true);
                RevealCaret();
                return true;
            default:
                return base.PerformSemanticAction(request);
        }
    }

    /// <summary>The editor's rows as lines, in the editor's own coordinates, as the view shows them scrolled.</summary>
    private sealed class EditorSemanticText(CodeEditorNode editor) : SemanticText
    {
        private EditorText Text => editor._text;

        // Nothing until the text is laid out with every line of the text (an edit not yet laid out).
        public override TextSource? Source =>
            Text.IsReady && Text.Layout.ParagraphCount == Text.Source.ParagraphCount ? Text.Source : null;

        // The lines of the rows in view and a view's height on either side; never the whole of a long document.
        protected override (int First, int Last) ExposedParagraphs
        {
            get
            {
                editor._surface.VisibleRows(out int first, out int last);
                int margin = last - first + 1;
                int lines = Text.Source.ParagraphCount;
                int top = Text.LineAt(Math.Max(0, first - margin), out _);
                int bottom = Text.LineAt(Math.Min(Text.TotalRows - 1, last + margin), out _);
                return (top, Math.Min(lines, bottom + 1));
            }
        }

        protected override int GetAnnotations(int paragraph, Span<TextAnnotation> annotations)
        {
            EditorModel model = editor._model;
            int start = Text.Source.ParagraphStart(paragraph);
            int end = start + Text.Source.ParagraphText(paragraph).Length;
            int count = 0;
            foreach (TextAnnotation item in editor.Document.DiagnosticsIn(model.ToDocument(start), model.ToDocument(end) + 1))
            {
                if (!model.TryShow(item, out int from, out int to))
                    continue;
                if (count < annotations.Length)
                    annotations[count] = new TextAnnotation(from, to, item.Kind, item.Note);
                count++;
            }

            return count;
        }

        protected override int LineCount(int paragraph) => Text.RowsOf(paragraph);

        protected override int LineStart(int paragraph, int line) => Text.Line(paragraph).LineAt(line).Start;

        protected override Rect LineBounds(int paragraph, int line)
        {
            ParagraphLayout laid = Text.Line(paragraph);
            LayoutLine row = laid.LineAt(line);
            Point origin = Origin;
            double top = Text.Layout.ParagraphTop(paragraph) + row.Top;
            return new Rect(origin.X, origin.Y + (float)(top - editor._scroll.ScrollOffset.Y), row.FullWidth, editor._lineHeight);
        }

        protected override (float Left, float Width) CharacterBounds(int paragraph, int line, int start, int end)
        {
            float x0 = Text.Layout.CaretRect(new TextPosition(start)).X;
            float x1 = Text.Layout.CaretRect(new TextPosition(end, TextAffinity.Upstream)).X; // This row's end, not the next row's start.
            return (Origin.X + MathF.Min(x0, x1), MathF.Abs(x1 - x0));
        }

        // Where the text's left edge and top are in the editor: the view's place, the padding, the horizontal scroll.
        private Point Origin
        {
            get
            {
                Rect view = editor._scroll.Bounds;
                return new Point(view.X + TextPadding - editor._scroll.ScrollOffset.X, view.Y + TopPadding);
            }
        }
    }
}
