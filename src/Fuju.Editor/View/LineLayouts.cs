using Fuju.Typography;

namespace Fuju.Editor;

/// <summary>
/// One line shaped: its glyphs, the x of every character boundary, and where it wraps. Lines are shaped left to right
/// in one font (with the text system's fallback for characters it lacks); a tab advances to the next tab stop and a
/// control character takes a space's width.
/// </summary>
internal sealed class LineLayout
{
    public int Line = -1;
    public long Used;
    public ShapedGlyph[] Glyphs = new ShapedGlyph[64];
    public int GlyphCount;

    /// <summary>The x of each character boundary from the line's start: <c>X[i]</c> is where character <c>i</c> starts, <c>X[Length]</c> the line's width.</summary>
    public float[] X = new float[65];
    public int Length;

    /// <summary>Where each visual row starts, as a character index (row 0 at 0).</summary>
    public int[] RowStarts = new int[4];
    public int RowCount = 1;

    public float Width => X[Length];

    public int RowStart(int row) => RowStarts[row];

    public int RowEnd(int row) => row + 1 < RowCount ? RowStarts[row + 1] : Length;

    /// <summary>The row holding a character index; at a wrap, the later row unless <paramref name="upstream"/>.</summary>
    public int RowOf(int index, bool upstream = false)
    {
        for (int row = RowCount - 1; row > 0; row--)
        {
            if (index > RowStarts[row] || (index == RowStarts[row] && !upstream))
                return row;
        }

        return 0;
    }

    /// <summary>The character boundary nearest an x within a row (measured from the row's start).</summary>
    public int IndexAt(int row, float x)
    {
        int start = RowStart(row), end = RowEnd(row);
        float origin = X[start];
        x += origin;
        for (int i = start; i < end; i++)
        {
            float middle = (X[i] + X[i + 1]) / 2;
            if (x < middle)
                return i;
        }

        // At a wrap the caret stays on the row: before its last character if that is the space it broke at.
        return end;
    }

    /// <summary>The x of a character boundary within its row.</summary>
    public float XIn(int row, int index) => X[Math.Clamp(index, 0, Length)] - X[RowStart(row)];
}

/// <summary>
/// The shaped lines an editor shows, kept for the lines last painted (a few hundred), followed through edits, shaped
/// again when their text, the font or the wrap width changes.
/// </summary>
internal sealed class LineLayouts
{
    private const int Capacity = 384;

    private readonly List<LineLayout> _entries = [];
    private readonly GlyphBuffer _buffer = new(256);
    private long _clock;

    public ITextSystem? TextSystem;
    public FontId Font;
    public float Size = 14;
    public float SpaceAdvance = 7;
    public int TabSize = 4;

    /// <summary>The width rows wrap at; infinity for no wrapping.</summary>
    public float WrapWidth = float.PositiveInfinity;

    /// <summary>How many times a line was shaped, for tests that bound the work.</summary>
    internal int ShapedCount { get; set; }

    /// <summary>The widest line shaped so far.</summary>
    public float Widest;

    /// <summary>Forgets every line (the font, tab size or wrap width changed).</summary>
    public void Clear()
    {
        foreach (LineLayout entry in _entries)
            entry.Line = -1;
        Widest = 0;
    }

    /// <summary>Follows a change of the document: the changed lines are forgotten, the later ones renumbered.</summary>
    public void OnChanged(in DocumentChange change)
    {
        if (change.IsReset)
        {
            Clear();
            return;
        }

        int first = change.FirstLine;
        int last = first + change.RemovedLines;
        int delta = change.InsertedLines - change.RemovedLines;
        foreach (LineLayout entry in _entries)
        {
            if (entry.Line < first)
                continue;
            if (entry.Line <= last)
                entry.Line = -1;
            else
                entry.Line += delta;
        }
    }

    /// <summary>A line's layout, shaped now if it is not kept.</summary>
    public LineLayout Get(CodeDocument document, int line)
    {
        _clock++;
        LineLayout? free = null;
        foreach (LineLayout entry in _entries)
        {
            if (entry.Line == line)
            {
                entry.Used = _clock;
                return entry;
            }

            if (entry.Line < 0)
                free ??= entry;
        }

        if (free is null && _entries.Count < Capacity)
        {
            free = new LineLayout();
            _entries.Add(free);
        }

        if (free is null)
        {
            free = _entries[0];
            foreach (LineLayout entry in _entries)
            {
                if (entry.Used < free.Used)
                    free = entry;
            }
        }

        free.Line = line;
        free.Used = _clock;
        Shape(free, document.LineSpan(line));
        return free;
    }

