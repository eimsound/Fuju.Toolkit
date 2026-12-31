namespace Fuju.Charts;

/// <summary>
/// What a chart shows, worked out once per change of its data or its language: the series with their slots, their values, and every
/// string the chart draws or reads out (labels, values, the readout of each point, the description). Nothing is
/// formatted while painting.
/// </summary>
internal sealed class ChartModel
{
    public static readonly ChartModel Empty = new();

    private ChartModel()
    {
        Data = ChartData.Categories([]);
        Names = [];
        Slots = [];
        Values = [];
        ValueTexts = [];
        PointTexts = [];
        PositionLabels = [];
        Summary = "";
    }

    public ChartData Data { get; private init; }

    public ChartXKind XKind => Data.Kind;

    public int SeriesCount => Names.Length;

    /// <summary>Positions along x shared by every series (categories, x values; one for parts; zero for points).</summary>
    public int Count { get; private init; }

    public string[] Names { get; private init; }

    /// <summary>Each series' colour slot, from 1 to 8.</summary>
    public int[] Slots { get; private init; }

    /// <summary>The values, by series then position (for points, the y values).</summary>
    public double[][] Values { get; private init; }

    /// <summary>The x values of points, by series; for line charts over numbers or time, every row is the data's x.</summary>
    public double[][]? Xs { get; private init; }

    /// <summary>Points by series in increasing x, for the keyboard.</summary>
    public int[][]? Order { get; private init; }

    /// <summary>Each value formatted, by series then position.</summary>
    public string[][] ValueTexts { get; private init; }

    /// <summary>The x of each point formatted (points only), by series then position.</summary>
    public string[][]? XTexts { get; private init; }

    /// <summary>What assistive technology reads for each point: "Series, Category: value".</summary>
    public string[][] PointTexts { get; private init; }

    /// <summary>The name of each position: a category, a formatted x or moment; the tooltip's header.</summary>
    public string[] PositionLabels { get; private init; }

    /// <summary>Parts: each part's share of the whole, formatted.</summary>
    public string[]? ShareTexts { get; private init; }

    /// <summary>Parts: each part's amount in the method's compact form, as a tall bar prints it.</summary>
    public string[]? CompactTexts { get; private init; }

    /// <summary>Parts: the sum of the parts.</summary>
    public double Total { get; private init; }

    /// <summary>The chart's description: its series and ranges.</summary>
    public string Summary { get; private init; }

    /// <summary>The reference lines' values formatted, in the order the chart has them.</summary>
    public string[] ReferenceTexts { get; private init; } = [];

    /// <summary>What each reference line reads at its end: its name and its value.</summary>
    public string[] ReferenceLabels { get; private init; } = [];

    /// <summary>The index of the point at a place in reading order: along x for points, else as the data gives them.</summary>
    public int IndexAt(int series, int place) => Order is { } order ? order[series][place] : place;

    /// <summary>The place of a point in reading order.</summary>
    public int PlaceOf(int series, int index) => Order is { } order ? Array.IndexOf(order[series], index) : index;

    private ChartStrings Strings { get; init; } = new();

    /// <summary>What a point's position reads as: its category, x or moment.</summary>
    public string PositionName(int series, int index) => XTexts is { } x ? x[series][index] : PositionLabels[index];

    /// <summary>A point's name for assistive technology: its series and position, or a part's name.</summary>
    public string PointName(int series, int index) => XKind == ChartXKind.Parts
        ? Names[series]
        : Names[series] + Strings.ListSeparator + PositionName(series, index);

    /// <summary>A point's value for assistive technology; a part's with its share.</summary>
    public string PointValue(int series, int index) => XKind switch
    {
        ChartXKind.Parts => Strings.FormatAmountAndShare(ValueTexts[series][index], ShareTexts![series]),
        ChartXKind.Points => Strings.FormatTitled(ValueTitle, ValueTexts[series][index]),
        _ => ValueTexts[series][index],
    };

    /// <summary>The range of a series' values from one place in reading order up to another, in words; nothing where all are missing.</summary>
    public string? DescribeValues(int series, int from, int to, Func<double, string> format)
    {
        double low = double.PositiveInfinity, high = double.NegativeInfinity;
        for (int place = from; place < to; place++)
        {
            double v = Values[series][IndexAt(series, place)];
            if (double.IsNaN(v))
                continue;
            low = Math.Min(low, v);
            high = Math.Max(high, v);
        }

        return low <= high ? Strings.FormatValueRange(format(low), format(high)) : null;
    }

