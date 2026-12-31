using Fuju.Editing;
using Fuju.Input;
using Fuju.Platform;

namespace Fuju.Editor;

/// <summary>Keys, the pointer, the clipboard, the context menu, and the platform's text input.</summary>
public sealed partial class CodeEditorNode : ITextInputTarget
{
    private static readonly KeyChord s_find = new(Key.FromCodePoint('f'), KeyModifiers.Primary);
    private static readonly KeyChord s_replace = new(Key.FromCodePoint('h'), KeyModifiers.Primary);
    private static readonly KeyChord s_replaceMac = new(Key.FromCodePoint('f'), KeyModifiers.Primary | KeyModifiers.Alt);
    private static readonly KeyChord s_goToLine = new(Key.FromCodePoint('g'), KeyModifiers.Control);
    private static readonly KeyChord s_findNext = new(Key.FromNamed(NamedKey.F3), KeyModifiers.None);
    private static readonly KeyChord s_findPrevious = new(Key.FromNamed(NamedKey.F3), KeyModifiers.Shift);
    private static readonly KeyChord s_findNextMac = new(Key.FromCodePoint('g'), KeyModifiers.Meta);
    private static readonly KeyChord s_findPreviousMac = new(Key.FromCodePoint('g'), KeyModifiers.Meta | KeyModifiers.Shift);
    private static readonly KeyChord s_nextDiagnostic = new(Key.FromNamed(NamedKey.F8), KeyModifiers.None);
    private static readonly KeyChord s_previousDiagnostic = new(Key.FromNamed(NamedKey.F8), KeyModifiers.Shift);
    private static readonly KeyChord s_comment = new(Key.FromCodePoint('/'), KeyModifiers.Primary);
    private static readonly KeyChord s_nextOccurrence = new(Key.FromCodePoint('d'), KeyModifiers.Primary);
    private static readonly KeyChord s_indent = new(Key.FromCodePoint(']'), KeyModifiers.Primary);
    private static readonly KeyChord s_outdent = new(Key.FromCodePoint('['), KeyModifiers.Primary);
    private static readonly KeyChord s_moveUp = new(Key.ArrowUp, KeyModifiers.Alt);
    private static readonly KeyChord s_moveDown = new(Key.ArrowDown, KeyModifiers.Alt);
    private static readonly KeyChord s_copyUp = new(Key.ArrowUp, KeyModifiers.Alt | KeyModifiers.Shift);
    private static readonly KeyChord s_copyDown = new(Key.ArrowDown, KeyModifiers.Alt | KeyModifiers.Shift);
    private static readonly KeyChord s_tab = new(Key.Tab, KeyModifiers.None);
    private static readonly KeyChord s_shiftTab = new(Key.Tab, KeyModifiers.Shift);
    private static readonly KeyChord s_escape = new(Key.Escape, KeyModifiers.None);

    // ---- Keys ----

    private void OnKey(KeyEventArgs e)
    {
        if (!IsEffectivelyEnabled || e.Handled)
            return;
        e.Handled = HandleKey(e);
    }

    private bool HandleKey(KeyEventArgs e)
    {
        // The find bar's keys, from the text as from the bar.
        if (e.Matches(s_find))
            return Run(() => ShowFindBar(FindBarMode.Find, FocusOrigin.Keyboard));
        if (e.Matches(s_replace) || e.Matches(s_replaceMac))
            return Run(() => ShowFindBar(FindBarMode.Replace, FocusOrigin.Keyboard));
        if (e.Matches(s_goToLine))
            return Run(() => ShowFindBar(FindBarMode.GoToLine, FocusOrigin.Keyboard));
        if (e.Matches(s_findNext) || e.Matches(s_findNextMac))
            return FindNext(forward: true);
        if (e.Matches(s_findPrevious) || e.Matches(s_findPreviousMac))
            return FindNext(forward: false);
        if (e.Matches(s_escape) && _findBar is { } bar && bar.Root.IsVisible)
        {
            CloseFindBar();
            return true;
        }

        if (!ReferenceEquals(e.Target, this))
            return false; // A key from the find bar: its own.
        if (e.Matches(s_escape))
        {
            if (_shownDiagnostic is null)
                return !_model.IsComposing && _model.CollapseToPrimary();
            DismissDiagnostic();
            return true;
        }

        if (_model.IsComposing)
            return false; // The input method's keys.

        if (e.Matches(s_nextDiagnostic) || e.Matches(s_previousDiagnostic))
            return GoToNextDiagnostic(backwards: e.Matches(s_previousDiagnostic));

        bool edited;
        if (e.Matches(s_comment))
            edited = _model.ToggleComment();
        else if (e.Matches(s_nextOccurrence))
            edited = _model.AddNextOccurrence();
        else if (e.Matches(s_indent))
            edited = _model.Indent();
        else if (e.Matches(s_outdent))
            edited = _model.Outdent();
        else if (e.Matches(s_moveUp) || e.Matches(s_moveDown))
            edited = _model.MoveLines(down: e.Matches(s_moveDown));
        else if (e.Matches(s_copyUp) || e.Matches(s_copyDown))
            edited = _model.DuplicateLines(down: e.Matches(s_copyDown));
        else if (e.Matches(s_tab) || e.Matches(s_shiftTab))
        {
            // Tab stays in the editor while it can edit; read-only, it moves focus on.
            if (IsReadOnly)
                return false;
            _ = e.Matches(s_tab) ? _model.Indent() : _model.Outdent();
            return true;
        }
        else
        {
            // The platform's editing keys: the system's key bindings where it interprets keys (macOS), the convention's
            // table elsewhere; the commands arrive through OnTextCommand. A press no command applied to goes on.
            return e.InterpretEditingKey();
        }

        return edited || !IsReadOnly;

        static bool Run(Action action)
        {
            action();
            return true;
        }
    }

