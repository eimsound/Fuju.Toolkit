using System.IO;
using System.IO.Compression;

namespace Fuju.Maps.Tests;

/// <summary>The decoder against vector-tile-spec 2.1's examples (§4.3.5), the fixture tiles, and malformed input.</summary>
[TestClass]
public sealed class VectorTileTests
{
    private static VectorTileLayer DecodeOne(int type, params uint[] geometry)
    {
        VectorTile tile = VectorTile.Decode(Proto.Tile(Proto.Layer("l", type, geometry)));
        return tile.GetLayer("l")!;
    }

    private static int[][] Parts(VectorTileLayer layer, int feature = 0)
    {
        (int first, int count) = layer.GetParts(feature);
        int[][] parts = new int[count][];
        for (int p = 0; p < count; p++)
            parts[p] = layer.GetPart(first + p).ToArray();
        return parts;
    }

    // ---- vector-tile-spec 2.1 §4.3.5, the arrays and coordinates as the specification writes them ----

    [TestMethod]
    public void ThePointAndMultiPointExamplesDecodeToTheirPoints()
    {
        CollectionAssert.AreEqual(new[] { 25, 17 }, Parts(DecodeOne(1, 9, 50, 34))[0]);
        int[][] multi = Parts(DecodeOne(1, 17, 10, 14, 3, 9));
        CollectionAssert.AreEqual(new[] { 5, 7 }, multi[0]);
        CollectionAssert.AreEqual(new[] { 3, 2 }, multi[1]);
    }

    [TestMethod]
    public void TheLineAndMultiLineExamplesDecodeToTheirLines()
    {
        CollectionAssert.AreEqual(new[] { 2, 2, 2, 10, 10, 10 }, Parts(DecodeOne(2, 9, 4, 4, 18, 0, 16, 16, 0))[0]);
        int[][] lines = Parts(DecodeOne(2, 9, 4, 4, 18, 0, 16, 16, 0, 9, 17, 17, 10, 4, 8));
        Assert.HasCount(2, lines);
        CollectionAssert.AreEqual(new[] { 2, 2, 2, 10, 10, 10 }, lines[0]);
        CollectionAssert.AreEqual(new[] { 1, 1, 3, 5 }, lines[1]);
    }

    [TestMethod]
    public void ThePolygonExamplesDecodeWithTheirRingsGroupedByWinding()
    {
        VectorTileLayer polygon = DecodeOne(3, 9, 6, 12, 18, 10, 12, 24, 44, 15);
        CollectionAssert.AreEqual(new[] { 3, 6, 8, 12, 20, 34 }, Parts(polygon)[0], "The closing vertex is not repeated.");
        Assert.IsTrue(polygon.StartsPolygon(0));

        VectorTileLayer multi = DecodeOne(3, 9, 0, 0, 26, 20, 0, 0, 20, 19, 0, 15, 9, 22, 2, 26, 18, 0, 0, 18, 17, 0, 15, 9, 4, 13, 26, 0, 8, 8, 0, 0, 7, 15);
        int[][] rings = Parts(multi);
        Assert.HasCount(3, rings);
        CollectionAssert.AreEqual(new[] { 0, 0, 10, 0, 10, 10, 0, 10 }, rings[0]);
        CollectionAssert.AreEqual(new[] { 11, 11, 20, 11, 20, 20, 11, 20 }, rings[1]);
        CollectionAssert.AreEqual(new[] { 13, 13, 13, 17, 17, 17, 17, 13 }, rings[2]);
        Assert.IsTrue(multi.StartsPolygon(0), "Polygon 1's exterior ring.");
        Assert.IsTrue(multi.StartsPolygon(1), "Positive area: a new polygon.");
        Assert.IsFalse(multi.StartsPolygon(2), "Negative area: a hole in polygon 2.");
    }

    [TestMethod]
    public void AVersionOneTileWoundTheOtherWayIsGroupedByItsFirstRing()
    {
        // The multipolygon example with every ring reversed: version 1 does not fix winding, so the first ring's decides.
        uint[] reversed =
        [
            Proto.Command(1, 1), Proto.ZigZag(0), Proto.ZigZag(0), Proto.Command(2, 3), Proto.ZigZag(0), Proto.ZigZag(10), Proto.ZigZag(10), Proto.ZigZag(0), Proto.ZigZag(0), Proto.ZigZag(-10), Proto.Command(7, 1),
            Proto.Command(1, 1), Proto.ZigZag(13), Proto.ZigZag(13), Proto.Command(2, 3), Proto.ZigZag(4), Proto.ZigZag(0), Proto.ZigZag(0), Proto.ZigZag(4), Proto.ZigZag(-4), Proto.ZigZag(0), Proto.Command(7, 1),
        ];
        VectorTileLayer layer = VectorTile.Decode(Proto.Tile(Proto.Layer("l", 3, reversed, version: 1))).GetLayer("l")!;
        Assert.AreEqual(1, layer.Version);
        Assert.IsTrue(layer.StartsPolygon(0));
        Assert.IsFalse(layer.StartsPolygon(1), "Wound the other way from the first: a hole.");
    }

