namespace Fuju.Maps;

/// <summary>The kinds of style layer this map reads.</summary>
internal enum StyleLayerType : byte
{
    Background,
    Fill,
    Line,
    Circle,
    Symbol,
    Raster,
}

/// <summary>
/// Reads a layer's <c>layout</c> or <c>paint</c> object: each property this map reads is taken with its default from
/// maplibre-style-spec v27.4.0 src/reference/v8.json; whatever is left is recorded as not supported.
/// </summary>
internal sealed class PropertyReader
{
    private readonly JsonValue? _json;
    private readonly string _path;
    private readonly ExpressionParser _parser;
    private readonly List<StyleDiagnostic> _diagnostics;
    private readonly HashSet<string> _read = new(StringComparer.Ordinal);

    public PropertyReader(JsonValue? json, string path, ExpressionParser parser, List<StyleDiagnostic> diagnostics)
    {
        _json = json is { Kind: JsonKind.Object } ? json : null;
        _path = path;
        _parser = parser;
        _diagnostics = diagnostics;
        if (json is not null && json.Kind != JsonKind.Object)
            diagnostics.Add(new StyleDiagnostic(path, "Must be an object."));
    }

    public PropertyValue<T> Read<T>(string name, PropertyType<T> type, T defaultValue, bool interpolatable, bool tokens = false)
    {
        _read.Add(name);
        JsonValue? value = _json?.Get(name);
        if (value is null)
            return PropertyValue<T>.Of(type, defaultValue);
        Expression? expression = _parser.ParseProperty(value, _path + "." + name, type.IsColor, interpolatable, tokens);
        return PropertyValue<T>.Of(type, defaultValue, expression);
    }

    public PropertyValue<float> Number(string name, float defaultValue, bool interpolatable = true) =>
        Read(name, NumberType.Instance, defaultValue, interpolatable);

    public PropertyValue<Color> Color(string name, Color defaultValue) => Read(name, ColorType.Instance, defaultValue, true);

    public PropertyValue<bool> Boolean(string name, bool defaultValue) => Read(name, BooleanType.Instance, defaultValue, false);

    public PropertyValue<int> Enum(string name, EnumType type, int defaultIndex) => Read(name, type, defaultIndex, false);

    /// <summary>Whether the property is set at all.</summary>
    public bool Has(string name) => _json?.Get(name) is not null;

    /// <summary>Records that a property set in the style is read but not drawn, and why.</summary>
    public void NotDrawn(string name, string reason)
    {
        if (Has(name))
            _diagnostics.Add(new StyleDiagnostic(_path + "." + name, "Read but not drawn: " + reason));
    }

    /// <summary>Notes a property as read without taking its value: one handled elsewhere.</summary>
    public void Skip(string name) => _read.Add(name);

    /// <summary>Records each property set but not read.</summary>
    public void ReportUnread()
    {
        if (_json is null)
            return;
        foreach (KeyValuePair<string, JsonValue> member in _json.Members)
        {
            if (!_read.Contains(member.Key))
                _diagnostics.Add(new StyleDiagnostic(_path + "." + member.Key, "This property is not supported by this map; it is ignored."));
        }
    }
}

/// <summary>
/// A layer of a style: what it draws (its type), from which source and source layer, at which zoom levels, which
/// features (its filter), and its layout and paint properties.
/// </summary>
internal abstract class StyleLayer
{
    // v8.json enums.
    public static readonly EnumType Visibility = new("visible", "none");
    public static readonly EnumType TranslateAnchors = new("map", "viewport");

    protected StyleLayer(StyleLayerType type, JsonValue json, int index)
    {
        Type = type;
        Index = index;
        Id = json.GetString("id") ?? "";
        Source = json.GetString("source");
        SourceLayer = json.GetString("source-layer");
        MinZoom = json.GetNumber("minzoom") ?? double.NegativeInfinity;
        MaxZoom = json.GetNumber("maxzoom") ?? double.PositiveInfinity;
    }

    public StyleLayerType Type { get; }

    public string Id { get; }

    /// <summary>The layer's position in the style, bottom first.</summary>
    public int Index { get; }

    public string? Source { get; }