    private bool FindNext(bool forward)
    {
        if (_find.Query.Length == 0)
        {
            if (!_model.Primary.IsEmpty)
                _find.Query = _model.Primary.Start == _model.Primary.End ? "" : _model.Document.GetText(_model.Primary.Start, _model.Primary.End);
            if (_find.Query.Length == 0)
                return false;
        }

        bool found = forward ? _find.Next() : _find.Previous();
        if (found)
            RevealCaret();
        return true;
    }

    // ---- Commands from the platform ----

    bool ITextInputTarget.OnTextCommand(TextCommand command, bool extendSelection)
    {
        if (!IsEffectivelyEnabled || _model.IsComposing)
            return false;
        return PerformCommand(command, extendSelection);
    }

    private bool PerformCommand(TextCommand command, bool extend)
    {
        switch (command)
        {
            case TextCommand.Copy:
                return Copy();
            case TextCommand.Cut:
                return Cut();
            case TextCommand.Paste:
                return Paste();
            case TextCommand.InsertLineBreak:
                return _model.NewLine();
            case TextCommand.ScrollPageUp or TextCommand.ScrollPageDown or TextCommand.ScrollLineUp or TextCommand.ScrollLineDown
                or TextCommand.ScrollToStart or TextCommand.ScrollToEnd or TextCommand.CenterCaret:
                return ScrollCommand(command);
            default:
                if (IsReadOnly && IsEditing(command))
                    return false;
                return _model.Execute(command, extend);
        }
    }

    private static bool IsEditing(TextCommand command) => command is TextCommand.DeleteBackward or TextCommand.DeleteForward
        or TextCommand.DeleteWordBackward or TextCommand.DeleteWordForward or TextCommand.DeleteToLineStart or TextCommand.DeleteToLineEnd
        or TextCommand.DeleteToParagraphStart or TextCommand.DeleteToParagraphEnd or TextCommand.DeleteSelection or TextCommand.Transpose
        or TextCommand.UppercaseWord or TextCommand.LowercaseWord or TextCommand.CapitalizeWord or TextCommand.Undo or TextCommand.Redo;

    /// <summary>The commands that move the view and not the caret (macOS's <c>Home</c>, <c>End</c>, <c>Page Up</c> and <c>Page Down</c>).</summary>
    private bool ScrollCommand(TextCommand command)
    {
        Point offset = _scroll.ScrollOffset;
        float page = MathF.Max(_lineHeight, _scroll.ViewportSize.Height - _lineHeight);
        float max = _scroll.MaxScrollOffset.Y;
        float y = command switch
        {
            TextCommand.ScrollPageUp => offset.Y - page,
            TextCommand.ScrollPageDown => offset.Y + page,
            TextCommand.ScrollLineUp => offset.Y - _lineHeight,
            TextCommand.ScrollLineDown => offset.Y + _lineHeight,
            TextCommand.ScrollToStart => 0,
            TextCommand.ScrollToEnd => max,
            _ => RowTop(RowAndX(_model.ShownPrimary.Caret, out _)) + (_lineHeight / 2) - (_scroll.ViewportSize.Height / 2),
        };
        _scroll.ScrollTo(offset.X, Math.Clamp(y, 0, max));
        return true;
    }

    // ---- The clipboard ----

    private bool Copy()
    {
        if (WindowHost?.Clipboard is not { } clipboard)
            return false;
        _ = clipboard.SetTextAsync(_model.CopyText());
        return true;
    }

    private bool Cut()
    {
        if (IsReadOnly)
            return Copy();
        if (WindowHost?.Clipboard is not { } clipboard)
            return false;
        if (_model.Cut() is { } text)
            _ = clipboard.SetTextAsync(text);
        return true;
    }

