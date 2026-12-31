namespace Fuju.Maps;

/// <summary>
/// Keeps a map's tiles and labels for its camera and draws them: the cover of each source, the tile stores, the display
/// lists, the label placement, and the frame. Nothing here is a node, so that it can be driven by tests directly.
/// </summary>
/// <remarks>
/// Layers are drawn in the style's order, each tile's part cut to the tile's square, as maplibre-gl-js v6.22.0 cuts each
/// tile with the stencil (src/webgl/draw/draw_fill.ts, draw_line.ts); circles and labels are not cut
/// (draw_circle.ts). Consecutive layers that are cut share one clip per tile, as tiles do not overlap. With no bearing
/// the squares' edges are snapped to device pixels, so neighbouring tiles meet without a seam; under a bearing they are
/// grown by half a pixel.
/// </remarks>
internal sealed class MapRenderer
{
    private readonly MapTransform _transform;
    private readonly TileBuilder _builder = new();
    private readonly SymbolPlacement _placement = new();
    private readonly EvaluationContext _evaluation = new();
    private readonly List<OverscaledTileId> _cover = [];
    private readonly List<TileStore> _stores = [];
    private readonly List<List<RenderTile>> _tiles = [];
    private readonly List<RenderTile> _allTiles = [];
    private MapStyle? _style;
    private MapTileLoader? _loader;
    private ISymbolShaper? _shaper;
    private int _placedVersion = -1;
    private bool _tilesChanged = true;
    private double _placedZoom = double.NaN, _placedBearing = double.NaN;
    private float _placedWidth, _placedHeight;

    public MapRenderer(MapTransform transform) => _transform = transform;

    /// <summary>Raised when a tile arrives: the map should update and paint again.</summary>
    public event Action? Changed;

    public MapStyle? Style => _style;

    public MapTransform Transform => _transform;

    public SymbolPlacement Placement => _placement;

    /// <summary>The stores of the style's vector sources.</summary>
    public IReadOnlyList<TileStore> Stores => _stores;

    /// <summary>The tiles drawn in the last update, of every source.</summary>
    public IReadOnlyList<RenderTile> Tiles => _allTiles;

    /// <summary>Whether tile decoding runs on the thread pool (off in tests).</summary>
    public bool DecodesInBackground
    {
        get => _decodesInBackground;
        set
        {
            _decodesInBackground = value;
            foreach (TileStore store in _stores)
                store.DecodesInBackground = value;
        }
    }

    private bool _decodesInBackground = true;

    public ISymbolShaper? Shaper
    {
        get => _shaper;
        set
        {
            if (_shaper == value)
                return;
            _shaper = value;
            Rebuild();
        }
    }

    public void SetStyle(MapStyle? style, MapTileLoader? loader)
    {
        if (ReferenceEquals(style, _style) && loader == _loader)
            return;
        if (_style is not null)
        {
            _style.SourceChanged -= OnSourceChanged;
            _style.SpritesChanged -= OnSpritesChanged;
        }
        _style = style;
        _evaluation.Style = style;
        _loader = loader;
        if (style is not null)
        {
            style.SourceChanged += OnSourceChanged;
            style.SpritesChanged += OnSpritesChanged;
        }
        Rebuild();
    }

    private void OnSpritesChanged()
    {
        foreach (TileStore store in _stores)
            store.InvalidateBuckets();
        OnTileChanged();
    }

    private void OnSourceChanged(MapSource source) => Rebuild();

    private void Rebuild()
    {
        foreach (TileStore store in _stores)
        {
            store.Changed -= OnTileChanged;
            store.Clear();
        }

        _stores.Clear();
        _tiles.Clear();
        _allTiles.Clear();
        _tilesChanged = true;
        if (_style is null)
            return;
        foreach (MapSource source in _style.Sources)
        {
            if (source.Kind != MapSourceKind.Vector)
                continue;
            TileStore store = new(source, Build) { DecodesInBackground = DecodesInBackground, Loader = _loader };
            store.Changed += OnTileChanged;
            _stores.Add(store);
            _tiles.Add([]);
        }
    }

