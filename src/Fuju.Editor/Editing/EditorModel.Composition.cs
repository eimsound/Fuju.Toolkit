using Fuju.Accessibility;
using Fuju.Platform;

namespace Fuju.Editor;

/// <summary>What an input method composes: its text, and the range of the document (the primary selection) it shows in the place of.</summary>
internal readonly struct Composition(int start, int replaced, string text)
{
    public int Start { get; } = start;

    public int Replaced { get; } = replaced;

    public string Text { get; } = text;
}

/// <summary>
/// An input method's composition. It is this editor's alone: the view shows it in the place of the primary selection,
/// and neither the document nor the selections change until the input method enters text, which then arrives as typing
/// at every selection. An edit made elsewhere moves it with the text, and ends it if it changes the text the
/// composition is to replace.
/// </summary>
/// <remarks>
/// Offsets are the document's, except where a name says "shown": those count the text as the view shows it, the
/// composition in the place of what it replaces. The two are the same while nothing is composed.
/// </remarks>
internal sealed partial class EditorModel
{
    private bool _composing;
    private string _composed = "";
    private int _composedSelectionStart, _composedSelectionLength;
    private CompositionClause[] _clauses = [];

    /// <summary>Whether a composition is in progress.</summary>
    public bool IsComposing => _composing;

    /// <summary>What is composed, or null.</summary>
    public Composition? Composition => _composing ? new Composition(Primary.Start, Primary.End - Primary.Start, _composed) : null;

    /// <summary>Where the composition starts, the same in the document and in the text shown.</summary>
    public int CompositionStart => Primary.Start;

    /// <summary>How long the composition is.</summary>
    public int CompositionLength => _composed.Length;

    /// <summary>The clauses the input method marks, relative to the composition's start.</summary>
    public ReadOnlySpan<CompositionClause> CompositionClauses => _clauses;

    /// <summary>Called after what is composed changes, other than with the document.</summary>
    public Action? CompositionChanged { get; set; }

    /// <summary>Starts a composition, empty yet, in the place of the primary selection.</summary>
    public void StartComposition()
    {
        if (IsReadOnly)
            return;
        EndComposition();
        _document.EndCoalescing();
        _composing = true;
        CompositionChanged?.Invoke();
        SelectionsChanged?.Invoke();
    }

    /// <summary>Shows the composition's text now, with its own selection (relative to the text) and clauses.</summary>
    public void UpdateComposition(ReadOnlySpan<char> text, int selectionStart, int selectionLength, ReadOnlySpan<CompositionClause> clauses = default)
    {
        if (IsReadOnly)
            return;
        if (!_composing)
            StartComposition();
        _composed = CodeDocument.Normalize(text.ToString());
        _composedSelectionStart = Math.Clamp(selectionStart, 0, _composed.Length);
        _composedSelectionLength = Math.Clamp(selectionLength, 0, _composed.Length - _composedSelectionStart);
        _clauses = clauses.ToArray();
        CompositionChanged?.Invoke();
        SelectionsChanged?.Invoke();
    }

    /// <summary>Ends the composition, which leaves nothing behind.</summary>
    public void EndComposition()
    {
        if (!_composing)
            return;
        ClearComposition();
        CompositionChanged?.Invoke();
        SelectionsChanged?.Invoke();
    }

    private void ClearComposition()
    {
        _composing = false;
        _composed = "";
        _composedSelectionStart = _composedSelectionLength = 0;
        _clauses = [];
    }

    /// <summary>Enters the composition's text as it stands (a command or a selection came while composing), the composition over.</summary>
    public void CommitCompositionAsItStands()
    {
        string composed = _composed;
        EndComposition();
        if (composed.Length == 0)
            return;
        foreach (EditorSelection s in _selections)
            Queue(s.Start, s.End, composed);
        Commit(EditKind.Other);
    }

    /// <summary>
    /// Where a change made elsewhere takes the selection a composition is to replace: text inserted at its start goes
    /// before the text to replace, or after a caret. False if the change took or split some of the text to replace.
    /// </summary>
    private static bool TryMoveReplaced(EditorSelection s, in DocumentChange change, out EditorSelection moved)
    {
        moved = s;
        if (change.IsReset)
            return false;
        if (s.IsEmpty)
        {
            moved = EditorSelection.At(Map(s.Caret, change));
            return true;
        }

        int end = change.Start + change.RemovedLength;
        if (change.Start < s.End && end > s.Start)
            return false;
        if (end <= s.Start)
        {
            int delta = change.InsertedLength - change.RemovedLength;
            moved = new EditorSelection(s.Anchor + delta, s.Caret + delta);
        }

        return true;
    }

