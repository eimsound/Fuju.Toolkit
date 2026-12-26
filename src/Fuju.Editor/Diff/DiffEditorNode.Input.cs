using Fuju.Editing;
using Fuju.Input;
using Fuju.Platform;
using Fuju.Typography;

namespace Fuju.Editor;

public sealed partial class DiffEditorNode : ITextInputTarget
{
    private static readonly KeyChord s_next = new(Key.FromNamed(NamedKey.F7), KeyModifiers.None);
    private static readonly KeyChord s_previous = new(Key.FromNamed(NamedKey.F7), KeyModifiers.Shift);
    private static readonly KeyChord s_switch = new(Key.FromNamed(NamedKey.F6), KeyModifiers.None);
    private EdgeScroller? _edge;
    private int _anchor;

    private void OnKey(KeyEventArgs e)
    {
        if (e.Handled || !IsEffectivelyEnabled)
            return;
        if (e.Matches(s_next))
            e.Handled = NextChange();
        else if (e.Matches(s_previous))
            e.Handled = PreviousChange();
        else if (e.Matches(s_switch))
        {
            SwitchSide();
            e.Handled = true;
        }
        else if (e.Key != Key.Tab)
            e.Handled = e.InterpretEditingKey();
    }

    private void SwitchSide()
    {
        int slot = CaretSlot;
        Side other = IsOriginal ? _modified : _original;
        int change = _rows[slot].Change;
        int offset;
        if (change >= 0 && other.Document.Length > 0)
        {
            // In inline mode corresponding lines of a replacement occupy different slots.
            DiffHunk h = _hunks[change];
            int within = _active.Model.LineOf(Selection.Caret) - (IsOriginal ? h.OriginalStart : h.ModifiedStart);
            int start = IsOriginal ? h.ModifiedStart : h.OriginalStart;
            int count = IsOriginal ? h.ModifiedCount : h.OriginalCount;
            int line = start + Math.Clamp(within, 0, Math.Max(0, count - 1));
            offset = line < other.Document.LineCount ? other.Document.GetLineStart(line) : other.Document.Length;
        }
        else
            offset = OffsetAt(other, slot, 0, 0);
        Select(!IsOriginal, offset, offset);
    }

    private void AttachPointer()
    {
        _edge = new EdgeScroller(_surface, DragTo);
        _surface.Cursor(CursorShape.Text).OnPointerPressed(OnPress)
            .Draggable(OnDrag, pointers: DragPointers.Mouse | DragPointers.Pen);
        this.ContextMenu([
            UI.MenuFlyoutItem(ControlStrings.Current.Copy, () => Copy()),
            UI.MenuFlyoutItem(ControlStrings.Current.SelectAll, () => Select(IsOriginal, 0, _active.Document.Length)),
        ]);
    }

    private void OnPress(PointerEventArgs e)
    {
        if (e.Button != PointerButton.Primary || !IsEffectivelyEnabled)
            return;
        var (a, b, _) = _rows[SlotAt(e.Position.Y)];
        Side side = Inline
            ? a < 0 ? _modified : b < 0 ? _original : _active
            : (e.Position.X < ColumnWidth) != IsRightToLeft ? _original : _modified;
        int offset = OffsetAt(side, e.Position);
        _anchor = side == _active && (e.Modifiers & KeyModifiers.Shift) != 0 ? Selection.Anchor : offset;
        _active = side;
        _active.Model.SetSelection(_anchor, offset);
        Refresh();
        e.Handled = true;
    }

    private void OnDrag(DragEventArgs e)
    {
        if (e.Phase is DragPhase.Started or DragPhase.Moved)
            DragTo(_edge!.Track(e.WindowPosition));
        else
            _edge!.Stop();
    }

    private void DragTo(Point window)
    {
        _active.Model.SetSelection(_anchor, OffsetAt(_active, _surface.PointFromWindow(window)));
        Refresh();
    }

    private int OffsetAt(Side side, Point point)
    {
        int slot = SlotAt(point.Y);
        int row = (int)(point.Y / _height) - _rows.Top(slot);
        return OffsetAt(side, slot, row, point.X - TextLeft(side));
    }

    private int OffsetAt(Side side, int slot, int row, float x)
    {
        var pair = _rows[slot];
        int line = side == _original ? pair.Original : pair.Modified;
        if (line < 0)
        {
            // The space opposite an insertion or removal is a single position in this document.
            int next = ~Array.BinarySearch(Slots(side), slot);
            return next < Slots(side).Length ? side.Document.GetLineStart(next) : side.Document.Length;
        }
        ParagraphLayout paragraph = side.Text.Line(line);
        if (row >= paragraph.LineCount)
            return side.Model.LineEnd(line);
        return side.Document.GetLineStart(line) + paragraph.HitTest(Math.Max(0, row), x);
    }

