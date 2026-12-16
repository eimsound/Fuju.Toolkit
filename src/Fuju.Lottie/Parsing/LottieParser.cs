using System.Text.Json;
using Fuju.Lottie.Animation;
using Fuju.Lottie.Model;

namespace Fuju.Lottie.Parsing;

/// <summary>
/// Reads a Lottie file (lottie-spec 1.0 and the common Bodymovin forms) into the model with <see cref="Utf8JsonReader"/>,
/// in one pass over one buffer. Where a member decides how its siblings read (a shape's <c>ty</c>), the parser looks ahead
/// with a copy of the reader, so the members may come in any order. What is not played is recorded, not thrown on.
/// </summary>
internal sealed class LottieParser
{
    private static readonly JsonReaderOptions s_options = new()
    {
        CommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
        MaxDepth = 512,
    };

    private readonly ReadOnlyMemory<byte> _json;
    private readonly List<string> _unsupported = [];
    private readonly Dictionary<string, (int Start, int Length)> _slots = new(StringComparer.Ordinal);
    private int _expressions;
    private bool _shapeClosed;
    private double _frameRate = 30;

    // The older forms lottie-web 5.12.2 converts by the file's version (utils/DataManager.js, checkVersion): fill and
    // stroke colours in 0..255 before 4.1.9 (checkColors), a text layer's document given bare before 4.4.14
    // (checkText), and a path's closing given on its shape (closed) or mask (cl) before 4.4.18 (checkShapes). A file
    // without a version is taken as current.
    private bool _legacyColors, _legacyText, _legacyClosing;

    private LottieParser(ReadOnlyMemory<byte> json) => _json = json;

    private enum ValueKind : byte
    {
        Numbers,
        Color,
        Shape,
    }

    /// <summary>Parses a file; malformed JSON, or JSON that is not a Lottie animation, throws <see cref="LottieFormatException"/>.</summary>
    public static CompositionModel Parse(ReadOnlyMemory<byte> json)
    {
        ReadOnlySpan<byte> span = json.Span;
        if (span.StartsWith((ReadOnlySpan<byte>)[0xEF, 0xBB, 0xBF]))
            json = json[3..];
        try
        {
            return new LottieParser(json).ReadRoot();
        }
        catch (JsonException e)
        {
            throw new LottieFormatException($"The data is not valid JSON: {e.Message}", e);
        }
        catch (InvalidOperationException e)
        {
            throw new LottieFormatException($"The data is not valid JSON: {e.Message}", e);
        }
    }

    private void Unsupported(string feature)
    {
        if (!_unsupported.Contains(feature))
            _unsupported.Add(feature);
    }

    // ---- The composition ----

    private CompositionModel ReadRoot()
    {
        Utf8JsonReader r = new(_json.Span, s_options);
        if (!r.Read() || r.TokenType != JsonTokenType.StartObject)
            throw new LottieFormatException("A Lottie animation is a JSON object.");
        ScanSlots(r);
        if (ParseVersion(JsonValues.Peek(r, "v"u8)) is { } v)
        {
            _legacyColors = v < new Version(4, 1, 9);
            _legacyText = v < new Version(4, 4, 14);
            _legacyClosing = v < new Version(4, 4, 18);
        }

        if (JsonValues.Peek(r, "fr"u8) is { } fr && double.TryParse(fr, System.Globalization.NumberStyles.Float,
                System.Globalization.CultureInfo.InvariantCulture, out double rate) && rate > 0)
            _frameRate = rate;

        string version = "", name = "";
        double? frameRate = null, outPoint = null;
        double inPoint = 0;
        float? width = null, height = null;
        LayerModel[]? layers = null;
        List<PrecompositionAsset> precomps = [];
        List<ImageAssetModel> images = [];
        FontModel[] fonts = [];
        List<GlyphModel> glyphs = [];
        MarkerModel[] markers = [];
        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
        {
            if (r.ValueTextEquals("v"u8)) { JsonValues.Value(ref r); version = JsonValues.String(ref r); }
            else if (r.ValueTextEquals("nm"u8)) { JsonValues.Value(ref r); name = JsonValues.String(ref r); }
            else if (r.ValueTextEquals("fr"u8)) { JsonValues.Value(ref r); frameRate = JsonValues.Number(ref r); }
            else if (r.ValueTextEquals("ip"u8)) { JsonValues.Value(ref r); inPoint = JsonValues.Number(ref r); }
            else if (r.ValueTextEquals("op"u8)) { JsonValues.Value(ref r); outPoint = JsonValues.Number(ref r); }
            else if (r.ValueTextEquals("w"u8)) { JsonValues.Value(ref r); width = (float)JsonValues.Number(ref r); }
            else if (r.ValueTextEquals("h"u8)) { JsonValues.Value(ref r); height = (float)JsonValues.Number(ref r); }
            else if (r.ValueTextEquals("ddd"u8))
            {
                JsonValues.Value(ref r);
                if (JsonValues.Boolean(ref r))
                    Unsupported("3D layers");
            }
            else if (r.ValueTextEquals("layers"u8)) { JsonValues.Value(ref r); layers = ReadLayers(ref r); }
            else if (r.ValueTextEquals("assets"u8)) { JsonValues.Value(ref r); ReadAssets(ref r, precomps, images); }
            else if (r.ValueTextEquals("fonts"u8)) { JsonValues.Value(ref r); fonts = ReadFonts(ref r); }
            else if (r.ValueTextEquals("chars"u8)) { JsonValues.Value(ref r); ReadGlyphs(ref r, glyphs); }
            else if (r.ValueTextEquals("markers"u8)) { JsonValues.Value(ref r); markers = ReadMarkers(ref r); }
            else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
        }

        if (layers is null || frameRate is not > 0 || outPoint is null || width is null || height is null)
            throw new LottieFormatException("The JSON is not a Lottie animation: it needs layers, a frame rate (fr), an out point (op), a width (w) and a height (h).");
        if (_expressions > 0)
            Unsupported("Expressions (their static values play)");
        return new CompositionModel
        {
            Version = version,
            Name = name,
            FrameRate = frameRate.Value,
            InPoint = inPoint,
            OutPoint = Math.Max(outPoint.Value, inPoint),
            Width = width.Value,
            Height = height.Value,
            Layers = layers,
            Precompositions = [.. precomps],
            Images = [.. images],
            Fonts = fonts,
            Glyphs = [.. glyphs],
            Markers = markers,
            Unsupported = [.. _unsupported],
            ExpressionCount = _expressions,
        };
    }

    /// <summary>Notes where each slot's property is, so that a property naming it (<c>sid</c>) reads it instead.</summary>
    private void ScanSlots(Utf8JsonReader r)
    {
        int depth = r.CurrentDepth;
        while (r.Read())
        {
            if (r.TokenType == JsonTokenType.EndObject && r.CurrentDepth == depth)
                return;
            if (r.TokenType != JsonTokenType.PropertyName)
                continue;
            bool slots = r.ValueTextEquals("slots"u8);
            r.Read();
            if (!slots || r.TokenType != JsonTokenType.StartObject)
            {
                r.Skip();
                continue;
            }

            while (r.Read() && r.TokenType != JsonTokenType.EndObject)
            {
                string id = r.GetString() ?? "";
                r.Read();
                if (r.TokenType != JsonTokenType.StartObject)
                {
                    r.Skip();
                    continue;
                }

                while (r.Read() && r.TokenType != JsonTokenType.EndObject)
                {
                    bool p = r.ValueTextEquals("p"u8);
                    r.Read();
                    if (p)
                    {
                        int start = (int)r.TokenStartIndex;
                        r.Skip();
                        _slots[id] = (start, (int)r.BytesConsumed - start);
                    }
                    else
                    {
                        r.Skip();
                    }
                }
            }

            return;
        }
    }

    /// <summary>A version such as <c>"5.7.4"</c>, its missing parts 0; null for none or one that is not one.</summary>
    internal static Version? ParseVersion(string? text)
    {
        if (string.IsNullOrEmpty(text))
            return null;
        string[] parts = text.Split('.');
        int[] numbers = new int[3];
        for (int i = 0; i < Math.Min(3, parts.Length); i++)
        {
            if (!int.TryParse(parts[i], System.Globalization.NumberStyles.None, System.Globalization.CultureInfo.InvariantCulture, out numbers[i]))
                return null;
        }

        return new Version(numbers[0], numbers[1], numbers[2]);
    }

