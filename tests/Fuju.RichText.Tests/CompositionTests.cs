using Fuju.Graphics;
using Fuju.Input;
using Fuju.Platform;
using Fuju.Testing;
using Fuju.Typography;
using static Fuju.RichText.RichTextUI;

namespace Fuju.RichText.Tests;

/// <summary>What an input method composes shows in its own editor; the document holds accepted text alone.</summary>
[TestClass]
[DoNotParallelize]
public sealed class CompositionTests
{
    private static void Run(RichTextDocument document, Action<UITest, RichTextNode> script)
    {
        RichTextNode? editor = null;
        TestApp.Run(() => editor = RichEditBox(document), ui =>
        {
            ui.Focus(editor!);
            script(ui, editor!);
        });
    }

    private static RichTextDocument Around(string before, InlineObject obj, string after)
    {
        var document = new RichTextDocument();
        document.Load(new RichTextBuilder()
            .AppendText(before, CharacterFormat.Default)
            .AppendObject(obj, CharacterFormat.Default)
            .AppendText(after, CharacterFormat.Default)
            .ToFragment());
        return document;
    }

    private static string Shown(RichTextNode editor) => ((ITextInputTarget)editor).ReadText(0, int.MaxValue);

    private static void Compose(UITest ui, string text)
    {
        ui.Window.CompositionStart();
        ui.Window.CompositionUpdate(text, text.Length, 0);
        ui.RunUntilIdle();
    }

    private static void Accept(UITest ui, string text)
    {
        ui.Window.Type(text);
        ui.Window.CompositionEnd();
        ui.RunUntilIdle();
    }

    [TestMethod]
    public void AnEditElsewhereMovesTheCompositionWithTheText()
    {
        var document = new RichTextDocument("local");
        Run(document, (ui, editor) =>
        {
            editor.Select(5, 5);
            Compose(ui, "ni");
            document.Insert(0, "REMOTE ");
            Assert.AreEqual("REMOTE localni", Shown(editor));
            document.Insert(0, "1\n2\n");
            document.Insert(document.Length, "\nend");
            ui.Window.CompositionUpdate("ni hao", 6, 0);
            ui.RunUntilIdle();
            Assert.AreEqual("1\n2\nREMOTE localni hao\nend", Shown(editor));
            Assert.AreEqual("1\n2\nREMOTE local\nend", document.Text);
            document.Replace(0, 4, RichTextFragment.FromText(""));
            ui.RunUntilIdle();
            Accept(ui, "你好");
            Assert.AreEqual("REMOTE local你好\nend", document.Text);
            Assert.AreEqual((14, 14), (editor.Anchor, editor.Caret.Index));
            document.Verify();
        });
    }

    [TestMethod]
    public void TheDocumentItsReadersAndOtherEditorsSeeAcceptedTextAlone()
    {
        var document = new RichTextDocument("ab\ncd");
        RichTextNode? editor = null, other = null;
        TestApp.Run(() => UI.Column((editor = RichEditBox(document)).Height(200), (other = RichEditBox(document)).Height(200)), ui =>
        {
            int changes = 0;
            document.DocumentChanged += _ => changes++;
            ui.Focus(editor!);
            editor!.Select(1, 4); // Over the paragraph break.
            Compose(ui, "ni");
            Assert.AreEqual("anid", Shown(editor));
            Assert.AreEqual("ab\ncd", Shown(other!));
            Assert.AreEqual("ab\ncd", document.Text);
            Assert.AreEqual((1, 4), (editor.Anchor, editor.Caret.Index), "The document's text to be replaced.");
            Assert.AreEqual(1, editor.Layout.ParagraphCount);
            TextInputContent content = ((ITextInputTarget)editor).Content;
            Assert.AreEqual((4, 3, 3, 1, 2), (content.Length, content.Anchor, content.Caret, content.CompositionStart, content.CompositionLength));
            Assert.AreEqual(0, changes);
            Accept(ui, "你");
            Assert.AreEqual(1, changes);
            Assert.AreEqual("a你d", document.Text);
            Assert.IsTrue(editor.Undo());
            Assert.AreEqual("ab\ncd", document.Text);
            Assert.AreEqual((1, 4), (editor.Anchor, editor.Caret.Index));
            Assert.IsFalse(document.CanUndo);
        });
    }

    [TestMethod]
    public void AnUndoElsewhereGoesOnAndAChangeOfTheTextToReplaceEndsTheComposition()
    {
        var document = new RichTextDocument("one two");
        document.Insert(0, "zero ");
        Run(document, (ui, editor) =>
        {
            editor.Select(9, 12); // "two"
            Compose(ui, "er");
            Assert.IsTrue(document.Undo());
            Assert.AreEqual("one two", document.Text);
            Assert.AreEqual("one er", Shown(editor));
            document.Insert(4, "x "); // Where the replaced text starts: before it.
            Assert.AreEqual("one x er", Shown(editor));
            document.Replace(7, 8, RichTextFragment.FromText("W"));
            ui.RunUntilIdle();
            Assert.AreEqual("one x tWo", Shown(editor));
            Assert.AreEqual(-1, ((ITextInputTarget)editor).Content.CompositionStart);
            ui.Window.CompositionEnd();
            Assert.AreEqual("one x tWo", document.Text);

            Compose(ui, "er");
            document.Load(RichTextFragment.FromText("new"));
            ui.Window.CompositionEnd();
            Assert.AreEqual("new", Shown(editor));
            Assert.AreEqual("new", document.Text);
            Assert.IsFalse(document.CanUndo);
        });
    }

