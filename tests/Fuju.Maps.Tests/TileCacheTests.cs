namespace Fuju.Maps.Tests;

/// <summary>The tile cache: loading, cancelling, the least recently used drop, and ancestors and children standing in.</summary>
[TestClass]
public sealed class TileCacheTests
{
    private static TileStore Store(MapTileLoader loader)
    {
        MapSource source = TestWorld.Style().Sources[0];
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
    public void TheNearestAncestorWinsAndOneBeyondSixLevelsIsNotUsed()
    {
        TileStore store = Store(Never([]));
        TileId wanted = new(10, 300, 300);
        List<RenderTile> output = [];
        byte[] tile = TestWorld.Tile();
        store.Complete(wanted.AncestorAt(3), tile);
        store.Update(Cover(wanted), output);
        Assert.IsEmpty(output, "Seven levels up is out of reach.");

        store.Complete(wanted.AncestorAt(4), tile);
        store.Update(Cover(wanted), output);
        Assert.AreEqual(wanted.AncestorAt(4), output.Single().Tile.Id.Canonical, "Six levels up is close enough.");
        Assert.AreEqual(wanted, output[0].Square, "The ancestor draws in the requested tile's square.");
        Assert.AreEqual(1, store.LoadingCount);

        store.Complete(wanted.AncestorAt(8), tile);
        store.Update(Cover(wanted), output);
        Assert.AreEqual(wanted.AncestorAt(8), output.Single().Tile.Id.Canonical, "The nearer ancestor wins.");
    }

    [TestMethod]
    public void FourLoadedChildrenStandInForTheirParentAndThreeDoNot()
    {
        TileStore store = Store(Never([]));
        TileId parent = new(3, 2, 2);
        byte[] tile = TestWorld.Tile();
        for (int i = 0; i < 3; i++)
            store.Complete(parent.Child(i), tile);
        List<RenderTile> output = [];
        store.Update(Cover(parent), output);
        Assert.AreEqual(0, output.Count);
        store.Complete(parent.Child(3), tile);
        store.Update(Cover(parent), output);
        CollectionAssert.AreEquivalent(Enumerable.Range(0, 4).Select(i => parent.Child(i)).ToArray(), output.Select(t => t.Square).ToArray());
    }

    [TestMethod]
    public void ALoadThatLeavesTheViewIsCancelled()
    {
        List<CancellationToken> tokens = [];
        TileStore store = Store(Never(tokens));
        List<RenderTile> output = [];
        store.Update(Cover(new TileId(3, 1, 1), new TileId(3, 2, 1)), output);
        Assert.AreEqual(2, store.LoadingCount);
        store.Update(Cover(new TileId(3, 2, 1)), output);
        Assert.AreEqual(1, store.LoadingCount);
        Assert.IsTrue(tokens[0].IsCancellationRequested);
        Assert.IsFalse(tokens[1].IsCancellationRequested);
    }

    [TestMethod]
    public void TilesBeyondTheCapacityAreDroppedLeastRecentlyUsedFirst()
    {
        TileStore store = Store(TestWorld.Loader());
        store.Capacity = 2;
        TileId first = new(4, 0, 0), second = new(4, 1, 0), third = new(4, 2, 0);
        List<RenderTile> output = [];
        store.Update(Cover(first), output);
        store.Update(Cover(second), output);
        store.Update(Cover(first), output);
        store.Update(Cover(third), output);

        Assert.AreEqual(2, store.DataCount);
        Assert.AreEqual(TileStore.TileState.Loaded, store.StateOf(first), "The most recently revisited tile stays.");
        Assert.AreEqual(TileStore.TileState.None, store.StateOf(second));
        Assert.AreEqual(third, output.Single().Square);
    }

    [TestMethod]
    public void ATileThatArrivesIsDrawnAndAFailedOneKeepsItsError()
    {
        int calls = 0;
        TileStore store = Store((request, _) =>
        {
            calls++;
            if (request.Tile.X == 1)
                throw new InvalidOperationException("no tile");
            return ValueTask.FromResult<ReadOnlyMemory<byte>?>(TestWorld.Tile());
        });
        int changes = 0;
        store.Changed += () => changes++;
        List<RenderTile> output = [];
        store.Update(Cover(new TileId(3, 0, 0), new TileId(3, 1, 0)), output);
        store.Update(Cover(new TileId(3, 0, 0), new TileId(3, 1, 0)), output);
        Assert.AreEqual(2, calls);
        Assert.AreEqual(2, changes);
        Assert.AreEqual(new TileId(3, 0, 0), output.Single().Square);
        Assert.AreEqual(TileStore.TileState.Failed, store.StateOf(new TileId(3, 1, 0)));
        Assert.AreEqual("no tile", store.LastError?.Message);
        Assert.AreEqual(0, store.LoadingCount);
    }
}
