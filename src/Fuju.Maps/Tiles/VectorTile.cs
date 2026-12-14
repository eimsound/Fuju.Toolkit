using System.IO;

namespace Fuju.Maps;

/// <summary>The kind of a map feature's geometry, as vector tiles and MapLibre's <c>$type</c> name it.</summary>
public enum GeometryType : byte
{
    /// <summary>A geometry of a kind the tile does not say; such features are skipped.</summary>
    Unknown = 0,

    /// <summary>One or more points.</summary>
    Point = 1,

    /// <summary>One or more lines.</summary>
    LineString = 2,

    /// <summary>One or more polygons, each an outer ring with holes.</summary>
    Polygon = 3,
}

/// <summary>
/// A decoded Mapbox Vector Tile (MVT 2.1): its layers, by name. Decoding reads the protocol buffer by hand, with no
/// reflection, into compact arrays per layer; see <see cref="Decode(ReadOnlySpan{byte})"/>.
/// </summary>
internal sealed class VectorTile
{
    private readonly VectorTileLayer[] _layers;

    private VectorTile(VectorTileLayer[] layers, int skippedLayers)
    {
        _layers = layers;
        SkippedLayers = skippedLayers;
    }

    public static VectorTile Empty { get; } = new([], 0);

    public ReadOnlySpan<VectorTileLayer> Layers => _layers;

    /// <summary>Layers left out: a version other than 1 or 2, or a name an earlier layer has.</summary>
    public int SkippedLayers { get; }

    public VectorTileLayer? GetLayer(string name)
    {
        foreach (VectorTileLayer layer in _layers)
        {
            if (layer.Name == name)
                return layer;
        }

        return null;
    }

    /// <summary>
    /// Decodes a tile's bytes, compressed with gzip or zlib or not (<see cref="TileBytes.Decompress"/>). Malformed protocol
    /// buffer data throws <see cref="InvalidDataException"/>; a feature whose geometry or tags are malformed is skipped and
    /// counted (<see cref="VectorTileLayer.SkippedFeatures"/>), as the specification lets decoders do.
    /// </summary>
    public static VectorTile Decode(ReadOnlySpan<byte> data)
    {
        byte[]? inflated = TileBytes.Decompress(data);
        if (inflated is not null)
            data = inflated;

        List<VectorTileLayer> layers = [];
        int skipped = 0;
        ProtoReader reader = new(data);
        while (reader.Next(out int field, out int wireType))
        {
            if (field == 3 && wireType == ProtoReader.LengthDelimited)
            {
                VectorTileLayer? layer = VectorTileLayer.Decode(reader.ReadBytes());
                bool duplicate = false;
                if (layer is not null)
                {
                    foreach (VectorTileLayer other in layers)
                        duplicate |= other.Name == layer.Name;
                }

                if (layer is null || duplicate)
                    skipped++;
                else
                    layers.Add(layer);
            }
            else
            {
                reader.Skip(wireType);
            }
        }

        return new VectorTile([.. layers], skipped);
    }
}