    [TestMethod]
    public void ACancelledCompositionLeavesTheObjectsTheSelectionAndTheHistory()
    {
        var image = new InlineImage("pic.png", "pic", new Size(40, 30));
        RichTextDocument document = Around("a", image, "b");
        document.Insert(3, "c");
        Assert.IsTrue(document.Undo());
        Run(document, (ui, editor) =>
        {
            editor.Select(3, 1); // Backwards.
            Compose(ui, "ni");
            Assert.AreEqual("ani", Shown(editor));
            Assert.AreEqual("a\uFFFCb", document.Text);
            ui.Window.CompositionEnd();
            ui.RunUntilIdle();
            Assert.AreEqual("a\uFFFCb", Shown(editor));
            Assert.AreSame(image, document.GetFormatAt(1).Object);
            Assert.AreEqual((3, 1), (editor.Anchor, editor.Caret.Index));
            Assert.IsFalse(document.CanUndo, "nothing was edited");
            Assert.IsTrue(document.Redo(), "what was undone before can still be redone");
            Assert.AreEqual("a\uFFFCbc", document.Text);
        });
    }

    [TestMethod]
    public void AcceptedTextReplacesAnObjectInOneStepAndTheObjectsOwnTextKeepsIt()
    {
        var image = new InlineImage("pic.png", "pic", new Size(40, 30));
        RichTextDocument document = Around("a", image, "b");
        Run(document, (ui, editor) =>
        {
            editor.Select(1, 3);
            Compose(ui, "\uFFFCb");
            Accept(ui, "\uFFFCb");
            Assert.AreSame(image, document.GetFormatAt(1).Object);
            Assert.AreEqual((3, 3), (editor.Anchor, editor.Caret.Index));
            Assert.IsFalse(document.CanUndo);

            editor.Select(1, 2);
            Compose(ui, "ni");
            Accept(ui, "你");
            Assert.AreEqual("a你b", document.Text);
            Assert.AreEqual(2, editor.Caret.Index);
            Assert.IsTrue(editor.Undo());
            Assert.AreEqual("a\uFFFCb", document.Text);
            Assert.AreSame(image, document.GetFormatAt(1).Object);
            Assert.IsFalse(document.CanUndo);
        });
    }

    [TestMethod]
    public void FormatsChangedElsewhereShowAroundTheCompositionWhichKeepsItsOwn()
    {
        var document = new RichTextDocument("ab\ncd\nef");
        Run(document, (ui, editor) =>
        {
            editor.Select(1, 4);
            Compose(ui, "ni");
            document.FormatCharacters(6, 7, f => f with { Bold = true });
            document.FormatParagraphs(0, 8, f => f with { Alignment = ParagraphAlignment.Center });
            ui.RunUntilIdle();
            Assert.AreEqual("anid\nef", Shown(editor));
            Assert.IsTrue(document.GetFormatAt(6).Bold);
            ui.Window.CompositionEnd();
            Assert.AreEqual("ab\ncd\nef", Shown(editor));

            editor.Select(2, 2);
            editor.ApplyCharacterFormat(CharacterProperties.Italic, FormatEffect.On);
            Compose(ui, "ni");
            Accept(ui, "你");
            Assert.IsTrue(document.GetFormatAt(2).Italic, "The format given at the caret goes through composing.");
            Assert.IsFalse(document.GetFormatAt(1).Italic);
            document.Verify();
        });
    }

    [TestMethod]
    public void AnEditThatIsNotTheInputMethodsKeepsWhatWasComposed()
    {
        var document = new RichTextDocument("ab");
        Run(document, (ui, editor) =>
        {
            editor.Select(1, 1);
            Compose(ui, "ni");
            ((ITextInputTarget)editor).ReplaceText(3, 1, "c"); // In the text shown: "b".
            Assert.AreEqual("anic", document.Text);
            editor.Select(1, 1);
            Compose(ui, "X");
            editor.Select(4, 4); // The document's end, which what was composed moves.
            Assert.AreEqual("aXnic", document.Text);
            Assert.AreEqual((5, 5), (editor.Anchor, editor.Caret.Index));
        });
    }

    [TestMethod]
    public void TheInputMethodIsToldWhereEachLineOfTheTextShownIs()
    {
        var document = new RichTextDocument("abcd\nef");
        Run(document, (ui, editor) =>
        {
            ITextInputTarget target = editor;
            editor.Select(1, 1);
            Compose(ui, "ni");
            Assert.AreEqual(target.TextBounds(3, 0).X, target.CaretBounds.X, 0.01f);
            Span<Rect> lines = stackalloc Rect[4];
            Assert.AreEqual(2, target.TextBounds(1, 7, lines)); // "nibcd", the break and "e".
            Assert.IsGreaterThanOrEqualTo(35f, lines[0].Width);
            Assert.AreEqual(7, lines[1].Width, 0.01f);
            Assert.IsLessThanOrEqualTo(lines[1].Y, lines[0].Bottom);
            Assert.AreEqual(1, target.TextBounds(1, 7, lines[..1]));
            Rect third = target.TextBounds(3, 1);
            Assert.AreEqual(3, target.HitTestText(new Point(third.X + 5, third.Y + 5)));
            Assert.AreEqual(-1, target.HitTestText(new Point(third.X + 200, third.Y + 5)));
        });
    }
}
