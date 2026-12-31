using System.Numerics;

namespace Fuju.Maps;

/// <summary>
/// Shapes one line of label text: the seam between labels and a text system, so that labels are laid out the same with
/// Fuju's text system and with a fixed-advance one in tests.
/// </summary>
internal interface ISymbolShaper
{
    /// <summary>Shapes a line, adding its glyphs to <paramref name="output"/> (x from the line's start, y down from its baseline); returns its advance.</summary>
    float ShapeLine(ReadOnlySpan<char> text, string[] fonts, float size, List<ShapedGlyph> output);

    /// <summary>The ascent and descent of the fonts at a size, positive.</summary>
    (float Ascent, float Descent) Metrics(string[] fonts, float size);

    /// <summary>Appends a glyph's outline to <paramref name="path"/>, its pen position on the baseline taken where <paramref name="place"/> takes the origin; false when the glyph has none (a halo is then not drawn).</summary>
    bool AppendOutline(in ShapedGlyph glyph, float size, PathBuilder path, in Matrix3x2 place) => false;
}

/// <summary>A line of a shaped label: its glyphs, and where its start and baseline are relative to the label's anchor.</summary>
internal readonly struct LabelLine(ShapedGlyph[] glyphs, float x, float baseline, float width)
{
    public ShapedGlyph[] Glyphs { get; } = glyphs;

    public float X { get; } = x;

    public float Baseline { get; } = baseline;

    public float Width { get; } = width;
}

/// <summary>
/// A label's text laid out about its anchor at the size it was shaped at (<see cref="Size"/>): its lines and its box, in
/// pixels, before the text-size of the frame scales it.
/// </summary>
internal sealed class ShapedLabel(LabelLine[] lines, float size, float left, float top, float right, float bottom)
{
    public LabelLine[] Lines { get; } = lines;

    public float Size { get; } = size;

    public float Left { get; } = left;

    public float Top { get; } = top;

    public float Right { get; } = right;

    public float Bottom { get; } = bottom;

    public float Width => Right - Left;

    private RetainedPath? _halo;
    private bool _haloBuilt;

    /// <summary>
    /// The outlines of the label's glyphs, built once on first use, relative to the anchor at the size it was shaped at:
    /// what a halo strokes (<c>text-halo-width</c>). Null when the text system gives no outlines.
    /// </summary>
    public RetainedPath? Halo(ISymbolShaper shaper)
    {
        if (_haloBuilt)
            return _halo;
        _haloBuilt = true;
        PathBuilder path = new();
        bool all = true;
        foreach (LabelLine line in Lines)
        {
            foreach (ShapedGlyph glyph in line.Glyphs)
                all &= shaper.AppendOutline(glyph, Size, path, Matrix3x2.CreateTranslation(line.X + glyph.X, line.Baseline + glyph.Y));
        }

        if (all)
            _halo = new RetainedPath(path);
        return _halo;
    }
}

/// <summary>
/// Lays a label's text out about its anchor, after maplibre-gl-js v6.22.0 src/symbol/shaping.ts: lines at most
/// <c>text-max-width</c> ems wide for point labels (one line along lines), each line justified in the block, the block
/// aligned on the anchor by <c>text-anchor</c> (getAnchorAlignment) and moved by <c>text-offset</c> ems, a line every
/// <c>text-line-height</c> ems.
/// </summary>
/// <remarks>
/// Lines break at spaces, greedily, where shaping.ts determineLineBreaks balances the lines' lengths and breaks after
/// some punctuation and between ideographs too; vertical writing and <c>text-variable-anchor</c> are not supported.
/// </remarks>
internal static class SymbolShaping
{
    public static readonly float[] HorizontalAlign = [0.5f, 0, 1, 0.5f, 0.5f, 0, 1, 0, 1];
    public static readonly float[] VerticalAlign = [0.5f, 0.5f, 0.5f, 0, 1, 0, 0, 1, 1];

