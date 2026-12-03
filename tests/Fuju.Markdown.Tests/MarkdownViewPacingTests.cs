using Fuju.Platform;
using Fuju.Testing;

namespace Fuju.Markdown.Tests;

[TestClass]
public sealed class MarkdownViewPacingTests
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
}
