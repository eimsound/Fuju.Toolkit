namespace Fuju.Maps.Tests;

/// <summary>The tile cache: loading, cancelling, the least recently used drop, and ancestors and children standing in.</summary>
[TestClass]
public sealed class TileCacheTests
{
    private static TileStore Store(MapTileLoader loader, out MapSource source)
    {
        source = TestWorld.Style().Sources[0];
        return new TileStore(source, (_, id, tile) => new BuiltTile(id, tile, [], [])) { Loader = loader, DecodesInBackground = false };
    }

    private static MapTileLoader Never(List<CancellationToken> tokens) => async (_, token) =>
    {
        tokens.Add(token);
        await Task.Delay(Timeout.Infinite, token);
        return null;
    };

    private static List<OverscaledTileId> Cover(params TileId[] tiles) => [.. tiles.Select(t => new OverscaledTileId(t.Z, 0, t))];

    [TestMethod]
    public void AnAncestorStandsInForATileStillLoading()
    {
        TileStore store = Store(Never([]), out _);
        TileId wanted = new(4, 5, 5);
        store.Complete(wanted.AncestorAt(2), TestWorld.Tile());
        List<RenderTile> output = [];
        store.Update(Cover(wanted), output);
        Assert.AreEqual(1, output.Count);
        Assert.AreEqual(wanted.AncestorAt(2), output[0].Tile.Id.Canonical, "The loaded ancestor's tile is drawn");
        Assert.AreEqual(wanted, output[0].Square, "in the place of the tile that is wanted.");
        Assert.AreEqual(1, store.LoadingCount);
    }

    [TestMethod]
    public void TheNearestAncestorWinsAndOneBeyondSixLevelsIsNotUsed()
    {
        TileStore store = Store(Never([]), out _);
        TileId wanted = new(10, 300, 300);
        store.Complete(wanted.AncestorAt(2), TestWorld.Tile());
        List<RenderTile> output = [];
        store.Update(Cover(wanted), output);
        Assert.AreEqual(0, output.Count, "Eight levels up is out of reach.");
        store.Complete(wanted.AncestorAt(6), TestWorld.Tile());
        store.Update(Cover(wanted), output);
        Assert.AreEqual(1, output.Count);
        Assert.AreEqual(6, output[0].Tile.Id.Canonical.Z);
        store.Complete(wanted.AncestorAt(8), TestWorld.Tile());
        store.Update(Cover(wanted), output);
        Assert.AreEqual(8, output[0].Tile.Id.Canonical.Z, "A nearer ancestor replaces a farther one.");
    }

    [TestMethod]
    public void FourLoadedChildrenStandInForTheirParentAndThreeDoNot()
    {
        TileStore store = Store(Never([]), out _);
        TileId parent = new(3, 2, 2);
        for (int i = 0; i < 3; i++)
            store.Complete(parent.Child(i), TestWorld.Tile());
        List<RenderTile> output = [];
        store.Update(Cover(parent), output);
        Assert.AreEqual(0, output.Count);
        store.Complete(parent.Child(3), TestWorld.Tile());
        store.Update(Cover(parent), output);
        Assert.AreEqual(4, output.Count);
        CollectionAssert.AreEquivalent(Enumerable.Range(0, 4).Select(i => parent.Child(i)).ToArray(), output.Select(t => t.Square).ToArray());
    }

    [TestMethod]
    public void ALoadThatLeavesTheViewIsCancelled()
    {
        List<CancellationToken> tokens = [];
        TileStore store = Store(Never(tokens), out _);
        List<RenderTile> output = [];
        store.Update(Cover(new TileId(3, 1, 1), new TileId(3, 2, 1)), output);
        Assert.AreEqual(2, store.LoadingCount);
        store.Update(Cover(new TileId(3, 2, 1)), output);
        Assert.AreEqual(1, store.LoadingCount);
        Assert.AreEqual(1, tokens.Count(t => t.IsCancellationRequested));
    }

    [TestMethod]
    public void TilesBeyondTheCapacityAreDroppedLeastRecentlyUsedFirst()
    {
        TileStore store = Store(Never([]), out _);
        store.Capacity = 3;
        List<RenderTile> output = [];
        for (int x = 0; x < 6; x++)
        {
            store.Complete(new TileId(4, x, 0), TestWorld.Tile());
            store.Update(Cover(new TileId(4, x, 0)), output);
        }

        Assert.AreEqual(1, output.Count);
        Assert.IsTrue(store.DataCount <= 3, "Kept " + store.DataCount);
        Assert.AreEqual(TileStore.TileState.Loaded, store.StateOf(new TileId(4, 5, 0)), "The latest is kept");
        Assert.AreEqual(TileStore.TileState.None, store.StateOf(new TileId(4, 0, 0)), "and the oldest is gone.");
    }

    [TestMethod]
    public async Task ATileThatArrivesIsDrawnAndAFailedOneKeepsItsError()
    {
        int calls = 0;
        TileStore store = Store((request, _) =>
        {
            calls++;
            if (request.Tile.X == 1)
                throw new InvalidOperationException("no tile");
            return ValueTask.FromResult<ReadOnlyMemory<byte>?>(TestWorld.Tile());
        }, out _);
        int changes = 0;
        store.Changed += () => changes++;
        List<RenderTile> output = [];
        store.Update(Cover(new TileId(3, 0, 0), new TileId(3, 1, 0)), output);
        await Task.Delay(50); // The loaders completed synchronously; the continuation has run by now.
        store.Update(Cover(new TileId(3, 0, 0), new TileId(3, 1, 0)), output);
        Assert.AreEqual(2, calls);
        Assert.AreEqual(2, changes);
        Assert.AreEqual(1, output.Count);
        Assert.AreEqual(TileStore.TileState.Failed, store.StateOf(new TileId(3, 1, 0)));
        Assert.AreEqual("no tile", store.LastError?.Message);
        Assert.AreEqual(0, store.LoadingCount);
    }

    [TestMethod]
    public void ATileThatCompletesAfterItWasBuiltIsBuiltAgainFromTheNewContent()
    {
        TileStore store = Store((_, _) => ValueTask.FromResult<ReadOnlyMemory<byte>?>(null), out _);
        TileId tile = new(3, 1, 1);
        List<RenderTile> output = [];
        store.Update(Cover(tile), output);
        store.Update(Cover(tile), output); // The loader's empty tile has arrived; it is built.
        Assert.AreEqual(1, output.Count);
        BuiltTile first = output[0].Tile;
        byte[] content = TestWorld.Tile(("Rome", 1, 100, 100));
        store.Complete(tile, content);
        store.Update(Cover(tile), output);
        Assert.AreNotSame(first, output[0].Tile, "The tile is built again.");
        Assert.AreEqual(2, output[0].Tile.Tile.Layers.Length, "with the layers of the new content.");
    }
}
