using Fuju.Typography;

namespace Fuju.RichText;

/// <summary>Painting: highlights, the selection, text in each run's colour, decorations, list markers and objects.</summary>
public sealed partial class RichTextNode
{
    private readonly GlyphBuffer _markerGlyphs = new(8);
    private readonly Dictionary<MarkerKey, ShapedMarker> _markers = [];
    private int[] _numbers = [];
    private int _numbersVersion = -1;
    private ITextSystem? _paintTextSystem;

    /// <inheritdoc/>
    protected override void PaintContent(PaintContext context)
    {
        if (_layout.ParagraphCount == 0 || _layout.ParagraphCount != _source.ParagraphCount)
            return;
        Theme theme = context.Theme;
        Point origin = Origin;
        int first = _layout.ParagraphAtY(_top);
        int last = _layout.ParagraphAtY(_top + _viewport.Height);
        int start = _layout.ParagraphStart(first);
        int end = last + 1 < _layout.ParagraphCount ? _layout.ParagraphStart(last + 1) : _source.Length;

        PaintRuns(context, origin, first, last, decorations: false, theme);
        int selectionStart = Math.Min(ShownAnchor, ShownCaret.Index), selectionEnd = Math.Max(ShownAnchor, ShownCaret.Index);
        if (ShowsSelection)
        {
            int s = Math.Max(selectionStart, start), e = Math.Min(selectionEnd, end);
            if (s <= e)
                _layout.PaintSelectionBackground(context, origin, s, e, theme.Get(RichTextTokens.Selection), _top);
        }

        PaintText(context, origin, first, last, theme);
        PaintRuns(context, origin, first, last, decorations: true, theme);
        PaintMarkers(context, origin, first, last, theme);
        PaintObjects(context, origin, first, last);
        if (ShowsSelection)
            _layout.PaintSelectedText(context, origin, selectionStart, selectionEnd, theme.Get(RichTextTokens.SelectedText), _top);
        if (_composing)
        {
            _layout.PaintComposition(context, origin, SelectionStartUntracked, _composed.Length, _clauses,
                theme.Get(RichTextTokens.Foreground), _top);
        }
    }

    /// <summary>Whether a selection shows: while composing, the input method's own.</summary>
    private bool ShowsSelection => ShownAnchor != ShownCaret.Index;

    private int SelectionStartUntracked => Math.Min(_anchor, _caret.Index);

    private int SelectionEndUntracked => Math.Max(_anchor, _caret.Index);

    /// <summary>The text of each paragraph in view, a call for each stretch of one colour.</summary>
    private void PaintText(PaintContext context, Point origin, int first, int last, Theme theme)
    {
        Color text = theme.Get(RichTextTokens.Foreground);
        Color link = theme.Get(RichTextTokens.Link);
        bool highContrast = theme.Variant == ThemeVariant.HighContrast;
        for (int p = first; p <= last; p++)
        {
            int at = _layout.ParagraphStart(p);
            int groupStart = at;
            Color group = default;
            bool open = false;
            foreach (FormatRun run in _source.Paragraph(p).RunSpan)
            {
                Color color = ColorOf(run.Format, text, link, highContrast);
                if (open && color != group)
                {
                    _layout.Paint(context, origin, group, groupStart, at, _top);
                    groupStart = at;
                }

                group = color;
                open = true;
                at += run.Length;
            }

            if (open)
                _layout.Paint(context, origin, group, groupStart, at, _top);
        }
    }

    /// <summary>
    /// A run's colour: its own, else a link's, else the theme's text colour. In high contrast the system's colours
    /// only, as Fluent's text controls show (a run's own colour would not keep the contrast the user chose).
    /// </summary>
    private static Color ColorOf(CharacterFormat format, Color text, Color link, bool highContrast)
    {
        if (format.Link is not null)
            return highContrast || format.Foreground is not { } own ? link : own;
        return !highContrast && format.Foreground is { } color ? color : text;
    }

