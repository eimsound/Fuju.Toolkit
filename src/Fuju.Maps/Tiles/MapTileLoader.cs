namespace Fuju.Maps;

/// <summary>A tile the map asks the application for.</summary>
public readonly struct MapTileRequest : IEquatable<MapTileRequest>
{
    internal MapTileRequest(MapSource source, TileId tile)
    {
        Source = source;
        Tile = tile;
        TileId addressed = source.IsTms ? new TileId(tile.Z, tile.X, tile.TmsY) : tile;
        Url = source.Tiles.Count == 0 ? null : addressed.FormatUrl(source.Tiles[(int)((uint)(tile.X + tile.Y) % (uint)source.Tiles.Count)]);
    }

    /// <summary>The source the tile belongs to.</summary>
    public MapSource Source { get; }

    /// <summary>The tile, in the XYZ scheme (rows from the north) whatever the source's scheme.</summary>
    public TileId Tile { get; }

    /// <summary>The tile's URL from the source's templates (TMS rows when the source's scheme is TMS); null when the source has none.</summary>
    public string? Url { get; }

    /// <inheritdoc/>
    public bool Equals(MapTileRequest other) => ReferenceEquals(Source, other.Source) && Tile.Equals(other.Tile);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is MapTileRequest other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Source?.Id, Tile);

    /// <summary>The source's id and the tile.</summary>
    public override string ToString() => Source?.Id + " " + Tile;

    /// <summary>Whether two requests are for the same tile of the same source.</summary>
    public static bool operator ==(MapTileRequest left, MapTileRequest right) => left.Equals(right);

    /// <summary>Whether two requests differ.</summary>
    public static bool operator !=(MapTileRequest left, MapTileRequest right) => !left.Equals(right);
}

/// <summary>
/// Gets a tile's bytes for the map: a Mapbox Vector Tile, gzip- or zlib-compressed or not. The application decides where
/// they come from (a server, a file, an MBTiles or PMTiles archive) and how they are cached; the map supplies no source and
/// no key. Return null for a tile that does not exist; the map draws nothing there. The token is cancelled when the tile
/// leaves the view before it arrives.
/// </summary>
/// <param name="request">The tile.</param>
/// <param name="cancellationToken">Cancelled when the map no longer needs the tile.</param>
public delegate ValueTask<ReadOnlyMemory<byte>?> MapTileLoader(MapTileRequest request, CancellationToken cancellationToken);
