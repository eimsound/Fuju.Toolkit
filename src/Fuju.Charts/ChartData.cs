namespace Fuju.Charts;

/// <summary>What a chart's horizontal positions are: named categories, numbers, moments in time, or none of them.</summary>
public enum ChartXKind
{
    /// <summary>Named categories, evenly spaced in the order given (<see cref="ChartData.Categories"/>).</summary>
    Category,

    /// <summary>Numbers on a linear axis (<see cref="ChartData.Numeric"/>).</summary>
    Numeric,

    /// <summary>Moments in time on a linear axis (<see cref="ChartData.Time"/>).</summary>
    Time,

    /// <summary>Each series has x values of its own: the points of a scatter chart (<see cref="ChartData.Points"/>).</summary>
    Points,

    /// <summary>One whole split into parts, each a series with one value (<see cref="ChartData.Parts"/>).</summary>
    Parts,
}

/// <summary>
/// A named series of values: one value per category or x position, or, for a scatter chart, points of its own. A value
/// that is <see cref="double.NaN"/> is missing: a line breaks there and no bar is drawn.
/// </summary>
public sealed class ChartSeries
{
    /// <summary>A series with one value per category or x position of its chart's data.</summary>
    /// <param name="name">The series' name, shown in the legend, the tooltip and the table, and read to assistive technology.</param>
    /// <param name="values">The values, in the order of the data's categories or x positions.</param>
    public ChartSeries(string name, IReadOnlyList<double> values)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(values);
        Name = name;
        Values = values;
    }

    /// <summary>A series of points, each with an x and a y value, for a scatter chart.</summary>
    /// <param name="name">The series' name.</param>
    /// <param name="x">The points' x values.</param>
    /// <param name="y">The points' y values, as many as <paramref name="x"/>.</param>
    public ChartSeries(string name, IReadOnlyList<double> x, IReadOnlyList<double> y)
        : this(name, y)
    {
        ArgumentNullException.ThrowIfNull(x);
        if (x.Count != y.Count)
            throw new ArgumentException("A series of points has as many x values as y values.", nameof(x));
        X = x;
    }

    /// <summary>The series' name. It identifies the series: a series keeps its colour slot while a series of the same name is shown.</summary>
    public string Name { get; }

    /// <summary>The values: one per category or x position, or the points' y values.</summary>
    public IReadOnlyList<double> Values { get; }

    /// <summary>The points' x values, for a series of points; <see langword="null"/> otherwise.</summary>
    public IReadOnlyList<double>? X { get; }

    /// <summary>
    /// The colour slot the series takes, from 1 to <see cref="ChartTokens.SlotCount"/>, or 0 (the default) for the chart to
    /// assign one: a new series takes the lowest slot no series on the chart holds, and keeps it while it is shown.
    /// </summary>
    public int Slot
    {
        get;
        init
        {
            ArgumentOutOfRangeException.ThrowIfLessThan(value, 0);
            ArgumentOutOfRangeException.ThrowIfGreaterThan(value, ChartTokens.SlotCount);
            field = value;
        }
    }
}

/// <summary>
/// The data a chart shows: its series and what their values stand at (categories, numbers or times), or the parts of a
/// whole. Make one with <see cref="Categories"/>, <see cref="Numeric"/>, <see cref="Time"/>, <see cref="Points"/> or
/// <see cref="Parts"/>; a chart reads it from a tracked function and animates from the data before to the data after.
/// </summary>
public sealed class ChartData
{
    private ChartData(ChartXKind kind, IReadOnlyList<string>? categories, IReadOnlyList<double>? x, ChartSeries[] series)
    {
        Kind = kind;
        CategoryNames = categories ?? [];
        X = x ?? [];
        Series = series;
        int count = kind switch
        {
            ChartXKind.Category => CategoryNames.Count,
            ChartXKind.Numeric or ChartXKind.Time => X.Count,
            _ => -1,
        };
        HashSet<string> names = new(StringComparer.Ordinal);
        foreach (ChartSeries s in series)
        {
            ArgumentNullException.ThrowIfNull(s);
            if (!names.Add(s.Name))
                throw new ArgumentException($"Two series are named \"{s.Name}\": a series' name identifies it.", nameof(series));
            if (count >= 0 && s.Values.Count != count)
                throw new ArgumentException($"The series \"{s.Name}\" has {s.Values.Count} values for {count} positions.", nameof(series));
            if (kind == ChartXKind.Points && s.X is null)
                throw new ArgumentException($"The series \"{s.Name}\" has no x values: a scatter chart's series are made of points.", nameof(series));
        }

        if (series.Length > ChartTokens.SlotCount)
            throw new ArgumentException($"A chart shows at most {ChartTokens.SlotCount} series, one per colour slot: fold the rest into \"Other\" or show several charts.", nameof(series));
    }

