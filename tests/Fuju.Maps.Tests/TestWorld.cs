namespace Fuju.Maps.Tests;

/// <summary>A small style and tiles made in memory: land everywhere, and named places, for tests that mount a map.</summary>
internal static class TestWorld
{
    public const string StyleJson = """
        {
          "version": 8,
          "sources": { "world": { "type": "vector", "tiles": ["t://{z}/{x}/{y}"], "maxzoom": 14 } },
          "layers": [
            { "id": "bg", "type": "background", "paint": { "background-color": "#eeeeee" } },
            { "id": "land", "type": "fill", "source": "world", "source-layer": "land", "paint": { "fill-color": "#88aa66" } },
            { "id": "places", "type": "symbol", "source": "world", "source-layer": "places",
              "layout": { "text-field": "{name}", "text-size": 14, "symbol-sort-key": ["get", "rank"] },
              "paint": { "text-color": "#000000", "text-halo-color": "#ffffff", "text-halo-width": 1 } }
          ]
        }
        """;

    public static MapStyle Style() => MapStyle.Parse(StyleJson);

    /// <summary>A tile with a land square over all of it and the places given as (name, rank, x, y) in tile units.</summary>
    public static byte[] Tile(params (string Name, int Rank, int X, int Y)[] places)
    {
        // A square: move to (0, 0), three lines, close (the geometry commands of the MVT spec).
        // It runs 128 units past the tile on every side, as the data of real tiles does (their buffer), so that neighbours overlap.
        uint[] square = [Proto.Command(1, 1), Proto.ZigZag(-128), Proto.ZigZag(-128), Proto.Command(2, 3), Proto.ZigZag(4352), 0, 0, Proto.ZigZag(4352), Proto.ZigZag(-4352), 0, Proto.Command(7, 1)];
        byte[] land = Proto.Layer("land", 3, square);
        if (places.Length == 0)
            return Proto.Tile(land);
        List<string> names = [];
        foreach ((string name, _, _, _) in places)
            names.Add(name);

        // Keys: name, rank; values: each name then each rank.
        List<string> values = [.. names];
        Proto result = new Proto().Field(15, 2).Text(1, "places");
        for (int i = 0; i < places.Length; i++)
        {
            (string name, int rank, int x, int y) = places[i];
            Proto feature = new();
            feature.Packed(2, 0, (uint)i, 1, (uint)(places.Length + i));
            feature.Field(3, 1).Packed(4, Proto.Command(1, 1), Proto.ZigZag(x), Proto.ZigZag(y));
            result.Bytes(2, feature.ToArray());
        }

        result.Text(3, "name").Text(3, "rank");
        foreach (string v in values)
            result.Bytes(4, new Proto().Text(1, v).ToArray());
        foreach ((string _, int rank, int _, int _) in places)
            result.Bytes(4, new Proto().Field(5, (ulong)rank).ToArray()); // int_value is field 5, a varint.
        result.Field(5, 4096);
        return Proto.Tile(land, result.ToArray());
    }

    /// <summary>A loader that gives every tile the same content at once.</summary>
    public static MapTileLoader Loader(byte[]? tile = null)
    {
        byte[] bytes = tile ?? Tile();
        return (_, _) => ValueTask.FromResult<ReadOnlyMemory<byte>?>(bytes);
    }
}
