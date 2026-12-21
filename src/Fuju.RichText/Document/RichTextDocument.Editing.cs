using System.Text;

namespace Fuju.RichText;

/// <summary>What kind of edit an undo step records, for grouping.</summary>
internal enum EditKind : byte
{
    Other,
    Typing,
    DeleteBackward,
    DeleteForward,
}

/// <summary>Edits that the undo history records.</summary>
public sealed partial class RichTextDocument
{
    private const int HistoryLimit = 1000;

    private readonly List<UndoStep> _undo = [];
    private readonly List<UndoStep> _redo = [];
    private readonly FormatRun[] _one = new FormatRun[1];
    private readonly ParagraphFormat[] _two = new ParagraphFormat[2];
    private UndoStep? _group;
    private int _groupDepth;
    private bool _coalesce;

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

    /// <summary>Replaces the whole content with a fragment and clears the undo history.</summary>
    public void Load(RichTextFragment content)
    {
        ArgumentNullException.ThrowIfNull(content);
        VerifyAccess();
        _composition = null;
        int oldLength = _rope.Length, oldBreaks = _paragraphs.Count - 1;
        LoadCore(content);
        ClearUndoHistory();
        _version++;
        Changed(ref _version);
        DocumentChanged?.Invoke(new RichTextChange(RichTextChangeKind.Reset, 0, oldLength, _rope.Length, 0, oldBreaks, _paragraphs.Count - 1));
    }

    /// <summary>Forgets every edit, so that none can be undone or redone.</summary>
    public void ClearUndoHistory()
    {
        _undo.Clear();
        _redo.Clear();
        _coalesce = false;
        Changed(ref _version);
    }

    /// <summary>
    /// Replaces a range with plain text in the format typing at the range's start takes, as one undoable step. Line
    /// breaks in the text start paragraphs of the format of the paragraph the range starts in.
    /// </summary>
    public void Replace(int start, int end, string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        CheckRange(start, end);
        VerifyAccess();
        CharacterFormat format = TypingFormatAt(start);
        var builder = new RichTextBuilder(_paragraphs[GetParagraphOf(start)].Format);
        builder.AppendText(text, format);
        Replace(start, end, builder.ToFragment());
    }

    /// <summary>
    /// Replaces a range with a fragment, as one undoable step. Where the range starts at a paragraph's start and the
    /// fragment holds whole paragraphs (or the paragraph is left empty), that paragraph takes the fragment's first
    /// paragraph format; the paragraphs after each of the fragment's breaks take its others.
    /// </summary>
    public void Replace(int start, int end, RichTextFragment fragment)
    {
        ArgumentNullException.ThrowIfNull(fragment);
        CheckRange(start, end);
        VerifyAccess();
        SettleComposition();
        _coalesce = false;
        BeginUndoGroup();
        try
        {
            ReplaceRecorded(EditKind.Other, start, end, fragment.Text, AsSpan(fragment.Runs), AsSpan(fragment.Paragraphs));
            int p = GetParagraphOf(start);
            bool atStart = start == _rope.LineStart(p);
            bool takes = atStart && (fragment.Paragraphs.Count > 1 || _rope.LineLength(p) == fragment.Text.Length);
            if (takes && !_paragraphs[p].Format.Equals(fragment.Paragraphs[0]))
                SetParagraphRecorded(p, fragment.Paragraphs[0]);
        }
        finally
        {
            EndUndoGroup();
        }
    }

    /// <summary>Inserts text at an offset, as <see cref="Replace(int, int, string)"/> does.</summary>
    public void Insert(int offset, string text) => Replace(offset, offset, text);

    /// <summary>
    /// Turns an on-off property of a range's characters on or off, or toggles it, as one undoable step:
    /// <see cref="FormatEffect.Toggle"/> turns it off where the whole range has it, and on otherwise (a mixed range included).
    /// </summary>
    /// <param name="start">The range's start.</param>
    /// <param name="end">Its end; an empty range changes nothing (the editor applies the change to what is typed next).</param>
    /// <param name="property"><see cref="CharacterProperties.Bold"/>, <see cref="CharacterProperties.Italic"/>, <see cref="CharacterProperties.Underline"/> or <see cref="CharacterProperties.Strikethrough"/>.</param>
    /// <param name="effect">What to do.</param>
    public void ApplyCharacterFormat(int start, int end, CharacterProperties property, FormatEffect effect)
    {
        if (effect == FormatEffect.Undefined || start == end)
            return;
        bool on = ResolveEffect(GetCharacterFormatState(start, end), property, effect);
        FormatCharacters(start, end, f => WithProperty(f, property, on));
    }

