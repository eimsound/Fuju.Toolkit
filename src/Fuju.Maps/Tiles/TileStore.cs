namespace Fuju.Maps;

/// <summary>A tile to draw in a frame: a built tile, drawn within the square of <see cref="Square"/>.</summary>
/// <remarks>
/// The square is the tile the cover asked for; the tile drawn is that tile, or while it loads an ancestor (drawn larger,
/// cut to the square) or a child (drawn in its own quarter).
/// </remarks>
internal readonly struct RenderTile(BuiltTile tile, int wrap, TileId square)
{
    public BuiltTile Tile { get; } = tile;

    public int Wrap { get; } = wrap;

    /// <summary>The canonical square the tile is cut to, in world copy <see cref="Wrap"/>.</summary>
    public TileId Square { get; } = square;
}

/// <summary>
/// The tiles of one source: those loading, loaded (decoded once per canonical tile) and built (once per zoom level they
/// are shown at), kept up to a number of tiles and dropped least recently used first. Loads that leave the view are
/// cancelled. While a tile loads, a loaded ancestor or loaded children stand in for it, as maplibre-gl-js v6.22.0
/// src/tile/tile_manager.ts retains them.
/// </summary>
internal sealed class TileStore
{
    /// <summary>How many levels up an ancestor may stand in for a tile still loading.</summary>
    private const int AncestorLevels = 6;

    private readonly MapSource _source;
    private readonly Func<MapSource, OverscaledTileId, VectorTile, BuiltTile> _build;
    private readonly Dictionary<TileId, TileData> _data = [];
    private readonly Dictionary<OverscaledTileId, BuiltEntry> _built = [];
    private readonly List<TileId> _scratch = [];
    private readonly List<OverscaledTileId> _scratchBuilt = [];
    private MapTileLoader? _loader;
    private int _stamp;

    public TileStore(MapSource source, Func<MapSource, OverscaledTileId, VectorTile, BuiltTile> build)
    {
        _source = source;
        _build = build;
    }

    public MapSource Source => _source;

    /// <summary>How many decoded tiles are kept beyond those in view.</summary>
    public int Capacity { get; set; } = 64;

    /// <summary>Whether decoding runs on the thread pool; off in tests that need everything on one thread.</summary>
    public bool DecodesInBackground { get; set; } = true;

    /// <summary>Raised on the UI thread when a tile arrives or fails.</summary>
    public event Action? Changed;

    public MapTileLoader? Loader
    {
        get => _loader;
        set
        {
            if (_loader == value)
                return;
            _loader = value;
            Clear();
        }
    }

    public int LoadingCount { get; private set; }

    /// <summary>The last error a load threw, for the application to read.</summary>
    public Exception? LastError { get; private set; }

    internal int DataCount => _data.Count;

    internal int BuiltCount => _built.Count;

    /// <summary>A sheet changed. Keep decoded tiles and pending loads, and rebuild only the drawing data.</summary>
    internal void InvalidateBuckets() => _built.Clear();

    /// <summary>Drops every tile and cancels every load (a new loader, a new style).</summary>
    public void Clear()
    {
        foreach (TileData data in _data.Values)
            data.Cancel?.Cancel();
        _data.Clear();
        _built.Clear();
        LoadingCount = 0;
    }

    /// <summary>
    /// Asks for the tiles a frame covers and lists what to draw for them; cancels loads no longer covered and drops tiles
    /// beyond the capacity. Allocates nothing once its tables have grown, for a view whose tiles are loaded.
    /// </summary>
    public void Update(List<OverscaledTileId> cover, List<RenderTile> output)
    {
        _stamp++;
        output.Clear();
        foreach (OverscaledTileId id in cover)
        {
            TileData data = Request(id.Canonical);
            if (data.Decoded is not null)
            {
                output.Add(new RenderTile(Built(id, data.Decoded), id.Wrap, id.Canonical));
                continue;
            }

            if (data.State == TileState.Loading)
                Fallback(id, output);
        }

        Trim();
    }

    private TileData Request(TileId tile)
    {
        if (!_data.TryGetValue(tile, out TileData? data))
        {
            data = new TileData(tile);
            _data.Add(tile, data);
            Start(data);
        }

        data.Stamp = _stamp;
        return data;
    }

    private BuiltTile Built(OverscaledTileId id, VectorTile tile)
    {
        OverscaledTileId key = new(id.OverscaledZ, 0, id.Canonical);
        if (!_built.TryGetValue(key, out BuiltEntry? entry))
        {
            entry = new BuiltEntry(_build(_source, key, tile));
            _built.Add(key, entry);
        }

        entry.Stamp = _stamp;
        return entry.Tile;
    }

    /// <summary>Loaded children stand in for a loading tile where they are; else the nearest loaded ancestor does.</summary>
    private void Fallback(OverscaledTileId id, List<RenderTile> output)
    {
        TileId canonical = id.Canonical;
        if (canonical.Z < TileId.MaxZoom && id.OverscaledZ == canonical.Z && canonical.Z < _source.MaxZoom)
        {
            int found = 0;
            for (int i = 0; i < 4; i++)
            {
                if (_data.TryGetValue(canonical.Child(i), out TileData? child) && child.Decoded is not null)
                    found++;
            }

            if (found == 4)
            {
                for (int i = 0; i < 4; i++)
                {
                    TileId c = canonical.Child(i);
                    TileData child = _data[c];
                    child.Stamp = _stamp;
                    output.Add(new RenderTile(Built(new OverscaledTileId(c.Z, id.Wrap, c), child.Decoded!), id.Wrap, c));
                }

                return;
            }
        }

        TileId ancestor = canonical;
        for (int level = 0; level < AncestorLevels && ancestor.Z > 0 && ancestor.Z > _source.MinZoom; level++)
        {
            ancestor = ancestor.Parent;
            if (_data.TryGetValue(ancestor, out TileData? parent) && parent.Decoded is not null)
            {
                parent.Stamp = _stamp;
                output.Add(new RenderTile(Built(new OverscaledTileId(ancestor.Z, id.Wrap, ancestor), parent.Decoded), id.Wrap, canonical));
                return;
            }
        }
    }

