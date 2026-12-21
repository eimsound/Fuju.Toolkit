using System.Text;

namespace Fuju.RichText;

/// <summary>
/// A piece of rich text, detached from any document: what is cut, copied, pasted, imported and exported. Paragraphs
/// are separated by <c>\n</c>; a line break inside a paragraph is U+2028 (<see cref="RichTextDocument.LineBreak"/>).
/// </summary>
/// <remarks>
/// <see cref="Runs"/> covers every character of <see cref="Text"/>, the <c>\n</c>s included: a <c>\n</c>'s format is
/// that of the paragraph mark it is, the format typing takes in the paragraph when it is empty.
/// <see cref="Paragraphs"/> has one format for each paragraph the fragment touches: one more than its <c>\n</c>s.
/// Build one with <see cref="RichTextBuilder"/>.
/// </remarks>
public sealed class RichTextFragment
{
    /// <summary>An empty fragment.</summary>
    public static RichTextFragment Empty { get; } = new("", [], [ParagraphFormat.Default]);

    /// <summary>Creates a fragment, checking that its parts agree.</summary>
    /// <param name="text">The text, normalized: paragraphs separated by <c>\n</c>, line breaks U+2028.</param>
    /// <param name="runs">Runs covering the whole text, none empty.</param>
    /// <param name="paragraphs">One format for each paragraph: the <c>\n</c>s of the text plus one.</param>
    public RichTextFragment(string text, IReadOnlyList<FormatRun> runs, IReadOnlyList<ParagraphFormat> paragraphs)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(runs);
        ArgumentNullException.ThrowIfNull(paragraphs);
        int total = 0;
        foreach (FormatRun run in runs)
        {
            if (run.Length <= 0 || run.Format is null)
                throw new ArgumentException("A run is empty or has no format.", nameof(runs));
            total += run.Length;
        }

        if (total != text.Length)
            throw new ArgumentException("The runs do not cover the text.", nameof(runs));
        if (paragraphs.Count != text.AsSpan().Count('\n') + 1)
            throw new ArgumentException("There is not one paragraph format for each paragraph.", nameof(paragraphs));
        Text = text;
        Runs = runs;
        Paragraphs = paragraphs;
    }

    /// <summary>The text.</summary>
    public string Text { get; }

    /// <summary>The runs, covering the text.</summary>
    public IReadOnlyList<FormatRun> Runs { get; }

    /// <summary>The paragraphs' formats, one more than the text's <c>\n</c>s.</summary>
    public IReadOnlyList<ParagraphFormat> Paragraphs { get; }

    /// <summary>A fragment of plain text in one format: line breaks of every kind become paragraphs.</summary>
    /// <param name="text">The text.</param>
    /// <param name="format">Its format; <see cref="CharacterFormat.Default"/> when omitted.</param>
    /// <param name="paragraph">Each paragraph's format; <see cref="ParagraphFormat.Default"/> when omitted.</param>
    public static RichTextFragment FromText(string text, CharacterFormat? format = null, ParagraphFormat? paragraph = null)
    {
        ArgumentNullException.ThrowIfNull(text);
        var builder = new RichTextBuilder(paragraph);
        builder.AppendText(text, format ?? CharacterFormat.Default);
        return builder.ToFragment();
    }

    /// <inheritdoc/>
    public override string ToString() => Text;
}

/// <summary>
/// Builds a <see cref="RichTextFragment"/> from start to end, as an importer reads a document: text in a format,
/// paragraph breaks with the next paragraph's format, line breaks.
/// </summary>
public sealed class RichTextBuilder
{
    private readonly StringBuilder _text = new();
    private readonly List<FormatRun> _runs = [];
    private readonly List<ParagraphFormat> _paragraphs = [];

    /// <summary>Creates a builder whose first paragraph has a format.</summary>
    /// <param name="paragraph">The first paragraph's format; <see cref="ParagraphFormat.Default"/> when omitted.</param>
    public RichTextBuilder(ParagraphFormat? paragraph = null) => _paragraphs.Add(paragraph ?? ParagraphFormat.Default);

