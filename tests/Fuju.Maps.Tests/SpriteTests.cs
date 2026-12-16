using Fuju.Graphics;
using Fuju.Testing;

namespace Fuju.Maps.Tests;

[TestClass]
public sealed class SpriteTests
{
    private static ReadOnlySpan<byte> Index => """
        {"pin":{"x":4,"y":0,"width":16,"height":8,"pixelRatio":2},
         "tile":{"x":0,"y":8,"width":8,"height":4}}
        """u8;

    private static Bitmap Sheet() => new(20, 12, new byte[20 * 12 * 4]);

    [TestMethod]
    public void AnInvalidReplacementPreservesTheSheetAndOtherSheetsAreIndependent()
    {
        MapStyle style = MapStyle.Parse("""
            {"version":8,"sprite":[{"id":"default","url":"base"},{"id":"rail","url":"trains"}],"sources":{},"layers":[]}
            """);
        Assert.AreEqual("trains", style.SpriteUrls["rail"]);
        using Bitmap sheet = Sheet();
        Assert.IsTrue(style.ApplySprite(Index, sheet));
        Assert.IsTrue(style.ApplySprite(Index, sheet, "rail"));
        SpriteCell? pin = style.Image("rail:pin");
        Assert.IsNotNull(pin);
        Assert.AreEqual(8f, pin.Width);
        Assert.AreEqual(4f, pin.Height);
        Assert.IsFalse(style.ApplySprite("""{"x":{"x":0,"y":0,"width":21,"height":1}}"""u8, sheet, "rail"));
        Assert.IsFalse(style.ApplySprite("""{"x":{"x":0,"y":0,"width":1,"height":1,"pixelRatio":0}}"""u8, sheet, "rail"));
        Assert.IsFalse(style.ApplySprite("{"u8, sheet, "rail"));
        Assert.AreSame(pin, style.Image("rail:pin"));
        Assert.IsTrue(style.ApplySprite("{}"u8, sheet, "rail"));
        Assert.IsNull(style.Image("rail:pin"));
        Assert.IsNotNull(style.Image("pin"));
    }

    [TestMethod]
    public void ALateSpriteRebuildsPlacedIconsAndTheirHitBoxesWithoutFetchingTiles()
    {
        MapStyle style = MapStyle.Parse("""
            {"version":8, "sprite":"places", "sources":{"s":{"type":"vector","tiles":["t"]}},
             "layers":[{"id":"icons","type":"symbol","source":"s","source-layer":"places",
               "layout":{"icon-image":["coalesce",["image",["get","name"]],["image","pin"]],
                         "icon-anchor":"left","icon-size":["get","rank"],"icon-offset":[2,0],"icon-rotate":90}}]}
            """);
        Assert.AreEqual(0, style.Diagnostics.Count);
        Assert.AreEqual("places", style.SpriteUrls["default"]);
        int calls = 0;
        byte[] data = TestWorld.Tile(("missing", 2, 2048, 2048));
        MapNode map = MapsUI.Map(style, (_, _) =>
        {
            calls++;
            return ValueTask.FromResult<ReadOnlyMemory<byte>?>(data);
        });
        using Bitmap sheet = Sheet();
        using UITest ui = Mount(map);
        int before = calls;
        Assert.IsGreaterThan(0, before);
        Assert.IsEmpty(map.QueryFeatures(new Point(200, 164)));
        Assert.IsTrue(style.ApplySprite(Index, sheet));
        ui.AdvanceTime(TimeSpan.FromSeconds(1));
        Assert.AreEqual(before, calls);
        StringAssert.Contains(ui.Sink.Describe(), "src=[4,0,16,8] dst=[204,146,16,8]");
        Assert.AreEqual("icons", map.QueryFeatures(new Point(200, 164)).Single().LayerId);
        Assert.IsEmpty(map.QueryFeatures(new Point(214, 150)));
        Assert.IsTrue(style.ApplySprite("{}"u8, sheet));
        ui.AdvanceTime(TimeSpan.FromSeconds(1));
        Assert.IsEmpty(map.QueryFeatures(new Point(200, 164)));
        Assert.AreEqual(before, calls);
    }

    [TestMethod]
    [DataRow(false)]
    [DataRow(true)]
    public void OnlyAnOptionalCollidingIconLetsItsTextShow(bool optional)
    {
        MapStyle style = MapStyle.Parse(TestWorld.StyleJson.Replace(
            "\"text-field\": \"{name}\"", "\"icon-image\":\"pin\",\"icon-size\":5,\"icon-optional\":" +
                (optional ? "true" : "false") + ",\"text-field\":\"{name}\"", StringComparison.Ordinal));
        using Bitmap sheet = Sheet();
        Assert.IsTrue(style.ApplySprite(Index, sheet));
        byte[] data = TestWorld.Tile(("A", 1, 2048, 2048), ("B", 2, 2304, 2048)); // 32 px apart. The icons are 40 px wide.
        MapNode map = MapsUI.Map(style, TestWorld.Loader(data));
        using UITest ui = Mount(map);
        List<LabelState> states = map.Renderer.Placement.Labels;
        LabelState a = states.Single(s => s.Instance.Text == "A");
        Assert.IsTrue(a.IconPlaced && a.TextPlaced);
        Assert.AreEqual(optional, states.Any(s => s.Instance.Text == "B" && s.TextPlaced));
        Assert.IsFalse(states.Any(s => s.Instance.Text == "B" && s.IconPlaced));
    }

