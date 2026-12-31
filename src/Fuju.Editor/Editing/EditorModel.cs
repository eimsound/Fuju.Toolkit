namespace Fuju.Editor;

/// <summary>
/// How the view lays lines out, as the editing commands need it: moving up and down by visual rows (a wrapped line has
/// several) towards a remembered horizontal position, the ends of a row, and the rows in a page. Without a view the
/// model counts columns (<see cref="ColumnLayout"/>).
/// </summary>
internal interface IEditorLayout
{
    /// <summary>The offset <paramref name="rows"/> visual rows up (negative) or down from another, nearest the goal position, which a NaN goal sets from the offset.</summary>
    int MoveRows(int offset, int rows, ref float goal);

    /// <summary>Where the visual row holding an offset starts.</summary>
    int RowStart(int offset);

    /// <summary>Where the visual row holding an offset ends (before a wrapped row's break or the line's end).</summary>
    int RowEnd(int offset);

    /// <summary>How many rows a page moves.</summary>
    int PageRows { get; }
}

/// <summary>
/// The editing core of a code editor, without nodes or painting: the document, the selections (one or several, one of
/// them primary), the language's line states, and every command (movement, typing with its pairs and indentation,
/// deletion, line operations, input-method composition, undo). The editor node drives it; tests drive it directly.
/// </summary>
internal sealed partial class EditorModel
{
    private readonly List<EditorSelection> _selections = [EditorSelection.At(0)];
    private readonly List<float> _goals = [float.NaN];
    private readonly List<TextEdit> _edits = [];
    private readonly List<EditorSelection> _after = [];
    private CodeDocument _document;
    private SyntaxLanguage _language = SyntaxLanguage.PlainText;
    private int _primary;
    private bool _editing;

    public EditorModel(CodeDocument document)
    {
        _document = document;
        States = new LineStates(document, _language.Grammar);
        Layout = new ColumnLayout(this);
        _document.TextChanged += OnDocumentChanged;
    }

    public CodeDocument Document => _document;

    public LineStates States { get; private set; }

    /// <summary>How lines are laid out for vertical movement.</summary>
    public IEditorLayout Layout { get; set; }

    public SyntaxLanguage Language
    {
        get => _language;
        set
        {
            _language = value;
            States.Grammar = value.Grammar;
        }
    }

    public int TabSize { get; set; } = 4;

    public bool InsertSpaces { get; set; } = true;

    public bool IsReadOnly { get; set; }

    /// <summary>The selections, ascending and not overlapping.</summary>
    public IReadOnlyList<EditorSelection> Selections => _selections;

    public int PrimaryIndex => _primary;

    public EditorSelection Primary => _selections[_primary];

    /// <summary>Called after the selections change, by a command or by an edit that moved them.</summary>
    public Action? SelectionsChanged { get; set; }

    /// <summary>Called after an edit of the model's own (a command, undo or redo) is complete, whatever changes it reported.</summary>
    public Action? EditCompleted { get; set; }

    /// <summary>Whether the model is applying an edit of its own now.</summary>
    public bool IsApplying => _editing;

    /// <summary>Called after each change of the document, whoever made it, once the model has followed it.</summary>
    public Action<DocumentChange>? DocumentChanged { get; set; }

    /// <summary>Follows another document: the selections go to its start.</summary>
    public void SetDocument(CodeDocument document)
    {
        if (ReferenceEquals(document, _document))
            return;
        EndComposition();
        _document.TextChanged -= OnDocumentChanged;
        _document = document;
        _document.TextChanged += OnDocumentChanged;
        States = new LineStates(document, _language.Grammar);
        _autoClosed.Clear();
        SetSelection(0, 0);
    }

    /// <summary>Stops following the document (the editor left the window).</summary>
    public void Detach() => _document.TextChanged -= OnDocumentChanged;

    /// <summary>Follows the document again, its states computed afresh.</summary>
    public void Reattach()
    {
        _document.TextChanged -= OnDocumentChanged;
        _document.TextChanged += OnDocumentChanged;
        States.Reset();
        ClampSelections();
    }

    // ---- Selections ----

