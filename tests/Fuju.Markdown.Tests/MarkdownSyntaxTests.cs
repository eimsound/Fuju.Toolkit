namespace Fuju.Markdown.Tests;

/// <summary>The public parse that importers read the tree from.</summary>
[TestClass]
public sealed class MarkdownSyntaxTests
{
    [TestMethod]
    public void ParseGivesTheBlocksWithTheirInlinesParsed()
    {
        IReadOnlyList<MarkdownBlock> blocks = MarkdownSyntax.Parse("# Title\n\nSome **bold** ~~gone~~ text.\n");

        Assert.AreEqual(2, blocks.Count);
        var heading = (Heading)blocks[0];
        Assert.AreEqual(1, heading.Level);
        Assert.AreEqual("Title", ((TextInline)heading.Inlines[0]).Text);
        var paragraph = (Paragraph)blocks[1];
        var strong = paragraph.Inlines.OfType<StrongInline>().Single();
        Assert.AreEqual("bold", ((TextInline)strong.Children[0]).Text);
        Assert.IsTrue(paragraph.Inlines.OfType<StrikethroughInline>().Any(), "GFM's strikethrough is on.");
    }
}
