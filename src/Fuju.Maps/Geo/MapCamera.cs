using System.Globalization;

namespace Fuju.Maps;

/// <summary>Where a map looks: the position at its centre, its zoom level and its bearing.</summary>
/// <param name="center">The position at the centre of the map.</param>
/// <param name="zoom">The zoom level: 0 shows the whole world in 512 pixels, each level doubles it.</param>
/// <param name="bearing">The compass direction that is up, in degrees clockwise from north: 90 puts east at the top.</param>
public readonly struct MapCamera(LngLat center, double zoom, double bearing = 0) : IEquatable<MapCamera>
{
    /// <summary>The position at the centre of the map.</summary>
    public LngLat Center { get; } = center;

    /// <summary>The zoom level: 0 shows the whole world in 512 pixels, each level doubles it.</summary>
    public double Zoom { get; } = zoom;

    /// <summary>The compass direction that is up, in degrees clockwise from north.</summary>
    public double Bearing { get; } = bearing;

    /// <inheritdoc/>
    public bool Equals(MapCamera other) => Center.Equals(other.Center) && Zoom.Equals(other.Zoom) && Bearing.Equals(other.Bearing);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is MapCamera other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Center, Zoom, Bearing);

    /// <summary>The camera as <c>LngLat(2.35, 48.85) zoom 12 bearing 0</c>.</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Center} zoom {Zoom} bearing {Bearing}");

    /// <summary>Whether two cameras are equal.</summary>
    public static bool operator ==(MapCamera left, MapCamera right) => left.Equals(right);

    /// <summary>Whether two cameras differ.</summary>
    public static bool operator !=(MapCamera left, MapCamera right) => !left.Equals(right);
}
