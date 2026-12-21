using Fuju.Editing;
using Fuju.Input;
using Fuju.Platform;
using Fuju.Typography;

namespace Fuju.RichText;

/// <summary>Keys, editing commands, input methods, the pointer and the clipboard.</summary>
public sealed partial class RichTextNode
{
    private RichTextComposition? _composition; // This editor's; the document drops it when a change from elsewhere ends it.
    private CompositionClause[] _clauses = [];
    private int _clauseCount;
    private bool _lineBreakKey;
    private int _clickAnchorStart = -1, _clickAnchorEnd = -1;
    private int _clickUnit;

    // ---- Keys ----

    private void OnKeyDown(KeyEventArgs e)
    {
        if (e.Kind != KeyEventKind.Down || e.Handled || IsComposing)
            return;
        _blinker.Restart();
        if (FormattingShortcut(e))
        {
            e.Handled = true;
            return;
        }

        // Shift+Enter breaks the line inside the paragraph; the platform sends both Enters as InsertLineBreak.
        _lineBreakKey = e.Key.Named == NamedKey.Enter && (e.Modifiers & KeyModifiers.Shift) != 0;
        try
        {
            e.InterpretEditingKey(); // The commands arrive through OnTextCommand.
        }
        finally
        {
            _lineBreakKey = false;
        }
    }

    /// <summary>
    /// The formatting keys. <c>Ctrl</c>+<c>B</c>, <c>I</c> and <c>U</c> toggle bold, italic and underline: WinUI's
    /// <c>RichEditBox</c> formatting accelerators (<c>DisabledFormattingAccelerators</c>: "Bold: Ctrl+B", "Italic:
    /// Ctrl+I", "Underline: Ctrl+U",
    /// https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.ui.xaml.controls.disabledformattingaccelerators),
    /// with <c>Cmd</c> on a Mac as the Mac's text views take them. With the Windows convention, <c>Ctrl</c>+<c>L</c>,
    /// <c>E</c>, <c>R</c> and <c>J</c> align left, centre, right and justify and <c>Ctrl</c>+<c>Shift</c>+<c>L</c>
    /// makes a bulleted list, as Rich Edit's keyboard shortcuts
    /// (https://learn.microsoft.com/windows/win32/controls/about-rich-edit-controls, "Keyboard shortcuts").
    /// </summary>
    private bool FormattingShortcut(KeyEventArgs e)
    {
        bool mac = e.EditingConvention == TextEditingConvention.Mac;
        KeyModifiers primary = mac ? KeyModifiers.Meta : KeyModifiers.Control;
        KeyModifiers modifiers = e.Modifiers & (KeyModifiers.Control | KeyModifiers.Meta | KeyModifiers.Alt | KeyModifiers.Shift);
        if (IsReadOnly || (modifiers & primary) == 0 || (modifiers & KeyModifiers.Alt) != 0)
            return false;
        bool shift = (modifiers & KeyModifiers.Shift) != 0;
        if ((modifiers & ~(primary | KeyModifiers.Shift)) != 0)
            return false;
        char c = e.Key.IsCharacter && e.Key.CodePoint < 0x80 ? char.ToLowerInvariant((char)e.Key.CodePoint) : (char)0;
        if (!shift)
        {
            switch (c)
            {
                case 'b':
                    ApplyCharacterFormat(CharacterProperties.Bold, FormatEffect.Toggle);
                    return true;
                case 'i':
                    ApplyCharacterFormat(CharacterProperties.Italic, FormatEffect.Toggle);
                    return true;
                case 'u':
                    ApplyCharacterFormat(CharacterProperties.Underline, FormatEffect.Toggle);
                    return true;
            }
        }

        if (mac)
            return false;
        switch (c)
        {
            case 'l' when shift:
                ToggleList(ListKind.Bullet);
                return true;
            case 'l':
                SetAlignment(ParagraphAlignment.Start);
                return true;
            case 'e' when !shift:
                SetAlignment(ParagraphAlignment.Center);
                return true;
            case 'r' when !shift:
                SetAlignment(ParagraphAlignment.End);
                return true;
            case 'j' when !shift:
                SetAlignment(ParagraphAlignment.Justify);
                return true;
            default:
                return false;
        }
    }

