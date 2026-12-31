namespace Fuju.Maps;

/// <summary>
/// Places the labels of the tiles in view: which show and which give way, across tiles and layers, with the order of
/// maplibre-gl-js v6.22.0: symbol layers from the top of the style down (src/style/pauseable_placement.ts), and in a
/// layer the labels by <c>symbol-sort-key</c> across tiles when it is set (placement.ts getBucketParts with
/// sortAcrossTiles), else tile by tile (in the order of src/tile/tile_manager_in_view_tiles.ts getRenderableIds for
/// symbol layers: lower zoom first, then by the tile's position turned with the bearing, bottom and right first), each in
/// its own order. Text and icons have separate padded boxes, overlap rules and fades
/// (collision_index.ts placeCollisionBox, placement.ts).
/// </summary>
/// <remarks>
/// <para>
/// The order is a function of the tiles and the camera alone: tiles are taken in the order of their ids, never in the
/// order they arrived, so the same view places the same labels however its tiles loaded. A pan moves every label by the
/// same amount, which changes no overlap, so a placement is made again only when the zoom, the bearing, the size or the
/// tiles change; within it a label keeps its state, and the labels that stay in view never flicker.
/// </para>
/// <para>
/// A label that appears or goes fades over 300 ms (maplibre-gl-js src/ui/map.ts <c>fadeDuration: 300</c>), at once under
/// reduced motion. A label is the same label across placements, tiles and zoom levels when its layer, text and icon are the
/// same and its anchor is within a few pixels (as src/symbol/cross_tile_symbol_index.ts matches symbols by key and
/// position), so that it keeps its opacity as tiles change.
/// </para>
/// <para>
/// Boxes are upright rectangles: a label along a line has one for each letter where it lies on the line, where MapLibre
/// has circles along the line.
/// </para>
/// </remarks>
internal sealed class SymbolPlacement
{
    private static readonly TimeSpan s_fade = TimeSpan.FromMilliseconds(300); // Source: maplibre-gl-js src/ui/map.ts defaultOptions fadeDuration.

    private const float MatchTolerance = 4; // Ours: pixels within which two anchors of the same text are one label.
    private const float CellSize = 64; // Ours: the collision grid's cell, in pixels.

    private readonly Dictionary<LabelKey, List<LabelState>> _states = [];
    private readonly List<LabelState> _shown = [];
    private readonly List<Candidate> _candidates = [];
    private readonly List<Box> _boxes = [];
    private List<int>[] _cells = [];
    private int _columns, _rows;
    private float _gridLeft, _gridTop;
    private int _generation;
    private TimeSpan _last;
    private bool _hasLast;

    /// <summary>The labels shown or fading, bottom first, in the order they are drawn.</summary>
    public List<LabelState> Labels => _shown;

