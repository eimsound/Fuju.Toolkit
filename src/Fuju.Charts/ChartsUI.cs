namespace Fuju.Charts;

/// <summary>The charts and their modifiers: <c>using static Fuju.Charts.ChartsUI;</c>.</summary>
/// <remarks>
/// Every chart follows the same method: the colours of <see cref="ChartTokens"/> in a fixed order, a series keeping its
/// colour while others come and go; thin marks (2 px lines, bars at most 24 px thick with a 4 px rounded data end and a
/// square baseline, 2 px of surface between touching marks); hairline gridlines and baseline; round ticks, in full under
/// 10,000 and compact from it; a legend for two or more series; a readout under the pointer and the keyboard; a table
/// view of the same values. Data comes from a tracked function, and the marks move from the old values to the new ones
/// with Fluent's point-to-point motion, or at once when the system asks for reduced motion.
/// </remarks>
public static class ChartsUI
{
    /// <summary>
    /// A line chart: one 2 px line per series over categories, numbers or time
    /// (<see cref="ChartData.Categories"/>, <see cref="ChartData.Numeric"/>, <see cref="ChartData.Time"/>).
    /// </summary>
    /// <param name="data">Reads the data; tracked.</param>
    /// <remarks>
    /// The pointer brings a crosshair that snaps to the nearest x and one readout of every series there; the arrow keys
    /// move along x (left and right) and between series (up and down). Two to four lines are named at their ends where
    /// the ends sit apart. Options: <see cref="Area(ChartNode, bool)"/>, <see cref="Markers(ChartNode, bool)"/>.
    /// </remarks>
    public static ChartNode LineChart(Func<ChartData> data) => Create(ChartKind.Line, data);

    /// <summary>A line chart of fixed data.</summary>
    public static ChartNode LineChart(ChartData data) => LineChart(() => data);

    /// <summary>
    /// A column chart: vertical bars over categories (<see cref="ChartData.Categories"/>), grouped side by side or
    /// <see cref="Stacked(ChartNode, bool)"/>. A single series takes one colour for every bar.
    /// </summary>
    /// <param name="data">Reads the data; tracked.</param>
    /// <remarks>Each bar or segment is a target of its own for the pointer; the arrow keys move between categories (left and right) and series (up and down).</remarks>
    public static ChartNode ColumnChart(Func<ChartData> data) => Create(ChartKind.Column, data);

    /// <summary>A column chart of fixed data.</summary>
    public static ChartNode ColumnChart(ChartData data) => ColumnChart(() => data);

    /// <summary>
    /// A bar chart: horizontal bars over categories, for ranked parts of a whole and for long category names, listed from
    /// the top. Grouped or <see cref="Stacked(ChartNode, bool)"/>; a single series carries its values at the bars' tips.
    /// </summary>
    /// <param name="data">Reads the data; tracked. Give the categories in the order to show them, largest first for a ranking.</param>
    /// <remarks>The arrow keys move between categories (up and down) and series (left and right).</remarks>
    public static ChartNode BarChart(Func<ChartData> data) => Create(ChartKind.Bar, data);

    /// <summary>A bar chart of fixed data.</summary>
    public static ChartNode BarChart(ChartData data) => BarChart(() => data);

    /// <summary>
    /// A scatter chart: points on a numeric x and y (<see cref="ChartData.Points"/>), at most three series, each an 8 px
    /// dot in a 2 px ring of the surface. The pointer reads the nearest point.
    /// </summary>
    /// <param name="data">Reads the data; tracked.</param>
    /// <remarks>Name the axes with <see cref="AxisTitles"/>: a point is read as "Series, Height 170: Weight 65".</remarks>
    public static ChartNode ScatterChart(Func<ChartData> data) => Create(ChartKind.Scatter, data);

    /// <summary>A scatter chart of fixed data.</summary>
    public static ChartNode ScatterChart(ChartData data) => ScatterChart(() => data);

    /// <summary>
    /// A segmented bar: one whole split into at most six parts (<see cref="ChartData.Parts"/>), laid end to end with
    /// their widths in proportion. The thin form is an 8 px bar without text, to read beside figures; the
    /// <paramref name="tall"/> form is 28 px blocks, each printing its share where it fits. A legend names the parts in
    /// order.
    /// </summary>
    /// <param name="data">Reads the parts; tracked.</param>
    /// <param name="tall">Whether to draw the tall form.</param>
    public static ChartNode SegmentedBar(Func<ChartData> data, bool tall = false)
    {
        ChartNode node = Create(ChartKind.SegmentedBar, data);
        node.IsTall = tall;
        return node;
    }

    /// <summary>A segmented bar of fixed parts.</summary>
    public static ChartNode SegmentedBar(ChartData data, bool tall = false) => SegmentedBar(() => data, tall);

    /// <summary>A sparkline: a trend for a stat tile, oldest value first, its current value marked.</summary>
    /// <param name="values">Reads the values; tracked.</param>
    public static SparklineNode Sparkline(Func<IReadOnlyList<double>> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        return new SparklineNode(values);
    }

    /// <summary>A sparkline of fixed values.</summary>
    public static SparklineNode Sparkline(IReadOnlyList<double> values) => Sparkline(() => values);