    private bool Copy()
    {
        if (WindowHost?.Clipboard is not { } clipboard || _active.Document.Length == 0)
            return false;
        int start = Selection.Start, end = Selection.End;
        if (start == end)
        {
            int line = _active.Model.LineOf(start);
            start = _active.Document.GetLineStart(line);
            end = line + 1 < _active.Document.LineCount ? _active.Document.GetLineStart(line + 1) : _active.Document.Length;
        }
        _ = clipboard.SetTextAsync(_active.Document.GetText(start, end));
        return true;
    }

    bool ITextInputTarget.OnTextCommand(TextCommand command, bool extendSelection)
    {
        if (!IsEffectivelyEnabled)
            return false;
        float y = _scroll.ScrollOffset.Y;
        float page = Math.Max(_height, _scroll.ViewportSize.Height - _height);
        switch (command)
        {
            case TextCommand.Copy:
                return Copy();
            case TextCommand.ScrollPageUp: y -= page; break;
            case TextCommand.ScrollPageDown: y += page; break;
            case TextCommand.ScrollLineUp: y -= _height; break;
            case TextCommand.ScrollLineDown: y += _height; break;
            case TextCommand.ScrollToStart: y = 0; break;
            case TextCommand.ScrollToEnd: y = _scroll.MaxScrollOffset.Y; break;
            case TextCommand.CenterCaret: y = CaretTop - page / 2; break;
            default:
                if (!_active.Model.Execute(command, extendSelection))
                    return false;
                Reveal();
                return true;
        }
        _scroll.ScrollTo(0, Math.Clamp(y, 0, _scroll.MaxScrollOffset.Y));
        return true;
    }

    TextInputPurpose ITextInputTarget.Purpose => TextInputPurpose.MultilineText;
    Rect ITextInputTarget.CaretBounds => new(Caret.X + _scroll.Bounds.X, Caret.Y + _scroll.Bounds.Y - _scroll.ScrollOffset.Y, 1, _height);
    TextInputContent ITextInputTarget.Content => new(_active.Document.Length, Selection.Anchor, Selection.Caret, -1, 0, IsOriginal ? 0 : 1);

    string ITextInputTarget.ReadText(int start, int length)
    {
        int total = _active.Document.Length;
        start = Math.Clamp(start, 0, total);
        return _active.Document.GetText(start, start + Math.Clamp(length, 0, total - start));
    }

    void ITextInputTarget.SelectText(int anchor, int caret) => Select(IsOriginal, anchor, caret);
    void ITextInputTarget.OnTextInput(ReadOnlySpan<char> text) { }
    void ITextInputTarget.OnCompositionStart() { }
    void ITextInputTarget.OnCompositionUpdate(ReadOnlySpan<char> text, int selectionStart, int selectionLength) { }
    void ITextInputTarget.OnCompositionEnd() { }

    // Movement and selection stay in source coordinates even when the other side occupies many rows between lines.
    private sealed class Side : IEditorLayout
    {
        private readonly DiffEditorNode _owner;
        public readonly EditorModel Model;
        public readonly EditorText Text;
        public CodeDocument Document => Model.Document;

        public Side(CodeDocument document, DiffEditorNode owner)
        {
            _owner = owner;
            Model = new EditorModel(document) { IsReadOnly = true, Layout = this };
            Text = new EditorText(document);
        }

        public void SetFont(ITextSystem system, FontId font, float size, float height, float space)
        {
            Text.TextSystem = system;
            Text.Font = font;
            Text.Size = size;
            Text.LineHeight = height;
            Text.SpaceAdvance = space;
            Text.Clear();
        }

        public void Prepare(float width)
        {
            Text.WrapWidth = width;
            // The two texts have different paragraph tops. DiffRows asks each for the paragraphs in view.
            Text.LayOut(0, 0);
        }

        public int PageRows => Math.Max(1, (int)(_owner._scroll.ViewportSize.Height / _owner._height) - 1);

        public int MoveRows(int offset, int rows, ref float goal)
        {
            var from = new TextPosition(offset);
            if (float.IsNaN(goal))
                goal = Text.Layout.CaretRect(from).X;
            if (Text.Layout.TryMoveByDistance(from, goal, rows * (double)_owner._height, out TextPosition to))
                return EditorText.OnRow(to);
            return rows < 0 ? 0 : Document.Length;
        }

        public int RowStart(int offset) => Text.Layout.LineStart(new TextPosition(offset)).Index;
        public int RowEnd(int offset) => EditorText.OnRow(Text.Layout.LineEnd(new TextPosition(offset)));
    }
}
