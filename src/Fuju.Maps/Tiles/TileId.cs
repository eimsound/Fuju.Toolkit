using System.Globalization;

namespace Fuju.Maps;

/// <summary>
/// A tile of the Web Mercator pyramid in the XYZ scheme: zoom level <see cref="Z"/>, column <see cref="X"/> from the
/// antimeridian eastwards and row <see cref="Y"/> from the north, each from 0 to 2^Z − 1.
/// </summary>
public readonly struct TileId : IEquatable<TileId>
{
    /// <summary>The deepest zoom level a tile can have.</summary>
    public const int MaxZoom = 30;

    /// <summary>A tile from its zoom level, column and row.</summary>
    /// <exception cref="ArgumentOutOfRangeException">The zoom level is outside 0 to <see cref="MaxZoom"/>, or the column or row outside 0 to 2^z − 1.</exception>
    public TileId(int z, int x, int y)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(z);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(z, MaxZoom);
        int n = 1 << z;
        if ((uint)x >= (uint)n)
            throw new ArgumentOutOfRangeException(nameof(x));
        if ((uint)y >= (uint)n)
            throw new ArgumentOutOfRangeException(nameof(y));
        Z = z;
        X = x;
        Y = y;
    }

    /// <summary>The zoom level.</summary>
    public int Z { get; }

    /// <summary>The column, from the antimeridian eastwards.</summary>
    public int X { get; }

    /// <summary>The row, from the north.</summary>
    public int Y { get; }

    /// <summary>The row in the TMS scheme, counted from the south, which some tile sources use.</summary>
    public int TmsY => (1 << Z) - 1 - Y;

    /// <summary>The tile one level up that holds this one; the tile itself at zoom 0.</summary>
    public TileId Parent => Z == 0 ? this : new TileId(Z - 1, X >> 1, Y >> 1);

    /// <summary>The ancestor at a zoom level at or above this tile's.</summary>
    public TileId AncestorAt(int z)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(z);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(z, Z);
        int d = Z - z;
        return new TileId(z, X >> d, Y >> d);
    }

    /// <summary>One of the four tiles one level down: 0 north-west, 1 north-east, 2 south-west, 3 south-east.</summary>
    public TileId Child(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(index, 3);
        return new TileId(Z + 1, (X * 2) + (index & 1), (Y * 2) + (index >> 1));
    }

    /// <summary>Whether this tile is <paramref name="other"/> or one of its ancestors.</summary>
    public bool Contains(TileId other) =>
        other.Z >= Z && (other.X >> (other.Z - Z)) == X && (other.Y >> (other.Z - Z)) == Y;

    /// <summary>The tile's bounds in longitude and latitude.</summary>
    public GeoBounds Bounds
    {
        get
        {
            double n = 1 << Z;
            return new GeoBounds(
                WebMercator.LongitudeFromX(X / n), WebMercator.LatitudeFromY((Y + 1) / n),
                WebMercator.LongitudeFromX((X + 1) / n), WebMercator.LatitudeFromY(Y / n));
        }
    }

    /// <summary>The tile holding a position at a zoom level.</summary>
    public static TileId At(LngLat position, int z)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(z);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(z, MaxZoom);
        (double x, double y) = WebMercator.Project(position.Wrapped());
        int n = 1 << z;
        return new TileId(z, Math.Clamp((int)Math.Floor(x * n), 0, n - 1), Math.Clamp((int)Math.Floor(y * n), 0, n - 1));
    }

    /// <summary>
    /// Fills a URL template's <c>{z}</c>, <c>{x}</c>, <c>{y}</c> and <c>{-y}</c> (the TMS row), as a style's <c>tiles</c>
    /// are written: <c>https://example.com/{z}/{x}/{y}.pbf</c>.
    /// </summary>
    public string FormatUrl(string template)
    {
        ArgumentNullException.ThrowIfNull(template);
        return template
            .Replace("{z}", Z.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{x}", X.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{-y}", TmsY.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal)
            .Replace("{y}", Y.ToString(CultureInfo.InvariantCulture), StringComparison.Ordinal);
    }

    /// <inheritdoc/>
    public bool Equals(TileId other) => Z == other.Z && X == other.X && Y == other.Y;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is TileId other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Z, X, Y);

    /// <summary>The tile as <c>z/x/y</c>.</summary>
    public override string ToString() => string.Create(CultureInfo.InvariantCulture, $"{Z}/{X}/{Y}");

    /// <summary>Whether two tiles are the same.</summary>
    public static bool operator ==(TileId left, TileId right) => left.Equals(right);

    /// <summary>Whether two tiles differ.</summary>
    public static bool operator !=(TileId left, TileId right) => !left.Equals(right);
}

/// <summary>
/// A tile as it is shown: its data's tile (<see cref="Canonical"/>), the zoom level it is shown at (deeper than the
/// canonical tile's when the source has no deeper tiles: overzoom), and which copy of the world it is in.
/// </summary>
/// <remarks>Source: maplibre-gl-js v6.22.0 src/tile/tile_id.ts (OverscaledTileID: overscaledZ, wrap, canonical).</remarks>
internal readonly struct OverscaledTileId : IEquatable<OverscaledTileId>
{
    public OverscaledTileId(int overscaledZ, int wrap, TileId canonical)
    {
        if (overscaledZ < canonical.Z)
            throw new ArgumentOutOfRangeException(nameof(overscaledZ));
        OverscaledZ = overscaledZ;
        Wrap = wrap;
        Canonical = canonical;
    }

    public int OverscaledZ { get; }

    public int Wrap { get; }

    public TileId Canonical { get; }

    public bool IsOverscaled => OverscaledZ > Canonical.Z;

    /// <summary>The column in the unwrapped world: the canonical column plus the copies of the world to its west.</summary>
    public long UnwrappedX => Canonical.X + ((long)Wrap << Canonical.Z);

    /// <summary>The tile one shown level up: the same data shown less overscaled, or the canonical parent.</summary>
    public OverscaledTileId Parent =>
        IsOverscaled ? new OverscaledTileId(OverscaledZ - 1, Wrap, Canonical) : new OverscaledTileId(OverscaledZ - 1, Wrap, Canonical.Parent);

    public bool Equals(OverscaledTileId other) =>
        OverscaledZ == other.OverscaledZ && Wrap == other.Wrap && Canonical.Equals(other.Canonical);

    public override bool Equals(object? obj) => obj is OverscaledTileId other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(OverscaledZ, Wrap, Canonical);

    public override string ToString() =>
        string.Create(CultureInfo.InvariantCulture, $"{Canonical} at {OverscaledZ} wrap {Wrap}");
}
