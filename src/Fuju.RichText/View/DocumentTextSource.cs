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

    public override int ParagraphCount => _document.ParagraphCountUntracked;

    public override int ParagraphStart(int paragraph) => _document.GetParagraphStart(paragraph);

    public override ReadOnlySpan<char> ParagraphText(int paragraph) => _document.ParagraphSpan(paragraph);

    public override int SeparatorLength(int paragraph) => paragraph < _document.ParagraphCountUntracked - 1 ? 1 : 0;

    public override int ParagraphOf(int index) => _document.GetParagraphOf(index);

    /// <summary>
    /// Whether an object stands at an index: a U+FFFC whose format carries one, read from the document, so that it is
    /// known before a layout. A U+FFFC in the text alone is a character like any other.
    /// </summary>
    protected override bool IsInlineObject(int index) => ObjectAt(index) is not null;

    /// <summary>The object at an index, or null for a character of the text and the text's end.</summary>
    public InlineObject? ObjectAt(int index) =>
        (uint)index < (uint)_document.LengthUntracked && _document.CharAt(index) == InlineObject.Character
            ? _document.GetFormatAt(index).Object
            : null;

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
        ParagraphData data = _document.Paragraph(paragraph);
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
        ParagraphFormat format = _document.Paragraph(paragraph).Format;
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
        ParagraphData data = _document.Paragraph(paragraph);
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