    private void Start(TileData data)
    {
        if (_loader is null || data.Id.Z < _source.MinZoom)
        {
            data.State = TileState.Loaded;
            data.Decoded = VectorTile.Empty;
            return;
        }

        data.State = TileState.Loading;
        data.Cancel = new CancellationTokenSource();
        LoadingCount++;
        _ = LoadAsync(data, _loader, data.Cancel.Token);
    }

    private async Task LoadAsync(TileData data, MapTileLoader loader, CancellationToken token)
    {
        VectorTile? tile = null;
        Exception? error = null;
        try
        {
            ReadOnlyMemory<byte>? bytes = await loader(new MapTileRequest(_source, data.Id), token);
            if (bytes is not { Length: > 0 } memory)
            {
                tile = VectorTile.Empty;
            }
            else if (DecodesInBackground)
            {
                tile = await Task.Run(() => VectorTile.Decode(memory.Span), token);
            }
            else
            {
                tile = VectorTile.Decode(memory.Span);
            }
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            return;
        }
        catch (Exception e)
        {
            error = e;
        }

        if (token.IsCancellationRequested || !_data.TryGetValue(data.Id, out TileData? current) || current != data)
            return;
        LoadingCount--;
        data.Cancel = null;
        if (error is not null)
        {
            data.State = TileState.Failed;
            LastError = error;
        }
        else
        {
            data.State = TileState.Loaded;
            data.Decoded = tile;
        }

        Changed?.Invoke();
    }

    /// <summary>
    /// Cancels loads not asked for in this frame (unless the tile is a stand-in's), and drops the least recently used tiles
    /// beyond the capacity.
    /// </summary>
    private void Trim()
    {
        _scratch.Clear();
        foreach (KeyValuePair<TileId, TileData> pair in _data)
        {
            if (pair.Value.State == TileState.Loading && pair.Value.Stamp != _stamp)
                _scratch.Add(pair.Key);
        }

        foreach (TileId id in _scratch)
        {
            TileData data = _data[id];
            data.Cancel?.Cancel();
            _data.Remove(id);
            LoadingCount--;
        }

        while (_data.Count > Capacity)
        {
            TileId oldest = default;
            int oldestStamp = int.MaxValue;
            bool any = false;
            foreach (KeyValuePair<TileId, TileData> pair in _data)
            {
                if (pair.Value.Stamp != _stamp && pair.Value.Stamp < oldestStamp)
                {
                    oldest = pair.Key;
                    oldestStamp = pair.Value.Stamp;
                    any = true;
                }
            }

            if (!any)
                break;
            _data.Remove(oldest);
        }

        if (_built.Count > Capacity)
        {
            _scratchBuilt.Clear();
            foreach (KeyValuePair<OverscaledTileId, BuiltEntry> pair in _built)
            {
                if (pair.Value.Stamp != _stamp && !_data.ContainsKey(pair.Key.Canonical))
                    _scratchBuilt.Add(pair.Key);
            }

            foreach (OverscaledTileId id in _scratchBuilt)
                _built.Remove(id);
        }
    }

    /// <summary>Supplies a tile's bytes as if the loader had returned them (tests, and loaders that complete at once).</summary>
    internal void Complete(TileId tile, ReadOnlySpan<byte> bytes)
    {
        if (!_data.TryGetValue(tile, out TileData? data))
        {
            data = new TileData(tile);
            _data.Add(tile, data);
        }
        else if (data.State == TileState.Loading)
        {
            data.Cancel?.Cancel();
            LoadingCount--;
        }

        data.Cancel = null;
        data.State = TileState.Loaded;
        data.Decoded = bytes.IsEmpty ? VectorTile.Empty : VectorTile.Decode(bytes);

        // What was built from an earlier content of the tile is stale: build it again from this one at the next frame.
        _scratchBuilt.Clear();
        foreach (OverscaledTileId key in _built.Keys)
        {
            if (key.Canonical == tile)
                _scratchBuilt.Add(key);
        }

        foreach (OverscaledTileId key in _scratchBuilt)
            _built.Remove(key);
        Changed?.Invoke();
    }

    internal TileState StateOf(TileId tile) => _data.TryGetValue(tile, out TileData? data) ? data.State : TileState.None;

    internal enum TileState : byte
    {
        None,
        Loading,
        Loaded,
        Failed,
    }

    private sealed class TileData(TileId tile)
    {
        public TileId Id { get; } = tile;

        public TileState State;
        public CancellationTokenSource? Cancel;
        public int Stamp;

        /// <summary>The decoded tile once loaded.</summary>
        public VectorTile? Decoded;
    }

    private sealed class BuiltEntry(BuiltTile tile)
    {
        public BuiltTile Tile { get; } = tile;

        public int Stamp;
    }
}