    private BuiltTile Build(MapSource source, OverscaledTileId id, VectorTile tile) =>
        _builder.Build(_style!, source.Id, id, tile, _shaper);

    private void OnTileChanged()
    {
        _tilesChanged = true;
        Changed?.Invoke();
    }

    /// <summary>
    /// Brings the tiles and labels up to the camera: asks for the tiles in view, picks what to draw, and places the labels
    /// again when the zoom, the bearing, the size or the tiles changed. Allocates nothing for a pan over loaded tiles.
    /// </summary>
    public void Update()
    {
        if (_style is null || _transform.Width <= 0 || _transform.Height <= 0)
            return;
        _allTiles.Clear();
        for (int i = 0; i < _stores.Count; i++)
        {
            TileStore store = _stores[i];
            List<RenderTile> tiles = _tiles[i];
            int before = tiles.Count;
            TileCover.Compute(_transform, store.Source.Range, 0, _cover);
            store.Update(_cover, tiles);
            if (!_tilesChanged && !SameTiles(tiles, before))
                _tilesChanged = true;
            foreach (RenderTile tile in tiles)
                _allTiles.Add(tile);
        }

        _evaluation.Zoom = _transform.Zoom;
        _evaluation.Feature = null;
        if (_tilesChanged || _placedZoom != _transform.Zoom || _placedBearing != _transform.Bearing ||
            _placedWidth != _transform.Width || _placedHeight != _transform.Height)
        {
            _placement.Place(_allTiles, _transform, _style.Layers, _evaluation);
            _tilesChanged = false;
            _placedZoom = _transform.Zoom;
            _placedBearing = _transform.Bearing;
            _placedWidth = _transform.Width;
            _placedHeight = _transform.Height;
            _placedVersion = _transform.Version;
        }
    }

    // The tiles kept from the last update, to tell whether the set changed; compared by reference and square.
    private RenderTile[] _previous = [];

    private bool SameTiles(List<RenderTile> tiles, int before)
    {
        bool same = tiles.Count == before && _previous.Length >= tiles.Count;
        if (same)
        {
            for (int i = 0; i < tiles.Count; i++)
            {
                if (!ReferenceEquals(_previous[i].Tile, tiles[i].Tile) || _previous[i].Square != tiles[i].Square || _previous[i].Wrap != tiles[i].Wrap)
                {
                    same = false;
                    break;
                }
            }
        }

        if (!same)
        {
            if (_previous.Length < tiles.Count)
                _previous = new RenderTile[Math.Max(tiles.Count, _previous.Length * 2)];
            tiles.CopyTo(_previous);
        }

        return same;
    }

    // ---- Drawing ----

    /// <summary>Draws the map into a node of the transform's size.</summary>
    public void Paint(PaintContext context)
    {
        if (_style is null)
            return;
        double zoom = _transform.Zoom;
        _evaluation.Zoom = zoom;
        _evaluation.Feature = null;
        IReadOnlyList<StyleLayer> layers = _style.Layers;
        int i = 0;
        while (i < layers.Count)
        {
            StyleLayer layer = layers[i];
            if (!layer.ShowsAt(zoom) || layer.IsUndrawn)
            {
                i++;
                continue;
            }

            switch (layer.Type)
            {
                case StyleLayerType.Background:
                    PaintBackground(context, (BackgroundStyleLayer)layer);
                    i++;
                    break;
                case StyleLayerType.Fill:
                case StyleLayerType.Line:
                    int end = i + 1;
                    while (end < layers.Count && layers[end].Type is StyleLayerType.Fill or StyleLayerType.Line or StyleLayerType.Raster)
                        end++;
                    PaintClipped(context, i, end);
                    i = end;
                    break;
                case StyleLayerType.Circle:
                    PaintUnclipped(context, layer);
                    i++;
                    break;
                case StyleLayerType.Symbol:
                    PaintLabels(context, (SymbolStyleLayer)layer);
                    i++;
                    break;
                default:
                    i++;
                    break;
            }
        }
    }