    private MarkerModel[] ReadMarkers(ref Utf8JsonReader r)
    {
        if (r.TokenType != JsonTokenType.StartArray)
        {
            r.Skip();
            return [];
        }

        List<MarkerModel> markers = [];
        while (r.Read() && r.TokenType != JsonTokenType.EndArray)
        {
            if (r.TokenType != JsonTokenType.StartObject)
            {
                r.Skip();
                continue;
            }

            string name = "";
            double time = 0, duration = 0;
            while (r.Read() && r.TokenType != JsonTokenType.EndObject)
            {
                if (r.ValueTextEquals("cm"u8)) { JsonValues.Value(ref r); name = ReadMarkerName(JsonValues.String(ref r)); }
                else if (r.ValueTextEquals("tm"u8)) { JsonValues.Value(ref r); time = JsonValues.Number(ref r); }
                else if (r.ValueTextEquals("dr"u8)) { JsonValues.Value(ref r); duration = JsonValues.Number(ref r); }
                else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
            }

            markers.Add(new MarkerModel { Name = name, Time = time, Duration = duration });
        }

        return [.. markers];
    }

    /// <summary>
    /// A marker's name from its comment, as lottie-web 5.12.2 reads it (utils/markers/markerParser.js): the <c>name</c> of
    /// a JSON object; else the <c>name</c> of lines of <c>key:value</c> separated by CR LF (a line with exactly one colon,
    /// the value trimmed); else the comment itself. A comment that is JSON or such lines without a name keeps the comment
    /// as its name (lottie-web's marker then has none and no name finds it).
    /// </summary>
    internal static string ReadMarkerName(string text)
    {
        try
        {
            Utf8JsonReader inner = new(System.Text.Encoding.UTF8.GetBytes(text), s_options);
            if (inner.Read())
            {
                if (inner.TokenType == JsonTokenType.StartObject && JsonValues.Peek(inner, "name"u8) is { } named)
                    return named;
                inner.Skip();
                if (!inner.Read())
                    return text; // Valid JSON without a name.
            }
        }
        catch (JsonException)
        {
            // Not JSON: perhaps lines of key:value.
        }

        string? name = null;
        int keys = 0;
        foreach (string line in text.Split("\r\n"))
        {
            string[] pair = line.Split(':');
            if (pair.Length != 2)
                continue;
            keys++;
            if (pair[0] == "name")
                name = pair[1].Trim();
        }

        return keys > 0 ? name ?? text : text;
    }

    // ---- Assets, fonts and glyphs ----

    private void ReadAssets(ref Utf8JsonReader r, List<PrecompositionAsset> precomps, List<ImageAssetModel> images)
    {
        if (r.TokenType != JsonTokenType.StartArray)
        {
            r.Skip();
            return;
        }

        while (r.Read() && r.TokenType != JsonTokenType.EndArray)
        {
            if (r.TokenType != JsonTokenType.StartObject)
            {
                r.Skip();
                continue;
            }

            string id = "", name = "", directory = "", file = "";
            float w = 0, h = 0;
            double? frameRate = null;
            LayerModel[]? layers = null;
            bool embedded = false, sequence = false, hasPath = false;
            while (r.Read() && r.TokenType != JsonTokenType.EndObject)
            {
                if (r.ValueTextEquals("id"u8)) { JsonValues.Value(ref r); id = JsonValues.String(ref r); }
                else if (r.ValueTextEquals("nm"u8)) { JsonValues.Value(ref r); name = JsonValues.String(ref r); }
                else if (r.ValueTextEquals("layers"u8)) { JsonValues.Value(ref r); layers = ReadLayers(ref r); }
                else if (r.ValueTextEquals("fr"u8)) { JsonValues.Value(ref r); frameRate = JsonValues.Number(ref r); }
                else if (r.ValueTextEquals("w"u8)) { JsonValues.Value(ref r); w = (float)JsonValues.Number(ref r); }
                else if (r.ValueTextEquals("h"u8)) { JsonValues.Value(ref r); h = (float)JsonValues.Number(ref r); }
                else if (r.ValueTextEquals("u"u8)) { JsonValues.Value(ref r); directory = JsonValues.String(ref r); }
                else if (r.ValueTextEquals("p"u8)) { JsonValues.Value(ref r); file = JsonValues.String(ref r); hasPath = true; }
                else if (r.ValueTextEquals("e"u8)) { JsonValues.Value(ref r); embedded = JsonValues.Boolean(ref r); }
                else if (r.ValueTextEquals("t"u8)) { JsonValues.Value(ref r); sequence = JsonValues.String(ref r) == "seq"; }
                else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
            }

            if (layers is not null)
            {
                precomps.Add(new PrecompositionAsset { Id = id, Name = name, FrameRate = frameRate, Layers = layers });
            }
            else if (hasPath)
            {
                if (sequence)
                    Unsupported("Image sequences");
                byte[]? data = null;
                string? mediaType = null;
                if (embedded || file.StartsWith("data:", StringComparison.Ordinal))
                    (data, mediaType) = DecodeDataUrl(file);
                images.Add(new ImageAssetModel
                {
                    Id = id,
                    Width = w,
                    Height = h,
                    Directory = data is null ? directory : "",
                    FileName = data is null ? file : "",
                    Data = data,
                    MediaType = mediaType,
                });
            }
            else
            {
                Unsupported("Data and sound assets");
            }
        }
    }

    /// <summary>The bytes of a base64 data URL (RFC 2397) and its media type; null if it is not one.</summary>
    internal static (byte[]? Data, string? MediaType) DecodeDataUrl(string url)
    {
        if (!url.StartsWith("data:", StringComparison.OrdinalIgnoreCase))
            return (null, null);
        int comma = url.IndexOf(',');
        if (comma < 0)
            return (null, null);
        string header = url[5..comma];
        string mediaType = header.Split(';')[0];
        if (!header.EndsWith(";base64", StringComparison.OrdinalIgnoreCase))
            return (System.Text.Encoding.UTF8.GetBytes(Uri.UnescapeDataString(url[(comma + 1)..])), mediaType);
        try
        {
            return (Convert.FromBase64String(url[(comma + 1)..]), mediaType);
        }
        catch (FormatException)
        {
            return (null, mediaType);
        }
    }

    private FontModel[] ReadFonts(ref Utf8JsonReader r)
    {
        List<FontModel> fonts = [];
        if (r.TokenType != JsonTokenType.StartObject)
        {
            r.Skip();
            return [];
        }

        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
        {
            bool list = r.ValueTextEquals("list"u8);
            JsonValues.Value(ref r);
            if (!list || r.TokenType != JsonTokenType.StartArray)
            {
                r.Skip();
                continue;
            }

            while (r.Read() && r.TokenType != JsonTokenType.EndArray)
            {
                if (r.TokenType != JsonTokenType.StartObject)
                {
                    r.Skip();
                    continue;
                }

                string name = "", family = "", style = "";
                string? path = null;
                float ascent = 0;
                int origin = 0;
                while (r.Read() && r.TokenType != JsonTokenType.EndObject)
                {
                    if (r.ValueTextEquals("fName"u8)) { JsonValues.Value(ref r); name = JsonValues.String(ref r); }
                    else if (r.ValueTextEquals("fFamily"u8)) { JsonValues.Value(ref r); family = JsonValues.String(ref r); }
                    else if (r.ValueTextEquals("fStyle"u8)) { JsonValues.Value(ref r); style = JsonValues.String(ref r); }
                    else if (r.ValueTextEquals("fPath"u8)) { JsonValues.Value(ref r); path = JsonValues.String(ref r); }
                    else if (r.ValueTextEquals("ascent"u8)) { JsonValues.Value(ref r); ascent = (float)JsonValues.Number(ref r); }
                    else if (r.ValueTextEquals("origin"u8)) { JsonValues.Value(ref r); origin = JsonValues.Integer(ref r); }
                    else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
                }

                fonts.Add(new FontModel { Name = name, Family = family, Style = style, Path = path, Ascent = ascent, Origin = origin });
            }
        }

        return [.. fonts];
    }