    public string? SourceLayer { get; }

    /// <summary>v8.json layer minzoom: hidden below it.</summary>
    public double MinZoom { get; }

    /// <summary>v8.json layer maxzoom: hidden at and above it.</summary>
    public double MaxZoom { get; }

    public Expression? Filter { get; private set; }

    /// <summary>
    /// Whether the layer is left undrawn: it needs something Fuju cannot draw yet (such as a line gradient), and drawing it
    /// without would draw something else (a solid line, a black fill).
    /// </summary>
    public bool IsUndrawn { get; private set; }

    /// <summary>Leaves the layer undrawn when a property is set, recording why.</summary>
    protected void UndrawnIf(PropertyReader paint, string name, string reason)
    {
        if (!paint.Has(name))
            return;
        IsUndrawn = true;
        paint.Skip(name);
        paint.NotDrawn(name, reason + " The layer is not drawn.");
    }

    public bool IsVisible { get; private set; } = true;

    /// <summary>
    /// Whether the layer shows at a zoom: from <see cref="MinZoom"/> to under <see cref="MaxZoom"/> (maplibre-gl-js
    /// v6.22.0 src/style/style_layer.ts isHidden: <c>zoom &lt; minzoom || zoom &gt;= maxzoom</c>, a limit of 0 being no limit).
    /// </summary>
    public bool ShowsAt(double zoom) =>
        IsVisible && (MinZoom == 0 || zoom >= MinZoom) && (MaxZoom == 0 || zoom < MaxZoom);

    /// <summary>Whether a feature passes the filter.</summary>
    public bool Passes(EvaluationContext context)
    {
        if (Filter is null)
            return true;
        ExprValue v = Filter.Evaluate(context);
        return v.Kind == ValueKind.Boolean && v.Boolean; // An error or a non-boolean filters the feature out.
    }

    /// <summary>Reads the common parts and the type's own properties; false when the layer cannot be used.</summary>
    protected bool ReadCommon(JsonValue json, string path, ExpressionParser parser, List<StyleDiagnostic> diagnostics, out PropertyReader layout, out PropertyReader paint)
    {
        layout = new PropertyReader(json.Get("layout"), path + ".layout", parser, diagnostics);
        paint = new PropertyReader(json.Get("paint"), path + ".paint", parser, diagnostics);
        PropertyValue<int> visibility = layout.Enum("visibility", Visibility, 0);
        IsVisible = !visibility.IsConstant || visibility.Constant == 0;
        if (json.Get("filter") is { } filter)
        {
            Filter = parser.ParseFilter(filter, path + ".filter");
            if (Filter is null)
                return false;
            if ((Filter.Dependencies & Dependencies.Zoom) != 0 && Type == StyleLayerType.Background)
                return false;
        }

        return true;
    }

    public static StyleLayer? Read(JsonValue json, int index, string path, ExpressionParser parser, List<StyleDiagnostic> diagnostics)
    {
        if (json.GetString("ref") is not null)
        {
            diagnostics.Add(new StyleDiagnostic(path, "Layers with \"ref\" are not supported; the layer is left out."));
            return null;
        }

        string? type = json.GetString("type");
        StyleLayer layer;
        switch (type)
        {
            case "background":
                layer = new BackgroundStyleLayer(json, index);
                break;
            case "fill":
                layer = new FillStyleLayer(json, index);
                break;
            case "line":
                layer = new LineStyleLayer(json, index);
                break;
            case "circle":
                layer = new CircleStyleLayer(json, index);
                break;
            case "symbol":
                layer = new SymbolStyleLayer(json, index);
                break;
            case "raster":
                layer = new RasterStyleLayer(json, index);
                break;
            default:
                diagnostics.Add(new StyleDiagnostic(path, $"Layers of type \"{type}\" are not supported; the layer is left out."));
                return null;
        }

        if (layer.Id.Length == 0)
        {
            diagnostics.Add(new StyleDiagnostic(path, "A layer needs an id; the layer is left out."));
            return null;
        }

        if (layer.Type != StyleLayerType.Background && layer.Source is null)
        {
            diagnostics.Add(new StyleDiagnostic(path, "A layer needs a source; the layer is left out."));
            return null;
        }

        if (!layer.ReadCommon(json, path, parser, diagnostics, out PropertyReader layout, out PropertyReader paint))
        {
            diagnostics.Add(new StyleDiagnostic(path, "The layer's filter cannot be read; the layer is left out."));
            return null;
        }

        layer.ReadProperties(layout, paint);
        layout.ReportUnread();
        paint.ReportUnread();
        return layer;
    }

