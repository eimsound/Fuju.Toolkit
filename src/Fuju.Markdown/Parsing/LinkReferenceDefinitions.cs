namespace Fuju.Markdown;

/// <summary>Link reference definitions (<c>[label]: destination "title"</c>), which the block parser takes from the start of paragraphs.</summary>
internal static class LinkReferenceDefinitions
{
    /// <summary>
    /// Takes the link reference definitions at the start of a paragraph's content, adds them to the context's
    /// references (the first definition of a label wins), and returns the index in <see cref="InlineSource.Text"/>
    /// after the last one: 0 when the content does not start with one, its length when it is nothing else.
    /// </summary>
    public static int Parse(InlineSource source, ParseContext context) => throw new NotImplementedException();
}
