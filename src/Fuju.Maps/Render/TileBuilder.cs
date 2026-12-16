namespace Fuju.Maps;

/// <summary>
/// Builds the display list of a decoded tile for the style's layers of its source: a <see cref="LayerBucket"/> per layer
/// shown at the tile's zoom, and the symbols the tile offers to placement.
/// </summary>
/// <remarks>
/// As in maplibre-gl-js v6.22.0, filters, layout properties and data-driven paint are evaluated at the tile's (overscaled)
/// zoom (src/source/vector_tile_source.ts loadTile: <c>zoom: tile.tileID.overscaledZ</c>; src/data/bucket/fill_bucket.ts
/// populate: <c>new EvaluationParameters(this.zoom)</c>), a layer is built when not hidden at that zoom with its minzoom
/// rounded down (src/source/worker_tile.ts: <c>layer.isHidden(this.zoom, true)</c>), and features are sorted by the sort
/// key, ascending and stable (fill_bucket.ts, line_bucket.ts, circle_bucket.ts populate).
/// </remarks>
internal sealed class TileBuilder
{
    private PathBuilder _path = new();
    private readonly List<float> _ring = [];
    private readonly List<float> _scratch = [];
    private readonly List<float> _piece = [];
    private List<float[]>? _pieces; // Kept for a line-gap-width or a line-pattern.
    private readonly List<int> _features = [];
    private readonly List<float> _keys = [];
    private readonly TileFeatureAccessor _accessor = new();
    private readonly EvaluationContext _context = new();
    private float[] _coordinates = new float[256];

    public BuiltTile Build(MapStyle style, string sourceId, OverscaledTileId id, VectorTile tile, ISymbolShaper? shaper)
    {
        List<LayerBucket> buckets = [];
        List<SymbolBucket> symbols = [];
        double zoom = id.OverscaledZ;
        _context.Style = style;
        _context.Zoom = zoom;
        foreach (StyleLayer layer in style.Layers)
        {
            if (layer.Source != sourceId || layer.SourceLayer is null || !layer.IsVisible || layer.IsUndrawn)
                continue;
            if (!double.IsInfinity(layer.MinZoom) && layer.MinZoom != 0 && zoom < Math.Floor(layer.MinZoom))
                continue;
            if (!double.IsInfinity(layer.MaxZoom) && layer.MaxZoom != 0 && zoom >= layer.MaxZoom)
                continue;
            if (tile.GetLayer(layer.SourceLayer) is not { } data)
                continue;

            switch (layer)
            {
                case FillStyleLayer fill when Select(fill, data, fill.SortKey, GeometryType.Polygon):
                    buckets.Add(BuildFill(fill, data));
                    break;
                case LineStyleLayer line when Select(line, data, line.SortKey, GeometryType.LineString, GeometryType.Polygon):
                    buckets.Add(BuildLine(line, data));
                    break;
                case CircleStyleLayer circle when Select(circle, data, circle.SortKey, GeometryType.Point):
                    buckets.Add(BuildCircle(circle, data));
                    break;
                case SymbolStyleLayer symbol when Select(symbol, data, symbol.SortKey, GeometryType.Point, GeometryType.LineString, GeometryType.Polygon):
                    if (SymbolBucket.Build(symbol, data, _features.ToArray(), _keys.ToArray(), id, _context, _accessor, shaper) is { } bucket)
                        symbols.Add(bucket);
                    break;
            }
        }

        _context.Feature = null;
        return new BuiltTile(id, tile, buckets.ToArray(), symbols.ToArray());
    }

