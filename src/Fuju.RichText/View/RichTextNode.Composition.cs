using Fuju.Input;
using Fuju.Platform;
using Fuju.Typography;

namespace Fuju.RichText;

/// <summary>What an input method composes: its text in the format typing takes, and the range of the document it shows in the place of.</summary>
internal readonly struct Composition(int start, int replaced, string text, CharacterFormat format)
{
    public int Start { get; } = start;

    public int Replaced { get; } = replaced;

    public string Text { get; } = text;

    public CharacterFormat Format { get; } = format;
}

/// <summary>
/// An input method's composition, and the text as the input method sees it. A composition is this editor's alone: the
/// view shows it in the place of the selection, and neither the document nor the selection changes until the input
/// method enters text. An edit made elsewhere moves it with the text, and ends it if it changes the text the
/// composition is to replace.
/// </summary>
/// <remarks>
/// Offsets are the document's, except where a name says "shown": those count the text as the view shows it, the
/// composition in the place of what it replaces. The two are the same while nothing is composed.
/// </remarks>
public sealed partial class RichTextNode
{
    private bool _composing;
    private string _composed = "";
    private int _composedSelectionStart, _composedSelectionLength;
    private CompositionClause[] _clauses = [];

    private Composition? CurrentComposition
    {
        get
        {
            if (!_composing)
                return null;
            int start = SelectionStartUntracked;
            return new Composition(start, SelectionEndUntracked - start, _composed, _typingFormat ?? _document.TypingFormatAt(start));
        }
    }

    void ITextInputTarget.OnCompositionStart()
    {
        if (!IsReadOnly && !_composing)
            BeginComposition();
    }

    void ITextInputTarget.OnCompositionUpdate(ReadOnlySpan<char> text, int selectionStart, int selectionLength) =>
        UpdateComposition(text, selectionStart, selectionLength, default);

    void ITextInputTarget.OnCompositionUpdate(ReadOnlySpan<char> text, int selectionStart, int selectionLength, ReadOnlySpan<CompositionClause> clauses) =>
        UpdateComposition(text, selectionStart, selectionLength, clauses);

    // Ended without being accepted, or after what was: nothing of it is left.
    void ITextInputTarget.OnCompositionEnd() => EndComposition();

    /// <summary>The composition takes the selection's place, in the format typing over the selection takes.</summary>
    private void BeginComposition()
    {
        if (HasSelection)
            _typingFormat = _document.TypingFormatAt(SelectionStartUntracked);
        _composing = true;
        _document.EndCoalescing();
        OnCompositionChanged();
    }

    private void UpdateComposition(ReadOnlySpan<char> text, int selectionStart, int selectionLength, ReadOnlySpan<CompositionClause> clauses)
    {
        if (IsReadOnly)
            return;
        if (!_composing)
            BeginComposition();
        _composed = RichTextDocument.Normalize(text, allowParagraphs: false);
        _composedSelectionStart = Math.Clamp(selectionStart, 0, _composed.Length);
        _composedSelectionLength = Math.Clamp(selectionLength, 0, _composed.Length - _composedSelectionStart);
        _clauses = clauses.ToArray();
        OnCompositionChanged();
    }

    /// <summary>Ends the composition, which leaves nothing behind.</summary>
    private void EndComposition()
    {
        if (!_composing)
            return;
        ClearComposition();
        OnCompositionChanged();
    }

    private void ClearComposition()
    {
        if (_composing && HasSelection)
            _typingFormat = null;
        _composing = false;
        _composed = "";
        _composedSelectionStart = _composedSelectionLength = 0;
        _clauses = [];
    }

    /// <summary>What is composed changed: it shows here alone, the document unchanged.</summary>
    private void OnCompositionChanged()
    {
        int composed = _source.ComposedParagraph, covered = _source.CoveredParagraphs;
        _source.Show(CurrentComposition);
        if (composed >= 0)
            _layout.EditParagraphs(composed, 1, _source.ComposedParagraph >= 0 ? 1 : covered, 0);
        else if (_source.ComposedParagraph >= 0)
            _layout.EditParagraphs(_source.ComposedParagraph, _source.CoveredParagraphs, 1, 0);
        _textInputVersion++;
        Changed(ref _selectionVersion);
        _blinker.Restart();
        _caretLayer.InvalidatePaint();
        InvalidatePaint();
        InvalidateSemantics();
        RevealCaret();
    }

