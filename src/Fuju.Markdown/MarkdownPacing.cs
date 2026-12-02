namespace Fuju.Markdown;

/// <summary>
/// How text streamed into a <see cref="MarkdownView"/> is let out onto the screen: at once as it arrives, or at a
/// steady pace that smooths out the bursts in which it arrives.
/// </summary>
public sealed class MarkdownPacing
{
    private MarkdownPacing(float charactersPerSecond, TimeSpan maximumLag)
    {
        CharactersPerSecond = charactersPerSecond;
        MaximumLag = maximumLag;
    }

    /// <summary>Text is shown as soon as it arrives. The default.</summary>
    public static MarkdownPacing Immediate { get; } = new(float.PositiveInfinity, TimeSpan.Zero);

    /// <summary>
    /// Text is let out at a steady pace: a burst that arrives at once flows out over the time its length takes at
    /// <paramref name="charactersPerSecond"/>, but never falls further behind what has arrived than
    /// <paramref name="maximumLag"/>, speeding up instead. When streaming ends, what is left flows out at the same pace.
    /// </summary>
    /// <param name="charactersPerSecond">The pace, in characters of the Markdown text a second; more than zero.</param>
    /// <param name="maximumLag">The longest the text shown may be behind the text arrived; half a second by default.</param>
    public static MarkdownPacing Smooth(float charactersPerSecond, TimeSpan? maximumLag = null)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(charactersPerSecond);
        TimeSpan lag = maximumLag ?? TimeSpan.FromMilliseconds(500); // Ours: long enough to smooth a burst, short enough not to feel late.
        if (lag < TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(maximumLag), "The lag cannot be negative.");
        return new MarkdownPacing(charactersPerSecond, lag);
    }

    /// <summary>The pace in characters a second; infinite for <see cref="Immediate"/>.</summary>
    public float CharactersPerSecond { get; }

    /// <summary>The longest the text shown may be behind the text arrived.</summary>
    public TimeSpan MaximumLag { get; }

    /// <summary>Whether text is shown as soon as it arrives.</summary>
    public bool IsImmediate => float.IsPositiveInfinity(CharactersPerSecond);
}
