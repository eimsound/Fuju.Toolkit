namespace Fuju.Editor.Tests;

[TestClass]
public sealed class GrammarTests
{
    /// <summary>The kind of each character of a line (after the states of the lines before it), as one letter each.</summary>
    private static string Kinds(SyntaxLanguage language, string text, int line = 0)
    {
        var document = new CodeDocument(text);
        var states = new LineStates(document, language.Grammar);
        var tokens = new TokenWriter();
        states.Tokenize(line, tokens);
        string content = document.GetLine(line);
        var kinds = new char[content.Length];
        for (int i = 0; i < content.Length; i++)
            kinds[i] = Letter(tokens.KindAt(i));
        return new string(kinds);
    }

    private static char Letter(TokenKind kind) => kind switch
    {
        TokenKind.Text => '.',
        TokenKind.Keyword => 'k',
        TokenKind.Type => 't',
        TokenKind.Function => 'f',
        TokenKind.Number => 'n',
        TokenKind.String => 's',
        TokenKind.Escape => 'e',
        TokenKind.Comment => 'c',
        TokenKind.Operator => 'o',
        TokenKind.Punctuation => 'p',
        TokenKind.Preprocessor => '#',
        TokenKind.Tag => 'g',
        TokenKind.Attribute => 'a',
        TokenKind.Property => 'y',
        TokenKind.Constant => 'C',
        TokenKind.Heading => 'h',
        TokenKind.Emphasis => 'm',
        TokenKind.Link => 'l',
        TokenKind.Code => 'd',
        TokenKind.Regex => 'r',
        _ => '?',
    };

    [TestMethod]
    public void CSharpColoursKeywordsStringsCommentsAndInterpolation()
    {
        string kinds = Kinds(SyntaxLanguage.CSharp, "var s = $\"a{b}\\n\"; // c");
        Assert.AreEqual('k', kinds[0]);
        Assert.AreEqual('s', kinds[8]); // $"
        Assert.AreEqual('s', kinds[10]); // a
        Assert.AreNotEqual('s', kinds[12]); // b, inside the hole
        Assert.AreEqual('e', kinds[14]); // \n
        Assert.AreEqual('c', kinds[^1]);
        Assert.AreEqual('#', Kinds(SyntaxLanguage.CSharp, "#if DEBUG")[0]);
        Assert.AreEqual('f', Kinds(SyntaxLanguage.CSharp, "Write(1)")[0]);
        Assert.AreEqual('n', Kinds(SyntaxLanguage.CSharp, "x = 0x1F;")[4]);
    }

    [TestMethod]
    public void CSharpBlockCommentsAndVerbatimStringsSpanLines()
    {
        Assert.AreEqual('c', Kinds(SyntaxLanguage.CSharp, "/* a\nstill */ int", 1)[0]);
        Assert.AreEqual('k', Kinds(SyntaxLanguage.CSharp, "/* a\nstill */ int", 1)[^1]);
        Assert.AreEqual('s', Kinds(SyntaxLanguage.CSharp, "var s = @\"one\ntwo\";", 1)[0]);
        Assert.AreEqual('s', Kinds(SyntaxLanguage.CSharp, "var s = \"\"\"\nraw \" text\n\"\"\";", 1)[4]);
    }

    [TestMethod]
    public void JsonColoursKeysValuesAndConstants()
    {
        string kinds = Kinds(SyntaxLanguage.Json, "{\"key\": \"value\", \"n\": -1.5e3, \"b\": true}");
        Assert.AreEqual('y', kinds[2]);
        Assert.AreEqual('s', kinds[10]);
        Assert.AreEqual('n', kinds[23]);
        Assert.AreEqual('C', kinds[^3]);
    }

