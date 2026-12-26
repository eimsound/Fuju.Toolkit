using Fuju.Accessibility;
using Fuju.Typography;

namespace Fuju.Editor;

public sealed partial class EditorStrings
{
    /// <summary>The original side of a comparison.</summary>
    public string OriginalText { get; init; } = "Original text";

    /// <summary>The modified side of a comparison.</summary>
    public string ModifiedText { get; init; } = "Modified text";

    /// <summary>The annotation on a removed line.</summary>
    public string RemovedLine { get; init; } = "Removed line";

    /// <summary>The annotation on an added line.</summary>
    public string AddedLine { get; init; } = "Added line";

    /// <summary>Keyboard instructions for a comparison.</summary>
    public string DiffKeys { get; init; } = "F6 switches sides. F7 moves to the next change, Shift+F7 to the previous one.";
}

public sealed partial class DiffEditorNode
{
    private SideText? _semanticText;

    /// <inheritdoc/>
    protected override SemanticRole SemanticRoleHint => SemanticRole.MultilineTextInput;

    /// <inheritdoc/>
    protected override SemanticText SemanticText => _semanticText ??= new SideText(this);

    /// <inheritdoc/>
    protected override void DescribeSemantics(SemanticsBuilder semantics)
    {
        EditorStrings strings = EditorStrings.Current;
        semantics.ReadOnly(true).TextSelection(Selection.Anchor, Selection.Caret).Actions(SemanticActions.SetTextSelection)
            .RoleDescription(IsOriginal ? strings.OriginalText : strings.ModifiedText).Description(strings.DiffKeys);
    }

    /// <inheritdoc/>
    protected override bool PerformSemanticAction(in SemanticActionRequest request)
    {
        if (request.Action != SemanticAction.SetTextSelection || !IsEffectivelyEnabled)
            return base.PerformSemanticAction(request);
        Select(IsOriginal, request.SelectionAnchor, request.SelectionFocus);
        return true;
    }

    // Expose the source being read, in the same coordinates as the clipboard and the platform's movement keys.
    private sealed class SideText(DiffEditorNode view) : SemanticText
    {
        private EditorText Text => view._active.Text;
        private int[] Slots => view.Slots(view._active);
        private float Left => view._scroll.Bounds.X + view.TextLeft(view._active);

        public override TextSource? Source => Text.IsReady ? Text.Source : null;

        protected override (int First, int Last) ExposedParagraphs
        {
            get
            {
                float y = view._scroll.ScrollOffset.Y;
                int first = Array.BinarySearch(Slots, view.SlotAt(y));
                int last = Array.BinarySearch(Slots, view.SlotAt(y + view._scroll.ViewportSize.Height));
                return (first < 0 ? ~first : first, last < 0 ? ~last : last + 1);
            }
        }

        protected override int LineCount(int paragraph) => Text.RowsOf(paragraph);

        protected override int LineStart(int paragraph, int line) => Text.Line(paragraph).LineAt(line).Start;

        protected override Rect LineBounds(int paragraph, int line)
        {
            int top = Slots.Length == 0 ? 0 : view._rows.Top(Slots[paragraph]);
            float y = view._scroll.Bounds.Y + (top + line) * view._height - view._scroll.ScrollOffset.Y;
            return new Rect(Left, y, Text.Line(paragraph).LineAt(line).FullWidth, view._height);
        }

        protected override (float Left, float Width) CharacterBounds(int paragraph, int line, int start, int end)
        {
            float x0 = Text.Layout.CaretRect(new TextPosition(start)).X;
            float x1 = Text.Layout.CaretRect(new TextPosition(end, TextAffinity.Upstream)).X;
            return (Left + Math.Min(x0, x1), Math.Abs(x1 - x0));
        }

        protected override int GetAnnotations(int paragraph, Span<TextAnnotation> annotations)
        {
            if (Slots.Length == 0 || view._rows[Slots[paragraph]].Change < 0)
                return 0;
            int start = Text.Source.ParagraphStart(paragraph);
            int end = start + Text.Source.ParagraphText(paragraph).Length;
            if (end == start)
                return 0;
            if (!annotations.IsEmpty)
                annotations[0] = new TextAnnotation(start, end, TextAnnotationKind.Information,
                    view.IsOriginal ? EditorStrings.Current.RemovedLine : EditorStrings.Current.AddedLine);
            return 1;
        }
    }
}