    private void ReadGlyphs(ref Utf8JsonReader r, List<GlyphModel> glyphs)
    {
        if (r.TokenType != JsonTokenType.StartArray)
        {
            r.Skip();
            return;
        }

        while (r.Read() && r.TokenType != JsonTokenType.EndArray)
        {
            if (r.TokenType != JsonTokenType.StartObject)
            {
                r.Skip();
                continue;
            }

            string ch = "", family = "", style = "";
            float size = 100, width = 0;
            ShapeItem[] shapes = [];
            bool precomp = false;
            while (r.Read() && r.TokenType != JsonTokenType.EndObject)
            {
                if (r.ValueTextEquals("ch"u8)) { JsonValues.Value(ref r); ch = JsonValues.String(ref r); }
                else if (r.ValueTextEquals("fFamily"u8)) { JsonValues.Value(ref r); family = JsonValues.String(ref r); }
                else if (r.ValueTextEquals("style"u8)) { JsonValues.Value(ref r); style = JsonValues.String(ref r); }
                else if (r.ValueTextEquals("size"u8)) { JsonValues.Value(ref r); size = (float)JsonValues.Number(ref r); }
                else if (r.ValueTextEquals("w"u8)) { JsonValues.Value(ref r); width = (float)JsonValues.Number(ref r); }
                else if (r.ValueTextEquals("data"u8))
                {
                    JsonValues.Value(ref r);
                    if (r.TokenType != JsonTokenType.StartObject)
                    {
                        r.Skip();
                        continue;
                    }

                    while (r.Read() && r.TokenType != JsonTokenType.EndObject)
                    {
                        if (r.ValueTextEquals("shapes"u8)) { JsonValues.Value(ref r); shapes = ReadShapes(ref r); }
                        else if (r.ValueTextEquals("refId"u8)) { JsonValues.Value(ref r); precomp = true; JsonValues.Skip(ref r); }
                        else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
                    }
                }
                else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
            }

            if (precomp)
                Unsupported("Glyphs drawn with precompositions");
            glyphs.Add(new GlyphModel { Character = ch, Family = family, Style = style, Size = size, Width = width, Shapes = shapes, IsPrecomposition = precomp });
        }
    }

    // ---- Layers ----

    private LayerModel[] ReadLayers(ref Utf8JsonReader r)
    {
        if (r.TokenType != JsonTokenType.StartArray)
        {
            r.Skip();
            return [];
        }

        List<LayerModel> layers = [];
        while (r.Read() && r.TokenType != JsonTokenType.EndArray)
        {
            if (r.TokenType == JsonTokenType.StartObject)
                layers.Add(ReadLayer(ref r));
            else
                r.Skip();
        }

        return [.. layers];
    }

    private LayerModel ReadLayer(ref Utf8JsonReader r)
    {
        LayerKind kind = LayerKind.Unknown;
        string name = "";
        string? refId = null;
        int? index = null, parent = null, matteParent = null;
        double ip = 0, op = 0, st = 0, sr = 1;
        TransformModel transform = TransformModel.Identity;
        bool autoOrient = false, hidden = false, isMatte = false;
        BlendKind blend = BlendKind.Normal;
        MaskModel[] masks = [];
        MatteMode matte = MatteMode.None;
        float w = 0, h = 0, sw = 0, sh = 0;
        AnimatedProperty? timeRemap = null;
        Vector4 solid = new(0, 0, 0, 1);
        ShapeItem[] shapes = [];
        TextModel? text = null;
        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
        {
            if (r.ValueTextEquals("ty"u8))
            {
                JsonValues.Value(ref r);
                int ty = JsonValues.Integer(ref r, 255);
                kind = ty is >= 0 and <= 15 ? (LayerKind)ty : LayerKind.Unknown;
            }
            else if (r.ValueTextEquals("nm"u8)) { JsonValues.Value(ref r); name = JsonValues.String(ref r); }
            else if (r.ValueTextEquals("ind"u8)) { JsonValues.Value(ref r); index = JsonValues.Integer(ref r); }
            else if (r.ValueTextEquals("parent"u8)) { JsonValues.Value(ref r); parent = JsonValues.Integer(ref r); }
            else if (r.ValueTextEquals("ip"u8)) { JsonValues.Value(ref r); ip = JsonValues.Number(ref r); }
            else if (r.ValueTextEquals("op"u8)) { JsonValues.Value(ref r); op = JsonValues.Number(ref r); }
            else if (r.ValueTextEquals("st"u8)) { JsonValues.Value(ref r); st = JsonValues.Number(ref r); }
            else if (r.ValueTextEquals("sr"u8)) { JsonValues.Value(ref r); sr = JsonValues.Number(ref r, 1); }
            else if (r.ValueTextEquals("ks"u8)) { JsonValues.Value(ref r); transform = ReadTransform(ref r); }
            else if (r.ValueTextEquals("ao"u8)) { JsonValues.Value(ref r); autoOrient = JsonValues.Boolean(ref r); }
            else if (r.ValueTextEquals("bm"u8)) { JsonValues.Value(ref r); blend = ReadBlendMode(ref r); }
            else if (r.ValueTextEquals("hd"u8)) { JsonValues.Value(ref r); hidden = JsonValues.Boolean(ref r); }
            else if (r.ValueTextEquals("masksProperties"u8)) { JsonValues.Value(ref r); masks = ReadMasks(ref r); }
            else if (r.ValueTextEquals("tt"u8))
            {
                JsonValues.Value(ref r);
                int tt = JsonValues.Integer(ref r);
                matte = tt is >= 1 and <= 4 ? (MatteMode)tt : MatteMode.None;
            }
            else if (r.ValueTextEquals("tp"u8)) { JsonValues.Value(ref r); matteParent = JsonValues.Integer(ref r); }
            else if (r.ValueTextEquals("td"u8)) { JsonValues.Value(ref r); isMatte = JsonValues.Boolean(ref r); }
            else if (r.ValueTextEquals("refId"u8)) { JsonValues.Value(ref r); refId = JsonValues.String(ref r); }
            else if (r.ValueTextEquals("w"u8)) { JsonValues.Value(ref r); w = (float)JsonValues.Number(ref r); }
            else if (r.ValueTextEquals("h"u8)) { JsonValues.Value(ref r); h = (float)JsonValues.Number(ref r); }
            else if (r.ValueTextEquals("sw"u8)) { JsonValues.Value(ref r); sw = (float)JsonValues.Number(ref r); }
            else if (r.ValueTextEquals("sh"u8)) { JsonValues.Value(ref r); sh = (float)JsonValues.Number(ref r); }
            else if (r.ValueTextEquals("sc"u8)) { JsonValues.Value(ref r); solid = ParseHexColor(JsonValues.String(ref r)); }
            else if (r.ValueTextEquals("tm"u8)) { JsonValues.Value(ref r); timeRemap = ReadProperty(ref r); }
            else if (r.ValueTextEquals("shapes"u8)) { JsonValues.Value(ref r); shapes = ReadShapes(ref r); }
            else if (r.ValueTextEquals("t"u8)) { JsonValues.Value(ref r); text = ReadText(ref r); }
            else if (r.ValueTextEquals("ddd"u8))
            {
                JsonValues.Value(ref r);
                if (JsonValues.Boolean(ref r))
                    Unsupported("3D layers");
            }
            else if (r.ValueTextEquals("ef"u8))
            {
                JsonValues.Value(ref r);
                if (r.TokenType == JsonTokenType.StartArray && JsonValues.FirstInArray(r) == JsonTokenType.StartObject)
                    Unsupported("Layer effects");
                r.Skip();
            }
            else if (r.ValueTextEquals("sy"u8))
            {
                JsonValues.Value(ref r);
                if (r.TokenType == JsonTokenType.StartArray && JsonValues.FirstInArray(r) == JsonTokenType.StartObject)
                    Unsupported("Layer styles");
                r.Skip();
            }
            else if (r.ValueTextEquals("mb"u8))
            {
                JsonValues.Value(ref r);
                if (JsonValues.Boolean(ref r))
                    Unsupported("Motion blur");
            }
            else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
        }

        switch (kind)
        {
            case LayerKind.Audio:
                Unsupported("Audio layers");
                break;
            case LayerKind.Video or LayerKind.VideoPlaceholder:
                Unsupported("Video layers");
                break;
            case LayerKind.ImageSequence or LayerKind.ImagePlaceholder:
                Unsupported("Image sequence and placeholder layers");
                break;
            case LayerKind.Adjustment:
                Unsupported("Adjustment layers");
                break;
            case LayerKind.Camera:
                Unsupported("Camera layers");
                break;
            case LayerKind.Light:
                Unsupported("Light layers");
                break;
            case LayerKind.Data:
                Unsupported("Data layers");
                break;
            case LayerKind.Unknown:
                Unsupported("Layers of unknown types");
                break;
        }

        if (text is { HasAnimators: true })
            Unsupported("Text animators");
        return new LayerModel
        {
            Kind = kind,
            Name = name,
            Index = index,
            Parent = parent,
            InPoint = ip,
            OutPoint = op,
            StartTime = st,
            TimeStretch = sr == 0 ? 1 : sr,
            Transform = transform,
            AutoOrient = autoOrient,
            BlendMode = blend,
            Hidden = hidden,
            Masks = masks,
            MatteMode = matte,
            MatteParent = matteParent,
            IsMatte = isMatte,
            ReferenceId = refId,
            Width = kind == LayerKind.Solid ? sw : w,
            Height = kind == LayerKind.Solid ? sh : h,
            TimeRemap = timeRemap,
            SolidColor = solid,
            Shapes = shapes,
            Text = text,
        };
    }