    /// <summary>Puts accepted text in the composition's place, over the selection, as one undo step.</summary>
    private void AcceptComposition(string text)
    {
        CharacterFormat? typing = _typingFormat;
        EndComposition();
        if (text.Length == 0)
            return;
        int start = SelectionStartUntracked, end = SelectionEndUntracked;
        if (HasSelection && _document.GetText(start, end) == text && HoldsObject(start, end))
        {
            // Accepted as it was: the text cannot say which objects it means, so the ones covered stay.
            SetSelection(end, new TextPosition(end));
            return;
        }

        _typingFormat = typing; // The format the provisional text was shown in.
        Type(text, EditKind.Typing);
        _document.EndCoalescing();
    }

    private bool HoldsObject(int start, int end)
    {
        for (int i = start; i < end; i++)
        {
            if (_document.CharAt(i) == InlineObject.Character && _document.GetFormatAt(i).Object is not null)
                return true;
        }

        return false;
    }

    /// <summary>Keeps the composition's text as it stands, as typed text: before a click, a command or losing focus.</summary>
    private void CommitComposition()
    {
        if (_composing)
            AcceptComposition(_composed);
    }

    /// <summary>
    /// Moves the selection a composition is to replace with a change made elsewhere: text inserted at its start goes
    /// before the text to replace, or after a caret. False if the change took or split some of the text to replace.
    /// </summary>
    private bool TryMoveReplaced(in RichTextChange change)
    {
        if (!HasSelection)
        {
            _anchor = MapThrough(change, _anchor);
            _caret = new TextPosition(_anchor);
            return true;
        }

        int end = change.Start + change.RemovedLength;
        if (change.Start < SelectionEndUntracked && end > SelectionStartUntracked)
            return false;
        if (end <= SelectionStartUntracked)
        {
            int delta = change.InsertedLength - change.RemovedLength;
            _anchor += delta;
            _caret = new TextPosition(_caret.Index + delta, _caret.Affinity);
        }

        return true;
    }

    // ---- The text shown ----

    /// <summary>The caret in the text shown: while composing, the input method's.</summary>
    private TextPosition ShownCaret => _composing
        ? new TextPosition(SelectionStartUntracked + _composedSelectionStart + _composedSelectionLength)
        : _caret;

    /// <summary>The selection's fixed end in the text shown.</summary>
    private int ShownAnchor => _composing ? SelectionStartUntracked + _composedSelectionStart : _anchor;

    /// <summary>
    /// Where an offset is once <see cref="CommitComposition"/> has put the composition in the selection's place: a document
    /// offset, or one of the text shown.
    /// </summary>
    private int AfterCommit(int offset, bool shown)
    {
        if (_composed.Length == 0 && !shown)
            return offset;
        int start = SelectionStartUntracked, replaced = SelectionEndUntracked - start;
        if (shown) // The same text, unless nothing is composed and what the composition covers comes back.
            return _composing && _composed.Length == 0 && offset > start ? offset + replaced : offset;
        if (offset < start || (offset == start && replaced > 0))
            return offset;
        return offset < start + replaced ? start + _composed.Length : offset + _composed.Length - replaced;
    }

    // ---- The text as the input method sees it ----

    // Counts the changes of the text shown, the document's and the composition's.
    private int _textInputVersion;

    TextInputPurpose ITextInputTarget.Purpose => TextInputPurpose.MultilineText;

    Rect ITextInputTarget.CaretBounds => _layout.ParagraphCount == 0 ? default : CaretBox(ShownCaret);

    TextInputContent ITextInputTarget.Content => new(_source.Length, ShownAnchor, ShownCaret.Index,
        _composing ? SelectionStartUntracked : -1, _composed.Length, _textInputVersion);

