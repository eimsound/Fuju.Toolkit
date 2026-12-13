namespace Fuju.Editor;

/// <summary>
/// Visual rows to lines and back, when lines wrap: the rows of each line (exact for the lines shaped, estimated from
/// their length for the others) and their running sums in a Fenwick tree, so that both ways take a logarithm of the
/// line count. Without wrapping every line is one row and nothing is stored.
/// </summary>
internal sealed class RowMap
{
    private int[] _rows = [];
    private int[] _tree = [];
    private int _count;
    private int _total;

    public bool IsActive { get; private set; }

    public int TotalRows(int lineCount) => IsActive ? _total : lineCount;

    /// <summary>Turns wrapping off: one row per line.</summary>
    public void Deactivate()
    {
        IsActive = false;
        _count = 0;
    }

    /// <summary>Estimates every line's rows afresh (the wrap width or the text changed as a whole).</summary>
    public void Reset(CodeDocument document, float wrapWidth, float advance)
    {
        IsActive = true;
        _count = document.Rope.LineCount;
        if (_rows.Length < _count)
        {
            _rows = new int[Math.Max(_count, 16)];
            _tree = new int[Math.Max(_count, 16) + 1];
        }

        for (int line = 0; line < _count; line++)
            _rows[line] = Estimate(document.Rope.LineLength(line), wrapWidth, advance);
        Build();
    }

    private static int Estimate(int length, float wrapWidth, float advance)
    {
        if (length == 0 || float.IsPositiveInfinity(wrapWidth) || wrapWidth <= 0)
            return 1;
        return Math.Max(1, (int)MathF.Ceiling(length * advance / wrapWidth));
    }

    private void Build()
    {
        Array.Clear(_tree, 0, _count + 1);
        _total = 0;
        for (int i = 1; i <= _count; i++)
        {
            _tree[i] += _rows[i - 1];
            _total += _rows[i - 1];
            int parent = i + (i & -i);
            if (parent <= _count)
                _tree[parent] += _tree[i];
        }
    }

    /// <summary>Follows an edit: the lines it touched are estimated again, the others keep their rows.</summary>
    public void OnChanged(CodeDocument document, in DocumentChange change, float wrapWidth, float advance)
    {
        if (!IsActive)
            return;
        if (change.IsReset)
        {
            Reset(document, wrapWidth, advance);
            return;
        }

        int delta = change.InsertedLines - change.RemovedLines;
        int first = change.FirstLine;
        if (delta == 0 && change.InsertedLines == 0)
        {
            Set(first, Estimate(document.Rope.LineLength(first), wrapWidth, advance));
            return;
        }

        if (delta != 0)
        {
            int newCount = _count + delta;
            if (_rows.Length < newCount)
            {
                Array.Resize(ref _rows, Math.Max(newCount, _rows.Length * 2));
                _tree = new int[_rows.Length + 1];
            }

            int tailFrom = first + change.RemovedLines + 1;
            Array.Copy(_rows, tailFrom, _rows, tailFrom + delta, _count - tailFrom);
            _count = newCount;
        }

        for (int line = first; line <= first + change.InsertedLines && line < _count; line++)
            _rows[line] = Estimate(document.Rope.LineLength(line), wrapWidth, advance);
        Build();
    }

    /// <summary>Records a line's exact rows (it was shaped); whether that changed them.</summary>
    public bool Set(int line, int rows)
    {
        if (!IsActive || line >= _count || _rows[line] == rows)
            return false;
        int delta = rows - _rows[line];
        _rows[line] = rows;
        _total += delta;
        for (int i = line + 1; i <= _count; i += i & -i)
            _tree[i] += delta;
        return true;
    }

    public int RowsOf(int line) => IsActive ? _rows[line] : 1;

    /// <summary>The first row of a line.</summary>
    public int RowOf(int line)
    {
        if (!IsActive)
            return line;
        int sum = 0;
        for (int i = Math.Min(line, _count); i > 0; i -= i & -i)
            sum += _tree[i];
        return sum;
    }

    /// <summary>The line holding a row, and the row's place in it.</summary>
    public int LineAt(int row, out int rowInLine)
    {
        if (!IsActive)
        {
            rowInLine = 0;
            return row;
        }

        if (row >= _total)
        {
            rowInLine = Math.Max(0, _rows[Math.Max(0, _count - 1)] - 1);
            return Math.Max(0, _count - 1);
        }

        // Descend the tree for the last prefix not past the row.
        int position = 0;
        int remaining = row;
        int step = 1;
        while (step * 2 <= _count)
            step *= 2;
        for (; step > 0; step >>= 1)
        {
            int next = position + step;
            if (next <= _count && _tree[next] <= remaining)
            {
                position = next;
                remaining -= _tree[next];
            }
        }

        rowInLine = remaining;
        return position;
    }
}