    /// <summary>Whether an effect turns a property on, given the range's state.</summary>
    internal static bool ResolveEffect(in CharacterFormatState state, CharacterProperties property, FormatEffect effect) => effect switch
    {
        FormatEffect.On => true,
        FormatEffect.Off => false,
        _ => state.Get(property) != FormatEffect.On,
    };

    /// <summary>A format with an on-off property set.</summary>
    internal static CharacterFormat WithProperty(CharacterFormat format, CharacterProperties property, bool on) => property switch
    {
        CharacterProperties.Bold => format.Bold == on ? format : format with { Bold = on },
        CharacterProperties.Italic => format.Italic == on ? format : format with { Italic = on },
        CharacterProperties.Underline => format.Underline == on ? format : format with { Underline = on },
        CharacterProperties.Strikethrough => format.Strikethrough == on ? format : format with { Strikethrough = on },
        _ => throw new ArgumentOutOfRangeException(nameof(property)),
    };

    /// <summary>
    /// Changes the format of a range's characters (their paragraph marks included), as one undoable step: each run's
    /// format becomes what <paramref name="change"/> makes of it.
    /// </summary>
    public void FormatCharacters(int start, int end, Func<CharacterFormat, CharacterFormat> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        CheckRange(start, end);
        VerifyAccess();
        if (start == end)
            return;
        _coalesce = false;
        FormatRun[] old = RunsOf(start, end);
        bool any = ChangeRuns(old, change, out FormatRun[] changed, out bool layout);
        RunsOp? recorded;
        if (_composition is { } composition && start < composition.Start + composition.Length && end > composition.Start)
            recorded = FormatAroundComposition(composition, start, end, old, changed, change);
        else
            recorded = any ? new RunsOp(_composition?.ToHistory(start) ?? start, old, changed, layout) : null;
        if (recorded is not null)
            Record(EditKind.Other, recorded, default, default);
        if (any)
            SetRunsCore(start, changed, layout);
        else if (recorded is not null)
            Changed(ref _version);
    }

    /// <summary>What a change makes of runs; whether it changed any, and whether that changes the layout.</summary>
    private static bool ChangeRuns(FormatRun[] old, Func<CharacterFormat, CharacterFormat> change, out FormatRun[] changed, out bool layout)
    {
        changed = new FormatRun[old.Length];
        bool any = false;
        layout = false;
        for (int i = 0; i < old.Length; i++)
        {
            CharacterFormat format = change(old[i].Format) ?? throw new InvalidOperationException("The change gave no format.");
            if (old[i].Format.Object is { } value && format.Object is null)
                format = format with { Object = value }; // An object stays an object.
            changed[i] = new FormatRun(old[i].Length, format);
            if (!format.Equals(old[i].Format))
            {
                any = true;
                layout |= !format.LaysOutLike(old[i].Format);
            }
        }

        return any;
    }

    /// <summary>Changes the format of every paragraph a range touches, as one undoable step.</summary>
    public void FormatParagraphs(int start, int end, Func<ParagraphFormat, ParagraphFormat> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        CheckRange(start, end);
        VerifyAccess();
        _coalesce = false;
        int p = GetParagraphOf(start), q = GetParagraphOf(end);
        BeginUndoGroup();
        try
        {
            for (int i = p; i <= q; i++)
            {
                ParagraphFormat format = change(_paragraphs[i].Format) ?? throw new InvalidOperationException("The change gave no format.");
                if (!format.Equals(_paragraphs[i].Format))
                    SetParagraphRecorded(i, format);
                if (_composition is { } composition && i == _rope.LineOf(composition.Start))
                    FormatCoveredParagraphs(composition, i, change);
            }
        }
        finally
        {
            EndUndoGroup();
        }
    }