    private void PaintBackground(PaintContext context, BackgroundStyleLayer layer)
    {
        Color color = layer.Color.Evaluate(_transform.Zoom, _evaluation);
        float opacity = Math.Clamp(layer.Opacity.Evaluate(_transform.Zoom, _evaluation), 0, 1);
        if (layer.Pattern.IsSet)
        {
            double zoom = _transform.Zoom;
            if (_style!.Image(layer.Pattern.Evaluate(Math.Floor(zoom), _evaluation)) is { } cell)
            {
                (double cx, double cy) = _transform.CenterWorld;
                Point middle = new(_transform.Width / 2, _transform.Height / 2);
                var turn = AffineTransform.CreateRotation((float)(-_transform.Bearing * Math.PI / 180), middle);
                var brush = cell.Pattern(cx - middle.X, cy - middle.Y, zoom, 1, opacity, turn);
                context.FillRect(new Rect(0, 0, _transform.Width, _transform.Height), brush);
            }
            return;
        }
        if (color.A * opacity > 0)
            context.FillRect(new Rect(0, 0, _transform.Width, _transform.Height), color.WithAlpha(color.A * opacity));
    }

    /// <summary>The map's upright frame: the screen turned back by the bearing about the centre.</summary>
    private PaintContext.TransformState PushUpright(PaintContext context, out bool turned)
    {
        turned = _transform.Bearing != 0;
        if (!turned)
            return default;
        AffineTransform rotation = AffineTransform.CreateRotation((float)(-_transform.Bearing * Math.PI / 180), new Point(_transform.Width / 2, _transform.Height / 2));
        return context.PushTransform(rotation);
    }

    /// <summary>Where a tile's point (0, 0) is in the upright frame, and its pixels per tile unit.</summary>
    private (Point Origin, float Scale) Place(TileId tile, int wrap)
    {
        double tileWorld = _transform.WorldSize / (1L << tile.Z);
        (double cx, double cy) = _transform.CenterWorld;
        double x = ((tile.X + ((double)wrap * (1L << tile.Z))) * tileWorld) - cx + (_transform.Width / 2.0);
        double y = (tile.Y * tileWorld) - cy + (_transform.Height / 2.0);
        return (new Point((float)x, (float)y), (float)(tileWorld / TileClip.Extent));
    }

    private Rect SquareRect(TileId square, int wrap, float deviceScale, bool turned)
    {
        (Point origin, float scale) = Place(square, wrap);
        float size = scale * TileClip.Extent;
        if (turned)
            return new Rect(origin.X - 0.5f, origin.Y - 0.5f, size + 1, size + 1);
        float s = deviceScale > 0 ? deviceScale : 1;
        float x0 = MathF.Round(origin.X * s) / s, y0 = MathF.Round(origin.Y * s) / s;
        float x1 = MathF.Round((origin.X + size) * s) / s, y1 = MathF.Round((origin.Y + size) * s) / s;
        return new Rect(x0, y0, x1 - x0, y1 - y0);
    }

    private void PaintClipped(PaintContext context, int first, int end)
    {
        IReadOnlyList<StyleLayer> layers = _style!.Layers;
        PaintContext.TransformState state = PushUpright(context, out bool turned);
        foreach (RenderTile render in _allTiles)
        {
            BuiltTile tile = render.Tile;
            bool any = false;
            for (int l = first; l < end && !any; l++)
                any = layers[l].ShowsAt(_transform.Zoom) && tile.BucketOf(layers[l]) is not null;
            if (!any)
                continue;
            Rect clip = SquareRect(render.Square, render.Wrap, context.Scale, turned);
            if (!context.PushClip(clip, default))
                continue;
            (Point origin, float scale) = Place(tile.Id.Canonical, render.Wrap);
            TileId canonical = tile.Id.Canonical;
            double world = _transform.WorldSize, tileSize = world / (1L << canonical.Z);
            TileView view = new(context, origin, scale, _transform.Zoom, _evaluation,
                canonical.X * tileSize + render.Wrap * world, canonical.Y * tileSize);
            for (int l = first; l < end; l++)
            {
                if (layers[l].ShowsAt(_transform.Zoom) && !layers[l].IsUndrawn && tile.BucketOf(layers[l]) is { } bucket)
                    bucket.Draw(view);
            }

            context.PopClip();
        }

        if (turned)
            context.PopTransform(state);
    }

