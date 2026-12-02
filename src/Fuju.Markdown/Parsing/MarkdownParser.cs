namespace Fuju.Markdown;

/// <summary>
/// Parses Markdown in two phases, as CommonMark describes: the block structure line by line
/// (<see cref="BlockParser"/>), then the inline content of every paragraph, heading and table cell
/// (<see cref="InlineParser"/>), once the link reference definitions of the whole document are known.
/// </summary>
internal static class MarkdownParser
{
    /// <summary>Parses a whole document.</summary>
    public static List<MarkdownBlock> Parse(string text, ParseContext context)
    {
        var blocks = new List<MarkdownBlock>();
        BlockParser.Parse(text, 0, text.Length, context, blocks);
        foreach (MarkdownBlock block in blocks)
            ParseInlines(block, context, openEnded: false);
        return blocks;
    }

    /// <summary>Parses the inline content of a block and every block inside it.</summary>
    /// <param name="block">The block.</param>
    /// <param name="context">The parse's context, with every reference definition the block can use.</param>
    /// <param name="openEnded">
    /// Whether the text may go on after the block's end (text still arriving): its last leaf is then parsed as text
    /// that is not finished (see <see cref="InlineParser.Parse"/>).
    /// </param>
    public static void ParseInlines(MarkdownBlock block, ParseContext context, bool openEnded)
    {
        switch (block)
        {
            case InlineBlock leaf when leaf.Source is { } source:
                leaf.InlineList = [];
                InlineParser.Parse(source, context, openEnded, leaf.InlineList);
                break;
            case ContainerBlock container:
                IReadOnlyList<MarkdownBlock> children = container.Children;
                for (int i = 0; i < children.Count; i++)
                    ParseInlines(children[i], context, openEnded && i == children.Count - 1);
                break;
            case Table table:
                IReadOnlyList<TableRow> rows = table.Rows;
                for (int r = 0; r < rows.Count; r++)
                {
                    IReadOnlyList<TableCell> cells = rows[r].Cells;
                    for (int c = 0; c < cells.Count; c++)
                    {
                        TableCell cell = cells[c];
                        cell.InlineList = [];
                        if (cell.Source is { } cellSource)
                            InlineParser.Parse(cellSource, context, openEnded && r == rows.Count - 1 && c == cells.Count - 1, cell.InlineList);
                    }
                }

                break;
        }
    }
}