    /// <summary>
    /// Places the labels of <paramref name="tiles"/> for the camera of <paramref name="transform"/>.
    /// </summary>
    public void Place(IReadOnlyList<RenderTile> tiles, MapTransform transform, IReadOnlyList<StyleLayer> layers, EvaluationContext evaluation)
    {
        _generation++;
        _candidates.Clear();
        _boxes.Clear();
        ResetGrid(transform.Width, transform.Height);
        double zoom = transform.Zoom;
        double world = transform.WorldSize;
        double bearing = transform.Bearing * Math.PI / 180;
        double cos = Math.Cos(-bearing), sin = Math.Sin(-bearing);

        // Tiles in the order of their ids, never the order they arrived in.
        for (int t = 0; t < tiles.Count; t++)
        {
            RenderTile render = tiles[t];
            foreach (SymbolBucket bucket in render.Tile.Symbols)
            {
                if (!bucket.Layer.ShowsAt(zoom))
                    continue;
                OverscaledTileId id = bucket.Tile;
                TileId c = id.Canonical;
                double tiles2 = 1L << c.Z;
                // tile_manager_in_view_tiles.ts: Point(canonical.x, canonical.y)._rotate(-bearing).
                double rx = (c.X * cos) - (c.Y * sin), ry = (c.X * sin) + (c.Y * cos);
                for (int i = 0; i < bucket.Instances.Length; i++)
                {
                    SymbolInstance instance = bucket.Instances[i];
                    double wx = (c.X + ((double)render.Wrap * tiles2) + (instance.X / TileClip.Extent)) / tiles2;
                    double wy = (c.Y + (instance.Y / TileClip.Extent)) / tiles2;

                    // A stand-in tile offers only the labels in the square it stands in for.
                    if (!InSquare(render.Square, render.Wrap, wx, wy))
                        continue;
                    _candidates.Add(new Candidate(bucket, instance, wx, wy, id.OverscaledZ, rx + (render.Wrap * tiles2), ry, i));
                }
            }
        }

        _candidates.Sort(CompareCandidates);

        for (int order = 0; order < _candidates.Count; order++)
        {
            Candidate candidate = _candidates[order];
            SymbolStyleLayer layer = candidate.Bucket.Layer;
            SymbolInstance instance = candidate.Instance;
            (double sx, double sy) = transform.WorldToScreen(candidate.WorldX * world, candidate.WorldY * world);
            LabelState state = Match(layer, instance, candidate.WorldX, candidate.WorldY, world);
            Box textBox = default, iconBox = default;
            bool textFits = false, iconFits = false;
            state.TextBounds = default;
            state.IconBounds = default;
            if (instance.Label is { } label)
            {
                float scale = layer.TextSize.Resolve(instance.Size, layer.TextSize.Prepare(zoom, evaluation)) / label.Size;
                state.TextScale = scale;
                state.TextAngle = ScreenAngle(instance.Angle, bearing, layer.TextRotationAlignment.Evaluate(zoom, evaluation),
                    layer.TextKeepUpright.Evaluate(zoom, evaluation), layer.TextRotate.Evaluate(zoom, evaluation));
                state.Along = null;
                float padding = layer.TextPadding.Evaluate(zoom, evaluation);
                bool overlaps = layer.TextAllowOverlap.Evaluate(zoom, evaluation);
                state.TextBounds = new Rect(label.Left * scale, label.Top * scale, label.Width * scale, (label.Bottom - label.Top) * scale);
                if (instance.Line is { } line && layer.TextRotationAlignment.Evaluate(zoom, evaluation) is var alignment and not 1)
                {
                    LineLabel along = state.LineLabel ??= _freeLines.TryPop(out LineLabel? free) ? free : new LineLabel();
                    float pixels = (float)(world / (1L << candidate.Bucket.Tile.Canonical.Z) / TileClip.Extent);
                    textFits = scale > 0 && along.Lay(label, line, instance.Segment, instance.X, instance.Y, pixels, (float)bearing, scale,
                        layer.TextKeepUpright.Evaluate(zoom, evaluation), alignment == 2, layer.TextRotate.Evaluate(zoom, evaluation) * MathF.PI / 180);
                    state.Along = along;
                    if (textFits && along.IsStraight)
                        state.TextAngle = along.Angle;
                    if (textFits && !overlaps)
                    {
                        foreach (Rect box in along.Boxes)
                            textFits &= !Collides(Bounds(box, (float)sx, (float)sy, 0, padding));
                    }
                }
                else
                {
                    textBox = Bounds(state.TextBounds, (float)sx, (float)sy, state.TextAngle, padding);
                    textFits = scale > 0 && (overlaps || !Collides(textBox));
                }
            }
            if (instance.Icon is { } icon)
            {
                float scale = layer.IconSize.Resolve(icon.Size, layer.IconSize.Prepare(zoom, evaluation));
                state.IconAngle = ScreenAngle(instance.Angle, bearing, layer.IconRotationAlignment.Evaluate(zoom, evaluation),
                    layer.IconKeepUpright.Evaluate(zoom, evaluation), layer.IconRotate.Resolve(icon.Rotation, layer.IconRotate.Prepare(zoom, evaluation)));
                state.IconBounds = icon.Bounds(scale, state.TextBounds);
                iconBox = Bounds(state.IconBounds, (float)sx, (float)sy, state.IconAngle, layer.IconPadding.Evaluate(zoom, evaluation));
                iconFits = scale > 0 && (layer.IconAllowOverlap.Evaluate(zoom, evaluation) || !Collides(iconBox));
            }

            // Source: placement.ts placeLayerBucketPart. Test both against earlier symbols before inserting
            // either. An optional part may yield to a collision without hiding its partner.
            state.TextPlaced = textFits && (instance.Icon is null || iconFits || layer.IconOptional.Evaluate(zoom, evaluation));
            state.IconPlaced = iconFits && (instance.Label is null || textFits || layer.TextOptional.Evaluate(zoom, evaluation));
            if (state.TextPlaced && !layer.TextIgnorePlacement.Evaluate(zoom, evaluation))
            {
                if (state.Along is { } along)
                {
                    float padding = layer.TextPadding.Evaluate(zoom, evaluation);
                    foreach (Rect box in along.Boxes)
                        Insert(Bounds(box, (float)sx, (float)sy, 0, padding));
                }
                else
                {
                    Insert(textBox);
                }
            }

            if (state.IconPlaced && !layer.IconIgnorePlacement.Evaluate(zoom, evaluation))
                Insert(iconBox);

            state.Bucket = candidate.Bucket;
            state.Instance = instance;
            state.WorldX = candidate.WorldX;
            state.WorldY = candidate.WorldY;
            state.Generation = _generation;
            state.Order = order;
        }

        // Labels no longer offered fade out where they were.
        _shown.Clear();
        foreach (List<LabelState> list in _states.Values)
        {
            foreach (LabelState state in list)
            {
                if (state.Generation != _generation)
                    state.TextPlaced = state.IconPlaced = false;
                if (state.Placed || state.Visible)
                    _shown.Add(state);
            }
        }

        _shown.Sort(static (a, b) => a.Bucket.Layer.Index != b.Bucket.Layer.Index ? a.Bucket.Layer.Index.CompareTo(b.Bucket.Layer.Index) : b.Order.CompareTo(a.Order));
        Prune();
    }

