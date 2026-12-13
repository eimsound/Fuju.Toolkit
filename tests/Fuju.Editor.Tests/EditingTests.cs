using Fuju.Platform;

namespace Fuju.Editor.Tests;

/// <summary>The editing model without a view: commands, pairs, indentation, line operations, carets, find and replace.</summary>
[TestClass]
public sealed class EditingTests
{
    /// <summary>A model of a text where <c>|</c> marks the caret (removed from the text).</summary>
    private static EditorModel Model(string text, SyntaxLanguage? language = null)
    {
        int caret = text.IndexOf('|');
        var model = new EditorModel(new CodeDocument(text.Replace("|", "", StringComparison.Ordinal)));
        model.Language = language ?? SyntaxLanguage.CSharp;
        if (caret >= 0)
            model.SetSelection(caret, caret);
        return model;
    }

    /// <summary>The text with <c>|</c> at each caret, or <c>[</c> and <c>]</c> around each selection.</summary>
    private static string Show(EditorModel model)
    {
        string text = model.Document.Text;
        var marks = new List<(int At, char Mark)>();
        foreach (EditorSelection s in model.Selections)
        {
            if (s.IsEmpty)
                marks.Add((s.Caret, '|'));
            else
            {
                marks.Add((s.Start, '['));
                marks.Add((s.End, ']'));
            }
        }

        foreach ((int at, char mark) in marks.OrderByDescending(m => m.At))
            text = text.Insert(at, mark.ToString());
        return text;
    }

    [TestMethod]
    public void BracketsAndQuotesArePairedTypedOverAndDeletedTogether()
    {
        EditorModel model = Model("f|");
        model.Type("(");
        Assert.AreEqual("f(|)", Show(model));
        model.Type("\"");
        Assert.AreEqual("f(\"|\")", Show(model));
        model.Type("a");
        model.Type("\"");
        Assert.AreEqual("f(\"a\"|)", Show(model));
        model.Type(")");
        Assert.AreEqual("f(\"a\")|", Show(model));

        model = Model("x = |;");
        model.Type("[");
        Assert.AreEqual("x = [|];", Show(model));
        model.Execute(TextCommand.DeleteBackward, false);
        Assert.AreEqual("x = |;", Show(model));

        // Not before a word, nor a quote after a letter.
        model = Model("|word");
        model.Type("(");
        Assert.AreEqual("(|word", Show(model));
        model = Model("don|");
        model.Type("'");
        Assert.AreEqual("don'|", Show(model));
    }

    [TestMethod]
    public void CharacterStepsAndDeletionTakeWholeGraphemeClustersAndLineBreaks()
    {
        // An accented letter of two code points, a flag of two regional indicators, a family of joined emoji.
        const string Text = "e\u0301\U0001F1EF\U0001F1F5\U0001F468\u200D\U0001F469\u200D\U0001F467\nx";
        EditorModel model = Model("|" + Text);
        int[] stops = [2, 6, 14, 15, 16];
        foreach (int stop in stops)
        {
            model.Execute(TextCommand.MoveRight, false);
            Assert.AreEqual(EditorSelection.At(stop), model.Primary);
        }

        model.SetSelection(14, 14);
        Assert.IsTrue(model.Execute(TextCommand.DeleteBackward, false));
        Assert.AreEqual("e\u0301\U0001F1EF\U0001F1F5\nx", model.Document.Text);
    }

    [TestMethod]
    public void TypingAnOpeningCharacterWrapsTheSelection()
    {
        EditorModel model = Model("call x here");
        model.SetSelection(5, 6);
        model.Type("(");
        Assert.AreEqual("call ([x]) here", Show(model));
    }

    [TestMethod]
    public void EnterKeepsTheIndentationAndOpensBraces()
    {
        EditorModel model = Model("    if (x) {|}");
        model.NewLine();
        Assert.AreEqual("    if (x) {\n        |\n    }", Show(model));
        model.Type("y();");
        model.NewLine();
        Assert.AreEqual("    if (x) {\n        y();\n        |\n    }", Show(model));
        model.Type("}");
        Assert.AreEqual("    if (x) {\n        y();\n    }|\n    }", Show(model));
    }

    [TestMethod]
    public void TabIndentsAndShiftTabOutdents()
    {
        EditorModel model = Model("ab|");
        model.Indent();
        Assert.AreEqual("ab  |", Show(model));

        model = Model("one\ntwo\nthree");
        model.SetSelection(0, 7);
        model.Indent();
        Assert.AreEqual("[    one\n    two]\nthree", Show(model));
        model.Outdent();
        Assert.AreEqual("[one\ntwo]\nthree", Show(model));

        model = Model("x|");
        model.InsertSpaces = false;
        model.Indent();
        Assert.AreEqual("x\t|", Show(model));
    }