    /// <summary>
    /// One selection, from <paramref name="anchor"/> to <paramref name="caret"/>, replacing every other. A composition in
    /// progress is entered as it stands first, and moves the offsets with the text.
    /// </summary>
    public void SetSelection(int anchor, int caret)
    {
        if (_composing)
        {
            anchor = AfterCommit(anchor);
            caret = AfterCommit(caret);
            CommitCompositionAsItStands();
        }

        int length = _document.Rope.Length;
        _selections.Clear();
        _goals.Clear();
        _selections.Add(new EditorSelection(Math.Clamp(anchor, 0, length), Math.Clamp(caret, 0, length)));
        _goals.Add(float.NaN);
        _primary = 0;
        _document.EndCoalescing();
        SelectionsChanged?.Invoke();
    }

    /// <summary>Several selections; the one at <paramref name="primary"/> is the primary one.</summary>
    public void SetSelections(ReadOnlySpan<EditorSelection> selections, int primary)
    {
        if (selections.IsEmpty)
        {
            SetSelection(0, 0);
            return;
        }

        CommitCompositionAsItStands();
        int length = _document.Rope.Length;
        _selections.Clear();
        _goals.Clear();
        foreach (EditorSelection s in selections)
        {
            _selections.Add(new EditorSelection(Math.Clamp(s.Anchor, 0, length), Math.Clamp(s.Caret, 0, length)));
            _goals.Add(float.NaN);
        }

        _primary = Math.Clamp(primary, 0, _selections.Count - 1);
        Normalize();
        _document.EndCoalescing();
        SelectionsChanged?.Invoke();
    }

    /// <summary>Adds a selection, which becomes the primary one.</summary>
    public void AddSelection(int anchor, int caret)
    {
        CommitCompositionAsItStands();
        int length = _document.Rope.Length;
        _selections.Add(new EditorSelection(Math.Clamp(anchor, 0, length), Math.Clamp(caret, 0, length)));
        _goals.Add(float.NaN);
        _primary = _selections.Count - 1;
        Normalize();
        _document.EndCoalescing();
        SelectionsChanged?.Invoke();
    }

    /// <summary>Keeps the primary selection alone; whether there were others.</summary>
    public bool CollapseToPrimary()
    {
        if (_selections.Count == 1)
            return false;
        EditorSelection primary = Primary;
        SetSelection(primary.Anchor, primary.Caret);
        return true;
    }

    /// <summary>Sorts the selections and merges those that overlap, keeping track of the primary one.</summary>
    private void Normalize()
    {
        if (_selections.Count == 1)
            return;
        EditorSelection primary = _selections[_primary];
        // Insertion sort: the list is short and nearly sorted.
        for (int i = 1; i < _selections.Count; i++)
        {
            EditorSelection s = _selections[i];
            float g = _goals[i];
            int j = i - 1;
            while (j >= 0 && _selections[j].Start > s.Start)
            {
                _selections[j + 1] = _selections[j];
                _goals[j + 1] = _goals[j];
                j--;
            }

            _selections[j + 1] = s;
            _goals[j + 1] = g;
        }

        int n = 0;
        _primary = 0;
        for (int i = 0; i < _selections.Count; i++)
        {
            EditorSelection s = _selections[i];
            bool isPrimary = s == primary;
            if (n > 0)
            {
                EditorSelection last = _selections[n - 1];
                if (s.Start < last.End || s.Start == last.Start)
                {
                    int start = Math.Min(last.Start, s.Start), end = Math.Max(last.End, s.End);
                    bool forward = last.Caret >= last.Anchor;
                    _selections[n - 1] = forward ? new EditorSelection(start, end) : new EditorSelection(end, start);
                    if (isPrimary)
                        _primary = n - 1;
                    continue;
                }
            }

            if (isPrimary)
                _primary = n;
            _selections[n] = s;
            _goals[n] = _goals[i];
            n++;
        }

        _selections.RemoveRange(n, _selections.Count - n);
        _goals.RemoveRange(n, _goals.Count - n);
    }

    private void ClampSelections()
    {
        int length = _document.Rope.Length;
        for (int i = 0; i < _selections.Count; i++)
        {
            EditorSelection s = _selections[i];
            _selections[i] = new EditorSelection(Math.Clamp(s.Anchor, 0, length), Math.Clamp(s.Caret, 0, length));
        }

        Normalize();
        SelectionsChanged?.Invoke();
    }