    /// <summary>Runs an editing command: the platform's keys, its key bindings, or a menu.</summary>
    /// <param name="command">The command.</param>
    /// <param name="extendSelection">Whether a move extends the selection.</param>
    /// <returns>Whether it applied; one that did not leaves its key to go on up the tree.</returns>
    public bool OnTextCommand(TextCommand command, bool extendSelection)
    {
        if (_layout.ParagraphCount != _document.ParagraphCountUntracked)
            return false; // Not laid out yet.
        bool vertical = command is TextCommand.MoveUp or TextCommand.MoveDown or TextCommand.MovePageUp or TextCommand.MovePageDown;
        int i = _caret.Index;
        switch (command)
        {
            case TextCommand.MoveLeft or TextCommand.MoveRight:
                if (HasSelection && !extendSelection)
                {
                    // A move without Shift collapses the selection to its side on the screen.
                    bool right = command == TextCommand.MoveRight;
                    bool forward = right != IsRightToLeftAt(_caret);
                    int to = forward ? SelectionEndUntracked : SelectionStartUntracked;
                    MoveTo(new TextPosition(to), false);
                    return true;
                }

                MoveTo(_layout.MoveVisually(_caret, command == TextCommand.MoveRight), extendSelection);
                return true;
            case TextCommand.MoveBackward:
                MoveTo(new TextPosition(TextBoundaries.PreviousGrapheme(_source, i)), extendSelection);
                return true;
            case TextCommand.MoveForward:
                MoveTo(new TextPosition(TextBoundaries.NextGrapheme(_source, i)), extendSelection);
                return true;
            case TextCommand.MoveWordLeft or TextCommand.MoveWordRight or TextCommand.MoveWordStartLeft or TextCommand.MoveWordEndRight:
                MoveTo(new TextPosition(WordStep(command)), extendSelection);
                return true;
            case TextCommand.MoveWordBackward:
                MoveTo(new TextPosition(TextBoundaries.PreviousWordStart(_source, i)), extendSelection);
                return true;
            case TextCommand.MoveWordForward:
                MoveTo(new TextPosition(Convention == TextEditingConvention.Mac ? TextBoundaries.NextWordEnd(_source, i) : TextBoundaries.NextWordStart(_source, i)), extendSelection);
                return true;
            case TextCommand.MoveLineStart:
                MoveTo(_layout.LineStart(_caret), extendSelection);
                return true;
            case TextCommand.MoveLineEnd:
                MoveTo(_layout.LineEnd(_caret), extendSelection);
                return true;
            case TextCommand.MoveParagraphStart:
                MoveTo(new TextPosition(_document.GetParagraphStart(_document.GetParagraphOf(i))), extendSelection);
                return true;
            case TextCommand.MoveParagraphEnd:
            {
                int p = _document.GetParagraphOf(i);
                MoveTo(new TextPosition(_document.GetParagraphStart(p) + _document.GetParagraphLength(p)), extendSelection);
                return true;
            }

            case TextCommand.MoveDocumentStart:
                MoveTo(new TextPosition(0), extendSelection);
                return true;
            case TextCommand.MoveDocumentEnd:
                MoveTo(new TextPosition(_document.LengthUntracked), extendSelection);
                return true;
            case TextCommand.MoveUp or TextCommand.MoveDown:
            {
                // The goal x is kept while the caret goes up and down, so that it comes back after a short line.
                float goal = float.IsNaN(_goalX) ? _layout.CaretRect(_caret).X : _goalX;
                bool down = command == TextCommand.MoveDown;
                if (_layout.TryMoveToLine(_caret, goal, down, out TextPosition to))
                    MoveTo(to, extendSelection, keepGoal: true);
                else
                    MoveTo(new TextPosition(down ? _document.LengthUntracked : 0), extendSelection, keepGoal: true);
                _goalX = goal;
                return true;
            }

            case TextCommand.MovePageUp or TextCommand.MovePageDown:
            {
                float goal = float.IsNaN(_goalX) ? _layout.CaretRect(_caret).X : _goalX;
                double distance = (command == TextCommand.MovePageDown ? 1 : -1) * _viewport.Height * PageFraction;
                if (_layout.TryMoveByDistance(_caret, goal, distance, out TextPosition to))
                    MoveTo(to, extendSelection, keepGoal: true);
                ScrollToTop(_top + distance);
                _goalX = goal;
                return true;
            }

            case TextCommand.SelectAll:
                SelectAll();
                return true;
            case TextCommand.SelectWord:
            {
                (int s, int e) = TextBoundaries.WordAt(_source, i);
                Select(s, e);
                return true;
            }

            case TextCommand.SelectLine or TextCommand.SelectParagraph:
            {
                (int s, int e) = ParagraphRange(i);
                Select(s, e);
                return true;
            }

            case TextCommand.Copy:
                return Copy();
            case TextCommand.Cut:
                return Cut();
            case TextCommand.Paste:
                return Paste();
            case TextCommand.Undo:
                return Undo();
            case TextCommand.Redo:
                return Redo();
            case >= TextCommand.ScrollPageUp and <= TextCommand.ScrollToEnd:
                ScrollCommand(command);
                return true;
        }

        if (IsReadOnly)
            return false;
        switch (command)
        {
            case TextCommand.InsertLineBreak:
                if (_lineBreakKey)
                    Type(RichTextDocument.LineBreak.ToString(), EditKind.Other);
                else
                    NewParagraph();
                return true;
            case TextCommand.DeleteBackward or TextCommand.DeleteForward:
                Delete(command == TextCommand.DeleteBackward);
                return true;
            case TextCommand.DeleteWordBackward:
                DeleteTo(TextBoundaries.PreviousWordStart(_source, i), EditKind.DeleteBackward);
                return true;
            case TextCommand.DeleteWordForward:
                DeleteTo(Convention == TextEditingConvention.Mac ? TextBoundaries.NextWordEnd(_source, i) : TextBoundaries.NextWordStart(_source, i), EditKind.DeleteForward);
                return true;
            case TextCommand.DeleteToLineStart:
                DeleteTo(_layout.LineStart(_caret).Index, EditKind.DeleteBackward);
                return true;
            case TextCommand.DeleteToLineEnd:
                DeleteTo(_layout.LineEnd(_caret).Index, EditKind.DeleteForward);
                return true;
            case TextCommand.DeleteToParagraphStart:
                DeleteTo(_document.GetParagraphStart(_document.GetParagraphOf(i)), EditKind.DeleteBackward);
                return true;
            case TextCommand.DeleteToParagraphEnd:
            {
                int p = _document.GetParagraphOf(i);
                int end = _document.GetParagraphStart(p) + _document.GetParagraphLength(p);
                DeleteTo(end == i ? Math.Min(end + 1, _document.LengthUntracked) : end, EditKind.DeleteForward);
                return true;
            }

            case TextCommand.DeleteSelection:
                if (HasSelection)
                    Type("", EditKind.Other);
                return true;
            default:
                return false;
        }
    }

