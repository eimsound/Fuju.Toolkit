using System.Text;

namespace Fuju.Editor;

/// <summary>
/// The text a code editor edits, for documents too large to pass around as a string: a rope indexed by line, so that
/// opening, typing into and reading lines of a document of a hundred thousand lines takes time in proportion to the
/// edit, not the document. It is tracked state: a lambda that reads <see cref="Length"/>, <see cref="LineCount"/>,
/// <see cref="Version"/>, <see cref="CanUndo"/> or <see cref="Text"/> runs again after each change.
/// </summary>
/// <remarks>
/// <para>
/// Lines are separated by <c>\n</c>. Text given to the document, by code or by the user, has its <c>\r\n</c> and lone
/// <c>\r</c> line breaks turned into <c>\n</c>.
/// </para>
/// <para>
/// Undo belongs to the document: every editor showing it shares one history, and each keeps its own selections. Typing
/// is grouped into one step per word, as Fuju's text box groups it: a step ends where a space follows a word, when the
/// caret moves, or when another kind of edit happens; consecutive backspaces are one step, and so are consecutive forward
/// deletions. <see cref="Replace"/> and <see cref="Insert"/> are steps of their own; setting <see cref="Text"/> clears
/// the history.
/// </para>
/// </remarks>
public sealed partial class CodeDocument : Observable
{
    private const int HistoryLimit = 1000;

    private readonly Rope _rope = new();
    private readonly List<UndoStep> _undo = [];
    private readonly List<UndoStep> _redo = [];
    private bool _coalesce;
    private int _version;
    private char[] _lineBuffer = new char[256];

    /// <summary>Creates a document holding a text.</summary>
    public CodeDocument(string text = "")
    {
        ArgumentNullException.ThrowIfNull(text);
        _rope.Load(Normalize(text));
    }

    /// <summary>Raised after each change, whoever made it (an editor, an input method's composition, or code).</summary>
    public event Action<DocumentChange>? TextChanged;

