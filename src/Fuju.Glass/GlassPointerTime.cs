namespace Fuju.Glass;

/// <summary>
/// The time of a pointer or drag event, for the speeds Glass derives from them: the one place that works around a gap in
/// Fuju. A drag event carries no time or velocity, and a window's clock only advances while an animator is registered, so
/// <c>Clock.Now</c> is the time of the last frame and can be stale in a handler. Handlers register their animator on
/// every event, so it is at most one frame old once the gesture is under way. When Fuju's <c>DragEventArgs</c> carries a
/// timestamp and a velocity, this becomes that and nothing else changes.
/// </summary>
internal static class GlassPointerTime
{
    /// <summary>The time of the event being handled, on the window's clock.</summary>
    public static TimeSpan Now(WindowHost? host) => host?.Clock.Now ?? TimeSpan.Zero;
}