    // ---- The fixture tiles ----

    [TestMethod]
    public void TheFixtureTileDecodesItsLayersFeaturesAndValues()
    {
        VectorTile tile = VectorTile.Decode(FixtureTiles.World);
        Assert.HasCount(3, tile.Layers.ToArray());
        VectorTileLayer places = tile.GetLayer("places")!;
        Assert.AreEqual(4096, places.Extent);
        Assert.AreEqual(2, places.Version);
        Assert.AreEqual(3, places.FeatureCount);
        Assert.AreEqual(GeometryType.Point, places.GetGeometryType(0));
        Assert.AreEqual(20UL, places.GetId(0));
        Assert.IsTrue(places.TryGetProperty(0, "name", out FeatureValue name));
        Assert.AreEqual("Alpha", name.AsString);
        Assert.IsTrue(places.TryGetProperty(0, "capital", out FeatureValue capital));
        Assert.AreEqual(FeatureValueKind.Boolean, capital.Kind);
        Assert.IsTrue(capital.AsBoolean);
        Assert.IsTrue(places.TryGetProperty(2, "population", out FeatureValue population));
        Assert.AreEqual(1.5e6, population.AsNumber, "A double value.");
        Assert.IsFalse(places.TryGetProperty(2, "capital", out _), "Gamma has no capital tag.");
        CollectionAssert.AreEqual(new[] { 2048, 3072 }, Parts(places, 2)[0]);

        VectorTileLayer water = tile.GetLayer("water")!;
        Assert.HasCount(2, Parts(water));
        Assert.IsTrue(water.StartsPolygon(0));
        Assert.IsFalse(water.StartsPolygon(1), "The island is a hole.");

        VectorTileLayer roads = tile.GetLayer("roads")!;
        CollectionAssert.AreEqual(new[] { 2048, -256, 2048, 4352 }, Parts(roads, 1)[0], "Coordinates beyond the extent are kept.");
    }

    [TestMethod]
    public void AGzipTileDecodesAsTheSameTile()
    {
        VectorTile plain = VectorTile.Decode(FixtureTiles.World);
        VectorTile gzip = VectorTile.Decode(FixtureTiles.WorldGzip);
        Assert.AreEqual(plain.Layers.Length, gzip.Layers.Length);
        CollectionAssert.AreEqual(Parts(plain.GetLayer("roads")!, 0)[0], Parts(gzip.GetLayer("roads")!, 0)[0]);

        using MemoryStream zlib = new();
        using (ZLibStream z = new(zlib, CompressionLevel.Optimal, leaveOpen: true))
            z.Write(FixtureTiles.World);
        Assert.AreEqual(3, VectorTile.Decode(zlib.ToArray()).Layers.Length, "zlib streams decode too.");
    }

    // ---- Edge cases ----

    [TestMethod]
    public void UnpackedRepeatedFieldsAndDefaultsAreRead()
    {
        // Geometry and tags written unpacked (one varint per field), no version and no extent fields: version 1 and
        // extent 4096 are vector_tile.proto's defaults.
        Proto feature = new Proto().Field(2, 0).Field(2, 0).Field(3, 1).Field(4, 9).Field(4, 50).Field(4, 34);
        byte[] layer = new Proto().Text(1, "l").Bytes(2, feature.ToArray()).Text(3, "k").Bytes(4, new Proto().Key(4, 0).Varint(unchecked((ulong)-3L)).ToArray()).ToArray();
        VectorTileLayer l = VectorTile.Decode(Proto.Tile(layer)).GetLayer("l")!;
        Assert.AreEqual(1, l.Version);
        Assert.AreEqual(4096, l.Extent);
        CollectionAssert.AreEqual(new[] { 25, 17 }, Parts(l)[0]);
        Assert.IsTrue(l.TryGetProperty(0, "k", out FeatureValue v));
        Assert.AreEqual(-3, v.AsNumber, "int_value is a two's complement int64.");
    }

    [TestMethod]
    public void ValueTypesAreReadAsTheSpecificationDefinesThem()
    {
        byte[] Value(Proto p) => p.ToArray();
        Proto feature = new Proto().Packed(2, 0, 0, 1, 1, 2, 2, 3, 3, 4, 4).Field(3, 1).Packed(4, 9, 0, 0);
        Proto layer = new Proto().Field(15, 2).Text(1, "l").Bytes(2, feature.ToArray());
        foreach (string k in new[] { "float", "uint", "sint", "bool", "string" })
            layer.Text(3, k);
        layer.Bytes(4, Value(new Proto().Key(2, 5).Raw(BitConverter.GetBytes(1.5f))));
        layer.Bytes(4, Value(new Proto().Field(5, ulong.MaxValue)));
        layer.Bytes(4, Value(new Proto().Field(6, Proto.ZigZag(-7))));
        layer.Bytes(4, Value(new Proto().Field(7, 1)));
        layer.Bytes(4, Value(new Proto().Text(1, "é")));
        VectorTileLayer l = VectorTile.Decode(Proto.Tile(layer.ToArray())).GetLayer("l")!;
        l.TryGetProperty(0, "float", out FeatureValue f);
        l.TryGetProperty(0, "uint", out FeatureValue u);
        l.TryGetProperty(0, "sint", out FeatureValue s);
        l.TryGetProperty(0, "bool", out FeatureValue b);
        l.TryGetProperty(0, "string", out FeatureValue str);
        Assert.AreEqual(1.5, f.AsNumber);
        Assert.AreEqual((double)ulong.MaxValue, u.AsNumber);
        Assert.AreEqual(-7, s.AsNumber);
        Assert.IsTrue(b.AsBoolean);
        Assert.AreEqual("é", str.AsString);
    }