    /// <summary>The value axis's title, which points read their value with.</summary>
    private string? ValueTitle { get; init; }

    /// <summary>Which kinds of data a chart takes, and how many series.</summary>
    public static void Validate(ChartKind kind, ChartData data)
    {
        switch (kind)
        {
            case ChartKind.Line when data.Kind is not (ChartXKind.Category or ChartXKind.Numeric or ChartXKind.Time):
                throw new ArgumentException("A line chart takes series over categories, numbers or time.", nameof(data));
            case ChartKind.Column or ChartKind.Bar when data.Kind != ChartXKind.Category:
                throw new ArgumentException("A column or bar chart takes series over categories.", nameof(data));
            case ChartKind.Scatter when data.Kind != ChartXKind.Points:
                throw new ArgumentException("A scatter chart takes series of points (ChartData.Points).", nameof(data));
            case ChartKind.Scatter when data.Series.Count > 3:
                throw new ArgumentException("A scatter chart shows at most three series: past three, any two colours can sit side by side and no palette keeps them apart. Fold the rest into \"Other\" or show several charts.", nameof(data));
            case ChartKind.SegmentedBar when data.Kind != ChartXKind.Parts:
                throw new ArgumentException("A segmented bar takes the parts of one whole (ChartData.Parts).", nameof(data));
            case ChartKind.SegmentedBar when data.Series.Count > 6:
                throw new ArgumentException("A segmented bar shows at most six parts: fold the tail into \"Other\", or show ranked bars.", nameof(data));
        }
    }