    /// <summary>Starts a group of edits that undo and redo as one step, until the matching <see cref="EndUndoGroup"/>; groups nest.</summary>
    public void BeginUndoGroup()
    {
        VerifyAccess();
        if (_groupDepth++ == 0)
        {
            _group = null;
            _coalesce = false;
        }
    }

    /// <summary>Ends a group started by <see cref="BeginUndoGroup"/>.</summary>
    public void EndUndoGroup()
    {
        VerifyAccess();
        if (_groupDepth == 0)
            throw new InvalidOperationException("No undo group is open.");
        if (--_groupDepth == 0)
        {
            _group = null;
            _coalesce = false;
        }
    }

    /// <summary>Undoes the last step; whether there was one.</summary>
    public bool Undo() => UndoStep(out _);

    /// <summary>Redoes the last undone step; whether there was one.</summary>
    public bool Redo() => RedoStep(out _);

    // ---- For the editor ----

    /// <summary>Ends typing's grouping: the next edit is a step of its own (the caret moved).</summary>
    internal void EndCoalescing() => _coalesce = false;

    /// <summary>
    /// Replaces a range with text of one format, recorded (and grouped with typing or deleting before it as its kind
    /// says). Paragraph breaks in the text start paragraphs of <paramref name="next"/>, their marks in the format.
    /// </summary>
    internal void Edit(EditKind kind, int start, int end, ReadOnlySpan<char> text, CharacterFormat format, ParagraphFormat? next,
        (int Anchor, int Caret) before, (int Anchor, int Caret) after)
    {
        VerifyAccess();
        SettleComposition();
        int p = _rope.LineOf(start);
        _one[0] = new FormatRun(text.Length, format);
        ReadOnlySpan<FormatRun> runs = text.IsEmpty ? default : _one;
        int breaks = text.Count('\n');
        ReadOnlySpan<ParagraphFormat> formats;
        if (breaks == 0)
        {
            _two[0] = _paragraphs[p].Format;
            formats = _two.AsSpan(0, 1);
        }
        else
        {
            var array = new ParagraphFormat[breaks + 1];
            array[0] = _paragraphs[p].Format;
            for (int i = 1; i <= breaks; i++)
                array[i] = next ?? _paragraphs[p].Format;
            formats = array;
        }

        if (!TryCoalesce(kind, start, end, text, format, after))
        {
            Capture(start, end, out string removed, out FormatRun[] removedRuns, out ParagraphFormat[] removedFormats);
            var op = new TextOp(start, removed, removedRuns, removedFormats);
            op.Inserted.Append(text);
            foreach (FormatRun run in runs)
                op.InsertedRuns.Add(run);
            op.InsertedFormats.AddRange(formats);
            Record(kind, op, before, after);
        }

        ReplaceCore(start, end, text, runs, formats);
    }

    /// <summary>Records and applies a replacement by a fragment's parts.</summary>
    private void ReplaceRecorded(EditKind kind, int start, int end, string text, ReadOnlySpan<FormatRun> runs, ReadOnlySpan<ParagraphFormat> formats)
    {
        Capture(start, end, out string removed, out FormatRun[] removedRuns, out ParagraphFormat[] removedFormats);
        var op = new TextOp(start, removed, removedRuns, removedFormats);
        op.Inserted.Append(text);
        op.InsertedRuns.AddRange(runs);
        op.InsertedFormats.AddRange(formats);
        Record(kind, op, default, default);
        ReplaceCore(start, end, text, runs, formats);
    }

    private void SetParagraphRecorded(int paragraph, ParagraphFormat format)
    {
        int recorded = _composition is { } composition && paragraph > _rope.LineOf(composition.Start)
            ? paragraph + composition.CoveredFormats.Length - 1
            : paragraph;
        Record(EditKind.Other, new ParagraphOp(recorded, _paragraphs[paragraph].Format, format), default, default);
        SetParagraphCore(paragraph, format);
    }

