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
    public void YamlSeparatesNodePropertiesAndCommentsFromScalarText()
    {
        SyntaxLanguage yaml = SyntaxLanguage.Yaml;
        Assert.AreEqual("#########.cc", Kinds(yaml, "%YAML 1.2 #1"));
        Assert.AreEqual("###.cc", Kinds(yaml, "--- #1"));
        Assert.AreEqual("yyp.tt.ggggg.sss", Kinds(yaml, "id: &a !!str '1'"));
        Assert.AreEqual("pggggg.tt.ssssp.np", Kinds(yaml, "[!!str &a true, 1]"));
        Assert.AreEqual("..ssss", Kinds(yaml, "k: !!str\n  2026", 1));
        Assert.AreEqual("ggggg.yp.CCCC", Kinds(yaml, "!!str 2: true"));
        Assert.AreEqual("p.ll", Kinds(yaml, "- *a"));
        Assert.AreEqual("yyyp.sseesss.cc", Kinds(yaml, "'k': 'a''#b' #c"));
        Assert.AreEqual("yp.sseesss.cc", Kinds(yaml, "k: \"a\\\"#b\" #c"));
        Assert.AreEqual("seeeeseeeeeeseeeeeeeeeesees", Kinds(yaml, "\"\\x41a\\u1234b\\U0001F600c\\n\""));
        Assert.AreEqual("seessssss", Kinds(yaml, "\"\\u{61}x\""));
        Assert.AreEqual("yp.sssssss.cc", Kinds(yaml, "k: a:b/c#d #c"));
        Assert.AreEqual("ppyp.nnnnpp.CCCCp", Kinds(yaml, "[{x: -2e3}, true]"));
        Assert.AreEqual("sssss.cc", Kinds(yaml, "k: \"one\n  #2\" #c", 1));
        Assert.AreEqual("sssseess", Kinds(yaml, "k: 'one\n  #2''x'", 1));
        Assert.AreEqual("###", Kinds(yaml, "k: 'open\n...", 1));
        Assert.AreEqual("yp.CCCC", Kinds(yaml, "k: 'open\n---\nx: true", 2));
    }

    [TestMethod]
    public void YamlPlainContinuationsTreatLeadingIndicatorsAsText()
    {
        SyntaxLanguage yaml = SyntaxLanguage.Yaml;
        const string summary = "summary: Use the\n  'til the end\nnext: 1";
        Assert.AreEqual("..ssssssssssss", Kinds(yaml, summary, 1));
        Assert.AreEqual("yyyyp.n", Kinds(yaml, summary, 2));
        Assert.AreEqual("..sssssssssssss.cc", Kinds(yaml, "- text\n\n  > quoted text #c", 2));
        Assert.AreEqual("..ssssp.np", Kinds(yaml, "k: [Use\n  'til, 1]", 1));
        Assert.AreEqual("..o", Kinds(yaml, "- text #c\n  >", 1));
    }

    [TestMethod]
    public void YamlDedentEndsAnUnfinishedValueAtItsSibling()
    {
        SyntaxLanguage yaml = SyntaxLanguage.Yaml;
        Assert.AreEqual("yp.sss", Kinds(yaml, "k: [\nd: 1\ne: a,b", 2));
        Assert.AreEqual("yp.n", Kinds(yaml, "k: 'open\nd: 1", 1));
        Assert.AreEqual("..yp.n", Kinds(yaml, "- k: \"open\n  d: 1", 1));
        Assert.AreEqual("ssssss", Kinds(yaml, "k:\n    'open\n  end'", 2));
        Assert.AreEqual("sssss", Kinds(yaml, "\"open\n#end\"", 1));
        Assert.AreEqual("..yp.np.yp.CCCC", Kinds(yaml, "k: {\n  x: 1, y: true\n}", 1));
        Assert.AreEqual("pp.np", Kinds(yaml, "k: [{\n  x: 1\n}, 2]", 2));
    }

    [TestMethod]
    public void YamlBlockContentEndsAtTheFirstNonBlankDedent()
    {
        SyntaxLanguage yaml = SyntaxLanguage.Yaml;
        const string block = "- x: |- #c\n\n      a\n  \n      #b\n    y: 2";
        Assert.AreEqual("p.yp.oo.cc", Kinds(yaml, block));
        Assert.AreEqual("ssssssss", Kinds(yaml, block, 4));
        Assert.AreEqual("....yp.n", Kinds(yaml, block, 5));
        Assert.AreEqual("....yp.n", Kinds(yaml, "- x: |4\n    y: 2", 1));
        Assert.AreEqual("ssssssss", Kinds(yaml, "- x: >+2\n      a\n    y: 2", 2));
        Assert.AreEqual("ssss", Kinds(yaml, "--- |\n  #b", 1));
        Assert.AreEqual("ssss", Kinds(yaml, "x: |\n  \ta\n  #b", 2));
        Assert.AreEqual("..yp.n", Kinds(yaml, "- x: |\n  y: 2", 1));
    }

    [TestMethod]
    public void YamlRootBlockScalarsCanStartAtColumnZeroUntilADocumentMarker()
    {
        SyntaxLanguage yaml = SyntaxLanguage.Yaml;
        const string stream = "--- |\n\n#x\nk: 1\n---\nk: 2";
        Assert.AreEqual("ss", Kinds(yaml, stream, 2));
        Assert.AreEqual("ssss", Kinds(yaml, stream, 3));
        Assert.AreEqual("###", Kinds(yaml, stream, 4));
        Assert.AreEqual("yp.n", Kinds(yaml, stream, 5));
        Assert.AreEqual("ssss", Kinds(yaml, "|\ntrue\n...", 1));
        Assert.AreEqual("###", Kinds(yaml, "|\ntrue\n...", 2));
        Assert.AreEqual("ss", Kinds(SyntaxLanguage.Markdown, "```yaml\n|\ntrue\n#x\n```", 3));
    }

    [TestMethod]
    public void YamlBlockIndentationIndicatorsAreRelativeToTheParent()
    {
        SyntaxLanguage yaml = SyntaxLanguage.Yaml;
        Assert.AreEqual("sss", Kinds(yaml, "|2\n #x", 1));
        Assert.AreEqual("yp.n", Kinds(yaml, "|2\n #x\nk: 1", 2));
        Assert.AreEqual("ss", Kinds(yaml, "--- >1-\n#x", 1));
        Assert.AreEqual(".cc", Kinds(yaml, "k: |2\n #x", 1));
        Assert.AreEqual(".cc", Kinds(yaml, "- |2\n #x", 1));
    }

    [TestMethod]
    public void YamlEditsMatchAFullScanAcrossLinesAndDocuments()
    {
        var document = new CodeDocument("a: |\n    first\n  b: 2\n  # text\nc: 'one\n  two'\nd: 3\n---\ne: 4");
        var model = new EditorModel(document) { Language = SyntaxLanguage.Yaml };
        var actual = new TokenWriter();
        var expected = new TokenWriter();
        Check();
        document.Replace(5, 7, ""); // The first content line now brings b and the comment into the block.
        Check();
        document.Replace(3, 4, ">4-");
        Check();
        document.Insert(document.GetLineStart(2), "    extra\n");
        Check();
        document.Undo();
        Check();
        document.Replace(document.GetLineStart(5), document.GetLineStart(6), "  two\n");
        Check();
        document.Insert(document.GetLineStart(6) - 1, "'");
        Check();
        document.Insert(0, "k: [\nd: 1\ne: a,b\n---\n");
        Check();
        document.Insert(document.GetLineStart(1), "  ");
        document.Insert(document.GetLineStart(2), "  ");
        Check();
        document.Replace(3, 4, "Use");
        Check();
        document.Replace(document.GetLineStart(1), document.GetLineStart(2), "  'til\n");
        Check();
        document.Insert(0, "  "); // The same continuation now starts a separate quoted node.
        Check();
        document.Undo();
        Check();
        document.Insert(0, "--- |\n#x\nk: 1\n...\n");
        Check();
        document.Insert(5, "2");
        Check();
        document.Undo();
        Check();

        void Check()
        {
            SyntaxGrammar grammar = SyntaxLanguage.Yaml.Grammar;
            int state = grammar.InitialState;
            for (int line = 0; line < document.LineCount; line++)
            {
                Assert.AreEqual(state, model.States.StateOf(line), $"State at line {line}");
                model.States.Tokenize(line, actual);
                expected.Clear();
                string text = document.GetLine(line);
                state = grammar.Tokenize(text, state, expected);
                for (int i = 0; i < text.Length; i++)
                    Assert.AreEqual(expected.KindAt(i), actual.KindAt(i), $"Line {line}, column {i}");
            }
        }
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
        Assert.AreEqual("ssss", Kinds(SyntaxLanguage.Markdown, "```yml\nx: |\n  #a\n```", 2));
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
        Assert.AreSame(SyntaxLanguage.Yaml, SyntaxLanguage.FromFileName("settings.yaml"));
        Assert.AreSame(SyntaxLanguage.Yaml, SyntaxLanguage.FromFileName("config.YML"));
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
