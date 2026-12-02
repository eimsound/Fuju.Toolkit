namespace Fuju.Markdown;

/// <summary>
/// The block phase: splits text into CommonMark's (and GitHub Flavored Markdown's) block structure, line by line.
/// </summary>
internal static class BlockParser
{
    /// <summary>
    /// Parses the text from <paramref name="start"/> to <paramref name="end"/> as a whole document and appends its
    /// top-level blocks to <paramref name="output"/>.
    /// </summary>
    /// <param name="text">The document's text; positions of the blocks are indices into it.</param>
    /// <param name="start">Where parsing starts: 0, or the start of a line at which the document's block structure is
    /// back at its top level (every earlier block closed), so that what follows parses as if the text began there.</param>
    /// <param name="end">Where the text ends; the end of a document, which closes every block still open.</param>
    /// <param name="context">The extensions, and the map the link reference definitions found are added to.</param>
    /// <param name="output">Receives the top-level blocks, whose <see cref="MarkdownBlock.Parent"/> is null.</param>
    /// <remarks>
    /// Paragraphs, headings and table cells get their <see cref="InlineSource"/>; their inlines are parsed later.
    /// </remarks>
    public static void Parse(string text, int start, int end, ParseContext context, List<MarkdownBlock> output) =>
        throw new NotImplementedException();
}
