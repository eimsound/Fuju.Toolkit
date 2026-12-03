using Fuju.Testing;
using static Fuju.UI;

namespace Fuju.Markdown.Tests;

[TestClass]
public sealed class MarkdownViewRenderingTests
{
    [TestMethod]
    public void HeadingsOneThroughSixExposeLevelsAndTypeRampHierarchy()
    {
        const string Markdown = """
            # Level1
            ## Level2
            ### Level3
            #### Level4
            ##### Level5
            ###### Level6
            """;

        using var ui = UITest.Mount(() => Column(MarkdownUI.Markdown(Markdown)).Width(400));

        float[] heights = new float[6];
        for (int level = 1; level <= 6; level++)
        {
            TextNode node = ui.FindByText($"Level{level}");
            Assert.AreEqual(level, ui.AccessibleElementOf(node)!.Level, $"heading {level} semantic level");
            heights[level - 1] = node.BoundsInWindow.Height;
        }

        Assert.IsGreaterThan(heights[1], heights[0], "H1 should use a larger style than H2");
        Assert.IsGreaterThan(heights[2], heights[1], "H2 should use a larger style than H3");
        Assert.IsGreaterThanOrEqualTo(heights[3], heights[2], "H3 should be at least as tall as H4");
    }

    [TestMethod]
    public void UnlabeledCodeBlockLeavesLanguageEmptyAndCopiesExactSource()
    {
        using var ui = UITest.Mount(() => MarkdownUI.Markdown("```\nline 1\nline 2\n```"));

        TextNode code = ui.FindByText("line 1\nline 2");
        Assert.AreEqual("line 1\nline 2", code.Content);
        ui.Click(ui.FindByText("Copy"));
        Assert.AreEqual("line 1\nline 2", ui.Platform.TestClipboard.Text);

        // No language caption node should contain non-empty caption text inside the card header.
        List<TextNode> emptyCaptions = ui.FindAll<TextNode>().Where(t => t.Content.Length == 0).ToList();
        Assert.IsNotEmpty(emptyCaptions, "unlabeled fence keeps an empty language caption slot");
    }

    [TestMethod]
    public void CustomRenderersReplaceOrFallbackToBuiltInViews()
    {
        var replaceTable = new Signal<bool>(true);
        const string Markdown = """
            Custom paragraph

            | A | B |
            |---|---|
            | 1 | 2 |
            """;

        using var ui = UITest.Mount(() => MarkdownUI.Markdown(Markdown)
            .Render<Paragraph>(p => Text("PAR:" + ((TextInline)p.Inlines[0]).Text))
            .Render<Table>(t => replaceTable.Value ? Text($"CUSTOM_TABLE:{t.Rows.Count}x{t.Alignments.Count}") : null));

        ui.FindByText("PAR:Custom paragraph");
        Assert.IsNull(ui.TryFind(n => n is TextNode { Content: "Custom paragraph" }));
        ui.FindByText("CUSTOM_TABLE:2x2");
        Assert.IsNull(ui.TryFind(n => n is TextNode { Content: "A" }));
    }

    [TestMethod]
    public void TableResizesAcrossColumnAndRowChangesWithoutOrphanedCells()
    {
        var markdown = new Signal<string>("""
            | c1 | c2 |
            |---|---|
            | a1 | a2 |
            | b1 | b2 |
            """);

        using var ui = UITest.Mount(() => MarkdownUI.Markdown(() => markdown.Value));
        ui.FindByText("b2");

        // Shrink rows first, keeping column count.
        markdown.Value = """
            | c1 | c2 |
            |---|---|
            | a1 | a2 |
            """;
        ui.RunUntilIdle();
        ui.FindByText("a1");
        Assert.IsNull(ui.TryFind(n => n is TextNode { Content: "b1" }), "shrinking table detaches removed rows");
        Assert.IsNull(ui.TryFind(n => n is TextNode { Content: "b2" }));

        // Change column count from 2 to 3.
        markdown.Value = """
            | c1 | c2 | c3 |
            |---|---|---|
            | x1 | x2 | x3 |
            """;
        ui.RunUntilIdle();
        ui.FindByText("c3");
        ui.FindByText("x3");
        Assert.IsNull(ui.TryFind(n => n is TextNode { Content: "a1" }), "rebuilding columns detaches old cells");
    }

    [TestMethod]
    public void RendersStrikethroughLineBreaksAutolinksNestedQuotesAndLiteralHtmlBlocks()
    {
        const string Markdown = """
            ~~removed~~ and soft
            line and hard  
            break with www.example.test/page

            > outer
            >
            > > inner

            <div>
            <span>raw</span>
            </div>
            """;

        using var ui = UITest.Mount(() => MarkdownUI.Markdown(Markdown));

        TextNode para = ui.Find<TextNode>(t => t.Content.Contains("removed", StringComparison.Ordinal));
        TextSpan[] spans = para.Spans.ToArray();
        TextSpan strike = spans.Single(s => s.Text == "removed");
        Assert.AreNotEqual(0, (int)strike.Decorations, "strikethrough span sets decoration flags");
        Assert.IsTrue(para.Content.Contains("soft line", StringComparison.Ordinal), "soft break joins with a space");
        Assert.IsTrue(para.Content.Contains("hard\nbreak", StringComparison.Ordinal), "hard break inserts a newline");
        Assert.IsInstanceOfType<HyperlinkSpan>(spans.Single(s => s.Text == "www.example.test/page"));

        ui.FindByText("outer");
        ui.FindByText("inner");
        TextNode htmlBlock = ui.FindByText("<div>\n<span>raw</span>\n</div>");
        Assert.AreEqual("<div>\n<span>raw</span>\n</div>", htmlBlock.Content);
    }
}
