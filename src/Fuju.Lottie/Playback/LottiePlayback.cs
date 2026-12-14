namespace Fuju.Lottie.Playback;

/// <summary>
/// Where a player is in its animation: a segment of frames, played some number of times forwards or backwards, moved
/// on by frame counts. It knows no clock, so its arithmetic is tested on its own.
/// </summary>
/// <remarks>
/// Forwards as lottie-web 5.12.2's <c>AnimationItem.advanceTime</c>: a segment <c>[From, To)</c> runs from
/// <see cref="From"/> to its last frame <c>To − 1</c> (<see cref="End"/>), where a play that does not repeat stops once it
/// reaches it; a repeating play wraps round by the segment's length <c>To − From</c> once it reaches <c>To</c>, so that
/// every frame of a loop shows for as long. Backwards is the mirror of that, from <see cref="End"/> down to
/// <see cref="From"/>: our choice, as lottie-web plays backwards from <c>To − 0.001</c> (<c>adjustSegment</c>) and stops
/// only past <c>From</c>. <see cref="Loops"/> counts plays (lottie-web's <c>loop: n</c> plays n + 1 times), and
/// progress, the position between <see cref="From"/> (0) and <see cref="End"/> (1), is ours.
/// </remarks>
internal sealed class LottiePlayback
{
    /// <summary>The first frame of the segment.</summary>
    public double From { get; private set; }

    /// <summary>The frame after the segment, which it never shows.</summary>
    public double To { get; private set; }

    /// <summary>The last frame shown: one before <see cref="To"/>, and never before <see cref="From"/>.</summary>
    public double End => Math.Max(From, To - 1);

    /// <summary>How many times a play runs through the segment; 0 for ever.</summary>
    public int Loops { get; set; } = 1;

    /// <summary>How many times the play has wrapped round.</summary>
    public long LoopsDone { get; private set; }

    /// <summary>The frame shown.</summary>
    public double Frame { get; private set; }

    /// <summary>Whether a play that does not repeat for ever has reached its end.</summary>
    public bool IsFinished { get; private set; }

    /// <summary>The position between the segment's first frame (0) and its last (1).</summary>
    public double Progress => End > From ? Math.Clamp((Frame - From) / (End - From), 0, 1) : 0;

    /// <summary>Sets the segment; the position stays where it is (call <see cref="Restart"/> to start it).</summary>
    public void SetRange(double from, double to)
    {
        From = from;
        To = Math.Max(from, to);
    }

    /// <summary>Starts a play: at the segment's first frame, or its last when going backwards.</summary>
    public void Restart(bool backwards)
    {
        LoopsDone = 0;
        IsFinished = false;
        Frame = backwards ? End : From;
    }

    /// <summary>Moves to a progress between 0 and 1 of the segment; a finished play may run again from there.</summary>
    public void Seek(double progress)
    {
        progress = double.IsNaN(progress) ? 0 : Math.Clamp(progress, 0, 1);
        Frame = From + (progress * (End - From));
        IsFinished = false;
    }

    /// <summary>Ends the play at its last frame (its first, backwards).</summary>
    public void Finish(bool backwards)
    {
        Frame = backwards ? From : End;
        IsFinished = true;
    }

    /// <summary>
    /// Moves on by a number of frames, negative backwards. Returns true when the play reached its end with this step,
    /// for the player to say it completed.
    /// </summary>
    public bool Advance(double frames)
    {
        double period = To - From;
        if (IsFinished || frames == 0 || double.IsNaN(frames) || !(period > 0))
            return false;
        bool forever = Loops <= 0;
        Frame += frames;
        if (frames > 0)
        {
            if (Frame < End)
                return false;
            if (!forever && LoopsDone >= Loops - 1)
            {
                Finish(false);
                return true;
            }

            if (Frame < To)
                return false;
            double wraps = Math.Floor((Frame - From) / period);
            if (!forever)
                wraps = Math.Min(wraps, Loops - 1 - LoopsDone);
            Frame -= wraps * period;
            LoopsDone += (long)wraps;
            if (!forever && LoopsDone >= Loops - 1 && Frame >= End)
            {
                Finish(false);
                return true;
            }
        }
        else
        {
            if (Frame > From)
                return false;
            if (!forever && LoopsDone >= Loops - 1)
            {
                Finish(true);
                return true;
            }

            if (Frame == From)
                return false;
            double wraps = Math.Ceiling((From - Frame) / period);
            if (!forever)
                wraps = Math.Min(wraps, Loops - 1 - LoopsDone);
            Frame += wraps * period;
            LoopsDone += (long)wraps;
            if (!forever && LoopsDone >= Loops - 1 && Frame <= From)
            {
                Finish(true);
                return true;
            }
        }

        return false;
    }
}