    /// <summary>
    /// The whole text, with <c>\n</c> between lines. Reading it builds the string: for a large document prefer
    /// <see cref="GetLine"/> and <see cref="GetText"/>. Setting it replaces the content and clears the undo history.
    /// </summary>
    public string Text
    {
        get
        {
            Track(ref _version);
            return _rope.ToString();
        }
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            VerifyAccess();
            int oldLength = _rope.Length, oldBreaks = _rope.Breaks;
            _rope.Load(Normalize(value));
            _undo.Clear();
            _redo.Clear();
            _coalesce = false;
            var change = new DocumentChange(0, oldLength, _rope.Length, 0, oldBreaks, _rope.Breaks, false, true);
            AdvanceVersion(change);
            Changed(ref _version);
            TextChanged?.Invoke(change);
        }
    }

    /// <summary>The length of the text, in UTF-16 code units.</summary>
    public int Length
    {
        get
        {
            Track(ref _version);
            return _rope.Length;
        }
    }

    /// <summary>The number of lines: one more than the line breaks.</summary>
    public int LineCount
    {
        get
        {
            Track(ref _version);
            return _rope.LineCount;
        }
    }

    /// <summary>A number that increases with every change.</summary>
    public int Version
    {
        get
        {
            Track(ref _version);
            return _version;
        }
    }

    /// <summary>Whether there is an edit to undo.</summary>
    public bool CanUndo
    {
        get
        {
            Track(ref _version);
            return _undo.Count > 0;
        }
    }

    /// <summary>Whether there is an undone edit to redo.</summary>
    public bool CanRedo
    {
        get
        {
            Track(ref _version);
            return _redo.Count > 0;
        }
    }

    /// <summary>The text of a line, without its line break.</summary>
    public string GetLine(int line)
    {
        int start = _rope.LineStart(line);
        return _rope.GetText(start, LineEnd(line, start) - start);
    }

    /// <summary>The offset where a line starts.</summary>
    public int GetLineStart(int line) => _rope.LineStart(line);

    /// <summary>The length of a line, without its line break.</summary>
    public int GetLineLength(int line) => _rope.LineLength(line);

    /// <summary>The line an offset is on.</summary>
    public int GetLineOfOffset(int offset) => _rope.LineOf(offset);

    /// <summary>The text between two offsets.</summary>
    public string GetText(int start, int end)
    {
        if (start < 0 || end < start || end > _rope.Length)
            throw new ArgumentOutOfRangeException(nameof(end));
        return _rope.GetText(start, end - start);
    }

    /// <summary>Copies the characters from an offset into a destination, as many as it holds.</summary>
    public void CopyTo(int start, Span<char> destination) => _rope.CopyTo(start, destination);

    /// <summary>The character at an offset.</summary>
    public char this[int offset] => _rope[offset];

    /// <summary>Replaces the text between two offsets with another, as one undoable step.</summary>
    public void Replace(int start, int end, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        if (start < 0 || end < start || end > _rope.Length)
            throw new ArgumentOutOfRangeException(nameof(end));
        VerifyAccess();
        _coalesce = false;
        ReadOnlySpan<TextEdit> edit = [new TextEdit(start, end, Normalize(text))];
        Apply(edit, EditKind.Other, null, default, default);
    }

    /// <summary>Inserts text at an offset, as one undoable step.</summary>
    public void Insert(int offset, string text) => Replace(offset, offset, text);

    /// <summary>Undoes the last step; whether there was one.</summary>
    public bool Undo() => UndoStep(out _);

    /// <summary>Redoes the last undone step; whether there was one.</summary>
    public bool Redo() => RedoStep(out _);

    // ---- For the editors ----

    /// <summary>The rope, read by the editors and the view.</summary>
    internal Rope Rope => _rope;

    /// <summary>The document as Fuju's text model reads text, for stepping through it by its grapheme clusters.</summary>
    internal DocumentTextSource Source => field ??= new DocumentTextSource(this);

    /// <summary>The version, without tracking it.</summary>
    internal int VersionUntracked => _version;

    /// <summary>The end of a line (before its break), given its start.</summary>
    internal int LineEnd(int line, int start) => line < _rope.Breaks ? _rope.LineStart(line + 1) - 1 : _rope.Length;

    /// <summary>
    /// A line's characters without allocating: a span into the rope when one leaf holds the line, else a copy in a buffer
    /// the document reuses (valid until the next call).
    /// </summary>
    internal ReadOnlySpan<char> LineSpan(int line)
    {
        int start = _rope.LineStart(line);
        int length = LineEnd(line, start) - start;
        return Span(start, length);
    }

    /// <summary>A range's characters without allocating, as <see cref="LineSpan"/>.</summary>
    internal ReadOnlySpan<char> Span(int start, int length)
    {
        if (_rope.TryGetSpan(start, length, out ReadOnlySpan<char> span))
            return span;
        if (_lineBuffer.Length < length)
            _lineBuffer = new char[Math.Max(length, _lineBuffer.Length * 2)];
        _rope.CopyTo(start, _lineBuffer.AsSpan(0, length));
        return _lineBuffer.AsSpan(0, length);
    }

    /// <summary>Ends typing's grouping: the next edit is a step of its own (the caret moved).</summary>
    internal void EndCoalescing() => _coalesce = false;

    /// <summary>
    /// Applies edits (ascending, not overlapping, in the coordinates of the text before them) as one undo step, or as part of
    /// the last one when typing continues it.
    /// </summary>
    internal void Apply(ReadOnlySpan<TextEdit> edits, EditKind kind, object? owner, ReadOnlySpan<EditorSelection> before,
        ReadOnlySpan<EditorSelection> after)
    {
        if (edits.IsEmpty)
            return;
        if (!TryCoalesce(edits, kind, owner, after))
            Record(edits, kind, owner, before, after);
        _redo.Clear();

        // From the last edit to the first, so that each change's offsets hold when it is reported.
        for (int i = edits.Length - 1; i >= 0; i--)
            ApplyRaw(edits[i].Start, edits[i].End - edits[i].Start, edits[i].Text, false, last: i == 0);
    }

    /// <summary>Replaces a range without recording it: an input method's composition, shown until it ends.</summary>
    internal void ApplyComposition(int start, int length, ReadOnlySpan<char> text) => ApplyRaw(start, length, text, true, true);

    /// <summary>Takes the last step off the undo history and reverts it.</summary>
    internal bool UndoStep(out UndoStep? step)
    {
        VerifyAccess();
        _coalesce = false;
        if (_undo.Count == 0)
        {
            step = null;
            return false;
        }

        step = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(step);

        // The edits' places in the text after them: each moved by the edits before it.
        List<UndoEdit> edits = step.Edits;
        int shift = 0;
        Span<int> starts = edits.Count <= 64 ? stackalloc int[edits.Count] : new int[edits.Count];
        for (int i = 0; i < edits.Count; i++)
        {
            starts[i] = edits[i].Start + shift;
            shift += edits[i].Inserted.Length - edits[i].Removed.Length;
        }

        for (int i = edits.Count - 1; i >= 0; i--)
        {
            UndoEdit edit = edits[i];
            ApplyRaw(starts[i], edit.Inserted.Length, Chars(edit.Removed), false, last: i == 0);
        }

        return true;
    }

    /// <summary>Takes the last undone step and applies it again.</summary>
    internal bool RedoStep(out UndoStep? step)
    {
        VerifyAccess();
        _coalesce = false;
        if (_redo.Count == 0)
        {
            step = null;
            return false;
        }

        step = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(step);
        List<UndoEdit> edits = step.Edits;
        for (int i = edits.Count - 1; i >= 0; i--)
        {
            UndoEdit edit = edits[i];
            ApplyRaw(edit.Start, edit.Removed.Length, Chars(edit.Inserted), false, last: i == 0);
        }

        return true;
    }

    private char[] _scratch = new char[64];

    /// <summary>A builder's characters in a scratch buffer, valid until the next call.</summary>
    private ReadOnlySpan<char> Chars(StringBuilder builder)
    {
        if (_scratch.Length < builder.Length)
            _scratch = new char[Math.Max(builder.Length, _scratch.Length * 2)];
        builder.CopyTo(0, _scratch, 0, builder.Length);
        return _scratch.AsSpan(0, builder.Length);
    }

    private void ApplyRaw(int start, int length, ReadOnlySpan<char> text, bool composition, bool last)
    {
        VerifyAccess();
        int firstLine = _rope.LineOf(start);
        int removedBreaks = length == 0 ? 0 : _rope.LineOf(start + length) - firstLine;
        if (length > 0)
            _rope.Delete(start, length);
        _rope.Insert(start, text);
        var change = new DocumentChange(start, length, text.Length, firstLine, removedBreaks, text.Count('\n'), composition, false);
        if (last)
        {
            Raise(change);
            return;
        }

        AdvanceVersion(change);
        TextChanged?.Invoke(change);
    }

    private void Raise(in DocumentChange change)
    {
        AdvanceVersion(change);
        Changed(ref _version);
        TextChanged?.Invoke(change);
    }

    private void Record(ReadOnlySpan<TextEdit> edits, EditKind kind, object? owner, ReadOnlySpan<EditorSelection> before,
        ReadOnlySpan<EditorSelection> after)
    {
        var step = new UndoStep { Kind = kind, Owner = owner, Before = before.ToArray(), After = after.ToArray() };
        foreach (TextEdit edit in edits)
        {
            var record = new UndoEdit { Start = edit.Start };
            if (edit.End > edit.Start)
            {
                ReadOnlySpan<char> removed = Span(edit.Start, edit.End - edit.Start);
                record.Removed.Append(removed);
            }

            record.Inserted.Append(edit.Text);
            step.Edits.Add(record);
        }

        _undo.Add(step);
        if (_undo.Count > HistoryLimit)
            _undo.RemoveAt(0);
        _coalesce = kind != EditKind.Other;
    }

    /// <summary>
    /// Adds the edits to the last step when they continue it, edit for edit: typing after what each typed (unless a
    /// space starts a new word), a backspace before what each deleted, a forward deletion where each deleted.
    /// </summary>
    private bool TryCoalesce(ReadOnlySpan<TextEdit> edits, EditKind kind, object? owner, ReadOnlySpan<EditorSelection> after)
    {
        if (!_coalesce || kind == EditKind.Other || _undo.Count == 0)
            return false;
        UndoStep last = _undo[^1];
        if (last.Kind != kind || !ReferenceEquals(last.Owner, owner) || last.Edits.Count != edits.Length)
            return false;

        // Where each of the last step's edits ends in the text now.
        int shift = 0;
        for (int i = 0; i < edits.Length; i++)
        {
            UndoEdit previous = last.Edits[i];
            int start = previous.Start + shift;
            int end = start + previous.Inserted.Length;
            TextEdit edit = edits[i];
            bool continues = kind switch
            {
                EditKind.Typing => edit.Start == end && edit.End == end && !StartsWord(previous.Inserted, edit.Text),
                EditKind.DeleteBackward => previous.Inserted.Length == 0 && edit.Text.Length == 0 && edit.End == start,
                EditKind.DeleteForward => previous.Inserted.Length == 0 && edit.Text.Length == 0 && edit.Start == start,
                _ => false,
            };
            if (!continues)
                return false;
            shift += previous.Inserted.Length - previous.Removed.Length;
        }

        for (int i = 0; i < edits.Length; i++)
        {
            UndoEdit previous = last.Edits[i];
            TextEdit edit = edits[i];
            switch (kind)
            {
                case EditKind.Typing:
                    previous.Inserted.Append(edit.Text);
                    break;
                case EditKind.DeleteBackward:
                    previous.Removed.Insert(0, Span(edit.Start, edit.End - edit.Start));
                    previous.Start -= edit.End - edit.Start;
                    break;
                default:
                    previous.Removed.Append(Span(edit.Start, edit.End - edit.Start));
                    break;
            }
        }

        last.After = after.ToArray();
        return true;
    }

    /// <summary>Whether typed text starts a new word after what was typed: a space after a non-space.</summary>
    private static bool StartsWord(StringBuilder before, string text) =>
        text.Length > 0 && char.IsWhiteSpace(text[0]) && before.Length > 0 && !char.IsWhiteSpace(before[^1]);

    /// <summary>The text with its <c>\r\n</c> and lone <c>\r</c> line breaks made <c>\n</c>.</summary>
    internal static string Normalize(string text)
    {
        int cr = text.IndexOf('\r');
        if (cr < 0)
            return text;
        var builder = new StringBuilder(text.Length);
        builder.Append(text, 0, cr);
        for (int i = cr; i < text.Length; i++)
        {
            char c = text[i];
            if (c != '\r')
            {
                builder.Append(c);
                continue;
            }

            builder.Append('\n');
            if (i + 1 < text.Length && text[i + 1] == '\n')
                i++;
        }

        return builder.ToString();
    }
}