    /// <param name="shaper">Shapes each line.</param>
    /// <param name="text">The text, after text-transform.</param>
    /// <param name="fonts">text-font.</param>
    /// <param name="size">The text-size to shape at, in pixels.</param>
    /// <param name="maxWidth">The longest a line may be, in pixels; infinite for one line.</param>
    /// <param name="lineHeight">text-line-height, in ems.</param>
    /// <param name="letterSpacing">text-letter-spacing, in ems.</param>
    /// <param name="justify">0 auto, 1 left, 2 centre, 3 right.</param>
    /// <param name="anchor">The text-anchor's index in <see cref="SymbolStyleLayer.Anchors"/>.</param>
    /// <param name="offsetX">text-offset's x, in ems.</param>
    /// <param name="offsetY">text-offset's y, in ems.</param>
    public static ShapedLabel? Shape(ISymbolShaper shaper, string text, string[] fonts, float size, float maxWidth,
        float lineHeight, float letterSpacing, int justify, int anchor, float offsetX, float offsetY)
    {
        text = text.Trim();
        if (text.Length == 0 || !(size > 0))
            return null;
        List<ShapedGlyph> glyphs = [];
        List<(ShapedGlyph[] Glyphs, float Width)> lines = [];
        foreach (string paragraph in text.Split('\n'))
            BreakParagraph(shaper, paragraph.Trim(), fonts, size, maxWidth, letterSpacing * size, glyphs, lines);
        if (lines.Count == 0)
            return null;

        (float ascent, float descent) = shaper.Metrics(fonts, size);
        float step = lineHeight * size;
        float blockWidth = 0;
        foreach ((_, float width) in lines)
            blockWidth = MathF.Max(blockWidth, width);
        float blockHeight = step * lines.Count;
        float hAlign = HorizontalAlign[anchor], vAlign = VerticalAlign[anchor];

        // shaping.ts: auto justification follows the anchor's side.
        float justifyAt = justify switch { 1 => 0, 2 => 0.5f, 3 => 1, _ => hAlign };
        float left = (-blockWidth * hAlign) + (offsetX * size);
        float top = (-blockHeight * vAlign) + (offsetY * size);

        // Each line's glyphs sit centred on its line box: the baseline below the box's middle by half the ink height.
        float baselineInLine = (step / 2) + ((ascent - descent) / 2);
        LabelLine[] result = new LabelLine[lines.Count];
        for (int i = 0; i < lines.Count; i++)
        {
            (ShapedGlyph[] g, float width) = lines[i];
            result[i] = new LabelLine(g, left + ((blockWidth - width) * justifyAt), top + (step * i) + baselineInLine, width);
        }

        return new ShapedLabel(result, size, left, top, left + blockWidth, top + blockHeight);
    }

    private static void BreakParagraph(ISymbolShaper shaper, string paragraph, string[] fonts, float size, float maxWidth, float spacing,
        List<ShapedGlyph> scratch, List<(ShapedGlyph[], float)> lines)
    {
        if (paragraph.Length == 0)
            return;
        int start = 0;
        while (start < paragraph.Length)
        {
            int end = paragraph.Length;
            float width = Measure(shaper, paragraph.AsSpan(start, end - start), fonts, size, spacing, scratch);
            while (width > maxWidth)
            {
                int space = paragraph.LastIndexOf(' ', end - 1, end - start);
                if (space <= start)
                    break; // A single word longer than the line stays whole.
                end = space;
                width = Measure(shaper, paragraph.AsSpan(start, end - start), fonts, size, spacing, scratch);
            }

            lines.Add((scratch.ToArray(), width));
            start = end;
            while (start < paragraph.Length && paragraph[start] == ' ')
                start++;
        }
    }

    private static float Measure(ISymbolShaper shaper, ReadOnlySpan<char> text, string[] fonts, float size, float spacing, List<ShapedGlyph> output)
    {
        output.Clear();
        float width = shaper.ShapeLine(text, fonts, size, output);
        if (spacing != 0 && output.Count > 0)
        {
            for (int i = 0; i < output.Count; i++)
            {
                ShapedGlyph g = output[i];
                g.X += spacing * i;
                output[i] = g;
            }

            width += spacing * (output.Count - 1);
        }

        return width;
    }

