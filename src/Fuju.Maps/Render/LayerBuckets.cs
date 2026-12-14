namespace Fuju.Maps;

/// <summary>Where a tile is drawn in a frame: its point (0, 0) and its pixels per tile unit, in the map's upright frame.</summary>
internal readonly struct TileView(PaintContext context, Point origin, float scale, double zoom, EvaluationContext evaluation)
{
    public PaintContext Context { get; } = context;

    public Point Origin { get; } = origin;

    /// <summary>Pixels per tile unit (<see cref="TileClip.Extent"/> units across the tile).</summary>
    public float Scale { get; } = scale;

    /// <summary>The camera's zoom, at which camera and composite paint are evaluated.</summary>
    public double Zoom { get; } = zoom;

    public EvaluationContext Evaluation { get; } = evaluation;
}

/// <summary>
/// The display list of one tile for one style layer: the features that pass the layer's filter at the tile's zoom, sorted
/// by the layer's sort key, their geometry clipped to the tile and its buffer and kept in tile units, in runs of features
/// whose paint is the same. Built once when the tile arrives; a frame only evaluates what depends on the camera's zoom.
/// </summary>
internal abstract class LayerBucket(StyleLayer layer, VectorTileLayer data, int[] features)
{
    public StyleLayer Layer { get; } = layer;

    /// <summary>The source layer the features come from, kept for queries.</summary>
    public VectorTileLayer Data { get; } = data;

    /// <summary>The features drawn, as indices into <see cref="Data"/>, in drawing order.</summary>
    public int[] Features { get; } = features;

    /// <summary>Whether the bucket is drawn outside its tile's square: circles are (maplibre-gl-js v6.22.0 src/webgl/draw/draw_circle.ts: stencil disabled).</summary>
    public virtual bool DrawsUnclipped => false;

    public abstract void Draw(in TileView view);
}

/// <summary>The fills of a tile (maplibre-gl-js v6.22.0 src/data/bucket/fill_bucket.ts; src/webgl/draw/draw_fill.ts).</summary>
internal sealed class FillBucket(FillStyleLayer layer, VectorTileLayer data, int[] features, FillBucket.Run[] runs) : LayerBucket(layer, data, features)
{
    internal readonly struct Run(RetainedPath fill, RetainedPath? outline, PaintSlot<Color> color, PaintSlot<float> opacity, PaintSlot<Color> outlineColor)
    {
        public RetainedPath Fill { get; } = fill;

        public RetainedPath? Outline { get; } = outline;

        public PaintSlot<Color> Color { get; } = color;

        public PaintSlot<float> Opacity { get; } = opacity;

        public PaintSlot<Color> OutlineColor { get; } = outlineColor;
    }

    public Run[] Runs { get; } = runs;

    public override void Draw(in TileView view)
    {
        var fill = (FillStyleLayer)Layer;
        PaintFrame<Color> color = fill.Color.Prepare(view.Zoom, view.Evaluation);
        PaintFrame<float> opacity = fill.Opacity.Prepare(view.Zoom, view.Evaluation);
        PaintFrame<Color> outline = fill.OutlineColor.Prepare(view.Zoom, view.Evaluation);
        foreach (Run run in Runs)
        {
            float alpha = Math.Clamp(fill.Opacity.Resolve(run.Opacity, opacity), 0, 1);
            Color c = fill.Color.Resolve(run.Color, color);
            run.Fill.Fill(view.Context, view.Origin, view.Scale, c.WithAlpha(c.A * alpha));

            // draw_fill.ts drawOutline: an outline of its own colour only when fill-antialias is on and the colour is set;
            // otherwise the outline pass only smooths the fill's edges, which Fuju's fill does.
            if (run.Outline is { } path)
            {
                Color o = fill.HasOutlineColor ? fill.OutlineColor.Resolve(run.OutlineColor, outline) : c;
                path.Stroke(view.Context, view.Origin, view.Scale, o.WithAlpha(o.A * alpha), 1, StrokeJoin.Miter, StrokeCap.Butt, 2);
            }
        }
    }
}

/// <summary>The lines of a tile (maplibre-gl-js v6.22.0 src/data/bucket/line_bucket.ts; src/webgl/draw/draw_line.ts).</summary>
internal sealed class LineBucket(LineStyleLayer layer, VectorTileLayer data, int[] features, LineBucket.Run[] runs, StrokeCap cap, float miterLimit) : LayerBucket(layer, data, features)
{
    internal readonly struct Run(RetainedPath path, PaintSlot<Color> color, PaintSlot<float> width, PaintSlot<float> opacity, StrokeJoin join, float[][]? pieces = null,
        PaintSlot<float> gap = default, PaintSlot<float[]> dash = default, LineDash? dashes = null)
    {
        public RetainedPath Path { get; } = path;

        public PaintSlot<Color> Color { get; } = color;

        public PaintSlot<float> Width { get; } = width;

        public PaintSlot<float> Opacity { get; } = opacity;

        public StrokeJoin Join { get; } = join;

        /// <summary>The run's lines as x, y pairs in tile units, kept for a layer with a line-gap-width; null otherwise.</summary>
        public float[][]? Pieces { get; } = pieces;

        public PaintSlot<float> Gap { get; } = gap;

        public PaintSlot<float[]> Dash { get; } = dash;

        /// <summary>The run's dash pattern in pixels, for a layer with a line-dasharray; null otherwise.</summary>
        public LineDash? Dashes { get; } = dashes;
    }