/// <summary>One change of a <see cref="CodeDocument"/>, in the coordinates of the text before it.</summary>
public readonly struct DocumentChange : IEquatable<DocumentChange>
{
    /// <summary>Creates a change.</summary>
    public DocumentChange(int start, int removedLength, int insertedLength, int firstLine, int removedLines, int insertedLines,
        bool isComposition, bool isReset)
    {
        Start = start;
        RemovedLength = removedLength;
        InsertedLength = insertedLength;
        FirstLine = firstLine;
        RemovedLines = removedLines;
        InsertedLines = insertedLines;
        IsComposition = isComposition;
        IsReset = isReset;
    }

    /// <summary>Where the change starts.</summary>
    public int Start { get; }

    /// <summary>How many characters it removed.</summary>
    public int RemovedLength { get; }

    /// <summary>How many characters it inserted.</summary>
    public int InsertedLength { get; }

    /// <summary>The line the change starts on.</summary>
    public int FirstLine { get; }

    /// <summary>How many line breaks it removed: the lines after <see cref="FirstLine"/> that were replaced.</summary>
    public int RemovedLines { get; }

    /// <summary>How many line breaks it inserted.</summary>
    public int InsertedLines { get; }

    /// <summary>Whether it shows or takes back an input method's composition, which is not in the undo history.</summary>
    public bool IsComposition { get; }

    /// <summary>Whether the whole text was replaced by setting <see cref="CodeDocument.Text"/>.</summary>
    public bool IsReset { get; }

    /// <inheritdoc/>
    public bool Equals(DocumentChange other) =>
        Start == other.Start && RemovedLength == other.RemovedLength && InsertedLength == other.InsertedLength &&
        FirstLine == other.FirstLine && RemovedLines == other.RemovedLines && InsertedLines == other.InsertedLines &&
        IsComposition == other.IsComposition && IsReset == other.IsReset;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is DocumentChange other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Start, RemovedLength, InsertedLength, FirstLine, RemovedLines, InsertedLines, IsComposition, IsReset);

    /// <summary>Whether two changes are the same.</summary>
    public static bool operator ==(DocumentChange left, DocumentChange right) => left.Equals(right);

    /// <summary>Whether two changes differ.</summary>
    public static bool operator !=(DocumentChange left, DocumentChange right) => !left.Equals(right);
}