    /// <summary>The selection an undo or redo of the last step puts back, set by the editor that made it.</summary>
    internal void SetStepSelections((int Anchor, int Caret) before, (int Anchor, int Caret) after)
    {
        if (_undo.Count == 0)
            return;
        UndoStep step = _undo[^1];
        if (step.HasSelections)
            return;
        if (_composition is { } c)
        {
            before = (c.ToHistory(before.Anchor), c.ToHistory(before.Caret));
            after = (c.ToHistory(after.Anchor), c.ToHistory(after.Caret));
        }

        step.Before = before;
        step.After = after;
        step.HasSelections = true;
    }

    private void Record(EditKind kind, UndoOp op, (int, int) before, (int, int) after)
    {
        _redo.Clear();
        if (_groupDepth > 0 && _group is not null)
        {
            _group.Ops.Add(op);
            _group.After = after;
            return;
        }

        var step = new UndoStep { Kind = kind, Before = before, After = after, HasSelections = kind != EditKind.Other };
        step.Ops.Add(op);
        _undo.Add(step);
        if (_undo.Count > HistoryLimit)
            _undo.RemoveAt(0);
        if (_groupDepth > 0)
            _group = step;
        _coalesce = kind != EditKind.Other && _groupDepth == 0;
    }

    /// <summary>
    /// Adds an edit to the last step when it continues it: typing after what was typed (unless a space starts a new word),
    /// a backspace before what was deleted, a forward deletion where it was deleted.
    /// </summary>
    private bool TryCoalesce(EditKind kind, int start, int end, ReadOnlySpan<char> text, CharacterFormat format, (int, int) after)
    {
        if (!_coalesce || kind == EditKind.Other || _undo.Count == 0 || _groupDepth > 0)
            return false;
        UndoStep last = _undo[^1];
        if (last.Kind != kind || last.Ops.Count != 1 || last.Ops[0] is not TextOp op)
            return false;
        int insertedEnd = op.Start + op.Inserted.Length;
        switch (kind)
        {
            case EditKind.Typing:
                if (start != insertedEnd || end != start || text.Contains('\n') || StartsWord(op.Inserted, text))
                    return false;
                op.Inserted.Append(text);
                if (op.InsertedRuns.Count > 0 && op.InsertedRuns[^1].Format.Equals(format))
                    op.InsertedRuns[^1] = new FormatRun(op.InsertedRuns[^1].Length + text.Length, format);
                else if (!text.IsEmpty)
                    op.InsertedRuns.Add(new FormatRun(text.Length, format));
                break;
            case EditKind.DeleteBackward:
                if (op.Inserted.Length != 0 || !text.IsEmpty || end != op.Start)
                    return false;
                Capture(start, end, out string removed, out FormatRun[] runs, out ParagraphFormat[] formats);
                op.Prepend(removed, runs, formats);
                op.Start = start;
                break;
            default:
                if (op.Inserted.Length != 0 || !text.IsEmpty || start != op.Start)
                    return false;
                Capture(start, end, out string removedAfter, out FormatRun[] runsAfter, out ParagraphFormat[] formatsAfter);
                op.Append(removedAfter, runsAfter, formatsAfter);
                break;
        }

        _redo.Clear();
        last.After = after;
        return true;
    }

    private static bool StartsWord(StringBuilder before, ReadOnlySpan<char> text) =>
        text.Length > 0 && char.IsWhiteSpace(text[0]) && before.Length > 0 && !char.IsWhiteSpace(before[^1]);

    /// <summary>Takes the last step off the undo history and reverts it; the step, for the selection it restores.</summary>
    internal bool UndoStep(out UndoStep? step)
    {
        VerifyAccess();
        _coalesce = false;
        step = null;
        if (_undo.Count == 0 || _groupDepth > 0)
            return false;
        CancelComposition(); // The history is of the text without it.
        step = _undo[^1];
        _undo.RemoveAt(_undo.Count - 1);
        _redo.Add(step);
        for (int i = step.Ops.Count - 1; i >= 0; i--)
            step.Ops[i].Revert(this);
        return true;
    }

