using Fuju.Accessibility;
using Fuju.Graphics;
using Fuju.Input;
using Fuju.Testing;
using Fuju.Theming;
using static Fuju.Charts.ChartsUI;
using static Fuju.UI;

namespace Fuju.Charts.Tests;

[TestClass]
[DoNotParallelize]
public sealed class ChartTests
{
    private static readonly string[] Regions = ["North", "South", "East", "West"];

    private static ChartData Sales() => ChartData.Categories(Regions,
        new ChartSeries("2025", [420, 380, 510, 290]),
        new ChartSeries("2026", [460, 350, 580, 340]));

    private static ChartData Quarters() => ChartData.Categories(["Q1", "Q2", "Q3"],
        new ChartSeries("Hardware", [40, 45, 50]),
        new ChartSeries("Software", [30, 35, 20]),
        new ChartSeries("Services", [10, 15, 20]));

    private static UITest Mount(Func<ChartNode> chart, LayoutDirection direction = LayoutDirection.LeftToRight) =>
        UITest.Mount(() => Column(chart().AccessibleName("Chart").TestId("chart")).Padding(20).Direction(direction), new Size(520, 420));

    private static ChartNode Chart(UITest ui) => ui.FindByTestId<ChartNode>("chart");

    private static Rect Mark(UITest ui, int series, int index)
    {
        Assert.IsTrue(Chart(ui).TryGetMarkBounds(series, index, out Rect bounds), $"Series {series} at {index} is drawn.");
        return bounds;
    }

    /// <summary>Moves the pointer and draws a frame, in which the readout's popup opens.</summary>
    private static void Hover(UITest ui, Point p)
    {
        ui.Window.Move(p);
        ui.Window.Frame();
        ui.RunUntilIdle();
    }

    private static Point Centre(Rect r) => new(r.X + (r.Width / 2), r.Y + (r.Height / 2));

    private static Pixel Sample(UITest ui, Image image, Point p) =>
        image[(int)(p.X * ui.Window.Scale), (int)(p.Y * ui.Window.Scale)];

    private static bool IsNear(Pixel pixel, Color color) => Pixel.Distance(pixel, Pixel.Of(color)) <= 24;

    private static AccessibleElement Element(UITest ui) => ui.FindAllAccessible(SemanticRole.Figure).Single(e => e.Name == "Chart");

    // ---- Reading values ----

    [TestMethod]
    public void TheBarUnderThePointerIsReadAsSeriesCategoryAndValue()
    {
        using UITest ui = Mount(() => ColumnChart(Sales()));
        Hover(ui, Centre(Mark(ui, 1, 2)));
        Assert.AreEqual("2026, East: 580", Element(ui).Value);
        Assert.IsNotNull(Chart(ui).Tooltip, "The readout's popup is open.");
        Assert.AreEqual(1, Chart(ui).WindowHost!.OpenPopupHosts.Count, "It shows over what follows the chart.");
        ui.Within(Chart(ui).Tooltip!).FindByText("580");

        ui.Window.Leave();
        Assert.IsNull(Chart(ui).ActiveText, "The readout goes with the pointer.");
        Assert.IsNull(Chart(ui).Tooltip);
    }

    [TestMethod]
    public void AShortMarkIsHitFromBeyondItsEdges()
    {
        using UITest ui = Mount(() => ColumnChart(ChartData.Categories(["a", "b"], new ChartSeries("v", [1000, 4]))));
        Rect tiny = Mark(ui, 0, 1);
        Assert.IsLessThan(4f, tiny.Height, "The mark is only a few pixels tall.");
        ui.Window.Move(new Point(tiny.X + (tiny.Width / 2), tiny.Y - 30));
        Assert.AreEqual("v, b: 4", Chart(ui).ActiveText, "The whole band of the category is its target.");
    }

    [TestMethod]
    public void AThinSegmentedBarIsHitFromAroundIt()
    {
        using UITest thin = Mount(() => SegmentedBar(ChartData.Parts(["Desktop", "Mobile"], [600, 400])));
        Rect block = Mark(thin, 1, 0);
        thin.Window.Move(new Point(block.X + (block.Width / 2), block.Bottom + 7));
        StringAssert.StartsWith(Chart(thin).ActiveText, "Mobile: 400 (", "The 8 px bar is hit across its 24 px row; a part reads with its share.");
    }