    [TestMethod]
    public void BackspaceInIndentationGoesToTheTabStop()
    {
        EditorModel model = Model("      |x");
        model.Execute(TextCommand.DeleteBackward, false);
        Assert.AreEqual("    |x", Show(model));
    }

    [TestMethod]
    public void ToggleCommentUsesLineOrBlockComments()
    {
        EditorModel model = Model("    a();\n    b();");
        model.SetSelection(0, 18);
        model.ToggleComment();
        Assert.AreEqual("    // a();\n    // b();", model.Document.Text);
        model.ToggleComment();
        Assert.AreEqual("    a();\n    b();", model.Document.Text);

        model = Model("p { |color: red; }", SyntaxLanguage.Css);
        model.ToggleComment();
        Assert.AreEqual("/* p { color: red; } */", model.Document.Text);
        model.ToggleComment();
        Assert.AreEqual("p { color: red; }", model.Document.Text);
    }

    [TestMethod]
    public void LinesAreDuplicatedAndMoved()
    {
        EditorModel model = Model("one\ntw|o\nthree");
        model.DuplicateLines(down: true);
        Assert.AreEqual("one\ntwo\ntw|o\nthree", Show(model));
        model.MoveLines(down: false);
        Assert.AreEqual("one\ntw|o\ntwo\nthree", Show(model));
        model.MoveLines(down: false);
        Assert.AreEqual("tw|o\none\ntwo\nthree", Show(model));
        Assert.IsFalse(model.MoveLines(down: false));
        model.Undo();
        Assert.AreEqual("one\ntw|o\ntwo\nthree", Show(model));
    }

    [TestMethod]
    public void SeveralCaretsTypeTogetherAndUndoAsOne()
    {
        EditorModel model = Model("a\nb\nc");
        model.SetSelections([EditorSelection.At(1), EditorSelection.At(3), EditorSelection.At(5)], 0);
        model.Type("x");
        model.Type("y");
        Assert.AreEqual("axy|\nbxy|\ncxy|", Show(model));
        model.Execute(TextCommand.DeleteBackward, false);
        Assert.AreEqual("ax|\nbx|\ncx|", Show(model));
        model.Undo();
        Assert.AreEqual("axy|\nbxy|\ncxy|", Show(model));
        model.Undo();
        Assert.AreEqual("a|\nb|\nc|", Show(model));
        Assert.IsTrue(model.CollapseToPrimary());
        Assert.AreEqual(1, model.Selections.Count);
    }

    [TestMethod]
    public void NextOccurrenceAddsSelections()
    {
        EditorModel model = Model("foo bar fo|o baz foo");
        model.AddNextOccurrence();
        Assert.AreEqual("foo bar [foo] baz foo", Show(model));
        model.AddNextOccurrence();
        Assert.AreEqual("foo bar [foo] baz [foo]", Show(model));
        model.AddNextOccurrence();
        Assert.AreEqual("[foo] bar [foo] baz [foo]", Show(model));
        model.Type("x");
        Assert.AreEqual("x| bar x| baz x|", Show(model));
    }

    [TestMethod]
    public void PasteSpreadsLinesOverCaretsAndCopyTakesWholeLines()
    {
        EditorModel model = Model("a\nb");
        model.SetSelections([EditorSelection.At(1), EditorSelection.At(3)], 0);
        model.Paste("1\n2");
        Assert.AreEqual("a1|\nb2|", Show(model));

        model = Model("one\ntw|o");
        Assert.AreEqual("two\n", model.CopyText());
        model.Paste("two\n");
        Assert.AreEqual("one\ntwo\ntw|o", Show(model));
        Assert.AreEqual("two\n", model.Cut());
        Assert.AreEqual("one\ntwo|", Show(model));
    }

