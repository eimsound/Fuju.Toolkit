namespace Fuju.Editor;

/// <summary>
/// One slot for each aligned pair of lines. Inline, a change has all its removals followed by all its additions.
/// Every slot starts one row tall. A Fenwick tree counts extra rows as lines in view wrap, so neither scrolling
/// nor discovering the height of a line walks the rest of the file.
/// </summary>
internal sealed class DiffRows
{
    private readonly List<(int Original, int Modified, int Change)> _slots = [];
    private readonly int[] _extra;
    private readonly int[] _heights;
    public readonly int[] Original;
    public readonly int[] Modified;

    public DiffRows(int originals, int modified, ReadOnlySpan<DiffHunk> hunks, bool inline)
    {
        Original = new int[originals];
        Modified = new int[modified];
        int a = 0, b = 0;
        for (int i = 0; i < hunks.Length; i++)
        {
            DiffHunk h = hunks[i];
            while (a < h.OriginalStart)
                Add(a++, b++, -1);
            int endA = a + h.OriginalCount, endB = b + h.ModifiedCount;
            if (!inline)
                while (a < endA && b < endB)
                    Add(a++, b++, i);
            while (a < endA)
                Add(a++, -1, i);
            while (b < endB)
                Add(-1, b++, i);
        }
        while (a < originals)
            Add(a++, b++, -1);
        if (_slots.Count == 0)
            Add(-1, -1, -1);
        _extra = new int[Count + 1];
        _heights = new int[Count];

        void Add(int left, int right, int change)
        {
            if (left >= 0)
                Original[left] = _slots.Count;
            if (right >= 0)
                Modified[right] = _slots.Count;
            _slots.Add((left, right, change));
        }
    }

    public int Count => _slots.Count;
    public (int Original, int Modified, int Change) this[int slot] => _slots[slot];

    public void Reset()
    {
        Array.Clear(_extra);
        Array.Clear(_heights);
    }

    public void Measure(int slot, EditorText original, EditorText modified)
    {
        if (_heights[slot] != 0)
            return;
        var (a, b, _) = _slots[slot];
        int rows = Math.Max(a < 0 ? 1 : original.RowsOf(a), b < 0 ? 1 : modified.RowsOf(b));
        _heights[slot] = rows;
        if (rows > 1)
            for (int i = slot + 1; i <= Count; i += i & -i)
                _extra[i] += rows - 1;
    }

    public int Top(int slot)
    {
        int row = slot;
        for (int i = slot; i > 0; i -= i & -i)
            row += _extra[i];
        return row;
    }

    public int At(int row)
    {
        int index = 0;
        for (int step = 1 << System.Numerics.BitOperations.Log2((uint)Count); step > 0; step >>= 1)
        {
            int next = index + step;
            if (next <= Count && step + _extra[next] <= row)
            {
                row -= step + _extra[next];
                index = next;
            }
        }
        return Math.Min(index, Count - 1);
    }
}
