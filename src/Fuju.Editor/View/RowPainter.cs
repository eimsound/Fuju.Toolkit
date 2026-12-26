using Fuju.Accessibility;
using Fuju.Typography;

namespace Fuju.Editor;

/// <summary>
/// Paints one visual row through the editor's <see cref="TextLayout"/>: the current line's band, find matches, the
/// matching brackets, selections, the text in its token colours (each colour a range the layout paints), selected text
/// in high contrast, and an input method's composition, underlined as the system does.
/// </summary>
internal static class RowPainter
{
    /// <summary>Paints a row.</summary>
    /// <param name="editor">The editor.</param>
    /// <param name="context">The chunk's paint context.</param>
    /// <param name="row">The row.</param>
    /// <param name="originY">The layout y at the chunk's top: the rows above it, in line heights.</param>
    /// <param name="left">The leftmost x in sight, in the chunk's coordinates.</param>
    /// <param name="right">The rightmost.</param>
    public static void Paint(CodeEditorNode editor, PaintContext context, int row, double originY, float left, float right)
    {
        EditorText text = editor.Text;
        TextLayout layout = text.Layout;
        Theme theme = context.Theme;
        int line = text.LineAt(row, out int rowInLine);
        ParagraphLayout laid = text.Line(line);
        if (laid.LineCount == 0)
            return;
        rowInLine = Math.Min(rowInLine, laid.LineCount - 1);
        LayoutLine shown = laid.LineAt(rowInLine);
        int lineStart = layout.ParagraphStart(line);
        int start = lineStart + shown.Start;
        int end = lineStart + shown.End;
        bool lastRow = rowInLine == laid.LineCount - 1;
        int afterBreak = lastRow ? lineStart + laid.Length + 1 : end; // The line break, which a selection across it takes.
        var origin = new Point(CodeEditorNode.TextPadding, 0);
        float top = (float)((row * (double)editor.LineHeight) - originY);
        float height = editor.LineHeight;
        float fill = MathF.Max(0, left);
        IReadOnlyList<EditorSelection> selections = editor.Model.Selections;

        // The band of a line that holds a caret.
        if (editor.HighlightCurrentLine)
        {
            for (int i = 0; i < selections.Count; i++)
            {
                EditorSelection s = selections[i];
                if (s.IsEmpty && s.Caret >= lineStart && s.Caret <= lineStart + laid.Length)
                {
                    context.FillRect(new Rect(fill, top, right - fill, height), theme.Get(EditorTokens.CurrentLine));
                    break;
                }
            }
        }

        // Find matches.
        FindModel find = editor.Find;
        if (editor.IsFindBarOpen && find.Query.Length > 0)
        {
            int current = find.Current;
            Color match = theme.Get(EditorTokens.FindMatch), currentMatch = theme.Get(EditorTokens.CurrentFindMatch);
            for (int i = find.FirstEndingAfter(start); i < find.Count && find.StartOf(i) < Math.Max(end, start + 1); i++)
            {
                int a = Math.Max(find.StartOf(i), start), b = Math.Min(find.StartOf(i) + find.LengthOf(i), end);
                if (b > a)
                    layout.PaintSelectionBackground(context, origin, a, b, i == current ? currentMatch : match, originY);
            }
        }

        // The bracket beside the caret and its match.
        PaintBracket(context, layout, editor.BracketOffset, start, end, origin, originY);
        PaintBracket(context, layout, editor.BracketMatchOffset, start, end, origin, originY);

        // Selections, with a sliver past the line's end where one takes the line break.
        Color selection = theme.Get(editor.IsFocused ? EditorTokens.Selection : EditorTokens.InactiveSelection);
        int first = FirstSelectionEndingAtOrAfter(selections, start);
        for (int i = first; i < selections.Count; i++)
        {
            EditorSelection s = selections[i];
            if (s.Start > end)
                break;
            if (s.IsEmpty)
                continue;
            int a = Math.Max(s.Start, start), b = Math.Min(s.End, afterBreak);
            if (b > a)
                layout.PaintSelectionBackground(context, origin, a, b, selection, originY);
        }

        // The text, in the columns in sight.
        int textStart = start, textEnd = end;
        VisibleRange(laid, rowInLine, lineStart, left - CodeEditorNode.TextPadding, right - CodeEditorNode.TextPadding, ref textStart, ref textEnd);
        if (textEnd > textStart)
        {
            editor.Model.States.Tokenize(line, editor.Tokens);
            PaintTokens(editor, context, layout, lineStart, textStart, textEnd, origin, originY);
            if (theme.Variant == ThemeVariant.HighContrast)
            {
                // Selected text in the system's colour for it; elsewhere selected text keeps its syntax colours.
                Color selectedText = theme.Get(EditorTokens.SelectedText);
                for (int i = first; i < selections.Count && selections[i].Start < textEnd; i++)
                {
                    int a = Math.Max(selections[i].Start, textStart), b = Math.Min(selections[i].End, textEnd);
                    if (b > a)
                        layout.PaintSelectedText(context, origin, a, b, selectedText, originY);
                }
            }
        }

        if (!editor.Document.Diagnostics.IsEmpty)
            PaintDiagnostics(editor, context, laid, rowInLine, lineStart, textStart, textEnd, afterBreak, top + height);

        // An input method's composition, underlined.
        EditorModel model = editor.Model;
        if (model.IsComposing && model.CompositionLength > 0)
        {
            int a = Math.Max(model.CompositionStart, start);
            int b = Math.Min(model.CompositionStart + model.CompositionLength, end);
            if (b > a)
                layout.PaintComposition(context, origin, a, b - a, default, theme.Get(EditorTokens.Foreground), originY);
        }
    }

