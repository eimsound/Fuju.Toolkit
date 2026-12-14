namespace Fuju.Lottie;

/// <summary>The Lottie player and its modifiers: <c>using static Fuju.Lottie.LottieUI;</c>.</summary>
public static class LottieUI
{
    /// <summary>
    /// A Lottie (Bodymovin) animation: <c>Lottie(LottieSource.File("loading.json"))</c>. It plays once from its first
    /// frame when shown, at the animation's size fitted into the space it is given (<see cref="Stretch"/>).
    /// </summary>
    /// <param name="source">The animation; read when the player is first shown (<see cref="LottieSource.Load"/>).</param>
    /// <remarks>
    /// <para>
    /// Playback follows the window's clock: <see cref="Playing(LottieNode, Func{bool})"/> pauses and resumes it,
    /// <see cref="Loop(LottieNode, bool)"/> repeats it, <see cref="Speed(LottieNode, double)"/> sets its pace (negative
    /// plays it backwards), <see cref="Segment(LottieNode, string)"/> plays part of it, and
    /// <see cref="Progress(LottieNode, Func{double}, Action{double})"/> follows and sets where it is.
    /// </para>
    /// <para>
    /// Reduced motion (the system's setting, or the app theme's): the player shows a still frame and does not start by
    /// itself; turning <see cref="Playing(LottieNode, Func{bool})"/> on after it is shown, which is the user's choice,
    /// plays it. Setting its progress still moves it.
    /// </para>
    /// <para>
    /// Accessibility: an image named by <c>.AccessibleName(...)</c>; without a name it is decoration, which a screen
    /// reader skips.
    /// </para>
    /// <para>This version plays and evaluates the animation but draws nothing yet (see <see cref="LottieNode"/>).</para>
    /// </remarks>
    public static LottieNode Lottie(LottieSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        return new LottieNode(source);
    }

    /// <summary>A Lottie animation whose source follows a tracked function; a new source plays from its start, and null shows nothing.</summary>
    public static LottieNode Lottie(Func<LottieSource?> source)
    {
        ArgumentNullException.ThrowIfNull(source);
        var node = new LottieNode(null);
        Binding<LottieSource?>.Start(node, source, static (n, v) => ((LottieNode)n).SetSource(v));
        return node;
    }