    /// <summary>What the horizontal positions are.</summary>
    public ChartXKind Kind { get; }

    /// <summary>The categories' names, for <see cref="ChartXKind.Category"/>; empty otherwise.</summary>
    public IReadOnlyList<string> CategoryNames { get; }

    /// <summary>
    /// The x positions, for <see cref="ChartXKind.Numeric"/>, and for <see cref="ChartXKind.Time"/> as days since
    /// 0001-01-01 (<see cref="DateTime.Ticks"/> over <see cref="TimeSpan.TicksPerDay"/>); empty otherwise.
    /// </summary>
    public IReadOnlyList<double> X { get; }

    /// <summary>The series, in the order the legend lists them.</summary>
    public IReadOnlyList<ChartSeries> Series { get; }

    /// <summary>How many positions there are along x: categories, x values, or one for parts. Zero for points.</summary>
    public int Count => Kind switch
    {
        ChartXKind.Category => CategoryNames.Count,
        ChartXKind.Numeric or ChartXKind.Time => X.Count,
        ChartXKind.Parts => 1,
        _ => 0,
    };

    /// <summary>Series over named categories: <c>ChartData.Categories(["Q1", "Q2"], new ChartSeries("Sales", [4, 6]))</c>.</summary>
    /// <param name="categories">The categories' names, in order.</param>
    /// <param name="series">The series, each with one value per category.</param>
    public static ChartData Categories(IReadOnlyList<string> categories, params ReadOnlySpan<ChartSeries> series)
    {
        ArgumentNullException.ThrowIfNull(categories);
        return new ChartData(ChartXKind.Category, categories, null, series.ToArray());
    }

    /// <summary>Series over numeric x positions, for a line chart on a linear axis.</summary>
    /// <param name="x">The x positions, in increasing order.</param>
    /// <param name="series">The series, each with one value per x position.</param>
    public static ChartData Numeric(IReadOnlyList<double> x, params ReadOnlySpan<ChartSeries> series)
    {
        ArgumentNullException.ThrowIfNull(x);
        return new ChartData(ChartXKind.Numeric, null, x, series.ToArray());
    }

    /// <summary>Series over moments in time, for a line chart on a time axis.</summary>
    /// <param name="x">The moments, in increasing order.</param>
    /// <param name="series">The series, each with one value per moment.</param>
    public static ChartData Time(IReadOnlyList<DateTime> x, params ReadOnlySpan<ChartSeries> series)
    {
        ArgumentNullException.ThrowIfNull(x);
        double[] days = new double[x.Count];
        for (int i = 0; i < days.Length; i++)
            days[i] = (double)x[i].Ticks / TimeSpan.TicksPerDay;
        return new ChartData(ChartXKind.Time, null, days, series.ToArray());
    }

    /// <summary>Series of points, each made with <see cref="ChartSeries(string, IReadOnlyList{double}, IReadOnlyList{double})"/>, for a scatter chart.</summary>
    /// <param name="series">The series of points.</param>
    public static ChartData Points(params ReadOnlySpan<ChartSeries> series) =>
        new(ChartXKind.Points, null, null, series.ToArray());

    /// <summary>One whole split into named parts, for a segmented bar: each part is a series with one value.</summary>
    /// <param name="names">The parts' names, in the order the bar shows them.</param>
    /// <param name="values">The parts' amounts, none negative.</param>
    public static ChartData Parts(IReadOnlyList<string> names, IReadOnlyList<double> values)
    {
        ArgumentNullException.ThrowIfNull(names);
        ArgumentNullException.ThrowIfNull(values);
        if (names.Count != values.Count)
            throw new ArgumentException("Each part has a name and an amount.", nameof(values));
        var series = new ChartSeries[names.Count];
        for (int i = 0; i < series.Length; i++)
        {
            if (values[i] < 0)
                throw new ArgumentException($"The part \"{names[i]}\" is negative: a part of a whole is zero or more.", nameof(values));
            series[i] = new ChartSeries(names[i], [values[i]]);
        }

        return new ChartData(ChartXKind.Parts, null, null, series);
    }
}

/// <summary>A reference line: a target, a limit or an average, drawn across the plot and named at its end.</summary>
public readonly struct ChartReferenceLine
{
    /// <summary>A reference line.</summary>
    /// <param name="name">What the line is ("Target"), shown at its end, in the tooltip and in the table.</param>
    /// <param name="value">Where it is on the value axis.</param>
    public ChartReferenceLine(string name, double value)
    {
        ArgumentNullException.ThrowIfNull(name);
        Name = name;
        Value = value;
    }

    /// <summary>What the line is, shown at its end, in the tooltip and in the table.</summary>
    public string Name { get; }

    /// <summary>Where it is on the value axis.</summary>
    public double Value { get; }
}