    [TestMethod]
    public void TheLineCrosshairSnapsToTheNearestXAndListsEverySeries()
    {
        using UITest ui = Mount(() => LineChart(Quarters()));
        Rect q2 = Mark(ui, 0, 1), q3 = Mark(ui, 0, 2);
        Hover(ui, new Point(q2.X + ((q3.X - q2.X) * 0.4f), q2.Y + 60));
        NodeQuery tooltip = ui.Within(Chart(ui).Tooltip!);
        tooltip.FindByText("Q2");
        tooltip.FindByText("Hardware");
        tooltip.FindByText("Software");
        tooltip.FindByText("Services");
    }

    [TestMethod]
    public void AScatterReadsTheNearestPoint()
    {
        using UITest ui = Mount(() => ScatterChart(ChartData.Points(
            new ChartSeries("A", [1, 2, 3], [2, 4, 3]),
            new ChartSeries("B", [1.5, 2.5], [5, 1]))));
        Point b = Centre(Mark(ui, 1, 1));
        ui.Window.Move(new Point(b.X + 6, b.Y - 5));
        Assert.AreEqual("B, 2.5: 1", Chart(ui).ActiveText);
    }

    // ---- Marks ----

    [TestMethod]
    public void StackedSegmentsSitOnEachOtherWithASurfaceGapAndScaleWithTheirValues()
    {
        using UITest ui = Mount(() => ColumnChart(Quarters()).Stacked());
        Rect hardware = Mark(ui, 0, 0), software = Mark(ui, 1, 0), services = Mark(ui, 2, 0);
        Assert.AreEqual(hardware.Y - 2, software.Bottom, 0.01, "2 px of surface between touching segments.");
        Assert.AreEqual(software.Y - 2, services.Bottom, 0.01);
        Assert.AreEqual(hardware.X, software.X, 0.01);
        Assert.IsLessThanOrEqualTo(24f, hardware.Width, "A bar is at most 24 px thick.");
        Assert.AreEqual(30.0 / 40, (software.Height + 2) / hardware.Height, 0.02, "Each segment's length is its value, gap included.");
    }

    [TestMethod]
    public void GroupedBarsAreAtMost24PxWithA2PxGap()
    {
        using UITest ui = Mount(() => ColumnChart(Sales()));
        Rect a = Mark(ui, 0, 0), b = Mark(ui, 1, 0);
        Assert.AreEqual(24f, a.Width, 0.01);
        Assert.AreEqual(a.Right + 2, b.X, 0.01);
        Assert.AreEqual(a.Bottom, b.Bottom, 0.01, "Both stand on the baseline.");
    }

    [TestMethod]
    public void HidingASeriesKeepsTheOthersColours()
    {
        Signal<ChartData> data = new(Quarters());
        using UITest ui = Mount(() => ColumnChart(() => data.Value));
        ChartNode chart = Chart(ui);
        Theme theme = chart.WindowHost!.Theme;
        Assert.IsTrue(IsNear(Sample(ui, ui.Capture(), Centre(Mark(ui, 2, 0))), theme.Get(ChartTokens.Series3)));

        ui.Click(ui.Within(chart).FindByText("Software"));
        ui.RunAnimations();
        Assert.IsFalse(chart.IsSeriesVisible("Software"));
        Assert.IsFalse(chart.TryGetMarkBounds(1, 0, out _), "A hidden series draws nothing.");
        Assert.IsTrue(IsNear(Sample(ui, ui.Capture(), Centre(Mark(ui, 2, 0))), theme.Get(ChartTokens.Series3)),
            "Services keeps slot 3 with Software hidden.");

        // New data without Software, then with it again in another place: colours follow the names.
        data.Value = ChartData.Categories(["Q1"], new ChartSeries("Hardware", [40]), new ChartSeries("Services", [10]));
        ui.RunAnimations();
        CollectionAssert.AreEqual(new[] { 1, 3 }, chart.Model.Slots);
        data.Value = ChartData.Categories(["Q1"], new ChartSeries("Services", [10]), new ChartSeries("Software", [30]), new ChartSeries("Hardware", [40]));
        ui.RunAnimations();
        CollectionAssert.AreEqual(new[] { 3, 2, 1 }, chart.Model.Slots);

        ui.Click(ui.Within(chart).FindByText("Software"));
        Assert.IsTrue(chart.IsSeriesVisible("Software"));
    }

