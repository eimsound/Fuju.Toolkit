using Fuju.Typography;

namespace Fuju.RichText.Tests;

/// <summary>The document: edits, formats that follow them, mixed state and undo.</summary>
[TestClass]
public sealed class DocumentTests
{
    [TestMethod]
    public void TextEditsKeepParagraphsAndLineBreaks()
    {
        var document = new RichTextDocument("one\ntwo");
        Assert.AreEqual(2, document.ParagraphCount);
        document.Insert(3, "!");
        document.Replace(5, 6, "T");
        Assert.AreEqual("one!\nTwo", document.Text);
        document.Insert(0, "a\u2028b");
        Assert.AreEqual(2, document.ParagraphCount, "a line break stays within its paragraph");
        Assert.AreEqual("a\u2028bone!", document.GetText(0, document.GetParagraphLength(0)));
    }

    [TestMethod]
    public void FormatsFollowEdits()
    {
        var document = new RichTextDocument("hello world");
        document.ApplyCharacterFormat(0, 5, CharacterProperties.Bold, FormatEffect.On);
        document.Insert(8, "xx");
        Assert.IsTrue(document.GetFormatAt(1).Bold);
        Assert.IsFalse(document.GetFormatAt(8).Bold);
        Assert.AreEqual("hello woxxrld", document.Text);
        document.Replace(0, 2, "");
        Assert.IsTrue(document.GetFormatAt(0).Bold);
        Assert.IsTrue(document.GetFormatAt(2).Bold);
        Assert.IsFalse(document.GetFormatAt(3).Bold);
        Assert.AreEqual("llo woxxrld", document.Text);
    }

    [TestMethod]
    public void TypingInsideABoldRunIsBoldAndAfterItIsNot()
    {
        var document = new RichTextDocument("abcdef");
        document.ApplyCharacterFormat(1, 4, CharacterProperties.Bold, FormatEffect.On);
        Assert.IsTrue(document.TypingFormatAt(2).Bold);
        document.Insert(2, "X");
        Assert.IsTrue(document.GetFormatAt(2).Bold);
    }

    [TestMethod]
    public void MixedStateMarksPropertiesThatDifferAcrossTheSelection()
    {
        var document = new RichTextDocument("bold plain");
        document.ApplyCharacterFormat(0, 4, CharacterProperties.Bold, FormatEffect.On);
        CharacterFormatState all = document.GetCharacterFormatState(0, 10);
        Assert.AreEqual(FormatEffect.Undefined, all.Bold);
        Assert.AreEqual(FormatEffect.Off, all.Italic);
        Assert.AreEqual(FormatEffect.On, document.GetCharacterFormatState(0, 4).Bold);
        document.ApplyCharacterFormat(0, 10, CharacterProperties.Bold, FormatEffect.Toggle);
        Assert.AreEqual(FormatEffect.On, document.GetCharacterFormatState(0, 10).Bold, "toggling a mixed range turns it on");
        document.ApplyCharacterFormat(0, 10, CharacterProperties.Bold, FormatEffect.Toggle);
        Assert.AreEqual(FormatEffect.Off, document.GetCharacterFormatState(0, 10).Bold);
    }

    [TestMethod]
    public void ParagraphFormatsApplyToTheParagraphsTouched()
    {
        var document = new RichTextDocument("a\nb\nc");
        document.FormatParagraphs(2, 4, f => f with { Alignment = ParagraphAlignment.Center });
        Assert.AreEqual(ParagraphAlignment.Start, document.GetParagraphFormat(0).Alignment);
        Assert.AreEqual(ParagraphAlignment.Center, document.GetParagraphFormat(1).Alignment);
        Assert.AreEqual(ParagraphAlignment.Center, document.GetParagraphFormat(2).Alignment);
        ParagraphFormatState state = document.GetParagraphFormatState(0, 5);
        Assert.AreNotEqual(0, (int)(state.Mixed & ParagraphProperties.Alignment));
    }

    [TestMethod]
    public void UndoAndRedoRestoreTextAndFormatsAndGroupTyping()
    {
        var document = new RichTextDocument("abc");
        document.ApplyCharacterFormat(0, 3, CharacterProperties.Italic, FormatEffect.On);
        Assert.IsTrue(document.CanUndo);
        Assert.IsTrue(document.Undo());
        Assert.IsFalse(document.GetFormatAt(1).Italic);
        Assert.IsTrue(document.Redo());
        Assert.IsTrue(document.GetFormatAt(1).Italic);

        document.Replace(3, 3, "d");
        Assert.AreEqual("abcd", document.Text);
        document.Undo();
        Assert.AreEqual("abc", document.Text);
    }