    private TextEditingConvention Convention => WindowHost?.EditingConvention ?? TextEditingConvention.Windows;

    private int WordStep(TextCommand command)
    {
        int i = _caret.Index;
        bool right = command is TextCommand.MoveWordRight or TextCommand.MoveWordEndRight;
        bool forward = right != IsRightToLeftAt(_caret);
        if (!forward)
            return TextBoundaries.PreviousWordStart(_source, i);
        bool toEnd = command == TextCommand.MoveWordEndRight || Convention == TextEditingConvention.Mac;
        return toEnd ? TextBoundaries.NextWordEnd(_source, i) : TextBoundaries.NextWordStart(_source, i);
    }

    private (int Start, int End) ParagraphRange(int offset)
    {
        int p = _document.GetParagraphOf(offset);
        int start = _document.GetParagraphStart(p);
        int end = p + 1 < _document.ParagraphCountUntracked ? _document.GetParagraphStart(p + 1) : _document.LengthUntracked;
        return (start, end);
    }

    private void ScrollCommand(TextCommand command)
    {
        double page = _viewport.Height * PageFraction;
        double line = _layout.ParagraphCount > 0 ? _layout.CaretRect(_caret).Height : LineStep;
        ScrollToTop(command switch
        {
            TextCommand.ScrollPageUp => _top - page,
            TextCommand.ScrollPageDown => _top + page,
            TextCommand.ScrollLineUp => _top - line,
            TextCommand.ScrollLineDown => _top + line,
            TextCommand.ScrollToStart => 0,
            _ => MaxTop,
        });
    }

    // ---- Edits ----

