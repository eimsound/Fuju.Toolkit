namespace Fuju.Markdown;

/// <summary>
/// The raw inline content of a leaf (a paragraph, a heading, a table cell) as the block parser gathered it: its lines
/// joined by <c>\n</c>, with where each line came from in the document so that inline positions map back to the source.
/// </summary>
/// <remarks>
/// For a paragraph the block parser has removed each line's leading whitespace and the last line's trailing
/// whitespace; spaces at the end of the other lines stay, since they make hard line breaks. A line's characters are a
/// contiguous stretch of the document's text, so an index in a line maps to the source by its offset in the line.
/// </remarks>
internal sealed class InlineSource
{
    private readonly int[] _lineStarts;
    private readonly int[] _lineSourceStarts;

    /// <summary>Creates the source of a leaf.</summary>
    /// <param name="text">The lines joined by <c>\n</c>, without a final line break.</param>
    /// <param name="lineStarts">Where each line starts in <paramref name="text"/>, the first at 0.</param>
    /// <param name="lineSourceStarts">Where each line starts in the document's text.</param>
    public InlineSource(string text, int[] lineStarts, int[] lineSourceStarts)
    {
        if (lineStarts.Length != lineSourceStarts.Length || lineStarts.Length == 0)
            throw new ArgumentException("Every line needs its start in the text and in the source.");
        Text = text;
        _lineStarts = lineStarts;
        _lineSourceStarts = lineSourceStarts;
    }

    /// <summary>Creates the source of a leaf of one line.</summary>
    public InlineSource(string text, int sourceStart)
        : this(text, [0], [sourceStart])
    {
    }

    /// <summary>The lines joined by <c>\n</c>.</summary>
    public string Text { get; }

    /// <summary>The number of lines.</summary>
    public int LineCount => _lineStarts.Length;

    /// <summary>Where line <paramref name="line"/> starts in <see cref="Text"/>.</summary>
    public int LineStart(int line) => _lineStarts[line];

    /// <summary>Where line <paramref name="line"/> starts in the document's text.</summary>
    public int LineSourceStart(int line) => _lineSourceStarts[line];

    /// <summary>
    /// The index in the document's text of index <paramref name="index"/> of <see cref="Text"/>; the end of
    /// <see cref="Text"/> maps to just after its last character.
    /// </summary>
    public int ToSource(int index)
    {
        int line = Array.BinarySearch(_lineStarts, index);
        if (line < 0)
            line = ~line - 1;
        return _lineSourceStarts[line] + (index - _lineStarts[line]);
    }

    /// <summary>The source from index <paramref name="start"/> of <see cref="Text"/> on, lines and their positions kept.</summary>
    public InlineSource Slice(int start)
    {
        if (start <= 0)
            return this;
        int first = Array.BinarySearch(_lineStarts, start);
        if (first < 0)
            first = ~first - 1;
        int count = _lineStarts.Length - first;
        var starts = new int[count];
        var sourceStarts = new int[count];
        for (int i = 0; i < count; i++)
        {
            int lineStart = Math.Max(_lineStarts[first + i], start);
            starts[i] = lineStart - start;
            sourceStarts[i] = _lineSourceStarts[first + i] + (lineStart - _lineStarts[first + i]);
        }

        return new InlineSource(Text[start..], starts, sourceStarts);
    }
}