    [TestMethod]
    public void LoadingAFragmentKeepsItsFormatsAndClearsTheHistory()
    {
        var document = new RichTextDocument();
        var builder = new RichTextBuilder();
        builder.AppendText("bold", CharacterFormat.Default with { Bold = true });
        builder.AppendText(" plain", CharacterFormat.Default);
        document.Load(builder.ToFragment());
        Assert.IsTrue(document.GetFormatAt(1).Bold);
        Assert.IsFalse(document.GetFormatAt(7).Bold);
        Assert.IsFalse(document.CanUndo, "loading clears the history");
    }

    private static CharacterFormat Bold(CharacterFormat format) => format with { Bold = true };

    [TestMethod]
    public void ACancelledCompositionLeavesAFullHistoryAndAnOpenGroupAsTheyWere()
    {
        var document = new RichTextDocument("ab");
        for (int i = 0; i < 1000; i++) // As many steps as the history holds.
            document.Insert(document.Length, "x");
        document.BeginComposition(0, new TextPosition(2));
        document.Compose("ni", CharacterFormat.Default);
        document.CancelComposition();
        int steps = 0;
        while (document.Undo())
            steps++;
        Assert.AreEqual(1000, steps);
        Assert.AreEqual("ab", document.Text);

        document.BeginUndoGroup();
        document.BeginComposition(0, new TextPosition(1));
        document.Compose("ni", CharacterFormat.Default);
        document.CancelComposition();
        document.EndUndoGroup();
        Assert.IsFalse(document.CanUndo);
        Assert.IsTrue(document.CanRedo);
    }

    [TestMethod]
    public void FormatsChangedDuringACompositionUndoAtTheOffsetsOfTheTextWithoutIt()
    {
        var document = new RichTextDocument("ab\ncd\nef");
        document.BeginComposition(1, new TextPosition(4)); // Over "b\nc".
        document.Compose("nihao", CharacterFormat.Default);
        Assert.AreEqual("anihaod\nef", document.Text);
        int calls = 0;
        document.FormatCharacters(9, 10, f => ++calls == 1 ? Bold(f) : f); // The "f", after it.
        Assert.AreEqual(1, calls, "the history keeps the result of formatting the run");
        document.FormatCharacters(0, 3, f => f with { Italic = true }); // From before it into it.
        document.FormatParagraphs(0, 8, f => f with { Alignment = ParagraphAlignment.Center }); // Both paragraphs shown.
        document.CancelComposition();
        document.Verify();
        Assert.AreEqual("ab\ncd\nef", document.Text);
        Assert.IsTrue(document.GetFormatAt(7).Bold);
        Assert.IsFalse(document.GetFormatAt(6).Bold);
        Assert.IsTrue(document.GetFormatAt(0).Italic && document.GetFormatAt(3).Italic, "what it covered takes the change too");
        Assert.IsFalse(document.GetFormatAt(4).Italic);
        for (int p = 0; p < 3; p++)
            Assert.AreEqual(ParagraphAlignment.Center, document.GetParagraphFormat(p).Alignment);

        Assert.IsTrue(document.Undo());
        for (int p = 0; p < 3; p++)
            Assert.AreEqual(ParagraphAlignment.Start, document.GetParagraphFormat(p).Alignment);
        Assert.IsTrue(document.Undo());
        Assert.IsFalse(document.GetFormatAt(0).Italic || document.GetFormatAt(3).Italic);
        Assert.IsTrue(document.Undo());
        Assert.IsFalse(document.GetFormatAt(7).Bold);
        Assert.IsFalse(document.CanUndo);
        Assert.IsTrue(document.Redo());
        Assert.IsTrue(document.GetFormatAt(7).Bold);
        document.Verify();
    }

    [TestMethod]
    public void UndoAndRedoFromElsewhereTakeACompositionOutFirst()
    {
        var document = new RichTextDocument("abc");
        document.Insert(3, "d");
        document.BeginComposition(1, new TextPosition(2));
        document.Compose("ni", CharacterFormat.Default);
        Assert.IsTrue(document.Undo());
        Assert.AreEqual("abc", document.Text);
        Assert.IsNull(document.Composition);
        document.BeginComposition(0, new TextPosition(0));
        document.Compose("ni", CharacterFormat.Default);
        Assert.IsTrue(document.Redo());
        Assert.AreEqual("abcd", document.Text);
        document.Verify();
    }
}
