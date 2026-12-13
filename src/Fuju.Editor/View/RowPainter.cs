using Fuju.Typography;

namespace Fuju.Editor;

/// <summary>Paints one visual row: the current line's band, selections, find matches, the matching brackets, the text in its token colours, and the composition's underline.</summary>
internal static class RowPainter
{
    public static void Paint(CodeEditorNode editor, PaintContext context, int row, float top, float left, float right)
    {
        CodeDocument document = editor.Model.Document;
        Theme theme = context.Theme;
        int line = editor.Rows.LineAt(row, out int rowInLine);
        LineLayout layout = editor.Layouts.Get(document, line);
        rowInLine = Math.Min(rowInLine, layout.RowCount - 1);
        int lineStart = document.Rope.LineStart(line);
        int rowStart = layout.RowStart(rowInLine);
        int rowEnd = layout.RowEnd(rowInLine);
        bool lastRow = rowInLine == layout.RowCount - 1;
        int start = lineStart + rowStart, end = lineStart + rowEnd;
        float origin = CodeEditorNode.TextPadding - layout.X[rowStart];
        float height = editor.LineHeight;
        float fill = MathF.Max(0, left);
        float fillWidth = right - fill;
        IReadOnlyList<EditorSelection> selections = editor.Model.Selections;
        bool focused = editor.IsFocused;

        // The band of a line that holds a caret.
        if (editor.HighlightCurrentLine)
        {
            for (int i = 0; i < selections.Count; i++)
            {
                EditorSelection s = selections[i];
                if (s.IsEmpty && s.Caret >= lineStart && s.Caret <= lineStart + layout.Length)
                {
                    context.FillRect(new Rect(fill, top, fillWidth, height), theme.Get(EditorTokens.CurrentLine));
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
                int a = Math.Max(find.StartOf(i), start) - lineStart, b = Math.Min(find.StartOf(i) + find.LengthOf(i), end) - lineStart;
                if (b > a)
                    context.FillRect(new Rect(origin + layout.X[a], top, layout.X[b] - layout.X[a], height), i == current ? currentMatch : match);
            }
        }

        // Selections.
        Color selection = theme.Get(focused ? EditorTokens.Selection : EditorTokens.InactiveSelection);
        int first = FirstSelectionEndingAtOrAfter(selections, start);
        for (int i = first; i < selections.Count; i++)
        {
            EditorSelection s = selections[i];
            if (s.Start > end)
                break;
            if (s.IsEmpty)
                continue;
            int a = Math.Max(s.Start, start) - lineStart, b = Math.Min(s.End, end) - lineStart;
            float x1 = origin + layout.X[a], x2 = origin + layout.X[b];
            if (s.End > end && lastRow)
                x2 += editor.Layouts.SpaceAdvance; // The line break is selected too.
            if (x2 > x1)
                context.FillRect(new Rect(x1, top, x2 - x1, height), selection);
        }

        // The bracket beside the caret and its match.
        PaintBracket(editor, context, editor.BracketOffset, start, end, lineStart, layout, origin, top, height);
        PaintBracket(editor, context, editor.BracketMatchOffset, start, end, lineStart, layout, origin, top, height);

        // The text.
        if (layout.GlyphCount > 0)
        {
            editor.Model.States.Tokenize(line, editor.Tokens);
            PaintGlyphs(editor, context, layout, rowStart, rowEnd, lineStart, origin, top, left, right, first);
        }

        // An input method's composition, underlined.
        EditorModel model = editor.Model;
        if (model.IsComposing && model.CompositionLength > 0)
        {
            int a = Math.Max(model.CompositionStart, start), b = Math.Min(model.CompositionStart + model.CompositionLength, end);
            if (b > a)
            {
                float x1 = origin + layout.X[a - lineStart], x2 = origin + layout.X[b - lineStart];
                float baseline = Baseline(editor, top);
                context.DrawUnderline(x1, baseline + MathF.Max(1, editor.Descent / 2), x2 - x1, 1, theme.Get(EditorTokens.Foreground), false);
            }
        }
    }

    private static float Baseline(CodeEditorNode editor, float top) =>
        top + ((editor.LineHeight - (editor.Ascent + editor.Descent)) / 2) + editor.Ascent;

    private static void PaintBracket(CodeEditorNode editor, PaintContext context, int offset, int start, int end, int lineStart, LineLayout layout,
        float origin, float top, float height)
    {
        if (offset < start || offset >= end)
            return;
        int i = offset - lineStart;
        context.FillRect(new Rect(origin + layout.X[i], top, layout.X[i + 1] - layout.X[i], height), context.Theme.Get(EditorTokens.BracketMatch));
        _ = editor;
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

    /// <summary>The row's glyphs in runs of one colour, those outside the painted columns left out.</summary>
    private static void PaintGlyphs(CodeEditorNode editor, PaintContext context, LineLayout layout, int rowStart, int rowEnd, int lineStart,
        float origin, float top, float left, float right, int firstSelection)
    {
        Theme theme = context.Theme;
        bool highContrast = theme.Variant == ThemeVariant.HighContrast;
        Color selectedText = theme.Get(EditorTokens.SelectedText);
        ReadOnlySpan<Token> tokens = editor.Tokens.Tokens;
        IReadOnlyList<EditorSelection> selections = editor.Model.Selections;
        ReadOnlySpan<ShapedGlyph> glyphs = layout.Glyphs.AsSpan(0, layout.GlyphCount);
        float baseline = Baseline(editor, top);
        float size = editor.FontSize;
        float margin = size * 2;
        int t = 0;
        int s = firstSelection;
        int runStart = -1;
        Color runColor = default;
        for (int g = 0; g < glyphs.Length; g++)
        {
            ShapedGlyph glyph = glyphs[g];
            int cluster = glyph.Cluster;
            float x = origin + glyph.X;
            bool shown = cluster >= rowStart && cluster < rowEnd && x >= left - margin && x <= right + margin;
            if (!shown)
            {
                if (runStart >= 0)
                    context.DrawGlyphs(glyphs[runStart..g], new Point(origin, baseline), size, runColor);
                runStart = -1;
                continue;
            }

            while (t < tokens.Length && tokens[t].Start + tokens[t].Length <= cluster)
                t++;
            TokenKind kind = t < tokens.Length && cluster >= tokens[t].Start ? tokens[t].Kind : TokenKind.Text;
            Color color = theme.Get(EditorTokens.Token(kind));
            if (highContrast)
            {
                int offset = lineStart + cluster;
                while (s < selections.Count && selections[s].End <= offset)
                    s++;
                if (s < selections.Count && selections[s].Start <= offset && offset < selections[s].End)
                    color = selectedText;
            }

            if (runStart >= 0 && color != runColor)
            {
                context.DrawGlyphs(glyphs[runStart..g], new Point(origin, baseline), size, runColor);
                runStart = -1;
            }
            if (runStart < 0)
            {
                runStart = g;
                runColor = color;
            }
        }

        if (runStart >= 0)
            context.DrawGlyphs(glyphs[runStart..], new Point(origin, baseline), size, runColor);
    }
}