    /// <summary>Takes the last undone step and applies it again.</summary>
    internal bool RedoStep(out UndoStep? step)
    {
        VerifyAccess();
        _coalesce = false;
        step = null;
        if (_redo.Count == 0 || _groupDepth > 0)
            return false;
        CancelComposition(); // The history is of the text without it.
        step = _redo[^1];
        _redo.RemoveAt(_redo.Count - 1);
        _undo.Add(step);
        foreach (UndoOp op in step.Ops)
            op.Apply(this);
        return true;
    }
}

/// <summary>One step of the undo history: its operations, in the order they were made, and the selections around it.</summary>
internal sealed class UndoStep
{
    public EditKind Kind;
    public readonly List<UndoOp> Ops = [];
    public (int Anchor, int Caret) Before;
    public (int Anchor, int Caret) After;
    public bool HasSelections;
}

/// <summary>An operation of an undo step, which applies and reverts exactly.</summary>
internal abstract class UndoOp
{
    public abstract void Apply(RichTextDocument document);

    public abstract void Revert(RichTextDocument document);
}

/// <summary>A replacement: what it removed and what it inserted, each with its runs and paragraph formats.</summary>
internal sealed class TextOp(int start, string removed, FormatRun[] removedRuns, ParagraphFormat[] removedFormats) : UndoOp
{
    private char[] _chars = [];

    public int Start = start;
    public string Removed = removed;
    public FormatRun[] RemovedRuns = removedRuns;
    public ParagraphFormat[] RemovedFormats = removedFormats;
    public readonly StringBuilder Inserted = new();
    public readonly List<FormatRun> InsertedRuns = [];
    public readonly List<ParagraphFormat> InsertedFormats = [];

    public override void Apply(RichTextDocument document) =>
        document.ReplaceCore(Start, Start + Removed.Length, InsertedChars(), System.Runtime.InteropServices.CollectionsMarshal.AsSpan(InsertedRuns),
            System.Runtime.InteropServices.CollectionsMarshal.AsSpan(InsertedFormats));

    public override void Revert(RichTextDocument document) =>
        document.ReplaceCore(Start, Start + Inserted.Length, Removed, RemovedRuns, RemovedFormats);

    /// <summary>A backspace's deletion before what was deleted: its text, runs and formats go first.</summary>
    public void Prepend(string removed, FormatRun[] runs, ParagraphFormat[] formats)
    {
        Removed = removed + Removed;
        RemovedRuns = Join(runs, RemovedRuns);
        RemovedFormats = [.. formats.AsSpan(0, formats.Length - 1), .. RemovedFormats];
    }

    /// <summary>A forward deletion where it was deleted: its text, runs and formats go last.</summary>
    public void Append(string removed, FormatRun[] runs, ParagraphFormat[] formats)
    {
        Removed += removed;
        RemovedRuns = Join(RemovedRuns, runs);
        RemovedFormats = [.. RemovedFormats, .. formats.AsSpan(1)];
    }

    private static FormatRun[] Join(FormatRun[] a, FormatRun[] b)
    {
        var list = new List<FormatRun>(a.Length + b.Length);
        foreach (FormatRun run in a)
            ParagraphData.AddMerged(list, run);
        foreach (FormatRun run in b)
            ParagraphData.AddMerged(list, run);
        return list.ToArray();
    }

    private ReadOnlySpan<char> InsertedChars()
    {
        if (_chars.Length < Inserted.Length)
            _chars = new char[Inserted.Length];
        Inserted.CopyTo(0, _chars, 0, Inserted.Length);
        return _chars.AsSpan(0, Inserted.Length);
    }
}

/// <summary>A change of the runs of a range, which keeps its length.</summary>
internal sealed class RunsOp(int start, FormatRun[] old, FormatRun[] changed, bool layout) : UndoOp
{
    public override void Apply(RichTextDocument document) => document.SetRunsCore(start, changed, layout);

    public override void Revert(RichTextDocument document) => document.SetRunsCore(start, old, layout);
}

/// <summary>A change of a paragraph's format.</summary>
internal sealed class ParagraphOp(int paragraph, ParagraphFormat old, ParagraphFormat changed) : UndoOp
{
    public override void Apply(RichTextDocument document) => document.SetParagraphCore(paragraph, changed);

    public override void Revert(RichTextDocument document) => document.SetParagraphCore(paragraph, old);
}
