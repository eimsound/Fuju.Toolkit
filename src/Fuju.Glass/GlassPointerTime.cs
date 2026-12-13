namespace Fuju.Glass;

/// <summary>
/// The time of a pointer or drag event, for the speeds Glass derives from them: the one place that reads it. A drag's
/// time is the one Fuju stamps it with (<see cref="DragEventArgs.Timestamp"/>: the frame clock, which advances without
/// an animator); a pointer event, which carries none, takes the window's clock, the time of the last frame. When Fuju's
/// pointer events carry a timestamp too, the second becomes that.
/// </summary>
internal static class GlassPointerTime
{
    /// <summary>The time of the drag step being handled.</summary>
    public static TimeSpan Now(DragEventArgs e) => e.Timestamp;

    /// <summary>The time of the pointer event being handled, on the window's clock.</summary>
    public static TimeSpan Now(WindowHost? host) => host?.Clock.Now ?? TimeSpan.Zero;
}
