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
}
