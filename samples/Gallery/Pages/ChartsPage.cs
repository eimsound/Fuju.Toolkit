using Fuju;
using Fuju.Charts;
using Fuju.Fluent;
using static Fuju.Charts.ChartsUI;
using static Fuju.UI;

namespace Gallery;

/// <summary>
/// Fuju.Charts: each kind of chart on data that changes with a button, with legends whose entries hide and show their
/// series, reference lines, and the table view each chart offers.
/// </summary>
public static class ChartsPage
{
    /// <summary>Builds the page.</summary>
    public static Node Content() => new ChartsDemo();
}

internal sealed partial class ChartsDemo : Component
{
    private static readonly string[] Months = ["Jan", "Feb", "Mar", "Apr", "May", "Jun", "Jul", "Aug", "Sep", "Oct", "Nov", "Dec"];
    private static readonly string[] Regions = ["North", "South", "East", "West"];
    private static readonly string[] Quarters = ["Q1", "Q2", "Q3", "Q4"];
    private static readonly string[] Sources = ["Search engines", "Social networks", "Direct", "Email", "Referral"];
    private static readonly string[] Devices = ["Desktop", "Mobile", "Tablet", "Other"];

    /// <summary>The seed of the data shown; New data moves it on.</summary>
    [State] public partial int Seed { get; set; } = 1;

    protected override Node Build() => Column(
            Text("Charts").TextStyle(FluentTextStyles.Title),
            Text("Each kind of chart, drawn from data that New data replaces: the marks move to their new values. Click a legend entry to hide or show its series; the others keep their colours. Hover a chart, or give it focus and use the arrow keys, Home and End, to read its values; Escape clears. Table shows a chart's values as a table.")
                .Wrap()
                .TextStyle(FluentTextStyles.Body),
            Row(AccentButton("New data", () => Seed++), Text(() => $"Data set {Seed}").TextStyle(FluentTextStyles.Caption))
                .Gap(12)
                .AlignItems(Align.Center),

            Section("Line chart", "Three series over the months, with an area wash and a target."),
            LineChart(() => Monthly())
                .Area()
                .ReferenceLine("Target", 20000)
                .AccessibleName("Monthly revenue, costs and profit")
                .TestId("charts:line"),

            Section("Column chart", "Grouped by region, then stacked by quarter with each stack's total above it."),
            ColumnChart(() => ByRegion())
                .AxisTitles(null, "Orders")
                .AccessibleName("Orders by region"),
            ColumnChart(() => ByQuarter())
                .Stacked()
                .ValueLabels()
                .AccessibleName("Revenue by quarter and product line"),

            Section("Bar chart", "One series, its values at the bars' tips, with a goal marked."),
            BarChart(() => BySource())
                .ReferenceLine("Goal", 25000)
                .AccessibleName("Visits by source"),

            Section("Scatter chart", "Two series of points; the nearest point to the pointer is the one read."),
            ScatterChart(() => Measurements())
                .AxisTitles("Height (cm)", "Weight (kg)")
                .AccessibleName("Height and weight"),

            Section("Segmented bar", "Parts of a whole: tall, with the shares printed where they fit, and thin."),
            SegmentedBar(() => ByDevice(), tall: true).AccessibleName("Sessions by device"),
            SegmentedBar(() => ByDevice()).AccessibleName("Sessions by device, thin"),

            Section("Sparkline", "A trend in a line of text."),
            Row(
                    Text("Sessions this year").TextStyle(FluentTextStyles.Body),
                    Sparkline(() => Trend()).AccessibleName("Sessions this year"))
                .Gap(12)
                .AlignItems(Align.Center)
        ).Gap(12).Padding(24);

    private static Node Section(string title, string description) => Column(
            Text(title).TextStyle(FluentTextStyles.Subtitle),
            Text(description).Wrap().TextStyle(FluentTextStyles.Body))
        .Gap(4);

    private ChartData Monthly()
    {
        Random random = new(Seed);
        double[] revenue = new double[12], costs = new double[12], profit = new double[12];
        double level = 12000;
        for (int i = 0; i < 12; i++)
        {
            level += random.Next(-1500, 3500);
            revenue[i] = Math.Round(level / 100) * 100;
            costs[i] = Math.Round(level * (0.55 + (random.NextDouble() * 0.15)) / 100) * 100;
            profit[i] = revenue[i] - costs[i];
        }

        return ChartData.Categories(Months,
            new ChartSeries("Revenue", revenue),
            new ChartSeries("Costs", costs),
            new ChartSeries("Profit", profit));
    }

    private ChartData ByRegion()
    {
        Random random = new(Seed * 7);
        return ChartData.Categories(Regions,
            new ChartSeries("2025", Values(random, 4, 250, 550)),
            new ChartSeries("2026", Values(random, 4, 250, 600)));
    }

    private ChartData ByQuarter()
    {
        Random random = new(Seed * 11);
        return ChartData.Categories(Quarters,
            new ChartSeries("Hardware", Values(random, 4, 30, 60)),
            new ChartSeries("Software", Values(random, 4, 20, 45)),
            new ChartSeries("Services", Values(random, 4, 8, 25)));
    }

    private ChartData BySource()
    {
        Random random = new(Seed * 13);
        double[] visits = Values(random, 5, 2000, 50000);
        Array.Sort(visits);
        Array.Reverse(visits);
        return ChartData.Categories(Sources, new ChartSeries("Visits", visits));
    }

    private ChartData Measurements()
    {
        Random random = new(Seed * 17);
        double[] heightsA = Values(random, 14, 150, 185), heightsB = Values(random, 14, 160, 195);
        double[] weightsA = new double[14], weightsB = new double[14];
        for (int i = 0; i < 14; i++)
        {
            weightsA[i] = Math.Round((heightsA[i] - 100) * (0.8 + (random.NextDouble() * 0.3)));
            weightsB[i] = Math.Round((heightsB[i] - 100) * (0.9 + (random.NextDouble() * 0.3)));
        }

        return ChartData.Points(
            new ChartSeries("Group A", heightsA, weightsA),
            new ChartSeries("Group B", heightsB, weightsB));
    }

    private ChartData ByDevice()
    {
        Random random = new(Seed * 19);
        return ChartData.Parts(Devices, [random.Next(300, 500), random.Next(200, 400), random.Next(50, 150), random.Next(10, 40)]);
    }

    private double[] Trend()
    {
        Random random = new(Seed * 23);
        double[] values = new double[20];
        double level = 100;
        for (int i = 0; i < values.Length; i++)
        {
            level += random.Next(-8, 12);
            values[i] = level;
        }

        return values;
    }

    private static double[] Values(Random random, int count, int low, int high)
    {
        double[] values = new double[count];
        for (int i = 0; i < count; i++)
            values[i] = random.Next(low, high);
        return values;
    }
}