    /// <summary>The length of the text so far.</summary>
    public int Length => _text.Length;

    /// <summary>Whether the paragraph being built has no text yet.</summary>
    public bool IsParagraphEmpty => _text.Length == 0 || _text[^1] == '\n';

    /// <summary>The format of the paragraph being built.</summary>
    public ParagraphFormat CurrentParagraph
    {
        get => _paragraphs[^1];
        set => _paragraphs[^1] = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// Appends text in a format. Its line breaks of every kind become paragraph breaks (the next paragraph takes the
    /// current one's format), and U+2028 and vertical tabs line breaks; other control characters are dropped.
    /// </summary>
    public RichTextBuilder AppendText(ReadOnlySpan<char> text, CharacterFormat format)
    {
        ArgumentNullException.ThrowIfNull(format);
        int start = 0;
        for (int i = 0; i < text.Length; i++)
        {
            char c = text[i];
            if (!RichTextDocument.IsSpecial(c))
                continue;
            Append(text[start..i], format);
            if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                i++;
            switch (RichTextDocument.Classify(c))
            {
                case 1:
                    AppendParagraph(CurrentParagraph, format);
                    break;
                case 2:
                    Append([RichTextDocument.LineBreak], format);
                    break;
            }

            start = i + 1;
        }

        Append(text[start..], format);
        return this;
    }

    /// <summary>Appends a line break inside the paragraph (U+2028).</summary>
    public RichTextBuilder AppendLineBreak(CharacterFormat format)
    {
        Append([RichTextDocument.LineBreak], format);
        return this;
    }

    /// <summary>Appends an inline object: one U+FFFC in a format that carries it.</summary>
    public RichTextBuilder AppendObject(InlineObject value, CharacterFormat format)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(format);
        Append([InlineObject.Character], format with { Object = value });
        return this;
    }

    /// <summary>Ends the paragraph and starts another of a format.</summary>
    /// <param name="next">The new paragraph's format.</param>
    /// <param name="mark">The format of the ended paragraph's mark; the text's last format, or the default, when omitted.</param>
    public RichTextBuilder AppendParagraph(ParagraphFormat next, CharacterFormat? mark = null)
    {
        ArgumentNullException.ThrowIfNull(next);
        CharacterFormat markFormat = mark ?? LastFormat();
        Append(['\n'], markFormat with { Object = null, Link = null });
        _paragraphs.Add(next);
        return this;
    }

    /// <summary>The fragment built so far.</summary>
    public RichTextFragment ToFragment() => new(_text.ToString(), _runs.ToArray(), _paragraphs.ToArray());

    private CharacterFormat LastFormat() => _runs.Count > 0 ? _runs[^1].Format : CharacterFormat.Default;

    private void Append(ReadOnlySpan<char> text, CharacterFormat format)
    {
        if (text.IsEmpty)
            return;
        _text.Append(text);
        if (_runs.Count > 0 && _runs[^1].Format.Equals(format))
            _runs[^1] = new FormatRun(_runs[^1].Length + text.Length, _runs[^1].Format);
        else
            _runs.Add(new FormatRun(text.Length, format));
    }
}

/// <summary>
/// An object shown in the text in place of one character (U+FFFC): an image, a mention, a control. The extension point
/// for what is not text: derive from it to give the object's size, its look and its text forms.
/// </summary>
/// <remarks>
/// Objects are kept by reference: two runs with different objects never merge, and the same object may appear only
/// once. Edits, undo and document fragments keep the object. The clipboard carries its exported text and markup.
/// </remarks>
public abstract class InlineObject
{
    /// <summary>The character an object stands in the text as: U+FFFC OBJECT REPLACEMENT CHARACTER.</summary>
    public const char Character = '\uFFFC';

    /// <summary>The object's size in logical pixels.</summary>
    public abstract Size Size { get; }

    /// <summary>How far below the object's top the text's baseline goes; by default its bottom, so that it stands on the line.</summary>
    public virtual float Baseline => Size.Height;

    /// <summary>Where the object sits on its line, vertically; on the baseline by default, as an image in a sentence.</summary>
    public virtual InlineAlignment Alignment => InlineAlignment.Baseline;