    private void PaintUnclipped(PaintContext context, StyleLayer layer)
    {
        PaintContext.TransformState state = PushUpright(context, out bool turned);
        foreach (RenderTile render in _allTiles)
        {
            // A stand-in draws circles in the square it stands in for only.
            if (render.Tile.BucketOf(layer) is not { } bucket)
                continue;
            bool standIn = render.Tile.Id.Canonical != render.Square;
            if (standIn && !context.PushClip(SquareRect(render.Square, render.Wrap, context.Scale, turned), default))
                continue;
            (Point origin, float scale) = Place(render.Tile.Id.Canonical, render.Wrap);
            bucket.Draw(new TileView(context, origin, scale, _transform.Zoom, _evaluation));
            if (standIn)
                context.PopClip();
        }

        if (turned)
            context.PopTransform(state);
    }

    private void PaintIcons(PaintContext context, SymbolStyleLayer layer)
    {
        double world = _transform.WorldSize;
        PaintFrame<float> opacity = layer.IconOpacity.Prepare(_transform.Zoom, _evaluation);
        PaintFrame<Color> color = layer.IconColor.Prepare(_transform.Zoom, _evaluation);
        foreach (LabelState state in _placement.Labels)
        {
            if (state.Bucket.Layer != layer || state.IconOpacity <= 0 || state.Instance.Icon is not { } icon ||
                icon.Cell.Bitmap.IsDisposed || state.IconBounds.IsEmpty)
                continue;
            float alpha = Math.Clamp(layer.IconOpacity.Resolve(icon.Opacity, opacity), 0, 1) * state.IconOpacity;
            if (alpha <= 0)
                continue;
            (double sx, double sy) = _transform.WorldToScreen(state.WorldX * world, state.WorldY * world);
            Point anchor = new((float)sx, (float)sy);
            Rect destination = state.IconBounds.Offset(anchor.X, anchor.Y);
            SpriteCell cell = icon.Cell;
            Bitmap image = cell.Sdf ? cell.Mask() : cell.Bitmap;
            Rect source = cell.Sdf ? new Rect(0, 0, image.Width, image.Height) : cell.Source;
            Color tint = cell.Sdf ? layer.IconColor.Resolve(icon.Color, color) : Color.White;
            PaintContext.TransformState saved = default;
            if (state.IconAngle != 0)
                saved = context.PushTransform(AffineTransform.CreateRotation(state.IconAngle, anchor));
            context.DrawImage(image, source, destination, default, tint.WithAlpha(alpha * tint.A));
            if (state.IconAngle != 0)
                context.PopTransform(saved);
        }
    }

