namespace Fuju.Markdown;

/// <summary>
/// Parses Markdown into its syntax tree, for a program that reads the document rather than shows it: an importer, an
/// outline, a search. The tree is the one <see cref="MarkdownView"/> shows.
/// </summary>
public static class MarkdownSyntax
{
    /// <summary>
    /// Parses a whole document as GitHub Flavored Markdown (CommonMark with tables, task lists, strikethrough and
    /// autolinks): its top-level blocks, each with its inlines parsed.
    /// </summary>
    /// <param name="text">The document.</param>
    /// <returns>The top-level blocks, in order.</returns>
    public static IReadOnlyList<MarkdownBlock> Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        return MarkdownParser.Parse(text, new ParseContext(MarkdownExtensions.Gfm));
    }
}
