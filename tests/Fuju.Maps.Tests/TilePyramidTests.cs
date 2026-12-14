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
        // x = (180 + lng) / 360; y = (180 − (180/π)·ln(tan(π/4 + lat·π/360))) / 360 (mercator_coordinate.ts).
        Assert.AreEqual(0.5, WebMercator.XFromLongitude(0));
        Assert.AreEqual(0, WebMercator.XFromLongitude(-180));
        Assert.AreEqual(0.5, WebMercator.YFromLatitude(0), 1e-15);
        Assert.AreEqual(0, WebMercator.YFromLatitude(WebMercator.MaxLatitude), 1e-8, "The world square ends at ±85.051129°.");
        Assert.AreEqual(1, WebMercator.YFromLatitude(-WebMercator.MaxLatitude), 1e-8);
        double lat = 48.8566;
        double expected = (180 - (180 / Math.PI * Math.Log(Math.Tan((Math.PI / 4) + (lat * Math.PI / 360))))) / 360;
        Assert.AreEqual(expected, WebMercator.YFromLatitude(lat), 1e-15);
        Assert.AreEqual(lat, WebMercator.LatitudeFromY(WebMercator.YFromLatitude(lat)), 1e-12);
        Assert.AreEqual(512 * 8, WebMercator.WorldSize(3), "512 pixels at zoom 0, doubling with each level.");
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
        Assert.AreEqual(5, tile.TmsY);
        Assert.AreEqual("https://t/3/4/2.pbf?tms=5", tile.FormatUrl("https://t/{z}/{x}/{y}.pbf?tms={-y}"));
        Assert.AreEqual(0, tile.Bounds.West, 1e-12);
        Assert.AreEqual(45, tile.Bounds.East, 1e-12);
        Assert.AreEqual(new TileId(1, 1, 0), TileId.At(new LngLat(10, 10), 1));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => new TileId(2, 4, 0));
    }

    [TestMethod]
    public void TheLevelIsTheZoomFlooredForVectorAndRoundedForRaster()
    {
        Assert.AreEqual(3, TileCover.LevelFor(3.7, Vector));
        Assert.AreEqual(4, TileCover.LevelFor(3.7, new TileRange(0, 22, 512, true, null)));
        Assert.AreEqual(4, TileCover.LevelFor(3.2, new TileRange(0, 22, 256, false, null)), "256-pixel tiles: one level deeper.");
        Assert.AreEqual(0, TileCover.LevelFor(-1.5, Vector), "No level below 0.");
    }

    [TestMethod]
    public void AnUpturnedViewOfTwoTilesAtZoomOneIsCoveredByThoseTiles()
    {
        // At zoom 1 the world is 1024 px: a 512×256 view centred on (0, 0) spans x 256-768 and y 384-640.
        List<OverscaledTileId> tiles = Cover(View(512, 256, 0, 0, 1), Vector);
        HashSet<TileId> ids = [.. tiles.Select(t => t.Canonical)];
        Assert.IsTrue(ids.SetEquals([new(1, 0, 0), new(1, 1, 0), new(1, 0, 1), new(1, 1, 1)]));
        Assert.IsTrue(tiles.All(t => t.Wrap == 0 && t.OverscaledZ == 1));
    }

    [TestMethod]
    public void AFractionalZoomCoversWithTheFlooredLevelAndATurnedViewCoversWhatItTouches()
    {
        // At zoom 2.5 tiles of level 2 are 512·2^0.5 ≈ 724 px. Count the tiles a 400×100 strip touches, upright and turned.
        MapTransform upright = View(400, 100, 10, 10, 2.5);
        List<OverscaledTileId> a = Cover(upright, Vector);
        Assert.IsTrue(a.All(t => t.Canonical.Z == 2));
        AssertCoverMatchesBruteForce(upright, 2, a);

        foreach (double bearing in new[] { 30.0, 45, 90, -135, 179 })
        {
            MapTransform turned = View(400, 100, 10, 10, 4.3, bearing);
            AssertCoverMatchesBruteForce(turned, 4, Cover(turned, Vector));
        }
    }

    /// <summary>
    /// Checks the cover against a reference: every tile of the level whose square overlaps the screen, found by sampling
    /// the screen on a fine grid and taking the tile under each sample.
    /// </summary>
    private static void AssertCoverMatchesBruteForce(MapTransform t, int z, List<OverscaledTileId> cover)
    {
        HashSet<(long X, int Y)> expected = [];
        double tileWorld = t.WorldSize / (1 << z);
        for (double sx = 0; sx <= t.Width; sx += 2)
        {
            for (double sy = 0; sy <= t.Height; sy += 2)
            {
                (double wx, double wy) = t.ScreenToWorld(sx, sy);
                int row = (int)Math.Floor(wy / tileWorld);
                if (row >= 0 && row < (1 << z))
                    expected.Add(((long)Math.Floor(wx / tileWorld), row));
            }
        }

        HashSet<(long X, int Y)> actual = [.. cover.Select(c => (c.UnwrappedX, c.Canonical.Y))];
        Assert.IsTrue(expected.IsSubsetOf(actual), "Every tile on screen is covered.");
        // The cover is exact for the screen's polygon; sampling every 2 px can only miss a sliver at a tile corner.
        Assert.IsLessThanOrEqualTo(expected.Count + 2, actual.Count, "And hardly any more.");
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
        List<OverscaledTileId> tiles = Cover(View(800, 600, 2.35, 48.85, 8.4), range);
        Assert.IsTrue(tiles.All(t => t.OverscaledZ == 8 && t.Canonical.Z == 5 && t.IsOverscaled));
        Assert.AreEqual(tiles.Count, tiles.Distinct().Count());
        Assert.AreEqual(TileId.At(new LngLat(2.35, 48.85), 5), tiles[0].Canonical, "Nearest the centre first.");
    }

    [TestMethod]
    public void BelowTheSourcesMinimumOrOutsideItsBoundsThereAreNoTiles()
    {
        Assert.IsEmpty(Cover(View(800, 600, 0, 0, 2), new TileRange(4, 14, 512, false, null)));
        TileRange bounded = new(0, 14, 512, false, new GeoBounds(0, 0, 10, 10));
        List<OverscaledTileId> tiles = Cover(View(800, 600, 5, 5, 4), bounded);
        Assert.IsTrue(tiles.All(t => t.Canonical.Bounds.East > 0 && t.Canonical.Bounds.West < 10 && t.Canonical.Bounds.North > 0 && t.Canonical.Bounds.South < 10));
        Assert.IsNotEmpty(tiles);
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