    private void PaintLabels(PaintContext context, SymbolStyleLayer layer)
    {
        if (layer.IconImage.IsSet)
            PaintIcons(context, layer);
        if (!layer.TextField.IsSet)
            return;
        double zoom = _transform.Zoom;
        double world = _transform.WorldSize;
        PaintFrame<Color> colorFrame = layer.TextColor.Prepare(zoom, _evaluation);
        PaintFrame<float> opacityFrame = layer.TextOpacity.Prepare(zoom, _evaluation);
        PaintFrame<Color> haloColorFrame = layer.TextHaloColor.Prepare(zoom, _evaluation);
        PaintFrame<float> haloWidthFrame = layer.TextHaloWidth.Prepare(zoom, _evaluation);
        PaintFrame<float> haloBlurFrame = layer.TextHaloBlur.Prepare(zoom, _evaluation);
        foreach (LabelState state in _placement.Labels)
        {
            if (state.Bucket.Layer != layer || state.TextOpacity <= 0 || state.TextScale <= 0 || state.Instance.Label is not { } label)
                continue;
            SymbolInstance instance = state.Instance;
            Color color = layer.TextColor.Resolve(instance.Color, colorFrame);
            float alpha = Math.Clamp(layer.TextOpacity.Resolve(instance.Opacity, opacityFrame), 0, 1) * state.TextOpacity;
            if (color.A * alpha <= 0)
                continue;
            color = color.WithAlpha(color.A * alpha);
            (double sx, double sy) = _transform.WorldToScreen(state.WorldX * world, state.WorldY * world);
            float angle = state.TextAngle;
            float scale = state.TextScale;
            Point anchor = new((float)sx, (float)sy);
            LineLabel? along = state.Along is { IsStraight: false, GlyphCount: > 0 } bent ? bent : null;
            bool transformed = along is null && (angle != 0 || scale != 1);
            PaintContext.TransformState saved = default;
            if (transformed)
            {
                AffineTransform map = AffineTransform.CreateScale(scale, anchor).Then(AffineTransform.CreateRotation(angle, anchor));
                saved = context.PushTransform(map);
            }

            // MapLibre's text-halo-width is the part outside the glyph, so the stroke centred on the outline is twice it, drawn
            // under the fill (Fuju docs/guide/text.md, "Strokes and text as a shape"). text-halo-blur fades the halo's edge over
            // about 2.4 times its value (maplibre-gl-js src/shaders/symbol_sdf.fragment.glsl: a smoothstep 2 * 1.19 * blur
            // wide), whose rise a Gaussian of half the blur matches; a blurred halo is the glyphs' stroke blurred.
            Color haloColor = layer.TextHaloColor.Resolve(instance.HaloColor, haloColorFrame);
            float haloWidth = layer.TextHaloWidth.Resolve(instance.HaloWidth, haloWidthFrame);
            float haloBlur = layer.TextHaloBlur.Resolve(instance.HaloBlur, haloBlurFrame);
            if (haloColor.A > 0 && haloWidth > 0)
            {
                haloColor = haloColor.WithAlpha(haloColor.A * alpha);
                if (along is not null)
                {
                    if (_shaper is not null)
                        along.PaintHalo(context, label, _shaper, anchor, haloColor, 2 * haloWidth, haloBlur / 2);
                }
                else if (haloBlur > 0)
                {
                    TextStroke stroke = new TextStroke(haloColor, 2 * haloWidth / scale).Blurred(haloBlur / 2 / scale);
                    foreach (LabelLine line in label.Lines)
                        context.DrawGlyphs(line.Glyphs, new Point(anchor.X + line.X, anchor.Y + line.Baseline), label.Size, Color.Transparent, in stroke);
                }
                else if (_shaper is not null && label.Halo(_shaper) is { } halo)
                {
                    halo.Stroke(context, anchor, 1, haloColor, 2 * haloWidth / scale, StrokeJoin.Round, StrokeCap.Round, 2);
                }
            }

            if (along is not null)
            {
                PaintAlongLine(context, label, along, anchor, color);
                continue;
            }

            foreach (LabelLine line in label.Lines)
                context.DrawGlyphs(line.Glyphs, new Point(anchor.X + line.X, anchor.Y + line.Baseline), label.Size, color);
            if (transformed)
                context.PopTransform(saved);
        }
    }

    private AffineTransform[] _glyphPlaces = []; // The transforms of one label's glyphs at its anchor's place in this frame.

