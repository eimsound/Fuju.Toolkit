namespace Fuju.Charts.Tests;

[TestClass]
public sealed class ScaleTests
{
    private static readonly ChartStrings Strings = new();

    [TestMethod]
    public void TicksFallOnRoundStepsAndCoverTheRange()
    {
        AxisTicks ticks = ChartScale.Linear(0, 33_000, 7, Strings);
        CollectionAssert.AreEqual(new double[] { 0, 5_000, 10_000, 15_000, 20_000, 25_000, 30_000, 35_000 }, ticks.Values);
        Assert.AreEqual(0, ticks.Min);
        Assert.AreEqual(35_000, ticks.Max);

        AxisTicks negative = ChartScale.Linear(-35, 80, 6, Strings);
        CollectionAssert.AreEqual(new double[] { -40, -20, 0, 20, 40, 60, 80 }, negative.Values);

        AxisTicks fractions = ChartScale.Linear(0, 1, 5, Strings);
        CollectionAssert.AreEqual(new double[] { 0, 0.2, 0.4, 0.6, 0.8, 1 }, fractions.Values, "Steps of 0.2 come out exact.");
    }

    [TestMethod]
    public void AnAxisUnderTenThousandReadsInFullAndOneThatReachesItReadsCompact()
    {
        AxisTicks full = ChartScale.Linear(0, 7_400, 4, Strings);
        CollectionAssert.AreEqual(new[] { "0", "2,000", "4,000", "6,000", "8,000" }, full.Labels);

        AxisTicks compact = ChartScale.Linear(0, 33_000, 7, Strings);
        CollectionAssert.AreEqual(new[] { "0", "5K", "10K", "15K", "20K", "25K", "30K", "35K" }, compact.Labels,
            "Every tick, the small ones too, reads in the axis's one style.");

        AxisTicks millions = ChartScale.Linear(0, 2_400_000, 5, Strings);
        Assert.AreEqual("0.5M", millions.Labels[1]);
        Assert.AreEqual("2.5M", millions.Labels[^1]);

        AxisTicks fractions = ChartScale.Linear(0, 1, 5, Strings);
        Assert.AreEqual("0.2", fractions.Labels[1]);
    }

    [TestMethod]
    public void ValuesReadInFullUnderTenThousandAndCompactFromIt()
    {
        Assert.AreEqual("1,284", ChartScale.Full(1_284));
        Assert.AreEqual("3.25", ChartScale.Full(3.25));
        Assert.AreEqual("9,999", ChartScale.Compact(9_999, Strings));
        Assert.AreEqual("10K", ChartScale.Compact(10_000, Strings));
        Assert.AreEqual("12.9K", ChartScale.Compact(12_900, Strings));
        Assert.AreEqual("4.2M", ChartScale.Compact(4_200_000, Strings));
        Assert.AreEqual("-25K", ChartScale.Compact(-25_000, Strings));
    }

    [TestMethod]
    public void DataThatBreaksTheMethodIsRefused()
    {
        ChartSeries P(string name) => new(name, [1, 2], [3, 4]);
        Assert.ThrowsExactly<ArgumentException>(() => ChartModel.Validate(ChartKind.Scatter, ChartData.Points(P("a"), P("b"), P("c"), P("d"))),
            "A scatter chart shows at most three series.");
        ChartModel.Validate(ChartKind.Scatter, ChartData.Points(P("a"), P("b"), P("c")));

        Assert.ThrowsExactly<ArgumentException>(() => ChartModel.Validate(ChartKind.SegmentedBar,
            ChartData.Parts(["a", "b", "c", "d", "e", "f", "g"], [1, 1, 1, 1, 1, 1, 1])), "A segmented bar shows at most six parts.");
        Assert.ThrowsExactly<ArgumentException>(() => ChartModel.Validate(ChartKind.Column, ChartData.Points(P("a"))),
            "A column chart takes categories.");

        string[] nine = ["1", "2", "3", "4", "5", "6", "7", "8", "9"];
        Assert.ThrowsExactly<ArgumentException>(() => ChartData.Categories(["x"], [.. nine.Select(n => new ChartSeries(n, [1]))]),
            "No ninth colour is made up.");
        Assert.ThrowsExactly<ArgumentException>(() => ChartData.Categories(["x"], new ChartSeries("a", [1]), new ChartSeries("a", [2])),
            "A name identifies a series.");
        Assert.ThrowsExactly<ArgumentException>(() => ChartData.Categories(["x", "y"], new ChartSeries("a", [1])));
        Assert.ThrowsExactly<ArgumentException>(() => ChartData.Parts(["a"], [-1]));
    }
}