    /// <summary>For each visual run in view: its highlight behind the text, or its underline and strikethrough over it.</summary>
    private void PaintRuns(PaintContext context, Point origin, int first, int last, bool decorations, Theme theme)
    {
        Color text = theme.Get(RichTextTokens.Foreground);
        Color link = theme.Get(RichTextTokens.Link);
        bool highContrast = theme.Variant == ThemeVariant.HighContrast;
        int styles = _source.StyleCount;
        for (int p = first; p <= last; p++)
        {
            ParagraphLayout paragraph = _layout.Paragraph(p);
            float paragraphTop = origin.Y + (float)(_layout.ParagraphTop(p) - _top);
            foreach (ref readonly LayoutLine line in paragraph.Lines)
            {
                float left = origin.X + _layout.LineLeft(paragraph, line);
                foreach (ref readonly VisualRun run in paragraph.RunsOf(line))
                {
                    if (run.IsEllipsis || run.Style >= styles || run.Width <= 0)
                        continue;
                    StyleEntry style = _source.Style(run.Style);
                    CharacterFormat format = style.Format;
                    float x = left + run.X;
                    if (!decorations)
                    {
                        if (format.Background is { } background && !highContrast && !run.IsObject)
                            context.FillRect(new Rect(x, paragraphTop + line.Top, run.Width, line.Height), background);
                        continue;
                    }

                    if (run.IsObject || !(format.Underline || format.Strikethrough || format.Link is not null))
                        continue;
                    Color color = ColorOf(format, text, link, highContrast);
                    FontMetrics metrics = style.Metrics;
                    float baseline = paragraphTop + line.Baseline;
                    // Ours where a font gives no metrics: a line a fifteenth of the size thick, a tenth below the
                    // baseline, or for a strikethrough, three tenths above it.
                    float thickness = MathF.Max(1, metrics.UnderlineThickness > 0 ? metrics.UnderlineThickness : style.Size / 15);
                    // Ours: a link is underlined, as browsers and word processors show one.
                    if (format.Underline || format.Link is not null)
                    {
                        float offset = metrics.UnderlineOffset > 0 ? metrics.UnderlineOffset : style.Size / 10;
                        context.DrawUnderline(x, baseline + offset - (thickness / 2), run.Width, thickness, color);
                    }

                    if (format.Strikethrough)
                    {
                        float strike = MathF.Max(1, metrics.StrikethroughThickness > 0 ? metrics.StrikethroughThickness : thickness);
                        float offset = metrics.StrikethroughOffset > 0 ? metrics.StrikethroughOffset : style.Size * 0.3f;
                        context.DrawUnderline(x, baseline - offset - (strike / 2), run.Width, strike, color);
                    }
                }
            }
        }
    }

    /// <summary>The inline objects in view, each in the box the layout gave it.</summary>
    private void PaintObjects(PaintContext context, Point origin, int first, int last)
    {
        for (int p = first; p <= last; p++)
        {
            int at = _layout.ParagraphStart(p);
            foreach (FormatRun run in _source.Paragraph(p).RunSpan)
            {
                if (run.Format.Object is { } obj)
                {
                    for (int i = 0; i < run.Length; i++)
                    {
                        if (_layout.TryGetObjectRect(at + i, out Rect box, _top))
                            obj.Paint(context, new Rect(box.X + origin.X, box.Y + origin.Y, box.Width, box.Height));
                    }
                }

                at += run.Length;
            }
        }
    }

    // ---- List markers ----

    /// <summary>
    /// Each list item's marker in view, in the last <see cref="RichTextTokens.ListIndent"/> of its start indent, on its
    /// first line's baseline: a bullet (WinUI's <c>MarkerType.Bullet</c>, U+2022) or its number and a period
    /// (<c>MarkerType.Arabic</c> with <c>MarkerStyle.Period</c>,
    /// https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.ui.text.markertype). Ours: deeper
    /// levels' bullets are U+25E6 and U+25AA, as browsers' <c>circle</c> and <c>square</c>.
    /// </summary>
    private void PaintMarkers(PaintContext context, Point origin, int first, int last, Theme theme)
    {
        if (_paintTextSystem is not { } system)
            return;
        EnsureNumbers();
        Color color = theme.Get(RichTextTokens.ListMarker);
        for (int p = first; p <= last; p++)
        {
            ParagraphFormat format = _source.Paragraph(p).Format;
            if (format.List == ListKind.None)
                continue;
            ParagraphLayout paragraph = _layout.Paragraph(p);
            if (paragraph.LineCount == 0)
                continue;
            string marker = format.List == ListKind.Numbered
                ? NumberMarker(_numbers[p])
                : (Math.Clamp(format.ListLevel, 0, 8) % 3) switch { 0 => "•", 1 => "◦", _ => "▪" };
            StyleEntry style = MarkerStyle(p);
            ShapedMarker shaped = Shape(system, marker, style);
            ref readonly LayoutLine line = ref paragraph.LineAt(0);
            float baseline = origin.Y + (float)(_layout.ParagraphTop(p) - _top) + line.Baseline;
            float indent = Math.Max(0, format.StartIndent) + DocumentTextSource.ListIndent(format) - RichTextTokens.ListIndent;
            bool rtl = format.Direction switch
            {
                TextDirection.RightToLeft => true,
                TextDirection.LeftToRight => false,
                _ => _rtl,
            };
            float x = rtl
                ? origin.X + _layout.AlignWidth - indent - shaped.Width
                : origin.X + indent;
            context.DrawGlyphs(shaped.Glyphs, new Point(x, baseline), style.Size, color);
        }
    }