    private static void PaintDiagnostics(CodeEditorNode editor, PaintContext context, ParagraphLayout laid, int row,
        int lineStart, int start, int end, int afterBreak, float bottom)
    {
        // Ours: keep the wave and its stroke within the row, giving a point or a line break one space of ink.
        const float thickness = 1;
        float y = bottom - (2 * thickness);
        float space = editor.Text.SpaceAdvance;
        bool includesBreak = afterBreak == end + 1 && row == laid.LineCount - 1;
        Span<float> extents = stackalloc float[32]; // As many visual stretches as TextLayout uses for a selection.
        foreach (TextAnnotation item in editor.Document.DiagnosticsIn(start, includesBreak ? afterBreak : end))
        {
            Color color = context.Theme.Get(EditorTokens.Diagnostic(item.Kind));
            if (item.Start == item.End)
            {
                float x = laid.CaretX(row, item.Start - lineStart);
                context.DrawUnderline(CodeEditorNode.TextPadding + x, y, space, thickness, color, wavy: true);
                continue;
            }

            int a = Math.Max(start, item.Start), b = Math.Min(end, item.End);
            if (a < b)
            {
                int count = laid.GetRangeExtents(row, a - lineStart, b - lineStart, extents);
                for (int i = 0; i < count; i++)
                {
                    float x = extents[2 * i];
                    float width = extents[(2 * i) + 1] - x;
                    context.DrawUnderline(CodeEditorNode.TextPadding + x, y, width > 0 ? width : space, thickness, color, wavy: true);
                }
            }

            if (includesBreak && item.End > end)
                context.DrawUnderline(CodeEditorNode.TextPadding + laid.LineAt(row).FullWidth, y, space, thickness, color, wavy: true);
        }
    }

    /// <summary>The text's runs of one colour: each token's, and the text between tokens in the plain colour.</summary>
    private static void PaintTokens(CodeEditorNode editor, PaintContext context, TextLayout layout, int lineStart, int start, int end,
        Point origin, double originY)
    {
        Theme theme = context.Theme;
        ReadOnlySpan<Token> tokens = editor.Tokens.Tokens;
        Color plain = theme.Get(EditorTokens.Token(TokenKind.Text));
        int runStart = start, at = start;
        Color runColor = plain;
        for (int t = 0; t < tokens.Length && at < end; t++)
        {
            int a = lineStart + tokens[t].Start, b = a + tokens[t].Length;
            if (b <= at)
                continue;
            if (a > at)
                Extend(Math.Min(a, end), plain);
            Extend(Math.Min(b, end), theme.Get(EditorTokens.Token(tokens[t].Kind)));
        }

        Extend(end, plain);
        if (at > runStart)
            layout.Paint(context, origin, runColor, runStart, at, originY);

        // Takes the text up to an index in a colour, painting the run before it when the colour changes.
        void Extend(int to, Color color)
        {
            if (to <= at)
                return;
            if (color != runColor && at > runStart)
            {
                layout.Paint(context, origin, runColor, runStart, at, originY);
                runStart = at;
            }

            runColor = color;
            at = to;
        }
    }

    /// <summary>
    /// Narrows a row's range to the characters between two x positions (from the text's left), for a long line of which
    /// only a part is in sight. A row with right-to-left runs, whose characters in sight need not be one range, is kept whole.
    /// </summary>
    private static void VisibleRange(ParagraphLayout laid, int rowInLine, int lineStart, float left, float right, ref int start, ref int end)
    {
        LayoutLine shown = laid.LineAt(rowInLine);
        if (shown.FullWidth <= right - left)
            return;
        foreach (VisualRun run in laid.RunsOf(shown))
        {
            if (run.IsRightToLeft)
                return;
        }

        // A character beside each edge too, for a glyph that reaches into sight (an italic's overhang, a wide one).
        start = Math.Max(start, lineStart + laid.HitTest(rowInLine, left) - 2);
        end = Math.Min(end, lineStart + laid.HitTest(rowInLine, right) + 2);
    }

    private static void PaintBracket(PaintContext context, TextLayout layout, int offset, int start, int end, Point origin, double originY)
    {
        if (offset < start || offset >= end)
            return;
        Span<Rect> rects = stackalloc Rect[2];
        int n = layout.GetRangeRects(offset, offset + 1, rects, originY);
        Color color = context.Theme.Get(EditorTokens.BracketMatch);
        for (int i = 0; i < n; i++)
            context.FillRect(new Rect(origin.X + rects[i].X, origin.Y + rects[i].Y, rects[i].Width, rects[i].Height), color);
    }

    private static int FirstSelectionEndingAtOrAfter(IReadOnlyList<EditorSelection> selections, int offset)
    {
        int low = 0, high = selections.Count;
        while (low < high)
        {
            int mid = (low + high) >>> 1;
            if (selections[mid].End < offset)
                low = mid + 1;
            else
                high = mid;
        }

        return low;
    }
}
