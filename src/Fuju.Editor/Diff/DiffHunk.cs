namespace Fuju.Editor;

/// <summary>A contiguous change in two texts, in zero-based lines. A zero count denotes an insertion point.</summary>
public readonly struct DiffHunk(int OriginalStart, int OriginalCount, int ModifiedStart, int ModifiedCount) : IEquatable<DiffHunk>
{
    /// <summary>First line in the original.</summary>
    public int OriginalStart { get; } = OriginalStart;

    /// <summary>Number of original lines removed.</summary>
    public int OriginalCount { get; } = OriginalCount;

    /// <summary>First line in the modified text.</summary>
    public int ModifiedStart { get; } = ModifiedStart;

    /// <summary>Number of modified lines added.</summary>
    public int ModifiedCount { get; } = ModifiedCount;

    /// <inheritdoc/>
    public bool Equals(DiffHunk other) => OriginalStart == other.OriginalStart && OriginalCount == other.OriginalCount
        && ModifiedStart == other.ModifiedStart && ModifiedCount == other.ModifiedCount;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is DiffHunk other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(OriginalStart, OriginalCount, ModifiedStart, ModifiedCount);

    /// <summary>Whether both ranges agree.</summary>
    public static bool operator ==(DiffHunk left, DiffHunk right) => left.Equals(right);

    /// <summary>Whether either range differs.</summary>
    public static bool operator !=(DiffHunk left, DiffHunk right) => !left.Equals(right);
}

internal static class LineDiff
{
    public static int Count(CodeDocument document) => document.Length == 0 ? 0 : document.LineCount;

    // The gaps between changes are shared rows. Check them too, so stale ranges can never hide different text.
    public static DiffHunk[] Validate(CodeDocument original, CodeDocument modified, ReadOnlySpan<DiffHunk> hunks)
    {
        int a = 0, b = 0;
        foreach (DiffHunk h in hunks)
        {
            if (h.OriginalStart < a || h.ModifiedStart < b || h.OriginalCount < 0 || h.ModifiedCount < 0
                || (h.OriginalCount == 0 && h.ModifiedCount == 0)
                || h.OriginalStart > Count(original) - h.OriginalCount || h.ModifiedStart > Count(modified) - h.ModifiedCount)
                throw new ArgumentException("Changes must be ordered, nonempty, disjoint and within both texts.", nameof(hunks));
            CheckGap(h.OriginalStart, h.ModifiedStart);
            a = h.OriginalStart + h.OriginalCount;
            b = h.ModifiedStart + h.ModifiedCount;
        }

        CheckGap(Count(original), Count(modified));
        return hunks.ToArray();

        void CheckGap(int endA, int endB)
        {
            if (endA - a != endB - b)
                throw new ArgumentException("Unchanged ranges differ in length.", nameof(hunks));
            while (a < endA)
                if (!Equal(original, a++, modified, b++))
                    throw new ArgumentException("Unchanged ranges differ in content.", nameof(hunks));
        }
    }

    private static bool Equal(CodeDocument a, int i, CodeDocument b, int j) =>
        a.Source.ParagraphText(i).SequenceEqual(b.Source.ParagraphText(j));

    public static DiffHunk[] Compare(CodeDocument original, CodeDocument modified)
    {
        // Patience diff: equal ends are trimmed, lines that occur once on each side anchor the region, and the gaps
        // between anchors are compared on their own. Repeated lines (blank lines, braces) are then matched only within
        // a gap, never across the whole file, so one shifted repeat cannot misalign every later one.
        var ids = new Dictionary<string, int>(StringComparer.Ordinal);
        int[] a = LineIds(original, ids), b = LineIds(modified, ids);
        var changes = new List<DiffHunk>();
        var regions = new Stack<(int A0, int A1, int B0, int B1)>();
        var anchors = new List<(int A, int B)>();
        var positions = new Dictionary<int, Occurrences>();
        regions.Push((0, a.Length, 0, b.Length));
        while (regions.TryPop(out var region))
        {
            (int a0, int a1, int b0, int b1) = region;
            while (a0 < a1 && b0 < b1 && a[a0] == b[b0])
            {
                a0++;
                b0++;
            }
            while (a1 > a0 && b1 > b0 && a[a1 - 1] == b[b1 - 1])
            {
                a1--;
                b1--;
            }
            if (a0 == a1 && b0 == b1)
                continue;

            anchors.Clear();
            if (a0 < a1 && b0 < b1)
                FindAnchors(a, a0, a1, b, b0, b1, positions, anchors);
            if (anchors.Count == 0)
            {
                changes.Add(new DiffHunk(a0, a1 - a0, b0, b1 - b0));
                continue;
            }

            foreach ((int i, int j) in anchors)
            {
                regions.Push((a0, i, b0, j));
                a0 = i + 1;
                b0 = j + 1;
            }
            regions.Push((a0, a1, b0, b1));
        }

        changes.Sort(static (x, y) => x.OriginalStart.CompareTo(y.OriginalStart));
        return changes.ToArray();
    }

