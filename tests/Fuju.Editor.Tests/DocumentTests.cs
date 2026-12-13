using System.Text;

namespace Fuju.Editor.Tests;

[TestClass]
public sealed class DocumentTests
{
    [TestMethod]
    public void RopeFollowsRandomEditsAndIndexesLines()
    {
        var random = new Random(7);
        var rope = new Rope();
        var expected = new StringBuilder();
        for (int i = 0; i < 4000; i++)
        {
            if (expected.Length > 0 && random.Next(3) == 0)
            {
                int start = random.Next(expected.Length);
                int length = Math.Min(random.Next(1, 3000), expected.Length - start);
                rope.Delete(start, length);
                expected.Remove(start, length);
            }
            else
            {
                int at = random.Next(expected.Length + 1);
                string text = RandomText(random, random.Next(1, 2500));
                rope.Insert(at, text);
                expected.Insert(at, text);
            }
        }

        string all = expected.ToString();
        Assert.AreEqual(all, rope.ToString());
        Assert.AreEqual(all.Count(c => c == '\n') + 1, rope.LineCount);
        int line = 0;
        for (int offset = 0; offset <= all.Length; offset += 97)
        {
            int expectedLine = all.AsSpan(0, offset).Count('\n');
            Assert.AreEqual(expectedLine, rope.LineOf(offset));
            int lineStart = all.LastIndexOf('\n', Math.Max(0, offset - 1)) + 1;
            if (offset == 0 || all[offset - 1] == '\n')
                lineStart = offset;
            Assert.AreEqual(lineStart, rope.LineStart(expectedLine));
            line = expectedLine;
        }

        Assert.IsTrue(line > 0);
    }

    private static string RandomText(Random random, int length)
    {
        var chars = new char[length];
        for (int i = 0; i < length; i++)
            chars[i] = random.Next(40) == 0 ? '\n' : (char)('a' + random.Next(26));
        return new string(chars);
    }

    [TestMethod]
    public void LineBreaksAreNormalised()
    {
        var document = new CodeDocument("a\r\nb\rc\n");
        Assert.AreEqual("a\nb\nc\n", document.Text);
        Assert.AreEqual(4, document.LineCount);
        Assert.AreEqual("b", document.GetLine(1));
    }

    [TestMethod]
    public void ReplaceRaisesAChangeAndUndoes()
    {
        var document = new CodeDocument("one\ntwo\nthree");
        var changes = new List<DocumentChange>();
        document.TextChanged += changes.Add;
        document.Replace(4, 7, "2\n2");
        Assert.AreEqual("one\n2\n2\nthree", document.Text);
        Assert.AreEqual(1, changes.Count);
        Assert.AreEqual(new DocumentChange(4, 3, 3, 1, 0, 1, false, false), changes[0]);
        Assert.IsTrue(document.CanUndo);
        Assert.IsTrue(document.Undo());
        Assert.AreEqual("one\ntwo\nthree", document.Text);
        Assert.IsTrue(document.Redo());
        Assert.AreEqual("one\n2\n2\nthree", document.Text);
    }

    [TestMethod]
    public void TypingGroupsByWordAndBackspacesGroupTogether()
    {
        var model = new EditorModel(new CodeDocument());
        foreach (char c in "hello world")
            model.Type(c.ToString());
        Assert.AreEqual("hello world", model.Document.Text);
        model.Undo();
        Assert.AreEqual("hello", model.Document.Text);
        model.Undo();
        Assert.AreEqual("", model.Document.Text);
        model.Redo();
        model.Redo();
        Assert.AreEqual("hello world", model.Document.Text);
        model.Execute(Fuju.Platform.TextCommand.DeleteBackward, false);
        model.Execute(Fuju.Platform.TextCommand.DeleteBackward, false);
        model.Execute(Fuju.Platform.TextCommand.DeleteBackward, false);
        Assert.AreEqual("hello wo", model.Document.Text);
        model.Undo();
        Assert.AreEqual("hello world", model.Document.Text);
        Assert.AreEqual(EditorSelection.At(11), model.Primary);
    }

    [TestMethod]
    public void AnotherEditorsChangesMoveTheSelections()
    {
        var document = new CodeDocument("abc def");
        var model = new EditorModel(document);
        model.SetSelection(4, 7);
        document.Insert(0, "xx ");
        Assert.AreEqual(new EditorSelection(7, 10), model.Primary);
        document.Replace(0, 3, "");
        Assert.AreEqual(new EditorSelection(4, 7), model.Primary);
    }

    [TestMethod]
    public void LineStatesStopAtConvergence()
    {
        var builder = new StringBuilder();
        for (int i = 0; i < 2000; i++)
            builder.Append("int x").Append(i).Append(" = ").Append(i).Append("; // comment\n");
        var document = new CodeDocument(builder.ToString());
        var states = new LineStates(document, SyntaxLanguage.CSharp.Grammar);
        document.TextChanged += change => states.OnChanged(change);
        states.StateOf(1999);
        Assert.AreEqual(1999, states.LinesTokenized);

        // A change that leaves the line's end state as it was: the lines after are not tokenized again.
        states.LinesTokenized = 0;
        document.Insert(document.GetLineStart(1000), "x");
        states.StateOf(1999);
        Assert.IsTrue(states.LinesTokenized <= 2, $"{states.LinesTokenized} lines tokenized");

        // Opening a block comment changes every later line's state, as does closing it.
        states.LinesTokenized = 0;
        document.Insert(document.GetLineStart(1000), "/*");
        Assert.AreEqual(1, states.StateOf(1999));
        Assert.AreEqual(999, states.LinesTokenized);
        states.LinesTokenized = 0;
        document.Insert(document.GetLineStart(1001), "*/");
        Assert.AreEqual(0, states.StateOf(1999));
        Assert.AreEqual(998, states.LinesTokenized);
    }
}
