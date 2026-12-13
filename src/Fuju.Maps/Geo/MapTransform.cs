using System.Numerics;

namespace Fuju.Maps;

/// <summary>
/// The camera's maths: where the map looks (centre, zoom, bearing) within its limits, and the maps between the screen,
/// the world and each tile. Screen coordinates are the map node's own, in logical pixels, y down; world coordinates are
/// Web Mercator pixels at the current zoom (<see cref="WebMercator"/>).
/// </summary>
/// <remarks>
/// The bearing turns the map so that the compass direction it names points up: a vector of the world at azimuth
/// <c>b</c> (clockwise from north) is drawn pointing up the screen, as maplibre-gl-js v6.22.0 turns it
/// (src/ui/camera.ts, setBearing: "the bearing is the compass direction that is 'up'"). Limits follow
/// src/camera/camera_constrain.ts (mercatorConstrain): the zoom is clamped, the latitudes stay within the bounds (by
/// default the projection's, ±85.051129°) so that nothing beyond them shows, and the longitudes only when bounds are set;
/// a range narrower than the screen is zoomed into. Like that function, it measures the screen unturned. Pitch is not
/// supported: the camera always looks straight down.
/// </remarks>
internal sealed class MapTransform
{
    /// <summary>MapLibre's limits (maplibre-gl-js v6.22.0 src/ui/map.ts, defaultMinZoom −2, defaultMaxZoom 22).</summary>
    public const double DefaultMinZoom = -2;

    public const double DefaultMaxZoom = 22;

    private double _centerX = 0.5, _centerY = 0.5; // The centre in the 0-1 world square; x unwrapped.
    private double _zoom;
    private double _bearing;
    private double _cos = 1, _sin;

    public float Width { get; private set; }

    public float Height { get; private set; }

    public double MinZoom { get; private set; } = DefaultMinZoom;

    public double MaxZoom { get; private set; } = DefaultMaxZoom;

    public GeoBounds? MaxBounds { get; private set; }

    public double Zoom => _zoom;

    /// <summary>The bearing in degrees, in (−180, 180].</summary>
    public double Bearing => _bearing;

    public LngLat Center => WebMercator.Unproject(_centerX, _centerY).Wrapped();

    public MapCamera Camera => new(Center, _zoom, _bearing);

    public double WorldSize => WebMercator.WorldSize(_zoom);

    /// <summary>The centre in world pixels at the current zoom, x unwrapped.</summary>
    public (double X, double Y) CenterWorld => (_centerX * WorldSize, _centerY * WorldSize);

    /// <summary>Changes as a number that grows with every change of the camera or the size, for caches keyed on the view.</summary>
    public int Version { get; private set; }

    public void Resize(float width, float height)
    {
        if (width == Width && height == Height)
            return;
        Width = Math.Max(0, width);
        Height = Math.Max(0, height);
        Constrain();
        Version++;
    }

    public void SetZoomRange(double min, double max)
    {
        if (double.IsNaN(min) || double.IsNaN(max))
            throw new ArgumentException("The zoom range must be numbers.");
        MinZoom = Math.Min(min, max);
        MaxZoom = Math.Max(min, max);
        Constrain();
        Version++;
    }

    public void SetMaxBounds(GeoBounds? bounds)
    {
        MaxBounds = bounds;
        Constrain();
        Version++;
    }

    /// <summary>Moves the camera, within its limits.</summary>
    public void Jump(MapCamera camera)
    {
        (double x, double y) = WebMercator.Project(camera.Center);
        SetState(x, y, camera.Zoom, camera.Bearing);
    }

    /// <summary>Sets the centre in the world square (x may be unwrapped), the zoom and the bearing, within the limits.</summary>
    public void SetState(double centerX, double centerY, double zoom, double bearing)
    {
        if (double.IsNaN(centerX) || double.IsNaN(centerY) || double.IsNaN(zoom) || double.IsNaN(bearing))
            return;
        _centerX = centerX - Math.Floor(centerX); // Wrap into the world copy at 0, which every view can reach.
        _centerY = centerY;
        _zoom = zoom;
        SetBearingValue(bearing);
        Constrain();
        Version++;
    }

    public void SetBearing(double bearing)
    {
        SetBearingValue(bearing);
        Version++;
    }

