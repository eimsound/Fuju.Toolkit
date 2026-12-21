using Fuju.Accessibility;
using Fuju.Typography;

namespace Fuju.RichText;

/// <summary>What the editor tells assistive technologies: a text input of several lines, its lines and its selection.</summary>
public sealed partial class RichTextNode
{
    private EditorText? _semanticText;

    /// <inheritdoc/>
    protected override SemanticRole SemanticRoleHint => SemanticRole.MultilineTextInput;

    /// <inheritdoc/>
    protected override void DescribeSemantics(SemanticsBuilder semantics)
    {
        base.DescribeSemantics(semantics);
        semantics.RoleDescription(RichTextStrings.Current.RoleDescription).TextSelection(_anchor, _caret.Index).ReadOnly(_readOnly);
        if (!_readOnly)
            semantics.Actions(SemanticActions.SetTextSelection | SemanticActions.ReplaceSelectedText);
        else
            semantics.Actions(SemanticActions.SetTextSelection);
    }

    /// <inheritdoc/>
    protected override bool PerformSemanticAction(in SemanticActionRequest request)
    {
        switch (request.Action)
        {
            case SemanticAction.SetTextSelection: // whole-text indices, whatever line the screen reader named
                Select(request.SelectionAnchor, request.SelectionFocus);
                return true;
            case SemanticAction.ReplaceSelectedText when !_readOnly: // dictation, a correction
                CommitComposition();
                string text = RichTextDocument.Normalize(request.Text ?? "");
                Type(text, EditKind.Other);
                return true;
            default:
                return base.PerformSemanticAction(request);
        }
    }

    /// <inheritdoc/>
    protected override SemanticText SemanticText => _semanticText ??= new EditorText(this);

    /// <summary>The lines as the layout placed them, in the editor's coordinates; the paragraphs in and near the view.</summary>
    private sealed class EditorText(RichTextNode editor) : SemanticText
    {
        private TextLayout Layout => editor._layout;

        // Nothing until every paragraph of the document is laid out (an edit not yet laid out).
        public override TextSource? Source =>
            Layout.ParagraphCount > 0 && Layout.ParagraphCount == editor._document.ParagraphCountUntracked ? editor._source : null;

        protected override (int First, int Last) ExposedParagraphs
        {
            get
            {
                if (Source is null)
                    return (0, 0);
                // The view, and a view's height either side of it, as a reader moves on by line.
                double height = Math.Max(editor._viewport.Height, 1);
                int first = Layout.ParagraphAtY(editor._top - height);
                int last = Layout.ParagraphAtY(editor._top + (2 * height));
                return (first, last + 1);
            }
        }

        // An object reads as its alternate text, in the one place it takes.
        protected override string? ObjectText(int index) => editor._source.ObjectAt(index)?.AlternateText;

        protected override int LineCount(int paragraph) => Math.Max(1, Layout.Paragraph(paragraph).LineCount);

        protected override int LineStart(int paragraph, int line)
        {
            ParagraphLayout laid = Layout.Paragraph(paragraph);
            return laid.LineCount == 0 ? 0 : laid.Lines[line].Start;
        }

        protected override bool IsRightToLeft(int paragraph) => Layout.Paragraph(paragraph).IsRightToLeft;

        protected override Rect LineBounds(int paragraph, int line)
        {
            ParagraphLayout laid = Layout.Paragraph(paragraph);
            Point origin = editor.Origin;
            if (laid.LineCount == 0)
                return new Rect(origin.X, origin.Y + (float)(Layout.ParagraphTop(paragraph) - editor._top), 0, 0);
            LayoutLine row = laid.Lines[line];
            return new Rect(origin.X + Layout.LineLeft(laid, row), origin.Y + (float)(Layout.ParagraphTop(paragraph) - editor._top) + row.Top,
                row.FullWidth, row.Height);
        }

        protected override (float Left, float Width) CharacterBounds(int paragraph, int line, int start, int end)
        {
            float x0 = Layout.CaretRect(new TextPosition(start)).X;
            float x1 = Layout.CaretRect(new TextPosition(end, TextAffinity.Upstream)).X; // this line's end, not the next line's start
            return (editor.Origin.X + MathF.Min(x0, x1), MathF.Abs(x1 - x0));
        }
    }
}
