using System.Text;

namespace Fuju.Markdown.Tests;

/// <summary>The inline parser on its own: positions and text still arriving (open-ended).</summary>
[TestClass]
public sealed class InlineParserTests
{
    private static List<MarkdownInline> Parse(string text, bool openEnded, ParseContext? context = null)
    {
        var output = new List<MarkdownInline>();
        InlineParser.Parse(new InlineSource(text, 0), context ?? new ParseContext(MarkdownExtensions.Gfm), openEnded, output);
        return output;
    }

    /// <summary>A compact form of inlines: <c>"text"</c>, <c>em(…)</c>, <c>strong(…)</c>, <c>del(…)</c>, <c>code(…)</c>, <c>link[url](…)</c>.</summary>
    private static string Show(IReadOnlyList<MarkdownInline> inlines)
    {
        var builder = new StringBuilder();
        foreach (MarkdownInline inline in inlines)
        {
            if (builder.Length > 0)
                builder.Append(' ');
            builder.Append(inline switch
            {
                TextInline text => $"\"{text.Text}\"",
                CodeInline code => $"code({code.Code})",
                HtmlInline html => $"html({html.Html})",
                LineBreakInline lineBreak => lineBreak.IsHard ? "br" : "soft",
                EmphasisInline emphasis => $"em({Show(emphasis.Children)})",
                StrongInline strong => $"strong({Show(strong.Children)})",
                StrikethroughInline strikethrough => $"del({Show(strikethrough.Children)})",
                LinkInline link => $"link{(link.IsIncomplete ? "…" : "")}[{link.Url}]({Show(link.Children)})",
                ImageInline image => $"image{(image.IsIncomplete ? "…" : "")}[{image.Url}]({Show(image.Children)})",
                _ => "?",
            });
        }

        return builder.ToString();
    }

    private static string Streamed(string text) => Show(Parse(text, openEnded: true));

    private static string Final(string text) => Show(Parse(text, openEnded: false));

    [TestMethod]
    public void UnclosedEmphasisClosesAtTheEnd()
    {
        Assert.AreEqual("\"foo \" strong(\"bar\")", Streamed("foo **bar"));
        Assert.AreEqual("\"foo \" em(\"bar\")", Streamed("foo *bar"));
        Assert.AreEqual("\"foo \" em(\"bar\")", Streamed("foo _bar"));
        Assert.AreEqual("em(strong(\"bar\"))", Streamed("***bar"));
        Assert.AreEqual("\"foo \" del(\"bar\")", Streamed("foo ~~bar"));
        Assert.AreEqual("em(\"foo \" strong(\"bar\"))", Streamed("*foo **bar"));
        Assert.AreEqual("\"foo **bar\"", Final("foo **bar"));
    }


    [TestMethod]
    public void DelimiterRunsAtTheEndAreHeldBack()
    {
        Assert.AreEqual("\"foo \"", Streamed("foo **"));
        Assert.AreEqual("strong(\"foo\")", Streamed("**foo**"));
        Assert.AreEqual("strong(\"foo\")", Streamed("**foo*"));
        Assert.AreEqual("\"a \" del(\"b\")", Streamed("a ~~b~"));
        Assert.AreEqual("", Streamed("_"));
    }

    [TestMethod]
    public void UnclosedCodeSpanRunsToTheEnd()
    {
        Assert.AreEqual("\"a \" code(b *c*)", Streamed("a `b *c*"));
        Assert.AreEqual("code(a`b)", Streamed("``a`b"));
        Assert.AreEqual("\"x \" code(code)", Streamed("x ``code`"));
        Assert.AreEqual("\"x \"", Streamed("x ``"));
        Assert.AreEqual("code(a) \" \" code(b)", Streamed("`a` `b"));
        Assert.AreEqual("\"a `b c\"", Final("a `b c"));
    }

