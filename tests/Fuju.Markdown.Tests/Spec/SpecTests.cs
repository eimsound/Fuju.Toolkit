namespace Fuju.Markdown.Tests.Spec;

/// <summary>
/// Every example of the CommonMark spec, parsed without GitHub Flavored Markdown's extensions, and every example of
/// those extensions, parsed with all of them, rendered as HTML and compared with the spec's HTML exactly.
/// </summary>
[TestClass]
public sealed class SpecTests
{
    public static IEnumerable<TestDataRow<SpecExample>> CommonMark =>
        SpecExample.Load("commonmark-0.31.2").Select(e => new TestDataRow<SpecExample>(e) { DisplayName = e.ToString() });

    public static IEnumerable<TestDataRow<SpecExample>> Gfm =>
        SpecExample.Load("gfm-extensions").Select(e => new TestDataRow<SpecExample>(e) { DisplayName = e.ToString() });

    [TestMethod]
    [DynamicData(nameof(CommonMark))]
    public void CommonMarkExample(SpecExample example) =>
        Assert.AreEqual(example.Html, HtmlRenderer.Render(example.Markdown, MarkdownExtensions.None), example.Markdown);

    [TestMethod]
    [DynamicData(nameof(Gfm))]
    public void GfmExtensionExample(SpecExample example) =>
        Assert.AreEqual(example.Html, HtmlRenderer.Render(example.Markdown, MarkdownExtensions.Gfm), example.Markdown);
}