    string ITextInputTarget.ReadText(int start, int length) => _source.GetText(start, length);

    void ITextInputTarget.SelectText(int anchor, int caret) => SelectShown(anchor, caret);

    /// <summary>Selects a range of the text shown; a composition in progress is entered as it stands.</summary>
    private void SelectShown(int anchor, int caret)
    {
        anchor = AfterCommit(anchor, shown: true);
        caret = AfterCommit(caret, shown: true);
        CommitComposition();
        Select(anchor, caret);
    }

    /// <summary>
    /// The input method replaces a range (an autocorrection, the text around the caret deleted), as one step, in the
    /// format of what it replaces. A selection inside the range leaves the caret after the new text; any other moves with
    /// the text around it.
    /// </summary>
    void ITextInputTarget.ReplaceText(int start, int length, ReadOnlySpan<char> text)
    {
        if (IsReadOnly || !IsEffectivelyEnabled)
            return;
        int end = (int)Math.Min((long)start + Math.Max(0, length), _source.Length);
        start = AfterCommit(Math.Clamp(start, 0, _source.Length), shown: true);
        end = Math.Max(start, AfterCommit(Math.Max(0, end), shown: true));
        CommitComposition();
        string typed = RichTextDocument.Normalize(text);
        if (start == end && typed.Length == 0)
            return;
        int anchor = _anchor, caret = _caret.Index;
        CharacterFormat format = start == end
            ? _document.TypingFormatAt(start)
            : _document.GetCharacterFormatState(start, end).Format with { Object = null };
        Apply(EditKind.Other, start, end, typed, format, null, start + typed.Length);
        if (Math.Min(anchor, caret) < start || Math.Max(anchor, caret) > end)
            Select(Map(anchor), Map(caret));

        int Map(int offset) => offset <= start ? offset : offset >= end ? offset + typed.Length - (end - start) : start + typed.Length;
    }

    Rect ITextInputTarget.TextBounds(int start, int length)
    {
        Span<Rect> first = stackalloc Rect[1];
        ((ITextInputTarget)this).TextBounds(start, length, first);
        return first[0];
    }

    // A rectangle for each line the range is on, as the layout gives them; the caret for an empty range.
    int ITextInputTarget.TextBounds(int start, int length, Span<Rect> lines)
    {
        if (lines.IsEmpty)
            return 0;
        if (_layout.ParagraphCount == 0 || _layout.ParagraphCount != _source.ParagraphCount)
        {
            lines[0] = default;
            return 1;
        }

        int total = _source.Length;
        start = Math.Clamp(start, 0, total);
        int end = (int)Math.Min((long)start + Math.Max(0, length), total);
        int count = end > start ? _layout.GetRangeLineRects(start, end, lines, _top) : 0;
        if (count == 0)
        {
            lines[0] = CaretBox(new TextPosition(start));
            return 1;
        }

        for (int i = 0; i < count; i++)
        {
            Rect line = lines[i];
            lines[i] = new Rect(_padding.Left + line.X, _padding.Top + line.Y, MathF.Max(1, line.Width), line.Height);
        }

        return count;
    }

    int ITextInputTarget.HitTestText(Point point)
    {
        if (_layout.ParagraphCount == 0 || _layout.ParagraphCount != _source.ParagraphCount ||
            !new Rect(_padding.Left, _padding.Top, _viewport.Width, _viewport.Height).Contains(point))
            return -1;
        int at = HitTest(point).Index;
        Span<Rect> rects = stackalloc Rect[4];
        return Holds(at, Editing.TextBoundaries.NextGrapheme(_source, at), rects) ? at
            : Editing.TextBoundaries.PreviousGrapheme(_source, at) is int previous && Holds(previous, at, rects) ? previous
            : -1;

        bool Holds(int from, int to, Span<Rect> rects)
        {
            if (to <= from)
                return false;
            int count = _layout.GetRangeRects(from, to, rects, _top);
            for (int i = 0; i < count; i++)
            {
                if (rects[i].Contains(new Point(point.X - _padding.Left, point.Y - _padding.Top)))
                    return true;
            }

            return false;
        }
    }
}
