namespace Fuju.Maps;

/// <summary>
/// The one seam between the display list and the renderer: the geometry of a run of features of one tile and style layer,
/// built once in tile units (<see cref="TileClip.Extent"/> across the tile) and drawn in every frame at the tile's place
/// and scale. Panning moves the origin only; zooming changes the scale; the map's bearing is one transform pushed around
/// all tiles.
/// </summary>
/// <remarks>
/// Today it keeps a <see cref="VectorPath"/>, whose triangles Fuju keeps for the next paint at the same device scale: a
/// pan draws from them, a zoom triangulates the path again at the new scale (and strokes it again, its width in tile
/// units changing with the scale). When Fuju can draw retained geometry under a changing transform, and stroke at a width
/// in screen pixels, only this class changes.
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

    /// <summary>Strokes the path <paramref name="widthPixels"/> wide on the screen.</summary>
    public void Stroke(PaintContext context, Point origin, float scale, Color color, float widthPixels, StrokeJoin join, StrokeCap cap, float miterLimit)
    {
        if (color.A > 0 && widthPixels > 0 && scale > 0)
            context.StrokePath(_path, origin, scale, color, widthPixels / scale, join, cap, miterLimit);
    }
}
