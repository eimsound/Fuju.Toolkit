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
    private static readonly KeyChord s_undo = new(Key.FromCodePoint('z'), KeyModifiers.Primary);
    private static readonly KeyChord s_redo = new(Key.FromCodePoint('z'), KeyModifiers.Primary | KeyModifiers.Shift);
    private static readonly KeyChord s_redoY = new(Key.FromCodePoint('y'), KeyModifiers.Primary);
    private static readonly KeyChord s_selectAll = new(Key.FromCodePoint('a'), KeyModifiers.Primary);
    private static readonly KeyChord s_copy = new(Key.FromCodePoint('c'), KeyModifiers.Primary);
    private static readonly KeyChord s_cut = new(Key.FromCodePoint('x'), KeyModifiers.Primary);
    private static readonly KeyChord s_paste = new(Key.FromCodePoint('v'), KeyModifiers.Primary);
    private static readonly KeyChord s_comment = new(Key.FromCodePoint('/'), KeyModifiers.Primary);
    private static readonly KeyChord s_nextOccurrence = new(Key.FromCodePoint('d'), KeyModifiers.Primary);
    private static readonly KeyChord s_indent = new(Key.FromCodePoint(']'), KeyModifiers.Primary);
    private static readonly KeyChord s_outdent = new(Key.FromCodePoint('['), KeyModifiers.Primary);
    private static readonly KeyChord s_moveUp = new(Key.ArrowUp, KeyModifiers.Alt);
    private static readonly KeyChord s_moveDown = new(Key.ArrowDown, KeyModifiers.Alt);
    private static readonly KeyChord s_copyUp = new(Key.ArrowUp, KeyModifiers.Alt | KeyModifiers.Shift);
    private static readonly KeyChord s_copyDown = new(Key.ArrowDown, KeyModifiers.Alt | KeyModifiers.Shift);
    private static readonly KeyChord s_enter = new(Key.Enter, KeyModifiers.None);
    private static readonly KeyChord s_shiftEnter = new(Key.Enter, KeyModifiers.Shift);
    private static readonly KeyChord s_tab = new(Key.Tab, KeyModifiers.None);
    private static readonly KeyChord s_shiftTab = new(Key.Tab, KeyModifiers.Shift);
    private static readonly KeyChord s_backspace = new(Key.Backspace, KeyModifiers.None);
    private static readonly KeyChord s_shiftBackspace = new(Key.Backspace, KeyModifiers.Shift);
    private static readonly KeyChord s_delete = new(Key.Delete, KeyModifiers.None);
    private static readonly KeyChord s_escape = new(Key.Escape, KeyModifiers.None);

    private bool _interpretPerformed;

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
            return Run(() => OpenFind(false));
        if (e.Matches(s_replace) || e.Matches(s_replaceMac))
            return Run(() => OpenFind(true));
        if (e.Matches(s_goToLine))
            return Run(OpenGoToLine);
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
            return _model.CollapseToPrimary();

        if (_model.IsComposing)
            return false; // The input method's keys.

        bool edited;
        if (e.Matches(s_undo))
            edited = _model.Undo();
        else if (e.Matches(s_redo) || e.Matches(s_redoY))
            edited = _model.Redo();
        else if (e.Matches(s_selectAll))
            edited = _model.Execute(TextCommand.SelectAll, false);
        else if (e.Matches(s_copy))
            edited = Copy();
        else if (e.Matches(s_cut))
            edited = Cut();
        else if (e.Matches(s_paste))
            edited = Paste();
        else if (e.Matches(s_comment))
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
        else if (e.Matches(s_enter) || e.Matches(s_shiftEnter))
            edited = _model.NewLine();
        else if (e.Matches(s_tab))
            edited = !IsReadOnly && _model.Indent();
        else if (e.Matches(s_shiftTab))
            edited = !IsReadOnly && _model.Outdent();
        else if (e.Matches(s_backspace) || e.Matches(s_shiftBackspace))
            edited = _model.Execute(TextCommand.DeleteBackward, false);
        else if (e.Matches(s_delete))
            edited = _model.Execute(TextCommand.DeleteForward, false);
        else
            return Interpret();

        if (e.Matches(s_tab) || e.Matches(s_shiftTab))
            return !IsReadOnly; // Tab stays in the editor while it can edit; read-only, it moves focus on.
        return edited || !IsReadOnly || e.Matches(s_copy) || e.Matches(s_selectAll);

        static bool Run(Action action)
        {
            action();
            return true;
        }
    }

    /// <summary>
    /// The platform's editing keys: where the system interprets keys (macOS), it decides at this point what the press
    /// does and reports text and <see cref="TextCommand"/>s, which the editor carries out. Elsewhere the core keeps
    /// the table from keys to commands internal (<c>EditingKeyBindings</c>), so the arrows, <c>Home</c>, <c>End</c>
    /// and the word steps reach the editor only as commands (<see cref="ITextInputTarget.OnTextCommand"/>).
    /// </summary>
    private bool Interpret()
    {
        if (WindowHost?.Window is not { } window)
            return false;
        _interpretPerformed = false;
        if (!window.InterpretKey())
            return false;
        bool performed = _interpretPerformed;
        _interpretPerformed = false;
        return performed;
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
        bool performed = PerformCommand(command, extendSelection);
        _interpretPerformed |= performed;
        return performed;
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
            _ => RowTop(RowAndX(_model.Primary.Caret, out _)) + (_lineHeight / 2) - (_scroll.ViewportSize.Height / 2),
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
        ControlStrings strings = ControlStrings.Current;
        return
        [
            UI.MenuFlyoutItem(strings.Cut, () => Cut(), isEnabled: () => !IsReadOnly),
            UI.MenuFlyoutItem(strings.Copy, () => Copy()),
            UI.MenuFlyoutItem(strings.Paste, () => Paste(), isEnabled: () => !IsReadOnly),
            UI.MenuFlyoutSeparator(),
            UI.MenuFlyoutItem(strings.Undo, () => _model.Undo(), isEnabled: () => !IsReadOnly && _model.Document.CanUndo),
            UI.MenuFlyoutItem(strings.SelectAll, () => _model.Execute(TextCommand.SelectAll, false)),
        ];
    }

    // ---- The pointer ----

    private int _clickAnchorStart = -1, _clickAnchorEnd = -1;
    private int _clickUnit;
    private bool _pointerSelecting;

    /// <summary>Listens to the pointer on the text.</summary>
    internal void AttachPointer(Node surface)
    {
        surface.OnPointerPressed(OnPointerPressed).Draggable(OnDrag);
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
        _pointerSelecting = true;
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
        int offset = OffsetAt(e.Position);
        (int start, int end) = UnitAt(offset, _clickUnit);
        if (start < _clickAnchorStart)
            _model.SetSelection(_clickAnchorEnd, start);
        else
            _model.SetSelection(_clickAnchorStart, Math.Max(end, _clickAnchorEnd));
        RevealCaret();
        if (e.Phase is not (DragPhase.Started or DragPhase.Moved))
            _pointerSelecting = false;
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

    Rect ITextInputTarget.CaretBounds => CaretRect(_model.Primary.Caret);

    /// <summary>A caret's rectangle at an offset, in the editor's own coordinates.</summary>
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

    void ITextInputTarget.OnCompositionUpdate(ReadOnlySpan<char> text, int selectionStart, int selectionLength)
    {
        if (IsReadOnly)
            return;
        _model.UpdateComposition(text, selectionStart, selectionLength);
        RevealCaret();
    }

    void ITextInputTarget.OnCompositionEnd() => _model.EndComposition();

    TextInputContent ITextInputTarget.Content
    {
        get
        {
            EditorSelection s = _model.Primary;
            return new TextInputContent(_model.Document.Rope.Length, s.Anchor, s.Caret,
                _model.IsComposing ? _model.CompositionStart : -1, _model.CompositionLength, _model.Document.Version);
        }
    }

    string ITextInputTarget.ReadText(int start, int length)
    {
        int total = _model.Document.Rope.Length;
        start = Math.Clamp(start, 0, total);
        length = Math.Clamp(length, 0, total - start);
        return _model.Document.Rope.GetText(start, length);
    }

    void ITextInputTarget.ReplaceText(int start, int length, ReadOnlySpan<char> text)
    {
        if (IsReadOnly)
            return;
        _model.Replace(start, start + Math.Max(0, length), text.ToString(), selectAfter: true);
    }

    void ITextInputTarget.SelectText(int anchor, int caret) => _model.SetSelection(anchor, caret);

    Rect ITextInputTarget.TextBounds(int start, int length)
    {
        Rect first = CaretRect(start);
        if (length <= 0)
            return first;
        int end = Math.Min(start + length, _model.LineEnd(_model.LineOf(start)));
        Rect last = CaretRect(end);
        return last.Y == first.Y ? new Rect(first.X, first.Y, MathF.Max(1, last.X - first.X), first.Height) : first;
    }

    int ITextInputTarget.HitTestText(Point point)
    {
        Rect view = _scroll.Bounds;
        Point scroll = _scroll.ScrollOffset;
        if (!view.Contains(point))
            return -1;
        return OffsetAt(new Point(point.X - view.X + scroll.X, point.Y - view.Y + scroll.Y));
    }
}