    [TestMethod]
    public void TheLegendShowsForTwoOrMoreSeriesOnly()
    {
        using (UITest one = Mount(() => ColumnChart(ChartData.Categories(Regions, new ChartSeries("Sales", [1, 2, 3, 4])))))
            Assert.IsNull(one.TryFind(n => n is TextNode { Content: "Sales" } && n.IsEffectivelyVisible), "One series needs no legend.");

        using UITest two = Mount(() => ColumnChart(Sales()));
        two.Within(Chart(two)).FindByText("2025");
        two.Within(Chart(two)).FindByText("2026");
    }

    [TestMethod]
    public void LinesLeaveTheValueLabelsClear()
    {
        using UITest ui = Mount(() => BarChart(ChartData.Categories(["a", "b", "c"], new ChartSeries("v", [100, 50, 20]))));
        ui.SetThemeMode(ThemeMode.HighContrast);
        ui.RunAnimations();
        ChartNode chart = Chart(ui);
        Assert.IsTrue(chart.TryGetLabelBox(1, out Rect box), "b's value is printed at its tip.");

        // A reference line through the clear margin at the start of b's label.
        Rect a = Mark(ui, 0, 0);
        float x = box.X + 1.5f;
        chart.AddReferenceLine(new ChartReferenceLine("Goal", (x - a.X) / a.Width * 100));
        ui.RunAnimations();
        Image image = ui.Capture();
        Assert.IsTrue(chart.TryGetLabelBox(1, out box), "The line's name above the plot moved the bars down, not across.");
        Assert.AreEqual(x - 1.5f, box.X, 0.01);
        a = Mark(ui, 0, 0);
        Theme theme = chart.WindowHost!.Theme;
        Color line = theme.Get(ChartTokens.ReferenceLine);
        List<bool> between = [];
        for (float y = a.Bottom + 1; y < box.Y - 1; y += 0.5f)
            between.Add(IsNear(Sample(ui, image, new Point(x, y)), line));
        Assert.IsTrue(between.Contains(true), "The line is drawn between the bars.");
        Assert.IsTrue(between.Contains(false), "It is dashed.");
        Assert.IsFalse(IsNear(Sample(ui, image, new Point(x, box.Y + (box.Height / 2))), line), "It stops at the label's box.");
    }

    [TestMethod]
    public void RightToLeftMirrorsTheMarksAndTheArrows()
    {
        float inset;
        using (UITest ltr = Mount(() => ColumnChart(Sales())))
            inset = Mark(ltr, 0, 0).X - UITest.BoundsOf(Chart(ltr)).X;
        using UITest rtl = Mount(() => ColumnChart(Sales()), LayoutDirection.RightToLeft);
        Rect mirrored = Mark(rtl, 0, 0);
        Rect chart = UITest.BoundsOf(Chart(rtl));
        Assert.AreEqual(inset, chart.Right - mirrored.Right, 0.01, "North sits at the right edge, as far in.");
        Assert.IsGreaterThan(Mark(rtl, 1, 0).X, mirrored.X, "2025 is the start-most bar of its group, so the right one.");

        rtl.Tab();
        Assert.AreEqual(0, Chart(rtl).ActiveIndex);
        rtl.Press(Key.ArrowLeft);
        Assert.AreEqual(1, Chart(rtl).ActiveIndex, "Left moves forward through the categories.");
        rtl.Press(Key.ArrowRight);
        Assert.AreEqual(0, Chart(rtl).ActiveIndex);
    }

    // ---- Keyboard ----

