using Fuju.Typography;

namespace Fuju.Editor;

/// <summary>
/// A <see cref="CodeDocument"/> as Fuju's text model reads text, a paragraph for each line: what the editor's
/// <see cref="TextLayout"/> shapes, what the core's <see cref="Editing.TextBoundaries"/> step through, and what assistive
/// technologies read. Indices are the document's offsets; each line but the last ends in one <c>\n</c>.
/// </summary>
/// <remarks>
/// An editor's own source shows what its input method composes in the place of the range it is to replace
/// (<see cref="Compose"/>). The lines that range is on are then one paragraph, held here; every other is read from the
/// document, its number and offset moved by what the composition adds.
/// </remarks>
internal sealed class DocumentTextSource(CodeDocument document) : TextSource
{
    private char[] _buffer = new char[256];
    private char[] _composed = [];
    private int _composedLength;
    private int _composedStart; // Where the composed paragraph starts, the same in the document and here.
    private int _added; // How much longer the text is than the document's.

    public CodeDocument Document { get; set; } = document;

    /// <summary>How many times a line was shaped (its styles read, once for each shaping), for tests that bound the work.</summary>
    public int ShapedCount { get; set; }

    /// <summary>The paragraph the composition is on, or -1 while there is none.</summary>
    public int ComposedParagraph { get; private set; } = -1;

    /// <summary>How many of the document's lines the composed paragraph stands for.</summary>
    public int CoveredLines { get; private set; } = 1;

    /// <summary>The length of the text.</summary>
    public int Length => Document.Rope.Length + _added;

    /// <summary>How many more paragraphs there are than lines in the document: none or fewer.</summary>
    public int AddedParagraphs => 1 - CoveredLines;

    public override int ParagraphCount => Document.Rope.LineCount + AddedParagraphs;

    /// <summary>Shows a composition; a line break in it shows as a space until it is entered.</summary>
    public void Compose(in Composition composition)
    {
        Rope rope = Document.Rope;
        int end = composition.Start + composition.Replaced;
        int first = rope.LineOf(composition.Start), last = rope.LineOf(end);
        _composedStart = rope.LineStart(first);
        int before = composition.Start - _composedStart;
        int after = Document.LineEnd(last, rope.LineStart(last)) - end;
        string text = composition.Text;
        _composedLength = before + text.Length + after;
        if (_composed.Length < _composedLength)
            _composed = new char[Math.Max(_composedLength, _composed.Length * 2)];
        rope.CopyTo(_composedStart, _composed.AsSpan(0, before));
        text.CopyTo(_composed.AsSpan(before));
        _composed.AsSpan(before, text.Length).Replace('\n', ' ');
        rope.CopyTo(end, _composed.AsSpan(before + text.Length, after));
        ComposedParagraph = first;
        CoveredLines = last - first + 1;
        _added = text.Length - composition.Replaced;
    }

    /// <summary>Shows the document's text alone.</summary>
    public void EndComposition()
    {
        ComposedParagraph = -1;
        CoveredLines = 1;
        _added = 0;
    }

    /// <summary>The document's line a paragraph shows, the first it stands for.</summary>
    public int LineOf(int paragraph) => IsAfterComposed(paragraph) ? paragraph - AddedParagraphs : paragraph;

    private bool IsAfterComposed(int paragraph) => ComposedParagraph >= 0 && paragraph > ComposedParagraph;

    public override int ParagraphStart(int paragraph) => IsAfterComposed(paragraph)
        ? Document.Rope.LineStart(paragraph - AddedParagraphs) + _added
        : Document.Rope.LineStart(paragraph);

    public override int ParagraphOf(int index)
    {
        index = Math.Clamp(index, 0, Length);
        if (ComposedParagraph < 0 || index < _composedStart)
            return Document.Rope.LineOf(index);
        return index <= _composedStart + _composedLength ? ComposedParagraph : Document.Rope.LineOf(index - _added) + AddedParagraphs;
    }

    public override int SeparatorLength(int paragraph) => paragraph < ParagraphCount - 1 ? 1 : 0;

    /// <summary>A line's characters: a span into the rope where one leaf holds it, else a copy in a buffer of the source's own.</summary>
    public override ReadOnlySpan<char> ParagraphText(int paragraph)
    {
        if (ComposedParagraph >= 0 && paragraph == ComposedParagraph)
            return _composed.AsSpan(0, _composedLength);
        Rope rope = Document.Rope;
        int line = LineOf(paragraph);
        int start = rope.LineStart(line);
        int length = Document.LineEnd(line, start) - start;
        if (rope.TryGetSpan(start, length, out ReadOnlySpan<char> span))
            return span;
        if (_buffer.Length < length)
            _buffer = new char[Math.Max(length, _buffer.Length * 2)];
        rope.CopyTo(start, _buffer.AsSpan(0, length));
        return _buffer.AsSpan(0, length);
    }

    /// <summary>The text of a range, clamped to the text.</summary>
    public string GetText(int start, int length)
    {
        start = Math.Clamp(start, 0, Length);
        length = Math.Clamp(length, 0, Length - start);
        if (ComposedParagraph < 0)
            return Document.Rope.GetText(start, length);
        int end = start + length;
        var builder = new System.Text.StringBuilder(length);
        for (int p = ParagraphOf(start); start < end; p++)
        {
            int local = start - ParagraphStart(p);
            ReadOnlySpan<char> text = ParagraphText(p)[local..];
            text = text[..Math.Min(text.Length, end - start)];
            builder.Append(text);
            start += text.Length;
            if (start < end)
            {
                builder.Append('\n');
                start++;
            }
        }

        return builder.ToString();
    }

    public override ReadOnlySpan<StyleSpan> ParagraphStyles(int paragraph)
    {
        ShapedCount++;
        return default; // One font: colour is chosen as the tokens are painted, and lays nothing out.
    }
}
