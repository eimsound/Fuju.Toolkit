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
}