    /// <summary>Numbers each line of a document so that equal lines in either document get the same number.</summary>
    private static int[] LineIds(CodeDocument document, Dictionary<string, int> ids)
    {
        var lines = new int[Count(document)];
        for (int i = 0; i < lines.Length; i++)
        {
            string line = document.GetLine(i);
            if (!ids.TryGetValue(line, out int id))
                ids[line] = id = ids.Count;
            lines[i] = id;
        }
        return lines;
    }

    // Ours: a region without unique lines is matched exactly while that stays this small. Beyond it, the occurrences
    // of a line repeated more often than RareRepeats pair in order, which bounds the work on a region full of repeats;
    // the gaps between the pairs found are then compared on their own.
    private const int ExactPairs = 1 << 18;
    private const int RareRepeats = 16;

    /// <summary>Adds an increasing chain of equal lines in a region whose ends differ, in order; none if none is found.</summary>
    private static void FindAnchors(int[] a, int a0, int a1, int[] b, int b0, int b1,
        Dictionary<int, Occurrences> positions, List<(int A, int B)> anchors)
    {
        positions.Clear();
        for (int j = b0; j < b1; j++)
        {
            if (!positions.TryGetValue(b[j], out Occurrences? matches))
                positions[b[j]] = matches = new Occurrences();
            matches.Lines.Add(j);
        }

        long pairs = 0;
        for (int i = a0; i < a1; i++)
        {
            if (positions.TryGetValue(a[i], out Occurrences? matches))
            {
                matches.InOriginal++;
                pairs += matches.Lines.Count;
            }
        }

        var chain = new List<(int A, int B, int Previous)>();
        var tails = new List<int>();
        for (int i = a0; i < a1; i++)
        {
            if (positions.TryGetValue(a[i], out Occurrences? matches) && matches is { InOriginal: 1, Lines: [int j] })
                Match(i, j);
        }

        if (tails.Count == 0)
        {
            bool exact = pairs <= ExactPairs;
            for (int i = a0; i < a1; i++)
            {
                if (!positions.TryGetValue(a[i], out Occurrences? matches))
                    continue;
                if (exact || matches.Lines.Count <= RareRepeats)
                {
                    for (int k = matches.Lines.Count - 1; k >= 0; k--)
                        Match(i, matches.Lines[k]);
                }
                else if (matches.Next < matches.Lines.Count)
                    Match(i, matches.Lines[matches.Next++]);
            }
        }

        for (int index = tails.Count > 0 ? tails[^1] : -1; index >= 0; index = chain[index].Previous)
            anchors.Add((chain[index].A, chain[index].B));
        anchors.Reverse();

        // Hunt–Szymanski: keep, for each chain length, the chain ending at the smallest modified line.
        void Match(int i, int j)
        {
            int low = 0, high = tails.Count;
            while (low < high)
            {
                int mid = (low + high) >>> 1;
                if (chain[tails[mid]].B < j)
                    low = mid + 1;
                else
                    high = mid;
            }
            if (low < tails.Count && chain[tails[low]].B == j)
                return;
            chain.Add((i, j, low == 0 ? -1 : tails[low - 1]));
            if (low == tails.Count)
                tails.Add(chain.Count - 1);
            else
                tails[low] = chain.Count - 1;
        }
    }

    private sealed class Occurrences
    {
        public readonly List<int> Lines = [];
        public int InOriginal;
        public int Next;
    }
}
