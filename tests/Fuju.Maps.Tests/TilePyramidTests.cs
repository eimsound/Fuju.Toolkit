namespace Fuju.Maps.Tests;

/// <summary>Web Mercator, tile ids, and which tiles cover the view at fractional zooms and bearings.</summary>
[TestClass]
public sealed class TilePyramidTests
{
    private static readonly TileRange Vector = new(0, 14, 512, false, null);

    private static MapTransform View(float width, float height, double lng, double lat, double zoom, double bearing = 0)
    {
        MapTransform t = new();
        t.Resize(width, height);
        t.Jump(new MapCamera(new LngLat(lng, lat), zoom, bearing));
        return t;
    }

    private static List<OverscaledTileId> Cover(MapTransform t, TileRange range)
    {
        List<OverscaledTileId> tiles = [];
        TileCover.Compute(t, range, 0, tiles);
        return tiles;
    }

    [TestMethod]
    public void WebMercatorMatchesItsDefiningFormulae()
    {
        Assert.AreEqual(0.5, WebMercator.XFromLongitude(0));
        Assert.AreEqual(0, WebMercator.XFromLongitude(-180));
        Assert.AreEqual(0.5, WebMercator.YFromLatitude(0), 1e-15);
        Assert.AreEqual(0, WebMercator.YFromLatitude(90), 1e-8, "Latitude is clamped to the world square.");
        Assert.AreEqual(1, WebMercator.YFromLatitude(-90), 1e-8);
        // Paris in normalized Web Mercator, y = 1/2 − asinh(tan(latitude)) / (2π).
        const double ParisY = 0.34402840306757815;
        Assert.AreEqual(ParisY, WebMercator.YFromLatitude(48.8566), 1e-15);
        Assert.AreEqual(48.8566, WebMercator.LatitudeFromY(ParisY), 1e-12);
        Assert.AreEqual(4096, WebMercator.WorldSize(3), "512 pixels at zoom 0, doubling with each level.");
    }

    [TestMethod]
    public void TileIdsHaveTheirParentsChildrenBoundsAndUrls()
    {
        TileId tile = new(3, 4, 2);
        Assert.AreEqual(new TileId(2, 2, 1), tile.Parent);
        Assert.AreEqual(new TileId(1, 1, 0), tile.AncestorAt(1));
        Assert.AreEqual(new TileId(4, 9, 5), tile.Child(3));
        Assert.IsTrue(tile.AncestorAt(0).Contains(tile));
        Assert.IsFalse(tile.Contains(tile.Parent));
        Assert.AreEqual("https://t/3/4/2.pbf?tms=5", tile.FormatUrl("https://t/{z}/{x}/{y}.pbf?tms={-y}"));
        Assert.AreEqual(0, tile.Bounds.West, 1e-12);
        Assert.AreEqual(45, tile.Bounds.East, 1e-12);
        Assert.AreEqual(new TileId(1, 1, 0), TileId.At(new LngLat(10, 10), 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TileId(2, 4, 0));
    }

    [TestMethod]
    public void TheLevelIsTheZoomFlooredForVectorAndRoundedForRaster()
    {
        Assert.AreEqual(2, TileCover.LevelFor(2.5, Vector));
        Assert.AreEqual(3, TileCover.LevelFor(2.5, new TileRange(0, 22, 512, true, null)));
        Assert.AreEqual(4, TileCover.LevelFor(3.2, new TileRange(0, 22, 256, false, null)), "256-pixel tiles: one level deeper.");
        Assert.AreEqual(0, TileCover.LevelFor(-1.5, Vector), "No level below 0.");
    }

    [TestMethod]
    public void FractionalZoomCoversExactlyTheTilesTouchedByATurnedStrip()
    {
        // At zoom 2.5 each of the world's 4 × 4 tiles is about 724 pixels wide. An upright
        // 2200 × 100 strip spans all four columns in the middle two rows. At 45° it reaches
        // through the diagonal corners 1024 pixels from the center and into both adjacent tiles.
        for (int turn = -1; turn <= 1; turn++)
        {
            List<OverscaledTileId> expected = [];
            for (int x = 0; x < 4; x++)
            {
                for (int y = 0; y < 4; y++)
                {
                    int diagonal = turn > 0 ? x : 3 - x;
                    if (turn == 0 ? y is 1 or 2 : Math.Abs(y - diagonal) <= 1)
                        expected.Add(new OverscaledTileId(2, 0, new TileId(2, x, y)));
                }
            }

            List<OverscaledTileId> actual = Cover(View(2200, 100, 0, 0, 2.5, turn * 45), Vector);
            CollectionAssert.AreEquivalent(expected, actual, $"Bearing {turn * 45}°");
        }
    }

    [TestMethod]
    public void TheCoverCrossesTheAntimeridianIntoTheNextWorldCopy()
    {
        List<OverscaledTileId> tiles = Cover(View(600, 300, 179.9, 0, 3), Vector);
        Assert.IsTrue(tiles.Any(t => t.Wrap == 1 && t.Canonical.X == 0), "East of 180° is the next copy's column 0.");
        Assert.IsTrue(tiles.Any(t => t.Wrap == 0 && t.Canonical.X == 7));
    }

    [TestMethod]
    public void BeyondTheSourcesMaximumTilesAreOverscaledOncePerCanonicalTile()
    {
        TileRange range = new(0, 5, 512, false, null);
        // The view straddles longitude zero, slightly closer to the tile on the east side.
        List<OverscaledTileId> tiles = Cover(View(800, 600, 0.5, 3, 8.4), range);
        OverscaledTileId[] expected = [new(8, 0, new TileId(5, 16, 15)), new(8, 0, new TileId(5, 15, 15))];
        CollectionAssert.AreEqual(expected, tiles, "One per canonical tile, nearest the center first.");
    }

    [TestMethod]
    public void BelowTheSourcesMinimumOrOutsideItsBoundsThereAreNoTiles()
    {
        Assert.IsEmpty(Cover(View(800, 600, 0, 0, 2), new TileRange(4, 14, 512, false, null)));
        TileRange bounded = new(0, 14, 512, false, new GeoBounds(0, 0, 10, 10));
        List<OverscaledTileId> tiles = Cover(View(800, 600, 5, 5, 4), bounded);
        Assert.AreEqual(new TileId(4, 8, 7), tiles.Single().Canonical, "Only the tile northeast of (0, 0) intersects the bounds.");
    }

    [TestMethod]
    public void TheTileMatrixPutsATilesCornersWhereTheCameraShowsThem()
    {
        MapTransform t = View(800, 600, 13.4, 52.5, 10.6, 37);
        TileId tile = TileId.At(new LngLat(13.4, 52.5), 10);
        System.Numerics.Matrix3x2 m = t.TileToScreen(tile, 0, 8192);
        GeoBounds b = tile.Bounds;
        (double x, double y) = t.LngLatToScreen(new LngLat(b.West, b.North));
        System.Numerics.Vector2 corner = System.Numerics.Vector2.Transform(System.Numerics.Vector2.Zero, m);
        Assert.AreEqual(x, corner.X, 1e-2);
        Assert.AreEqual(y, corner.Y, 1e-2);
        (x, y) = t.LngLatToScreen(new LngLat(b.East, b.South));
        corner = System.Numerics.Vector2.Transform(new System.Numerics.Vector2(8192, 8192), m);
        Assert.AreEqual(x, corner.X, 1e-2);
        Assert.AreEqual(y, corner.Y, 1e-2);
    }
}
