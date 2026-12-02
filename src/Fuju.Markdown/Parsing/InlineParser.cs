namespace Fuju.Markdown;

/// <summary>The inline phase: parses the content of a paragraph, heading or table cell into inlines.</summary>
internal static class InlineParser
{
    /// <summary>Parses an inline source and appends its inlines to <paramref name="output"/>.</summary>
    /// <param name="source">The leaf's content.</param>
    /// <param name="context">The extensions and the link reference definitions.</param>
    /// <param name="openEnded">
    /// Whether the content is the end of text still arriving, so that it may go on: constructs left open at its end
    /// are shown as they will most likely end instead of as literal text (see the streaming rules).
    /// </param>
    /// <param name="output">Receives the inlines.</param>
    public static void Parse(InlineSource source, ParseContext context, bool openEnded, List<MarkdownInline> output) =>
        throw new NotImplementedException();
}