    private static BlendKind ReadBlendMode(ref Utf8JsonReader r)
    {
        int bm = JsonValues.Integer(ref r);
        return bm is >= 0 and <= 17 ? (BlendKind)bm : BlendKind.Normal;
    }

    /// <summary>A solid's colour, <c>#rrggbb</c> (or <c>#rgb</c>, or with alpha).</summary>
    internal static Vector4 ParseHexColor(string hex)
    {
        ReadOnlySpan<char> s = hex.AsSpan().Trim();
        if (s.StartsWith('#'))
            s = s[1..];
        if (s.Length is 3 or 4)
        {
            Span<char> wide = stackalloc char[s.Length * 2];
            for (int i = 0; i < s.Length; i++)
                wide[2 * i] = wide[(2 * i) + 1] = s[i];
            return ParseHexColor(new string(wide));
        }

        static float Byte(ReadOnlySpan<char> s, int at) =>
            at + 2 <= s.Length && int.TryParse(s.Slice(at, 2), System.Globalization.NumberStyles.HexNumber, null, out int v) ? v / 255f : 0;

        return new Vector4(Byte(s, 0), Byte(s, 2), Byte(s, 4), s.Length >= 8 ? Byte(s, 6) : 1);
    }

    private MaskModel[] ReadMasks(ref Utf8JsonReader r)
    {
        if (r.TokenType != JsonTokenType.StartArray)
        {
            r.Skip();
            return [];
        }

        List<MaskModel> masks = [];
        while (r.Read() && r.TokenType != JsonTokenType.EndArray)
        {
            if (r.TokenType != JsonTokenType.StartObject)
            {
                r.Skip();
                continue;
            }

            string name = "";
            MaskMode mode = MaskMode.Intersect; // lottie-spec helpers/mask.json: "mode" defaults to "i".
            bool inverted = false;
            bool? closing = null;
            ShapePath path = ShapePath.Empty;
            AnimatedProperty? opacity = null, expansion = null, feather = null;
            while (r.Read() && r.TokenType != JsonTokenType.EndObject)
            {
                if (r.ValueTextEquals("nm"u8)) { JsonValues.Value(ref r); name = JsonValues.String(ref r); }
                else if (r.ValueTextEquals("inv"u8)) { JsonValues.Value(ref r); inverted = JsonValues.Boolean(ref r); }
                else if (r.ValueTextEquals("cl"u8)) { JsonValues.Value(ref r); closing = JsonValues.Boolean(ref r); }
                else if (r.ValueTextEquals("mode"u8))
                {
                    JsonValues.Value(ref r);
                    mode = JsonValues.String(ref r) switch
                    {
                        "n" => MaskMode.None,
                        "a" => MaskMode.Add,
                        "s" => MaskMode.Subtract,
                        "i" => MaskMode.Intersect,
                        "l" => MaskMode.Lighten,
                        "d" => MaskMode.Darken,
                        "f" => MaskMode.Difference,
                        _ => MaskMode.Add,
                    };
                }
                else if (r.ValueTextEquals("pt"u8)) { JsonValues.Value(ref r); path = ReadShapePath(ref r); }
                else if (r.ValueTextEquals("o"u8)) { JsonValues.Value(ref r); opacity = ReadProperty(ref r); }
                else if (r.ValueTextEquals("x"u8)) { JsonValues.Value(ref r); expansion = ReadProperty(ref r); }
                else if (r.ValueTextEquals("f"u8)) { JsonValues.Value(ref r); feather = ReadProperty(ref r); }
                else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
            }

            if (_legacyClosing)
                path = new ShapePath { Closed = closing ?? false, VertexCount = path.VertexCount, Data = path.Data };
            masks.Add(new MaskModel
            {
                Name = name,
                Mode = mode,
                Inverted = inverted,
                Path = path,
                Opacity = opacity,
                Expansion = expansion,
                Feather = feather,
            });
        }

        return [.. masks];
    }

    private TransformModel ReadTransform(ref Utf8JsonReader r)
    {
        if (r.TokenType != JsonTokenType.StartObject)
        {
            r.Skip();
            return TransformModel.Identity;
        }

        AnimatedProperty? a = null, p = null, px = null, py = null, s = null, rot = null, rz = null, o = null, sk = null, sa = null, so = null, eo = null;
        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
        {
            if (r.ValueTextEquals("a"u8)) { JsonValues.Value(ref r); a = ReadProperty(ref r); }
            else if (r.ValueTextEquals("p"u8))
            {
                JsonValues.Value(ref r);
                if (r.TokenType == JsonTokenType.StartObject && !JsonValues.Has(r, "k"u8) && JsonValues.Has(r, "x"u8))
                {
                    while (r.Read() && r.TokenType != JsonTokenType.EndObject)
                    {
                        if (r.ValueTextEquals("x"u8)) { JsonValues.Value(ref r); px = ReadProperty(ref r); }
                        else if (r.ValueTextEquals("y"u8)) { JsonValues.Value(ref r); py = ReadProperty(ref r); }
                        else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
                    }
                }
                else
                {
                    p = ReadProperty(ref r);
                }
            }
            else if (r.ValueTextEquals("px"u8)) { JsonValues.Value(ref r); px = ReadProperty(ref r); }
            else if (r.ValueTextEquals("py"u8)) { JsonValues.Value(ref r); py = ReadProperty(ref r); }
            else if (r.ValueTextEquals("s"u8)) { JsonValues.Value(ref r); s = ReadProperty(ref r); }
            else if (r.ValueTextEquals("r"u8)) { JsonValues.Value(ref r); rot = ReadProperty(ref r); }
            else if (r.ValueTextEquals("rz"u8)) { JsonValues.Value(ref r); rz = ReadProperty(ref r); }
            else if (r.ValueTextEquals("o"u8)) { JsonValues.Value(ref r); o = ReadProperty(ref r); }
            else if (r.ValueTextEquals("sk"u8)) { JsonValues.Value(ref r); sk = ReadProperty(ref r); }
            else if (r.ValueTextEquals("sa"u8)) { JsonValues.Value(ref r); sa = ReadProperty(ref r); }
            else if (r.ValueTextEquals("so"u8)) { JsonValues.Value(ref r); so = ReadProperty(ref r); }
            else if (r.ValueTextEquals("eo"u8)) { JsonValues.Value(ref r); eo = ReadProperty(ref r); }
            else if (r.ValueTextEquals("rx"u8) || r.ValueTextEquals("ry"u8) || r.ValueTextEquals("or"u8))
            {
                JsonValues.Value(ref r);
                Unsupported("3D layers");
                JsonValues.Skip(ref r);
            }
            else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
        }

        return new TransformModel
        {
            Anchor = a,
            Position = p,
            PositionX = px,
            PositionY = py,
            Scale = s,
            Rotation = rot ?? rz,
            Opacity = o,
            Skew = sk,
            SkewAxis = sa,
            StartOpacity = so,
            EndOpacity = eo,
        };
    }

    // ---- Text ----

