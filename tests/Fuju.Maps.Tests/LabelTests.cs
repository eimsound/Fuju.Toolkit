using Fuju.Typography;

namespace Fuju.Maps.Tests;

/// <summary>Which labels are shown does not depend on the order in which tiles arrive.</summary>
[TestClass]
public sealed class LabelTests
{
    /// <summary>Every glyph is 0.6 em wide, so labels have the same boxes on every machine.</summary>
    private sealed class FixedShaper : ISymbolShaper
    {
        public float ShapeLine(ReadOnlySpan<char> text, string[] fonts, float size, List<ShapedGlyph> output)
        {
            for (int i = 0; i < text.Length; i++)
                output.Add(new ShapedGlyph { Glyph = text[i], X = i * 0.6f * size, Cluster = i });
            return text.Length * 0.6f * size;
        }

        public (float Ascent, float Descent) Metrics(string[] fonts, float size) => (0.8f * size, 0.2f * size);
    }

    private static readonly TileId[] s_tiles = [new(2, 1, 1), new(2, 2, 1), new(2, 1, 2), new(2, 2, 2)];

    // The map's centre is the corner where four tiles meet, so labels near their edges collide across tiles.
    private static byte[] ContentOf(TileId tile) => tile.Equals(s_tiles[0])
        ? TestWorld.Tile(("Alpha", 1, 4000, 4000), ("Far", 5, 500, 500))
        : tile.Equals(s_tiles[1])
            ? TestWorld.Tile(("Bravo", 2, 40, 4000), ("Mid", 3, 2000, 2000))
            : tile.Equals(s_tiles[2])
                ? TestWorld.Tile(("Charlie", 4, 4000, 60), ("Delta", 4, 3900, 120))
                : TestWorld.Tile(("Echo", 6, 30, 30));

    private static string[] ShownWhenLoaded(int[] order)
    {
        MapTransform transform = new();
        transform.Resize(512, 512);
        transform.Jump(new MapCamera(new LngLat(0, 0), 2.5));
        MapRenderer renderer = new(transform) { DecodesInBackground = false, Shaper = new FixedShaper() };
        // Every tile first loads empty, at once; the test's content then replaces it, as a tile that arrives later does.
        renderer.SetStyle(TestWorld.Style(), static (_, _) => ValueTask.FromResult<ReadOnlyMemory<byte>?>(null));
        TileStore store = renderer.Stores[0];
        renderer.Update();
        foreach (int i in order)
        {
            store.Complete(s_tiles[i], ContentOf(s_tiles[i]));
            renderer.Update();
        }

        return [.. renderer.Placement.Labels.Where(l => l.Placed).Select(l => l.Instance.Text).Order(StringComparer.Ordinal)];
    }

    [TestMethod]
    public void TheSameLabelsAreShownWhateverOrderTheTilesLoadIn()
    {
        string[] expected = ShownWhenLoaded([0, 1, 2, 3]);
        Assert.IsTrue(expected.Length >= 3, "Shown: " + string.Join(", ", expected));
        Assert.IsTrue(expected.Length < 7, "Some of the colliding labels are left out: " + string.Join(", ", expected));
        foreach (int[] order in new[] { new[] { 3, 2, 1, 0 }, [1, 3, 0, 2], [2, 0, 3, 1], [0, 3, 1, 2] })
            CollectionAssert.AreEqual(expected, ShownWhenLoaded(order), "Loaded in order " + string.Join(",", order));
    }

    [TestMethod]
    public void OfTwoCollidingLabelsTheOneWithTheLowerSortKeyWinsAcrossTheTileEdge()
    {
        string[] shown = ShownWhenLoaded([3, 1, 0, 2]);
        CollectionAssert.Contains(shown, "Alpha");
        CollectionAssert.DoesNotContain(shown, "Bravo", "Bravo is 14 px from Alpha, in the next tile, with the higher sort key.");
    }
}
