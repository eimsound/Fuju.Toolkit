using System.Globalization;
using Fuju;
using Fuju.Fluent;
using Fuju.Graphics;
using Fuju.Maps;
using static Fuju.UI;

namespace Gallery;

/// <summary>
/// The page of <c>Fuju.Maps</c>: a map of a synthetic world, made on the fly as Mapbox Vector Tiles by
/// <see cref="SyntheticTiles"/> so that the page needs no network and no tile provider, with markers and a readout of the
/// camera.
/// </summary>
public static class MapsPage
{
    /// <summary>Builds the page.</summary>
    public static Node Content() => new MapsDemo();
}

internal sealed partial class MapsDemo : Component
{
    private static MapStyle? s_style;

    [State] public partial MapCamera Camera { get; set; } = new(new LngLat(10, 20), 3);

    [State] public partial string Picked { get; set; } = "Click the map to read the features under the pointer.";

    protected override Node Build()
    {
        MapNode map = MapsUI.Map(s_style ??= SyntheticTiles.CreateStyle(), SyntheticTiles.Load)
            .Camera(() => Camera, c => Camera = c)
            .Markers(
                MapsUI.Marker(new LngLat(0, 0), Marker("0, 0")).AccessibleName("Null Island"),
                MapsUI.Marker(new LngLat(12.5, 41.9), Marker("A")).AccessibleName("Marker A"));
        map.FixedHeight = 420;
        map.AccessibleName("Synthetic world map").TestId("map");
        map.OnPointerReleased(e =>
        {
            IReadOnlyList<MapFeature> features = map.QueryFeatures(e.Position, 2);
            Picked = features.Count == 0 ? "Nothing here." : string.Join(", ", features.Select(f => f.ToString()));
        });

        return Column(
            Text("Maps").TextStyle(FluentTextStyles.Title),
            Text("A vector map drawn from a MapLibre style and Mapbox Vector Tiles the application supplies. Drag to pan, scroll or pinch to zoom, double-click to zoom in. Arrow keys pan, + and - zoom, Shift with the left and right arrows turns.")
                .Wrap()
                .TextStyle(FluentTextStyles.Body),
            map,
            Text(() => string.Create(CultureInfo.InvariantCulture, $"Centre {Camera.Center.Latitude:0.###}, {Camera.Center.Longitude:0.###}; zoom {Camera.Zoom:0.##}; bearing {Camera.Bearing:0}")),
            Text(() => Picked).Wrap(),
            Row(
                Button("Zoom in", () => Camera = new MapCamera(Camera.Center, Camera.Zoom + 1, Camera.Bearing)),
                Button("Turn 30°", () => Camera = new MapCamera(Camera.Center, Camera.Zoom, Camera.Bearing + 30)),
                Button("Fit Italy", () => map.FitBounds(new GeoBounds(6.6, 36.6, 18.5, 47.1), new Edges(24))),
                Button("North up", () => map.EaseTo(new MapCamera(Camera.Center, Camera.Zoom, 0)))).Gap(8)
        ).Gap(12).Padding(24);
    }

    private static Node Marker(string text) =>
        Text(text).Padding(4, 2).Background(Color.Hex(0x1F4E79)).Foreground(Color.White).CornerRadius(4);
}

/// <summary>
/// A synthetic world served as Mapbox Vector Tiles, made for each tile when it is asked for: an ocean in the south, round
/// lakes, a grid of roads whose class follows how coarse its line is, a road that winds, and places at the crossings, named
/// by their row and column. Everything is in this file; no data is fetched.
/// </summary>
internal static class SyntheticTiles
{
    private const int Extent = 4096;
    private const int Buffer = 256;

    // Two cells in one local sprite. The top half marks a crossing, the lower half tiles the water.
    public static MapStyle CreateStyle()
    {
        const int width = 16;
        byte[] pixels = new byte[width * 32 * 4];
        void Pixel(int x, int y, int rgb)
        {
            int i = ((y * width) + x) * 4;
            pixels[i] = (byte)(rgb >> 16);
            pixels[i + 1] = (byte)(rgb >> 8);
            pixels[i + 2] = (byte)rgb;
            pixels[i + 3] = 255;
        }

        for (int y = 0; y < width; y++)
        {
            for (int x = 0; x < width; x++)
            {
                float radius = Math.Abs(x - 7.5f) + Math.Abs(y - 7.5f);
                if (radius <= 8)
                    Pixel(x, y, radius is > 2 and < 7 ? 0x1F4E79 : 0xFFFFFF);
                bool crest = y == 8 + (int)Math.Round(1.5 * Math.Sin(x * Math.PI / 8));
                Pixel(x, 16 + y, crest ? 0xD8EBFA : 0x9CC0E2);
            }
        }

        MapStyle style = MapStyle.Parse(Style);
        style.ApplySprite("""
            {"crossing":{"x":0,"y":0,"width":16,"height":16,"pixelRatio":2},
             "waves":{"x":0,"y":16,"width":16,"height":16}}
            """u8, new Bitmap(16, 32, pixels));
        return style;
    }

