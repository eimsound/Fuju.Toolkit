using System.Globalization;

namespace Fuju.Maps;

/// <summary>What a source serves.</summary>
public enum MapSourceKind
{
    /// <summary>Mapbox Vector Tiles (v8.json source_vector, encoding "mvt").</summary>
    Vector,

    /// <summary>Raster image tiles (v8.json source_raster). Declared so that a style using them reads; they are not drawn yet.</summary>
    Raster,
}

/// <summary>
/// A tile source of a style (v8.json source_vector and source_raster): where its tiles are and at which zoom levels it
/// has them. The map does not fetch anything itself: the application's tile loader gets each tile with this source's id
/// and its URL, and a source given by a TileJSON <see cref="Url"/> is completed with <see cref="MapStyle.ApplyTileJson"/>.
/// </summary>
public sealed class MapSource
{
    internal MapSource(string id, MapSourceKind kind)
    {
        Id = id;
        Kind = kind;
    }

    /// <summary>The source's id in the style.</summary>
    public string Id { get; }

    /// <summary>What the source serves.</summary>
    public MapSourceKind Kind { get; }

    /// <summary>The URL of the source's TileJSON, when the style gives one instead of (or besides) <see cref="Tiles"/>.</summary>
    public string? Url { get; internal set; }

    /// <summary>The tile URL templates, with <c>{z}</c>, <c>{x}</c>, <c>{y}</c> and <c>{-y}</c>; empty until known.</summary>
    public IReadOnlyList<string> Tiles { get; internal set; } = [];

    /// <summary>The lowest zoom level with tiles (v8.json default 0).</summary>
    public int MinZoom { get; internal set; }

    /// <summary>The highest zoom level with tiles (v8.json default 22); beyond it the map overzooms that level's tiles.</summary>
    public int MaxZoom { get; internal set; } = 22;

    /// <summary>The size a tile is drawn at in pixels at its own zoom level: 512 (v8.json source_raster tileSize default; vector sources: maplibre-gl-js v6.22.0 src/source/vector_tile_source.ts).</summary>
    public int TileSize { get; internal set; } = 512;

    /// <summary>Whether tile rows count from the south (TMS) instead of the north (v8.json scheme, default "xyz").</summary>
    public bool IsTms { get; internal set; }

    /// <summary>The area with tiles (v8.json bounds, default the whole Web Mercator world).</summary>
    public GeoBounds Bounds { get; internal set; } = new(-180, -WebMercator.MaxLatitude, 180, WebMercator.MaxLatitude);

    /// <summary>The source's attribution text, to show with the map; null when the style gives none.</summary>
    public string? Attribution { get; internal set; }

    internal TileRange Range => new(MinZoom, MaxZoom, TileSize, Kind == MapSourceKind.Raster, Bounds);
}

/// <summary>
/// A MapLibre style (maplibre-style-spec v8): sources, layers and their properties, read without reflection. What this map
/// does not support is recorded in <see cref="Diagnostics"/> and left out; nothing in a style throws but JSON that cannot
/// be read at all.
/// </summary>
/// <remarks>
/// Fill, line, circle, symbol (text) and background layers are read; raster layers are declared. Pitch, terrain, sky,
/// light, projection and 3D (fill-extrusion, hillshade, heatmap) are outside this map's scope. Fonts named by
/// <c>text-font</c> are taken from the system through Fuju's text system, not from the style's <c>glyphs</c> URL; the
/// style's <c>sprite</c> is not loaded, so icons are not drawn.
/// </remarks>
public sealed class MapStyle
{
    private readonly List<StyleDiagnostic> _diagnostics;
    private readonly List<MapSource> _sources = [];
    private readonly List<StyleLayer> _layers = [];

    private MapStyle(List<StyleDiagnostic> diagnostics) => _diagnostics = diagnostics;

    /// <summary>The style's name, if it has one.</summary>
    public string? Name { get; private set; }

    /// <summary>The camera the style suggests (v8.json root center, zoom and bearing); null when it gives no center.</summary>
    public MapCamera? Camera { get; private set; }

    /// <summary>The sources, in the style's order.</summary>
    public IReadOnlyList<MapSource> Sources => _sources;

    /// <summary>The ids of the layers this map reads, bottom first.</summary>
    public IReadOnlyList<string> LayerIds { get; private set; } = [];

    /// <summary>What the map does not read in this style, and why.</summary>
    public IReadOnlyList<StyleDiagnostic> Diagnostics => _diagnostics;

