using Fuju.Platform;
using Fuju.Testing;

namespace Fuju.Markdown.Tests;

[TestClass]
public sealed class MarkdownViewPacingAndSelectionTests
{
    [TestMethod]
    public void ReduceMotionReleasesSmoothPacedStreamImmediately()
    {
        string burst = " " + new string('z', 200);
        var text = new Signal<string>("Start");
        var options = new TestOptions
        {
            Appearance = new SystemAppearance(IsDark: false, ReducesMotion: true),
        };
        using var ui = UITest.Mount(() =>
            MarkdownUI.Markdown(() => text.Value, () => true)
                .Pacing(MarkdownPacing.Smooth(5, TimeSpan.FromSeconds(30))), options);

        TextNode paragraph = ui.FindByText("Start");
        text.Value += burst;
        ui.RunUntilIdle();
        ui.AdvanceTime(TimeSpan.FromMilliseconds(16));

        Assert.AreEqual("Start" + burst, paragraph.Content, "ReduceMotion releases full stream without throttling");
        Assert.IsFalse(ui.Host.Clock.IsRunning);
    }

    [TestMethod]
    public void SmoothPacingNeverSplitsSurrogatePairsMidStream()
    {
        const string Payload = "X😀😁😂Y";
        var text = new Signal<string>("P");
        using var ui = UITest.Mount(() =>
            MarkdownUI.Markdown(() => text.Value, () => true)
                .Pacing(MarkdownPacing.Smooth(45, TimeSpan.FromSeconds(5))));

        TextNode paragraph = ui.FindByText("P");
        text.Value += Payload;
        ui.RunUntilIdle();

        for (int step = 0; step < 20 && paragraph.Content != "P" + Payload; step++)
        {
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            string shown = paragraph.Content;
            if (shown.Length > 0)
            {
                char last = shown[^1];
                Assert.IsFalse(char.IsHighSurrogate(last), $"step {step} ended with an unpaired high surrogate");
            }
        }

        Assert.AreEqual("P" + Payload, paragraph.Content);
    }

    [TestMethod]
    public void PartialSelectionCopiesOnlyTouchedTopLevelBlocksInHtmlAndMarkdown()
    {
        const string Markdown = """
            FirstExcludedParagraph

            SecondSelectedParagraph

            ThirdSelectedParagraph

            FourthExcludedParagraph
            """;

        using var ui = UITest.Mount(() => MarkdownUI.Markdown(Markdown));

        TextNode start = ui.FindByText("SecondSelectedParagraph");
        TextNode end = ui.FindByText("ThirdSelectedParagraph");
        ui.Drag(start, end);
        ui.PressShortcut('c');

        TestClipboard clipboard = ui.Platform.TestClipboard;
        string html = clipboard.GetFormat("text/html") ?? "";
        string markdown = clipboard.GetFormat("text/markdown") ?? "";

        Assert.Contains("SecondSelectedParagraph", html);
        Assert.Contains("ThirdSelectedParagraph", html);
        Assert.DoesNotContain("FirstExcludedParagraph", html);
        Assert.DoesNotContain("FourthExcludedParagraph", html);

        Assert.Contains("SecondSelectedParagraph", markdown);
        Assert.Contains("ThirdSelectedParagraph", markdown);
        Assert.DoesNotContain("FirstExcludedParagraph", markdown);
        Assert.DoesNotContain("FourthExcludedParagraph", markdown);
    }

    [TestMethod]
    public void ArgumentValidationRejectsInvalidPacingAndNullDelegates()
    {
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MarkdownPacing.Smooth(0));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MarkdownPacing.Smooth(-10));
        Assert.ThrowsExactly<ArgumentOutOfRangeException>(() => MarkdownPacing.Smooth(10, TimeSpan.FromMilliseconds(-1)));

        Assert.ThrowsExactly<ArgumentNullException>(() => MarkdownUI.Markdown((string)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => MarkdownUI.Markdown((Func<string>)null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => MarkdownUI.Markdown(null!, () => false));
        Assert.ThrowsExactly<ArgumentNullException>(() => MarkdownUI.Markdown(() => "", null!));

        MarkdownView view = MarkdownUI.Markdown("ok");
        Assert.ThrowsExactly<ArgumentNullException>(() => view.OnLinkClick(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => view.Reveal(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => view.Pacing(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => view.Images(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => view.OnTaskToggle(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => view.CopyLabel(null!));
        Assert.ThrowsExactly<ArgumentNullException>(() => view.Render<Paragraph>(null!));
    }
}