    public const string Style = """
        {
          "version": 8,
          "name": "Synthetic",
          "sources": { "world": { "type": "vector", "tiles": ["synthetic://{z}/{x}/{y}"], "maxzoom": 14 } },
          "layers": [
            { "id": "land", "type": "background", "paint": { "background-color": "#efe9dc" } },
            { "id": "water", "type": "fill", "source": "world", "source-layer": "water",
              "paint": { "fill-color": ["match", ["get", "class"], "ocean", "#9cc0e2", "#b4d3ef"], "fill-outline-color": "#7fa6cc" } },
            { "id": "waves", "type": "fill", "source": "world", "source-layer": "water",
              "filter": ["==", ["get", "class"], "ocean"],
              "paint": { "fill-pattern": "waves" } },
            { "id": "roads-casing", "type": "line", "source": "world", "source-layer": "roads",
              "filter": ["!=", ["get", "class"], "minor"],
              "layout": { "line-cap": "round", "line-join": "round" },
              "paint": { "line-color": "#b28a5a",
                "line-width": ["interpolate", ["exponential", 1.5], ["zoom"], 2, ["match", ["get", "class"], "motorway", 3, 2], 14, ["match", ["get", "class"], "motorway", 14, 9]] } },
            { "id": "roads", "type": "line", "source": "world", "source-layer": "roads",
              "layout": { "line-cap": "round", "line-join": "round" },
              "paint": {
                "line-color": ["match", ["get", "class"], "motorway", "#f2a65a", "primary", "#ffe08a", "#ffffff"],
                "line-width": ["interpolate", ["exponential", 1.5], ["zoom"], 2, ["match", ["get", "class"], "motorway", 1.5, "primary", 1, 0.5], 14, ["match", ["get", "class"], "motorway", 10, "primary", 6, 3]] } },
            { "id": "road-names", "type": "symbol", "source": "world", "source-layer": "roads",
              "filter": ["==", ["get", "class"], "primary"],
              "layout": { "symbol-placement": "line", "text-field": ["get", "name"], "text-size": 11 },
              "paint": { "text-color": "#5a4632", "text-halo-color": "#efe9dc", "text-halo-width": 1.5 } },
            { "id": "places", "type": "symbol", "source": "world", "source-layer": "places",
              "layout": { "icon-image": "crossing", "icon-size": ["step", ["get", "rank"], 1.5, 2, 1, 3, 0.75],
                          "text-optional": true, "text-field": "{name}", "text-size": ["step", ["get", "rank"], 15, 2, 13, 3, 11],
                          "text-anchor": "top", "text-offset": [0, 0.5], "symbol-sort-key": ["get", "rank"] },
              "paint": { "text-color": "#202020", "text-halo-color": "#ffffff", "text-halo-width": 1.5 } }
          ]
        }
        """;

    /// <summary>A tile loader that makes the tile asked for.</summary>
    public static ValueTask<ReadOnlyMemory<byte>?> Load(MapTileRequest request, CancellationToken cancellationToken) =>
        ValueTask.FromResult<ReadOnlyMemory<byte>?>(Make(request.Tile));

