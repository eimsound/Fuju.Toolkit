using Fuju.Testing;
using static Fuju.UI;

namespace Fuju.Markdown.Tests;

[TestClass]
public sealed class MarkdownViewRtlTests
{
    private const string TwoColumnTable = """
        | First | SecondColumn |
        |---|---|
        | 1 | 2 |
        """;

    [TestMethod]
    public void TableColumnsMirrorHorizontallyUnderRightToLeftAndRestoreOnSwitchBack()
    {
        using var ui = UITest.Mount(() => Column(MarkdownUI.Markdown(TwoColumnTable)).Width(400));

        TextNode firstHeader = ui.FindByText("First");
        TextNode secondHeader = ui.FindByText("SecondColumn");
        TextNode firstCell = ui.FindByText("1");
        TextNode secondCell = ui.FindByText("2");

        Assert.IsLessThan(secondHeader.BoundsInWindow.X, firstHeader.BoundsInWindow.X, "LTR places column 0 to the left of column 1");
        Assert.IsLessThan(secondCell.BoundsInWindow.X, firstCell.BoundsInWindow.X);

        ui.Host.Direction = LayoutDirection.RightToLeft;
        ui.RunUntilIdle();

        Assert.IsGreaterThan(secondHeader.BoundsInWindow.X, firstHeader.BoundsInWindow.X, "RTL mirrors column 0 to the right of column 1");
        Assert.IsGreaterThan(secondCell.BoundsInWindow.X, firstCell.BoundsInWindow.X);

        ui.Host.Direction = LayoutDirection.LeftToRight;
        ui.RunUntilIdle();

        Assert.IsLessThan(secondHeader.BoundsInWindow.X, firstHeader.BoundsInWindow.X, "switching back to LTR restores column order");
        Assert.IsLessThan(secondCell.BoundsInWindow.X, firstCell.BoundsInWindow.X);
    }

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

    [TestMethod]
    public void BlockQuoteInsetAndListMarkersMirrorInRightToLeft()
    {
        const string Markdown = """
            Plain

            > Quoted

            - Body
            """;

        using var ui = UITest.Mount(() =>
            Column(MarkdownUI.Markdown(Markdown))
                .Width(320)
                .Direction(LayoutDirection.RightToLeft));

        Rect plainBounds = ui.FindByText("Plain").BoundsInWindow;
        Rect quoteBounds = ui.FindByText("Quoted").BoundsInWindow;
        Rect bulletBounds = ui.FindByText("•").BoundsInWindow;
        Rect itemBounds = ui.FindByText("Body").BoundsInWindow;

        float expectedInset = MarkdownStyles.QuoteBarWidth + MarkdownStyles.CardPadding;
        Assert.AreEqual(expectedInset, plainBounds.Right - quoteBounds.Right, 0.5f, "RTL block quote indents content from the right (start) edge relative to an unquoted paragraph");
        Assert.IsGreaterThan(itemBounds.Right, bulletBounds.X, "RTL list marker sits to the right of the item body");
    }

    [TestMethod]
    public void WideTableScrollsFromStartEdgeInRightToLeft()
    {
        const string WideTable = """
            | FirstWideColumnHeader | SecondWideColumnHeader | ThirdWideColumnHeader | FourthWideColumnHeader |
            |---|---|---|---|
            | value1 | value2 | value3 | value4 |
            """;

        using var ui = UITest.Mount(() =>
            Column(MarkdownUI.Markdown(WideTable))
                .AlignItems(Align.Stretch)
                .Width(220)
                .Direction(LayoutDirection.RightToLeft));

        ScrollViewNode scroll = ui.Find<ScrollViewNode>();
        Rect scrollBounds = scroll.BoundsInWindow;
        Rect firstHeader = ui.FindByText("FirstWideColumnHeader").BoundsInWindow;
        Rect lastHeader = ui.FindByText("FourthWideColumnHeader").BoundsInWindow;

        Assert.IsGreaterThan(0f, scroll.MaxScrollOffset.X, "wide table overflows the narrow viewport horizontally");
        Assert.IsGreaterThan(lastHeader.X, firstHeader.X, "first column is on the right (start) side of the table");
        Assert.IsLessThanOrEqualTo(scrollBounds.Right + 0.5f, firstHeader.Right, "RTL scroll keeps first column inside the right (start) edge");
        Assert.IsGreaterThanOrEqualTo(scrollBounds.Right - firstHeader.Width - MarkdownStyles.CardPadding - 4f, firstHeader.X, "RTL scroll starts anchored at the right edge showing the first column");
    }
}
