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
        int first = 0, a = Count(original), b = Count(modified);
        while (first < a && first < b && Equal(original, first, modified, first))
            first++;
        while (a > first && b > first && Equal(original, a - 1, modified, b - 1))
        {
            a--;
            b--;
        }

        if (first == a && first == b)
            return [];
        if (first == a || first == b)
            return [new DiffHunk(first, a - first, first, b - first)];

        // Hunt–Szymanski: find an increasing chain of matching lines. For very frequent lines (blank lines,
        // braces), pair occurrences in order to bound the work and storage even on two files full of repeats.
        var positions = new Dictionary<string, Occurrences>(StringComparer.Ordinal);
        for (int j = first; j < b; j++)
        {
            string line = modified.GetLine(j);
            if (!positions.TryGetValue(line, out Occurrences? matches))
                positions[line] = matches = new Occurrences();
            matches.Lines.Add(j);
        }

        var chain = new List<(int A, int B, int Previous)>();
        var tails = new List<int>();
        for (int i = first; i < a; i++)
        {
            if (!positions.TryGetValue(original.GetLine(i), out Occurrences? matches))
                continue;
            if (matches.Lines.Count > 16)
            {
                if (matches.Next < matches.Lines.Count)
                    Match(i, matches.Lines[matches.Next++]);
            }
            else
            {
                for (int k = matches.Lines.Count - 1; k >= 0; k--)
                    Match(i, matches.Lines[k]);
            }
        }

        var changes = new List<DiffHunk>();
        for (int index = tails.Count > 0 ? tails[^1] : -1; index >= 0; index = chain[index].Previous)
        {
            var match = chain[index];
            Gap(match.A + 1, match.B + 1);
            a = match.A;
            b = match.B;
        }
        Gap(first, first);
        changes.Reverse();
        return changes.ToArray();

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

        void Gap(int i, int j)
        {
            if (i < a || j < b)
                changes.Add(new DiffHunk(i, a - i, j, b - j));
        }
    }

    private sealed class Occurrences
    {
        public readonly List<int> Lines = [];
        public int Next;
    }
}
