using Fuju.Maps;

namespace Fuju.Maps.Tests;

[TestClass]
public sealed class MapStyleTests
{
    [TestMethod]
    public void ReadsSourcesAndLayers()
    {
        MapStyle style = FixtureStyle.Load();
        Assert.AreEqual("Fixture", style.Name);
        Assert.AreEqual(new MapCamera(new LngLat(0, 0), 1), style.Camera);
        Assert.AreEqual(2, style.Sources.Count);

        MapSource world = style.GetSource("world")!;
        Assert.AreEqual(MapSourceKind.Vector, world.Kind);
        Assert.AreEqual(0, world.MaxZoom);
        Assert.AreEqual(512, world.TileSize); // vector_tile_source.ts: always 512.
        Assert.AreEqual(256, style.GetSource("photo")!.TileSize);

        CollectionAssert.AreEqual(new[] { "background", "water", "roads", "dashed", "places-dots", "places", "photo" }, style.LayerIds.ToArray());
    }

    [TestMethod]
    public void RecordsWhatItLeavesOut()
    {
        MapStyle style = FixtureStyle.Load();
        string all = string.Join("\n", style.Diagnostics);
        StringAssert.Contains(all, "fill-extrusion");
        StringAssert.Contains(all, "used twice");
        StringAssert.Contains(all, "\"missing\"");
    }

    [TestMethod]
    public void DefaultsComeFromTheSpec()
    {
        MapStyle style = FixtureStyle.Load();
        var roads = (LineStyleLayer)style.Layers[2];
        Assert.AreEqual(1, roads.Cap.Constant); // round
        Assert.AreEqual(1, roads.Join.Constant);
        Assert.AreEqual(2f, roads.MiterLimit.Constant); // v8.json line-miter-limit.
        Assert.AreEqual(PropertyKind.Composite, roads.Width.Kind);
        Assert.AreEqual(PropertyKind.Source, roads.Color.Kind);

        var symbols = (SymbolStyleLayer)style.Layers[5];
        Assert.AreEqual(250f, symbols.Spacing.Constant);
        Assert.AreEqual(10f, symbols.TextMaxWidth.Constant);
        CollectionAssert.AreEqual(new[] { "Open Sans Regular", "Arial Unicode MS Regular" }, symbols.TextFont.Constant);

        var background = (BackgroundStyleLayer)style.Layers[0];
        Assert.AreEqual(1f, background.Opacity.Constant);
    }

    [TestMethod]
    public void LayerZoomRange()
    {
        MapStyle style = MapStyle.Parse("""
            { "version": 8, "sources": { "s": { "type": "vector", "tiles": ["t"] } },
              "layers": [ { "id": "a", "type": "fill", "source": "s", "source-layer": "l", "minzoom": 5, "maxzoom": 10 },
                          { "id": "b", "type": "fill", "source": "s", "source-layer": "l", "layout": { "visibility": "none" } } ] }
            """);
        StyleLayer a = style.Layers[0];
        Assert.IsFalse(a.ShowsAt(4.99));
        Assert.IsTrue(a.ShowsAt(5));
        Assert.IsTrue(a.ShowsAt(9.99));
        Assert.IsFalse(a.ShowsAt(10)); // style_layer.ts isHidden: zoom >= maxzoom.
        Assert.IsFalse(style.Layers[1].ShowsAt(5));
    }

    [TestMethod]
    public void TileJsonCompletesASource()
    {
        MapStyle style = MapStyle.Parse("""{ "version": 8, "sources": { "s": { "type": "vector", "url": "https://example.invalid/tiles.json" } }, "layers": [] }""");
        MapSource s = style.GetSource("s")!;
        Assert.AreEqual(0, s.Tiles.Count);
        Assert.IsTrue(style.ApplyTileJson("s", """{ "tilejson": "3.0.0", "tiles": ["https://example.invalid/{z}/{x}/{y}.pbf"], "minzoom": 0, "maxzoom": 14 }"""u8));
        Assert.AreEqual(1, s.Tiles.Count);
        Assert.AreEqual(14, s.MaxZoom);
        Assert.IsFalse(style.ApplyTileJson("nope", "{}"u8));
    }

    [TestMethod]
    public void InvalidJsonThrowsFormatException()
    {
        Assert.ThrowsExactly<FormatException>(() => MapStyle.Parse("{"));
        Assert.ThrowsExactly<FormatException>(() => MapStyle.Parse("[]"));
    }
}