    /// <summary>
    /// A table of a chart's data in Fuju's table view: a row per category or x (a column per series), per point, or per
    /// part with its share. A chart shows the same table with its toggle; this one stands on its own, beside a chart
    /// whose toggle is off.
    /// </summary>
    /// <param name="data">Reads the data; tracked.</param>
    /// <param name="format">Writes a value; <c>1,284.5</c> as the region writes it by default.</param>
    /// <param name="references">Reference lines to add as columns.</param>
    public static Node DataTable(Func<ChartData> data, Func<double, string>? format = null, params ChartReferenceLine[] references)
    {
        ArgumentNullException.ThrowIfNull(data);
        ChartTable.TableOptions options = new(format is null ? ChartScale.Full : (value, _) => format(value), references, null, null);
        return ChartTable.Build(data, () => options);
    }

    private static ChartNode Create(ChartKind kind, Func<ChartData> data)
    {
        ArgumentNullException.ThrowIfNull(data);
        return new ChartNode(kind, data);
    }

    // ---- Modifiers ----

    /// <summary>Stacks a column or bar chart's series in one bar per category, 2 px of surface between segments.</summary>
    public static ChartNode Stacked(this ChartNode chart, bool stacked = true)
    {
        ArgumentNullException.ThrowIfNull(chart);
        chart.IsStacked = stacked;
        return chart;
    }

    /// <summary>Washes the area under each line of a line chart in its colour, at a tenth of its opacity.</summary>
    public static ChartNode Area(this ChartNode chart, bool area = true)
    {
        ArgumentNullException.ThrowIfNull(chart);
        chart.ShowsArea = area;
        return chart;
    }

    /// <summary>Marks each point of a line chart with an 8 px marker (always shown in high contrast, one shape per series).</summary>
    public static ChartNode Markers(this ChartNode chart, bool markers = true)
    {
        ArgumentNullException.ThrowIfNull(chart);
        chart.ShowsMarkers = markers;
        return chart;
    }

    /// <summary>Prints each bar's value at its end (a stack's total), or stops it.</summary>
    public static ChartNode ValueLabels(this ChartNode chart, bool labels = true)
    {
        ArgumentNullException.ThrowIfNull(chart);
        chart.ShowsValueLabels = labels;
        return chart;
    }

    /// <summary>Names two to four lines at their ends where they sit apart (on by default), or stops it.</summary>
    public static ChartNode EndLabels(this ChartNode chart, bool labels = true)
    {
        ArgumentNullException.ThrowIfNull(chart);
        chart.ShowsEndLabels = labels;
        return chart;
    }

    /// <summary>Shows the legend (the default) or hides it, where something else names the series.</summary>
    public static ChartNode Legend(this ChartNode chart, bool legend = true)
    {
        ArgumentNullException.ThrowIfNull(chart);
        chart.ShowsLegend = legend;
        return chart;
    }

    /// <summary>Offers the table view's toggle (the default) or leaves it out, where the application shows the values another way.</summary>
    public static ChartNode TableToggle(this ChartNode chart, bool toggle = true)
    {
        ArgumentNullException.ThrowIfNull(chart);
        chart.ShowsTableToggle = toggle;
        return chart;
    }

    /// <summary>Writes values in the readout, the table, value labels and the description with a format of the application's: <c>.Format(v =&gt; v.ToString("C0"))</c>.</summary>
    public static ChartNode Format(this ChartNode chart, Func<double, string> format)
    {
        ArgumentNullException.ThrowIfNull(chart);
        chart.ValueFormat = format;
        return chart;
    }

    /// <summary>
    /// Writes values with a format of the application's that follows the chart's language and region:
    /// <c>.Format((v, locale) =&gt; v.ToString("N0", locale.Numbers) + " km")</c>.
    /// </summary>
    public static ChartNode Format(this ChartNode chart, Func<double, UiLocale, string> format)
    {
        ArgumentNullException.ThrowIfNull(chart);
        ArgumentNullException.ThrowIfNull(format);
        chart.FormatValues(format);
        return chart;
    }

    /// <summary>
    /// Names the axes: the horizontal axis's title at its end, the vertical axis's above it at its start (a bar chart's
    /// categories are its vertical axis). A scatter chart reads its points with them.
    /// </summary>
    /// <param name="chart">The chart.</param>
    /// <param name="x">The title of the categories' or x axis, or <see langword="null"/>.</param>
    /// <param name="value">The title of the value axis, or <see langword="null"/>.</param>
    public static ChartNode AxisTitles(this ChartNode chart, string? x, string? value)
    {
        ArgumentNullException.ThrowIfNull(chart);
        chart.XAxisTitle = x;
        chart.ValueAxisTitle = value;
        return chart;
    }

    /// <summary>
    /// Adds a reference line (a target, a limit, an average): 1.5 px dashed in the secondary text colour across the plot, over
    /// bars and under lines, ending in its name and value, which the readout and the table carry too.
    /// </summary>
    public static ChartNode ReferenceLine(this ChartNode chart, string name, double value)
    {
        ArgumentNullException.ThrowIfNull(chart);
        chart.AddReferenceLine(new ChartReferenceLine(name, value));
        return chart;
    }
}