    public static byte[] Make(TileId tile)
    {
        double n = 1 << tile.Z;
        double size = 1 / n; // The tile's width in the world, 0 to 1.
        double x0 = tile.X * size, y0 = tile.Y * size;
        (int X, int Y) ToTile(double wx, double wy) => ((int)Math.Round((wx - x0) / size * Extent), (int)Math.Round((wy - y0) / size * Extent));

        Layer water = new("water");
        Layer roads = new("roads");
        Layer places = new("places");

        // The ocean: everything south of 0.62 of the world's height, cut to the tile and its buffer.
        const double coast = 0.62;
        if (y0 + size > coast)
        {
            int top = Math.Clamp(ToTile(0, coast).Y, -Buffer, Extent + Buffer);
            water.AddPolygon([[(-Buffer, top), (Extent + Buffer, top), (Extent + Buffer, Extent + Buffer), (-Buffer, Extent + Buffer)]], ("class", "ocean"));
        }

        // Lakes: circles on a coarse grid of the world, where a hash of the cell says so.
        const int lakeGrid = 16;
        for (int cy = (int)Math.Floor(y0 * lakeGrid) - 1; cy <= (int)Math.Floor((y0 + size) * lakeGrid) + 1; cy++)
        {
            for (int cx = (int)Math.Floor(x0 * lakeGrid) - 1; cx <= (int)Math.Floor((x0 + size) * lakeGrid) + 1; cx++)
            {
                if (cy < 0 || cy >= lakeGrid * coast || Hash(cx, cy) % 3 != 0)
                    continue;
                double cxw = (cx + 0.5) / lakeGrid, cyw = (cy + 0.5) / lakeGrid, r = 0.12 / lakeGrid;
                if (cxw + r < x0 || cxw - r > x0 + size || cyw + r < y0 || cyw - r > y0 + size)
                    continue;
                (int X, int Y)[] ring = new (int, int)[48];
                for (int i = 0; i < ring.Length; i++)
                {
                    double a = 2 * Math.PI * i / ring.Length;
                    ring[i] = ToTile(cxw + (r * Math.Cos(a)), cyw + (r * Math.Sin(a)));
                }

                water.AddPolygon([ring], ("class", "lake"));
            }
        }

        // Roads: a grid of lines four to a tile, classed by the coarsest grid they belong to.
        int level = tile.Z + 2;
        int lines = 1 << level;
        for (int i = (int)Math.Floor(x0 * lines); i <= (int)Math.Ceiling((x0 + size) * lines); i++)
        {
            (int X, int _) = ToTile((double)i / lines, 0);
            if (X < -Buffer || X > Extent + Buffer)
                continue;
            roads.AddLine([(X, -Buffer), (X, Extent + Buffer)], ("class", RoadClass(i, level)), ("name", "Avenue " + Name(i, level)));
        }

        for (int j = (int)Math.Floor(y0 * lines); j <= (int)Math.Ceiling((y0 + size) * lines); j++)
        {
            (int _, int Y) = ToTile(0, (double)j / lines);
            if (Y < -Buffer || Y > Extent + Buffer || (double)j / lines > coast)
                continue;
            roads.AddLine([(-Buffer, Y), (Extent + Buffer, Y)], ("class", RoadClass(j, level)), ("name", "Street " + Name(j, level)));
        }

        // A road that winds across each tile and goes on in the next, to see a name bend along it.
        if (y0 + (size * 0.5) < coast)
        {
            (int X, int Y)[] bends = new (int, int)[65];
            for (int i = 0; i < bends.Length; i++)
            {
                double along = (double)i / (bends.Length - 1);
                bends[i] = ((int)Math.Round(along * Extent), (int)Math.Round(Extent * (0.375 + (0.07 * Math.Sin(along * 4 * Math.PI)))));
            }

            roads.AddLine(bends, ("class", "primary"), ("name", "Winding River Road"));
        }

        // Places: at the crossings of the next coarser grid, in the tile (not its buffer), north of the coast.
        int placeLevel = tile.Z + 1;
        int grid = 1 << placeLevel;
        for (int j = (int)Math.Ceiling(y0 * grid); j < (y0 + size) * grid; j++)
        {
            for (int i = (int)Math.Ceiling(x0 * grid); i < (x0 + size) * grid; i++)
            {
                if ((double)j / grid > coast)
                    continue;
                (int X, int Y) = ToTile((double)i / grid, (double)j / grid);
                int rank = Rank(i, j, placeLevel);
                places.AddPoint(X, Y, ("name", "Place " + Name(j, placeLevel) + "-" + Name(i, placeLevel)), ("rank", rank));
            }
        }

        return Mvt.Tile(water, roads, places);
    }

    private static string RoadClass(int index, int level) =>
        Coarseness(index, level) >= level - 1 ? "motorway" : Coarseness(index, level) >= level - 4 ? "primary" : "minor";

    /// <summary>How many times the index halves evenly: a line of a coarser grid is more important.</summary>
    private static int Coarseness(int index, int level)
    {
        if (index == 0)
            return level;
        int c = 0;
        while ((index & 1) == 0 && c < level)
        {
            index >>= 1;
            c++;
        }

        return c;
    }

    private static int Rank(int i, int j, int level) =>
        Math.Clamp(1 + (level - Math.Min(Coarseness(i, level), Coarseness(j, level))) / 3, 1, 3);

    private static string Name(int index, int level)
    {
        // Name a line by its position in the world, so that the same line has the same name at every zoom.
        double at = (double)index / (1 << level);
        return ((int)Math.Round(at * 1000)).ToString(CultureInfo.InvariantCulture);
    }

    private static uint Hash(int x, int y)
    {
        unchecked
        {
            uint h = (uint)(x * 73856093) ^ (uint)(y * 19349663);
            h ^= h >> 13;
            h *= 0x5bd1e995;
            return h ^ (h >> 15);
        }
    }

    /// <summary>A tile layer being written.</summary>
    private sealed class Layer(string name)
    {
        public string Name { get; } = name;

        public List<byte[]> Features { get; } = [];

        public List<string> Keys { get; } = [];

        public List<object> Values { get; } = [];

