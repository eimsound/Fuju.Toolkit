using Fuju.Testing;

namespace Fuju.Maps.Tests;

/// <summary>What the map draws, read back from the software renderer's capture.</summary>
[TestClass]
public sealed class DrawingTests
{
    private static readonly Size s_size = new(400, 300);

    // The land of TestWorld covers every tile edge to edge over a grey background: any pixel that is not land is a gap.
    [TestMethod]
    [DataRow(0.0, 15.5)]
    [DataRow(40.0, 15.5)]
    [DataRow(40.0, 14.2)]
    [DataRow(-70.0, 16.0)]
    [DataRow(40.0, 3.3)]
    public void LandCoversTheViewWithoutSeamsOrStrayInkAtAnyBearing(double bearing, double zoom)
    {
        AssertLandEverywhere(TestWorld.Loader(TestWorld.Tile()), bearing, zoom);
    }

    // Only tiles of level 12 and above never arrive: an ancestor stands in for each tile of the view, drawn in the
    // tile's place, rotated with the map.
    [TestMethod]
    [DataRow(40.0, 15.5)]
    [DataRow(-25.0, 14.2)]
    public void AnAncestorStandingInCoversTheViewToo(double bearing, double zoom)
    {
        byte[] land = TestWorld.Tile();
        AssertLandEverywhere(async (request, token) =>
        {
            if (request.Tile.Z > 12)
                await Task.Delay(Timeout.Infinite, token);
            return land;
        }, bearing, zoom, firstSeenAt: 12.5);
    }

    private static void AssertLandEverywhere(MapTileLoader loader, double bearing, double zoom, double? firstSeenAt = null)
    {
        MapNode map = MapsUI.Map(TestWorld.Style(), loader);
        map.Renderer.DecodesInBackground = false;
        map.Camera = new MapCamera(new LngLat(2.3522, 48.8566), firstSeenAt ?? zoom, bearing);
        using UITest ui = UITest.Mount(() => map, s_size);
        if (firstSeenAt is not null)
        {
            ui.AdvanceTime(TimeSpan.FromSeconds(2)); // The level 12 tiles load; the zoom then leaves them as stand-ins.
            map.Camera = new MapCamera(new LngLat(2.3522, 48.8566), zoom, bearing);
        }

        ui.AdvanceTime(TimeSpan.FromSeconds(2));
        Image image = ui.Capture();
        Pixel land = Pixel.Of(Color.Hex(0x88AA66));
        int bad = 0;
        for (int y = 0; y < image.Height; y++)
        {
            for (int x = 0; x < image.Width; x++)
            {
                if (Pixel.Distance(image[x, y], land) > 6)
                    bad++;
            }
        }

        Assert.AreEqual(0, bad, "Pixels that are not land: " + bad + " " + image[200, 150].R + "," + image[200, 150].G);
    }

    // line-gap-width (v8.json paint_line): a casing of two lines, each line-width wide, either side of the path with the
    // gap between them: with a width of 4 and a gap of 10, ink from 5 to 9 pixels each side of the path.
    [TestMethod]
    [DataRow(0.0)]
    [DataRow(90.0)]
    public void ALineWithAGapWidthIsDrawnAsTwoLinesAroundTheGap(double bearing)
    {
        const string style = """
            { "version": 8, "sources": { "w": { "type": "vector", "tiles": ["t://{z}/{x}/{y}"] } },
              "layers": [
                { "id": "bg", "type": "background", "paint": { "background-color": "#ffffff" } },
                { "id": "road", "type": "line", "source": "w", "source-layer": "roads",
                  "paint": { "line-color": "#ff0000", "line-width": 4, "line-gap-width": 10 } } ] }
            """;
        // One line down the middle of the world's only tile.
        byte[] tile = Proto.Tile(Proto.Layer("roads", 2, [Proto.Command(1, 1), Proto.ZigZag(2048), Proto.ZigZag(-100), Proto.Command(2, 1), 0, Proto.ZigZag(4296)]));
        MapNode map = MapsUI.Map(MapStyle.Parse(style), TestWorld.Loader(tile));
        map.Renderer.DecodesInBackground = false; // Tiles are decoded where they arrive: no thread pool to wait for.
        map.Camera = new MapCamera(new LngLat(0, 0), 0, bearing);
        using UITest ui = UITest.Mount(() => map, s_size);
        ui.AdvanceTime(TimeSpan.FromSeconds(1));
        Image image = ui.Capture();
        Pixel red = Pixel.Of(Color.Hex(0xFF0000)), white = Pixel.Of(Color.White);
        // Across the line, from its centre at (200, 150): along x for a bearing of 0, along y for 90.
        Pixel At(int across) => bearing == 0 ? image[200 + across, 100] : image[100, 150 + across];
        for (int across = -14; across <= 14; across++)
        {
            int distance = Math.Abs(across);
            Pixel expected = distance is >= 6 and <= 8 ? red : distance is <= 4 or >= 10 ? white : At(across);
            if (distance is >= 6 and <= 8 or <= 4 or >= 10)
                Assert.IsTrue(Pixel.Distance(At(across), expected) < 8, $"{across} px across: {At(across)}");
        }
    }

