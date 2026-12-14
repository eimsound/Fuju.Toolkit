namespace Fuju.PullToRefresh;

/// <summary>The pull to refresh and its modifiers: <c>using static Fuju.PullToRefresh.PullToRefreshUI;</c>.</summary>
public static class PullToRefreshUI
{
    /// <summary>
    /// A scroller that is pulled past its start to refresh it: WinUI's <c>RefreshContainer</c> around a
    /// <c>ScrollViewer</c> or a list, with its <c>RefreshVisualizer</c>:
    /// <c>PullToRefresh(List(() =&gt; Items, Row), e =&gt; Reload(e.GetDeferral()))</c>.
    /// </summary>
    /// <param name="content">The scroll view or list pulled.</param>
    /// <param name="onRefresh">
    /// Refreshes the content. The refresh ends when it returns, or, if it took a deferral
    /// (<see cref="RefreshRequestedEventArgs.GetDeferral"/>), once the deferral is completed.
    /// </param>
    /// <remarks>
    /// <para>
    /// A finger or a trackpad's two fingers pull the content down past its top (or along the
    /// <see cref="PullDirection(PullToRefreshNode, RefreshPullDirection)"/>), and an arrow comes in with it, turning as the
    /// pull nears the threshold, four fifths of the indicator's 100-pixel band; past it, the arrow pulses, and letting go
    /// refreshes: the content stays 80 pixels in while the arrow spins, until the refresh completes. A pull that starts
    /// with the list away from its start only peeks. The mouse and the wheel do not pull, as in WinUI; F5 or
    /// <c>Ctrl</c>+<c>R</c> (<c>Command</c>+<c>R</c> on macOS) refresh while focus is inside, and
    /// <see cref="PullToRefreshNode.RequestRefresh"/> refreshes from code, such as a refresh button, which WinUI recommends
    /// beside it for users without touch.
    /// </para>
    /// <para>
    /// Accessibility: a group that offers a "Refresh" action (<see cref="PullToRefreshStrings"/>) and is busy while a
    /// refresh runs. Mirrored in right-to-left layout.
    /// </para>
    /// </remarks>
    public static PullToRefreshNode PullToRefresh(Scroller content, Action<RefreshRequestedEventArgs> onRefresh)
    {
        ArgumentNullException.ThrowIfNull(content);
        ArgumentNullException.ThrowIfNull(onRefresh);
        return new PullToRefreshNode(content, onRefresh);
    }

    /// <summary>Sets which way the content is pulled to refresh it; down from the top by default.</summary>
    public static PullToRefreshNode PullDirection(this PullToRefreshNode node, RefreshPullDirection direction)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.PullDirection = direction;
        return node;
    }

    /// <summary>Calls a handler whenever the state changes (<see cref="PullToRefreshNode.State"/>), as WinUI's <c>RefreshStateChanged</c>.</summary>
    public static PullToRefreshNode OnRefreshStateChanged(this PullToRefreshNode node, Action<RefreshStateChangedEventArgs> handler)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(handler);
        node.StateChanged += handler;
        return node;
    }
}
