using Fuju.Typography;

namespace Fuju.RichText;

/// <summary>
/// The input method shows provisional text while the undo history keeps the original offsets. Formatting at those
/// offsets leaves the composition active. An edit from elsewhere records the provisional text before applying the
/// edit. An open undo group includes both changes.
/// </summary>
public sealed partial class RichTextDocument
{
    private RichTextComposition? _composition;

    /// <summary>The composition shown, if any.</summary>
    internal RichTextComposition? Composition => _composition;

    /// <summary>Starts a composition, of no text yet, in place of a selection.</summary>
    internal RichTextComposition BeginComposition(int anchor, TextPosition caret)
    {
        VerifyAccess();
        SettleComposition();
        _coalesce = false;
        int start = Math.Min(anchor, caret.Index), end = Math.Max(anchor, caret.Index);
        Capture(start, end, out string text, out FormatRun[] runs, out ParagraphFormat[] formats);
        var composition = new RichTextComposition(start, anchor, caret, text, runs, formats);
        _composition = composition;
        if (end > start)
            ReplaceCore(start, end, default, default, formats.AsSpan(0, 1));
        return composition;
    }

    /// <summary>Shows other text in the composition's place.</summary>
    internal void Compose(ReadOnlySpan<char> text, CharacterFormat format)
    {
        VerifyAccess();
        if (_composition is not { } c)
            return;
        int end = c.Start + c.Length;
        c.Length = text.Length;
        _one[0] = new FormatRun(text.Length, format);
        ReplaceCore(c.Start, end, text, text.IsEmpty ? default : _one, c.CoveredFormats.AsSpan(0, 1));
    }

    /// <summary>Takes the composition out and puts back what it covered. The history knows nothing of either.</summary>
    internal void CancelComposition()
    {
        VerifyAccess();
        if (_composition is not { } c)
            return;
        _composition = null;
        ReplaceCore(c.Start, c.Start + c.Length, c.CoveredText, c.CoveredRuns, c.CoveredFormats);
    }

    /// <summary>
    /// Before another edit of the text: the composition becomes part of it as it stands, recorded in place of what it
    /// covered, so that the edit's own step is at the offsets of the text it changes.
    /// </summary>
    private void SettleComposition()
    {
        if (_composition is not { } c)
            return;
        _composition = null;
        if (c.Length == 0 && c.CoveredText.Length == 0)
            return;
        int end = c.Start + c.Length;
        var op = new TextOp(c.Start, c.CoveredText, c.CoveredRuns, c.CoveredFormats);
        op.Inserted.Append(_rope.GetText(c.Start, c.Length));
        op.InsertedRuns.AddRange(RunsOf(c.Start, end));
        op.InsertedFormats.Add(c.CoveredFormats[0]);
        Record(EditKind.Other, op, default, default);
        if (_groupDepth == 0)
            SetStepSelections((c.Anchor, c.Caret.Index), (end, end));
    }

    /// <summary>
    /// The step for a change of format over a range while a composition is shown: over the text without it, with what it
    /// covers changed where the range reaches it. Null when that changes nothing.
    /// </summary>
    private static RunsOp? FormatAroundComposition(RichTextComposition c, int start, int end,
        FormatRun[] old, FormatRun[] changed, Func<CharacterFormat, CharacterFormat> change)
    {
        // Keep the exact results of the caller's function for the visible text on either side.
        // Only the hidden runs need formatting here. The temporary text itself has no undo step.
        var before = new List<FormatRun>();
        var after = new List<FormatRun>();
        bool any = false, layout = false;
        Append(start, c.Start);
        any |= ChangeRuns(c.CoveredRuns, change, out FormatRun[] covered, out bool coveredLayout);
        layout |= coveredLayout;
        before.AddRange(c.CoveredRuns);
        after.AddRange(covered);
        c.CoveredRuns = covered;
        Append(c.Start + c.Length, end);
        return any ? new RunsOp(c.ToHistory(start), before.ToArray(), after.ToArray(), layout) : null;

        void Append(int from, int to)
        {
            if (from >= to)
                return;
            int at = start;
            for (int i = 0; i < old.Length && at < to; i++)
            {
                int next = at + old[i].Length;
                int length = Math.Min(to, next) - Math.Max(from, at);
                if (length > 0)
                {
                    before.Add(new FormatRun(length, old[i].Format));
                    after.Add(new FormatRun(length, changed[i].Format));
                    any |= old[i] != changed[i];
                    layout |= !old[i].Format.LaysOutLike(changed[i].Format);
                }

                at = next;
            }
        }
    }

    /// <summary>Changes the paragraphs after the first that a composition covers, which it shows as one with the first.</summary>
    private void FormatCoveredParagraphs(RichTextComposition c, int paragraph, Func<ParagraphFormat, ParagraphFormat> change)
    {
        for (int i = 1; i < c.CoveredFormats.Length; i++)
        {
            ParagraphFormat old = c.CoveredFormats[i];
            ParagraphFormat format = change(old) ?? throw new InvalidOperationException("The change gave no format.");
            if (format.Equals(old))
                continue;
            Record(EditKind.Other, new ParagraphOp(paragraph + i, old, format), default, default);
            c.CoveredFormats[i] = format;
            Changed(ref _version);
        }
    }

    private FormatRun[] RunsOf(int start, int end)
    {
        _scratch.Clear();
        CaptureRuns(start, end, _rope.LineOf(start), _rope.LineOf(end), _scratch);
        return _scratch.ToArray();
    }
}

/// <summary>A composition: where it is shown, and the selection it covers, kept to be put back as it was.</summary>
internal sealed class RichTextComposition(int start, int anchor, TextPosition caret, string text, FormatRun[] runs, ParagraphFormat[] formats)
{
    public int Start { get; } = start;

    /// <summary>The length of the text shown.</summary>
    public int Length { get; set; }

    public int Anchor { get; } = anchor;

    public TextPosition Caret { get; } = caret;

    public string CoveredText { get; } = text;

    public FormatRun[] CoveredRuns { get; set; } = runs;

    public ParagraphFormat[] CoveredFormats { get; } = formats;

    /// <summary>An offset of the text shown as one of the text without the composition; one inside it is where it starts.</summary>
    public int ToHistory(int offset) =>
        offset < Start + Length ? Math.Min(offset, Start) : offset + CoveredText.Length - Length;
}