    /// <summary>Draws a label along a bend, each glyph turned with the line under it.</summary>
    private void PaintAlongLine(PaintContext context, ShapedLabel label, LineLabel along, Point anchor, Color color)
    {
        ReadOnlySpan<AffineTransform> transforms = along.Transforms;
        if (_glyphPlaces.Length < transforms.Length)
            _glyphPlaces = new AffineTransform[Math.Max(transforms.Length, _glyphPlaces.Length * 2)];
        for (int i = 0; i < transforms.Length; i++)
        {
            AffineTransform t = transforms[i];
            _glyphPlaces[i] = new AffineTransform(t.M11, t.M12, t.M21, t.M22, t.OffsetX + anchor.X, t.OffsetY + anchor.Y);
        }

        int first = 0;
        foreach (LabelLine line in label.Lines)
        {
            context.DrawGlyphs(line.Glyphs, _glyphPlaces.AsSpan(first, line.Glyphs.Length), label.Size, color);
            first += line.Glyphs.Length;
        }
    }

    /// <summary>Moves the labels' fades; whether any still moves.</summary>
    public bool Fade(TimeSpan now, bool reduceMotion) => _placement.Fade(now, reduceMotion);

    // ---- Queries ----

    /// <summary>The features drawn under a point of the map, top first, at most one per feature and layer.</summary>
    public List<MapFeature> QueryFeatures(Point point, float radius)
    {
        List<MapFeature> found = [];
        if (_style is null)
            return found;
        double zoom = _transform.Zoom;
        (double wx, double wy) = _transform.ScreenToWorld(point.X, point.Y);
        double world = _transform.WorldSize;
        for (int l = _style.Layers.Count - 1; l >= 0; l--)
        {
            StyleLayer layer = _style.Layers[l];
            if (!layer.ShowsAt(zoom) || layer.IsUndrawn || layer.Type == StyleLayerType.Background)
                continue;
            if (layer is SymbolStyleLayer symbols)
            {
                QueryLabels(symbols, point, found);
                continue;
            }

            foreach (RenderTile render in _allTiles)
            {
                if (render.Tile.BucketOf(layer) is not { } bucket)
                    continue;
                TileId c = render.Tile.Id.Canonical;
                double tileWorld = world / (1L << c.Z);
                double ox = (c.X + ((double)render.Wrap * (1L << c.Z))) * tileWorld, oy = c.Y * tileWorld;
                if (!InSquare(render.Square, render.Wrap, wx / world, wy / world))
                    continue;
                float unitsPerPixel = (float)(TileClip.Extent / tileWorld);
                float tx = (float)((wx - ox) * unitsPerPixel), ty = (float)((wy - oy) * unitsPerPixel);
                FeatureHit.Collect(bucket, tx, ty, radius * unitsPerPixel, unitsPerPixel, zoom, _evaluation, found);
            }
        }

        _evaluation.Feature = null;
        return found;
    }

    private void QueryLabels(SymbolStyleLayer layer, Point point, List<MapFeature> found)
    {
        double world = _transform.WorldSize;
        foreach (LabelState state in _placement.Labels)
        {
            if (state.Bucket.Layer != layer || !state.Placed)
                continue;
            (double sx, double sy) = _transform.WorldToScreen(state.WorldX * world, state.WorldY * world);
            float dx = point.X - (float)sx, dy = point.Y - (float)sy;
            if ((state.TextPlaced && (state.Along?.Contains(dx, dy) ?? Contains(state.TextBounds, dx, dy, state.TextAngle))) ||
                (state.IconPlaced && Contains(state.IconBounds, dx, dy, state.IconAngle)))
                MapFeature.AddOnce(found, new MapFeature(layer.Id, state.Bucket.Data, state.Instance.Feature));
        }
    }

    private static bool Contains(Rect bounds, float dx, float dy, float angle)
    {
        float cos = MathF.Cos(-angle), sin = MathF.Sin(-angle);
        return bounds.Contains(new Point((dx * cos) - (dy * sin), (dx * sin) + (dy * cos)));
    }

    private static bool InSquare(TileId square, int wrap, double x, double y)
    {
        double n = 1L << square.Z;
        double tx = (x * n) - ((double)wrap * n), ty = y * n;
        return tx >= square.X && tx < square.X + 1 && ty >= square.Y && ty < square.Y + 1;
    }
}