    [TestMethod]
    public void WordAndLineMovesFollowCodeEditors()
    {
        EditorModel model = Model("|    foo.bar(baz)");
        model.Execute(TextCommand.MoveWordRight, false);
        Assert.AreEqual("    |foo.bar(baz)", Show(model));
        model.Execute(TextCommand.MoveWordRight, false);
        Assert.AreEqual("    foo|.bar(baz)", Show(model));
        model.Execute(TextCommand.MoveWordEndRight, true);
        Assert.AreEqual("    foo[.]bar(baz)", Show(model));
        model.Execute(TextCommand.MoveLineEnd, false);
        model.Execute(TextCommand.MoveLineStart, false);
        Assert.AreEqual("    |foo.bar(baz)", Show(model));
        model.Execute(TextCommand.MoveLineStart, false);
        Assert.AreEqual("|    foo.bar(baz)", Show(model));
        model.Execute(TextCommand.DeleteWordForward, false);
        Assert.AreEqual("|.bar(baz)", Show(model));
        model.Execute(TextCommand.MoveDocumentEnd, false);
        model.Execute(TextCommand.DeleteWordBackward, false);
        Assert.AreEqual(".bar(baz|", Show(model));
    }

    [TestMethod]
    public void UpAndDownKeepTheColumn()
    {
        EditorModel model = Model("long line|\nab\nanother line");
        model.Execute(TextCommand.MoveDown, false);
        Assert.AreEqual("long line\nab|\nanother line", Show(model));
        model.Execute(TextCommand.MoveDown, false);
        Assert.AreEqual("long line\nab\nanother l|ine", Show(model));
        model.Execute(TextCommand.MoveUp, true);
        Assert.AreEqual("long line\nab[\nanother l]ine", Show(model));
    }

    [TestMethod]
    public void TheMatchingBracketIsFoundOutsideStringsAndComments()
    {
        EditorModel model = Model("f(a, \")\", /* ) */ g(b))|");
        Assert.IsTrue(model.FindMatchingBracket(model.Primary.Caret, out int bracket, out int match));
        Assert.AreEqual(model.Document.Length - 1, bracket);
        Assert.AreEqual(1, match);
        model = Model("|x");
        Assert.IsFalse(model.FindMatchingBracket(0, out _, out _));
    }

    [TestMethod]
    public void CompositionIsShownThenReplacedByTheCommittedText()
    {
        EditorModel model = Model("ab|");
        model.StartComposition();
        model.UpdateComposition("ni", 2, 0);
        Assert.AreEqual("abni|", Show(model));
        Assert.IsFalse(model.Document.CanUndo);
        model.UpdateComposition("你", 1, 0);
        Assert.AreEqual("ab你|", Show(model));
        model.Type("你好");
        model.EndComposition();
        Assert.AreEqual("ab你好|", Show(model));
        model.Undo();
        Assert.AreEqual("ab|", Show(model));

        model.StartComposition();
        model.UpdateComposition("x", 1, 0);
        model.EndComposition();
        Assert.AreEqual("ab|", Show(model));
    }

    [TestMethod]
    public void FindHonoursCaseWholeWordsAndRegularExpressions()
    {
        EditorModel model = Model("Foo foo food\nfoo_bar foo");
        var find = new FindModel(model) { Query = "foo" };
        Assert.AreEqual(5, find.Count);
        find.MatchCase = true;
        Assert.AreEqual(4, find.Count);
        find.WholeWord = true;
        Assert.AreEqual(2, find.Count);
        find.WholeWord = false;
        find.MatchCase = false;
        find.UseRegex = true;
        find.Query = "foo(d|_)";
        Assert.AreEqual(2, find.Count);
        find.Query = "(";
        Assert.IsTrue(find.IsInvalid);
        Assert.AreEqual(0, find.Count);
    }

    [TestMethod]
    public void ReplaceAllIsOneStep()
    {
        EditorModel model = Model("a1 b22 c333");
        var find = new FindModel(model) { Query = @"(\w)(\d+)", UseRegex = true, Replacement = "$2$1" };
        Assert.AreEqual(3, find.ReplaceAll());
        Assert.AreEqual("1a 22b 333c", model.Document.Text);
        model.Undo();
        Assert.AreEqual("a1 b22 c333", model.Document.Text);

        find.UseRegex = false;
        find.Query = "b22";
        find.Replacement = "B";
        Assert.IsTrue(find.Next());
        Assert.AreEqual(new EditorSelection(3, 6), model.Primary);
        find.ReplaceCurrent();
        Assert.AreEqual("a1 B c333", model.Document.Text);
    }

    [TestMethod]
    public void ReadOnlyRefusesEdits()
    {
        EditorModel model = Model("abc|");
        model.IsReadOnly = true;
        Assert.IsFalse(model.Type("x"));
        Assert.IsFalse(model.Execute(TextCommand.DeleteBackward, false));
        Assert.IsFalse(model.NewLine());
        Assert.IsTrue(model.Execute(TextCommand.MoveLeft, false));
        Assert.AreEqual("ab|c", Show(model));
    }
}
