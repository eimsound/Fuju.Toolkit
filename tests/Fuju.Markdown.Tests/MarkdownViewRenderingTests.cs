using Fuju.Testing;

namespace Fuju.Markdown.Tests;

[TestClass]
public sealed class MarkdownViewRenderingTests
{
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
}