    [TestMethod]
    public void TheArrowsHomeAndEndMoveThroughPointsAndEscapeClears()
    {
        using UITest ui = Mount(() => ColumnChart(Sales()));
        ui.Tab();
        Assert.IsTrue(Chart(ui).IsFocused);
        Assert.AreEqual("2025, North: 420", Chart(ui).ActiveText, "Focus from the keyboard reads the first point.");

        ui.Press(Key.ArrowRight);
        Assert.AreEqual("2025, South: 380", Chart(ui).ActiveText);
        ui.Press(Key.ArrowDown);
        Assert.AreEqual("2026, South: 350", Chart(ui).ActiveText, "Down moves to the next series.");
        ui.Press(Key.End);
        Assert.AreEqual("2026, West: 340", Chart(ui).ActiveText);
        ui.Press(Key.ArrowRight);
        Assert.AreEqual("2026, West: 340", Chart(ui).ActiveText, "The end is the end.");
        ui.Press(Key.Home);
        ui.Window.Frame();
        Assert.AreEqual("2026, North: 460", Chart(ui).ActiveText);
        Assert.IsNotNull(Chart(ui).Tooltip, "The readout's popup is open.");

        Assert.IsTrue(ui.Press(Key.Escape));
        Assert.IsNull(Chart(ui).ActiveText);
        Assert.IsNull(Chart(ui).Tooltip);
        Assert.IsFalse(ui.Press(Key.Escape), "With nothing to clear, Escape goes on to the window.");
    }

    [TestMethod]
    public void AHorizontalBarChartStepsThroughCategoriesWithUpAndDown()
    {
        using UITest ui = Mount(() => BarChart(ChartData.Categories(["a", "b", "c"], new ChartSeries("v", [3, 2, 1]))));
        ui.Tab();
        ui.Press(Key.ArrowDown);
        Assert.AreEqual("v, b: 2", Chart(ui).ActiveText);
        ui.Press(Key.ArrowUp);
        Assert.AreEqual("v, a: 3", Chart(ui).ActiveText);
    }

    [TestMethod]
    public void TheKeyboardSkipsHiddenSeries()
    {
        using UITest ui = Mount(() => LineChart(Quarters()));
        Chart(ui).SetSeriesVisible("Software", false);
        ui.Tab();
        ui.Press(Key.ArrowDown);
        Assert.AreEqual("Services, Q1: 10", Chart(ui).ActiveText);
    }

    // ---- Data changes ----

    [TestMethod]
    public void NewDataAnimatesToItsValuesAndReducedMotionJumpsThere()
    {
        // b holds the axis at 0 to 100 while a moves.
        Signal<ChartData> data = new(ChartData.Categories(["a", "b"], new ChartSeries("v", [100, 100])));
        using UITest ui = Mount(() => ColumnChart(() => data.Value));
        float start = Mark(ui, 0, 0).Height;

        data.Value = ChartData.Categories(["a", "b"], new ChartSeries("v", [50, 100]));
        ui.AdvanceTime(TimeSpan.FromMilliseconds(40));
        float during = Mark(ui, 0, 0).Height;
        Assert.IsTrue(during < start && during > start / 2, $"Part of the way: {during} between {start / 2} and {start}.");
        ui.RunAnimations();
        Assert.AreEqual(start / 2, Mark(ui, 0, 0).Height, 0.01, "The end state is the new value.");
        Assert.AreEqual("v, a: 50", Chart(ui).Model.PointTexts[0][0]);

        AppTheme.ReducesMotion = true;
        try
        {
            data.Value = ChartData.Categories(["a", "b"], new ChartSeries("v", [100, 100]));
            ui.RunUntilIdle();
            ui.Window.Frame();
            Assert.AreEqual(start, Mark(ui, 0, 0).Height, 0.01, "With reduced motion the marks jump.");
        }
        finally
        {
            AppTheme.ReducesMotion = null;
        }
    }

    // ---- Accessibility ----

    [TestMethod]
    public void TheChartDescribesItselfAndPassesTheAudit()
    {
        using UITest ui = Mount(() => ColumnChart(Sales()));
        ui.Audit();
        AccessibleElement chart = Element(ui);
        Assert.AreEqual("Column chart", chart.RoleDescription);
        Assert.AreEqual("2 series: 2025, 2026. From North to West. Values from 290 to 580.", chart.Description);
    }

