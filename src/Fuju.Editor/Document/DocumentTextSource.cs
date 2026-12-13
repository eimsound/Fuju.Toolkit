using Fuju.Typography;

namespace Fuju.Editor;

/// <summary>
/// A <see cref="CodeDocument"/> as Fuju's text model reads text, a paragraph for each line: what the editor's
/// <see cref="TextLayout"/> shapes, what the core's <see cref="Editing.TextBoundaries"/> step through, and what assistive
/// technologies read. Indices are the document's offsets; each line but the last ends in one <c>\n</c>.
/// </summary>
internal sealed class DocumentTextSource(CodeDocument document) : TextSource
{
    private char[] _buffer = new char[256];

    public CodeDocument Document { get; set; } = document;

    /// <summary>How many times a line was shaped (its styles read, once for each shaping), for tests that bound the work.</summary>
    public int ShapedCount { get; set; }

    public override int ParagraphCount => Document.Rope.LineCount;

    public override int ParagraphStart(int paragraph) => Document.Rope.LineStart(paragraph);

    public override int ParagraphOf(int index) => Document.Rope.LineOf(Math.Clamp(index, 0, Document.Rope.Length));

    public override int SeparatorLength(int paragraph) => paragraph < Document.Rope.Breaks ? 1 : 0;

    /// <summary>A line's characters: a span into the rope where one leaf holds it, else a copy in a buffer of the source's own.</summary>
    public override ReadOnlySpan<char> ParagraphText(int paragraph)
    {
        Rope rope = Document.Rope;
        int start = rope.LineStart(paragraph);
        int length = Document.LineEnd(paragraph, start) - start;
        if (rope.TryGetSpan(start, length, out ReadOnlySpan<char> span))
            return span;
        if (_buffer.Length < length)
            _buffer = new char[Math.Max(length, _buffer.Length * 2)];
        rope.CopyTo(start, _buffer.AsSpan(0, length));
        return _buffer.AsSpan(0, length);
    }

    public override ReadOnlySpan<StyleSpan> ParagraphStyles(int paragraph)
    {
        ShapedCount++;
        return default; // One font: colour is chosen as the tokens are painted, and lays nothing out.
    }
}