    private bool Paste()
    {
        if (IsReadOnly || WindowHost?.Clipboard is not { } clipboard)
            return false;
        _ = PasteAsync(clipboard);
        return true;
    }

    private async Task PasteAsync(IClipboard clipboard)
    {
        string? text = await clipboard.GetTextAsync(CancellationToken.None);
        if (text is null || !IsMounted || IsReadOnly)
            return;
        _model.Paste(text);
        RevealCaret();
    }

    private MenuEntry[] ContextMenuEntries()
    {
        return
        [
            UI.MenuFlyoutItem(static () => ControlStrings.Current.Cut, () => Cut(), isEnabled: () => !IsReadOnly),
            UI.MenuFlyoutItem(static () => ControlStrings.Current.Copy, () => Copy()),
            UI.MenuFlyoutItem(static () => ControlStrings.Current.Paste, () => Paste(), isEnabled: () => !IsReadOnly && WindowHost?.Clipboard is { HasText: not false }),
            UI.MenuFlyoutSeparator(),
            UI.MenuFlyoutItem(static () => ControlStrings.Current.Undo, () => _model.Undo(), isEnabled: () => !IsReadOnly && _model.Document.CanUndo),
            UI.MenuFlyoutItem(static () => ControlStrings.Current.SelectAll, () => _model.Execute(TextCommand.SelectAll, false)),
        ];
    }

    // ---- The pointer ----

    private int _clickAnchorStart = -1, _clickAnchorEnd = -1;
    private int _clickUnit;
    private bool _pointerSelecting;

    private EdgeScroller? _edge;

    /// <summary>
    /// Listens to the pointer on the text: a press places the caret, and a drag of the mouse or a pen selects, scrolling
    /// on while it is held beyond the view's edge. A finger's drag pans the view instead.
    /// </summary>
    internal void AttachPointer(Node surface)
    {
        surface.OnPointerPressed(OnPointerPressed).Draggable(OnDrag, pointers: DragPointers.Mouse | DragPointers.Pen);
        _edge = new EdgeScroller(surface, SelectToWindowPoint);
    }

    private void OnPointerPressed(PointerEventArgs e)
    {
        if (e.Button != PointerButton.Primary || !IsEffectivelyEnabled)
            return;
        // The press has focused the editor already, as the core focuses on a press: without scrolling the page, which
        // Focus() would do.
        _model.CommitCompositionAsItStands();
        _model.ForgetAutoClosed();
        int offset = OffsetAt(e.Position);
        bool shift = (e.Modifiers & KeyModifiers.Shift) != 0;
        bool alt = (e.Modifiers & KeyModifiers.Alt) != 0;
        _clickUnit = Math.Clamp(e.ClickCount, 1, 3);
        _pointerSelecting = e.PointerType != PointerType.Touch; // A finger's press is a tap; its drag pans.
        if (alt && !shift && _clickUnit == 1)
        {
            // Alt+click adds a caret.
            _model.AddSelection(offset, offset);
            _clickAnchorStart = _clickAnchorEnd = -1;
            _pointerSelecting = false;
            e.Handled = true;
            return;
        }

        if (shift && _clickUnit == 1)
        {
            EditorSelection primary = _model.Primary;
            _model.SetSelection(primary.Anchor, offset);
            _clickAnchorStart = _clickAnchorEnd = primary.Anchor;
            e.Handled = true;
            return;
        }

        (int start, int end) = UnitAt(offset, _clickUnit);
        _clickAnchorStart = start;
        _clickAnchorEnd = end;
        _model.SetSelection(start, end);
        e.Handled = true;
    }

    private void OnDrag(DragEventArgs e)
    {
        if (!_pointerSelecting || _clickAnchorStart < 0)
            return;
        if (e.Phase is DragPhase.Started or DragPhase.Moved)
        {
            // The pointer, or the edge while the pointer is held beyond it and the view scrolls.
            SelectToWindowPoint(_edge!.Track(e.WindowPosition));
            return;
        }

        _edge!.Stop();
        _pointerSelecting = false;
    }

    /// <summary>Extends the selection made by the press to a point in window coordinates, by the unit the press selected.</summary>
    private void SelectToWindowPoint(Point window)
    {
        if (!_pointerSelecting || _clickAnchorStart < 0)
            return;
        int offset = OffsetAt(_surface.PointFromWindow(window));
        (int start, int end) = UnitAt(offset, _clickUnit);
        if (start < _clickAnchorStart)
            _model.SetSelection(_clickAnchorEnd, start);
        else
            _model.SetSelection(_clickAnchorStart, Math.Max(end, _clickAnchorEnd));
    }