    [TestMethod]
    public void EachPointIsAnElementWithItsNameAndValueUnderItsSeries()
    {
        using UITest ui = Mount(() => ColumnChart(Sales()));
        AccessibleElement[] series = [.. Element(ui).Children.Where(e => e.Role == SemanticRole.GraphicsObject)];
        CollectionAssert.AreEqual(new[] { "2025", "2026" }, series.Select(e => e.Name).ToArray());
        CollectionAssert.AreEqual(new[] { "2026, North", "2026, South", "2026, East", "2026, West" }, series[1].Children.Select(e => e.Name).ToArray());
        AccessibleElement east = series[1].Children[2];
        Assert.AreEqual("580", east.Value);
        AssertSame(Mark(ui, 1, 2), east.Bounds, "The element is where its bar is.");

        Chart(ui).SetSeriesVisible("2025", false);
        ui.RunAnimations();
        Assert.AreEqual("2026", Element(ui).Children.Single(e => e.Role == SemanticRole.GraphicsObject).Name, "A hidden series has no points.");
        AssertSame(Mark(ui, 1, 2), ui.FindAccessible(SemanticRole.GraphicsSymbol, "2026, East").Bounds, "The elements follow the marks to where they rest.");

        ui.Click(ui.Within(Chart(ui)).FindByText("Table"));
        Assert.AreEqual(0, ui.FindAllAccessible(SemanticRole.GraphicsSymbol).Count, "The table has the values then.");
    }

    private static void AssertSame(Rect expected, Rect actual, string message)
    {
        foreach ((float e, float a) in new[] { (expected.X, actual.X), (expected.Y, actual.Y), (expected.Right, actual.Right), (expected.Bottom, actual.Bottom) })
            Assert.AreEqual(e, a, 0.01f, message);
    }

    [TestMethod]
    public void ThePartsOfABarAndThePointsOfOneSeriesAreDirectlyInTheChart()
    {
        using (UITest parts = Mount(() => SegmentedBar(ChartData.Parts(["Desktop", "Mobile"], [600, 400]))))
        {
            AccessibleElement mobile = Element(parts).Children.Single(e => e is { Role: SemanticRole.GraphicsSymbol, Name: "Mobile" });
            StringAssert.StartsWith(mobile.Value, "400 (");
        }

        using UITest points = Mount(() => ScatterChart(ChartData.Points(new ChartSeries("A", [3, 1, 2], [2, 4, 3]))).AxisTitles("Height", "Weight"));
        CollectionAssert.AreEqual(new[] { "A, Height 1", "A, Height 2", "A, Height 3" },
            Element(points).Children.Where(e => e.Role == SemanticRole.GraphicsSymbol).Select(e => e.Name).ToArray(), "In reading order, along x.");
        Assert.AreEqual("Weight 4", points.FindAccessible(SemanticRole.GraphicsSymbol, "A, Height 1").Value);
    }

    [TestMethod]
    public void TheArrowsMoveTheReadersFocusAndAReaderCanFocusAPoint()
    {
        using UITest ui = Mount(() => ColumnChart(Sales()));
        ui.Tab();
        ui.Press(Key.ArrowRight);
        Assert.AreEqual("2025, South", Focused(ui).Name);

        Assert.IsTrue(ui.PerformAccessibilityAction(ui.FindAccessible(SemanticRole.GraphicsSymbol, "2026, West"), SemanticAction.Focus));
        Assert.AreEqual("2026, West: 340", Chart(ui).ActiveText);
        Assert.AreEqual("2026, West", Focused(ui).Name);
        ui.Press(Key.ArrowLeft);
        Assert.AreEqual("2026, East", Focused(ui).Name);
    }

    private static AccessibleElement Focused(UITest ui) =>
        ui.Accessibility.DescendantsAndSelf().Single(e => e.ItemOwner == Chart(ui) && e.ItemKey == Chart(ui).Items.FocusedItem);