    protected abstract void ReadProperties(PropertyReader layout, PropertyReader paint);

    /// <summary>v8.json's colour default "#000000".</summary>
    protected static Color Black => new(0, 0, 0, 1); // Source: v8.json, the default of every colour paint property but halos.

    /// <summary>v8.json's halo colour default "rgba(0, 0, 0, 0)".</summary>
    protected static Color Clear => new(0, 0, 0, 0); // Source: v8.json, text-halo-color's default.
}

/// <summary>A background layer (v8.json paint_background).</summary>
internal sealed class BackgroundStyleLayer(JsonValue json, int index) : StyleLayer(StyleLayerType.Background, json, index)
{
    public PropertyValue<string> Pattern { get; private set; } = null!;

    public PropertyValue<Color> Color { get; private set; } = null!;

    public PropertyValue<float> Opacity { get; private set; } = null!;

    protected override void ReadProperties(PropertyReader layout, PropertyReader paint)
    {
        Color = paint.Color("background-color", Black);
        Opacity = paint.Number("background-opacity", 1);
        Pattern = paint.Read("background-pattern", TextType.Instance, "", false, tokens: true);
    }
}

/// <summary>A fill layer (v8.json layout_fill, paint_fill).</summary>
internal sealed class FillStyleLayer(JsonValue json, int index) : StyleLayer(StyleLayerType.Fill, json, index)
{
    public PropertyValue<string> Pattern { get; private set; } = null!;

    public PropertyValue<float> SortKey { get; private set; } = null!;

    public PropertyValue<bool> Antialias { get; private set; } = null!;

    public PropertyValue<float> Opacity { get; private set; } = null!;

    public PropertyValue<Color> Color { get; private set; } = null!;

    /// <summary>The outline's colour; when not set the outline takes <see cref="Color"/> (v8.json: "Matches the value of fill-color if unspecified").</summary>
    public PropertyValue<Color> OutlineColor { get; private set; } = null!;

    public bool HasOutlineColor { get; private set; }

    public PropertyValue<float[]> Translate { get; private set; } = null!;

    public PropertyValue<int> TranslateAnchor { get; private set; } = null!;

    protected override void ReadProperties(PropertyReader layout, PropertyReader paint)
    {
        SortKey = layout.Number("fill-sort-key", float.NaN, interpolatable: false);
        Antialias = paint.Boolean("fill-antialias", true);
        Opacity = paint.Number("fill-opacity", 1);
        Color = paint.Color("fill-color", Black);
        HasOutlineColor = paint.Has("fill-outline-color");
        OutlineColor = paint.Color("fill-outline-color", Black);
        Translate = paint.Read("fill-translate", new NumberArrayType(2), [0, 0], true);
        TranslateAnchor = paint.Enum("fill-translate-anchor", TranslateAnchors, 0);
        paint.NotDrawn("fill-translate", "not yet in this map.");
        Pattern = paint.Read("fill-pattern", TextType.Instance, "", false, tokens: true);
    }
}

/// <summary>A line layer (v8.json layout_line, paint_line).</summary>
internal sealed class LineStyleLayer(JsonValue json, int index) : StyleLayer(StyleLayerType.Line, json, index)
{
    public PropertyValue<string> Pattern { get; private set; } = null!;

    public static readonly EnumType Caps = new("butt", "round", "square");
    public static readonly EnumType Joins = new("bevel", "round", "miter");

    public PropertyValue<int> Cap { get; private set; } = null!;

    public PropertyValue<int> Join { get; private set; } = null!;

    public PropertyValue<float> MiterLimit { get; private set; } = null!;

    public PropertyValue<float> RoundLimit { get; private set; } = null!;

