using System.Text.Json;

namespace Fuju.Maps;

public sealed partial class MapStyle
{
    private readonly Dictionary<string, string> _spriteUrls = new(StringComparer.Ordinal);
    private readonly Dictionary<string, Dictionary<string, SpriteCell>> _sheets = new(StringComparer.Ordinal);
    private readonly Dictionary<string, SpriteCell> _images = new(StringComparer.Ordinal);

    /// <summary>
    /// The style's sprite IDs and base URLs. A single URL has ID <c>default</c>. The application fetches the
    /// matching index and image, for instance <c>sprite@2x.json</c> and <c>sprite@2x.png</c>.
    /// </summary>
    public IReadOnlyDictionary<string, string> SpriteUrls => _spriteUrls;

    internal event Action? SpritesChanged;

    internal SpriteCell? Image(string name) =>
        _images.TryGetValue(name, out SpriteCell? cell) && !cell.Bitmap.IsDisposed ? cell : null;

    // MapLibre style spec, Sprite: a base URL or an array of { id, url } entries. The default sheet
    // contributes unqualified names. Other sheets contribute names of the form id:name.
    private void ReadSpriteUrls(JsonValue value)
    {
        if (value.Kind == JsonKind.String && value.String.Length > 0)
        {
            _spriteUrls.Add("default", value.String);
            return;
        }
        if (value.Kind != JsonKind.Array)
        {
            _diagnostics.Add(new StyleDiagnostic("sprite", "Expected a sprite URL or an array of IDs and URLs."));
            return;
        }

        for (int i = 0; i < value.Count; i++)
        {
            JsonValue sheet = value[i];
            if (sheet.GetString("id") is not { Length: > 0 } id || sheet.GetString("url") is not { Length: > 0 } url ||
                !_spriteUrls.TryAdd(id, url))
                _diagnostics.Add(new StyleDiagnostic($"sprite[{i}]", "Each sprite needs a distinct ID and a URL."));
        }
    }

    /// <summary>
    /// Supplies or replaces the icons and patterns from a MapLibre sprite sheet. Maps using the style rebuild
    /// their drawing data from the tiles they already have. Call this on their UI thread.
    /// </summary>
    /// <param name="indexJson">The UTF-8 JSON index. Coordinates and sizes are in bitmap pixels.</param>
    /// <param name="image">The matching decoded sheet. Keep it alive and unchanged while the style uses it.</param>
    /// <param name="id">The sheet's ID. Local sheets need no entry in <see cref="SpriteUrls"/>.</param>
    /// <returns>False for an invalid index or an entry outside the bitmap. The previous sheet then stays in use.</returns>
    public bool ApplySprite(ReadOnlySpan<byte> indexJson, Bitmap image, string id = "default")
    {
        ArgumentNullException.ThrowIfNull(image);
        ArgumentException.ThrowIfNullOrEmpty(id);
        ObjectDisposedException.ThrowIf(image.IsDisposed, image);
        JsonValue index;
        try
        {
            index = JsonValue.Parse(indexJson);
        }
        catch (JsonException)
        {
            return false;
        }
        if (index.Kind != JsonKind.Object)
            return false;

        var sheet = new Dictionary<string, SpriteCell>(StringComparer.Ordinal);
        foreach ((string name, JsonValue entry) in index.Members)
        {
            if (name.Length == 0 || entry.Kind != JsonKind.Object ||
                !Pixel(entry, "x", 0, image.Width, out int x) || !Pixel(entry, "y", 0, image.Height, out int y) ||
                !Pixel(entry, "width", 1, image.Width - x, out int width) || !Pixel(entry, "height", 1, image.Height - y, out int height))
                return false;
            if (entry.Get("pixelRatio") is { Kind: not JsonKind.Number } || entry.Get("sdf") is { Kind: not JsonKind.Boolean })
                return false;
            double ratio = entry.GetNumber("pixelRatio") ?? 1;
            if (ratio <= 0 || !float.IsFinite((float)ratio) || !float.IsFinite((float)(Math.Max(width, height) / ratio)))
                return false;
            string key = id == "default" ? name : id + ":" + name;
            if (!sheet.TryAdd(key, new SpriteCell(image, new Rect(x, y, width, height), (float)ratio, entry.Get("sdf")?.Boolean == true)))
                return false;
        }

        _sheets[id] = sheet;
        _images.Clear();
        foreach (Dictionary<string, SpriteCell> cells in _sheets.Values)
        {
            foreach ((string key, SpriteCell cell) in cells)
                _images[key] = cell;
        }
        SpritesChanged?.Invoke();
        return true;
    }

    private static bool Pixel(JsonValue entry, string field, int minimum, int maximum, out int result)
    {
        double value = entry.GetNumber(field) ?? -1;
        result = (int)value;
        return value == result && result >= minimum && result <= maximum;
    }
}

/// <summary>One image in the bitmap. The index is in physical pixels, layout uses logical pixels.</summary>
internal sealed class SpriteCell(Bitmap bitmap, Rect source, float pixelRatio, bool sdf)
{
    public Bitmap Bitmap { get; } = bitmap;
    public Rect Source { get; } = source;
    public float PixelRatio { get; } = pixelRatio;
    public bool Sdf { get; } = sdf;
    public float Width => Source.Width / PixelRatio;
    public float Height => Source.Height / PixelRatio;

    private Bitmap? _mask;

    // maplibre-gl-js v6.22.0 symbol_sdf.fragment.glsl. Fuju samples images, so resolve coverage at
    // the sprite's native resolution once and let the image sampler scale it for each occurrence.
    public Bitmap Mask()
    {
        if (_mask is not null)
            return _mask;
        int width = (int)Source.Width, height = (int)Source.Height;
        byte[] rgba = new byte[width * height * 4];
        ReadOnlySpan<byte> pixels = Bitmap.Pixels;
        float gamma = 0.105f / PixelRatio;
        for (int y = 0; y < height; y++)
        {
            int row = (((int)Source.Y + y) * Bitmap.Width) + (int)Source.X;
            for (int x = 0; x < width; x++)
            {
                float distance = pixels[((row + x) * 4) + 3] / 255f;
                float t = Math.Clamp(((distance - 0.75f) / (2 * gamma)) + 0.5f, 0, 1);
                byte alpha = (byte)MathF.Round(255 * t * t * (3 - (2 * t)));
                rgba.AsSpan(((y * width) + x) * 4, 4).Fill(alpha);
            }
        }
        return _mask = new Bitmap(width, height, rgba);
    }

    // maplibre-gl-js v6.22.0 webgl/program/pattern.ts, fill_pattern.vertex.glsl: measure the repeat
    // at the integer tile zoom. Reduce the world offset in double precision before it enters a path.
    public PaintBrush Pattern(double worldX, double worldY, double zoom, float scale, float opacity, AffineTransform rotation)
    {
        double unit = Math.Pow(2, zoom - Math.Floor(zoom)) / PixelRatio;
        float x = (float)(-(worldX % (Source.Width * unit)) / scale);
        float y = (float)(-(worldY % (Source.Height * unit)) / scale);
        float step = (float)(unit / scale);
        var map = new AffineTransform(step, 0, 0, step, x, y);
        return PaintBrush.Pattern(Bitmap, Source, map.Then(rotation), opacity);
    }
}
