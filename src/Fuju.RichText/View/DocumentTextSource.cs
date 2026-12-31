using Fuju.Typography;

namespace Fuju.RichText;

/// <summary>
/// The document as the core's layout reads it: its paragraphs, a line break (U+2028) kept inside its paragraph, and
/// for each run of characters a style: a font and size resolved from its format and its paragraph's heading level, or
/// an inline object's box.
/// </summary>
/// <remarks>
/// A style's index, carried through to each <see cref="VisualRun"/>, is an entry of <see cref="Style(int)"/>: the
/// format the run was laid out with, for its colours and decorations when it is painted. Every distinct format gets one,
/// so that a run's paint is read from its own format; a change of colour alone lays its paragraph out again, which costs
/// a paragraph and keeps painting a table lookup.
/// <para>
/// The source shows what the editor's input method composes in the place of the range it is to replace
/// (<see cref="Show"/>). The paragraphs that range is in are then one, held here; every other is read from the document,
/// its number and offset moved by what the composition adds.
/// </para>
/// </remarks>
internal sealed class DocumentTextSource : TextSource
{
    private readonly RichTextDocument _document;
    private readonly List<StyleEntry> _styles = [];
    private readonly Dictionary<StyleKey, int> _styleIndex = [];
    private readonly Dictionary<FontKey, FontId> _fonts = [];
    private readonly HashSet<InlineObject> _watched = [];
    private readonly EventHandler _onObjectChanged;
    private StyleSpan[] _spans = new StyleSpan[8];
    private ITextSystem? _textSystem;
    private TextStyle _body;
    private TextStyle[] _headings = new TextStyle[6];

    public DocumentTextSource(RichTextDocument document)
    {
        _document = document;
        _onObjectChanged = (sender, _) => ObjectChanged?.Invoke((InlineObject)sender!);
    }

    /// <summary>Raised when an object shown changes its size or look.</summary>
    public event Action<InlineObject>? ObjectChanged;

    public RichTextDocument Document => _document;

    // ---- The composition ----

    private readonly List<FormatRun> _runs = [];
    private ParagraphData? _composed;
    private char[] _composedText = [];
    private int _composedLength;
    private int _composedStart; // Where the composed paragraph starts, the same in the document and here.
    private int _added; // How much longer the text is than the document's.

    /// <summary>The paragraph the composition is in, or -1 while there is none.</summary>
    public int ComposedParagraph { get; private set; } = -1;

    /// <summary>How many of the document's paragraphs the composed one stands for.</summary>
    public int CoveredParagraphs { get; private set; } = 1;

    /// <summary>How many more paragraphs there are than in the document: none or fewer.</summary>
    public int AddedParagraphs => 1 - CoveredParagraphs;

    /// <summary>A number that increases when what is composed changes.</summary>
    public int CompositionVersion { get; private set; }

    /// <summary>The length of the text.</summary>
    public int Length => _document.LengthUntracked + _added;

    /// <summary>Shows a composition, read together with the document around it, or for null the document alone.</summary>
    public void Show(Composition? composition)
    {
        if (composition is not { } shown)
        {
            if (_composed is null)
                return;
            _composed = null;
            ComposedParagraph = -1;
            CoveredParagraphs = 1;
            _added = 0;
            CompositionVersion++;
            return;
        }

        CompositionVersion++;
        int end = shown.Start + shown.Replaced;
        int first = _document.GetParagraphOf(shown.Start), last = _document.GetParagraphOf(end);
        _composedStart = _document.GetParagraphStart(first);
        int before = shown.Start - _composedStart;
        int endLocal = end - _document.GetParagraphStart(last), lastLength = _document.GetParagraphLength(last);
        _composedLength = before + shown.Text.Length + lastLength - endLocal;
        if (_composedText.Length < _composedLength)
            _composedText = new char[Math.Max(_composedLength, _composedText.Length * 2)];
        _document.Span(_composedStart, before).CopyTo(_composedText);
        shown.Text.CopyTo(_composedText.AsSpan(before));
        _document.Span(end, lastLength - endLocal).CopyTo(_composedText.AsSpan(before + shown.Text.Length));

        ParagraphData firstData = _document.Paragraph(first), lastData = _document.Paragraph(last);
        _runs.Clear();
        firstData.CopyRuns(0, before, _runs);
        ParagraphData.AddMerged(_runs, new FormatRun(shown.Text.Length, shown.Format));
        lastData.CopyRuns(endLocal, lastLength, _runs);
        _composed = new ParagraphData(firstData.Format, lastData.Mark, _runs.Count);
        _composed.SetRuns(_runs);
        ComposedParagraph = first;
        CoveredParagraphs = last - first + 1;
        _added = shown.Text.Length - shown.Replaced;
    }