    private static readonly PathBuilder s_casing = new();

    public Run[] Runs { get; } = runs;

    public override void Draw(in TileView view)
    {
        var line = (LineStyleLayer)Layer;
        PaintFrame<Color> color = line.Color.Prepare(view.Zoom, view.Evaluation);
        PaintFrame<float> width = line.Width.Prepare(view.Zoom, view.Evaluation);
        PaintFrame<float> opacity = line.Opacity.Prepare(view.Zoom, view.Evaluation);
        PaintFrame<float> gap = line.GapWidth.Prepare(view.Zoom, view.Evaluation);
        PaintFrame<float[]> dash = line.DashArray.Prepare(view.Zoom, view.Evaluation);
        foreach (Run run in Runs)
        {
            float alpha = Math.Clamp(line.Opacity.Resolve(run.Opacity, opacity), 0, 1);
            Color c = line.Color.Resolve(run.Color, color);
            float w = line.Width.Resolve(run.Width, width);
            DashPattern? pattern = run.Dashes?.For(line.DashArray.Resolve(run.Dash, dash), w);
            float gapWidth = run.Pieces is null ? 0 : line.GapWidth.Resolve(run.Gap, gap);
            if (gapWidth > 0)
            {
                DrawCasing(view, run, c.WithAlpha(c.A * alpha), w, gapWidth, pattern);
                continue;
            }

            run.Path.Stroke(view.Context, view.Origin, view.Scale, c.WithAlpha(c.A * alpha), w, run.Join, cap, miterLimit, pattern);
        }
    }

    /// <summary>
    /// line-gap-width (v8.json paint_line: "Draws a line casing outside of a line's actual path. Value indicates the width of
    /// the inner gap."): the line is drawn as two lines, each <c>width</c> wide, on either side of the path with the gap
    /// between them (line.vertex.glsl: the vertex extrudes from gapwidth / 2 out to gapwidth / 2 + width). Their paths are
    /// the path offset by (gap + width) / 2 pixels, made again each frame, as the offset in tile units changes with the scale.
    /// </summary>
    private static void DrawCasing(in TileView view, Run run, Color color, float width, float gap, DashPattern? dash)
    {
        float d = (gap + width) / 2 / view.Scale; // Tile units.
        foreach (float sign in stackalloc float[] { 1, -1 })
        {
            s_casing.Clear();
            foreach (float[] piece in run.Pieces!)
                AddOffset(s_casing, piece, sign * d);
            view.Context.StrokePath(s_casing, view.Origin, view.Scale, color, width, run.Join, StrokeCap.Butt, 2, dash, nonScaling: true);
        }
    }

    /// <summary>Adds a polyline shifted by <paramref name="d"/> to its right (y down), corners mitred at most twice as far out.</summary>
    internal static void AddOffset(PathBuilder path, float[] p, float d)
    {
        int n = p.Length / 2;
        if (n < 2)
            return;
        bool started = false;
        for (int i = 0; i < n; i++)
        {
            float ax = 0, ay = 0, bx = 0, by = 0; // Normals of the segment before and after the vertex.
            bool hasA = i > 0 && Normal(p, i - 1, out ax, out ay);
            bool hasB = i < n - 1 && Normal(p, i, out bx, out by);
            if (!hasA && hasB)
                (ax, ay) = (bx, by);
            else if (hasA && !hasB)
                (bx, by) = (ax, ay);
            else if (!hasA)
                continue;
            float mx = ax + bx, my = ay + by;
            float len = MathF.Sqrt((mx * mx) + (my * my));
            if (len < 1e-6f)
            {
                (mx, my) = (ax, ay);
                len = 1;
            }

            mx /= len;
            my /= len;
            float cos = MathF.Max((mx * ax) + (my * ay), 0.5f); // Miter length 1 / cos, at most 2.
            float k = d / cos;
            float x = p[2 * i] + (mx * k), y = p[(2 * i) + 1] + (my * k);
            if (started)
                path.LineTo(x, y);
            else
                path.MoveTo(x, y);
            started = true;
        }

    }