    /// <summary>Gathers the features of the given types that pass the filter, sorted by the sort key.</summary>
    private bool Select(StyleLayer layer, VectorTileLayer data, PropertyValue<float> sortKey, GeometryType a, GeometryType b = GeometryType.Unknown, GeometryType c = GeometryType.Unknown)
    {
        _features.Clear();
        _keys.Clear();
        bool sorted = sortKey.IsSet;
        for (int i = 0; i < data.FeatureCount; i++)
        {
            GeometryType type = data.GetGeometryType(i);
            if (type != a && type != b && type != c)
                continue;
            _accessor.MoveTo(data, i);
            _context.Feature = _accessor;
            if (!layer.Passes(_context))
                continue;
            _features.Add(i);
            _keys.Add(sorted ? sortKey.EvaluateFeature(_context) : 0);
        }

        if (sorted && _features.Count > 1)
        {
            // A stable sort: features with equal keys keep the tile's order, as Array.prototype.sort does.
            int[] order = new int[_features.Count];
            for (int i = 0; i < order.Length; i++)
                order[i] = i;
            float[] keys = _keys.ToArray();
            Array.Sort(order, (x, y) => keys[x] != keys[y] ? keys[x].CompareTo(keys[y]) : x.CompareTo(y));
            int[] features = _features.ToArray();
            for (int i = 0; i < order.Length; i++)
            {
                _features[i] = features[order[i]];
                _keys[i] = keys[order[i]];
            }
        }

        return _features.Count > 0;
    }

    private void MoveTo(VectorTileLayer data, int feature)
    {
        _accessor.MoveTo(data, feature);
        _context.Feature = _accessor;
    }

    private ReadOnlySpan<float> Scaled(VectorTileLayer data, ReadOnlySpan<int> part)
    {
        if (_coordinates.Length < part.Length)
            _coordinates = new float[Math.Max(part.Length, _coordinates.Length * 2)];
        float f = (float)TileClip.Extent / data.Extent;
        for (int i = 0; i < part.Length; i++)
            _coordinates[i] = part[i] * f;
        return _coordinates.AsSpan(0, part.Length);
    }

    // ---- Fills ----

    private FillBucket BuildFill(FillStyleLayer layer, VectorTileLayer data)
    {
        List<FillBucket.Run> runs = [];
        PaintSlot<string> pattern = default;
        bool outline = !layer.Pattern.IsSet && layer.Antialias.Evaluate(_context.Zoom, _context) && layer.HasOutlineColor;
        PaintSlot<Color> color = default, outlineColor = default;
        PaintSlot<float> opacity = default;
        bool open = false;
        foreach (int feature in _features)
        {
            MoveTo(data, feature);
            PaintSlot<Color> c = layer.Color.Capture(_context);
            PaintSlot<float> o = layer.Opacity.Capture(_context);
            PaintSlot<Color> oc = layer.OutlineColor.Capture(_context);
            PaintSlot<string> image = layer.Pattern.Capture(_context);
            if (open && !(layer.Color.Same(c, color) && layer.Opacity.Same(o, opacity) && layer.OutlineColor.Same(oc, outlineColor) && layer.Pattern.Same(image, pattern)))
            {
                CloseFill(runs, outline, color, opacity, outlineColor, layer.Pattern.IsSet, pattern);
                open = false;
            }

            if (!open)
            {
                _path.Clear();
                (color, opacity, outlineColor, open, pattern) = (c, o, oc, true, image);
            }

            AddPolygon(data, feature);
        }

        if (open)
            CloseFill(runs, outline, color, opacity, outlineColor, layer.Pattern.IsSet, pattern);
        return new FillBucket(layer, data, _features.ToArray(), runs.ToArray());
    }

    private void CloseFill(List<FillBucket.Run> runs, bool outline, PaintSlot<Color> color, PaintSlot<float> opacity,
        PaintSlot<Color> outlineColor, bool patterned, PaintSlot<string> pattern)
    {
        // A bitmap brush draws a PathBuilder. Keep this one intact for the run and reuse the builder
        // for solid paths, which are retained by Fuju as VectorPaths.
        if (patterned)
        {
            _path.FillRule = FillRule.NonZero;
            runs.Add(new FillBucket.Run(null, null, color, opacity, outlineColor, _path, pattern));
            _path = new PathBuilder();
            return;
        }
        RetainedPath fill = new(_path);
        RetainedPath? stroke = outline ? new RetainedPath(_path) : null;
        runs.Add(new FillBucket.Run(fill, stroke, color, opacity, outlineColor, null, default));
    }