    /// <summary>The character position, word or line at an offset, as one, two or three clicks select.</summary>
    private (int Start, int End) UnitAt(int offset, int unit)
    {
        switch (unit)
        {
            case 2:
                return TextUnits.WordAt(_model.Document, offset);
            case 3:
                int line = _model.LineOf(offset);
                int end = line + 1 < _model.Document.Rope.LineCount ? _model.LineStart(line + 1) : _model.Document.Rope.Length;
                return (_model.LineStart(line), end);
            default:
                return (offset, offset);
        }
    }

    // ---- Text input ----

    TextInputPurpose ITextInputTarget.Purpose => TextInputPurpose.MultilineText;

    Rect ITextInputTarget.CaretBounds => CaretRect(_model.ShownPrimary.Caret);

    /// <summary>A caret's rectangle at an offset of the text shown, in the editor's own coordinates.</summary>
    private Rect CaretRect(int offset)
    {
        int row = RowAndX(offset, out float x);
        Point scroll = _scroll.ScrollOffset;
        Rect view = _scroll.Bounds;
        return new Rect(view.X + TextPadding + x - scroll.X, view.Y + RowTop(row) - scroll.Y, 1, _lineHeight);
    }

    void ITextInputTarget.OnTextInput(ReadOnlySpan<char> text)
    {
        if (!IsEffectivelyEnabled || IsReadOnly)
            return;
        _model.Type(text.ToString());
        RevealCaret();
    }

    void ITextInputTarget.OnCompositionStart()
    {
        if (!IsReadOnly)
            _model.StartComposition();
    }

    void ITextInputTarget.OnCompositionUpdate(ReadOnlySpan<char> text, int selectionStart, int selectionLength) =>
        ((ITextInputTarget)this).OnCompositionUpdate(text, selectionStart, selectionLength, default);

    void ITextInputTarget.OnCompositionUpdate(ReadOnlySpan<char> text, int selectionStart, int selectionLength, ReadOnlySpan<CompositionClause> clauses)
    {
        if (IsReadOnly)
            return;
        _model.UpdateComposition(text, selectionStart, selectionLength, clauses);
        RevealCaret();
    }

    void ITextInputTarget.OnCompositionEnd() => _model.EndComposition();

    // The input method counts the text as this editor shows it, what it composes included.
    TextInputContent ITextInputTarget.Content
    {
        get
        {
            EditorSelection s = _model.ShownPrimary;
            return new TextInputContent(_text.Source.Length, s.Anchor, s.Caret,
                _model.IsComposing ? _model.CompositionStart : -1, _model.CompositionLength, _textInputVersion);
        }
    }

    string ITextInputTarget.ReadText(int start, int length) => _text.Source.GetText(start, length);

    void ITextInputTarget.ReplaceText(int start, int length, ReadOnlySpan<char> text)
    {
        if (IsReadOnly)
            return;
        _model.ReplaceShown(start, (int)Math.Min((long)start + Math.Max(0, length), int.MaxValue), text.ToString());
    }

    void ITextInputTarget.SelectText(int anchor, int caret) => _model.SelectShown(anchor, caret);

    Rect ITextInputTarget.TextBounds(int start, int length)
    {
        Span<Rect> first = stackalloc Rect[1];
        ((ITextInputTarget)this).TextBounds(start, length, first);
        return first[0];
    }

    // A rectangle for each row the range is on, as the text's layout gives them (a wrapped line is several rows); the
    // caret for an empty range, and before the text is laid out. The layout shapes no line past the last row written.
    int ITextInputTarget.TextBounds(int start, int length, Span<Rect> lines)
    {
        if (lines.IsEmpty)
            return 0;
        int total = _text.Source.Length;
        start = Math.Clamp(start, 0, total);
        int end = (int)Math.Min((long)start + Math.Max(0, length), total);
        Point scroll = _scroll.ScrollOffset;
        int count = end > start && _text.IsReady ? _text.Layout.GetRangeLineRects(start, end, lines, scroll.Y) : 0;
        if (count == 0)
        {
            lines[0] = CaretRect(start);
            return 1;
        }

        Rect view = _scroll.Bounds;
        float x = view.X + TextPadding - scroll.X, y = view.Y + TopPadding;
        for (int i = 0; i < count; i++)
        {
            Rect row = lines[i];
            lines[i] = new Rect(x + row.X, y + row.Y, MathF.Max(1, row.Width), row.Height);
        }

        return count;
    }

    int ITextInputTarget.HitTestText(Point point)
    {
        Rect view = _scroll.Bounds;
        Point scroll = _scroll.ScrollOffset;
        if (!view.Contains(point))
            return -1;
        return ShownOffsetAt(new Point(point.X - view.X + scroll.X, point.Y - view.Y + scroll.Y));
    }
}