    private TextModel ReadText(ref Utf8JsonReader r)
    {
        if (r.TokenType != JsonTokenType.StartObject)
        {
            r.Skip();
            return new TextModel();
        }

        List<TextDocumentModel> documents = [];
        List<double> times = [];
        bool animators = false;
        TextPathModel? path = null;
        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
        {
            if (r.ValueTextEquals("d"u8))
            {
                JsonValues.Value(ref r);
                if (r.TokenType != JsonTokenType.StartObject)
                {
                    r.Skip();
                    continue;
                }

                if (_legacyText)
                {
                    // Before 4.4.14 the document is given bare (lottie-web DataManager checkText).
                    documents.Add(ReadTextDocumentModel(ref r));
                    times.Add(0);
                    continue;
                }

                while (r.Read() && r.TokenType != JsonTokenType.EndObject)
                {
                    bool k = r.ValueTextEquals("k"u8);
                    bool x = r.ValueTextEquals("x"u8);
                    JsonValues.Value(ref r);
                    if (x && r.TokenType == JsonTokenType.String && r.ValueSpan.Length > 0)
                        _expressions++;
                    if (!k)
                    {
                        r.Skip();
                        continue;
                    }

                    if (r.TokenType == JsonTokenType.StartObject)
                    {
                        documents.Add(ReadTextDocumentModel(ref r));
                        times.Add(0);
                        continue;
                    }

                    if (r.TokenType != JsonTokenType.StartArray)
                    {
                        r.Skip();
                        continue;
                    }

                    while (r.Read() && r.TokenType != JsonTokenType.EndArray)
                    {
                        if (r.TokenType != JsonTokenType.StartObject)
                        {
                            r.Skip();
                            continue;
                        }

                        double t = 0;
                        TextDocumentModel? document = null;
                        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
                        {
                            if (r.ValueTextEquals("t"u8)) { JsonValues.Value(ref r); t = JsonValues.Number(ref r); }
                            else if (r.ValueTextEquals("s"u8)) { JsonValues.Value(ref r); document = ReadTextDocumentModel(ref r); }
                            else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
                        }

                        if (document is not null)
                        {
                            documents.Add(document);
                            times.Add(t);
                        }
                    }
                }
            }
            else if (r.ValueTextEquals("a"u8))
            {
                JsonValues.Value(ref r);
                animators = r.TokenType == JsonTokenType.StartArray && JsonValues.FirstInArray(r) == JsonTokenType.StartObject;
                r.Skip();
            }
            else if (r.ValueTextEquals("p"u8))
            {
                JsonValues.Value(ref r);
                path = ReadTextPath(ref r);
            }
            else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
        }

        return new TextModel { Documents = [.. documents], Times = [.. times], HasAnimators = animators, Path = path };
    }

    // Source: lottie-web 5.12.2 TextAnimatorProperty.searchProperties. Older exports give switches
    // as plain numbers or booleans. ReadProperty accepts these as well as animated properties.
    private TextPathModel? ReadTextPath(ref Utf8JsonReader r)
    {
        if (r.TokenType != JsonTokenType.StartObject)
        {
            r.Skip();
            return null;
        }
        int mask = -1;
        AnimatedProperty? first = null, last = null, reverse = null, perpendicular = null, align = null;
        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
        {
            if (r.ValueTextEquals("m"u8)) { JsonValues.Value(ref r); mask = JsonValues.Integer(ref r, -1); }
            else if (r.ValueTextEquals("f"u8)) { JsonValues.Value(ref r); first = ReadProperty(ref r); }
            else if (r.ValueTextEquals("l"u8)) { JsonValues.Value(ref r); last = ReadProperty(ref r); }
            else if (r.ValueTextEquals("r"u8)) { JsonValues.Value(ref r); reverse = ReadProperty(ref r); }
            else if (r.ValueTextEquals("p"u8)) { JsonValues.Value(ref r); perpendicular = ReadProperty(ref r); }
            else if (r.ValueTextEquals("a"u8)) { JsonValues.Value(ref r); align = ReadProperty(ref r); }
            else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
        }
        return mask < 0 ? null : new TextPathModel
        {
            Mask = mask,
            FirstMargin = first,
            LastMargin = last,
            Reverse = reverse,
            Perpendicular = perpendicular,
            ForceAlignment = align,
        };
    }

    private TextDocumentModel ReadTextDocumentModel(ref Utf8JsonReader r)
    {
        if (r.TokenType != JsonTokenType.StartObject)
        {
            r.Skip();
            return new TextDocumentModel();
        }

        string text = "", font = "";
        float size = 0, tracking = 0, lineHeight = 0, baseline = 0, strokeWidth = 0;
        int justify = 0;
        Vector4? fill = null, stroke = null;
        bool strokeOverFill = false;
        Vector2? boxPosition = null, boxSize = null;
        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
        {
            if (r.ValueTextEquals("t"u8)) { JsonValues.Value(ref r); text = JsonValues.String(ref r); }
            else if (r.ValueTextEquals("f"u8)) { JsonValues.Value(ref r); font = JsonValues.String(ref r); }
            else if (r.ValueTextEquals("s"u8)) { JsonValues.Value(ref r); size = (float)JsonValues.Number(ref r); }
            else if (r.ValueTextEquals("j"u8)) { JsonValues.Value(ref r); justify = JsonValues.Integer(ref r); }
            else if (r.ValueTextEquals("tr"u8)) { JsonValues.Value(ref r); tracking = (float)JsonValues.Number(ref r); }
            else if (r.ValueTextEquals("lh"u8)) { JsonValues.Value(ref r); lineHeight = (float)JsonValues.Number(ref r); }
            else if (r.ValueTextEquals("ls"u8)) { JsonValues.Value(ref r); baseline = (float)JsonValues.Number(ref r); }
            else if (r.ValueTextEquals("sw"u8)) { JsonValues.Value(ref r); strokeWidth = (float)JsonValues.Number(ref r); }
            else if (r.ValueTextEquals("of"u8)) { JsonValues.Value(ref r); strokeOverFill = JsonValues.Boolean(ref r); }
            else if (r.ValueTextEquals("fc"u8)) { JsonValues.Value(ref r); fill = ColorOf(JsonValues.Floats(ref r)); }
            else if (r.ValueTextEquals("sc"u8)) { JsonValues.Value(ref r); stroke = ColorOf(JsonValues.Floats(ref r)); }
            else if (r.ValueTextEquals("ps"u8)) { JsonValues.Value(ref r); boxPosition = VectorOf(JsonValues.Floats(ref r)); }
            else if (r.ValueTextEquals("sz"u8))
            {
                JsonValues.Value(ref r);
                boxSize = VectorOf(JsonValues.Floats(ref r));
                if (boxSize is not null)
                    Unsupported("Text box wrapping");
            }
            else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
        }

        return new TextDocumentModel
        {
            Text = text,
            Font = font,
            Size = size,
            Justify = justify is >= 0 and <= 6 ? (TextJustify)justify : TextJustify.Left,
            Tracking = tracking,
            LineHeight = lineHeight > 0 ? lineHeight : size * 1.2f,
            BaselineShift = baseline,
            FillColor = fill,
            StrokeColor = stroke,
            StrokeWidth = strokeWidth,
            StrokeOverFill = strokeOverFill,
            BoxPosition = boxPosition,
            BoxSize = boxSize,
        };

        static Vector4? ColorOf(float[] c)
        {
            if (c.Length < 3)
                return null;
            return new Vector4(c[0], c[1], c[2], c.Length > 3 ? c[3] : 1);
        }

        static Vector2? VectorOf(float[] v) => v.Length >= 2 ? new Vector2(v[0], v[1]) : null;
    }

    // ---- Shapes ----

    private ShapeItem[] ReadShapes(ref Utf8JsonReader r)
    {
        if (r.TokenType != JsonTokenType.StartArray)
        {
            r.Skip();
            return [];
        }

        List<ShapeItem> items = [];
        while (r.Read() && r.TokenType != JsonTokenType.EndArray)
        {
            if (r.TokenType != JsonTokenType.StartObject)
            {
                r.Skip();
                continue;
            }

            if (ReadShape(ref r) is { } item)
                items.Add(item);
        }

        return [.. items];
    }

