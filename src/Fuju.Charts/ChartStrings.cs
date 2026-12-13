using System.Globalization;
using System.Text;

namespace Fuju.Charts;

/// <summary>
/// The words charts show and read to assistive technology. Replace <see cref="Current"/> with an instance that sets the
/// strings to translate; the others keep their English wording. A chart takes the new strings the next time its data
/// changes.
/// </summary>
public sealed class ChartStrings
{
    private readonly CompositeFormat _point = CompositeFormat.Parse("{0}, {1}: {2}");
    private readonly CompositeFormat _summary = CompositeFormat.Parse("{0} series: {1}.");
    private readonly CompositeFormat _partsSummary = CompositeFormat.Parse("{0} parts: {1}. Total {2}.");
    private readonly CompositeFormat _range = CompositeFormat.Parse("From {0} to {1}.");
    private readonly CompositeFormat _valueRange = CompositeFormat.Parse("Values from {0} to {1}.");
    private readonly CompositeFormat _part = CompositeFormat.Parse("{0}: {1}");
    private readonly CompositeFormat _share = CompositeFormat.Parse("{0} ({1})");
    private readonly CompositeFormat _xy = CompositeFormat.Parse("{0} {1}");

    /// <summary>The strings in use.</summary>
    public static ChartStrings Current { get; set; } = new();

    /// <summary>What a screen reader calls a line chart (<c>"Line chart"</c>).</summary>
    public string LineChart { get; init; } = "Line chart";

    /// <summary>What a screen reader calls a column chart (<c>"Column chart"</c>).</summary>
    public string ColumnChart { get; init; } = "Column chart";

    /// <summary>What a screen reader calls a bar chart (<c>"Bar chart"</c>).</summary>
    public string BarChart { get; init; } = "Bar chart";

    /// <summary>What a screen reader calls a scatter chart (<c>"Scatter chart"</c>).</summary>
    public string ScatterChart { get; init; } = "Scatter chart";

    /// <summary>What a screen reader calls a segmented bar (<c>"Segmented bar"</c>).</summary>
    public string SegmentedBar { get; init; } = "Segmented bar";

    /// <summary>What a screen reader calls a sparkline (<c>"Sparkline"</c>).</summary>
    public string Sparkline { get; init; } = "Sparkline";

    /// <summary>
    /// The value read for the point under the keyboard or the pointer, with the series as <c>{0}</c>, the category or x
    /// position as <c>{1}</c> and the value as <c>{2}</c> (<c>"{0}, {1}: {2}"</c>).
    /// </summary>
    public string Point
    {
        get => _point.Format;
        init => _point = CompositeFormat.Parse(value);
    }

    /// <summary>
    /// The start of a chart's description, with the number of series as <c>{0}</c> and their names as <c>{1}</c>
    /// (<c>"{0} series: {1}."</c>); the ranges of the positions and the values follow it.
    /// </summary>
    public string Summary
    {
        get => _summary.Format;
        init => _summary = CompositeFormat.Parse(value);
    }

    /// <summary>
    /// A segmented bar's description, with the number of parts as <c>{0}</c>, their names as <c>{1}</c> and the whole as
    /// <c>{2}</c> (<c>"{0} parts: {1}. Total {2}."</c>).
    /// </summary>
    public string PartsSummary
    {
        get => _partsSummary.Format;
        init => _partsSummary = CompositeFormat.Parse(value);
    }

    /// <summary>The range of the positions in the description, with the first as <c>{0}</c> and the last as <c>{1}</c> (<c>"From {0} to {1}."</c>).</summary>
    public string Range
    {
        get => _range.Format;
        init => _range = CompositeFormat.Parse(value);
    }

    /// <summary>The range of the values in the description, with the least as <c>{0}</c> and the greatest as <c>{1}</c> (<c>"Values from {0} to {1}."</c>).</summary>
    public string ValueRange
    {
        get => _valueRange.Format;
        init => _valueRange = CompositeFormat.Parse(value);
    }

