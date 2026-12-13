namespace Fuju.RichText.Tests;

/// <summary>Plain text, Markdown and HTML, written and read.</summary>
[TestClass]
public sealed class SerializationTests
{
    private static RichTextDocument Sample()
    {
        var b = new RichTextBuilder();
        CharacterFormat plain = CharacterFormat.Default;
        b.AppendText("Title", plain);
        b.CurrentParagraph = ParagraphFormat.Default with { HeadingLevel = 1 };
        b.AppendParagraph(ParagraphFormat.Default);
        b.AppendText("plain ", plain);
        b.AppendText("bold", plain with { Bold = true });
        b.AppendText(" ", plain);
        b.AppendText("italic", plain with { Italic = true });
        b.AppendText(" ", plain);
        b.AppendText("site", plain with { Link = "https://example.com/" });
        b.AppendParagraph(ParagraphFormat.Default with { List = ListKind.Bullet });
        b.AppendText("item one", plain);
        b.AppendParagraph(ParagraphFormat.Default with { List = ListKind.Bullet });
        b.AppendText("item two", plain);
        return new RichTextDocument(b.ToFragment());
    }

    private static void SameContent(RichTextDocument a, RichTextDocument b)
    {
        Assert.AreEqual(a.Text, b.Text);
        Assert.AreEqual(a.ParagraphCount, b.ParagraphCount);
        for (int i = 0; i < a.Length; i++)
        {
            CharacterFormat x = a.GetFormatAt(i), y = b.GetFormatAt(i);
            Assert.AreEqual((x.Bold, x.Italic, x.Underline, x.Strikethrough, x.Link), (y.Bold, y.Italic, y.Underline, y.Strikethrough, y.Link), $"format at {i}");
        }

        for (int p = 0; p < a.ParagraphCount; p++)
        {
            Assert.AreEqual(a.GetParagraphFormat(p).List, b.GetParagraphFormat(p).List, $"list of {p}");
            Assert.AreEqual(a.GetParagraphFormat(p).HeadingLevel, b.GetParagraphFormat(p).HeadingLevel, $"heading of {p}");
        }
    }

    [TestMethod]
    public void MarkdownRoundTrips()
    {
        RichTextDocument document = Sample();
        string markdown = RichTextMarkdown.Write(document);
        StringAssert.Contains(markdown, "# Title");
        StringAssert.Contains(markdown, "**bold**");
        StringAssert.Contains(markdown, "[site](https://example.com/)");
        SameContent(document, new RichTextDocument(RichTextMarkdown.Read(markdown)));
    }

    [TestMethod]
    public void HtmlRoundTrips()
    {
        RichTextDocument document = Sample();
        string html = RichTextHtml.Write(document);
        StringAssert.Contains(html, "<strong>");
        SameContent(document, new RichTextDocument(RichTextHtml.Read(html)));
    }

    [TestMethod]
    public void PlainTextRoundTrips()
    {
        var document = new RichTextDocument("a\nb\u2028c");
        string text = RichTextPlainText.Write(document);
        Assert.AreEqual("a\nb\nc", text, "a line break within a paragraph is a new line in plain text");
        Assert.AreEqual(text, RichTextPlainText.Write(new RichTextDocument(RichTextPlainText.Read(text))));
    }

    [TestMethod]
    public void HtmlFromAWindowsClipboardFragmentIsRead()
    {
        // CF_HTML: a header, then the document with the fragment between StartFragment and EndFragment comments.
        const string body = "<html><body><!--StartFragment--><p style=\"margin:0\"><span style=\"font-weight:700;\">Bold</span> and <span style=\"font-style:italic\">italic</span></p><!--EndFragment--></body></html>";
        RichTextFragment fragment = RichTextHtml.Read(body);
        var document = new RichTextDocument(fragment);
        StringAssert.Contains(document.Text, "Bold and italic");
        Assert.IsTrue(document.GetFormatAt(0).Bold);
        Assert.IsFalse(document.GetFormatAt(5).Bold);
        Assert.IsTrue(document.GetFormatAt(document.Text.IndexOf("italic", StringComparison.Ordinal)).Italic);
    }