    public PropertyValue<float> SortKey { get; private set; } = null!;

    public PropertyValue<float> Opacity { get; private set; } = null!;

    public PropertyValue<Color> Color { get; private set; } = null!;

    public PropertyValue<float> Width { get; private set; } = null!;

    public PropertyValue<float> GapWidth { get; private set; } = null!;

    public PropertyValue<float> Offset { get; private set; } = null!;

    public PropertyValue<float> Blur { get; private set; } = null!;

    /// <summary>Dash and gap lengths in line widths; empty for a solid line (v8.json line-dasharray, default null: "The lengths are later scaled by the line width").</summary>
    public PropertyValue<float[]> DashArray { get; private set; } = null!;

    public PropertyValue<float[]> Translate { get; private set; } = null!;

    public PropertyValue<int> TranslateAnchor { get; private set; } = null!;

    protected override void ReadProperties(PropertyReader layout, PropertyReader paint)
    {
        Cap = layout.Enum("line-cap", Caps, 0);
        Join = layout.Enum("line-join", Joins, 2);
        MiterLimit = layout.Number("line-miter-limit", 2);
        RoundLimit = layout.Number("line-round-limit", 1.05f);
        SortKey = layout.Number("line-sort-key", float.NaN, interpolatable: false);
        Opacity = paint.Number("line-opacity", 1);
        Color = paint.Color("line-color", Black);
        Width = paint.Number("line-width", 1);
        GapWidth = paint.Number("line-gap-width", 0);
        Offset = paint.Number("line-offset", 0);
        Blur = paint.Number("line-blur", 0);
        DashArray = paint.Read("line-dasharray", new NumberArrayType(0), [], false);
        Translate = paint.Read("line-translate", new NumberArrayType(2), [0, 0], true);
        TranslateAnchor = paint.Enum("line-translate-anchor", TranslateAnchors, 0);
        Pattern = paint.Read("line-pattern", TextType.Instance, "", false, tokens: true);
        UndrawnIf(paint, "line-gradient", "not yet in this map.");
        paint.NotDrawn("line-offset", "not yet in this map.");
        paint.NotDrawn("line-blur", "not yet in this map.");
        paint.NotDrawn("line-translate", "not yet in this map.");
    }
}

/// <summary>A circle layer (v8.json layout_circle, paint_circle); the pitch properties have no effect, the camera having no pitch.</summary>
internal sealed class CircleStyleLayer(JsonValue json, int index) : StyleLayer(StyleLayerType.Circle, json, index)
{
    public PropertyValue<float> SortKey { get; private set; } = null!;

    public PropertyValue<float> Radius { get; private set; } = null!;

    public PropertyValue<Color> Color { get; private set; } = null!;

    public PropertyValue<float> Blur { get; private set; } = null!;

    public PropertyValue<float> Opacity { get; private set; } = null!;

    public PropertyValue<float> StrokeWidth { get; private set; } = null!;

    public PropertyValue<Color> StrokeColor { get; private set; } = null!;

    public PropertyValue<float> StrokeOpacity { get; private set; } = null!;

    public PropertyValue<float[]> Translate { get; private set; } = null!;

    public PropertyValue<int> TranslateAnchor { get; private set; } = null!;

    protected override void ReadProperties(PropertyReader layout, PropertyReader paint)
    {
        SortKey = layout.Number("circle-sort-key", float.NaN, interpolatable: false);
        Radius = paint.Number("circle-radius", 5);
        Color = paint.Color("circle-color", Black);
        Blur = paint.Number("circle-blur", 0);
        Opacity = paint.Number("circle-opacity", 1);
        StrokeWidth = paint.Number("circle-stroke-width", 0);
        StrokeColor = paint.Color("circle-stroke-color", Black);
        StrokeOpacity = paint.Number("circle-stroke-opacity", 1);
        Translate = paint.Read("circle-translate", new NumberArrayType(2), [0, 0], true);
        TranslateAnchor = paint.Enum("circle-translate-anchor", TranslateAnchors, 0);
        paint.NotDrawn("circle-blur", "not yet in this map.");
        paint.NotDrawn("circle-translate", "not yet in this map.");
        paint.Skip("circle-pitch-scale");
        paint.Skip("circle-pitch-alignment");
    }
}

