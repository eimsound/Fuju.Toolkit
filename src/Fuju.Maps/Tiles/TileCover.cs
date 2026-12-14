namespace Fuju.Maps;

/// <summary>What a tile source offers: its zoom levels, its tiles' size and the area it covers.</summary>
internal readonly struct TileRange(int minZoom, int maxZoom, int tileSize, bool roundZoom, GeoBounds? bounds)
{
    public int MinZoom { get; } = minZoom;

    public int MaxZoom { get; } = maxZoom;

    /// <summary>The size a tile is shown at, in pixels, at the zoom level it is made for: 512 for vector tiles.</summary>
    public int TileSize { get; } = tileSize;

    /// <summary>Whether the tile level is the zoom rounded (raster sources) rather than floored (vector sources).</summary>
    public bool RoundZoom { get; } = roundZoom;

    public GeoBounds? Bounds { get; } = bounds;
}

/// <summary>
/// Which tiles cover the view: the tile level for the camera's fractional zoom, and every tile of that level that the
/// screen's quadrilateral (turned by the bearing) touches, in each copy of the world it reaches, nearest the centre first.
/// </summary>
/// <remarks>
/// The level is maplibre-gl-js v6.22.0 src/geo/projection/covering_tiles.ts (coveringZoomLevel): <c>floor</c> (or
/// <c>round</c> for raster) of <c>zoom + log2(512 / tileSize)</c>, at least 0; levels under the source's minimum give no
/// tiles, levels above its maximum show the maximum level's tiles overscaled (one per canonical tile). Where MapLibre
/// walks a quadtree against a frustum (for pitch and globe), a flat camera's view is a convex quadrilateral, so this
/// takes each row of tiles it crosses and the span of columns the quadrilateral has within that row: the same tiles,
/// exactly, without a frustum.
/// </remarks>
internal static class TileCover
{
    /// <summary>The tile level for a zoom.</summary>
    public static int LevelFor(double zoom, in TileRange range)
    {
        double z = zoom + Math.Log2(WebMercator.TileSize / range.TileSize);
        return Math.Max(0, (int)(range.RoundZoom ? Math.Round(z, MidpointRounding.AwayFromZero) : Math.Floor(z)));
    }

    /// <summary>
    /// Fills <paramref name="output"/> with the tiles covering the view, grown by <paramref name="margin"/> pixels on
    /// each side; reuses the list's storage.
    /// </summary>
    public static void Compute(MapTransform transform, in TileRange range, float margin, List<OverscaledTileId> output)
    {
        output.Clear();
        if (transform.Width <= 0 || transform.Height <= 0)
            return;
        int z = Math.Min(LevelFor(transform.Zoom, range), TileId.MaxZoom);
        if (z < range.MinZoom)
            return;
        int dataZ = Math.Min(z, range.MaxZoom);

        Span<double> quad = stackalloc double[8];
        transform.VisibleQuad(z, margin, quad);
        int n = 1 << z;
        double minY = double.PositiveInfinity, maxY = double.NegativeInfinity;
        for (int i = 0; i < 4; i++)
        {
            minY = Math.Min(minY, quad[(i * 2) + 1]);
            maxY = Math.Max(maxY, quad[(i * 2) + 1]);
        }

        // The source's bounds in tile units at this level, to leave out tiles it has none of.
        double bx0 = 0, bx1 = n, by0 = 0, by1 = n;
        if (range.Bounds is { } b)
        {
            bx0 = WebMercator.XFromLongitude(b.West) * n;
            bx1 = WebMercator.XFromLongitude(b.East) * n;
            by0 = WebMercator.YFromLatitude(b.North) * n;
            by1 = WebMercator.YFromLatitude(b.South) * n;
        }

        int rowStart = Math.Max(0, (int)Math.Floor(minY)), rowEnd = Math.Min(n - 1, (int)Math.Ceiling(maxY) - 1);
        for (int row = rowStart; row <= rowEnd; row++)
        {
            if (row + 1 <= by0 || row >= by1)
                continue;
            if (!SpanInRow(quad, row, row + 1, out double x0, out double x1))
                continue;
            long colStart = (long)Math.Floor(x0), colEnd = (long)Math.Ceiling(x1) - 1;
            for (long col = colStart; col <= colEnd; col++)
            {
                int wrap = (int)Math.Floor(col / (double)n);
                int x = (int)(col - ((long)wrap * n));
                if (x + 1 <= bx0 || x >= bx1)
                    continue;
                TileId tile = new(z, x, row);
                OverscaledTileId id = dataZ < z
                    ? new OverscaledTileId(z, wrap, tile.AncestorAt(dataZ))
                    : new OverscaledTileId(z, wrap, tile);
                if (dataZ < z && output.Contains(id))
                    continue; // Overscaled: one per canonical tile.
                output.Add(id);
            }
        }

        SortByDistance(transform, output);
    }

    /// <summary>The span of x the convex quadrilateral covers between two rows' edges, if it reaches between them.</summary>
    private static bool SpanInRow(ReadOnlySpan<double> quad, double y0, double y1, out double x0, out double x1)
    {
        x0 = double.PositiveInfinity;
        x1 = double.NegativeInfinity;
        for (int i = 0; i < 4; i++)
        {
            double ax = quad[i * 2], ay = quad[(i * 2) + 1];
            double bx = quad[((i + 1) % 4) * 2], by = quad[(((i + 1) % 4) * 2) + 1];
            // Clip the edge to the band [y0, y1].
            double t0 = 0, t1 = 1;
            double dy = by - ay;
            if (dy == 0)
            {
                if (ay < y0 || ay > y1)
                    continue;
            }
            else
            {
                double ta = (y0 - ay) / dy, tb = (y1 - ay) / dy;
                t0 = Math.Max(t0, Math.Min(ta, tb));
                t1 = Math.Min(t1, Math.Max(ta, tb));
                if (t0 > t1)
                    continue;
            }

            double ex0 = ax + ((bx - ax) * t0), ex1 = ax + ((bx - ax) * t1);
            x0 = Math.Min(x0, Math.Min(ex0, ex1));
            x1 = Math.Max(x1, Math.Max(ex0, ex1));
        }

        return x0 < x1;
    }

    /// <summary>Orders the tiles by their centres' distance from the view's centre, the order to load them in.</summary>
    private static void SortByDistance(MapTransform transform, List<OverscaledTileId> tiles)
    {
        (double cx, double cy) = transform.CenterWorld;
        double world = transform.WorldSize;
        // An insertion sort: the list is a few dozen tiles, and this allocates nothing.
        for (int i = 1; i < tiles.Count; i++)
        {
            OverscaledTileId item = tiles[i];
            double d = Distance(item);
            int j = i - 1;
            while (j >= 0 && Distance(tiles[j]) > d)
            {
                tiles[j + 1] = tiles[j];
                j--;
            }

            tiles[j + 1] = item;
        }

        double Distance(OverscaledTileId id)
        {
            double size = world / (1L << id.Canonical.Z);
            double x = (id.UnwrappedX + 0.5) * size - cx, y = ((id.Canonical.Y + 0.5) * size) - cy;
            return (x * x) + (y * y);
        }
    }
}
