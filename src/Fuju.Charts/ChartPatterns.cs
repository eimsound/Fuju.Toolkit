namespace Fuju.Charts;

/// <summary>
/// The patterns that tell fills apart in high contrast, where the slots from the fifth on repeat the colours of the
/// first four: stripes, stripes the other way, a grid and dots, over the surface, inside an outline of the colour.
/// </summary>
internal static class ChartPatterns
{
    private const int Tile = 6; // Logical pixels, so that a legend's 10 px swatch shows more than one repeat.
    private const int Pixels = 24; // Per tile: four to a logical pixel.
    private const int FirstSlot = 5;

    private static readonly Rect s_source = new(0, 0, Pixels, Pixels);
    private static readonly Dictionary<(int Slot, Color Color), Bitmap> s_tiles = [];

    /// <summary>Whether a slot's fills carry a pattern in a theme.</summary>
    public static bool Applies(Theme theme, int slot) => theme.Variant == ThemeVariant.HighContrast && slot >= FirstSlot;

    /// <summary>The brush of a slot's pattern in a colour, transparent between its lines.</summary>
    public static PaintBrush Brush(int slot, Color color, float opacity = 1)
    {
        if (!s_tiles.TryGetValue((slot, color), out Bitmap? tile))
            s_tiles[(slot, color)] = tile = Make(slot, color);
        const float scale = (float)Tile / Pixels;
        return PaintBrush.Pattern(tile, s_source, new AffineTransform(scale, 0, 0, scale, 0, 0), opacity);
    }

    private static Bitmap Make(int slot, Color color)
    {
        byte[] pixels = new byte[Pixels * Pixels * 4];
        for (int y = 0; y < Pixels; y++)
        {
            for (int x = 0; x < Pixels; x++)
            {
                if (!Covers(slot, x + 0.5f, y + 0.5f))
                    continue;
                int at = ((y * Pixels) + x) * 4;
                pixels[at] = Channel(color.R);
                pixels[at + 1] = Channel(color.G);
                pixels[at + 2] = Channel(color.B);
                pixels[at + 3] = Channel(color.A);
            }
        }

        return Bitmap.FromStraightRgba(Pixels, Pixels, pixels);
    }

    private static byte Channel(float value) => (byte)MathF.Round(Math.Clamp(value, 0, 1) * 255);

    private static bool Covers(int slot, float x, float y)
    {
        const float half = Pixels / 2f;
        switch (slot)
        {
            case 5:
                return (x + y) % Pixels < Pixels * 0.45f;
            case 6:
                return (x - y + Pixels) % Pixels < Pixels * 0.45f;
            case 7:
                return x < Pixels * 0.25f || y < Pixels * 0.25f;
            default:
                float dx = x - half, dy = y - half;
                return (dx * dx) + (dy * dy) < Pixels * Pixels * 0.1f;
        }
    }
}