    internal IReadOnlyList<StyleLayer> Layers => _layers;

    /// <summary>Raised when a source has been completed from its TileJSON.</summary>
    internal event Action<MapSource>? SourceChanged;

    /// <summary>Reads a style from its JSON text.</summary>
    /// <exception cref="FormatException">The text is not JSON, or its root is not an object.</exception>
    public static MapStyle Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return Parse(System.Text.Encoding.UTF8.GetBytes(json));
    }

    /// <summary>Reads a style from its JSON in UTF-8.</summary>
    /// <exception cref="FormatException">The text is not JSON, or its root is not an object.</exception>
    public static MapStyle Parse(ReadOnlySpan<byte> utf8)
    {
        JsonValue root;
        try
        {
            root = JsonValue.Parse(utf8);
        }
        catch (System.Text.Json.JsonException e)
        {
            throw new FormatException("The style is not valid JSON: " + e.Message, e);
        }

        if (root.Kind != JsonKind.Object)
            throw new FormatException("A style must be a JSON object.");

        List<StyleDiagnostic> diagnostics = [];
        MapStyle style = new(diagnostics);
        style.Read(root);
        return style;
    }

    /// <summary>Finds a source by its id.</summary>
    public MapSource? GetSource(string id)
    {
        foreach (MapSource source in _sources)
        {
            if (source.Id == id)
                return source;
        }

        return null;
    }

    /// <summary>
    /// Completes a source given by a TileJSON URL with the TileJSON the application fetched (TileJSON 3.0.0: <c>tiles</c>,
    /// <c>minzoom</c>, <c>maxzoom</c>, <c>bounds</c>, <c>attribution</c>; as maplibre-gl-js v6.22.0
    /// src/source/load_tilejson.ts takes them).
    /// </summary>
    /// <returns>Whether the source exists and the TileJSON gave it tiles.</returns>
    public bool ApplyTileJson(string sourceId, ReadOnlySpan<byte> tileJson)
    {
        MapSource? source = GetSource(sourceId);
        if (source is null)
            return false;
        JsonValue json;
        try
        {
            json = JsonValue.Parse(tileJson);
        }
        catch (System.Text.Json.JsonException)
        {
            return false;
        }

        if (json.Kind != JsonKind.Object)
            return false;
        ReadSourceFields(source, json, "tilejson", applyDefaults: false);
        if (source.Tiles.Count == 0)
            return false;
        SourceChanged?.Invoke(source);
        return true;
    }

    private void Read(JsonValue root)
    {
        if (root.GetNumber("version") is not 8)
            _diagnostics.Add(new StyleDiagnostic("version", "The style should be version 8; it is read as version 8."));
        Name = root.GetString("name");
        if (root.Get("center") is { Kind: JsonKind.Array, Count: 2 } center &&
            center[0].Kind == JsonKind.Number && center[1].Kind == JsonKind.Number)
        {
            Camera = new MapCamera(new LngLat(center[0].Number, center[1].Number), root.GetNumber("zoom") ?? 0, root.GetNumber("bearing") ?? 0);
        }

        foreach (string unsupported in (ReadOnlySpan<string>)["terrain", "sky", "light", "projection", "font-faces", "state"])
        {
            if (root.Get(unsupported) is not null)
                _diagnostics.Add(new StyleDiagnostic(unsupported, "Not supported by this map; it is ignored."));
        }

        if (root.GetNumber("pitch") is { } pitch && pitch != 0)
            _diagnostics.Add(new StyleDiagnostic("pitch", "This map has no pitch; the map is shown from straight above."));
        if (root.Get("sprite") is not null)
            _diagnostics.Add(new StyleDiagnostic("sprite", "Sprites are not loaded: icons and patterns are not drawn."));

        if (root.Get("sources") is { Kind: JsonKind.Object } sources)
        {
            foreach (KeyValuePair<string, JsonValue> member in sources.Members)
                ReadSource(member.Key, member.Value);
        }
        else
        {
            _diagnostics.Add(new StyleDiagnostic("sources", "A style needs a sources object."));
        }

        ExpressionParser parser = new(_diagnostics);
        HashSet<string> ids = new(StringComparer.Ordinal);
        List<string> layerIds = [];
        if (root.Get("layers") is { Kind: JsonKind.Array } layers)
        {
            for (int i = 0; i < layers.Count; i++)
            {
                string path = string.Create(CultureInfo.InvariantCulture, $"layers[{i}]");
                JsonValue json = layers[i];
                if (json.Kind != JsonKind.Object)
                {
                    _diagnostics.Add(new StyleDiagnostic(path, "A layer must be an object; it is left out."));
                    continue;
                }

                StyleLayer? layer = StyleLayer.Read(json, _layers.Count, path, parser, _diagnostics);
                if (layer is null)
                    continue;
                if (!ids.Add(layer.Id))
                {
                    _diagnostics.Add(new StyleDiagnostic(path, $"The id \"{layer.Id}\" is used twice; the second layer is left out."));
                    continue;
                }

                if (layer.Source is { } sourceId)
                {
                    MapSource? source = GetSource(sourceId);
                    bool fits = source is not null && (source.Kind == MapSourceKind.Raster) == (layer.Type == StyleLayerType.Raster);
                    if (!fits)
                    {
                        _diagnostics.Add(new StyleDiagnostic(path, $"The source \"{sourceId}\" is missing or of the wrong kind; the layer is left out."));
                        continue;
                    }

                    if (layer.Type != StyleLayerType.Raster && layer.SourceLayer is null)
                    {
                        _diagnostics.Add(new StyleDiagnostic(path, "A layer of a vector source needs a source-layer; the layer is left out."));
                        continue;
                    }
                }

                _layers.Add(layer);
                layerIds.Add(layer.Id);
            }
        }
        else
        {
            _diagnostics.Add(new StyleDiagnostic("layers", "A style needs a layers array."));
        }

        LayerIds = layerIds;
    }

    private void ReadSource(string id, JsonValue json)
    {
        string path = "sources." + id;
        string? type = json.GetString("type");
        MapSourceKind kind;
        switch (type)
        {
            case "vector":
                kind = MapSourceKind.Vector;
                if (json.GetString("encoding") is { } encoding && encoding != "mvt")
                {
                    _diagnostics.Add(new StyleDiagnostic(path + ".encoding", $"Only \"mvt\" tiles are read; the source \"{id}\" is left out."));
                    return;
                }

                break;
            case "raster":
                kind = MapSourceKind.Raster;
                break;
            default:
                _diagnostics.Add(new StyleDiagnostic(path, $"Sources of type \"{type}\" are not supported; the source is left out."));
                return;
        }

        MapSource source = new(id, kind);
        ReadSourceFields(source, json, path, applyDefaults: true);
        if (source.Tiles.Count == 0 && source.Url is null)
            _diagnostics.Add(new StyleDiagnostic(path, "The source has neither tiles nor a url; it has no tiles."));
        _sources.Add(source);
    }

    private void ReadSourceFields(MapSource source, JsonValue json, string path, bool applyDefaults)
    {
        if (applyDefaults)
            source.Url = json.GetString("url");
        if (json.Get("tiles") is { Kind: JsonKind.Array } tiles)
        {
            List<string> list = [];
            foreach (JsonValue tile in tiles.Items)
            {
                if (tile.Kind == JsonKind.String)
                    list.Add(tile.String);
            }

            source.Tiles = list;
        }

        if (json.GetNumber("minzoom") is { } min)
            source.MinZoom = Math.Clamp((int)min, 0, TileId.MaxZoom);
        if (json.GetNumber("maxzoom") is { } max)
            source.MaxZoom = Math.Clamp((int)max, source.MinZoom, TileId.MaxZoom);
        if (applyDefaults && json.GetNumber("tileSize") is { } size && size >= 1)
        {
            if (source.Kind == MapSourceKind.Vector && size != 512)
                _diagnostics.Add(new StyleDiagnostic(path + ".tileSize", "Vector tiles are drawn at 512 pixels; the tileSize is ignored."));
            else
                source.TileSize = (int)size;
        }

        if (json.GetString("scheme") is { } scheme)
            source.IsTms = scheme == "tms";
        if (json.Get("bounds") is { Kind: JsonKind.Array, Count: 4 } b &&
            b[0].Kind == JsonKind.Number && b[1].Kind == JsonKind.Number && b[2].Kind == JsonKind.Number && b[3].Kind == JsonKind.Number)
        {
            source.Bounds = new GeoBounds(b[0].Number, b[1].Number, b[2].Number, b[3].Number);
        }

        if (json.GetString("attribution") is { } attribution)
            source.Attribution = attribution;
        if (applyDefaults && json.Get("promoteId") is not null)
            _diagnostics.Add(new StyleDiagnostic(path + ".promoteId", "Not supported: feature ids come from the tiles."));
    }
}