    private StyleEntry MarkerStyle(int paragraph)
    {
        ParagraphLayout laid = _layout.Paragraph(paragraph);
        if (laid.LineCount > 0)
        {
            foreach (ref readonly VisualRun run in laid.RunsOf(laid.LineAt(0)))
            {
                if (!run.IsObject && run.Style < _source.StyleCount)
                    return _source.Style(run.Style);
            }
        }

        return _source.MarkStyle(paragraph);
    }

    private ShapedMarker Shape(ITextSystem system, string text, StyleEntry style)
    {
        var key = new MarkerKey(text, style.Font, style.Size);
        if (_markers.TryGetValue(key, out ShapedMarker? shaped))
            return shaped;
        _markerGlyphs.Clear();
        system.ShapeRun(text, new ShapingRun(0, text.Length, style.Font, style.Size, 0), _markerGlyphs);
        float width = 0;
        foreach (float w in _markerGlyphs.RunWidths)
            width += w;
        shaped = new ShapedMarker(_markerGlyphs.Glyphs.ToArray(), width);
        _markers.Add(key, shaped);
        return shaped;
    }

    private static readonly string?[] s_numbers = new string?[1000];

    private static string NumberMarker(int number) =>
        number < s_numbers.Length ? s_numbers[number] ??= Format(number) : Format(number);

    private static string Format(int number) => number.ToString(System.Globalization.CultureInfo.InvariantCulture) + ".";

    /// <summary>
    /// Each numbered item's number: one more than the item before it at its level, counting from 1 after a paragraph
    /// that is not an item of the list or a shallower item. Worked out again after each change.
    /// </summary>
    private void EnsureNumbers()
    {
        int version = _document.VersionUntracked + _source.CompositionVersion; // Each only grows.
        if (version == _numbersVersion && _numbers.Length >= _source.ParagraphCount)
            return;
        _numbersVersion = version;
        int count = _source.ParagraphCount;
        if (_numbers.Length < count)
            _numbers = new int[Math.Max(count, _numbers.Length * 2)];
        Span<int> levels = stackalloc int[9];
        levels.Clear();
        for (int p = 0; p < count; p++)
        {
            ParagraphFormat format = _source.Paragraph(p).Format;
            if (format.List == ListKind.None)
            {
                levels.Clear();
                _numbers[p] = 0;
                continue;
            }

            int level = Math.Clamp(format.ListLevel, 0, 8);
            for (int deeper = level + 1; deeper < levels.Length; deeper++)
                levels[deeper] = 0;
            if (format.List == ListKind.Numbered)
                _numbers[p] = ++levels[level];
            else
                levels[level] = 0;
        }
    }

    private readonly struct MarkerKey(string text, FontId font, float size) : IEquatable<MarkerKey>
    {
        private readonly string _text = text;
        private readonly FontId _font = font;
        private readonly float _size = size;

        public bool Equals(MarkerKey other) => _text == other._text && _font == other._font && _size == other._size;

        public override bool Equals(object? obj) => obj is MarkerKey other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(_text, _font, _size);
    }

    private sealed class ShapedMarker(ShapedGlyph[] glyphs, float width)
    {
        public ShapedGlyph[] Glyphs { get; } = glyphs;

        public float Width { get; } = width;
    }
}