    [TestMethod]
    public void NestedSpansAndInlineStylesAccumulate()
    {
        var document = new RichTextDocument(RichTextHtml.Read(
            "<div><span style=\"font-weight: bold\">a<span style=\"font-style: italic; text-decoration: underline\">b</span><b>c</b></span><span style=\"text-decoration:line-through\">d</span></div>"));
        Assert.AreEqual("abcd", document.Text.TrimEnd('\n'));
        Assert.IsTrue(document.GetFormatAt(0).Bold);
        CharacterFormat b = document.GetFormatAt(1);
        Assert.IsTrue(b.Bold && b.Italic && b.Underline);
        Assert.IsTrue(document.GetFormatAt(2).Bold);
        Assert.IsFalse(document.GetFormatAt(2).Italic);
        CharacterFormat d = document.GetFormatAt(3);
        Assert.IsTrue(d.Strikethrough && !d.Bold);
    }

    [TestMethod]
    public void WordHtmlWithConditionalCommentsAndClassesKeepsItsText()
    {
        const string word = "<html xmlns:o=\"urn:schemas-microsoft-com:office:office\"><head><style>p.MsoNormal{margin:0}</style></head><body lang=EN-US><!--StartFragment--><p class=MsoNormal><b style='mso-bidi-font-weight:normal'><span style='font-size:12.0pt'>Heading</span></b><o:p></o:p></p><p class=MsoNormal>Body &amp; more<o:p></o:p></p><!--EndFragment--></body></html>";
        var document = new RichTextDocument(RichTextHtml.Read(word));
        StringAssert.Contains(document.Text, "Heading");
        StringAssert.Contains(document.Text, "Body & more");
        Assert.IsFalse(document.Text.Contains("MsoNormal", StringComparison.Ordinal));
        Assert.IsTrue(document.GetFormatAt(0).Bold);
        Assert.AreEqual(2, document.ParagraphCount);
    }

    [TestMethod]
    public void UnsafeHtmlIsNotImported()
    {
        var document = new RichTextDocument(RichTextHtml.Read(
            "<p onclick=\"x()\">hi<script>alert(1)</script><a href=\"javascript:alert(1)\">bad</a><a href=\"https://ok.example/\">ok</a><style>p{}</style></p>"));
        Assert.IsFalse(document.Text.Contains("alert", StringComparison.Ordinal));
        int bad = document.Text.IndexOf("bad", StringComparison.Ordinal);
        Assert.IsNull(document.GetFormatAt(bad).Link);
        Assert.AreEqual("https://ok.example/", document.GetFormatAt(document.Text.IndexOf("ok", StringComparison.Ordinal)).Link);
    }

    [TestMethod]
    public void HtmlWrittenIsEscaped()
    {
        string html = RichTextHtml.Write(new RichTextDocument("<b>&\"</b>"));
        Assert.IsFalse(html.Contains("<b>&", StringComparison.Ordinal));
    }

    [TestMethod]
    public void AChromeStyleDocumentGivesItsFragmentAndNotItsHeadOrOutsideText()
    {
        const string chrome = "<html><head><meta charset=\"utf-8\"><title>Page</title><style>p{color:red}</style></head><body>outside<!--StartFragment--><p style=\"font-weight:400\">Hello <b>big</b> <a href=\"https://example.com\">world</a></p><!--EndFragment-->after</body></html>";
        var document = new RichTextDocument(RichTextHtml.Read(chrome));
        Assert.AreEqual("Hello big world", document.Text.TrimEnd('\n'));
        Assert.IsTrue(document.GetFormatAt(6).Bold);
        Assert.IsFalse(document.GetFormatAt(5).Bold);
        Assert.AreEqual("https://example.com", document.GetFormatAt(10).Link);
    }

    [TestMethod]
    public void AWordStyleDocumentWithoutFragmentMarkersTakesItsBody()
    {
        const string word = "<html xmlns:v=\"urn:schemas-microsoft-com:vml\"><head><meta name=Generator content=\"Microsoft Word 15\"><style><!-- p.MsoNormal {margin:0} --></style></head><body lang=EN-US><div class=WordSection1><p class=MsoNormal><span style='font-style:italic'>Dear</span> reader<o:p></o:p></p></div></body></html>";
        var document = new RichTextDocument(RichTextHtml.Read(word));
        Assert.AreEqual("Dear reader", document.Text.TrimEnd('\n'));
        Assert.IsTrue(document.GetFormatAt(0).Italic);
    }
}