        public void AddPoint(int x, int y, params (string Key, object Value)[] tags) =>
            Features.Add(Mvt.Feature(this, 1, Mvt.Geometry([[(x, y)]], close: false, point: true), tags));

        public void AddLine((int X, int Y)[] line, params (string Key, object Value)[] tags) =>
            Features.Add(Mvt.Feature(this, 2, Mvt.Geometry([line], close: false, point: false), tags));

        public void AddPolygon((int X, int Y)[][] rings, params (string Key, object Value)[] tags) =>
            Features.Add(Mvt.Feature(this, 3, Mvt.Geometry(rings, close: true, point: false), tags));

        public int Key(string key)
        {
            int i = Keys.IndexOf(key);
            if (i < 0)
            {
                Keys.Add(key);
                i = Keys.Count - 1;
            }

            return i;
        }

        public int Value(object value)
        {
            int i = Values.IndexOf(value);
            if (i < 0)
            {
                Values.Add(value);
                i = Values.Count - 1;
            }

            return i;
        }
    }

    /// <summary>A minimal writer of the MVT 2.1 protobuf messages (vector-tile-spec 2.1 §4).</summary>
    private static class Mvt
    {
        public static byte[] Tile(params Layer[] layers)
        {
            List<byte> tile = [];
            foreach (Layer layer in layers)
            {
                if (layer.Features.Count == 0)
                    continue;
                List<byte> body = [];
                Varint(body, (15 << 3) | 0);
                Varint(body, 2); // version
                Bytes(body, 1, System.Text.Encoding.UTF8.GetBytes(layer.Name));
                foreach (byte[] feature in layer.Features)
                    Bytes(body, 2, feature);
                foreach (string key in layer.Keys)
                    Bytes(body, 3, System.Text.Encoding.UTF8.GetBytes(key));
                foreach (object value in layer.Values)
                {
                    List<byte> v = [];
                    switch (value)
                    {
                        case string s:
                            Bytes(v, 1, System.Text.Encoding.UTF8.GetBytes(s));
                            break;
                        case int i:
                            Varint(v, (6 << 3) | 0);
                            Varint(v, (ulong)((i << 1) ^ (i >> 31)));
                            break;
                    }

                    Bytes(body, 4, [.. v]);
                }

                Varint(body, (5 << 3) | 0);
                Varint(body, Extent);
                Bytes(tile, 3, [.. body]);
            }

            return [.. tile];
        }

        public static byte[] Feature(Layer layer, int type, uint[] geometry, (string Key, object Value)[] tags)
        {
            List<byte> f = [];
            List<uint> t = [];
            foreach ((string key, object value) in tags)
            {
                t.Add((uint)layer.Key(key));
                t.Add((uint)layer.Value(value));
            }

            Packed(f, 2, t);
            Varint(f, (3 << 3) | 0);
            Varint(f, (ulong)type);
            Packed(f, 4, geometry);
            return [.. f];
        }

        public static uint[] Geometry((int X, int Y)[][] parts, bool close, bool point)
        {
            List<uint> g = [];
            int cx = 0, cy = 0;
            if (point)
            {
                g.Add(Command(1, parts[0].Length));
                foreach ((int x, int y) in parts[0])
                {
                    g.Add(ZigZag(x - cx));
                    g.Add(ZigZag(y - cy));
                    (cx, cy) = (x, y);
                }

                return [.. g];
            }

            foreach ((int X, int Y)[] part in parts)
            {
                g.Add(Command(1, 1));
                g.Add(ZigZag(part[0].X - cx));
                g.Add(ZigZag(part[0].Y - cy));
                (cx, cy) = part[0];
                g.Add(Command(2, part.Length - 1));
                for (int i = 1; i < part.Length; i++)
                {
                    g.Add(ZigZag(part[i].X - cx));
                    g.Add(ZigZag(part[i].Y - cy));
                    (cx, cy) = part[i];
                }

                if (close)
                    g.Add(Command(7, 1));
            }

            return [.. g];
        }

        private static uint Command(int id, int count) => (uint)((id & 7) | (count << 3));

        private static uint ZigZag(int n) => (uint)((n << 1) ^ (n >> 31));

        private static void Varint(List<byte> output, ulong value)
        {
            while (value >= 0x80)
            {
                output.Add((byte)(value | 0x80));
                value >>= 7;
            }

            output.Add((byte)value);
        }

        private static void Bytes(List<byte> output, int field, byte[] bytes)
        {
            Varint(output, (ulong)((field << 3) | 2));
            Varint(output, (ulong)bytes.Length);
            output.AddRange(bytes);
        }

        private static void Packed(List<byte> output, int field, IEnumerable<uint> values)
        {
            List<byte> body = [];
            foreach (uint v in values)
                Varint(body, v);
            Bytes(output, field, [.. body]);
        }
    }
}