    private void SetBearingValue(double bearing)
    {
        bearing %= 360;
        if (bearing <= -180)
            bearing += 360;
        else if (bearing > 180)
            bearing -= 360;
        _bearing = bearing;
        double radians = bearing * Math.PI / 180;
        (_sin, _cos) = Math.SinCos(radians);
    }

    /// <summary>Clamps the zoom and keeps the view inside the latitude range and, when set, the longitude range.</summary>
    private void Constrain()
    {
        _zoom = Math.Clamp(_zoom, MinZoom, MaxZoom);
        double south = -WebMercator.MaxLatitude, north = WebMercator.MaxLatitude;
        double? west = null, east = null;
        if (MaxBounds is { } b)
        {
            south = Math.Max(south, b.South);
            north = Math.Min(north, b.North);
            if (b.East - b.West < 360)
            {
                west = b.West;
                east = b.East;
            }
        }

        double minY = WebMercator.YFromLatitude(north), maxY = WebMercator.YFromLatitude(south);
        double world = WorldSize;
        double scaleY = 0, scaleX = 0;
        if (Height > 0 && (maxY - minY) * world < Height)
            scaleY = Height / ((maxY - minY) * world);
        double minX = 0, maxX = 0;
        if (west is { } w && east is { } e)
        {
            minX = WebMercator.XFromLongitude(w);
            maxX = WebMercator.XFromLongitude(e);
            if (Width > 0 && (maxX - minX) * world < Width)
                scaleX = Width / ((maxX - minX) * world);
        }

        double scale = Math.Max(scaleX, scaleY);
        if (scale > 0)
        {
            // A range narrower than the screen: zoom in until it fills it, centred on it.
            if (scaleX > 0)
                _centerX = (minX + maxX) / 2;
            if (scaleY > 0)
                _centerY = (minY + maxY) / 2;
            _zoom += Math.Log2(scale);
            return;
        }

        double h2 = Height / 2 / world;
        if (_centerY - h2 < minY)
            _centerY = minY + h2;
        if (_centerY + h2 > maxY)
            _centerY = maxY - h2;
        if (west is not null)
        {
            double mid = (minX + maxX) / 2;
            double x = _centerX;
            x -= Math.Round(x - mid); // The copy of the centre nearest the range.
            double w2 = Width / 2 / world;
            if (x - w2 < minX)
                x = minX + w2;
            if (x + w2 > maxX)
                x = maxX - w2;
            _centerX = x - Math.Floor(x);
        }
    }

    // ---- Maps ----

    /// <summary>A screen point in world pixels at the current zoom (x unwrapped around the centre).</summary>
    public (double X, double Y) ScreenToWorld(double sx, double sy)
    {
        double dx = sx - (Width / 2.0), dy = sy - (Height / 2.0);
        (double cx, double cy) = CenterWorld;
        return (cx + (dx * _cos) - (dy * _sin), cy + (dx * _sin) + (dy * _cos));
    }

    public (double X, double Y) WorldToScreen(double wx, double wy)
    {
        (double cx, double cy) = CenterWorld;
        double dx = wx - cx, dy = wy - cy;
        return ((dx * _cos) + (dy * _sin) + (Width / 2.0), (-dx * _sin) + (dy * _cos) + (Height / 2.0));
    }

    public LngLat ScreenToLngLat(double sx, double sy)
    {
        (double wx, double wy) = ScreenToWorld(sx, sy);
        double world = WorldSize;
        return WebMercator.Unproject(wx / world, wy / world).Wrapped();
    }

    /// <summary>
    /// Where a position is on the screen: of its copies around the world, the one nearest the centre, so that a marker
    /// across the antimeridian from the centre shows beside it.
    /// </summary>
    public (double X, double Y) LngLatToScreen(LngLat position)
    {
        (double x, double y) = WebMercator.Project(position);
        x -= Math.Round(x - _centerX);
        double world = WorldSize;
        return WorldToScreen(x * world, y * world);
    }

    /// <summary>
    /// The map from a tile's own coordinates (0 to <paramref name="extent"/> across the tile, y down) to the screen, for
    /// the canonical tile <paramref name="tile"/> in world copy <paramref name="wrap"/>. Row-vector convention, as
    /// <see cref="Matrix3x2"/>: <c>x' = M11·x + M21·y + M31</c>.
    /// </summary>
    public Matrix3x2 TileToScreen(TileId tile, int wrap, double extent)
    {
        double tileWorld = WorldSize / (1L << tile.Z);
        double ox = (tile.X + ((double)wrap * (1L << tile.Z))) * tileWorld, oy = tile.Y * tileWorld;
        (double sx, double sy) = WorldToScreen(ox, oy);
        double s = tileWorld / extent;
        return new Matrix3x2(
            (float)(s * _cos), (float)(-s * _sin),
            (float)(s * _sin), (float)(s * _cos),
            (float)sx, (float)sy);
    }