    /// <summary>The selected text of every selection, joined by line breaks.</summary>
    public string SelectedText()
    {
        var builder = new System.Text.StringBuilder();
        for (int i = 0; i < _selections.Count; i++)
        {
            EditorSelection s = _selections[i];
            if (i > 0)
                builder.Append('\n');
            builder.Append(_document.Span(s.Start, s.End - s.Start));
        }

        return builder.ToString();
    }

    public bool HasSelectedText
    {
        get
        {
            foreach (EditorSelection s in _selections)
            {
                if (!s.IsEmpty)
                    return true;
            }

            return false;
        }
    }

    // ---- Edits ----

    /// <summary>
    /// Applies the edits gathered in <see cref="_edits"/> (one per selection, ascending, each with the selection it leaves in
    /// <see cref="_after"/>, relative to the edit's start in the new text) as one step, and selects what they leave.
    /// </summary>
    private bool Commit(EditKind kind)
    {
        if (_edits.Count == 0)
            return false;
        Span<EditorSelection> before = _selections.Count <= 32 ? stackalloc EditorSelection[_selections.Count] : new EditorSelection[_selections.Count];
        for (int i = 0; i < _selections.Count; i++)
            before[i] = _selections[i];

        // The selections after: each edit's own, moved by the edits before it.
        Span<EditorSelection> after = _after.Count <= 32 ? stackalloc EditorSelection[_after.Count] : new EditorSelection[_after.Count];
        int shift = 0;
        int real = 0;
        for (int i = 0; i < _edits.Count; i++)
        {
            TextEdit edit = _edits[i];
            int at = edit.Start + shift;
            after[i] = new EditorSelection(at + _after[i].Anchor, at + _after[i].Caret);
            shift += edit.Text.Length - (edit.End - edit.Start);
            if (edit.End > edit.Start || edit.Text.Length > 0)
                _edits[real++] = edit;
        }

        _edits.RemoveRange(real, _edits.Count - real);
        EditorSelection primaryAfter = after[Math.Min(_primary, after.Length - 1)];
        _editing = true;
        try
        {
            if (_edits.Count > 0)
                _document.Apply(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_edits), kind, this, before, after);
        }
        finally
        {
            _editing = false;
        }

