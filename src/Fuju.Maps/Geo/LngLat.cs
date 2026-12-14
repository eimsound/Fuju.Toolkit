using System.Globalization;

namespace Fuju.Maps;

/// <summary>A geographic position: longitude and latitude in degrees (WGS 84), longitude first as GeoJSON and MapLibre write it.</summary>
/// <param name="longitude">Degrees east of Greenwich, negative to the west.</param>
/// <param name="latitude">Degrees north of the equator, negative to the south.</param>
public readonly struct LngLat(double longitude, double latitude) : IEquatable<LngLat>
{
    /// <summary>Degrees east of Greenwich, negative to the west.</summary>
    public double Longitude { get; } = longitude;

    /// <summary>Degrees north of the equator, negative to the south.</summary>
    public double Latitude { get; } = latitude;

    /// <summary>The same position with its longitude brought into [-180, 180).</summary>
    public LngLat Wrapped()
    {
        double lng = Longitude;
        if (lng < -180 || lng >= 180)
            lng = ((((lng + 180) % 360) + 360) % 360) - 180;
        return new LngLat(lng, Latitude);
    }

    /// <inheritdoc/>
    public bool Equals(LngLat other) => Longitude.Equals(other.Longitude) && Latitude.Equals(other.Latitude);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is LngLat other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Longitude, Latitude);

    /// <summary>The position as <c>LngLat(2.35, 48.85)</c>.</summary>
    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"LngLat({Longitude}, {Latitude})");

    /// <summary>Whether two positions are equal.</summary>
    public static bool operator ==(LngLat left, LngLat right) => left.Equals(right);

    /// <summary>Whether two positions differ.</summary>
    public static bool operator !=(LngLat left, LngLat right) => !left.Equals(right);
}

/// <summary>
/// A rectangle of longitude and latitude: its west, south, east and north edges in degrees. A rectangle across the
/// antimeridian has its east edge above 180: given west 170 and east -170, it holds east 190.
/// </summary>
public readonly struct GeoBounds : IEquatable<GeoBounds>
{
    /// <summary>A rectangle from its edges.</summary>
    public GeoBounds(double west, double south, double east, double north)
    {
        if (double.IsNaN(west) || double.IsNaN(south) || double.IsNaN(east) || double.IsNaN(north))
            throw new ArgumentException("The bounds' edges must be numbers.");
        West = west;
        South = Math.Min(south, north);
        East = east < west ? east + 360 : east; // Across the antimeridian: west 170, east -170 is 170 to 190.
        North = Math.Max(south, north);
    }

    /// <summary>A rectangle from two opposite corners.</summary>
    public GeoBounds(LngLat southWest, LngLat northEast)
        : this(southWest.Longitude, southWest.Latitude, northEast.Longitude, northEast.Latitude)
    {
    }

    /// <summary>The western edge, in degrees of longitude.</summary>
    public double West { get; }

    /// <summary>The southern edge, in degrees of latitude.</summary>
    public double South { get; }

    /// <summary>The eastern edge, in degrees of longitude.</summary>
    public double East { get; }

    /// <summary>The northern edge, in degrees of latitude.</summary>
    public double North { get; }

    /// <summary>The south-western corner.</summary>
    public LngLat SouthWest => new(West, South);

    /// <summary>The north-eastern corner.</summary>
    public LngLat NorthEast => new(East, North);

    /// <summary>Whether a position is inside the rectangle or on its edge.</summary>
    public bool Contains(LngLat position) =>
        position.Latitude >= South && position.Latitude <= North &&
        position.Longitude >= West && position.Longitude <= East;

    /// <inheritdoc/>
    public bool Equals(GeoBounds other) =>
        West.Equals(other.West) && South.Equals(other.South) && East.Equals(other.East) && North.Equals(other.North);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is GeoBounds other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(West, South, East, North);

    /// <summary>Whether two rectangles are equal.</summary>
    public static bool operator ==(GeoBounds left, GeoBounds right) => left.Equals(right);

    /// <summary>Whether two rectangles differ.</summary>
    public static bool operator !=(GeoBounds left, GeoBounds right) => !left.Equals(right);
}