    /// <summary>The value read for a part of a segmented bar, with its name as <c>{0}</c> and its amount and share as <c>{1}</c> (<c>"{0}: {1}"</c>).</summary>
    public string Part
    {
        get => _part.Format;
        init => _part = CompositeFormat.Parse(value);
    }

    /// <summary>What a missing value reads (<c>"No value"</c>).</summary>
    public string Missing { get; init; } = "No value";

    /// <summary>A part's amount with its share of the whole, as <c>{0}</c> and <c>{1}</c> (<c>"{0} ({1})"</c>).</summary>
    public string AmountAndShare
    {
        get => _share.Format;
        init => _share = CompositeFormat.Parse(value);
    }

    /// <summary>An axis's title before a value, as <c>{0}</c> and <c>{1}</c> (<c>"{0} {1}"</c>), for a scatter chart's points.</summary>
    public string TitledValue
    {
        get => _xy.Format;
        init => _xy = CompositeFormat.Parse(value);
    }

    /// <summary>The separator between names in a list (<c>", "</c>).</summary>
    public string ListSeparator { get; init; } = ", ";

    /// <summary>The table view's toggle (<c>"Table"</c>).</summary>
    public string Table { get; init; } = "Table";

    /// <summary>The header of a table's first column for a chart without categories (<c>"X"</c>).</summary>
    public string XHeader { get; init; } = "X";

    /// <summary>The header of a table's y column for a chart of points without a value axis title (<c>"Y"</c>).</summary>
    public string YHeader { get; init; } = "Y";

    /// <summary>The header of a table's first column over categories (<c>"Category"</c>).</summary>
    public string CategoryHeader { get; init; } = "Category";

    /// <summary>The header of a parts table's amount column (<c>"Amount"</c>).</summary>
    public string AmountHeader { get; init; } = "Amount";

    /// <summary>The header of a parts table's share column (<c>"Share"</c>).</summary>
    public string ShareHeader { get; init; } = "Share";

    /// <summary>The header of the column that names a series in a table of points (<c>"Series"</c>).</summary>
    public string SeriesHeader { get; init; } = "Series";

    /// <summary>The suffixes of compact numbers: thousands, millions, billions, trillions (<c>"K"</c>, <c>"M"</c>, <c>"B"</c>, <c>"T"</c>).</summary>
    public IReadOnlyList<string> CompactSuffixes { get; init; } = ["K", "M", "B", "T"];

    internal string RoleOf(ChartKind kind) => kind switch
    {
        ChartKind.Line => LineChart,
        ChartKind.Column => ColumnChart,
        ChartKind.Bar => BarChart,
        ChartKind.Scatter => ScatterChart,
        _ => SegmentedBar,
    };

    internal string FormatPoint(string series, string at, string value) =>
        string.Format(CultureInfo.CurrentCulture, _point, series, at, value);

    internal string FormatSummary(int count, string names) =>
        string.Format(CultureInfo.CurrentCulture, _summary, count, names);

    internal string FormatPartsSummary(int count, string names, string total) =>
        string.Format(CultureInfo.CurrentCulture, _partsSummary, count, names, total);

    internal string FormatRange(string first, string last) =>
        string.Format(CultureInfo.CurrentCulture, _range, first, last);

    internal string FormatValueRange(string least, string greatest) =>
        string.Format(CultureInfo.CurrentCulture, _valueRange, least, greatest);

    internal string FormatPart(string name, string amount) =>
        string.Format(CultureInfo.CurrentCulture, _part, name, amount);

    internal string FormatAmountAndShare(string amount, string share) =>
        string.Format(CultureInfo.CurrentCulture, _share, amount, share);

    internal string FormatTitled(string? title, string value) =>
        string.IsNullOrEmpty(title) ? value : string.Format(CultureInfo.CurrentCulture, _xy, title, value);
}