    /// <summary>
    /// Adds a feature's rings, clipped to the buffered tile, each exterior ring turning the way MVT 2.1 §4.3.4.4 has it
    /// (positive area) and each interior ring the other way, so that under the non-zero rule a hole stays open and
    /// overlapping features add up whatever the tile's version wrote (version 1 tiles may have them reversed).
    /// </summary>
    private void AddPolygon(VectorTileLayer data, int feature)
    {
        (int first, int count) = data.GetParts(feature);
        for (int p = first; p < first + count; p++)
        {
            ReadOnlySpan<float> ring = Scaled(data, data.GetPart(p));
            _ring.Clear();
            int n = ring.Length;
            if (n >= 4 && ring[0] == ring[n - 2] && ring[1] == ring[n - 1])
                n -= 2; // A closing point repeated.
            for (int i = 0; i < n; i++)
                _ring.Add(ring[i]);
            TileClip.ClipRing(_ring, _scratch);
            if (_ring.Count < 6)
                continue;
            double area = TileClip.SignedArea(_ring);
            if (area == 0)
                continue;
            bool reverse = data.StartsPolygon(p) ? area < 0 : area > 0;
            int m = _ring.Count / 2;
            for (int i = 0; i < m; i++)
            {
                int k = reverse ? m - 1 - i : i;
                if (i == 0)
                    _path.MoveTo(_ring[k * 2], _ring[(k * 2) + 1]);
                else
                    _path.LineTo(_ring[k * 2], _ring[(k * 2) + 1]);
            }

            _path.Close();
        }
    }

    // ---- Lines ----

    /// <summary>Whether two features keep the same dash lengths: arrays compared by their values, at every zoom stop.</summary>
    private static bool SameLengths(in PaintSlot<float[]> a, in PaintSlot<float[]> b)
    {
        if (a.Stops is null || b.Stops is null)
            return a.Stops == b.Stops && (a.Value ?? []).AsSpan().SequenceEqual(b.Value ?? []);
        if (a.Stops.Length != b.Stops.Length)
            return false;
        for (int i = 0; i < a.Stops.Length; i++)
        {
            if (!a.Stops[i].AsSpan().SequenceEqual(b.Stops[i]))
                return false;
        }

        return true;
    }

    private LineBucket BuildLine(LineStyleLayer layer, VectorTileLayer data)
    {
        List<LineBucket.Run> runs = [];
        StrokeCap cap = layer.Cap.Evaluate(_context.Zoom, _context) switch { 1 => StrokeCap.Round, 2 => StrokeCap.Square, _ => StrokeCap.Butt };
        float miter = layer.MiterLimit.Evaluate(_context.Zoom, _context);
        PaintSlot<Color> color = default;
        PaintSlot<float> width = default, opacity = default, gapSlot = default;
        PaintSlot<float[]> dashSlot = default;
        PaintSlot<string> pattern = default;
        StrokeJoin join = StrokeJoin.Miter;
        bool open = false;
        bool gap = !layer.GapWidth.IsConstant || layer.GapWidth.Constant > 0;
        bool dashed = !layer.Pattern.IsSet && layer.DashArray.IsSet;
        _pieces = gap || layer.Pattern.IsSet ? [] : null;
        foreach (int feature in _features)
        {
            MoveTo(data, feature);
            PaintSlot<Color> c = layer.Color.Capture(_context);
            PaintSlot<float> w = layer.Width.Capture(_context);
            PaintSlot<float> o = layer.Opacity.Capture(_context);
            PaintSlot<float> g = layer.GapWidth.Capture(_context);
            PaintSlot<string> image = layer.Pattern.Capture(_context);
            PaintSlot<float[]> d = dashed ? layer.DashArray.Capture(_context) : default;
            StrokeJoin j = layer.Join.EvaluateFeature(_context) switch { 0 => StrokeJoin.Bevel, 1 => StrokeJoin.Round, _ => StrokeJoin.Miter };
            if (open && !(layer.Color.Same(c, color) && layer.Width.Same(w, width) && layer.Opacity.Same(o, opacity) && layer.GapWidth.Same(g, gapSlot) && j == join &&
                SameLengths(d, dashSlot) && layer.Pattern.Same(image, pattern)))
            {
                runs.Add(new LineBucket.Run(layer.Pattern.IsSet ? null : new RetainedPath(_path), color, width, opacity, join, TakePieces(), gapSlot, dashSlot, dashed ? new LineDash() : null, pattern));
                open = false;
            }

            if (!open)
            {
                _path.Clear();
                (color, width, opacity, join, open, gapSlot, dashSlot, pattern) = (c, w, o, j, true, g, d, image);
            }

            AddLine(data, feature);
        }

        if (open)
            runs.Add(new LineBucket.Run(layer.Pattern.IsSet ? null : new RetainedPath(_path), color, width, opacity, join, TakePieces(), gapSlot, dashSlot, dashed ? new LineDash() : null, pattern));
        _pieces = null;
        return new LineBucket(layer, data, _features.ToArray(), runs.ToArray(), cap, miter);
    }