    [TestMethod]
    public void ALongSeriesListsRangesAndThePointsOfTheOneBeingRead()
    {
        double[] x = [.. Enumerable.Range(0, 25000).Select(i => (double)i)];
        using UITest ui = Mount(() => LineChart(ChartData.Numeric(x, new ChartSeries("v", x))));
        AccessibleElement[] ranges = Ranges(ui);
        Assert.AreEqual(3, ranges.Length);
        Assert.AreEqual("From 20,000 to 24,999.", ranges[2].Name);
        Assert.AreEqual(0, ui.FindAllAccessible(SemanticRole.GraphicsSymbol).Count, "No point is listed until one is read.");

        Assert.IsTrue(ui.PerformAccessibilityAction(ranges[1], SemanticAction.Expand));
        Assert.AreEqual(3 + 100, Ranges(ui).Length, "The range lists smaller ones, and the first of them its points.");
        Assert.AreEqual(100, ui.FindAllAccessible(SemanticRole.GraphicsSymbol).Count);
        Assert.IsTrue(ui.PerformAccessibilityAction(Ranges(ui).First(e => e.Name == "From 10,000 to 19,999."), SemanticAction.Collapse));
        Assert.AreEqual(3, Ranges(ui).Length);

        Assert.IsTrue(ui.PerformAccessibilityAction(Ranges(ui)[2], SemanticAction.Click));
        AccessibleElement point = Focused(ui);
        Assert.AreEqual("v, 20,000", point.Name);
        Assert.AreEqual(20001, point.PositionInSet);
        Assert.AreEqual(25000, point.SizeOfSet);
        Assert.AreEqual(100, ui.FindAllAccessible(SemanticRole.GraphicsSymbol).Count);

        static AccessibleElement[] Ranges(UITest ui) => [.. ui.FindAllAccessible(SemanticRole.GraphicsObject)];
    }

    // ---- High contrast ----

    [TestMethod]
    public void HighContrastFillsTheSlotsThatRepeatAColourWithPatternsAndSoDoTheirKeys()
    {
        using UITest ui = UITest.Mount(() => Column(SegmentedBar(ChartData.Parts(["a", "b", "c", "d", "e", "f"], [10, 10, 10, 10, 10, 10]))
            .AccessibleName("Chart").TestId("chart")).Padding(20), new Size(620, 200));
        ui.SetThemeMode(ThemeMode.HighContrast);
        ui.RunAnimations();
        Image image = ui.Capture();
        Theme theme = Chart(ui).WindowHost!.Theme;
        Assert.AreEqual(1.0, Share(Inside(Mark(ui, 0, 0)), 1), 0.01, "The first slot's fill is solid.");
        foreach (int slot in new[] { 5, 6 })
        {
            Assert.IsTrue(Share(Inside(Mark(ui, slot - 1, 0)), slot) is > 0.15 and < 0.85, $"Slot {slot} is patterned: {Share(Inside(Mark(ui, slot - 1, 0)), slot)}.");
        }

        Rect key = Key("a");
        Assert.AreEqual(1.0, Share(key, 1), 0.01);
        Assert.IsTrue(Share(Key("e"), 5) is > 0.15 and < 0.85, $"The key has its blocks' pattern: {Share(Key("e"), 5)}.");

        static Rect Inside(Rect r) => new(r.X + 6, r.Y + 2, r.Width - 12, r.Height - 4);

        Rect Key(string name)
        {
            Node label = ui.Within(Chart(ui)).FindByText(name);
            Rect bounds = UITest.BoundsOf(label.Parent!.Children[0]);
            return new Rect(bounds.X + 5, bounds.Y + 5, 6, 6);
        }

        double Share(Rect r, int slot)
        {
            Color colour = theme.Get(ChartTokens.Series(slot));
            int hits = 0, all = 0;
            for (float y = r.Y; y < r.Bottom; y++)
            {
                for (float x = r.X; x < r.Right; x++, all++)
                    hits += IsNear(Sample(ui, image, new Point(x, y)), colour) ? 1 : 0;
            }

            return (double)hits / all;
        }
    }

    [TestMethod]
    public void TheTableToggleControlsTheTableWhichIsTheChartsDetailsWhileItShows()
    {
        using UITest ui = Mount(() => ColumnChart(Sales()));
        Assert.AreEqual(0, Element(ui).Related(SemanticRelation.Details).Count, "No table shows yet.");

        ui.Click(ui.Within(Chart(ui)).FindByText("Table"));
        AccessibleElement toggle = ui.FindAccessible(SemanticRole.Button, "Table");
        AccessibleElement table = Element(ui).Related(SemanticRelation.Details).Single();
        Assert.AreEqual(table.Id, toggle.Related(SemanticRelation.Controls).Single().Id);
        Assert.IsTrue(table.Role is SemanticRole.Table or SemanticRole.Grid, $"The relation leads to the table, not to an empty host: {table.Role}.");

        ui.Click(ui.Within(Chart(ui)).FindByText("Table"));
        Assert.AreEqual(0, Element(ui).Related(SemanticRelation.Details).Count);
        Assert.AreEqual(0, ui.FindAccessible(SemanticRole.Button, "Table").Related(SemanticRelation.Controls).Count);
    }