    [TestMethod]
    public void IncompleteLinkIsALinkToTheDestinationSoFar()
    {
        Assert.AreEqual("\"see \" link…[http://exa](\"text\")", Streamed("see [text](http://exa"));
        Assert.AreEqual("link…[](strong(\"text\"))", Streamed("[**text**]("));
        Assert.AreEqual("link…[a b](\"text\")", Streamed("[text](<a b"));
        Assert.AreEqual("link…[/url](\"text\")", Streamed("[text](/url \"tit"));
        Assert.AreEqual("image…[img.pn](\"alt\")", Streamed("![alt](img.pn"));
        Assert.AreEqual("link[/u](\"a\") \" \" link…[/v](\"b\")", Streamed("[a](/u) [b](/v"));
        Assert.AreEqual("\"[text](/exa\"", Final("[text](/exa"));

        var link = (LinkInline)Parse("[text](http://exa", openEnded: true)[0];
        Assert.IsTrue(link.IsIncomplete);
        Assert.AreEqual(0, link.SourceStart);
        Assert.AreEqual(17, link.SourceEnd);
    }

    [TestMethod]
    public void UnclosedBracketsAreLeftOut()
    {
        Assert.AreEqual("\"see text\"", Streamed("see [text"));
        Assert.AreEqual("\"see text\"", Streamed("see [text]"));
        Assert.AreEqual("\"see text\"", Streamed("see [text][re"));
        Assert.AreEqual("\"alt\"", Streamed("![alt]"));
        Assert.AreEqual("\"a \" strong(\"b\")", Streamed("[a **b"));
        Assert.AreEqual("\"[text] more\"", Streamed("[text] more"));
        Assert.AreEqual("\"see [text]\"", Final("see [text]"));

        var context = new ParseContext(MarkdownExtensions.Gfm);
        context.References.TryAdd("text", new LinkReference("/url", "", 0));
        Assert.AreEqual("\"see \" link[/url](\"text\")", Show(Parse("see [text]", openEnded: true, context)));
    }

    [TestMethod]
    public void StartsOfConstructsAtTheEndAreHeldBack()
    {
        Assert.AreEqual("\"a \"", Streamed("a \\"));
        Assert.AreEqual("\"a \"", Streamed("a <http://exa"));
        Assert.AreEqual("\"a \"", Streamed("a <span cla"));
        Assert.AreEqual("\"a \"", Streamed("a <!-- note"));
        Assert.AreEqual("\"a < b\"", Streamed("a < b"));
        Assert.AreEqual("\"Hi\"", Streamed("Hi!"));
        Assert.AreEqual("\"a \"", Streamed("a &amp"));
        Assert.AreEqual("\"a \"", Streamed("a &#x4"));
        Assert.AreEqual("\"a &\"", Streamed("a &amp;"));
        Assert.AreEqual("\"a & b\"", Streamed("a & b"));
        Assert.AreEqual("\"a \\\"", Final("a \\"));
        Assert.AreEqual("\"Hi!\"", Final("Hi!"));
    }

    [TestMethod]
    public void PositionsAreDocumentIndices()
    {
        // Two lines whose text starts at 10 and 20 in the document.
        var source = new InlineSource("a *b*\n[c](d)", [0, 6], [10, 20]);
        var output = new List<MarkdownInline>();
        InlineParser.Parse(source, new ParseContext(MarkdownExtensions.None), openEnded: false, output);

        Assert.AreEqual("\"a \" em(\"b\") soft link[d](\"c\")", Show(output));
        AssertSpan(output[0], 10, 12);
        AssertSpan(output[1], 12, 15);
        AssertSpan(((EmphasisInline)output[1]).Children[0], 13, 14);
        AssertSpan(output[2], 15, 16);
        AssertSpan(output[3], 20, 26);
        AssertSpan(((LinkInline)output[3]).Children[0], 21, 22);
    }

    [TestMethod]
    public void EmailAutolinksHaveTheirPositions()
    {
        List<MarkdownInline> output = Parse("a&amp;b@c.de x", openEnded: false);

        Assert.AreEqual("\"a&\" link[mailto:b@c.de](\"b@c.de\") \" x\"", Show(output));
        AssertSpan(output[0], 0, 6);
        AssertSpan(output[1], 6, 12);
        AssertSpan(((LinkInline)output[1]).Children[0], 6, 12);
        AssertSpan(output[2], 12, 14);
    }