    /// <summary>Moves each label's opacity towards shown or hidden; whether any still moves.</summary>
    public bool Fade(TimeSpan now, bool reduceMotion)
    {
        float step = reduceMotion ? 1 : 0;
        if (_hasLast && !reduceMotion)
            step = (float)((now - _last).TotalMilliseconds / s_fade.TotalMilliseconds);
        _hasLast = true;
        _last = now;
        bool moving = false;
        for (int i = 0; i < _shown.Count; i++)
        {
            LabelState state = _shown[i];
            moving |= Advance(ref state.TextOpacity, state.TextPlaced, step);
            moving |= Advance(ref state.IconOpacity, state.IconPlaced, step);
        }

        return moving;
    }

    private static bool Advance(ref float opacity, bool shown, float step)
    {
        opacity = shown ? MathF.Min(1, opacity + step) : MathF.Max(0, opacity - step);
        return opacity != (shown ? 1 : 0);
    }

    /// <summary>Whether a label is between shown and hidden.</summary>
    public bool IsFading
    {
        get
        {
            foreach (LabelState state in _shown)
            {
                if (state.TextOpacity != (state.TextPlaced ? 1 : 0) || state.IconOpacity != (state.IconPlaced ? 1 : 0))
                    return true;
            }

            return false;
        }
    }

    /// <summary>Restarts the fade's clock, so that the first step after a pause does not jump.</summary>
    public void Pause() => _hasLast = false;

    private static int CompareCandidates(Candidate a, Candidate b)
    {
        // Top layer first (pauseable_placement.ts walks the order from its end).
        int layer = b.Bucket.Layer.Index.CompareTo(a.Bucket.Layer.Index);
        if (layer != 0)
            return layer;
        int key = a.Instance.SortKey.CompareTo(b.Instance.SortKey);
        if (key != 0 && !float.IsNaN(a.Instance.SortKey))
            return key;
        if (a.Z != b.Z)
            return a.Z.CompareTo(b.Z);
        if (a.RotatedY != b.RotatedY)
            return b.RotatedY.CompareTo(a.RotatedY);
        if (a.RotatedX != b.RotatedX)
            return b.RotatedX.CompareTo(a.RotatedX);
        return a.Index.CompareTo(b.Index);
    }

