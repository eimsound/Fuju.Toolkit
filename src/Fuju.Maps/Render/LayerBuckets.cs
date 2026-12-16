namespace Fuju.Maps;

/// <summary>Where a tile is drawn in a frame: its point (0, 0) and its pixels per tile unit, in the map's upright frame.</summary>
internal readonly struct TileView(PaintContext context, Point origin, float scale, double zoom, EvaluationContext evaluation,
    double worldX = 0, double worldY = 0)
{
    public PaintContext Context { get; } = context;

    public Point Origin { get; } = origin;

    /// <summary>Pixels per tile unit (<see cref="TileClip.Extent"/> units across the tile).</summary>
    public float Scale { get; } = scale;

    /// <summary>The camera's zoom, at which camera and composite paint are evaluated.</summary>
    public double Zoom { get; } = zoom;

    public EvaluationContext Evaluation { get; } = evaluation;

    public double WorldX { get; } = worldX;

    public double WorldY { get; } = worldY;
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
    internal readonly struct Run(RetainedPath? fill, RetainedPath? outline, PaintSlot<Color> color, PaintSlot<float> opacity, PaintSlot<Color> outlineColor,
        PathBuilder? shape, PaintSlot<string> pattern)
    {
        public RetainedPath? Fill { get; } = fill;

        public PathBuilder? Shape { get; } = shape;

        public PaintSlot<string> Pattern { get; } = pattern;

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
        PaintFrame<string> pattern = fill.Pattern.Prepare(Math.Floor(view.Zoom), view.Evaluation);
        PaintFrame<Color> outline = fill.OutlineColor.Prepare(view.Zoom, view.Evaluation);
        foreach (Run run in Runs)
        {
            float alpha = Math.Clamp(fill.Opacity.Resolve(run.Opacity, opacity), 0, 1);
            if (run.Shape is { } shape)
            {
                if (alpha > 0 && view.Evaluation.Style?.Image(fill.Pattern.Resolve(run.Pattern, pattern)) is { } cell)
                {
                    var brush = cell.Pattern(view.WorldX, view.WorldY, view.Zoom, view.Scale, alpha, AffineTransform.Identity);
                    view.Context.DrawPath(shape, view.Origin, view.Scale, brush);
                }
                continue;
            }

            Color c = fill.Color.Resolve(run.Color, color);
            run.Fill!.Fill(view.Context, view.Origin, view.Scale, c.WithAlpha(c.A * alpha));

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
    internal readonly struct Run(RetainedPath? path, PaintSlot<Color> color, PaintSlot<float> width, PaintSlot<float> opacity, StrokeJoin join, float[][]? pieces = null,
        PaintSlot<float> gap = default, PaintSlot<float[]> dash = default, LineDash? dashes = null, PaintSlot<string> pattern = default)
    {
        public RetainedPath? Path { get; } = path;

        public PaintSlot<Color> Color { get; } = color;

        public PaintSlot<float> Width { get; } = width;

        public PaintSlot<float> Opacity { get; } = opacity;

        public StrokeJoin Join { get; } = join;

        /// <summary>The run's lines as x, y pairs in tile units, kept for a line-gap-width or a line-pattern.</summary>
        public float[][]? Pieces { get; } = pieces;

        public PaintSlot<float> Gap { get; } = gap;

        public PaintSlot<float[]> Dash { get; } = dash;

        /// <summary>The run's dash pattern in pixels, for a layer with a line-dasharray; null otherwise.</summary>
        public LineDash? Dashes { get; } = dashes;

        public PaintSlot<string> Pattern { get; } = pattern;
    }

    private readonly PathBuilder? _strip = layer.Pattern.IsSet || !layer.GapWidth.IsConstant || layer.GapWidth.Constant > 0 ? new PathBuilder() : null;

    public Run[] Runs { get; } = runs;

    public override void Draw(in TileView view)
    {
        var line = (LineStyleLayer)Layer;
        PaintFrame<Color> color = line.Color.Prepare(view.Zoom, view.Evaluation);
        PaintFrame<float> width = line.Width.Prepare(view.Zoom, view.Evaluation);
        PaintFrame<float> opacity = line.Opacity.Prepare(view.Zoom, view.Evaluation);
        PaintFrame<float> gap = line.GapWidth.Prepare(view.Zoom, view.Evaluation);
        PaintFrame<string> image = line.Pattern.Prepare(Math.Floor(view.Zoom), view.Evaluation);
        PaintFrame<float[]> dash = line.DashArray.Prepare(view.Zoom, view.Evaluation);
        foreach (Run run in Runs)
        {
            float alpha = Math.Clamp(line.Opacity.Resolve(run.Opacity, opacity), 0, 1);
            Color c = line.Color.Resolve(run.Color, color);
            float w = line.Width.Resolve(run.Width, width);
            DashPattern? pattern = run.Dashes?.For(line.DashArray.Resolve(run.Dash, dash), w);
            float gapWidth = run.Pieces is null ? 0 : line.GapWidth.Resolve(run.Gap, gap);
            if (line.Pattern.IsSet)
            {
                if (alpha > 0 && w > 0 && view.Evaluation.Style?.Image(line.Pattern.Resolve(run.Pattern, image)) is { } cell)
                    DrawPattern(view, run, cell, w, gapWidth, alpha);
                continue;
            }
            if (gapWidth > 0)
            {
                DrawCasing(view, run, c.WithAlpha(c.A * alpha), w, gapWidth, pattern);
                continue;
            }

            run.Path!.Stroke(view.Context, view.Origin, view.Scale, c.WithAlpha(c.A * alpha), w, run.Join, cap, miterLimit, pattern);
        }
    }

    /// <summary>
    /// line-gap-width (v8.json paint_line: "Draws a line casing outside of a line's actual path. Value indicates the width of
    /// the inner gap."): the line is drawn as two lines, each <c>width</c> wide, on either side of the path with the gap
    /// between them (line.vertex.glsl: the vertex extrudes from gapwidth / 2 out to gapwidth / 2 + width). Their paths are
    /// the path offset by (gap + width) / 2 pixels, made again each frame, as the offset in tile units changes with the scale.
    /// </summary>
    private void DrawCasing(in TileView view, Run run, Color color, float width, float gap, DashPattern? dash)
    {
        float d = (gap + width) / 2 / view.Scale; // Tile units.
        foreach (float sign in stackalloc float[] { 1, -1 })
        {
            PathBuilder casing = _strip!.Clear();
            foreach (float[] piece in run.Pieces!)
                AddOffset(casing, piece, sign * d);
            view.Context.StrokePath(casing, view.Origin, view.Scale, color, width, run.Join, StrokeCap.Butt, 2, dash, nonScaling: true);
        }
    }

    // maplibre-gl-js v6.22.0 line_pattern.fragment.glsl: the cell is as tall as the line is
    // wide. Its horizontal coordinate is the distance along the line divided by the scaled width
    // of the cell. Adjacent segments share their mitred edge and the phase at its midpoint.
    private void DrawPattern(in TileView view, Run run, SpriteCell cell, float width, float gap, float alpha)
    {
        float thickness = width / view.Scale;
        float step = thickness / cell.Source.Height;
        float repeat = step * cell.Source.Width;
        if (!(repeat > 0) || !float.IsFinite(repeat))
            return;
        foreach (float[] p in run.Pieces!)
        {
            float phase = 0;
            for (int i = 0; i + 1 < p.Length / 2; i++)
            {
                if (!Normal(p, i, out float nx, out float ny))
                    continue;
                float x = p[2 * i], y = p[2 * i + 1], x1 = p[2 * i + 2], y1 = p[2 * i + 3];
                Miter(p, i, out float ax, out float ay);
                Miter(p, i + 1, out float bx, out float by);
                for (int side = 0; side < (gap > 0 ? 2 : 1); side++)
                {
                    float lo = gap > 0 ? (side == 0 ? gap / (2 * view.Scale) : -gap / (2 * view.Scale) - thickness) : -thickness / 2;
                    float hi = lo + thickness;
                    PathBuilder strip = _strip!.Clear()
                        .MoveTo(x + ax * lo, y + ay * lo)
                        .LineTo(x1 + bx * lo, y1 + by * lo)
                        .LineTo(x1 + bx * hi, y1 + by * hi)
                        .LineTo(x + ax * hi, y + ay * hi)
                        .Close();
                    var map = new AffineTransform(ny * step, -nx * step, nx * step, ny * step,
                        x - ny * phase + nx * lo, y + nx * phase + ny * lo);
                    var brush = PaintBrush.Image(cell.Bitmap, cell.Source, map, BrushWrap.Repeat, BrushWrap.Clamp, opacity: alpha);
                    view.Context.DrawPath(strip, view.Origin, view.Scale, brush);
                }
                phase = (phase + MathF.Sqrt((x1 - x) * (x1 - x) + (y1 - y) * (y1 - y))) % repeat;
            }
        }
    }

    /// <summary>Adds a polyline shifted by <paramref name="d"/> to its right (y down), corners mitred at most twice as far out.</summary>
    internal static void AddOffset(PathBuilder path, float[] p, float d)
    {
        bool started = false;
        for (int i = 0; i < p.Length / 2; i++)
        {
            if (!Miter(p, i, out float mx, out float my))
                continue;
            float x = p[2 * i] + mx * d, y = p[2 * i + 1] + my * d;
            if (started)
                path.LineTo(x, y);
            else
                path.MoveTo(x, y);
            started = true;
        }
    }

    private static bool Miter(float[] p, int i, out float x, out float y)
    {
        x = y = 0;
        bool previous = i > 0 && Normal(p, i - 1, out x, out y);
        if (i + 1 >= p.Length / 2 || !Normal(p, i, out float bx, out float by))
            return previous;
        if (!previous)
        {
            (x, y) = (bx, by);
            return true;
        }
        float mx = x + bx, my = y + by;
        float length = MathF.Sqrt(mx * mx + my * my);
        if (length < 1e-6f)
            return true;
        float divisor = MathF.Max(mx * x + my * y, 0.5f * length); // Miter length at most 2.
        (x, y) = (mx / divisor, my / divisor);
        return true;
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