    /// <summary>Adds a feature's lines (or a polygon's rings, as a line layer draws them, closed), clipped to the buffered tile.</summary>
    private void AddLine(VectorTileLayer data, int feature)
    {
        (int first, int count) = data.GetParts(feature);
        bool polygon = data.GetGeometryType(feature) == GeometryType.Polygon;
        for (int p = first; p < first + count; p++)
        {
            ReadOnlySpan<float> line = Scaled(data, data.GetPart(p));
            if (polygon)
            {
                // A ring as a line: closed again at its first point (line_bucket.ts addLine with isPolygon).
                float[] closed = new float[line.Length + 2];
                line.CopyTo(closed);
                closed[^2] = line[0];
                closed[^1] = line[1];
                line = closed;
            }

            TileClip.ClipLine(line, _piece, AddPiece);
        }
    }

    private float[][]? TakePieces()
    {
        if (_pieces is null)
            return null;
        float[][] pieces = _pieces.ToArray();
        _pieces.Clear();
        return pieces;
    }

    private void AddPiece(List<float> piece)
    {
        _pieces?.Add(piece.ToArray());
        _path.MoveTo(piece[0], piece[1]);
        for (int i = 2; i < piece.Count; i += 2)
            _path.LineTo(piece[i], piece[i + 1]);
    }

    // ---- Circles ----

    private CircleBucket BuildCircle(CircleStyleLayer layer, VectorTileLayer data)
    {
        List<CircleBucket.Circle> circles = [];
        foreach (int feature in _features)
        {
            MoveTo(data, feature);
            (int first, int count) = data.GetParts(feature);
            for (int p = first; p < first + count; p++)
            {
                ReadOnlySpan<float> points = Scaled(data, data.GetPart(p));
                for (int i = 0; i + 1 < points.Length; i += 2)
                {
                    float x = points[i], y = points[i + 1];

                    // circle_bucket.ts addFeature: points outside the tile are left to the tile they are in.
                    if (x < 0 || x >= TileClip.Extent || y < 0 || y >= TileClip.Extent)
                        continue;
                    circles.Add(new CircleBucket.Circle(x, y,
                        layer.Radius.Capture(_context), layer.Color.Capture(_context), layer.Opacity.Capture(_context),
                        layer.StrokeWidth.Capture(_context), layer.StrokeColor.Capture(_context), layer.StrokeOpacity.Capture(_context)));
                }
            }
        }

        return new CircleBucket(layer, data, _features.ToArray(), circles.ToArray());
    }
}

/// <summary>A tile ready to draw: its display list, per style layer, and its symbols.</summary>
internal sealed class BuiltTile(OverscaledTileId id, VectorTile tile, LayerBucket[] buckets, SymbolBucket[] symbols)
{
    public OverscaledTileId Id { get; } = id;

    public VectorTile Tile { get; } = tile;

    /// <summary>The buckets in the style's order.</summary>
    public LayerBucket[] Buckets { get; } = buckets;

    public SymbolBucket[] Symbols { get; } = symbols;

    /// <summary>The bucket of a style layer, or null.</summary>
    public LayerBucket? BucketOf(StyleLayer layer)
    {
        foreach (LayerBucket bucket in Buckets)
        {
            if (bucket.Layer == layer)
                return bucket;
        }

        return null;
    }
}