    private static bool InSquare(TileId square, int wrap, double wx, double wy)
    {
        double n = 1L << square.Z;
        double x = (wx * n) - ((double)wrap * n), y = wy * n;
        return x >= square.X && x < square.X + 1 && y >= square.Y && y < square.Y + 1;
    }

    // Auto aligns to the line when there is one, otherwise to the viewport.
    private static float ScreenAngle(float line, double bearing, int alignment, bool keepUpright, float degrees)
    {
        float rotate = degrees * MathF.PI / 180;
        if (alignment == 1)
            return rotate;
        if (float.IsNaN(line))
            return alignment == 0 ? rotate - (float)bearing : rotate;
        float angle = line - (float)bearing;
        if (keepUpright && MathF.Abs(MathF.IEEERemainder(angle, 2 * MathF.PI)) > MathF.PI / 2)
            angle += MathF.PI;
        return angle + rotate;
    }

    private static Box Bounds(Rect bounds, float x, float y, float angle, float padding)
    {
        float l = bounds.Left, t = bounds.Top, r = bounds.Right, b = bounds.Bottom;
        if (angle != 0)
        {
            float cos = MathF.Cos(angle), sin = MathF.Sin(angle);
            float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
            Span<float> xs = [l, r, r, l];
            Span<float> ys = [t, t, b, b];
            for (int i = 0; i < 4; i++)
            {
                float px = (xs[i] * cos) - (ys[i] * sin), py = (xs[i] * sin) + (ys[i] * cos);
                minX = MathF.Min(minX, px);
                minY = MathF.Min(minY, py);
                maxX = MathF.Max(maxX, px);
                maxY = MathF.Max(maxY, py);
            }

            (l, t, r, b) = (minX, minY, maxX, maxY);
        }

        return new Box(x + l - padding, y + t - padding, x + r + padding, y + b + padding);
    }

    // ---- The collision grid (as src/symbol/grid_index.ts: boxes in cells of the viewport) ----

    private void ResetGrid(float width, float height)
    {
        const float margin = 100; // collision_index.ts viewportPadding: boxes this far beyond the viewport still collide.
        _gridLeft = -margin;
        _gridTop = -margin;
        int columns = Math.Max(1, (int)MathF.Ceiling((width + (2 * margin)) / CellSize));
        int rows = Math.Max(1, (int)MathF.Ceiling((height + (2 * margin)) / CellSize));
        if (columns * rows > _cells.Length)
        {
            Array.Resize(ref _cells, columns * rows);
            for (int i = 0; i < _cells.Length; i++)
                _cells[i] ??= [];
        }

        _columns = columns;
        _rows = rows;
        for (int i = 0; i < columns * rows; i++)
            _cells[i].Clear();
    }

    private void CellRange(in Box box, out int c0, out int r0, out int c1, out int r1)
    {
        c0 = Math.Clamp((int)MathF.Floor((box.X0 - _gridLeft) / CellSize), 0, _columns - 1);
        c1 = Math.Clamp((int)MathF.Floor((box.X1 - _gridLeft) / CellSize), 0, _columns - 1);
        r0 = Math.Clamp((int)MathF.Floor((box.Y0 - _gridTop) / CellSize), 0, _rows - 1);
        r1 = Math.Clamp((int)MathF.Floor((box.Y1 - _gridTop) / CellSize), 0, _rows - 1);
    }

    private bool Collides(in Box box)
    {
        CellRange(box, out int c0, out int r0, out int c1, out int r1);
        for (int r = r0; r <= r1; r++)
        {
            for (int c = c0; c <= c1; c++)
            {
                foreach (int index in _cells[(r * _columns) + c])
                {
                    Box other = _boxes[index];
                    if (box.X0 < other.X1 && other.X0 < box.X1 && box.Y0 < other.Y1 && other.Y0 < box.Y1)
                        return true;
                }
            }
        }

        return false;
    }