    private ShapeItem? ReadShape(ref Utf8JsonReader r)
    {
        string type = JsonValues.Peek(r, "ty"u8) ?? "";
        switch (type)
        {
            case "gr":
                return ReadGroup(ref r);
            case "tr":
                return new TransformShape { Transform = ReadTransform(ref r) };
            case "rc" or "el" or "sr" or "sh":
                return ReadGeometry(ref r, type);
            case "fl" or "st" or "gf" or "gs" or "no":
                return ReadPaint(ref r, type);
            case "tm" or "rd" or "mm" or "op" or "pb" or "tw" or "zz" or "rp":
                return ReadModifier(ref r, type);
            default:
                Unsupported(type.Length == 0 ? "Shapes without a type" : $"Shapes of type '{type}'");
                r.Skip();
                return null;
        }
    }

    private GroupShape ReadGroup(ref Utf8JsonReader r)
    {
        string name = "";
        bool hidden = false;
        ShapeItem[] items = [];
        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
        {
            if (r.ValueTextEquals("nm"u8)) { JsonValues.Value(ref r); name = JsonValues.String(ref r); }
            else if (r.ValueTextEquals("hd"u8)) { JsonValues.Value(ref r); hidden = JsonValues.Boolean(ref r); }
            else if (r.ValueTextEquals("it"u8)) { JsonValues.Value(ref r); items = ReadShapes(ref r); }
            else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
        }

        // The group's transform is its last item; it moves onto the group.
        TransformModel? transform = null;
        List<ShapeItem> contents = new(items.Length);
        foreach (ShapeItem item in items)
        {
            if (item is TransformShape t)
                transform = t.Transform;
            else
                contents.Add(item);
        }

        return new GroupShape { Name = name, Hidden = hidden, Items = [.. contents], Transform = transform };
    }

    private GeometryShape ReadGeometry(ref Utf8JsonReader r, string type)
    {
        string name = "";
        bool hidden = false, reversed = false;
        bool? closing = null;
        int starType = 1;
        AnimatedProperty? p = null, s = null, rd = null, pt = null, ir = null, or = null, isr = null, os = null;
        ShapePath path = ShapePath.Empty;
        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
        {
            if (r.ValueTextEquals("nm"u8)) { JsonValues.Value(ref r); name = JsonValues.String(ref r); }
            else if (r.ValueTextEquals("hd"u8)) { JsonValues.Value(ref r); hidden = JsonValues.Boolean(ref r); }
            else if (r.ValueTextEquals("d"u8)) { JsonValues.Value(ref r); reversed = JsonValues.Integer(ref r, 1) == 3; }
            else if (r.ValueTextEquals("p"u8)) { JsonValues.Value(ref r); p = ReadProperty(ref r); }
            else if (r.ValueTextEquals("s"u8)) { JsonValues.Value(ref r); s = ReadProperty(ref r); }
            else if (r.ValueTextEquals("r"u8)) { JsonValues.Value(ref r); rd = ReadProperty(ref r); }
            else if (r.ValueTextEquals("pt"u8)) { JsonValues.Value(ref r); pt = ReadProperty(ref r); }
            else if (r.ValueTextEquals("ir"u8)) { JsonValues.Value(ref r); ir = ReadProperty(ref r); }
            else if (r.ValueTextEquals("or"u8)) { JsonValues.Value(ref r); or = ReadProperty(ref r); }
            else if (r.ValueTextEquals("is"u8)) { JsonValues.Value(ref r); isr = ReadProperty(ref r); }
            else if (r.ValueTextEquals("os"u8)) { JsonValues.Value(ref r); os = ReadProperty(ref r); }
            else if (r.ValueTextEquals("sy"u8)) { JsonValues.Value(ref r); starType = JsonValues.Integer(ref r, 1); }
            else if (r.ValueTextEquals("ks"u8)) { JsonValues.Value(ref r); path = ReadShapePath(ref r); }
            else if (r.ValueTextEquals("closed"u8)) { JsonValues.Value(ref r); closing = JsonValues.Boolean(ref r); }
            else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
        }

        if (_legacyClosing && type == "sh")
            path = new ShapePath { Closed = closing ?? false, VertexCount = path.VertexCount, Data = path.Data };
        AnimatedProperty zero2 = new([0, 0]);
        AnimatedProperty zero1 = new([0]);
        return type switch
        {
            "rc" => new RectangleShape { Name = name, Hidden = hidden, Reversed = reversed, Position = p ?? zero2, Size = s ?? zero2, Roundness = rd },
            "el" => new EllipseShape { Name = name, Hidden = hidden, Reversed = reversed, Position = p ?? zero2, Size = s ?? zero2 },
            "sr" => new PolystarShape
            {
                Name = name,
                Hidden = hidden,
                Reversed = reversed,
                IsStar = starType != 2,
                Position = p ?? zero2,
                Points = pt ?? new AnimatedProperty([5]),
                Rotation = rd,
                OuterRadius = or ?? zero1,
                OuterRoundness = os,
                InnerRadius = ir,
                InnerRoundness = isr,
            },
            _ => new PathShape { Name = name, Hidden = hidden, Reversed = reversed, Path = path },
        };
    }

    private PaintShape ReadPaint(ref Utf8JsonReader r, string type)
    {
        string name = "";
        bool hidden = false;
        BlendKind blend = BlendKind.Normal;
        AnimatedProperty? c = null, o = null, w = null, ml = null, s = null, e = null, h = null, a = null;
        GradientModel? gradient = null;
        FillRule rule = FillRule.NonZero;
        LineCap cap = LineCap.Round;
        LineJoin join = LineJoin.Round;
        int gradientType = 1;
        DashModel[] dashes = [];
        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
        {
            if (r.ValueTextEquals("nm"u8)) { JsonValues.Value(ref r); name = JsonValues.String(ref r); }
            else if (r.ValueTextEquals("hd"u8)) { JsonValues.Value(ref r); hidden = JsonValues.Boolean(ref r); }
            else if (r.ValueTextEquals("bm"u8)) { JsonValues.Value(ref r); blend = ReadBlendMode(ref r); }
            else if (r.ValueTextEquals("c"u8)) { JsonValues.Value(ref r); c = ReadProperty(ref r, ValueKind.Color); }
            else if (r.ValueTextEquals("o"u8)) { JsonValues.Value(ref r); o = ReadProperty(ref r); }
            else if (r.ValueTextEquals("w"u8)) { JsonValues.Value(ref r); w = ReadProperty(ref r); }
            else if (r.ValueTextEquals("ml"u8)) { JsonValues.Value(ref r); ml ??= ReadProperty(ref r); }
            else if (r.ValueTextEquals("ml2"u8)) { JsonValues.Value(ref r); ml = ReadProperty(ref r); }
            else if (r.ValueTextEquals("lc"u8)) { JsonValues.Value(ref r); cap = (LineCap)Math.Clamp(JsonValues.Integer(ref r, 2), 1, 3); }
            else if (r.ValueTextEquals("lj"u8)) { JsonValues.Value(ref r); join = (LineJoin)Math.Clamp(JsonValues.Integer(ref r, 2), 1, 3); }
            else if (r.ValueTextEquals("r"u8)) { JsonValues.Value(ref r); rule = JsonValues.Integer(ref r, 1) == 2 ? FillRule.EvenOdd : FillRule.NonZero; }
            else if (r.ValueTextEquals("d"u8)) { JsonValues.Value(ref r); dashes = ReadDashes(ref r); }
            else if (r.ValueTextEquals("s"u8)) { JsonValues.Value(ref r); s = ReadProperty(ref r); }
            else if (r.ValueTextEquals("e"u8)) { JsonValues.Value(ref r); e = ReadProperty(ref r); }
            else if (r.ValueTextEquals("h"u8)) { JsonValues.Value(ref r); h = ReadProperty(ref r); }
            else if (r.ValueTextEquals("a"u8)) { JsonValues.Value(ref r); a = ReadProperty(ref r); }
            else if (r.ValueTextEquals("t"u8)) { JsonValues.Value(ref r); gradientType = JsonValues.Integer(ref r, 1); }
            else if (r.ValueTextEquals("g"u8)) { JsonValues.Value(ref r); gradient = ReadGradient(ref r); }
            else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
        }

        StrokeStyle Stroke() => new()
        {
            Width = w ?? new AnimatedProperty([1]),
            Cap = cap,
            Join = join,
            MiterLimit = ml,
            Dashes = dashes,
        };

        AnimatedProperty white = new([1, 1, 1, 1]);
        switch (type)
        {
            case "fl":
                return new FillShape { Name = name, Hidden = hidden, BlendMode = blend, Color = c ?? white, Opacity = o, FillRule = rule };
            case "st":
                return new StrokeShape { Name = name, Hidden = hidden, BlendMode = blend, Color = c ?? white, Opacity = o, Stroke = Stroke() };
            case "gf" or "gs":
                GradientKind kind = gradientType switch { 2 => GradientKind.Radial, 3 => GradientKind.Conic, _ => GradientKind.Linear };
                return new GradientShape
                {
                    Name = name,
                    Hidden = hidden,
                    BlendMode = blend,
                    Opacity = o,
                    Kind = kind,
                    Gradient = gradient ?? new GradientModel { ColorCount = 0, Data = new AnimatedProperty([]) },
                    Start = s ?? new AnimatedProperty([0, 0]),
                    End = e ?? new AnimatedProperty([0, 0]),
                    HighlightLength = h,
                    HighlightAngle = a,
                    FillRule = rule,
                    Stroke = type == "gs" ? Stroke() : null,
                };
            default:
                return new NoStyleShape { Name = name, Hidden = hidden, BlendMode = blend, Opacity = o };
        }
    }