    [TestMethod]
    public void MalformedFeaturesAreSkippedAndTheRestKept()
    {
        uint[] point = [9, 50, 34];
        byte[][] bad =
        [
            Proto.Layer("l", 1, [Proto.Command(1, 1000), 2, 2]), // A count larger than the data left.
            Proto.Layer("l", 2, [Proto.Command(2, 1), 2, 2]), // LineTo before MoveTo.
            Proto.Layer("l", 3, [9, 0, 0, Proto.Command(2, 2), 20, 0, 0, 20]), // A ring never closed.
            Proto.Layer("l", 1, [Proto.Command(5, 1), 0, 0]), // An unknown command.
            Proto.Layer("l", 0, point), // GeomType UNKNOWN: decoders may ignore it.
            Proto.Layer("l", 1, point, tags: [0, 5], keys: ["k"], values: ["v"]), // A value index out of range.
            Proto.Layer("l", 1, point, tags: [0], keys: ["k"], values: ["v"]), // An odd number of tags.
            Proto.Layer("l", 2, [9, 0, 0]), // A line of one vertex.
        ];
        foreach (byte[] layer in bad)
        {
            VectorTileLayer l = VectorTile.Decode(Proto.Tile(layer)).GetLayer("l")!;
            Assert.AreEqual(0, l.FeatureCount);
            Assert.AreEqual(1, l.SkippedFeatures);
        }

        // A good feature beside a bad one survives.
        Proto good = new Proto().Field(3, 1).Packed(4, point);
        Proto badFeature = new Proto().Field(3, 2).Packed(4, Proto.Command(2, 1), 0, 0);
        VectorTileLayer mixed = VectorTile.Decode(Proto.Tile(new Proto().Text(1, "l").Bytes(2, badFeature.ToArray()).Bytes(2, good.ToArray()).ToArray())).GetLayer("l")!;
        Assert.AreEqual(1, mixed.FeatureCount);
        Assert.AreEqual(GeometryType.Point, mixed.GetGeometryType(0));
    }

    [TestMethod]
    public void TruncatedOrInvalidProtocolBuffersThrowInvalidDataException()
    {
        byte[] tile = FixtureTiles.World;
        Assert.ThrowsExactly<InvalidDataException>(() => VectorTile.Decode(tile.AsSpan(0, tile.Length - 3)));
        Assert.ThrowsExactly<InvalidDataException>(() => VectorTile.Decode(new byte[] { 0x1A, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0xFF, 0x01 }));
        Assert.ThrowsExactly<InvalidDataException>(() => VectorTile.Decode(new byte[] { 0x1A, 0x80 }), "A truncated varint.");
        Assert.ThrowsExactly<InvalidDataException>(() => VectorTile.Decode(new byte[] { 0x1B }), "Wire type 3 (groups) is not read.");
        Assert.ThrowsExactly<InvalidDataException>(() => VectorTile.Decode(Proto.Tile(new Proto().Field(15, 2).ToArray())), "A layer without a name.");
        Assert.ThrowsExactly<InvalidDataException>(() => VectorTile.Decode(Proto.Tile(Proto.Layer("l", 1, [9, 50, 34], extent: 0))), "Extent 0.");
        Assert.ThrowsExactly<InvalidDataException>(() => VectorTile.Decode(new byte[] { 0x1F, 0x8B, 0x08, 0x00, 0x01 }), "Corrupt gzip.");
    }

    [TestMethod]
    public void UnknownFieldsAreSkippedAndLaterVersionsAndRepeatedNamesLeftOut()
    {
        byte[] layer = Proto.Layer("l", 1, [9, 50, 34]);
        byte[] withUnknown = new Proto().Field(16, 7).Raw(Proto.Tile(layer)).Key(17, 1).Raw(1, 2, 3, 4, 5, 6, 7, 8).Key(18, 5).Raw(1, 2, 3, 4).ToArray();
        Assert.AreEqual(1, VectorTile.Decode(withUnknown).Layers.Length);

        VectorTile skipped = VectorTile.Decode(Proto.Tile(layer, Proto.Layer("v3", 1, [9, 50, 34], version: 3), layer));
        Assert.AreEqual(1, skipped.Layers.Length);
        Assert.AreEqual(2, skipped.SkippedLayers);
        Assert.AreEqual(0, VectorTile.Decode([]).Layers.Length, "An empty tile has no layers.");
    }
}
