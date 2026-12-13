namespace Fuju.Maps;

/// <summary>
/// Web Mercator (EPSG:3857) as MapLibre maps it: a square world of 0 to 1 on each axis, x east from the antimeridian and
/// y south from the top, scaled to 512 pixels at zoom 0 and doubling with each zoom level.
/// </summary>
/// <remarks>
/// Sources: maplibre-gl-js v6.22.0 src/geo/mercator_coordinate.ts (mercatorXfromLng, mercatorYfromLat, lngFromMercatorX,
/// latFromMercatorY); src/util/util.ts (MAX_VALID_LATITUDE = 85.051129, zoomScale = 2^z); src/store/camera_view_state.ts
/// (createCameraViewState: tileSize 512) and src/camera/camera_constrain.ts (world size = tileSize · 2^zoom).
/// </remarks>
internal static class WebMercator
{
    /// <summary>The latitude beyond which the projection is cut, where the world square ends.</summary>
    public const double MaxLatitude = 85.051129;

    /// <summary>The world's size in pixels at zoom 0.</summary>
    public const double TileSize = 512;

    public static double XFromLongitude(double longitude) => (180 + longitude) / 360;

    public static double YFromLatitude(double latitude)
    {
        latitude = Math.Clamp(latitude, -MaxLatitude, MaxLatitude);
        return (180 - (180 / Math.PI * Math.Log(Math.Tan((Math.PI / 4) + (latitude * Math.PI / 360))))) / 360;
    }

    public static double LongitudeFromX(double x) => (x * 360) - 180;

    public static double LatitudeFromY(double y)
    {
        double y2 = 180 - (y * 360);
        return (360 / Math.PI * Math.Atan(Math.Exp(y2 * Math.PI / 180))) - 90;
    }

    /// <summary>The world's size in pixels at a zoom level.</summary>
    public static double WorldSize(double zoom) => TileSize * Math.Pow(2, zoom);

    /// <summary>A position in the 0 to 1 world square.</summary>
    public static (double X, double Y) Project(LngLat position) =>
        (XFromLongitude(position.Longitude), YFromLatitude(position.Latitude));

    public static LngLat Unproject(double x, double y) => new(LongitudeFromX(x), LatitudeFromY(y));
}