/// <summary>A selection in an editor: where it started (the anchor) and where the caret is, as offsets into the text.</summary>
public readonly struct EditorSelection : IEquatable<EditorSelection>
{
    /// <summary>Creates a selection from its fixed end to the caret.</summary>
    public EditorSelection(int anchor, int caret)
    {
        Anchor = anchor;
        Caret = caret;
    }

    /// <summary>The fixed end.</summary>
    public int Anchor { get; }

    /// <summary>The moving end, where the caret is.</summary>
    public int Caret { get; }

    /// <summary>The lesser end.</summary>
    public int Start => Math.Min(Anchor, Caret);

    /// <summary>The greater end.</summary>
    public int End => Math.Max(Anchor, Caret);

    /// <summary>Whether nothing is selected: the caret alone.</summary>
    public bool IsEmpty => Anchor == Caret;

    /// <summary>A caret with nothing selected.</summary>
    public static EditorSelection At(int offset) => new(offset, offset);

    /// <inheritdoc/>
    public bool Equals(EditorSelection other) => Anchor == other.Anchor && Caret == other.Caret;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is EditorSelection other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Anchor, Caret);

    /// <inheritdoc/>
    public override string ToString() => Anchor == Caret ? $"{Caret}" : $"{Anchor}..{Caret}";

    /// <summary>Whether two selections are the same.</summary>
    public static bool operator ==(EditorSelection left, EditorSelection right) => left.Equals(right);

    /// <summary>Whether two selections differ.</summary>
    public static bool operator !=(EditorSelection left, EditorSelection right) => !left.Equals(right);
}

/// <summary>What kind of edit an undo step records, for grouping.</summary>
internal enum EditKind : byte
{
    Other,
    Typing,
    DeleteBackward,
    DeleteForward,
}

/// <summary>One replacement: the range it replaces and the text that takes its place.</summary>
internal readonly struct TextEdit(int start, int end, string text)
{
    public int Start { get; } = start;

    public int End { get; } = end;

    public string Text { get; } = text;
}

/// <summary>One step of the undo history: its edits, ascending, in the coordinates of the text before the step.</summary>
internal sealed class UndoStep
{
    public EditKind Kind;
    public object? Owner;
    public readonly List<UndoEdit> Edits = [];
    public EditorSelection[] Before = [];
    public EditorSelection[] After = [];
}

/// <summary>One edit of an <see cref="UndoStep"/>.</summary>
internal sealed class UndoEdit
{
    public int Start;
    public readonly StringBuilder Removed = new();
    public readonly StringBuilder Inserted = new();
}
