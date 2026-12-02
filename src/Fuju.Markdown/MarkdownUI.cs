namespace Fuju.Markdown;

/// <summary>
/// Creates Markdown views: <c>using static Fuju.Markdown.MarkdownUI;</c>, then <c>Markdown("# Hello")</c>.
/// </summary>
public static class MarkdownUI
{
    /// <summary>Shows fixed Markdown text.</summary>
    /// <param name="text">The text, in GitHub Flavored Markdown.</param>
    public static MarkdownView Markdown(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new MarkdownView(() => text, isStreaming: null);
    }

    /// <summary>
    /// Shows Markdown text that follows a tracked function: when the state it reads changes, the text is parsed again
    /// from where it changed, and only the blocks the change reaches are shown again.
    /// </summary>
    /// <param name="text">The text, in GitHub Flavored Markdown; a tracked function.</param>
    public static MarkdownView Markdown(Func<string> text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return new MarkdownView(text, isStreaming: null);
    }

    /// <summary>
    /// Shows Markdown text that is still arriving while <paramref name="isStreaming"/> is true, such as an AI's
    /// answer: constructs not finished yet are shown as they will most likely end, new text is paced and revealed as
    /// <see cref="MarkdownView.Pacing"/> and <see cref="MarkdownView.Reveal(TextEffect)"/> say, and when streaming ends the
    /// text is shown exactly as GitHub Flavored Markdown says.
    /// </summary>
    /// <param name="text">The text so far; a tracked function, most often reading state that grows.</param>
    /// <param name="isStreaming">Whether more text may follow; a tracked function.</param>
    public static MarkdownView Markdown(Func<string> text, Func<bool> isStreaming)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(isStreaming);
        return new MarkdownView(text, isStreaming);
    }
}