        _edits.Clear();
        _after.Clear();
        SetAfter(after, primaryAfter);
        return true;
    }

    /// <summary>Queues an edit for the next <see cref="Commit"/>, with the selection it leaves relative to its start in the new text.</summary>
    private void Queue(int start, int end, string text, int anchorAfter, int caretAfter)
    {
        _edits.Add(new TextEdit(start, end, text));
        _after.Add(new EditorSelection(anchorAfter, caretAfter));
    }

    /// <summary>Queues an edit that leaves the caret after its text.</summary>
    private void Queue(int start, int end, string text) => Queue(start, end, text, text.Length, text.Length);

    private void OnDocumentChanged(DocumentChange change)
    {
        States.OnChanged(change);
        MapAutoClosed(change);
        if (!_editing)
        {
            // Someone else changed the text (code, another editor, undo of their step): the selections follow it, and a
            // composition the text it is to replace.
            bool composing = TryMoveReplaced(Primary, change, out EditorSelection replaced) && _composing;
            if (!composing)
                ClearComposition();
            for (int i = 0; i < _selections.Count; i++)
            {
                EditorSelection s = _selections[i];
                _selections[i] = new EditorSelection(Map(s.Anchor, change), Map(s.Caret, change));
            }

            if (composing)
                _selections[_primary] = replaced;
            if (change.IsReset)
                SetSelectionsToStart();
            Normalize();
            DocumentChanged?.Invoke(change);
            SelectionsChanged?.Invoke();
            return;
        }

        DocumentChanged?.Invoke(change);
    }

    private void SetSelectionsToStart()
    {
        _selections.Clear();
        _goals.Clear();
        _selections.Add(EditorSelection.At(0));
        _goals.Add(float.NaN);
        _primary = 0;
    }

    /// <summary>Where an offset goes when a change happens: after it if the change was before or at it, into its start if it removed it.</summary>
    private static int Map(int offset, in DocumentChange change)
    {
        if (offset <= change.Start)
            return offset;
        if (offset >= change.Start + change.RemovedLength)
            return offset + change.InsertedLength - change.RemovedLength;
        return change.Start + change.InsertedLength;
    }

    // ---- Undo ----

    public bool Undo()
    {
        if (IsReadOnly)
            return false;
        CommitCompositionAsItStands();
        _editing = true;
        bool undone;
        UndoStep? step;
        try
        {
            undone = _document.UndoStep(out step);
        }
        finally
        {
            _editing = false;
        }

        if (!undone)
            return false;
        _autoClosed.Clear();
        RestoreAfterHistory(step!, step!.Before);
        EditCompleted?.Invoke();
        return true;
    }

    public bool Redo()
    {
        if (IsReadOnly)
            return false;
        CommitCompositionAsItStands();
        _editing = true;
        bool redone;
        UndoStep? step;
        try
        {
            redone = _document.RedoStep(out step);
        }
        finally
        {
            _editing = false;
        }

        if (!redone)
            return false;
        RestoreAfterHistory(step!, step!.After);
        EditCompleted?.Invoke();
        return true;
    }

    /// <summary>After undo or redo: the step's own selections if this editor made it, else the caret at the first edit.</summary>
    private void RestoreAfterHistory(UndoStep step, EditorSelection[] selections)
    {
        if (ReferenceEquals(step.Owner, this) && selections.Length > 0)
        {
            SetSelections(selections, Math.Min(_primary, selections.Length - 1));
            return;
        }

        int at = step.Edits.Count > 0 ? Math.Min(step.Edits[0].Start, _document.Rope.Length) : 0;
        SetSelection(at, at);
    }

    // ---- Lines ----

    public int LineOf(int offset) => _document.Rope.LineOf(offset);

    public int LineStart(int line) => _document.Rope.LineStart(line);

    public int LineEnd(int line) => _document.LineEnd(line, _document.Rope.LineStart(line));

    /// <summary>The leading white space of a line.</summary>
    public ReadOnlySpan<char> IndentOf(int line)
    {
        ReadOnlySpan<char> text = _document.LineSpan(line);
        int i = 0;
        while (i < text.Length && text[i] is ' ' or '\t')
            i++;
        return text[..i];
    }

    /// <summary>The visual width of an indentation, tabs to the next stop.</summary>
    public int IndentWidth(ReadOnlySpan<char> indent) => TextUnits.ColumnOf(indent, indent.Length, TabSize);

    /// <summary>One level of indentation: a tab, or as many spaces as a tab is wide.</summary>
    public string IndentUnit => InsertSpaces ? new string(' ', TabSize) : "\t";

    /// <summary>An indentation of a visual width, in the editor's tabs or spaces.</summary>
    public string MakeIndent(int width)
    {
        width = Math.Max(0, width);
        if (InsertSpaces)
            return new string(' ', width);
        return new string('\t', width / TabSize) + new string(' ', width % TabSize);
    }

    /// <summary>The lines a selection covers, not counting a last line it only reaches the start of.</summary>
    public (int First, int Last) LinesOf(EditorSelection selection)
    {
        int first = LineOf(selection.Start);
        int last = LineOf(selection.End);
        if (last > first && selection.End == LineStart(last))
            last--;
        return (first, last);
    }
}

/// <summary>Vertical movement by lines and columns, without a view: a tab advances to the next stop.</summary>
internal sealed class ColumnLayout(EditorModel model) : IEditorLayout
{
    public int PageRows => 20;

    public int MoveRows(int offset, int rows, ref float goal)
    {
        CodeDocument document = model.Document;
        int line = model.LineOf(offset);
        int start = model.LineStart(line);
        if (float.IsNaN(goal))
            goal = TextUnits.ColumnOf(document.LineSpan(line), offset - start, model.TabSize);
        int target = line + rows;
        if (target < 0)
            return 0;
        if (target >= document.Rope.LineCount)
            return document.Rope.Length;
        int targetStart = model.LineStart(target);
        return targetStart + TextUnits.IndexOfColumn(document.LineSpan(target), (int)goal, model.TabSize);
    }

    public int RowStart(int offset) => model.LineStart(model.LineOf(offset));

    public int RowEnd(int offset) => model.LineEnd(model.LineOf(offset));
}