    /// <summary>
    /// Raised when the object's size or look changes, so that an editor showing it lays its line out again and repaints.
    /// </summary>
    public event EventHandler? Changed;

    /// <summary>Raises <see cref="Changed"/>: call it after the object's size or look changes.</summary>
    protected void OnChanged() => Changed?.Invoke(this, EventArgs.Empty);

    /// <summary>What the object reads as in plain text and to a screen reader (an image's description).</summary>
    public virtual string AlternateText => "";

    /// <summary>Draws the object in its box.</summary>
    /// <param name="context">The paint context.</param>
    /// <param name="bounds">The box, in the painting node's coordinates.</param>
    public abstract void Paint(PaintContext context, Rect bounds);

    /// <summary>The object as Markdown, for export; its alternate text by default.</summary>
    public virtual string ToMarkdown() => AlternateText;

    /// <summary>The object as HTML, for export (already escaped); its alternate text, escaped, by default.</summary>
    public virtual string ToHtml() => System.Net.WebUtility.HtmlEncode(AlternateText);
}

/// <summary>An image in the text: an address, a description and a size, drawn from a bitmap once the application gives one.</summary>
public sealed class InlineImage : InlineObject
{
    /// <summary>Creates an image.</summary>
    /// <param name="source">Where the image is: a URL or a path, as the application understands it.</param>
    /// <param name="alternateText">What the image shows, for a screen reader and for plain text.</param>
    /// <param name="size">Its size in logical pixels.</param>
    /// <param name="bitmap">The pixels to draw, or <see langword="null"/> to draw a placeholder frame until they are set.</param>
    public InlineImage(string source, string alternateText, Size size, Bitmap? bitmap = null)
    {
        ArgumentNullException.ThrowIfNull(source);
        ArgumentNullException.ThrowIfNull(alternateText);
        Source = source;
        Text = alternateText;
        Resize(size);
        _bitmap = bitmap;
    }

    private Bitmap? _bitmap;
    private Size _size;

    /// <summary>Where the image is.</summary>
    public string Source { get; }

    /// <summary>The pixels, once loaded; setting them repaints every editor showing the image.</summary>
    public Bitmap? Bitmap
    {
        get => _bitmap;
        set
        {
            if (ReferenceEquals(_bitmap, value))
                return;
            _bitmap = value;
            OnChanged();
        }
    }

    private string Text { get; }

    /// <inheritdoc/>
    public override Size Size => _size;

    /// <summary>Changes the image's size, which lays its line out again in every editor showing it.</summary>
    /// <param name="size">The new size in logical pixels.</param>
    /// <exception cref="ArgumentOutOfRangeException">A side is negative or not finite.</exception>
    public void Resize(Size size)
    {
        if (size.Width < 0 || size.Height < 0 || !float.IsFinite(size.Width) || !float.IsFinite(size.Height))
            throw new ArgumentOutOfRangeException(nameof(size), "An image's size is finite and not negative.");
        if (_size == size)
            return;
        _size = size;
        OnChanged();
    }

    /// <inheritdoc/>
    public override string AlternateText => Text;

    /// <inheritdoc/>
    public override void Paint(PaintContext context, Rect bounds)
    {
        ArgumentNullException.ThrowIfNull(context);
        if (Bitmap is { } bitmap)
            context.DrawImage(bitmap, bounds);
        else
            context.FillQuad(bounds, default, context.Theme.Get(RichTextTokens.ObjectPlaceholder), new Edges(1, 1, 1, 1), default);
    }

    /// <inheritdoc/>
    public override string ToMarkdown() => $"![{MarkdownWriter.EscapeText(Text)}]({MarkdownWriter.EscapeUrl(Source)})";

    /// <inheritdoc/>
    public override string ToHtml() =>
        $"<img src=\"{System.Net.WebUtility.HtmlEncode(Source)}\" alt=\"{System.Net.WebUtility.HtmlEncode(Text)}\" width=\"{(int)Size.Width}\" height=\"{(int)Size.Height}\">";
}