    /// <summary>The screen's corners in tile units at zoom level <paramref name="z"/> (x unwrapped), grown by <paramref name="margin"/> pixels.</summary>
    public void VisibleQuad(int z, float margin, Span<double> corners)
    {
        double tileWorld = WorldSize / (1L << z);
        ReadOnlySpan<double> sx = [-margin, Width + margin, Width + margin, -margin];
        ReadOnlySpan<double> sy = [-margin, -margin, Height + margin, Height + margin];
        for (int i = 0; i < 4; i++)
        {
            (double wx, double wy) = ScreenToWorld(sx[i], sy[i]);
            corners[i * 2] = wx / tileWorld;
            corners[(i * 2) + 1] = wy / tileWorld;
        }
    }

    // ---- Fitting ----

    /// <summary>
    /// The camera that shows <paramref name="bounds"/> whole at the bearing, inside <paramref name="padding"/> pixels,
    /// zoomed no further than <paramref name="maxZoom"/>; maplibre-gl-js v6.22.0 src/camera/mercator_camera_motions.ts
    /// (cameraForBoxAndBearing), where a box projects to a rectangle and its centre is its diagonal's midpoint.
    /// </summary>
    public MapCamera CameraForBounds(GeoBounds bounds, double bearing, Edges padding, double maxZoom)
    {
        double world = WorldSize;
        double south = Math.Clamp(bounds.South, -WebMercator.MaxLatitude, WebMercator.MaxLatitude);
        double north = Math.Clamp(bounds.North, -WebMercator.MaxLatitude, WebMercator.MaxLatitude);
        double x0 = WebMercator.XFromLongitude(bounds.West) * world, x1 = WebMercator.XFromLongitude(bounds.East) * world;
        double y0 = WebMercator.YFromLatitude(north) * world, y1 = WebMercator.YFromLatitude(south) * world;
        double r = -bearing * Math.PI / 180;
        (double sin, double cos) = Math.SinCos(r);
        double minX = double.PositiveInfinity, minY = double.PositiveInfinity, maxX = double.NegativeInfinity, maxY = double.NegativeInfinity;
        ReadOnlySpan<double> xs = [x0, x1, x1, x0];
        ReadOnlySpan<double> ys = [y0, y0, y1, y1];
        for (int i = 0; i < 4; i++)
        {
            double x = (xs[i] * cos) - (ys[i] * sin), y = (xs[i] * sin) + (ys[i] * cos);
            minX = Math.Min(minX, x);
            minY = Math.Min(minY, y);
            maxX = Math.Max(maxX, x);
            maxY = Math.Max(maxY, y);
        }

        double availableWidth = Width - padding.Left - padding.Right;
        double availableHeight = Height - padding.Top - padding.Bottom;
        double scaleX = availableWidth / (maxX - minX), scaleY = availableHeight / (maxY - minY);
        double zoom = _zoom;
        if (scaleX > 0 && scaleY > 0 && double.IsFinite(scaleX) && double.IsFinite(scaleY))
            zoom = Math.Min(_zoom + Math.Log2(Math.Min(scaleX, scaleY)), maxZoom);
        else if (maxX - minX == 0 && maxY - minY == 0)
            zoom = maxZoom; // A point: as close as allowed.

        // The padding's offset of the box from the screen's centre, turned with the map, at the new zoom.
        double offsetX = (padding.Left - padding.Right) / 2, offsetY = (padding.Top - padding.Bottom) / 2;
        (double bs, double bc) = Math.SinCos(bearing * Math.PI / 180);
        double rx = (offsetX * bc) - (offsetY * bs), ry = (offsetX * bs) + (offsetY * bc);
        double newWorld = WebMercator.WorldSize(zoom);
        double cx = ((x0 + x1) / 2 / world) - (rx / newWorld), cy = ((y0 + y1) / 2 / world) - (ry / newWorld);
        return new MapCamera(WebMercator.Unproject(cx, cy).Wrapped(), zoom, bearing);
    }
}