/// <summary>
/// A symbol layer's text and icons (v8.json layout_symbol, paint_symbol).
/// </summary>
internal sealed class SymbolStyleLayer(JsonValue json, int index) : StyleLayer(StyleLayerType.Symbol, json, index)
{
    public static readonly EnumType Fits = new("none", "width", "height", "both");
    public static readonly EnumType Placements = new("point", "line", "line-center");
    public static readonly EnumType Anchors = new("center", "left", "right", "top", "bottom", "top-left", "top-right", "bottom-left", "bottom-right");
    public static readonly EnumType Justifications = new("auto", "left", "center", "right");
    public static readonly EnumType Transforms = new("none", "uppercase", "lowercase");
    public static readonly EnumType Alignments = new("map", "viewport", "viewport-glyph", "auto");

    public PropertyValue<int> Placement { get; private set; } = null!;

    public PropertyValue<float> Spacing { get; private set; } = null!;

    public PropertyValue<bool> AvoidEdges { get; private set; } = null!;

    public PropertyValue<float> SortKey { get; private set; } = null!;

    public PropertyValue<string> IconImage { get; private set; } = null!;

    public PropertyValue<float> IconSize { get; private set; } = null!;

    public PropertyValue<int> IconAnchor { get; private set; } = null!;

    public PropertyValue<float[]> IconOffset { get; private set; } = null!;

    public PropertyValue<float> IconRotate { get; private set; } = null!;

    public PropertyValue<float> IconPadding { get; private set; } = null!;

    public PropertyValue<bool> IconAllowOverlap { get; private set; } = null!;

    public PropertyValue<bool> IconIgnorePlacement { get; private set; } = null!;

    public PropertyValue<bool> IconOptional { get; private set; } = null!;

    public PropertyValue<bool> IconKeepUpright { get; private set; } = null!;

    public PropertyValue<int> IconRotationAlignment { get; private set; } = null!;

    public PropertyValue<int> IconTextFit { get; private set; } = null!;

    public PropertyValue<float[]> IconTextFitPadding { get; private set; } = null!;

    public PropertyValue<Color> IconColor { get; private set; } = null!;

    public PropertyValue<float> IconOpacity { get; private set; } = null!;

    public PropertyValue<string> TextField { get; private set; } = null!;

    public PropertyValue<string[]> TextFont { get; private set; } = null!;

    public PropertyValue<float> TextSize { get; private set; } = null!;

    public PropertyValue<float> TextMaxWidth { get; private set; } = null!;

    public PropertyValue<float> TextLineHeight { get; private set; } = null!;

    public PropertyValue<float> TextLetterSpacing { get; private set; } = null!;

    public PropertyValue<int> TextJustify { get; private set; } = null!;

    public PropertyValue<int> TextAnchor { get; private set; } = null!;

    public PropertyValue<float> TextMaxAngle { get; private set; } = null!;

    public PropertyValue<float> TextRotate { get; private set; } = null!;

    public PropertyValue<float> TextPadding { get; private set; } = null!;

    public PropertyValue<bool> TextKeepUpright { get; private set; } = null!;

    public PropertyValue<int> TextTransform { get; private set; } = null!;

    public PropertyValue<float[]> TextOffset { get; private set; } = null!;

    public PropertyValue<bool> TextAllowOverlap { get; private set; } = null!;

    public PropertyValue<bool> TextIgnorePlacement { get; private set; } = null!;

    public PropertyValue<bool> TextOptional { get; private set; } = null!;

    public PropertyValue<int> TextRotationAlignment { get; private set; } = null!;

    public PropertyValue<Color> TextColor { get; private set; } = null!;

    public PropertyValue<float> TextOpacity { get; private set; } = null!;

    public PropertyValue<Color> TextHaloColor { get; private set; } = null!;

    public PropertyValue<float> TextHaloWidth { get; private set; } = null!;

    public PropertyValue<float> TextHaloBlur { get; private set; } = null!;

    public PropertyValue<float[]> TextTranslate { get; private set; } = null!;