    // ---- The text shown ----

    /// <summary>
    /// A document offset in the text shown. Where it touches the composition, the start of a range goes after it and the
    /// end of one (<paramref name="end"/>) before it, so that a range never takes the composition in from its edge.
    /// </summary>
    public int ToShown(int offset, bool end = false)
    {
        if (!_composing || offset < CompositionStart)
            return offset;
        int start = CompositionStart, replacedEnd = Primary.End;
        if (offset > replacedEnd || (offset == replacedEnd && !(end && offset == start)))
            return offset + _composed.Length - (replacedEnd - start);
        return end ? start : start + _composed.Length;
    }

    /// <summary>An offset of the text shown in the document; one inside the composition is where it starts.</summary>
    public int ToDocument(int shown)
    {
        if (!_composing || shown <= CompositionStart)
            return shown;
        int start = CompositionStart, end = start + _composed.Length;
        return shown < end ? start : shown - _composed.Length + (Primary.End - start);
    }

    /// <summary>A selection in the text shown: for the primary one while composing, the input method's own.</summary>
    public EditorSelection ShownSelection(int index)
    {
        EditorSelection s = _selections[index];
        if (!_composing)
            return s;
        if (index == _primary)
        {
            int start = CompositionStart + _composedSelectionStart;
            return new EditorSelection(start, start + _composedSelectionLength);
        }

        return new EditorSelection(ToShown(s.Anchor, end: s.Anchor > s.Caret), ToShown(s.Caret, end: s.Caret > s.Anchor));
    }

    /// <summary>The primary selection in the text shown.</summary>
    public EditorSelection ShownPrimary => ShownSelection(_primary);

    /// <summary>Whether a document range holds the composition, which splits what it marks.</summary>
    public bool IsSplitByComposition(int start, int end) => _composing && start < Primary.End && end > CompositionStart;

    /// <summary>Where a diagnostic is in the text shown; false for one on the text the composition replaces.</summary>
    public bool TryShow(TextAnnotation item, out int start, out int end)
    {
        start = ToShown(item.Start);
        end = item.Start == item.End ? start : ToShown(item.End, end: true);
        return end > start || item.Start == item.End;
    }

    /// <summary>
    /// Moves the selection to offsets of the text shown, as the input method and assistive technologies count them; a
    /// composition in progress is entered as it stands.
    /// </summary>
    public void SelectShown(int anchor, int caret)
    {
        anchor = FromShownAfterCommit(anchor);
        caret = FromShownAfterCommit(caret);
        CommitCompositionAsItStands();
        SetSelection(anchor, caret);
    }

    /// <summary>
    /// Replaces a range of the text shown, as the input method counts it, as one step; a composition in progress is
    /// entered as it stands first. A primary selection inside the range leaves the caret after the new text; any other
    /// moves with the text around it.
    /// </summary>
    public void ReplaceShown(int start, int end, string text)
    {
        start = FromShownAfterCommit(start);
        end = FromShownAfterCommit(end);
        CommitCompositionAsItStands();
        Replace(start, end, text, selectAfter: Primary.Start >= start && Primary.End <= end);
    }

    /// <summary>Where a document offset is once <see cref="CommitCompositionAsItStands"/> has entered the composition at every selection.</summary>
    private int AfterCommit(int offset)
    {
        if (_composed.Length == 0)
            return offset;
        int shift = 0;
        foreach (EditorSelection s in _selections)
        {
            if (offset < s.End)
                return offset <= s.Start ? offset + shift : s.Start + shift + _composed.Length;
            shift += _composed.Length - (s.End - s.Start);
        }

        return offset + shift;
    }

    private int FromShownAfterCommit(int shown)
    {
        int start = CompositionStart;
        if (_composed.Length == 0 || shown < start || shown > start + _composed.Length)
            return AfterCommit(ToDocument(shown));

        // In the composition, whose own caret has those before it.
        int shift = 0;
        for (int i = 0; i < _primary; i++)
            shift += _composed.Length - (_selections[i].End - _selections[i].Start);
        return shown + shift;
    }
}
