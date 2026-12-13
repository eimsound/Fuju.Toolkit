namespace Fuju.Editor;

/// <summary>
/// An input method's composition: shown in the text while it lasts, outside the undo history, and taken out again when
/// it ends; the text it commits then arrives as typing.
/// </summary>
internal sealed partial class EditorModel
{
    private bool _composing;
    private int _compositionStart;
    private int _compositionLength;
    private string _compositionReplaced = "";

    /// <summary>Whether a composition is in progress.</summary>
    public bool IsComposing => _composing;

    /// <summary>Where the composition stands in the text.</summary>
    public int CompositionStart => _compositionStart;

    /// <summary>How long the composition is.</summary>
    public int CompositionLength => _composing ? _compositionLength : 0;

    /// <summary>Starts a composition at the primary selection, the only one kept: the composition replaces its text.</summary>
    public void StartComposition()
    {
        if (IsReadOnly)
            return;
        if (_composing)
            EndComposition();
        CollapseToPrimary();
        _autoClosed.Clear();
        EditorSelection s = Primary;
        _composing = true;
        _compositionStart = s.Start;
        _compositionLength = s.End - s.Start;
        _compositionReplaced = _document.Rope.GetText(s.Start, s.End - s.Start);
    }

    /// <summary>Shows the composition's text now, with its own selection (relative to the text).</summary>
    public void UpdateComposition(ReadOnlySpan<char> text, int selectionStart, int selectionLength)
    {
        if (IsReadOnly)
            return;
        if (!_composing)
            StartComposition();
        if (text.Contains('\r'))
            text = CodeDocument.Normalize(text.ToString());
        _document.ApplyComposition(_compositionStart, _compositionLength, text);
        _compositionLength = text.Length;
        int caret = _compositionStart + Math.Clamp(selectionStart, 0, text.Length);
        int end = Math.Clamp(caret + Math.Max(0, selectionLength), caret, _compositionStart + text.Length);
        _selections[0] = new EditorSelection(caret, end);
        _goals[0] = float.NaN;
        _primary = 0;
        SelectionsChanged?.Invoke();
    }

    /// <summary>Ends the composition: its text goes and the text it replaced comes back selected, for the committed text to replace.</summary>
    public void EndComposition()
    {
        if (!_composing)
            return;
        _document.ApplyComposition(_compositionStart, _compositionLength, _compositionReplaced);
        _composing = false;
        int start = _compositionStart;
        _selections[0] = new EditorSelection(start, start + _compositionReplaced.Length);
        _goals[0] = float.NaN;
        _primary = 0;
        _compositionReplaced = "";
        SelectionsChanged?.Invoke();
    }

    /// <summary>Ends a composition the platform still runs, as an edit arrives that is not its commit.</summary>
    private void EndCompositionQuietly() => EndComposition();

    /// <summary>Takes the composition out of the text (the editor lost focus, its document changed).</summary>
    public void CancelComposition() => EndComposition();

    /// <summary>Keeps the composition's text as typed (a command came while composing), the composition over.</summary>
    public void CommitCompositionAsItStands()
    {
        if (!_composing)
            return;
        string composed = _document.Rope.GetText(_compositionStart, _compositionLength);
        EndComposition();
        if (composed.Length == 0)
            return;
        EditorSelection s = Primary;
        Queue(s.Start, s.End, composed);
        Commit(EditKind.Typing);
    }
}