    private DashModel[] ReadDashes(ref Utf8JsonReader r)
    {
        if (r.TokenType != JsonTokenType.StartArray)
        {
            r.Skip();
            return [];
        }

        List<DashModel> dashes = [];
        while (r.Read() && r.TokenType != JsonTokenType.EndArray)
        {
            if (r.TokenType != JsonTokenType.StartObject)
            {
                r.Skip();
                continue;
            }

            char kind = 'd';
            AnimatedProperty? value = null;
            while (r.Read() && r.TokenType != JsonTokenType.EndObject)
            {
                if (r.ValueTextEquals("n"u8))
                {
                    JsonValues.Value(ref r);
                    string n = JsonValues.String(ref r);
                    kind = n.Length > 0 ? n[0] : 'd';
                }
                else if (r.ValueTextEquals("v"u8)) { JsonValues.Value(ref r); value = ReadProperty(ref r); }
                else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
            }

            if (value is not null)
                dashes.Add(new DashModel { Kind = kind, Value = value });
        }

        return [.. dashes];
    }

    private GradientModel ReadGradient(ref Utf8JsonReader r)
    {
        if (r.TokenType != JsonTokenType.StartObject)
        {
            r.Skip();
            return new GradientModel { Data = new AnimatedProperty([]) };
        }

        int count = 0;
        AnimatedProperty? data = null;
        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
        {
            if (r.ValueTextEquals("p"u8)) { JsonValues.Value(ref r); count = Math.Max(0, JsonValues.Integer(ref r)); }
            else if (r.ValueTextEquals("k"u8)) { JsonValues.Value(ref r); data = ReadProperty(ref r); }
            else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
        }

        return new GradientModel { ColorCount = count, Data = data ?? new AnimatedProperty([]) };
    }

    private ShapeItem ReadModifier(ref Utf8JsonReader r, string type)
    {
        string name = "";
        bool hidden = false;
        int mode = 1, join = 1;
        AnimatedProperty? s = null, e = null, o = null, rd = null, a = null, ml = null, c = null, pt = null;
        TransformModel transform = TransformModel.Identity;
        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
        {
            if (r.ValueTextEquals("nm"u8)) { JsonValues.Value(ref r); name = JsonValues.String(ref r); }
            else if (r.ValueTextEquals("hd"u8)) { JsonValues.Value(ref r); hidden = JsonValues.Boolean(ref r); }
            else if (r.ValueTextEquals("m"u8) || r.ValueTextEquals("mm"u8)) { JsonValues.Value(ref r); mode = JsonValues.Integer(ref r, 1); }
            else if (r.ValueTextEquals("lj"u8)) { JsonValues.Value(ref r); join = JsonValues.Integer(ref r, 1); }
            else if (r.ValueTextEquals("s"u8)) { JsonValues.Value(ref r); s = ReadProperty(ref r); }
            else if (r.ValueTextEquals("e"u8)) { JsonValues.Value(ref r); e = ReadProperty(ref r); }
            else if (r.ValueTextEquals("o"u8)) { JsonValues.Value(ref r); o = ReadProperty(ref r); }
            else if (r.ValueTextEquals("r"u8)) { JsonValues.Value(ref r); rd = ReadProperty(ref r); }
            else if (r.ValueTextEquals("a"u8)) { JsonValues.Value(ref r); a = ReadProperty(ref r); }
            else if (r.ValueTextEquals("ml"u8)) { JsonValues.Value(ref r); ml = ReadProperty(ref r); }
            else if (r.ValueTextEquals("c"u8)) { JsonValues.Value(ref r); c = ReadProperty(ref r); }
            else if (r.ValueTextEquals("pt"u8)) { JsonValues.Value(ref r); pt = ReadProperty(ref r); }
            else if (r.ValueTextEquals("tr"u8)) { JsonValues.Value(ref r); transform = ReadTransform(ref r); }
            else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
        }

        AnimatedProperty zero = new([0]);
        return type switch
        {
            "tm" => new TrimShape
            {
                Name = name,
                Hidden = hidden,
                Start = s ?? zero,
                End = e ?? new AnimatedProperty([100]),
                Offset = o,
                Mode = mode == 2 ? TrimMode.Individual : TrimMode.Simultaneous,
            },
            "rd" => new RoundCornersShape { Name = name, Hidden = hidden, Radius = rd ?? zero },
            "mm" => new MergeShape { Name = name, Hidden = hidden, Mode = mode is >= 1 and <= 5 ? (MergeMode)mode : MergeMode.Merge },
            "op" => new OffsetPathShape
            {
                Name = name,
                Hidden = hidden,
                Amount = a ?? zero,
                Join = (LineJoin)Math.Clamp(join, 1, 3),
                MiterLimit = ml,
            },
            "pb" => new PuckerBloatShape { Name = name, Hidden = hidden, Amount = a ?? zero },
            "tw" => new TwistShape { Name = name, Hidden = hidden, Angle = a ?? zero, Center = c },
            "zz" => new ZigZagShape { Name = name, Hidden = hidden, Amplitude = s ?? zero, Frequency = rd ?? zero, PointType = pt },
            _ => new RepeaterShape
            {
                Name = name,
                Hidden = hidden,
                Copies = c ?? new AnimatedProperty([1]),
                Offset = o,
                Composite = mode == 2 ? RepeaterComposite.Below : RepeaterComposite.Above,
                Transform = transform,
            },
        };
    }

    // ---- Properties ----

    private ShapePath ReadShapePath(ref Utf8JsonReader r)
    {
        _shapeClosed = false;
        AnimatedProperty data = ReadProperty(ref r, ValueKind.Shape);
        return new ShapePath { Closed = _shapeClosed, VertexCount = data.Dimension / 6, Data = data };
    }

    /// <summary>Reads an animatable property (<c>{"a", "k", "x", "sid"}</c>), or a bare value given in its place.</summary>
    private AnimatedProperty ReadProperty(ref Utf8JsonReader r, ValueKind kind = ValueKind.Numbers)
    {
        if (r.TokenType != JsonTokenType.StartObject)
            return new AnimatedProperty(ReadStaticValue(ref r, kind) ?? []);
        if (kind == ValueKind.Shape && JsonValues.Has(r, "v"u8) && !JsonValues.Has(r, "k"u8))
            return new AnimatedProperty(ReadBezier(ref r)); // A path given bare.

        if (JsonValues.Peek(r, "sid"u8) is { } sid && _slots.TryGetValue(sid, out (int Start, int Length) slot))
        {
            r.Skip();
            Utf8JsonReader slotReader = new(_json.Span.Slice(slot.Start, slot.Length), s_options);
            slotReader.Read();
            return ReadProperty(ref slotReader, kind);
        }

        AnimatedProperty? result = null;
        bool expression = false;
        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
        {
            if (r.ValueTextEquals("k"u8))
            {
                JsonValues.Value(ref r);
                result = ReadValueOrKeyframes(ref r, kind);
            }
            else if (r.ValueTextEquals("x"u8))
            {
                JsonValues.Value(ref r);
                expression = r.TokenType == JsonTokenType.String && r.ValueSpan.Length > 0;
                r.Skip();
            }
            else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
        }

        if (expression)
        {
            _expressions++;
            if (result is not null)
                result = result.WithExpression();
        }

        return result ?? new AnimatedProperty(kind == ValueKind.Shape ? [] : [0], expression);
    }

