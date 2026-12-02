using System.Text;

namespace Fuju.Markdown.Tests;

/// <summary>
/// The block phase's tree beyond what the spec's HTML shows: source positions, the inline sources handed to the inline
/// phase, task list items, table cells and fences, and parsing from the middle of a text.
/// </summary>
[TestClass]
public sealed class BlockParserTests
{
    private static List<MarkdownBlock> Parse(string text, int start = 0, MarkdownExtensions extensions = MarkdownExtensions.Gfm)
    {
        var blocks = new List<MarkdownBlock>();
        BlockParser.Parse(text, start, text.Length, new ParseContext(extensions), blocks);
        return blocks;
    }

    private static string Span(string text, MarkdownNode node) => text[node.SourceStart..node.SourceEnd];

    [TestMethod]
    public void BlocksSpanTheirLines()
    {
        const string text = "# Title\n\npara one\npara two  \n\n> quoted\n> more\n\n- a\n- b\n\n---\n";
        List<MarkdownBlock> blocks = Parse(text);

        Assert.AreEqual(5, blocks.Count);
        Assert.AreEqual("# Title", Span(text, blocks[0]));
        Assert.AreEqual("para one\npara two  ", Span(text, blocks[1]));
        Assert.AreEqual("> quoted\n> more", Span(text, blocks[2]));
        Assert.AreEqual("- a\n- b", Span(text, blocks[3]));
        Assert.AreEqual("---", Span(text, blocks[4]));

        var quote = (BlockQuote)blocks[2];
        Assert.AreEqual("quoted\n> more", Span(text, quote.Children[0]));
        var list = (ListBlock)blocks[3];
        Assert.AreEqual("- b", Span(text, list.Children[1]));
        Assert.AreEqual("b", Span(text, ((ListItem)list.Children[1]).Children[0]));
        Assert.AreSame(list, list.Children[0].Parent);
        Assert.IsNull(list.Parent);
    }

    [TestMethod]
    public void ParagraphSourceMapsEachLineToTheText()
    {
        const string text = "> first  \n>   second\nlazy third \t\n";
        var paragraph = (Paragraph)((BlockQuote)Parse(text)[0]).Children[0];
        InlineSource source = paragraph.Source!;

        // Leading whitespace goes from every line, trailing whitespace from the last only.
        Assert.AreEqual("first  \nsecond\nlazy third", source.Text);
        Assert.AreEqual(3, source.LineCount);
        Assert.AreEqual(text.IndexOf("first", StringComparison.Ordinal), source.LineSourceStart(0));
        Assert.AreEqual(text.IndexOf("second", StringComparison.Ordinal), source.LineSourceStart(1));
        Assert.AreEqual(text.IndexOf("lazy", StringComparison.Ordinal), source.LineSourceStart(2));
        Assert.AreEqual(text.IndexOf("third", StringComparison.Ordinal), source.ToSource(source.Text.IndexOf("third", StringComparison.Ordinal)));
    }

    [TestMethod]
    public void HeadingContentLeavesOutMarkers()
    {
        const string text = "##   Atx *x* ##  \nSetext\n  line\n======\n";
        List<MarkdownBlock> blocks = Parse(text);

        var atx = (Heading)blocks[0];
        Assert.AreEqual(2, atx.Level);
        Assert.AreEqual("Atx *x*", atx.Source!.Text);
        Assert.AreEqual(text.IndexOf("Atx", StringComparison.Ordinal), atx.Source.LineSourceStart(0));

        var setext = (Heading)blocks[1];
        Assert.IsTrue(setext.IsSetext);
        Assert.AreEqual(1, setext.Level);
        Assert.AreEqual("Setext\nline", setext.Source!.Text);
        Assert.AreEqual("Setext\n  line\n======", Span(text, setext));

        Assert.IsNull(((Heading)Parse("#\n")[0]).Source);
    }

    [TestMethod]
    public void FencedCodeKnowsWhetherItIsClosed()
    {
        const string text = "``` c\\#  x\nint a;\n```\n\n~~~\nopen\n";
        List<MarkdownBlock> blocks = Parse(text);

        var closed = (CodeBlock)blocks[0];
        Assert.IsTrue(closed.IsFenced);
        Assert.IsTrue(closed.IsClosed);
        Assert.AreEqual("c#  x", closed.Info);
        Assert.AreEqual("c#", closed.Language);
        Assert.AreEqual("int a;\n", closed.Code);
        Assert.AreEqual("``` c\\#  x\nint a;\n```", Span(text, closed));

        var open = (CodeBlock)blocks[1];
        Assert.IsFalse(open.IsClosed);
        Assert.AreEqual("open\n", open.Code);
        Assert.AreEqual("~~~\nopen", Span(text, open));
    }

    [TestMethod]
    public void IndentedCodeEndsAtItsLastLineThatIsNotBlank()
    {
        const string text = "    a\n\n    b\n    \n\nc\n";
        var code = (CodeBlock)Parse(text)[0];
        Assert.IsFalse(code.IsFenced);
        Assert.AreEqual("a\n\nb\n", code.Code);
        Assert.AreEqual("    a\n\n    b", Span(text, code));
    }