    [TestMethod]
    public void BackgroundAndLandRepeatInBothDirectionsAndTheRoadFollowsEachSegment()
    {
        MapStyle style = MapStyle.Parse("""
            {"version":8,"sources":{"s":{"type":"vector","tiles":["t"]}},
             "layers":[{"id":"bg","type":"background","paint":{"background-pattern":"pin"}},
                       {"id":"park","type":"fill","source":"s","source-layer":"land","paint":{"fill-pattern":"tile"}},
                       {"id":"road","type":"line","source":"s","source-layer":"land","paint":{"line-pattern":"tile","line-width":4}}]}
            """);
        Assert.IsEmpty(style.Diagnostics);
        using Bitmap sheet = Sheet();
        Assert.IsTrue(style.ApplySprite(Index, sheet));
        MapNode map = MapsUI.Map(style, TestWorld.Loader());
        using UITest ui = Mount(map);
        string drawn = ui.Sink.Describe();
        StringAssert.Contains(drawn, "bitmap=20x12 source=[4,0,16,8] map=(0.5,0,0,0.5,");
        StringAssert.Contains(drawn, "source=[0,8,8,4] map=(16,0,0,16,");
        Assert.IsTrue(drawn.Split("wrap=Repeat,Repeat").Length >= 3, drawn);
        Assert.IsTrue(drawn.Split("wrap=Repeat,Clamp").Length >= 5, drawn);
    }

    [TestMethod]
    public void ALinePatternCarriesTheDistanceRoundACorner()
    {
        MapStyle style = MapStyle.Parse("""
            {"version":8,"sources":{"s":{"type":"vector","tiles":["t"]}},
             "layers":[{"id":"road","type":"line","source":"s","source-layer":"roads",
                        "paint":{"line-pattern":"tile","line-width":4}}]}
            """);
        // Start at the centre. Go 10 pixels east and 8 south. A repeat is 8 pixels, so the second
        // segment samples the image from 2 pixels down its width, starting 2 pixels above the turn.
        byte[] tile = Proto.Tile(Proto.Layer("roads", 2,
            [Proto.Command(1, 1), Proto.ZigZag(2048), Proto.ZigZag(2048), Proto.Command(2, 2), Proto.ZigZag(80), 0, 0, Proto.ZigZag(64)]));
        using Bitmap sheet = Sheet();
        Assert.IsTrue(style.ApplySprite(Index, sheet));
        using UITest ui = Mount(MapsUI.Map(style, TestWorld.Loader(tile)));
        StringAssert.Contains(ui.Sink.Describe(), "map=(0,16,-16,0,4288,4064) wrap=Repeat,Clamp");
    }

    [TestMethod]
    public void AnSdfIconTakesTheStyleColourAndARegularIconKeepsItsOwn()
    {
        MapStyle style = MapStyle.Parse("""
            {"version":8,"sources":{"s":{"type":"vector","tiles":["t"]}},
             "layers":[{"id":"station","type":"symbol","source":"s","source-layer":"places",
                        "layout":{"icon-image":"{name}"},"paint":{"icon-color":"#ff0000","icon-opacity":0.5}}]}
            """);
        using Bitmap sheet = Sheet();
        Assert.IsTrue(style.ApplySprite("""
            {"sdf":{"x":0,"y":0,"width":4,"height":8,"sdf":true},
             "rgb":{"x":4,"y":0,"width":16,"height":8}}
            """u8, sheet));
        byte[] data = TestWorld.Tile(("sdf", 1, 2048, 2048), ("rgb", 2, 2304, 2048));
        using UITest ui = Mount(MapsUI.Map(style, TestWorld.Loader(data)));
        string drawn = ui.Sink.Describe();
        StringAssert.Contains(drawn, "dst=[198,146,4,8] tint=rgba(1,0,0,0.5)");
        StringAssert.Contains(drawn, "dst=[224,146,16,8] tint=rgba(1,1,1,0.5)");
    }

    private static UITest Mount(MapNode map)
    {
        map.Renderer.DecodesInBackground = false;
        map.Camera = new MapCamera(new LngLat(0, 0), 0);
        UITest ui = UITest.Mount(() => map, new Size(400, 300), new TestOptions { PaintsIntoSink = true });
        ui.AdvanceTime(TimeSpan.FromSeconds(1));
        return ui;
    }
}
