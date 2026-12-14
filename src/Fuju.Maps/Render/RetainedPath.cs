namespace Fuju.Maps;

/// <summary>
/// The one seam between the display list and the renderer: the geometry of a run of features of one tile and style layer,
/// built once in tile units (<see cref="TileClip.Extent"/> across the tile) and drawn in every frame at the tile's place
/// and scale. Panning moves the origin only; zooming changes the scale; the map's bearing is one transform pushed around
/// all tiles.
/// </summary>
/// <remarks>
/// It keeps a <see cref="VectorPath"/>, whose triangles Fuju keeps for the next paint: a pan draws from them. A fill is
/// triangulated again at a new scale. A line is stroked once with a width in screen pixels that does not scale (Fuju's
/// non-scaling stroke, SVG's <c>non-scaling-stroke</c>), whose outline Fuju moves to a new scale and width rather than
/// stroking it again; a dashed line, its dashes in pixels, is cut again at every scale.
/// </remarks>
internal sealed class RetainedPath
{
    private readonly VectorPath _path;

    public RetainedPath(PathBuilder builder)
    {
        builder.FillRule = FillRule.NonZero; // Features merged in a run are a union; holes wind the other way.
        _path = builder.ToPath();
    }

    /// <summary>The path's bounds in tile units.</summary>
    public Rect Bounds => _path.Bounds;

    /// <summary>Fills the path, its point (0, 0) at <paramref name="origin"/>, <paramref name="scale"/> pixels per tile unit.</summary>
    public void Fill(PaintContext context, Point origin, float scale, Color color)
    {
        if (color.A > 0)
            context.FillPath(_path, origin, scale, color);
    }

    /// <summary>Strokes the path <paramref name="widthPixels"/> wide on the screen, cut into <paramref name="dash"/> (in pixels) if given.</summary>
    public void Stroke(PaintContext context, Point origin, float scale, Color color, float widthPixels, StrokeJoin join, StrokeCap cap, float miterLimit,
        DashPattern? dash = null)
    {
        if (color.A > 0 && widthPixels > 0 && scale > 0)
            context.StrokePath(_path, origin, scale, color, widthPixels, join, cap, miterLimit, dash, nonScaling: true);
    }
}