    private static void AssertSpan(MarkdownInline inline, int start, int end)
    {
        Assert.AreEqual(start, inline.SourceStart, $"start of {inline.GetType().Name}");
        Assert.AreEqual(end, inline.SourceEnd, $"end of {inline.GetType().Name}");
    }


    /// <summary>Every prefix of every spec example parses as text still arriving into a tree whose positions nest in order.</summary>
    [TestMethod]
    public void EveryPrefixOfTheSpecExamplesParsesOpenEnded()
    {
        foreach (string name in (string[])["commonmark-0.31.2", "gfm-extensions"])
        {
            foreach (Spec.SpecExample example in Spec.SpecExample.Load(name))
            {
                string markdown = example.Markdown;
                for (int length = 1; length <= markdown.Length; length++)
                {
                    string text = markdown[..length];
                    List<MarkdownInline> inlines = Parse(text, openEnded: true);
                    AssertNested(inlines, 0, text.Length, $"{example} prefix {length}");
                }
            }
        }
    }

    private static void AssertNested(IReadOnlyList<MarkdownInline> inlines, int start, int end, string what)
    {
        int position = start;
        foreach (MarkdownInline inline in inlines)
        {
            Assert.IsTrue(inline.SourceStart >= position && inline.SourceStart <= inline.SourceEnd && inline.SourceEnd <= end,
                $"{what}: {inline.GetType().Name} at {inline.SourceStart}..{inline.SourceEnd} outside {position}..{end}");
            if (inline is ContainerInline container)
                AssertNested(container.Children, inline.SourceStart, inline.SourceEnd, what);
            position = inline.SourceEnd;
        }
    }

    [TestMethod]
    public void LongDelimiterRunsKeepInlinePositionsWithinTheSource()
    {
        const int n = 30_000;
        string[] inputs =
        [
            Repeat("*a **a ", n) + "b" + Repeat(" a** a*", n),
            Repeat("a_ ", n),
            Repeat("_a ", n),
            Repeat("a]", n),
            Repeat("[a", n),
            Repeat("*a_ ", n),
            "a**b" + Repeat("c* ", n),
            Repeat("[ a_", n),
            Repeat("[ (](", n),
            Repeat("![[]()", n),
            Repeat("[", n) + "a" + Repeat("]", n),
            Repeat("e`", n) + Repeat("``", n),
            Repeat("[a](<b", n),
            Repeat("[a](b", n),
            Repeat("<!--", n),
            Repeat("<?", n),
            Repeat("<a x=\"", n),
            Repeat("a@b ", n),
            Repeat("www.a_", n),
            Repeat("&#", n),
        ];
        foreach (string input in inputs)
        {
            int end = input.AsSpan().TrimEnd().Length;
            List<MarkdownInline> complete = Parse(input, openEnded: false);
            Assert.AreEqual(0, complete[0].SourceStart);
            Assert.AreEqual(end, complete[^1].SourceEnd);

            // Streaming may hold back a partial construct, including the whole input.
            int next = 0;
            foreach (MarkdownInline inline in Parse(input, openEnded: true))
            {
                if (inline.SourceStart < next || inline.SourceStart > inline.SourceEnd || inline.SourceEnd > end)
                    Assert.Fail($"Span {inline.SourceStart}..{inline.SourceEnd} outside {next}..{end} in {input[..12]}…");
                next = inline.SourceEnd;
            }
        }
    }

    [TestMethod]
    public void DeeplyNestedEmphasisRenders()
    {
        const int n = 30_000;
        string html = HtmlRenderer.Render(Repeat("*a **a ", n) + "b" + Repeat(" a** a*", n), MarkdownExtensions.None);

        Assert.StartsWith("<p><em>a <strong>a <em>a ", html);
        Assert.EndsWith(" a</em> a</strong> a</em></p>\n", html);
    }

    private static string Repeat(string s, int count) => new StringBuilder(s.Length * count).Insert(0, s, count).ToString();
}