    private void Insert(in Box box)
    {
        int index = _boxes.Count;
        _boxes.Add(box);
        CellRange(box, out int c0, out int r0, out int c1, out int r1);
        for (int r = r0; r <= r1; r++)
        {
            for (int c = c0; c <= c1; c++)
                _cells[(r * _columns) + c].Add(index);
        }
    }

    // ---- Label identity ----

    private LabelState Match(SymbolStyleLayer layer, SymbolInstance instance, double wx, double wy, double world)
    {
        LabelKey key = new(layer.Index, instance.Text, instance.Icon?.Name);
        if (!_states.TryGetValue(key, out List<LabelState>? list))
        {
            list = [];
            _states.Add(key, list);
        }

        double tolerance = MatchTolerance / world;
        foreach (LabelState state in list)
        {
            if (state.Generation != _generation && Math.Abs(state.WorldX - wx) <= tolerance && Math.Abs(state.WorldY - wy) <= tolerance)
                return state;
        }

        LabelState created = new();
        list.Add(created);
        return created;
    }

    private readonly List<LabelKey> _emptyKeys = [];
    private readonly Stack<LineLabel> _freeLines = []; // The buffers of labels that went, for the next ones.

    private void Prune()
    {
        _emptyKeys.Clear();
        foreach (KeyValuePair<LabelKey, List<LabelState>> pair in _states)
        {
            for (int i = pair.Value.Count - 1; i >= 0; i--)
            {
                LabelState state = pair.Value[i];
                if (state.Placed || state.Visible)
                    continue;
                if (state.LineLabel is { } line)
                    _freeLines.Push(line);
                pair.Value.RemoveAt(i);
            }

            if (pair.Value.Count == 0)
                _emptyKeys.Add(pair.Key);
        }

        foreach (LabelKey key in _emptyKeys)
            _states.Remove(key);
    }

    private readonly struct LabelKey(int layer, string text, string? icon) : IEquatable<LabelKey>
    {
        public int Layer { get; } = layer;

        public string Text { get; } = text;

        public string? Icon { get; } = icon;

        public bool Equals(LabelKey other) => Layer == other.Layer && Text == other.Text && Icon == other.Icon;

        public override bool Equals(object? obj) => obj is LabelKey other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Layer, Text, Icon);
    }

    private readonly struct Candidate(SymbolBucket bucket, SymbolInstance instance, double worldX, double worldY, int z, double rotatedX, double rotatedY, int index)
    {
        public SymbolBucket Bucket { get; } = bucket;

        public SymbolInstance Instance { get; } = instance;

        public double WorldX { get; } = worldX;

        public double WorldY { get; } = worldY;

        public int Z { get; } = z;

        public double RotatedX { get; } = rotatedX;

        public double RotatedY { get; } = rotatedY;

        public int Index { get; } = index;
    }

    private readonly struct Box(float x0, float y0, float x1, float y1)
    {
        public float X0 { get; } = x0;

        public float Y0 { get; } = y0;

        public float X1 { get; } = x1;

        public float Y1 { get; } = y1;
    }
}

/// <summary>A label's state across placements: where it is, whether it is placed, and how far it has faded in.</summary>
internal sealed class LabelState
{
    public SymbolBucket Bucket = null!;
    public SymbolInstance Instance = null!;
    public double WorldX;
    public double WorldY;
    public bool TextPlaced;
    public bool IconPlaced;
    public bool Placed => TextPlaced || IconPlaced;
    public float TextOpacity;
    public float IconOpacity;
    public bool Visible => TextOpacity > 0 || IconOpacity > 0;
    public Rect TextBounds;
    public Rect IconBounds;
    public float TextScale;
    public float TextAngle;

    /// <summary>The label's glyphs along its line, for one placed along a line; null for any other.</summary>
    public LineLabel? Along;

    /// <summary>The buffers <see cref="Along"/> is laid in, kept from placement to placement.</summary>
    public LineLabel? LineLabel;

    public float IconAngle;
    public int Generation;
    public int Order;
}