    private AnimatedProperty ReadValueOrKeyframes(ref Utf8JsonReader r, ValueKind kind)
    {
        if (r.TokenType == JsonTokenType.StartArray)
        {
            Utf8JsonReader first = r;
            if (first.Read() && first.TokenType == JsonTokenType.StartObject && (kind != ValueKind.Shape || JsonValues.Has(first, "t"u8)))
                return ReadKeyframes(ref r, kind);
        }

        return new AnimatedProperty(ReadStaticValue(ref r, kind) ?? []);
    }

    /// <summary>A value: numbers, a colour (normalised to 0..1), or a path flattened to six floats per vertex.</summary>
    private float[]? ReadStaticValue(ref Utf8JsonReader r, ValueKind kind)
    {
        if (kind == ValueKind.Shape)
        {
            if (r.TokenType == JsonTokenType.StartObject)
                return ReadBezier(ref r);
            if (r.TokenType == JsonTokenType.StartArray)
            {
                float[]? shape = null;
                while (r.Read() && r.TokenType != JsonTokenType.EndArray)
                {
                    if (shape is null && r.TokenType == JsonTokenType.StartObject)
                        shape = ReadBezier(ref r);
                    else
                        r.Skip();
                }

                return shape;
            }

            r.Skip();
            return null;
        }

        float[] values = JsonValues.Floats(ref r);
        if (kind == ValueKind.Color && _legacyColors)
        {
            // A fill's or stroke's colour before 4.1.9 is in 0..255 (lottie-web DataManager checkColors).
            for (int i = 0; i < Math.Min(values.Length, 4); i++)
                values[i] /= 255f;
        }

        return values;
    }

    /// <summary>A Bézier path (<c>{"c", "v", "i", "o"}</c>) as six floats per vertex: the vertex, its in tangent, its out tangent.</summary>
    private float[] ReadBezier(ref Utf8JsonReader r)
    {
        bool closed = false;
        float[] v = [], i = [], o = [];
        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
        {
            if (r.ValueTextEquals("c"u8)) { JsonValues.Value(ref r); closed = JsonValues.Boolean(ref r); }
            else if (r.ValueTextEquals("v"u8)) { JsonValues.Value(ref r); v = JsonValues.Floats(ref r); }
            else if (r.ValueTextEquals("i"u8)) { JsonValues.Value(ref r); i = JsonValues.Floats(ref r); }
            else if (r.ValueTextEquals("o"u8)) { JsonValues.Value(ref r); o = JsonValues.Floats(ref r); }
            else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
        }

        _shapeClosed |= closed;
        int n = v.Length / 2;
        float[] flat = new float[n * 6];
        for (int k = 0; k < n; k++)
        {
            flat[(k * 6) + 0] = v[2 * k];
            flat[(k * 6) + 1] = v[(2 * k) + 1];
            flat[(k * 6) + 2] = (2 * k) + 1 < i.Length ? i[2 * k] : 0;
            flat[(k * 6) + 3] = (2 * k) + 1 < i.Length ? i[(2 * k) + 1] : 0;
            flat[(k * 6) + 4] = (2 * k) + 1 < o.Length ? o[2 * k] : 0;
            flat[(k * 6) + 5] = (2 * k) + 1 < o.Length ? o[(2 * k) + 1] : 0;
        }

        return flat;
    }

    private readonly struct PendingKeyframe(double time, float[]? start, float[]? end, bool hold, float[]? ox, float[]? oy,
        float[]? ix, float[]? iy, float[]? to, float[]? ti)
    {
        public double Time { get; } = time;
        public float[]? Start { get; init; } = start;
        public float[]? End { get; init; } = end;
        public bool Hold { get; } = hold;
        public float[]? Ox { get; } = ox;
        public float[]? Oy { get; } = oy;
        public float[]? Ix { get; } = ix;
        public float[]? Iy { get; } = iy;
        public float[]? To { get; } = to;
        public float[]? Ti { get; } = ti;
    }

    private AnimatedProperty ReadKeyframes(ref Utf8JsonReader r, ValueKind kind)
    {
        List<PendingKeyframe> keyframes = [];
        while (r.Read() && r.TokenType != JsonTokenType.EndArray)
        {
            if (r.TokenType != JsonTokenType.StartObject)
            {
                r.Skip();
                continue;
            }

            double t = 0;
            float[]? s = null, e = null, ox = null, oy = null, ix = null, iy = null, to = null, ti = null;
            bool hold = false;
            while (r.Read() && r.TokenType != JsonTokenType.EndObject)
            {
                if (r.ValueTextEquals("t"u8)) { JsonValues.Value(ref r); t = JsonValues.Number(ref r); }
                else if (r.ValueTextEquals("s"u8)) { JsonValues.Value(ref r); s = ReadStaticValue(ref r, kind); }
                else if (r.ValueTextEquals("e"u8)) { JsonValues.Value(ref r); e = ReadStaticValue(ref r, kind); }
                else if (r.ValueTextEquals("h"u8)) { JsonValues.Value(ref r); hold = JsonValues.Boolean(ref r); }
                else if (r.ValueTextEquals("o"u8)) { JsonValues.Value(ref r); (ox, oy) = ReadHandle(ref r); }
                else if (r.ValueTextEquals("i"u8)) { JsonValues.Value(ref r); (ix, iy) = ReadHandle(ref r); }
                else if (r.ValueTextEquals("to"u8)) { JsonValues.Value(ref r); to = JsonValues.Floats(ref r); }
                else if (r.ValueTextEquals("ti"u8)) { JsonValues.Value(ref r); ti = JsonValues.Floats(ref r); }
                else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
            }

            keyframes.Add(new PendingKeyframe(t, s, e, hold, ox, oy, ix, iy, to, ti));
        }

        if (keyframes.Count == 0)
            return new AnimatedProperty(kind == ValueKind.Shape ? [] : [0]);

        int dimension = 0;
        if (kind == ValueKind.Shape)
        {
            // Every keyframe of a path gets as many vertices as the longest, repeating its last vertex.
            foreach (PendingKeyframe k in keyframes)
                dimension = Math.Max(dimension, Math.Max(k.Start?.Length ?? 0, k.End?.Length ?? 0));
            for (int i = 0; i < keyframes.Count; i++)
            {
                PendingKeyframe k = keyframes[i];
                keyframes[i] = k with { Start = PadShape(k.Start, dimension), End = PadShape(k.End, dimension) };
            }
        }

        KeyframeBuilder builder = new();
        foreach (PendingKeyframe k in keyframes)
            builder.Add(k.Time, k.Start, k.End, k.Hold, k.Ox, k.Oy, k.Ix, k.Iy, k.To, k.Ti);
        return builder.Build(dimension, hasExpression: false);
    }

    private static float[]? PadShape(float[]? shape, int length)
    {
        if (shape is null || shape.Length >= length || shape.Length < 6)
            return shape;
        float[] padded = new float[length];
        shape.CopyTo(padded, 0);
        for (int at = shape.Length; at < length; at += 6)
        {
            padded[at] = shape[^6];
            padded[at + 1] = shape[^5];
        }

        return padded;
    }

    private static (float[]? X, float[]? Y) ReadHandle(ref Utf8JsonReader r)
    {
        if (r.TokenType != JsonTokenType.StartObject)
        {
            r.Skip();
            return (null, null);
        }

        float[]? x = null, y = null;
        while (r.Read() && r.TokenType != JsonTokenType.EndObject)
        {
            if (r.ValueTextEquals("x"u8)) { JsonValues.Value(ref r); x = JsonValues.Floats(ref r); }
            else if (r.ValueTextEquals("y"u8)) { JsonValues.Value(ref r); y = JsonValues.Floats(ref r); }
            else { JsonValues.Value(ref r); JsonValues.Skip(ref r); }
        }

        return (x, y);
    }
}
