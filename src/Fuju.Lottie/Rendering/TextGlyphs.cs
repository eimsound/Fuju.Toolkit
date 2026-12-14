using System.Text;
using Fuju.Lottie.Model;

namespace Fuju.Lottie.Rendering;

/// <summary>
/// A text layer's fonts resolved, and the glyphs the file draws with shapes (<c>chars</c>) found for them, so that text
/// in such a font becomes paths. Text in a font whose glyphs the file does not carry is drawn with a system font.
/// </summary>
internal sealed class TextGlyphs
{
    private readonly Dictionary<long, (ShapeNode[] Program, float Width)> _glyphs = [];

    /// <summary>Each document's font, or null when the file names one it does not describe.</summary>
    public FontModel?[] Fonts { get; private init; } = [];

    /// <summary>Each document's font's place among the composition's fonts, or -1.</summary>
    public int[] FontSlots { get; private init; } = [];

    public static TextGlyphs Compile(CompositionModel model, TextModel text)
    {
        FontModel?[] fonts = new FontModel?[text.Documents.Length];
        int[] slots = new int[text.Documents.Length];
        for (int d = 0; d < text.Documents.Length; d++)
        {
            slots[d] = Array.FindIndex(model.Fonts, f => f.Name == text.Documents[d].Font);
            fonts[d] = slots[d] >= 0 ? model.Fonts[slots[d]] : null;
        }

        TextGlyphs glyphs = new() { Fonts = fonts, FontSlots = slots };
        foreach (GlyphModel glyph in model.Glyphs)
        {
            if (glyph.IsPrecomposition || Rune.DecodeFromUtf16(glyph.Character, out Rune rune, out int used) != System.Buffers.OperationStatus.Done
                || used != glyph.Character.Length)
                continue;
            for (int f = 0; f < model.Fonts.Length; f++)
            {
                FontModel font = model.Fonts[f];
                if (font.Family == glyph.Family && (glyph.Style.Length == 0 || font.Style == glyph.Style))
                    glyphs._glyphs.TryAdd(Key(f, rune.Value), (ShapeProgram.Compile(glyph.Shapes), glyph.Width));
            }
        }

        return glyphs;
    }

    private static long Key(int font, int codePoint) => ((long)font << 32) | (uint)codePoint;

    /// <summary>Whether the file draws the glyphs of a font itself.</summary>
    public bool HasGlyphs(int fontSlot)
    {
        if (fontSlot < 0)
            return false;
        foreach (long key in _glyphs.Keys)
        {
            if ((int)(key >> 32) == fontSlot)
                return true;
        }

        return false;
    }

    public bool TryGet(int fontSlot, Rune rune, out ShapeNode[] program, out float width)
    {
        if (_glyphs.TryGetValue(Key(fontSlot, rune.Value), out (ShapeNode[] Program, float Width) glyph))
        {
            program = glyph.Program;
            width = glyph.Width;
            return true;
        }

        program = [];
        width = 0;
        return false;
    }
}
