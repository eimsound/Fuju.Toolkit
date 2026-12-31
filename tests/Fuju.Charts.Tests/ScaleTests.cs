using Fuju.Testing;
namespace Fuju.Charts.Tests;

[TestClass]
public sealed class ScaleTests
{
    private static readonly ChartStrings Strings = new();
    private static readonly UiLocale English = new("en-US");

    [TestMethod]
    public void TicksFallOnRoundStepsAndCoverTheRange()
    {
        AxisTicks ticks = ChartScale.Linear(0, 33_000, 7, Strings, English);
        CollectionAssert.AreEqual(new double[] { 0, 5_000, 10_000, 15_000, 20_000, 25_000, 30_000, 35_000 }, ticks.Values);
        Assert.AreEqual(0, ticks.Min);
        Assert.AreEqual(35_000, ticks.Max);

        AxisTicks negative = ChartScale.Linear(-35, 80, 6, Strings, English);
        CollectionAssert.AreEqual(new double[] { -40, -20, 0, 20, 40, 60, 80 }, negative.Values);

        AxisTicks fractions = ChartScale.Linear(0, 1, 5, Strings, English);
        CollectionAssert.AreEqual(new double[] { 0, 0.2, 0.4, 0.6, 0.8, 1 }, fractions.Values, "Steps of 0.2 come out exact.");
    }

    [TestMethod]
    public void AnAxisUnderTenThousandReadsInFullAndOneThatReachesItReadsCompact()
    {
        AxisTicks full = ChartScale.Linear(0, 7_400, 4, Strings, English);
        CollectionAssert.AreEqual(new[] { "0", "2,000", "4,000", "6,000", "8,000" }, full.Labels);

        AxisTicks compact = ChartScale.Linear(0, 33_000, 7, Strings, English);
        CollectionAssert.AreEqual(new[] { "0", "5K", "10K", "15K", "20K", "25K", "30K", "35K" }, compact.Labels,
            "Every tick, the small ones too, reads in the axis's one style.");

        AxisTicks millions = ChartScale.Linear(0, 2_400_000, 5, Strings, English);
        Assert.AreEqual("0.5M", millions.Labels[1]);
        Assert.AreEqual("2.5M", millions.Labels[^1]);

        AxisTicks fractions = ChartScale.Linear(0, 1, 5, Strings, English);
        Assert.AreEqual("0.2", fractions.Labels[1]);
    }

    [TestMethod]
    public void ValuesReadInFullUnderTenThousandAndCompactFromIt()
    {
        Assert.AreEqual("3.25", ChartScale.Full(3.25, English));
        Assert.AreEqual("9,999", ChartScale.Compact(9_999, Strings, English));
        Assert.AreEqual("10K", ChartScale.Compact(10_000, Strings, English));
        Assert.AreEqual("12.9K", ChartScale.Compact(12_900, Strings, English));
        Assert.AreEqual("1M", ChartScale.Compact(999_960, Strings, English));
        Assert.AreEqual("4.2M", ChartScale.Compact(4_200_000, Strings, English));
        Assert.AreEqual("-25K", ChartScale.Compact(-25_000, Strings, English));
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

    [TestMethod]
    public void NumbersAreCompactInTheUnitsAndSeparatorsOfTheLocale()
    {
        Assert.AreEqual("12,9 Mio.", Compact(12_900_000, "de-DE").Replace('\u00a0', ' '));
        Assert.AreEqual("12.900", Compact(12_900, "de-DE"), "German has no short thousand.");
        Assert.AreEqual("1.3万", Compact(12_900, "zh-CN"));
        Assert.AreEqual("1290万", Compact(12_900_000, "zh-CN"));
        Assert.AreEqual("2.5亿", Compact(250_000_000, "zh-CN"));
        Assert.AreEqual("2000 M", Compact(2_000_000_000, "es-ES").Replace('\u00a0', ' '));
        Assert.AreEqual("20 mil M", Compact(20_000_000_000, "es-ES").Replace('\u00a0', ' '));
        Assert.AreEqual("١٠ آلاف", Compact(10_000, "ar-EG").Replace('\u00a0', ' '));
        Assert.AreEqual("٢٠ ألف", Compact(20_000, "ar-EG").Replace('\u00a0', ' '));
        Assert.AreEqual("%46", ChartScale.Share(0.46, new UiLocale("tr-TR")));

        var custom = new ChartStrings { CompactSuffixes = [" thousand"] };
        Assert.AreEqual("12.9 thousand", ChartScale.Compact(12_900, custom, English));
        Assert.ThrowsExactly<FormatException>(() => new ChartStrings { CompactUnits = "K" });

        static string Compact(double value, string locale) => ChartScale.Compact(value, Words(locale), new UiLocale(locale));
    }

    private static ChartStrings Words(string language)
    {
        ChartStrings strings = null!;
        using UITest ui = UITest.Mount(() => UI.Column().TestId("place").Provide(UiLocale.Key, new UiLocale(language)));
        strings = ChartStrings.At(ui.FindByTestId("place"));
        return strings;
    }

    [TestMethod]
    public void TimeTicksAndMomentsAreWrittenAsTheLocaleWritesThem()
    {
        double day = new DateTime(2026, 4, 3).Ticks / (double)TimeSpan.TicksPerDay;
        var chinese = new UiLocale("zh-Hans", "zh-CN", use24HourClock: true);
        Assert.AreEqual("4月3日", ChartScale.Time(day, day + 3, 4, chinese).Labels[0]);
        Assert.AreEqual("14:00", ChartScale.Time(day + (14 / 24.0), day + (17 / 24.0), 4, chinese).Labels[0]);
        Assert.AreEqual("14:00:05", ChartScale.Time(day + (50_405 / 86400.0), day + (50_420 / 86400.0), 3, chinese).Labels[0]);
        Assert.AreEqual("2026年5月", ChartScale.Time(day, day + 120, 5, chinese).Labels[0]);
        Assert.AreEqual("May 2026", ChartScale.Time(day, day + 120, 5, new UiLocale("en-US")).Labels[0]);
        Assert.AreEqual("03/04/2026", ChartScale.TimeLabel(day, new UiLocale("en", "en-GB")));

        // 6 April 2026 is a Monday, 5 April a Sunday.
        Assert.AreEqual("Apr 5", ChartScale.Time(day, day + 28, 5, new UiLocale("en-US")).Labels[0]);
        Assert.AreEqual("6 Apr", ChartScale.Time(day, day + 28, 5, new UiLocale("en", "en-GB")).Labels[0]);
    }
}