    /// <summary>Sets whether the animation plays (on by default). Off, it holds its frame; on again after its end, it plays again from the start.</summary>
    public static LottieNode Playing(this LottieNode node, bool playing)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.SetPlaying(playing);
        return node;
    }

    /// <summary>
    /// Sets whether the animation plays from a tracked function. Turning it on after the player is shown plays the
    /// animation even under reduced motion, as the user's choice.
    /// </summary>
    public static LottieNode Playing(this LottieNode node, Func<bool> playing)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(playing);
        Binding<bool>.Start(node, playing, static (n, v) => ((LottieNode)n).SetPlaying(v));
        return node;
    }

    /// <summary>Repeats the animation (or its segment) for ever, or plays it once (the default).</summary>
    public static LottieNode Loop(this LottieNode node, bool loop = true)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.SetLoops(loop ? 0 : 1);
        return node;
    }

    /// <summary>Plays the animation (or its segment) <paramref name="count"/> times, then stops at its end.</summary>
    public static LottieNode Loop(this LottieNode node, int count)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentOutOfRangeException.ThrowIfLessThan(count, 1);
        node.SetLoops(count);
        return node;
    }

    /// <summary>Repeats the animation for ever while a tracked condition holds; when it stops holding, the current run is the last.</summary>
    public static LottieNode Loop(this LottieNode node, Func<bool> loop)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(loop);
        Binding<bool>.Start(node, loop, static (n, v) => ((LottieNode)n).SetLoops(v ? 0 : 1));
        return node;
    }

    /// <summary>Sets the pace: 1 is the animation's own (the default), 2 twice as fast, −1 backwards, 0 holds the frame.</summary>
    public static LottieNode Speed(this LottieNode node, double speed)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!double.IsFinite(speed))
            throw new ArgumentOutOfRangeException(nameof(speed), speed, "The speed must be a finite number.");
        node.SetSpeed(speed);
        return node;
    }

    /// <summary>Sets the pace from a tracked function; a value that is not finite counts as 1.</summary>
    public static LottieNode Speed(this LottieNode node, Func<double> speed)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(speed);
        Binding<double>.Start(node, speed, static (n, v) => ((LottieNode)n).SetSpeed(v));
        return node;
    }

    /// <summary>
    /// Binds the position, from 0 at the segment's first frame to 1 at its last, both ways: the player writes it as it
    /// plays, and a value the application sets moves it there (a scrubber). Add <c>.Playing(false)</c> to only scrub.
    /// </summary>
    /// <param name="node">The player.</param>
    /// <param name="progress">Reads the position; tracked. Values the player wrote itself are not moves.</param>
    /// <param name="setProgress">Writes the position as the animation plays.</param>
    public static LottieNode Progress(this LottieNode node, Func<double> progress, Action<double> setProgress)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(progress);
        ArgumentNullException.ThrowIfNull(setProgress);
        node.SetProgressWriter(setProgress);
        Binding<double>.Start(node, progress, static (n, v) => ((LottieNode)n).RequestProgress(v));
        return node;
    }

    /// <summary>Moves the position to a tracked value, from 0 at the segment's first frame to 1 at its last; with <c>.Playing(false)</c>, a scrubbed animation.</summary>
    public static LottieNode Progress(this LottieNode node, Func<double> progress)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(progress);
        Binding<double>.Start(node, progress, static (n, v) => ((LottieNode)n).RequestProgress(v));
        return node;
    }

    /// <summary>Plays only the frames from <paramref name="fromFrame"/> up to <paramref name="toFrame"/> (not shown itself), within the animation's.</summary>
    public static LottieNode Segment(this LottieNode node, double fromFrame, double toFrame)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!(toFrame >= fromFrame))
            throw new ArgumentOutOfRangeException(nameof(toFrame), toFrame, "The segment must not end before it starts.");
        node.SetSegment(fromFrame, toFrame, null, null);
        return node;
    }

    /// <summary>
    /// Plays only a marker's frames: from its time for its duration, or to the animation's end when it has none. A
    /// name the animation does not have plays the whole animation.
    /// </summary>
    public static LottieNode Segment(this LottieNode node, string marker)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(marker);
        node.SetSegment(null, null, marker, null);
        return node;
    }

    /// <summary>Plays the frames from one marker's time up to another's. A name the animation does not have plays from its start or to its end.</summary>
    public static LottieNode Segment(this LottieNode node, string fromMarker, string toMarker)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(fromMarker);
        ArgumentNullException.ThrowIfNull(toMarker);
        node.SetSegment(null, null, fromMarker, toMarker);
        return node;
    }

    /// <summary>
    /// Plays the marker a tracked function names (states such as <c>"idle"</c> and <c>"hover"</c>), or the whole
    /// animation for null; a change plays the new segment from its start.
    /// </summary>
    public static LottieNode Segment(this LottieNode node, Func<string?> marker)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(marker);
        Binding<string?>.Start(node, marker, static (n, v) => ((LottieNode)n).SetSegment(null, null, v, null));
        return node;
    }

    /// <summary>Runs <paramref name="completed"/> when a play that does not repeat for ever reaches its end.</summary>
    public static LottieNode OnCompleted(this LottieNode node, Action completed)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(completed);
        node.AddCompleted(completed);
        return node;
    }

    /// <summary>
    /// Runs <paramref name="failed"/> when the animation cannot be read: a <see cref="LottieFormatException"/>, or the
    /// <see cref="IOException"/> or <see cref="UnauthorizedAccessException"/> of its file. The player then shows nothing.
    /// </summary>
    public static LottieNode OnFailed(this LottieNode node, Action<Exception> failed)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(failed);
        node.AddFailed(failed);
        return node;
    }

    /// <summary>
    /// Sets how the animation fills the player's box: <see cref="Fuju.Stretch.Uniform"/> by default (as large as fits,
    /// keeping its shape, never larger than its own size unless the box asks), centred.
    /// </summary>
    public static LottieNode Stretch(this LottieNode node, Stretch stretch)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.SetStretch(stretch);
        return node;
    }

    /// <summary>
    /// Sets the frame shown under reduced motion, as a progress from 0 to 1 of the segment. By default it is the last
    /// frame of an animation that plays once, the first of one that repeats.
    /// </summary>
    public static LottieNode StillFrame(this LottieNode node, double progress)
    {
        ArgumentNullException.ThrowIfNull(node);
        if (!(progress >= 0 && progress <= 1))
            throw new ArgumentOutOfRangeException(nameof(progress), progress, "The progress must be from 0 to 1.");
        node.SetStillFrame(progress);
        return node;
    }
}