    /// <summary>Replaces the selection with text typed, in the format typing takes at the caret.</summary>
    private void Type(string text, EditKind kind)
    {
        int start = SelectionStartUntracked, end = SelectionEndUntracked;
        CharacterFormat format = _typingFormat ?? _document.TypingFormatAt(start);
        if (start != end)
            kind = EditKind.Other; // Typing over a selection is a step of its own.
        int caret = start + text.Length;
        Apply(kind, start, end, text, format, null, caret);
    }

    private void Apply(EditKind kind, int start, int end, string text, CharacterFormat format, ParagraphFormat? next, int caret)
    {
        CharacterFormat? typing = _typingFormat;
        _editing = true;
        try
        {
            _document.Edit(kind, start, end, text, format, next, SelectionTuple, (caret, caret));
        }
        finally
        {
            _editing = false;
        }

        _continuesEdit = true;
        try
        {
            SetSelection(caret, new TextPosition(caret));
        }
        finally
        {
            _continuesEdit = false;
        }

        if (typing is not null && kind == EditKind.Typing)
            _typingFormat = typing; // Typing on keeps the format the caret was given.
    }

    /// <summary>
    /// Starts a paragraph at the caret. Ours, as word processors: Enter in an empty list item ends the list instead;
    /// the paragraph after a heading is a body paragraph, unless Enter was at the heading's start.
    /// </summary>
    private void NewParagraph()
    {
        int start = SelectionStartUntracked, end = SelectionEndUntracked;
        int p = _document.GetParagraphOf(start);
        ParagraphFormat format = _document.GetParagraphFormat(p);
        if (start == end && format.List != ListKind.None && _document.GetParagraphLength(p) == 0)
        {
            FormatParagraphs(f => f with { List = ListKind.None, ListLevel = 0 });
            return;
        }

        int paragraphStart = _document.GetParagraphStart(p);
        bool atStart = start == paragraphStart && _document.GetParagraphLength(p) > 0;
        ParagraphFormat next = format.HeadingLevel > 0 && !atStart ? format with { HeadingLevel = 0 } : format;
        CharacterFormat mark = _typingFormat ?? _document.TypingFormatAt(start);
        Apply(EditKind.Other, start, end, "\n", mark, next, start + 1);
    }

    private void Delete(bool backward)
    {
        if (HasSelection)
        {
            Type("", EditKind.Other);
            return;
        }

        int i = _caret.Index;
        if (backward)
        {
            int p = _document.GetParagraphOf(i);
            ParagraphFormat format = _document.GetParagraphFormat(p);
            if (i == _document.GetParagraphStart(p) && (format.List != ListKind.None || format.HeadingLevel > 0 && i == 0))
            {
                // Ours, as word processors: Backspace at a list item's start ends the item before it joins paragraphs.
                FormatParagraphs(f => f with { List = ListKind.None, ListLevel = 0, HeadingLevel = f.List != ListKind.None ? f.HeadingLevel : 0 });
                return;
            }

            DeleteTo(TextBoundaries.PreviousGrapheme(_source, i), EditKind.DeleteBackward);
        }
        else
        {
            DeleteTo(TextBoundaries.NextGrapheme(_source, i), EditKind.DeleteForward);
        }
    }

    private void DeleteTo(int other, EditKind kind)
    {
        if (HasSelection)
        {
            Type("", EditKind.Other);
            return;
        }

        int i = _caret.Index;
        int start = Math.Min(i, other), end = Math.Max(i, other);
        if (start == end)
            return;
        Apply(kind, start, end, "", _document.TypingFormatAt(start), null, start);
    }

    // ---- Text input ----

    TextInputPurpose ITextInputTarget.Purpose => TextInputPurpose.MultilineText;

    Rect ITextInputTarget.CaretBounds => _layout.ParagraphCount == 0 ? default : CaretBox(_caret);

    void ITextInputTarget.OnTextInput(ReadOnlySpan<char> text)
    {
        if (IsReadOnly || !IsEffectivelyEnabled)
            return;
        string typed = RichTextDocument.Normalize(text);
        if (IsComposing)
        {
            AcceptComposition(typed);
            return;
        }

        if (typed.Length == 0)
            return;
        Type(typed, EditKind.Typing);
    }

    void ITextInputTarget.OnCompositionStart()
    {
        if (IsReadOnly || IsComposing)
            return;
        BeginComposition();
    }

    void ITextInputTarget.OnCompositionUpdate(ReadOnlySpan<char> text, int selectionStart, int selectionLength) =>
        UpdateComposition(text, selectionStart, selectionLength, default);

