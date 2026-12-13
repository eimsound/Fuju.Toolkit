namespace Fuju.FlipView;

/// <summary>
/// How fast a drag moved the items when they were released, for the flick that finishes a flip.
/// </summary>
/// <remarks>
/// Ours, and the one place that works around a gap in Fuju: a drag's events carry no time or speed, and a window's clock
/// only advances while something animates, so it is stale during a plain drag. The flip view asks for a frame after each
/// move (<see cref="Moved"/>), samples the distance there with the frame's time (<see cref="Sample"/>), and reads the
/// speed at the frame after the release
/// (<see cref="At"/>). When drag events carry a time or a speed, this becomes that.
/// </remarks>
internal struct FlipViewVelocity
{
    // Ours: a pointer that rested longer than this before its release had no speed left.
    private static readonly TimeSpan Window = TimeSpan.FromMilliseconds(100);

    private float _velocity;
    private TimeSpan _time;
    private float _distance;
    private bool _hasSample;

    /// <summary>Whether a move awaits its sample at the next frame.</summary>
    public bool IsPending { get; private set; }

    /// <summary>Forgets the last gesture's speed.</summary>
    public void Reset()
    {
        _velocity = 0;
        _hasSample = false;
        IsPending = false;
    }

    /// <summary>Notes that the items moved: returns whether a frame must be asked for to sample it.</summary>
    public bool Moved()
    {
        if (IsPending)
            return false;
        IsPending = true;
        return true;
    }

    /// <summary>Samples the distance dragged at a frame's time.</summary>
    public void Sample(TimeSpan now, float distance)
    {
        IsPending = false;
        if (_hasSample && now > _time)
            _velocity = (float)((distance - _distance) / (now - _time).TotalSeconds);
        _hasSample = true;
        _time = now;
        _distance = distance;
    }

    /// <summary>The speed in logical pixels a second, along the axis, at a frame's time: none once the pointer rested.</summary>
    public readonly float At(TimeSpan now) => !_hasSample || now - _time > Window ? 0 : _velocity;
}