    /// <summary>
    /// Gives each series a colour slot: its own if it names one, else the slot a series of the same name had (so that a
    /// series keeps its colour while others come and go), else the lowest slot that no series shown or remembered holds.
    /// </summary>
    public static int[] AssignSlots(IReadOnlyList<ChartSeries> series, Dictionary<string, int> remembered)
    {
        int[] slots = new int[series.Count];
        Span<bool> used = stackalloc bool[ChartTokens.SlotCount + 1];
        for (int i = 0; i < slots.Length; i++)
        {
            if (series[i].Slot > 0 && !used[series[i].Slot])
            {
                slots[i] = series[i].Slot;
                used[slots[i]] = true;
            }
        }

        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] == 0 && remembered.TryGetValue(series[i].Name, out int slot) && !used[slot])
            {
                slots[i] = slot;
                used[slot] = true;
            }
        }

        Span<bool> claimed = stackalloc bool[ChartTokens.SlotCount + 1];
        foreach (int slot in remembered.Values)
            claimed[slot] = true;
        for (int i = 0; i < slots.Length; i++)
        {
            if (slots[i] != 0)
                continue;
            int free = 0;
            for (int s = 1; s <= ChartTokens.SlotCount && free == 0; s++)
            {
                if (!used[s] && !claimed[s])
                    free = s;
            }

            for (int s = 1; s <= ChartTokens.SlotCount && free == 0; s++)
            {
                if (!used[s])
                    free = s;
            }

            slots[i] = free;
            used[free] = true;
        }

        for (int i = 0; i < slots.Length; i++)
            remembered[series[i].Name] = slots[i];
        return slots;
    }

    public static ChartModel Build(ChartKind kind, ChartData data, Dictionary<string, int> slotMemory, Func<double, string> format,
        IReadOnlyList<ChartReferenceLine> references, string? xTitle, string? yTitle, ChartStrings strings, UiLocale locale)
    {
        Validate(kind, data);
        int seriesCount = data.Series.Count;
        int[] slots = AssignSlots(data.Series, slotMemory);
        string[] names = new string[seriesCount];
        double[][] values = new double[seriesCount][];
        string[][] valueTexts = new string[seriesCount][];
        string[][] pointTexts = new string[seriesCount][];
        for (int s = 0; s < seriesCount; s++)
        {
            ChartSeries series = data.Series[s];
            names[s] = series.Name;
            values[s] = new double[series.Values.Count];
            valueTexts[s] = new string[series.Values.Count];
            pointTexts[s] = new string[series.Values.Count];
            for (int i = 0; i < values[s].Length; i++)
            {
                double v = series.Values[i];
                values[s][i] = v;
                valueTexts[s][i] = double.IsNaN(v) ? strings.Missing : format(v);
            }
        }

        string[] referenceTexts = new string[references.Count];
        string[] referenceLabels = new string[references.Count];
        for (int r = 0; r < referenceTexts.Length; r++)
        {
            referenceTexts[r] = format(references[r].Value);
            referenceLabels[r] = strings.FormatTitled(references[r].Name, referenceTexts[r]);
        }

        int count = data.Count;
        string[] positions = new string[count];
        double[][]? xs = null;
        string[][]? xTexts = null;
        int[][]? order = null;
        string[]? shares = null;
        string[]? compact = null;
        double total = 0;
        switch (data.Kind)
        {
            case ChartXKind.Category:
                for (int i = 0; i < count; i++)
                    positions[i] = data.CategoryNames[i];
                break;
            case ChartXKind.Numeric:
            case ChartXKind.Time:
                double[] x = new double[count];
                for (int i = 0; i < count; i++)
                {
                    x[i] = data.X[i];
                    positions[i] = data.Kind == ChartXKind.Time ? ChartScale.TimeLabel(x[i], locale) : format(x[i]);
                }

                xs = new double[seriesCount][];
                for (int s = 0; s < seriesCount; s++)
                    xs[s] = x;
                break;
            case ChartXKind.Points:
                xs = new double[seriesCount][];
                xTexts = new string[seriesCount][];
                order = new int[seriesCount][];
                for (int s = 0; s < seriesCount; s++)
                {
                    IReadOnlyList<double> px = data.Series[s].X!;
                    xs[s] = new double[px.Count];
                    xTexts[s] = new string[px.Count];
                    order[s] = new int[px.Count];
                    for (int i = 0; i < px.Count; i++)
                    {
                        xs[s][i] = px[i];
                        xTexts[s][i] = strings.FormatTitled(xTitle, format(px[i]));
                        order[s][i] = i;
                    }

                    double[] keys = xs[s];
                    Array.Sort(order[s], (a, b) => keys[a].CompareTo(keys[b]));
                }

                break;
            case ChartXKind.Parts:
                positions[0] = "";
                for (int s = 0; s < seriesCount; s++)
                    total += values[s][0];
                shares = new string[seriesCount];
                compact = new string[seriesCount];
                for (int s = 0; s < seriesCount; s++)
                {
                    shares[s] = ChartScale.Share(total > 0 ? values[s][0] / total : 0, strings, locale);
                    compact[s] = ChartScale.Compact(values[s][0], strings, locale);
                }

                break;
        }

        for (int s = 0; s < seriesCount; s++)
        {
            for (int i = 0; i < values[s].Length; i++)
            {
                pointTexts[s][i] = data.Kind switch
                {
                    ChartXKind.Points => strings.FormatPoint(names[s], xTexts![s][i], strings.FormatTitled(yTitle, valueTexts[s][i])),
                    ChartXKind.Parts => strings.FormatPart(names[s], strings.FormatAmountAndShare(valueTexts[s][0], shares![s])),
                    _ => strings.FormatPoint(names[s], positions[i], valueTexts[s][i]),
                };
            }
        }

        return new ChartModel
        {
            Data = data,
            Strings = strings,
            ValueTitle = yTitle,
            Count = count,
            Names = names,
            Slots = slots,
            Values = values,
            Xs = xs,
            Order = order,
            ValueTexts = valueTexts,
            XTexts = xTexts,
            PointTexts = pointTexts,
            PositionLabels = positions,
            ShareTexts = shares,
            CompactTexts = compact,
            Total = total,
            ReferenceTexts = referenceTexts,
            ReferenceLabels = referenceLabels,
            Summary = Describe(data, names, values, positions, format, total, strings, locale),
        };
    }

    private static string Describe(ChartData data, string[] names, double[][] values, string[] positions, Func<double, string> format,
        double total, ChartStrings strings, UiLocale locale)
    {
        string list = string.Join(strings.ListSeparator, names);
        if (data.Kind == ChartXKind.Parts)
            return strings.FormatPartsSummary(names.Length, list, format(total), locale);

        double low = double.PositiveInfinity, high = double.NegativeInfinity;
        foreach (double[] row in values)
        {
            foreach (double v in row)
            {
                if (double.IsNaN(v))
                    continue;
                low = Math.Min(low, v);
                high = Math.Max(high, v);
            }
        }

        string summary = strings.FormatSummary(names.Length, list, locale);
        if (positions.Length > 1)
            summary = ChartStrings.Sentences(summary, strings.FormatRange(positions[0], positions[^1]));
        if (low <= high)
            summary = ChartStrings.Sentences(summary, strings.FormatValueRange(format(low), format(high)));
        return summary;
    }
}