    [TestMethod]
    public void AChartKeepsTheDetailsTheApplicationGaveIt()
    {
        TextNode? notes = null;
        using UITest ui = UITest.Mount(() =>
        {
            notes = Text("Notes on the data");
            return Column(ColumnChart(Sales()).AccessibleName("Chart").Details(notes), notes).Padding(20);
        }, new Size(520, 420));
        AccessibleElement details = Element(ui).Related(SemanticRelation.Details).Single();
        Assert.AreEqual("Notes on the data", details.Name ?? details.Value, $"{details.Role} {details.Name} {details.Value}");
    }

    [TestMethod]
    public void ASparklineIsAnImageWithItsRange()
    {
        using UITest sparkline = UITest.Mount(() => Sparkline([5, 3, 8, 4]).AccessibleName("Trend"));
        AccessibleElement image = sparkline.FindAccessible(SemanticRole.Image);
        Assert.AreEqual("Trend", image.Name);
        Assert.AreEqual("Sparkline", image.RoleDescription);
        Assert.AreEqual("From 5 to 4. Values from 3 to 8.", image.Description);
    }

    [TestMethod]
    public void TheTableIncludesAReferenceValueForEveryCategory()
    {
        using UITest ui = Mount(() => ColumnChart(Sales()).ReferenceLine("Target", 500));
        ui.Click(ui.Within(Chart(ui)).FindByText("Table"));
        NodeQuery chart = ui.Within(Chart(ui));
        Assert.AreEqual(4, chart.FindAllContainingText("500").Count, "The reference line is a column of the table.");
        ui.Audit();
    }

    [TestMethod]
    public void NumbersThatStandInAColumnAreSetInTabularFigures()
    {
        using UITest ui = UITest.Mount(() => Column(ColumnChart(Sales()).AccessibleName("Chart").TestId("chart")).Padding(20),
            new Size(520, 420), new TestOptions { PaintsIntoSink = true });

        // The value axis's ticks.
        StringAssert.Contains(ui.Sink.Describe(Chart(ui).Plot), "text=\"600\" features=pnum=0,tnum=1");

        // The table's values, and not its names.
        ui.Click(ui.Within(Chart(ui)).FindByText("Table"));
        NodeQuery chart = ui.Within(Chart(ui));
        StringAssert.Contains(ui.Sink.Describe(chart.FindByText("580")), "tnum=1");
        Assert.IsFalse(ui.Sink.Describe(chart.FindByText("North")).Contains("tnum", StringComparison.Ordinal));
    }

    [TestMethod]
    public void ADataTableStandsOnItsOwn()
    {
        using UITest ui = UITest.Mount(() => DataTable(() => ChartData.Parts(["Desktop", "Mobile"], [600, 400])), new Size(400, 300));
        ui.FindByText("Desktop");
        ui.FindByText("600");
    }

    // ---- Steady frames ----

    [TestMethod]
    public void HoveringBetweenMarksAllocatesNothing()
    {
        using UITest ui = Mount(() => ColumnChart(Sales()));
        Point a = Centre(Mark(ui, 0, 1)), b = Centre(Mark(ui, 1, 2));
        HoverAllocatesNothing(ui, a, b);
    }

    [TestMethod]
    public void MovingTheCrosshairAllocatesNothing()
    {
        using UITest ui = Mount(() => LineChart(Quarters()).Markers().ReferenceLine("Target", 60));
        Rect q1 = Mark(ui, 0, 0), q3 = Mark(ui, 0, 2);
        Point a = new(q1.X + 2, q1.Y), b = new(q3.X - 2, q3.Y);
        HoverAllocatesNothing(ui, a, b);
    }

    /// <summary>Checks that 20 frames of the pointer moving between two points allocate nothing, once warm.</summary>
    private static void HoverAllocatesNothing(UITest ui, Point a, Point b) =>
        Allocations.AssertNone(20, i => HoverStep(ui, i % 2 == 0 ? a : b), "frames of the pointer moving between two points");