    protected override void ReadProperties(PropertyReader layout, PropertyReader paint)
    {
        Placement = layout.Enum("symbol-placement", Placements, 0);
        Spacing = layout.Number("symbol-spacing", 250);
        AvoidEdges = layout.Boolean("symbol-avoid-edges", false);
        SortKey = layout.Number("symbol-sort-key", float.NaN, interpolatable: false);
        IconImage = layout.Read("icon-image", TextType.Instance, "", false, tokens: true);
        IconSize = layout.Number("icon-size", 1);
        IconAnchor = layout.Enum("icon-anchor", Anchors, 0);
        IconOffset = layout.Read("icon-offset", new NumberArrayType(2), [0, 0], true);
        IconRotate = layout.Number("icon-rotate", 0);
        IconPadding = layout.Number("icon-padding", 2);
        IconAllowOverlap = layout.Boolean("icon-allow-overlap", false);
        IconIgnorePlacement = layout.Boolean("icon-ignore-placement", false);
        IconOptional = layout.Boolean("icon-optional", false);
        IconKeepUpright = layout.Boolean("icon-keep-upright", false);
        IconRotationAlignment = layout.Enum("icon-rotation-alignment", Alignments, 3);
        IconTextFit = layout.Enum("icon-text-fit", Fits, 0);
        IconTextFitPadding = layout.Read("icon-text-fit-padding", new NumberArrayType(4), [0, 0, 0, 0], true);
        IconColor = paint.Color("icon-color", Black);
        IconOpacity = paint.Number("icon-opacity", 1);
        layout.Skip("icon-pitch-alignment"); // No pitch.
        TextField = layout.Read("text-field", TextType.Instance, "", false, tokens: true);
        TextFont = layout.Read("text-font", StringArrayType.Instance, ["Open Sans Regular", "Arial Unicode MS Regular"], false);
        TextSize = layout.Number("text-size", 16);
        TextMaxWidth = layout.Number("text-max-width", 10);
        TextLineHeight = layout.Number("text-line-height", 1.2f);
        TextLetterSpacing = layout.Number("text-letter-spacing", 0);
        TextJustify = layout.Enum("text-justify", Justifications, 2);
        TextAnchor = layout.Enum("text-anchor", Anchors, 0);
        TextMaxAngle = layout.Number("text-max-angle", 45);
        TextRotate = layout.Number("text-rotate", 0);
        TextPadding = layout.Number("text-padding", 2);
        TextKeepUpright = layout.Boolean("text-keep-upright", true);
        TextTransform = layout.Enum("text-transform", Transforms, 0);
        TextOffset = layout.Read("text-offset", new NumberArrayType(2), [0, 0], true);
        TextAllowOverlap = layout.Boolean("text-allow-overlap", false);
        TextIgnorePlacement = layout.Boolean("text-ignore-placement", false);
        TextOptional = layout.Boolean("text-optional", false);
        TextRotationAlignment = layout.Enum("text-rotation-alignment", Alignments, 3);
        layout.Skip("text-pitch-alignment"); // No pitch: map and viewport alignment are the same.
        layout.Skip("symbol-z-order");
        TextColor = paint.Color("text-color", Black);
        TextOpacity = paint.Number("text-opacity", 1);
        TextHaloColor = paint.Color("text-halo-color", Clear);
        TextHaloWidth = paint.Number("text-halo-width", 0);
        TextHaloBlur = paint.Number("text-halo-blur", 0);
        TextTranslate = paint.Read("text-translate", new NumberArrayType(2), [0, 0], true);
        paint.Skip("text-translate-anchor");
        paint.NotDrawn("text-translate", "not yet in this map.");
    }
}

/// <summary>A raster layer (v8.json paint_raster): read so that raster sources have a place; its tiles are not drawn yet.</summary>
internal sealed class RasterStyleLayer(JsonValue json, int index) : StyleLayer(StyleLayerType.Raster, json, index)
{
    public PropertyValue<float> Opacity { get; private set; } = null!;

    protected override void ReadProperties(PropertyReader layout, PropertyReader paint)
    {
        Opacity = paint.Number("raster-opacity", 1);
        paint.Skip("raster-fade-duration");
    }
}