    /// <summary>Whether a line is shaped already.</summary>
    public bool Has(int line)
    {
        foreach (LineLayout entry in _entries)
        {
            if (entry.Line == line)
                return true;
        }

        return false;
    }

    private void Shape(LineLayout layout, ReadOnlySpan<char> text)
    {
        ShapedCount++;
        int length = text.Length;
        layout.Length = length;
        if (layout.X.Length < length + 1)
            layout.X = new float[Math.Max(length + 1, layout.X.Length * 2)];
        layout.GlyphCount = 0;
        float[] xs = layout.X;
        float x = 0;
        float tabWidth = SpaceAdvance * TabSize;
        int i = 0;
        while (i < length)
        {
            char c = text[i];
            if (c == '\t')
            {
                xs[i] = x;
                x = tabWidth > 0 ? (MathF.Floor((x / tabWidth) + 0.001f) + 1) * tabWidth : x;
                i++;
                continue;
            }

            if (c < ' ' || TextSystem is null)
            {
                xs[i] = x;
                x += SpaceAdvance;
                i++;
                continue;
            }

            int start = i;
            while (i < length && text[i] >= ' ')
                i++;
            x = ShapeSegment(layout, text, start, i - start, x);
        }

        xs[length] = x;
        if (x > Widest)
            Widest = x;
        Wrap(layout, text);
    }

    /// <summary>Shapes a run of printable characters at an x, filling in their boundaries; the x after it.</summary>
    private float ShapeSegment(LineLayout layout, ReadOnlySpan<char> text, int start, int length, float x)
    {
        _buffer.Clear();
        TextSystem!.ShapeRun(text, new ShapingRun(start, length, Font, Size, 0, null), _buffer);
        ReadOnlySpan<ShapedGlyph> glyphs = _buffer.Glyphs;
        float width = _buffer.RunCount > 0 ? _buffer.RunWidths[^1] : 0;
        float[] xs = layout.X;
        for (int i = start; i < start + length; i++)
            xs[i] = float.NaN;

        if (layout.Glyphs.Length < layout.GlyphCount + glyphs.Length)
            Array.Resize(ref layout.Glyphs, Math.Max(layout.GlyphCount + glyphs.Length, layout.Glyphs.Length * 2));
        foreach (ShapedGlyph glyph in glyphs)
        {
            ShapedGlyph placed = glyph;
            placed.X += x;
            layout.Glyphs[layout.GlyphCount++] = placed;
            int cluster = glyph.Cluster;
            if (cluster >= start && cluster < start + length && (float.IsNaN(xs[cluster]) || placed.X < xs[cluster]))
                xs[cluster] = placed.X;
        }

        // Characters inside a cluster (a mark, the second half of a pair, a ligature's later letters) share its span evenly.
        int end = start + length;
        xs[start] = float.IsNaN(xs[start]) ? x : xs[start];
        int i0 = start;
        while (i0 < end)
        {
            int next = i0 + 1;
            while (next < end && float.IsNaN(xs[next]))
                next++;
            float right = next < end ? xs[next] : x + width;
            int span = next - i0;
            for (int k = 1; k < span; k++)
                xs[i0 + k] = xs[i0] + ((right - xs[i0]) * k / span);
            i0 = next;
        }

        return x + width;
    }

    /// <summary>Breaks a line into rows no wider than the wrap width: after white space where it can, anywhere where it must.</summary>
    private void Wrap(LineLayout layout, ReadOnlySpan<char> text)
    {
        layout.RowCount = 1;
        layout.RowStarts[0] = 0;
        float width = WrapWidth;
        if (float.IsPositiveInfinity(width) || layout.Width <= width)
            return;
        width = Math.Max(width, SpaceAdvance * 4);
        float[] xs = layout.X;
        int rowStart = 0;
        while (true)
        {
            float limit = xs[rowStart] + width;
            int end = rowStart;
            while (end < layout.Length && xs[end + 1] <= limit)
                end++;
            if (end >= layout.Length)
                break;
            if (end == rowStart)
                end = rowStart + 1; // A character wider than the row takes one of its own.
            else
            {
                // Back to after white space, if the row has any past its indentation.
                int breakAt = end;
                while (breakAt > rowStart && !char.IsWhiteSpace(text[breakAt - 1]))
                    breakAt--;
                if (breakAt > rowStart && text[rowStart..breakAt].IndexOfAnyExcept(" \t") >= 0)
                    end = breakAt;
                while (end < layout.Length && char.IsLowSurrogate(text[end]))
                    end++;
            }

            if (layout.RowCount == layout.RowStarts.Length)
                Array.Resize(ref layout.RowStarts, layout.RowStarts.Length * 2);
            layout.RowStarts[layout.RowCount++] = end;
            rowStart = end;
        }
    }
}