    private static void HoverStep(UITest ui, Point p)
    {
        ui.Window.Move(p);
        ui.Window.Frame();
    }

    // ---- Moving with the page ----

    private static UITest MountScrolled(Func<ChartNode> chart) => UITest.Mount(() =>
    {
        Node below = Spacer();
        below.FixedHeight = 900;
        return ScrollView(Column(chart().AccessibleName("Chart").TestId("chart"), below).Padding(20));
    }, new Size(520, 420));

    [TestMethod]
    public void TheKeyboardReadoutFollowsItsMarkWhenThePageScrolls()
    {
        using UITest ui = MountScrolled(() => LineChart(Quarters()));
        Chart(ui).Focus();
        ui.Press(Key.ArrowRight);
        ui.Window.Frame();
        Assert.AreEqual("Hardware, Q1: 40", Chart(ui).ActiveText);
        Assert.AreEqual(1, ui.Window.Popups.Count);
        Rect before = Chart(ui).TooltipAnchorBounds;
        Assert.AreEqual(before, ui.Window.Popups[0].Request.Anchor, "The popup opens beside the mark.");

        ui.Find<ScrollViewNode>().ScrollTo(0, 100);
        ui.Window.Frame();
        ui.RunUntilIdle();
        Rect after = Chart(ui).TooltipAnchorBounds;
        Assert.AreEqual(before.Y - 100, after.Y, 0.01, "The mark moved up with the page.");
        Assert.AreEqual(1, ui.Window.Popups.Count);
        Assert.AreEqual(after, ui.Window.Popups[0].Request.Anchor, "The popup moved with it.");
    }

    [TestMethod]
    public void ThePointerReadoutClosesWhenThePageScrollsTheChartAway()
    {
        using UITest ui = MountScrolled(() => ColumnChart(Sales()));
        Hover(ui, Centre(Mark(ui, 0, 0)));
        Assert.IsNotNull(Chart(ui).Tooltip);

        ui.Find<ScrollViewNode>().ScrollTo(0, 600);
        ui.Window.Frame();
        ui.RunAnimations();
        Assert.IsNull(Chart(ui).ActiveText, "The pointer is over what scrolled under it now.");
        Assert.AreEqual(0, ui.Window.Popups.Count);
    }

    [TestMethod]
    public void TheChartAndItsTableFollowTheLanguageAndTheRegion()
    {
        var locale = new Signal<UiLocale>(new UiLocale("en-US"));
        using UITest ui = UITest.Mount(() => Column(
            ColumnChart(ChartData.Categories(["A", "B"], new ChartSeries("x", [1.5, 2500]), new ChartSeries("y", [2, 3])))
                .AccessibleName("Chart").TestId("chart"),
            Sparkline([1.5, 2.5]).AccessibleName("Trend"),
            SegmentedBar(ChartData.Parts(["P", "Q"], [1, 3])).Format((v, l) => v.ToString("N1", l.Numbers)).TestId("parts"))
            .Provide(UiLocale.Key, locale), new Size(520, 700));
        Assert.AreEqual("2 series: x, y. From A to B. Values from 1.5 to 2,500.", Element(ui).Description);

        locale.Value = new UiLocale("de", "de-DE");
        ui.RunUntilIdle();
        Assert.AreEqual("Säulendiagramm", Element(ui).RoleDescription);
        Assert.AreEqual("2 Datenreihen: x, y. Von A bis B. Werte von 1,5 bis 2.500.", Element(ui).Description);
        Assert.AreEqual("Von 1,5 bis 2,5. Werte von 1,5 bis 2,5.", ui.FindAccessible(SemanticRole.Image, "Trend").Description);
        Assert.AreEqual("P: 1,0 (25\u00a0%)", ui.FindByTestId<ChartNode>("parts").Model.PointTexts[0][0]);

        ui.Click(ui.Within(Chart(ui)).FindByText("Tabelle"));
        ui.FindByText("Kategorie");
        ui.FindByText("2.500");
        locale.Value = new UiLocale("zh-Hans", "zh-CN");
        ui.RunUntilIdle();
        ui.FindByText("类别");
        ui.FindByText("2,500");
    }
}