    // A line's width is in screen pixels (v8.json paint_line line-width), so the map strokes it with Fuju's non-scaling
    // stroke: the stroke it hands over keeps its width and pattern while the map zooms, and Fuju moves its outline to each
    // new scale instead of stroking the line again.
    [TestMethod]
    public void AZoomKeepsALinesPixelWidthWithoutStrokingItAgain()
    {
        const string style = """
            { "version": 8, "sources": { "w": { "type": "vector", "tiles": ["t://{z}/{x}/{y}"] } },
              "layers": [
                { "id": "road", "type": "line", "source": "w", "source-layer": "roads",
                  "paint": { "line-color": "#ff0000", "line-width": 3 } } ] }
            """;
        byte[] tile = Proto.Tile(Proto.Layer("roads", 2, [Proto.Command(1, 1), Proto.ZigZag(2048), Proto.ZigZag(-100), Proto.Command(2, 1), 0, Proto.ZigZag(4296)]));
        MapNode map = MapsUI.Map(MapStyle.Parse(style), TestWorld.Loader(tile));
        map.Renderer.DecodesInBackground = false;
        map.Camera = new MapCamera(new LngLat(0, 0), 0.2);
        using UITest ui = UITest.Mount(() => map, s_size, new TestOptions { PaintsIntoSink = true });
        ui.AdvanceTime(TimeSpan.FromSeconds(1));
        for (int step = 0; step < 6; step++)
        {
            map.Camera = new MapCamera(new LngLat(0, 0), 0.2 + step * 0.15);
            ui.RunUntilIdle();
            string drawn = ui.Sink.Describe();
            StringAssert.Contains(drawn, "stroke=3 nonScaling=1", $"zoom {0.2 + step * 0.15}");
        }
    }

    // line-dasharray (v8.json paint_line): dash and gap lengths in line widths, so [2, 1] on a line 4 pixels wide is
    // 8 pixels on and 4 off, along the vertical line at x = 200.
    [TestMethod]
    public void ADashArrayCutsTheLineInLineWidths()
    {
        const string style = """
            { "version": 8, "sources": { "w": { "type": "vector", "tiles": ["t://{z}/{x}/{y}"] } },
              "layers": [
                { "id": "bg", "type": "background", "paint": { "background-color": "#ffffff" } },
                { "id": "road", "type": "line", "source": "w", "source-layer": "roads",
                  "paint": { "line-color": "#ff0000", "line-width": 4, "line-dasharray": [2, 1] } } ] }
            """;
        byte[] tile = Proto.Tile(Proto.Layer("roads", 2, [Proto.Command(1, 1), Proto.ZigZag(2048), Proto.ZigZag(-100), Proto.Command(2, 1), 0, Proto.ZigZag(4296)]));
        MapNode map = MapsUI.Map(MapStyle.Parse(style), TestWorld.Loader(tile));
        map.Renderer.DecodesInBackground = false;
        map.Camera = new MapCamera(new LngLat(0, 0), 0);
        using UITest ui = UITest.Mount(() => map, s_size);
        ui.AdvanceTime(TimeSpan.FromSeconds(1));
        Image image = ui.Capture();
        Pixel red = Pixel.Of(Color.Hex(0xFF0000)), white = Pixel.Of(Color.White);
        var runs = new List<(bool On, int Length)>();
        for (int y = 30; y < 270; y++)
        {
            Pixel p = image[200, y];
            bool on = Pixel.Distance(p, red) < 40, off = Pixel.Distance(p, white) < 40;
            if (!on && !off)
                continue; // A dash's anti-aliased end.
            if (runs.Count > 0 && runs[^1].On == on)
                runs[^1] = (on, runs[^1].Length + 1);
            else
                runs.Add((on, 1));
        }

        // Whole runs only, the first and last being cut by the window.
        List<(bool On, int Length)> inner = runs.GetRange(1, runs.Count - 2);
        Assert.IsTrue(inner.Count >= 30, $"{inner.Count} runs");
        foreach ((bool on, int length) in inner)
            Assert.IsTrue(on ? length is >= 6 and <= 8 : length is >= 3 and <= 5, $"{(on ? "dash" : "gap")} of {length} pixels");
    }