    /// <summary>text-transform (v8.json layout_symbol): none, uppercase, lowercase, in the invariant culture.</summary>
    public static string Transform(string text, int transform) => transform switch
    {
        1 => text.ToUpperInvariant(),
        2 => text.ToLowerInvariant(),
        _ => text,
    };
}

/// <summary>
/// Shapes label text with Fuju's text system. A font name of the style (<c>text-font</c>, as "Noto Sans Bold") is read as a
/// family and a style name (<see cref="FontDescriptor.FromStyleName"/>); the first name the system has is used, else the
/// interface font at the weight and slant the last name's style gives.
/// </summary>
internal sealed class TextSystemShaper(ITextSystem system) : ISymbolShaper
{
    private static readonly string[] s_styleWords =
    [
        "thin", "hairline", "extralight", "ultralight", "light", "semilight", "regular", "normal", "book", "roman", "medium",
        "semibold", "demibold", "bold", "extrabold", "ultrabold", "black", "heavy", "extrablack", "italic", "oblique",
        "condensed", "semicondensed", "extracondensed", "ultracondensed", "expanded", "semiexpanded", "extraexpanded",
        "ultraexpanded", "narrow", "wide", "extended", "extra", "ultra", "semi", "demi",
    ];

    private readonly Dictionary<string, FontId> _fonts = new(StringComparer.Ordinal);
    private readonly GlyphBuffer _buffer = new(64);

    public float ShapeLine(ReadOnlySpan<char> text, string[] fonts, float size, List<ShapedGlyph> output)
    {
        FontId font = Resolve(fonts);
        _buffer.Clear();
        system.ShapeRun(text, new ShapingRun(0, text.Length, font, size, 0, null), _buffer);
        foreach (ShapedGlyph glyph in _buffer.Glyphs)
            output.Add(glyph);
        return _buffer.RunCount > 0 ? _buffer.RunWidths[0] : 0;
    }

    public (float Ascent, float Descent) Metrics(string[] fonts, float size)
    {
        FontMetrics metrics = system.GetFontMetrics(Resolve(fonts), size);
        return (metrics.Ascent, metrics.Descent);
    }

    public bool AppendOutline(in ShapedGlyph glyph, float size, PathBuilder path, in Matrix3x2 place) =>
        system.AppendGlyphOutline(glyph.Font, glyph.Glyph, size, path, place);

    private FontId Resolve(string[] fonts)
    {
        string key = string.Join('\n', fonts);
        if (_fonts.TryGetValue(key, out FontId id))
            return id;
        string? lastStyle = null;
        bool found = false;
        foreach (string name in fonts)
        {
            (string family, string? style) = Split(name);
            lastStyle = style;
            if (FontResolution.TryResolveFont(system, FontDescriptor.FromStyleName(family, style), out id))
            {
                found = true;
                break;
            }
        }

        if (!found)
        {
            // The interface font, at the weight and slant the names ask for.
            FontResolution.TryResolveFont(system, FontDescriptor.FromStyleName(null, lastStyle), out id);
        }

        _fonts[key] = id;
        return id;
    }

    /// <summary>Splits "Open Sans Semibold Italic" into the family "Open Sans" and the style "Semibold Italic".</summary>
    internal static (string Family, string? Style) Split(string name)
    {
        string[] words = name.Split(' ', StringSplitOptions.RemoveEmptyEntries);
        int first = words.Length;
        while (first > 1 && Array.IndexOf(s_styleWords, words[first - 1].ToLowerInvariant()) >= 0)
            first--;
        string family = string.Join(' ', words, 0, first);
        return (family, first < words.Length ? string.Join(' ', words, first, words.Length - first) : null);
    }
}
