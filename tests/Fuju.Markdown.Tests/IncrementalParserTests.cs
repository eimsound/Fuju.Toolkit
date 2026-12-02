using Fuju.Markdown.Tests.Spec;

namespace Fuju.Markdown.Tests;

[TestClass]
public sealed class IncrementalParserTests
{
    public static IEnumerable<TestDataRow<SpecExample>> CommonMark => SpecTests.CommonMark;

    public static IEnumerable<TestDataRow<SpecExample>> Gfm => SpecTests.Gfm;

    private static string Html(IncrementalParser parser) => HtmlRenderer.Render(parser.Blocks, parser.Context);

    /// <summary>Text streamed in a character at a time, then completed, parses as the whole text does at once.</summary>
    [TestMethod]
    [DynamicData(nameof(CommonMark))]
    public void StreamingACommonMarkExampleEndsAsParsingItWhole(SpecExample example) =>
        AssertStreamsTo(example, MarkdownExtensions.None);

    [TestMethod]
    [DynamicData(nameof(Gfm))]
    public void StreamingAGfmExampleEndsAsParsingItWhole(SpecExample example) =>
        AssertStreamsTo(example, MarkdownExtensions.Gfm);

    private static void AssertStreamsTo(SpecExample example, MarkdownExtensions extensions)
    {
        var parser = new IncrementalParser(extensions);
        string text = example.Markdown;
        for (int i = 1; i <= text.Length; i++)
            parser.Update(text[..i], complete: false);
        parser.Update(text, complete: true);
        Assert.AreEqual(example.Html, Html(parser), example.Markdown);
    }

    /// <summary>Random edits anywhere in a document parse, each time, as the edited text does at once.</summary>
    [TestMethod]
    public void EditsAnywhereParseAsTheWholeText()
    {
        string[] pieces =
        [
            "# Title\n", "para one\n", "continued *em*\n", "\n", "- a\n", "- b\n", "\n", "  more b\n", "> quote\n",
            "lazy\n", "```cs\n", "code\n", "```\n", "1. x\n", "2) y\n", "---\n", "| a | b |\n", "| - | - |\n",
            "| 1 | 2 |\n", "[ref]: /url\n", "see [ref] and [x][ref]\n", "===\n", "<div>\n", "html\n", "\n", "    indented\n",
            "- [ ] task\n", "~~gone~~ www.example.com\n", "#", " ", "\n", "|", "-", "`", "*", "[", "]",
        ];
        var random = new Random(20261202);
        string text = "";
        var parser = new IncrementalParser(MarkdownExtensions.Gfm);
        for (int step = 0; step < 3000; step++)
        {
            int at = random.Next(text.Length + 1);
            if (text.Length > 0 && random.Next(3) == 0)
            {
                int length = Math.Min(random.Next(1, 12), text.Length - Math.Min(at, text.Length - 1));
                at = Math.Min(at, text.Length - 1);
                text = text.Remove(at, Math.Max(1, length));
            }
            else
            {
                text = text.Insert(at, pieces[random.Next(pieces.Length)]);
            }

            bool complete = random.Next(4) != 0;
            parser.Update(text, complete);
            if (complete)
                Assert.AreEqual(HtmlRenderer.Render(text, MarkdownExtensions.Gfm), Html(parser), $"Step {step}:\n{text}");
        }
    }

    [TestMethod]
    public void AppendingKeepsTheBlocksBeforeTheLastAndTheLastWhileItGrows()
    {
        var parser = new IncrementalParser(MarkdownExtensions.Gfm);
        parser.Update("# Title\n\nFirst para", complete: false);
        MarkdownBlock heading = parser.Blocks[0];
        MarkdownBlock paragraph = parser.Blocks[1];
        int version = paragraph.Version;

        parser.Update("# Title\n\nFirst paragraph grows", complete: false);
        Assert.AreSame(heading, parser.Blocks[0]);
        Assert.AreSame(paragraph, parser.Blocks[1]);
        Assert.IsTrue(paragraph.Version > version);

        parser.Update("# Title\n\nFirst paragraph grows\n\n- item", complete: false);
        Assert.AreSame(heading, parser.Blocks[0]);
        Assert.AreSame(paragraph, parser.Blocks[1]);
        Assert.IsInstanceOfType<ListBlock>(parser.Blocks[2]);
        Assert.AreEqual(1, parser.FirstChanged);
    }

    [TestMethod]
    public void AParagraphThatBecomesASetextHeadingIsANewBlock()
    {
        var parser = new IncrementalParser(MarkdownExtensions.Gfm);
        parser.Update("Title\n", complete: false);
        MarkdownBlock paragraph = parser.Blocks[0];
        parser.Update("Title\n===\n", complete: false);
        Assert.IsInstanceOfType<Heading>(parser.Blocks[0]);
        Assert.AreNotSame(paragraph, parser.Blocks[0]);
    }

    [TestMethod]
    public void AnUnfinishedLineOfMarkersIsHeldBackUntilItsLineEnds()
    {
        var parser = new IncrementalParser(MarkdownExtensions.Gfm);
        parser.Update("Title\n--", complete: false);
        Assert.AreEqual("Title\n".Length, parser.VisibleEnd);
        Assert.AreEqual("<p>Title</p>\n", Html(parser));

        parser.Update("Title\n---\n", complete: false);
        Assert.AreEqual("<h2>Title</h2>\n", Html(parser));
    }

    [TestMethod]
    public void APossibleTableHeaderIsHeldBackUntilTheDelimiterRowDecides()
    {
        var parser = new IncrementalParser(MarkdownExtensions.Gfm);
        parser.Update("Intro\n\n| a | b |\n", complete: false);
        Assert.AreEqual("<p>Intro</p>\n", Html(parser));

        parser.Update("Intro\n\n| a | b |\n| - | - |\n", complete: false);
        StringAssert.Contains(Html(parser), "<th>a</th>");
    }

    [TestMethod]
    public void ADefinitionArrivingLaterResolvesLinksInKeptBlocks()
    {
        var parser = new IncrementalParser(MarkdownExtensions.Gfm);
        parser.Update("See [docs].\n\nMore text.\n", complete: false);
        Assert.AreEqual("<p>See [docs].</p>\n<p>More text.</p>\n", Html(parser));

        parser.Update("See [docs].\n\nMore text.\n\n[docs]: /docs\n", complete: true);
        Assert.AreEqual("<p>See <a href=\"/docs\">docs</a>.</p>\n<p>More text.</p>\n", Html(parser));
    }

    [TestMethod]
    public void CompletingTheTextParsesItsEndStrictly()
    {
        var parser = new IncrementalParser(MarkdownExtensions.Gfm);
        parser.Update("Some **bold", complete: false);
        StringAssert.Contains(Html(parser), "<strong>bold</strong>");

        parser.Update("Some **bold", complete: true);
        Assert.AreEqual("<p>Some **bold</p>\n", Html(parser));
    }
}