    // text-halo-blur (v8.json paint_symbol): the halo's edge fades into the map instead of ending sharp, so a blurred
    // halo leaves more pixels between the map's black and the halo's white, and reaches further from the glyphs.
    [TestMethod]
    public void AHaloWithABlurFadesWhereASharpOneEnds()
    {
        static (int Soft, int Lit) Halo(float blur)
        {
            string style = """
                { "version": 8, "sources": { "world": { "type": "vector", "tiles": ["t://{z}/{x}/{y}"] } },
                  "layers": [
                    { "id": "bg", "type": "background", "paint": { "background-color": "#000000" } },
                    { "id": "places", "type": "symbol", "source": "world", "source-layer": "places",
                      "layout": { "text-field": "{name}", "text-size": 20 },
                      "paint": { "text-color": "#000000", "text-halo-color": "#ffffff", "text-halo-width": 2, "text-halo-blur": BLUR } } ] }
                """.Replace("BLUR", blur.ToString(System.Globalization.CultureInfo.InvariantCulture));
            MapNode map = MapsUI.Map(MapStyle.Parse(style), TestWorld.Loader(TestWorld.Tile(("Lyon", 1, 2048, 2048))));
            map.Renderer.DecodesInBackground = false;
            map.Camera = new MapCamera(new LngLat(0, 0), 0);
            using UITest ui = UITest.Mount(() => map, s_size);
            ui.AdvanceTime(TimeSpan.FromSeconds(2));
            Image image = ui.Capture();
            int soft = 0, lit = 0;
            for (int y = 0; y < image.Height; y++)
            {
                for (int x = 0; x < image.Width; x++)
                {
                    byte g = image[x, y].G;
                    if (g > 8)
                        lit++;
                    if (g is > 8 and < 200)
                        soft++;
                }
            }

            return (soft, lit);
        }

        (int sharpSoft, int sharpLit) = Halo(0);
        (int blurredSoft, int blurredLit) = Halo(3);
        Assert.IsGreaterThan(0, sharpLit, "The sharp halo is drawn.");
        Assert.IsGreaterThan(sharpSoft * 3 / 2, blurredSoft, $"Mid-tone pixels: sharp {sharpSoft}, blurred {blurredSoft}");
        Assert.IsGreaterThan(sharpLit, blurredLit, $"Lit pixels: sharp {sharpLit}, blurred {blurredLit}");
    }

    [TestMethod]
    public void PanningFramesOfABlurredHaloAllocateNothing()
    {
        const string style = """
            { "version": 8, "sources": { "world": { "type": "vector", "tiles": ["t://{z}/{x}/{y}"] } },
              "layers": [
                { "id": "places", "type": "symbol", "source": "world", "source-layer": "places",
                  "layout": { "text-field": "{name}", "text-size": 20 },
                  "paint": { "text-halo-color": "#ffffff", "text-halo-width": 2, "text-halo-blur": 3 } } ] }
            """;
        MapNode map = MapsUI.Map(MapStyle.Parse(style), TestWorld.Loader(TestWorld.Tile(("Lyon", 1, 2048, 2048))));
        map.Renderer.DecodesInBackground = false;
        map.Camera = new MapCamera(new LngLat(0, 0), 0);
        using UITest ui = UITest.Mount(() => map, s_size);
        ui.AdvanceTime(TimeSpan.FromSeconds(2));
        Allocations.AssertNone(20, i =>
        {
            map.Camera = new MapCamera(new LngLat(i * 0.5, 0), 0);
            ui.RunUntilIdle();
        }, "pan frames with a blurred halo");
    }

    [TestMethod]
    public void PanningAndTurningFramesOfALineWithAGapWidthAllocateNothing()
    {
        const string style = """
            { "version": 8, "sources": { "w": { "type": "vector", "tiles": ["t://{z}/{x}/{y}"] } },
              "layers": [
                { "id": "road", "type": "line", "source": "w", "source-layer": "roads",
                  "paint": { "line-color": "#ff0000", "line-width": 4, "line-gap-width": 10 } } ] }
            """;
        byte[] tile = Proto.Tile(Proto.Layer("roads", 2, [Proto.Command(1, 1), Proto.ZigZag(2048), Proto.ZigZag(-100), Proto.Command(2, 1), 0, Proto.ZigZag(4296)]));
        MapNode map = MapsUI.Map(MapStyle.Parse(style), TestWorld.Loader(tile));
        map.Renderer.DecodesInBackground = false; // Tiles are decoded where they arrive: no thread pool to wait for.
        map.Camera = new MapCamera(new LngLat(0, 0), 1);
        using UITest ui = UITest.Mount(() => map, s_size);
        ui.AdvanceTime(TimeSpan.FromSeconds(1));
        Allocations.AssertNone(20, i =>
        {
            map.Camera = new MapCamera(new LngLat(i * 0.1, 0), 1, i * 3);
            ui.RunUntilIdle();
        }, "pan and turn frames with a gap width");
    }
}