    void ITextInputTarget.OnCompositionUpdate(ReadOnlySpan<char> text, int selectionStart, int selectionLength, ReadOnlySpan<CompositionClause> clauses) =>
        UpdateComposition(text, selectionStart, selectionLength, clauses);

    void ITextInputTarget.OnCompositionEnd()
    {
        // Ended without being accepted: the provisional text goes, and the selection it covered comes back.
        if (IsComposing)
            RemoveComposition();
    }

    bool ITextInputTarget.OnTextCommand(TextCommand command, bool extendSelection) => OnTextCommand(command, extendSelection);

    private bool IsComposing => _composition is not null && ReferenceEquals(_composition, _document.Composition);

    /// <summary>The composition takes the selection's place, in the format typing over the selection takes.</summary>
    private void BeginComposition()
    {
        CharacterFormat? format = HasSelection ? _document.TypingFormatAt(SelectionStartUntracked) : _typingFormat;
        _editing = true;
        try
        {
            _composition = _document.BeginComposition(_anchor, _caret);
        }
        finally
        {
            _editing = false;
        }

        _clauseCount = 0;
        SetSelection(_composition.Start, new TextPosition(_composition.Start));
        _typingFormat = format;
    }

    private void UpdateComposition(ReadOnlySpan<char> text, int selectionStart, int selectionLength, ReadOnlySpan<CompositionClause> clauses)
    {
        if (IsReadOnly)
            return;
        if (!IsComposing)
            BeginComposition();
        RichTextComposition composition = _composition!;

        // Shown in the format typing takes, but not recorded: only what the input method accepts is an edit.
        CharacterFormat format = _typingFormat ?? _document.TypingFormatAt(composition.Start);
        _editing = true;
        try
        {
            _document.Compose(RichTextDocument.Normalize(text, allowParagraphs: false), format);
        }
        finally
        {
            _editing = false;
        }

        if (_clauses.Length < clauses.Length)
            _clauses = new CompositionClause[clauses.Length];
        clauses.CopyTo(_clauses);
        _clauseCount = clauses.Length;
        CharacterFormat? typing = _typingFormat;
        int anchor = composition.Start + Math.Clamp(selectionStart, 0, composition.Length);
        SetSelection(anchor, new TextPosition(Math.Clamp(anchor + selectionLength, 0, composition.Start + composition.Length)));
        _typingFormat = typing;
    }

    /// <summary>Takes the provisional text out and puts back the selection it covered, the same objects included.</summary>
    private void RemoveComposition()
    {
        RichTextComposition composition = _composition!;
        CharacterFormat? typing = _typingFormat;
        _composition = null;
        _clauseCount = 0;
        _editing = true;
        try
        {
            _document.CancelComposition();
        }
        finally
        {
            _editing = false;
        }

        SetSelection(composition.Anchor, composition.Caret);
        _typingFormat = HasSelection ? null : typing;
    }

    /// <summary>Puts accepted text in the composition's place, over the selection it covered, as one undo step.</summary>
    private void AcceptComposition(string text)
    {
        RichTextComposition composition = _composition!;
        CharacterFormat? typing = _typingFormat;
        RemoveComposition();
        if (text.Length == 0)
            return;
        if (text == composition.CoveredText && Array.Exists(composition.CoveredRuns, run => run.Format.Object is not null))
        {
            // Accepted as it was: the text cannot say which objects it means, so the ones covered stay.
            int end = SelectionEndUntracked;
            SetSelection(end, new TextPosition(end));
            return;
        }

        _typingFormat = typing; // The format the provisional text was shown in.
        Type(text, EditKind.Typing);
    }

    /// <summary>Keeps the composition's text as it stands, as typed text: before a click, a command or losing focus.</summary>
    private void CommitComposition()
    {
        if (IsComposing)
            AcceptComposition(_document.GetText(_composition!.Start, _composition.Start + _composition.Length));
    }

    // ---- The pointer ----

