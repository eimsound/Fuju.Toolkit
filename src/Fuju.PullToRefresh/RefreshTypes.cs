namespace Fuju.PullToRefresh;

/// <summary>Which way the content is pulled to refresh it: WinUI's <c>RefreshPullDirection</c>.</summary>
/// <remarks>
/// The horizontal directions follow the layout direction, as WinUI's mirrored layout makes them: in right-to-left layout
/// <see cref="LeftToRight"/> pulls from the right edge, where a horizontal list starts.
/// </remarks>
public enum RefreshPullDirection : byte
{
    /// <summary>Down from the top, past the list's start: the default.</summary>
    TopToBottom,

    /// <summary>Up from the bottom, past the list's end.</summary>
    BottomToTop,

    /// <summary>From the start edge towards the end edge (from the left; from the right in right-to-left layout), past the list's start.</summary>
    LeftToRight,

    /// <summary>From the end edge towards the start edge (from the right; from the left in right-to-left layout), past the list's end.</summary>
    RightToLeft,
}

/// <summary>Where a pull to refresh is: WinUI's <c>RefreshVisualizerState</c>.</summary>
public enum RefreshVisualizerState : byte
{
    /// <summary>Nothing is pulled and no refresh runs: the indicator is out of sight.</summary>
    Idle,

    /// <summary>
    /// The content is pulled from where a refresh cannot start (the list was not at its start when the gesture began):
    /// the indicator shows, and letting go refreshes nothing.
    /// </summary>
    Peeking,

    /// <summary>The content is pulled, short of the threshold: letting go refreshes nothing.</summary>
    Interacting,

    /// <summary>The content is pulled past the threshold: letting go refreshes.</summary>
    Pending,

    /// <summary>A refresh runs, until the application completes it.</summary>
    Refreshing,
}

/// <summary>
/// A refresh the user or the application asked for: WinUI's <c>RefreshRequestedEventArgs</c>. The refresh ends when the
/// handler returns, unless it took a deferral with <see cref="GetDeferral"/>; then it ends once every deferral taken is
/// completed.
/// </summary>
public sealed class RefreshRequestedEventArgs
{
    private readonly PullToRefreshNode _owner;
    private readonly int _request;
    private int _count;

    internal RefreshRequestedEventArgs(PullToRefreshNode owner, int request)
    {
        _owner = owner;
        _request = request;
        _count = 1; // The raise's own: no handler's deferral can end the refresh before every handler has run.
    }

    /// <summary>
    /// Keeps the refresh running past the handler's return, until the deferral is completed (<see cref="RefreshDeferral.Complete"/>,
    /// or disposing it). Complete it on the window's thread.
    /// </summary>
    public RefreshDeferral GetDeferral()
    {
        _count++;
        return new RefreshDeferral(this);
    }

    // Source: RefreshVisualizerEventArgs.cpp:41-69 and RefreshVisualizer.cpp:474-480: one count per deferral and one held
    // while the handlers run; the refresh completes when the count reaches zero.
    internal void Release()
    {
        if (--_count == 0)
            _owner.CompleteRefresh(_request);
    }
}

/// <summary>Holds a refresh open until it is completed: <see cref="RefreshRequestedEventArgs.GetDeferral"/>.</summary>
public sealed class RefreshDeferral : IDisposable
{
    private RefreshRequestedEventArgs? _request;

    internal RefreshDeferral(RefreshRequestedEventArgs request)
    {
        _request = request;
    }

    /// <summary>Completes this deferral; the refresh ends once every deferral taken is completed. A second call does nothing.</summary>
    public void Complete()
    {
        RefreshRequestedEventArgs? request = _request;
        _request = null;
        request?.Release();
    }

    /// <summary>Completes the deferral, as <see cref="Complete"/> does.</summary>
    public void Dispose() => Complete();
}

/// <summary>
/// A change of a pull to refresh's state: WinUI's <c>RefreshStateChangedEventArgs</c>. One instance is reused for every
/// change, so it is only valid during the handler call.
/// </summary>
public sealed class RefreshStateChangedEventArgs
{
    internal RefreshStateChangedEventArgs()
    {
    }

    /// <summary>The state before.</summary>
    public RefreshVisualizerState OldState { get; private set; }

    /// <summary>The state now.</summary>
    public RefreshVisualizerState NewState { get; private set; }

    internal void Set(RefreshVisualizerState oldState, RefreshVisualizerState newState)
    {
        OldState = oldState;
        NewState = newState;
    }
}