    /// <summary>The paragraph that shows one of the document's.</summary>
    public int ParagraphOfDocument(int paragraph) =>
        _composed is null || paragraph <= ComposedParagraph ? paragraph : Math.Max(ComposedParagraph, paragraph + AddedParagraphs);

    /// <summary>A paragraph's formats.</summary>
    public ParagraphData Paragraph(int paragraph) =>
        _composed is not null && paragraph == ComposedParagraph ? _composed : _document.Paragraph(DocumentParagraph(paragraph));

    private bool IsAfterComposed(int paragraph) => _composed is not null && paragraph > ComposedParagraph;

    private int DocumentParagraph(int paragraph) => IsAfterComposed(paragraph) ? paragraph - AddedParagraphs : paragraph;

    /// <summary>The text of a range, clamped to the text.</summary>
    public string GetText(int start, int length)
    {
        start = Math.Clamp(start, 0, Length);
        int end = start + Math.Clamp(length, 0, Length - start);
        if (_composed is null)
            return _document.GetText(start, end);
        var builder = new System.Text.StringBuilder(end - start);
        for (int p = ParagraphOf(start); start < end; p++)
        {
            ReadOnlySpan<char> text = ParagraphText(p)[(start - ParagraphStart(p))..];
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

    // ---- The text ----

    public override int ParagraphCount => _document.ParagraphCountUntracked + AddedParagraphs;

    public override int ParagraphStart(int paragraph) =>
        _document.GetParagraphStart(DocumentParagraph(paragraph)) + (IsAfterComposed(paragraph) ? _added : 0);

    public override ReadOnlySpan<char> ParagraphText(int paragraph) => _composed is not null && paragraph == ComposedParagraph
        ? _composedText.AsSpan(0, _composedLength)
        : _document.ParagraphSpan(DocumentParagraph(paragraph));

    public override int SeparatorLength(int paragraph) => paragraph < ParagraphCount - 1 ? 1 : 0;

    public override int ParagraphOf(int index)
    {
        if (_composed is null || index < _composedStart)
            return _document.GetParagraphOf(index);
        return index <= _composedStart + _composedLength ? ComposedParagraph : _document.GetParagraphOf(index - _added) + AddedParagraphs;
    }

    /// <summary>
    /// Whether an object stands at an index: a U+FFFC whose format carries one, read from the document, so that it is
    /// known before a layout. A U+FFFC in the text alone is a character like any other.
    /// </summary>
    protected override bool IsInlineObject(int index) => ObjectAt(index) is not null;

    /// <summary>The object at an index, or null for a character of the text and the text's end.</summary>
    public InlineObject? ObjectAt(int index)
    {
        if ((uint)index >= (uint)Length)
            return null;
        if (_composed is not null && index >= _composedStart)
        {
            int local = index - _composedStart;
            if (local < _composedLength)
                return _composedText[local] == InlineObject.Character ? _composed.FormatAt(local).Object : null;
            if (local == _composedLength)
                return null;
            index -= _added;
        }

        return _document.CharAt(index) == InlineObject.Character ? _document.GetFormatAt(index).Object : null;
    }

    /// <summary>The body text's style, as of the last <see cref="Prepare"/>.</summary>
    public TextStyle Body => _body;

    /// <summary>The body text's font, for text no run covers (an empty paragraph).</summary>
    public FontId BodyFont { get; private set; }

    /// <summary>The body text's size.</summary>
    public float BodySize => _body.Size > 0 ? _body.Size : 14;

    /// <summary>The number of styles resolved.</summary>
    public int StyleCount => _styles.Count;

    /// <summary>The style of an index a run carries.</summary>
    public StyleEntry Style(int index) => _styles[index];

    /// <summary>
    /// Takes the text system and the theme's text styles for the next layout. Returns true when they changed since the
    /// last call: every style is resolved again, and the caller lays every paragraph out again.
    /// </summary>
    public bool Prepare(ITextSystem textSystem, Theme theme)
    {
        TextStyle body = theme.Get(RichTextTokens.Text);
        bool changed = !ReferenceEquals(textSystem, _textSystem) || !body.Equals(_body);
        for (int level = 1; level <= 6; level++)
        {
            TextStyle heading = theme.Get(RichTextTokens.Heading(level));
            if (!heading.Equals(_headings[level - 1]))
            {
                _headings[level - 1] = heading;
                changed = true;
            }
        }

        if (!changed)
            return false;
        _textSystem = textSystem;
        _body = body;
        Clear();
        BodyFont = ResolveFont(null, body.Family, body.Weight == 0 ? 400 : body.Weight, body.Italic);
        return true;
    }

    /// <summary>Forgets every style (they are resolved again as paragraphs are laid out), and the objects watched.</summary>
    public void Clear()
    {
        _styles.Clear();
        _styleIndex.Clear();
        _fonts.Clear();
        foreach (InlineObject watched in _watched)
            watched.Changed -= _onObjectChanged;
        _watched.Clear();
    }

    public override ReadOnlySpan<StyleSpan> ParagraphStyles(int paragraph)
    {
        if (_textSystem is null)
            return default;
        ParagraphData data = Paragraph(paragraph);
        int heading = Math.Clamp(data.Format.HeadingLevel, 0, 6);
        int count = 0;
        int at = 0;
        foreach (FormatRun run in data.RunSpan)
        {
            int style = StyleOf(run.Format, heading);
            StyleEntry entry = _styles[style];
            if (run.Format.Object is { } obj)
            {
                Watch(obj);
                Size size = obj.Size;
                for (int i = 0; i < run.Length; i++)
                {
                    Add(ref count, StyleSpan.InlineObject(at + i, entry.Font, entry.Size, size.Width, size.Height, obj.Alignment,
                        obj.Alignment == InlineAlignment.Baseline ? obj.Baseline : float.NaN, style));
                }
            }
            else
            {
                Add(ref count, new StyleSpan(at, run.Length, entry.Font, entry.Size, style));
            }

            at += run.Length;
        }

        return new ReadOnlySpan<StyleSpan>(_spans, 0, count);
    }

    /// <summary>
    /// A paragraph's alignment, indents, spacing, line height and direction from its format. A list item is indented by
    /// a <see cref="RichTextTokens.ListIndent"/> for each level, its own included, and its marker is drawn in that
    /// indent, hanging before its first line. Ours: the indent and the marker's place, as word processors lay out a list.
    /// </summary>
    public override ParagraphOptions ParagraphOptions(int paragraph)
    {
        ParagraphFormat format = Paragraph(paragraph).Format;
        return new ParagraphOptions
        {
            Alignment = format.Alignment switch
            {
                ParagraphAlignment.Center => TextAlignment.Center,
                ParagraphAlignment.End => TextAlignment.End,
                ParagraphAlignment.Justify => TextAlignment.Justify,
                _ => TextAlignment.Start,
            },
            // Ours: a paragraph of no direction of its own is indented and aligned from the editor's start side, as an
            // HTML paragraph without dir is; its text is still ordered by its first strong character.
            Direction = format.Direction is TextDirection.LeftToRight or TextDirection.RightToLeft ? format.Direction : null,
            StartIndent = Math.Max(0, format.StartIndent) + ListIndent(format),
            EndIndent = Math.Max(0, format.EndIndent),
            SpaceBefore = Math.Max(0, format.SpaceBefore),
            SpaceAfter = Math.Max(0, format.SpaceAfter),
            LineHeight = LineHeight(format),
        };
    }

    /// <summary>The indent a list item's level gives it, where its marker is drawn.</summary>
    public static float ListIndent(ParagraphFormat format) =>
        format.List == ListKind.None ? 0 : (Math.Clamp(format.ListLevel, 0, 8) + 1) * RichTextTokens.ListIndent;

    /// <summary>The text style of a paragraph's text: its heading level's, or the body's.</summary>
    public TextStyle StyleOf(ParagraphFormat format)
    {
        int heading = Math.Clamp(format.HeadingLevel, 0, 6);
        return heading > 0 ? _headings[heading - 1] : _body;
    }

    private float LineHeight(ParagraphFormat format)
    {
        TextStyle style = StyleOf(format);
        float size = style.Size > 0 ? style.Size : 14;
        // The type ramp's line height (body 20 on 14), or where a style gives none, Ours: 4/3 of the size.
        float single = float.IsFinite(style.LineHeight) && style.LineHeight > 0 ? style.LineHeight : MathF.Round(size * 4 / 3);
        float multiple = float.IsFinite(format.LineSpacing) && format.LineSpacing > 0 ? format.LineSpacing : 1;
        return single * multiple;
    }

    /// <summary>The style an empty paragraph's line takes, and a list marker: its mark's.</summary>
    public StyleEntry MarkStyle(int paragraph)
    {
        ParagraphData data = Paragraph(paragraph);
        return _styles[StyleOf(data.Mark, Math.Clamp(data.Format.HeadingLevel, 0, 6))];
    }

    private void Add(ref int count, StyleSpan span)
    {
        if (count == _spans.Length)
            Array.Resize(ref _spans, count * 2);
        _spans[count++] = span;
    }

    private void Watch(InlineObject obj)
    {
        if (_watched.Add(obj))
            obj.Changed += _onObjectChanged;
    }

    private int StyleOf(CharacterFormat format, int heading)
    {
        var key = new StyleKey(format, heading);
        if (_styleIndex.TryGetValue(key, out int index))
            return index;
        TextStyle style = heading > 0 ? _headings[heading - 1] : _body;
        int weight = format.Bold ? Math.Max(700, style.Weight) : (style.Weight == 0 ? 400 : style.Weight);
        bool italic = format.Italic || style.Italic;
        float size = format.FontSize > 0 ? format.FontSize : (style.Size > 0 ? style.Size : 14);
        FontId font = ResolveFont(format.FontFamily, style.Family, weight, italic);
        FontMetrics metrics = _textSystem!.GetFontMetrics(font, size);
        index = _styles.Count;
        _styles.Add(new StyleEntry(format, font, size, metrics));
        _styleIndex.Add(key, index);
        return index;
    }

    private FontId ResolveFont(string? family, FontFamily? themeFamily, int weight, bool italic)
    {
        var key = new FontKey(family ?? (themeFamily is { Names.Count: > 0 } named ? named.Names[0] : null), weight, italic);
        if (_fonts.TryGetValue(key, out FontId font))
            return font;
        ITextSystem system = _textSystem!;
        if (family is not null)
        {
            system.TryResolveFont(new FontDescriptor(family, weight, italic), out font);
        }
        else
        {
            // As the core's text nodes resolve a theme's family: its first name the system has, else the interface font.
            system.TryResolveFont(new FontDescriptor(null, weight, italic), out font);
            foreach (string name in themeFamily?.Names ?? [])
            {
                if (system.TryResolveFont(new FontDescriptor(name, weight, italic), out FontId found))
                {
                    font = found;
                    break;
                }
            }
        }

        _fonts.Add(key, font);
        return font;
    }

    private readonly struct StyleKey(CharacterFormat format, int heading) : IEquatable<StyleKey>
    {
        private readonly CharacterFormat _format = format;
        private readonly int _heading = heading;

        public bool Equals(StyleKey other) => _heading == other._heading && _format.Equals(other._format);

        public override bool Equals(object? obj) => obj is StyleKey other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(_format, _heading);
    }

    private readonly struct FontKey(string? family, int weight, bool italic) : IEquatable<FontKey>
    {
        private readonly string? _family = family;
        private readonly int _weight = weight;
        private readonly bool _italic = italic;

        public bool Equals(FontKey other) => _family == other._family && _weight == other._weight && _italic == other._italic;

        public override bool Equals(object? obj) => obj is FontKey other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(_family, _weight, _italic);
    }
}

/// <summary>A style the layout carries by index: the format a run was laid out with, and its resolved font.</summary>
internal sealed class StyleEntry(CharacterFormat format, FontId font, float size, FontMetrics metrics)
{
    public CharacterFormat Format { get; } = format;

    public FontId Font { get; } = font;

    public float Size { get; } = size;

    public FontMetrics Metrics { get; } = metrics;
}
