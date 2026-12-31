using Fuju.Typography;

namespace Fuju.Editor;

public sealed partial class DiffEditorNode
{
    private void PaintRows(PaintContext context)
    {
        float top = _scroll.ScrollOffset.Y, bottom = top + _scroll.ViewportSize.Height;
        int first = SlotAt(top), last = SlotAt(bottom);
        for (int slot = first; slot <= last; slot++)
        {
            var (a, b, change) = _rows[slot];
            float y = _rows.Top(slot) * _height;
            if (a >= 0 && (!Inline || b < 0 || IsOriginal))
                PaintLine(context, _original, a, change >= 0, y, top, bottom);
            if (b >= 0 && (!Inline || a < 0 || !IsOriginal))
                PaintLine(context, _modified, b, change >= 0, y, top, bottom);
        }
        if (!Inline)
            context.FillRect(new Rect(ColumnWidth, top, 1, bottom - top), context.Theme.Get(EditorTokens.Border));
        if (IsFocused && IsEffectivelyEnabled && _active.Document.Length != 0)
        {
            Rect caret = Caret;
            context.FillRect(caret, context.Theme.Get(EditorTokens.Caret));
        }
    }

    private Rect Caret => CaretAt(Selection.Caret);

    /// <summary>The caret at an offset of the active side, in the surface's coordinates.</summary>
    private Rect CaretAt(int offset)
    {
        if (!_active.Text.IsReady)
            return default;
        float x = _active.Text.Layout.CaretRect(new TextPosition(offset)).X;
        return new Rect(TextLeft(_active) + x, TopOf(offset), 1, _height);
    }

    private void PaintLine(PaintContext context, Side side, int line, bool changed, float y, float top, float bottom)
    {
        Theme theme = context.Theme;
        TextLayout layout = side.Text.Layout;
        ParagraphLayout paragraph = side.Text.Line(line);
        int first = Math.Max(0, (int)((top - y) / _height));
        int last = Math.Min(paragraph.LineCount - 1, (int)((bottom - y) / _height));
        float left = Left(side);
        if (first > last || !context.PushClip(new Rect(left, y, ColumnWidth, paragraph.LineCount * _height), default))
            return;

        if (changed)
        {
            bool added = side == _modified;
            Color fill = theme.Get(added ? EditorTokens.AddedLineBackground : EditorTokens.RemovedLineBackground);
            Color ink = theme.Get(added ? EditorTokens.AddedLineMarker : EditorTokens.RemovedLineMarker);
            context.FillRect(new Rect(left, y, ColumnWidth, paragraph.LineCount * _height), fill);
            // Keep a sign in sight even in the middle of a long wrapped line.
            float centre = left + (IsRightToLeft ? ColumnWidth - Gutter / 2 : Gutter / 2);
            // Ours: centre a half-gutter sign with a two-pixel stroke, thinning it to keep the arms distinct.
            float radius = Gutter / 4;
            float halfStroke = MathF.Min(1, radius / 3);
            for (int i = first; i <= last; i++)
            {
                float middle = y + ((i + 0.5f) * _height);
                context.FillRect(new Rect(centre - radius, middle - halfStroke, radius * 2, halfStroke * 2), ink);
                if (added)
                    context.FillRect(new Rect(centre - halfStroke, middle - radius, halfStroke * 2, radius * 2), ink);
            }
        }

        int lineStart = layout.ParagraphStart(line);
        int start = lineStart + paragraph.LineAt(first).Start;
        int end = lineStart + paragraph.LineAt(last).End;
        int after = last == paragraph.LineCount - 1 && line < side.Document.LineCount - 1 ? end + 1 : end;
        int a = Math.Max(start, Selection.Start), b = Math.Min(after, Selection.End);
        bool selected = side == _active && b > a;
        var origin = new Point(TextLeft(side), y);
        double originY = layout.ParagraphTop(line);
        if (selected)
            layout.PaintSelectionBackground(context, origin, a, b, theme.Get(IsFocused ? EditorTokens.Selection : EditorTokens.InactiveSelection), originY);
        if (end > start)
            layout.Paint(context, origin, theme.Get(EditorTokens.Foreground), start, end, originY);
        if (selected && theme.Variant == ThemeVariant.HighContrast)
            layout.PaintSelectedText(context, origin, a, b, theme.Get(EditorTokens.SelectedText), originY);
        context.PopClip();
    }
}