    private void OnPointerPressed(PointerEventArgs e)
    {
        if (e.Button != PointerButton.Primary || !IsEffectivelyEnabled || _layout.ParagraphCount != _document.ParagraphCountUntracked)
            return;
        // The press has focused the editor already, as the core focuses a focusable node on a press, without scrolling.
        CommitComposition();
        TextPosition position = HitTest(e.Position);
        bool shift = (e.Modifiers & KeyModifiers.Shift) != 0;
        KeyModifiers follow = Convention == TextEditingConvention.Mac ? KeyModifiers.Meta : KeyModifiers.Control;
        if ((e.Modifiers & follow) != 0 && !shift && LinkAt(position.Index) is { } link)
        {
            LinkInvoked?.Invoke(link);
            e.Handled = true;
            return;
        }

        _clickUnit = Math.Clamp(e.ClickCount, 1, 3);
        if (shift && _clickUnit == 1)
        {
            _clickAnchorStart = _clickAnchorEnd = _anchor;
            MoveTo(position, extend: true);
            e.Handled = true;
            return;
        }

        (int start, int end) = UnitAt(position.Index, _clickUnit);
        _clickAnchorStart = start;
        _clickAnchorEnd = end;
        if (_clickUnit == 1)
            SetSelection(position.Index, position);
        else
            Select(start, end);
        e.Handled = true;
    }

    private string? LinkAt(int offset)
    {
        if (offset >= _document.LengthUntracked)
            return null;
        return _document.GetFormatAt(offset).Link;
    }

    private void OnDrag(DragEventArgs e)
    {
        if (_clickAnchorStart < 0)
            return;
        switch (e.Phase)
        {
            case DragPhase.Started or DragPhase.Moved:
                SelectTo(_edge.Track(e.WindowPosition)); // The pointer, or the edge while beyond it.
                break;
            default:
                _edge.Stop();
                _clickAnchorStart = _clickAnchorEnd = -1;
                break;
        }
    }

    /// <summary>Extends the pointer's selection to a point in the window, by the unit the clicks chose.</summary>
    private void SelectTo(Point window)
    {
        if (_clickAnchorStart < 0)
            return;
        TextPosition position = HitTest(PointFromWindow(window));
        if (_clickUnit == 1)
        {
            SetSelection(_clickAnchorStart, position);
            return;
        }

        (int start, int end) = UnitAt(position.Index, _clickUnit);
        if (start < _clickAnchorStart)
            Select(_clickAnchorEnd, start);
        else
            Select(_clickAnchorStart, Math.Max(end, _clickAnchorEnd));
    }

    /// <summary>The caret position, word or paragraph at an offset, as one, two or three clicks select.</summary>
    private (int Start, int End) UnitAt(int offset, int unit) => unit switch
    {
        2 => TextBoundaries.WordAt(_source, offset),
        3 => ParagraphRange(offset),
        _ => (offset, offset),
    };

    // ---- The clipboard ----

    /// <summary>Copies the selection: plain text, HTML and Markdown.</summary>
    private bool Copy()
    {
        if (!HasSelection || WindowHost?.Clipboard is not { } clipboard)
            return false;
        RichTextFragment fragment = _document.GetFragment(SelectionStartUntracked, SelectionEndUntracked);
        string text = RichTextPlainText.Write(fragment, Environment.NewLine);
        var content = new ClipboardContent(text);
        content.Set("text/html", RichTextHtml.Write(fragment));
        content.Set("text/markdown", RichTextMarkdown.Write(fragment));
        _ = clipboard.SetContentAsync(content);
        return true;
    }

    private bool Cut()
    {
        if (IsReadOnly)
            return Copy();
        if (!Copy())
            return false;
        Type("", EditKind.Other);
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
        RichTextFragment? fragment = await ReadClipboardAsync(clipboard);
        if (fragment is null || !IsMounted || IsReadOnly)
            return;
        InsertFragment(fragment);
    }

    /// <summary>
    /// What a paste inserts: the clipboard's HTML read through <see cref="RichTextHtml.Read"/>, which keeps only a safe
    /// subset, or else its plain text in the format typing would take. The one place the clipboard is read.
    /// </summary>
    private async ValueTask<RichTextFragment?> ReadClipboardAsync(IClipboard clipboard)
    {
        if (await clipboard.GetFormatAsync("text/html", CancellationToken.None) is { Length: > 0 } html)
        {
            RichTextFragment fragment = RichTextHtml.Read(html);
            if (fragment.Text.Length > 0)
                return fragment;
        }

        string? text = await clipboard.GetTextAsync(CancellationToken.None);
        if (text is null)
            return null;
        CharacterFormat format = _typingFormat ?? _document.TypingFormatAt(SelectionStartUntracked);
        return RichTextFragment.FromText(text, format with { Link = null });
    }
}
