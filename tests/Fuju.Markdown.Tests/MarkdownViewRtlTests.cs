using Fuju.Testing;
using static Fuju.UI;

namespace Fuju.Markdown.Tests;

[TestClass]
public sealed class MarkdownViewRtlTests
{
    [TestMethod]
    public void TableColumnAlignmentsMirrorStartAndEndBetweenDirections()
    {
        const string AlignedTable = """
            | LeftColHeader | CenterColHeader | RightColHeader |
            |:---|:---:|---:|
            | S | C | E |
            """;

        using var ui = UITest.Mount(() => Column(MarkdownUI.Markdown(AlignedTable)).Width(500));

        Rect hStartLtr = ui.FindByText("LeftColHeader").BoundsInWindow;
        Rect cStartLtr = ui.FindByText("S").BoundsInWindow;
        Rect hCenterLtr = ui.FindByText("CenterColHeader").BoundsInWindow;
        Rect cCenterLtr = ui.FindByText("C").BoundsInWindow;
        Rect hEndLtr = ui.FindByText("RightColHeader").BoundsInWindow;
        Rect cEndLtr = ui.FindByText("E").BoundsInWindow;

        Assert.AreEqual(hStartLtr.X, cStartLtr.X, 1f, "LTR start-aligned cell sits at column start (left)");
        Assert.AreEqual(hEndLtr.Right, cEndLtr.Right, 1f, "LTR end-aligned cell sits at column end (right)");
        float ltrCenterDelta = MathF.Abs((cCenterLtr.X + (cCenterLtr.Width / 2)) - (hCenterLtr.X + (hCenterLtr.Width / 2)));
        Assert.IsLessThan(1.5f, ltrCenterDelta, "LTR center-aligned cell stays centered");

        ui.Host.Direction = LayoutDirection.RightToLeft;
        ui.RunUntilIdle();

        Rect hStartRtl = ui.FindByText("LeftColHeader").BoundsInWindow;
        Rect cStartRtl = ui.FindByText("S").BoundsInWindow;
        Rect hCenterRtl = ui.FindByText("CenterColHeader").BoundsInWindow;
        Rect cCenterRtl = ui.FindByText("C").BoundsInWindow;
        Rect hEndRtl = ui.FindByText("RightColHeader").BoundsInWindow;
        Rect cEndRtl = ui.FindByText("E").BoundsInWindow;

        Assert.IsGreaterThan(hCenterRtl.X, hStartRtl.X);
        Assert.IsGreaterThan(hEndRtl.X, hCenterRtl.X);
        Assert.AreEqual(hStartRtl.Right, cStartRtl.Right, 1f, "RTL start-aligned cell sits at column start (right)");
        Assert.AreEqual(hEndRtl.X, cEndRtl.X, 1f, "RTL end-aligned cell sits at column end (left)");
        float rtlCenterDelta = MathF.Abs((cCenterRtl.X + (cCenterRtl.Width / 2)) - (hCenterRtl.X + (hCenterRtl.Width / 2)));
        Assert.IsLessThan(1.5f, rtlCenterDelta, "RTL center-aligned cell stays centered");
    }
}