    [TestMethod]
    public void JavaScriptTemplatesAndRegularExpressions()
    {
        string template = Kinds(SyntaxLanguage.JavaScript, "const t = `a ${b + 1} c`;");
        Assert.AreEqual('k', template[0]);
        Assert.AreEqual('s', template[11]); // a
        Assert.AreEqual('n', template[19]); // 1, inside the hole
        Assert.AreEqual('s', template[22]); // c
        Assert.AreEqual('r', Kinds(SyntaxLanguage.JavaScript, "x = /ab+c/g.test(y)")[5]);
        Assert.AreEqual('k', Kinds(SyntaxLanguage.TypeScript, "interface Shape { }")[0]);
        Assert.AreEqual('s', Kinds(SyntaxLanguage.JavaScript, "`one\ntwo ${x}`", 1)[0]);
    }

    [TestMethod]
    public void MarkupColoursTagsAttributesAndEmbeddedCode()
    {
        string kinds = Kinds(SyntaxLanguage.Html, "<a href=\"x\">&amp;</a>");
        Assert.AreEqual('g', kinds[1]);
        Assert.AreEqual('a', kinds[3]);
        Assert.AreEqual('s', kinds[8]);
        Assert.AreEqual('e', kinds[12]);
        Assert.AreEqual('k', Kinds(SyntaxLanguage.Html, "<script>\nconst x = 1;\n</script>", 1)[0]);
        Assert.AreEqual('y', Kinds(SyntaxLanguage.Html, "<style>\np { color: red; }\n</style>", 1)[4]);
        Assert.AreEqual('c', Kinds(SyntaxLanguage.Xml, "<!-- a\nb -->", 1)[0]);
    }

    [TestMethod]
    public void CssColoursSelectorsPropertiesAndValues()
    {
        string kinds = Kinds(SyntaxLanguage.Css, ".box { margin: 4px; }");
        Assert.AreEqual('t', kinds[1]);
        Assert.AreEqual('y', kinds[7]);
        Assert.AreEqual('n', kinds[15]);
        Assert.AreEqual('#', Kinds(SyntaxLanguage.Css, "@media screen {")[0]);
    }

    [TestMethod]
    public void MarkdownColoursHeadingsEmphasisAndFencedCode()
    {
        Assert.AreEqual('h', Kinds(SyntaxLanguage.Markdown, "# Title")[2]);
        Assert.AreEqual('m', Kinds(SyntaxLanguage.Markdown, "some **bold** text")[7]);
        Assert.AreEqual('d', Kinds(SyntaxLanguage.Markdown, "use `code` here")[5]);
        Assert.AreEqual('l', Kinds(SyntaxLanguage.Markdown, "[a](http://x)")[1]);
        Assert.AreEqual('k', Kinds(SyntaxLanguage.Markdown, "```csharp\nvar x = 1;\n```", 1)[0]);
        Assert.AreEqual('.', Kinds(SyntaxLanguage.Markdown, "```csharp\nvar x = 1;\n```\nvar", 3)[0]);
    }

    [TestMethod]
    public void LanguagesAreFoundByFileName()
    {
        Assert.AreSame(SyntaxLanguage.CSharp, SyntaxLanguage.FromFileName("Program.cs"));
        Assert.AreSame(SyntaxLanguage.TypeScript, SyntaxLanguage.FromFileName("app.tsx"));
        Assert.AreSame(SyntaxLanguage.Markdown, SyntaxLanguage.FromFileName("README.md"));
        Assert.AreSame(SyntaxLanguage.PlainText, SyntaxLanguage.FromFileName("notes.unknown"));
    }

    [TestMethod]
    public void AGrammarOfTheApplicationsOwnColoursText()
    {
        var language = new SyntaxLanguage("Ini", new IniGrammar(), ";", brackets: "[]");
        Assert.AreEqual("ggggg", Kinds(language, "[sec]"));
        Assert.AreEqual("yyy....", Kinds(language, "key = v"));
    }

    private sealed class IniGrammar : SyntaxGrammar
    {
        public override int Tokenize(ReadOnlySpan<char> line, int state, TokenWriter tokens)
        {
            if (line.StartsWith("["))
                tokens.Add(0, line.Length, TokenKind.Tag);
            else if (line.IndexOf('=') is int equals and > 0)
                tokens.Add(0, line[..equals].TrimEnd().Length, TokenKind.Property);
            return state;
        }
    }
}