    [TestMethod]
    public void TaskMarkerIsTakenFromTheItemsParagraph()
    {
        const string text = "- [x] done\n- [ ] todo\n- plain\n";
        var list = (ListBlock)Parse(text)[0];

        var done = (ListItem)list.Children[0];
        Assert.IsTrue(done.TaskChecked);
        Assert.AreEqual(text.IndexOf("[x]", StringComparison.Ordinal), done.TaskMarkerStart);
        var paragraph = (Paragraph)done.Children[0];
        Assert.AreEqual("done", paragraph.Source!.Text);
        Assert.AreEqual(text.IndexOf("done", StringComparison.Ordinal), paragraph.SourceStart);

        Assert.IsFalse(((ListItem)list.Children[1]).TaskChecked);

        var notTask = (ListItem)list.Children[2];
        Assert.IsNull(notTask.TaskChecked);
        Assert.AreEqual(-1, notTask.TaskMarkerStart);
    }

    [TestMethod]
    public void TableCellsHaveTheirContentAndPositions()
    {
        const string text = "intro\n| a | `b\\|c` |\n|:--|--:|\n| 1 |\n| 2 | 3 | 4 |\n";
        List<MarkdownBlock> blocks = Parse(text);

        Assert.AreEqual("intro", ((Paragraph)blocks[0]).Source!.Text);
        var table = (Table)blocks[1];
        CollectionAssert.AreEqual(new[] { TableAlignment.Left, TableAlignment.Right }, table.Alignments.ToArray());
        Assert.AreEqual(3, table.Rows.Count);
        Assert.AreEqual(text.IndexOf("| a", StringComparison.Ordinal), table.SourceStart);
        Assert.AreEqual(text.Length - 1, table.SourceEnd);

        TableRow header = table.Rows[0];
        Assert.IsTrue(header.IsHeader);
        Assert.AreEqual("a", Span(text, header.Cells[0]));
        Assert.AreEqual("`b|c`", header.Cells[1].Source!.Text);

        // Rows short of cells are filled with empty ones; cells past the columns are left out.
        TableRow first = table.Rows[1];
        Assert.AreEqual(2, first.Cells.Count);
        Assert.IsNull(first.Cells[1].Source);
        Assert.AreEqual("| 1 |", Span(text, first));
        TableRow second = table.Rows[2];
        Assert.AreEqual(2, second.Cells.Count);
        Assert.AreEqual("3", second.Cells[1].Source!.Text);
        Assert.AreEqual(text.IndexOf('3'), second.Cells[1].Source!.LineSourceStart(0));

        Assert.IsInstanceOfType<Paragraph>(Parse(text, extensions: MarkdownExtensions.None)[0]);
    }

    [TestMethod]
    public void ParsingFromALineStartIsParsingTheRestWithPositionsMoved()
    {
        const string rest = "> quote\nlazy\n\n1. item\n\n   ```js\n   code\n\n| h |\n| - |\n| c |\n\n<div>\nx\n</div>\n";
        const string before = "# before\n\n";

        string alone = Dump(Parse(rest), 0);
        string inside = Dump(Parse(before + rest, before.Length), before.Length);
        Assert.AreEqual(alone, inside);
    }

    [TestMethod]
    public void LineEndingsMayBeCarriageReturns()
    {
        const string text = "a\r\nb\rc\r\n\r\n- d\r\n";
        List<MarkdownBlock> blocks = Parse(text);
        Assert.AreEqual("a\nb\nc", ((Paragraph)blocks[0]).Source!.Text);
        Assert.AreEqual("- d", Span(text, blocks[1]));
    }

    /// <summary>The tree with each node's kind, positions (less <paramref name="shift"/>) and content.</summary>
    private static string Dump(IReadOnlyList<MarkdownBlock> blocks, int shift)
    {
        var builder = new StringBuilder();
        foreach (MarkdownBlock block in blocks)
            Dump(builder, block, shift, 0);
        return builder.ToString();
    }

    private static void Dump(StringBuilder builder, MarkdownNode node, int shift, int depth)
    {
        builder.Append(' ', depth * 2).Append(node.GetType().Name).Append(' ')
            .Append(node.SourceStart - shift).Append('-').Append(node.SourceEnd - shift);
        InlineSource? source = node switch
        {
            InlineBlock leaf => leaf.Source,
            TableCell cell => cell.Source,
            _ => null,
        };
        if (source is not null)
        {
            builder.Append(" \"").Append(source.Text).Append('"');
            for (int i = 0; i < source.LineCount; i++)
                builder.Append(' ').Append(source.LineStart(i)).Append('@').Append(source.LineSourceStart(i) - shift);
        }

        if (node is CodeBlock code)
            builder.Append(" \"").Append(code.Code).Append('"');
        if (node is HtmlBlock html)
            builder.Append(" \"").Append(html.Html).Append('"');
        builder.Append('\n');

        IEnumerable<MarkdownNode> children = node switch
        {
            ContainerBlock container => container.Children,
            Table table => table.Rows,
            TableRow row => row.Cells,
            _ => [],
        };
        foreach (MarkdownNode child in children)
            Dump(builder, child, shift, depth + 1);
    }
}
