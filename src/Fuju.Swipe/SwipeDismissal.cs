using Fuju.Platform;

namespace Fuju.Swipe;

/// <summary>
/// A window's swipes: the one interacted with last, which another's swipe closes, and those open on revealed items,
/// which a press outside them, a key, or the window changing size or state closes, as WinUI's dismissing handlers do.
/// </summary>
/// <remarks>
/// Source: SwipeControl.cpp:351-372 (interacting with a swipe closes the last one), :707-766 (the handlers, on the root
/// with handledEventsToo: a press anywhere, a key down, the root changing), :768-785 (a press outside the control's bounds
/// closes it). The window hears every press and key before any node handles it, as handledEventsToo does.
/// </remarks>
internal sealed class SwipeDismissal : WindowExtension
{
    private static readonly WindowExtensionSlot<SwipeDismissal> s_slot = new();

    private readonly List<SwipeNode> _open = [];
    private SwipeNode? _last;

    public static SwipeDismissal For(WindowHost host) => host.GetOrCreateExtension(s_slot, static () => new SwipeDismissal());

    public static SwipeDismissal? Get(WindowHost host) => host.GetExtension(s_slot);

    /// <summary>A swipe starts moving: the one before it closes.</summary>
    public void Interacted(SwipeNode swipe)
    {
        if (_last == swipe)
            return;
        SwipeNode? previous = _last;
        _last = swipe;
        previous?.CloseIfNotHeldOpen();
    }

    /// <summary>A swipe opened on revealed items: dismissed from now on.</summary>
    public void Opened(SwipeNode swipe)
    {
        if (!_open.Contains(swipe))
            _open.Add(swipe);
    }

    public void Closed(SwipeNode swipe) => _open.Remove(swipe);

    public void Forget(SwipeNode swipe)
    {
        if (_last == swipe)
            _last = null;
        Closed(swipe);
    }

    /// <inheritdoc/>
    public override void OnPointerPressed(in PointerEvent pointerEvent)
    {
        for (int i = _open.Count - 1; i >= 0; i--)
        {
            if (i >= _open.Count)
                continue; // Closing one may have closed others.
            SwipeNode swipe = _open[i];
            if (!swipe.BoundsInWindow.Contains(pointerEvent.Position))
                swipe.CloseIfNotHeldOpen();
        }
    }

    /// <inheritdoc/>
    public override void OnKeyDown(in KeyEvent keyEvent) => CloseAll();

    /// <inheritdoc/>
    public override void OnResized(Size size) => CloseAll();

    /// <inheritdoc/>
    public override void OnStateChanged(WindowState state) => CloseAll();

    private void CloseAll()
    {
        for (int i = _open.Count - 1; i >= 0; i--)
        {
            if (i < _open.Count)
                _open[i].CloseIfNotHeldOpen();
        }
    }
}