    // The unit normal of segment i to its right when y points down, or false for a zero-length one.
    private static bool Normal(float[] p, int i, out float x, out float y)
    {
        float dx = p[(2 * i) + 2] - p[2 * i], dy = p[(2 * i) + 3] - p[(2 * i) + 1];
        float len = MathF.Sqrt((dx * dx) + (dy * dy));
        if (len < 1e-6f)
        {
            (x, y) = (0, 0);
            return false;
        }

        (x, y) = (-dy / len, dx / len);
        return true;
    }
}

/// <summary>
/// A run's line-dasharray as a dash pattern in pixels: v8.json paint_line line-dasharray, "The lengths are later scaled by
/// the line width". Made again only when the lengths or the width change, so that a pan allocates nothing.
/// </summary>
internal sealed class LineDash
{
    private float[] _lengths = [];
    private float _width;
    private DashPattern? _pattern;

    /// <summary>The pattern for <paramref name="lengths"/> (in line widths) of a line <paramref name="width"/> pixels wide; null for a solid line.</summary>
    public DashPattern? For(float[] lengths, float width)
    {
        if (lengths.Length < 2 || !(width > 0))
            return null;
        if (_pattern is null || width != _width || !lengths.AsSpan().SequenceEqual(_lengths))
        {
            _lengths = lengths.ToArray();
            _width = width;
            Span<float> pixels = lengths.Length <= 32 ? stackalloc float[lengths.Length] : new float[lengths.Length];
            for (int i = 0; i < lengths.Length; i++)
                pixels[i] = lengths[i] * width;
            _pattern = new DashPattern(pixels);
        }

        return _pattern.IsSolid ? null : _pattern;
    }
}

/// <summary>The circles of a tile (maplibre-gl-js v6.22.0 src/data/bucket/circle_bucket.ts; src/webgl/draw/draw_circle.ts).</summary>
internal sealed class CircleBucket(CircleStyleLayer layer, VectorTileLayer data, int[] features, CircleBucket.Circle[] circles) : LayerBucket(layer, data, features)
{
    internal readonly struct Circle(float x, float y, PaintSlot<float> radius, PaintSlot<Color> color, PaintSlot<float> opacity, PaintSlot<float> strokeWidth, PaintSlot<Color> strokeColor, PaintSlot<float> strokeOpacity)
    {
        public float X { get; } = x;

        public float Y { get; } = y;

        public PaintSlot<float> Radius { get; } = radius;

        public PaintSlot<Color> Color { get; } = color;

        public PaintSlot<float> Opacity { get; } = opacity;

        public PaintSlot<float> StrokeWidth { get; } = strokeWidth;

        public PaintSlot<Color> StrokeColor { get; } = strokeColor;

        public PaintSlot<float> StrokeOpacity { get; } = strokeOpacity;
    }

    private static readonly PathBuilder s_ring = new();

    public Circle[] Circles { get; } = circles;

    public override bool DrawsUnclipped => true;

    public override void Draw(in TileView view)
    {
        var layer = (CircleStyleLayer)Layer;
        EvaluationContext e = view.Evaluation;
        PaintFrame<float> radius = layer.Radius.Prepare(view.Zoom, e);
        PaintFrame<Color> color = layer.Color.Prepare(view.Zoom, e);
        PaintFrame<float> opacity = layer.Opacity.Prepare(view.Zoom, e);
        PaintFrame<float> strokeWidth = layer.StrokeWidth.Prepare(view.Zoom, e);
        PaintFrame<Color> strokeColor = layer.StrokeColor.Prepare(view.Zoom, e);
        PaintFrame<float> strokeOpacity = layer.StrokeOpacity.Prepare(view.Zoom, e);
        foreach (Circle circle in Circles)
        {
            Point centre = new(view.Origin.X + (circle.X * view.Scale), view.Origin.Y + (circle.Y * view.Scale));
            float r = layer.Radius.Resolve(circle.Radius, radius);
            Color c = layer.Color.Resolve(circle.Color, color);
            float a = Math.Clamp(layer.Opacity.Resolve(circle.Opacity, opacity), 0, 1);
            if (r > 0 && c.A * a > 0)
                view.Context.FillPath(s_ring.Clear().AddCircle(centre, r), default, 1, c.WithAlpha(c.A * a));

            // v8.json circle-stroke-width: "Strokes are placed outside of the circle-radius."
            float w = layer.StrokeWidth.Resolve(circle.StrokeWidth, strokeWidth);
            if (w > 0)
            {
                Color s = layer.StrokeColor.Resolve(circle.StrokeColor, strokeColor);
                float sa = Math.Clamp(layer.StrokeOpacity.Resolve(circle.StrokeOpacity, strokeOpacity), 0, 1);
                if (s.A * sa > 0)
                    view.Context.StrokePath(s_ring.Clear().AddCircle(centre, r + (w / 2)), default, 1, s.WithAlpha(s.A * sa), w, StrokeJoin.Round, StrokeCap.Butt, 4);
            }
        }
    }
}
