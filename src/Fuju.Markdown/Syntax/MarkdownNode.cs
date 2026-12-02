namespace Fuju.Markdown;

/// <summary>
/// A node of a parsed Markdown document: a block (a paragraph, a list, a table) or an inline (emphasis, a link, code).
/// </summary>
/// <remarks>
/// The parser makes the nodes; they are read, not built by an application. Source positions are indices into the
/// document's text in UTF-16 code units, the end exclusive.
/// </remarks>
public abstract class MarkdownNode
{
    private protected MarkdownNode()
    {
    }

    /// <summary>The index in the document's text of the node's first character.</summary>
    public int SourceStart { get; internal set; }

    /// <summary>The index in the document's text after the node's last character.</summary>
    public int SourceEnd { get; internal set; }
}
