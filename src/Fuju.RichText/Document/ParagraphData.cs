namespace Fuju.RichText;

/// <summary>
/// One paragraph of a <see cref="RichTextDocument"/>: its format, the runs of its text (its separator not included),
/// and its mark's format (the separator's, or the end of the document's for the last paragraph), which typing takes in
/// the paragraph while it is empty. The runs are sorted, merged and never empty; an empty paragraph has none.
/// </summary>
internal sealed class ParagraphData
{
    public ParagraphFormat Format;
    public CharacterFormat Mark;
    public FormatRun[] Runs;
    public int RunCount;

    public ParagraphData(ParagraphFormat format, CharacterFormat mark, int capacity = 2)
    {
        Format = format;
        Mark = mark;
        Runs = new FormatRun[Math.Max(1, capacity)];
    }

    public ReadOnlySpan<FormatRun> RunSpan => new(Runs, 0, RunCount);

    /// <summary>The sum of the runs' lengths: the paragraph's length.</summary>
    public int Length
    {
        get
        {
            int length = 0;
            for (int i = 0; i < RunCount; i++)
                length += Runs[i].Length;
            return length;
        }
    }

    /// <summary>The format of the character at a local offset; the mark's at or past the end.</summary>
    public CharacterFormat FormatAt(int offset)
    {
        for (int i = 0; i < RunCount; i++)
        {
            if (offset < Runs[i].Length)
                return Runs[i].Format;
            offset -= Runs[i].Length;
        }

        return Mark;
    }

    /// <summary>Appends the runs of a local range to a list.</summary>
    public void CopyRuns(int start, int end, List<FormatRun> into)
    {
        int at = 0;
        for (int i = 0; i < RunCount && at < end; i++)
        {
            int runEnd = at + Runs[i].Length;
            int s = Math.Max(start, at), e = Math.Min(end, runEnd);
            if (e > s)
                AddMerged(into, new FormatRun(e - s, Runs[i].Format));
            at = runEnd;
        }
    }

    /// <summary>Makes the runs those of a list (which may hold empty runs and neighbours of one format).</summary>
    public void SetRuns(List<FormatRun> runs)
    {
        RunCount = 0;
        foreach (FormatRun run in runs)
            Append(run);
    }

    /// <summary>Inserts runs at a local offset, splitting the run there.</summary>
    public void Insert(int offset, ReadOnlySpan<FormatRun> runs)
    {
        int index = Split(offset);
        int added = 0;
        foreach (FormatRun run in runs)
        {
            if (run.Length > 0)
                added++;
        }

        if (added == 0)
            return;
        Grow(RunCount + added);
        Array.Copy(Runs, index, Runs, index + added, RunCount - index);
        int k = index;
        foreach (FormatRun run in runs)
        {
            if (run.Length > 0)
                Runs[k++] = run;
        }

        RunCount += added;
        Merge();
    }

    /// <summary>Inserts characters of one format at a local offset, growing a run where it can (typing allocates nothing).</summary>
    public void Insert(int offset, int length, CharacterFormat format)
    {
        if (length <= 0)
            return;

        // Typing at the end of, or inside, a run of the same format.
        int at = 0;
        for (int i = 0; i < RunCount; i++)
        {
            int end = at + Runs[i].Length;
            if (offset >= at && offset <= end && Runs[i].Format.Equals(format))
            {
                Runs[i] = new FormatRun(Runs[i].Length + length, Runs[i].Format);
                return;
            }

            if (offset < end)
                break;
            at = end;
        }

        int index = Split(offset);
        Grow(RunCount + 1);
        Array.Copy(Runs, index, Runs, index + 1, RunCount - index);
        Runs[index] = new FormatRun(length, format);
        RunCount++;
        Merge();
    }

    /// <summary>Removes the characters of a local range.</summary>
    public void Remove(int start, int end)
    {
        if (end <= start)
            return;
        int at = 0, w = 0;
        for (int i = 0; i < RunCount; i++)
        {
            FormatRun run = Runs[i];
            int runEnd = at + run.Length;
            int cut = Math.Max(0, Math.Min(end, runEnd) - Math.Max(start, at));
            if (run.Length - cut > 0)
                Runs[w++] = new FormatRun(run.Length - cut, run.Format);
            at = runEnd;
        }

        Array.Clear(Runs, w, RunCount - w);
        RunCount = w;
        Merge();
    }

    /// <summary>Removes everything from a local offset on, returning the runs removed into a list.</summary>
    public void TakeTail(int offset, List<FormatRun> into)
    {
        int length = Length;
        CopyRuns(offset, length, into);
        Remove(offset, length);
    }

    private void Append(FormatRun run)
    {
        if (run.Length <= 0)
            return;
        if (RunCount > 0 && Runs[RunCount - 1].Format.Equals(run.Format))
        {
            Runs[RunCount - 1] = new FormatRun(Runs[RunCount - 1].Length + run.Length, run.Format);
            return;
        }

        Grow(RunCount + 1);
        Runs[RunCount++] = run;
    }

    /// <summary>Makes a run boundary at a local offset; the index of the run that starts there.</summary>
    private int Split(int offset)
    {
        int at = 0;
        for (int i = 0; i < RunCount; i++)
        {
            if (offset == at)
                return i;
            int end = at + Runs[i].Length;
            if (offset < end)
            {
                Grow(RunCount + 1);
                Array.Copy(Runs, i + 1, Runs, i + 2, RunCount - i - 1);
                FormatRun run = Runs[i];
                Runs[i] = new FormatRun(offset - at, run.Format);
                Runs[i + 1] = new FormatRun(end - offset, run.Format);
                RunCount++;
                return i + 1;
            }

            at = end;
        }

        return RunCount;
    }

    private void Merge()
    {
        int w = 0;
        for (int i = 0; i < RunCount; i++)
        {
            FormatRun run = Runs[i];
            if (run.Length <= 0)
                continue;
            if (w > 0 && Runs[w - 1].Format.Equals(run.Format))
                Runs[w - 1] = new FormatRun(Runs[w - 1].Length + run.Length, run.Format);
            else
                Runs[w++] = run;
        }

        Array.Clear(Runs, w, RunCount - w);
        RunCount = w;
    }

    private void Grow(int count)
    {
        if (Runs.Length < count)
            Array.Resize(ref Runs, Math.Max(count, Runs.Length * 2));
    }

    internal static void AddMerged(List<FormatRun> list, FormatRun run)
    {
        if (run.Length <= 0)
            return;
        if (list.Count > 0 && list[^1].Format.Equals(run.Format))
            list[^1] = new FormatRun(list[^1].Length + run.Length, run.Format);
        else
            list.Add(run);
    }
}
