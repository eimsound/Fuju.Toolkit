using System.Globalization;
using System.Text;

namespace Fuju.Charts;

/// <summary>
/// The words charts show and read to assistive technology.
/// They follow the interface language. An application changes one string by adding <c>Fuju.Charts.</c> and its name to
/// its own <c>FujuStrings</c> table, or all of them by setting <see cref="Current"/>.
/// </summary>
public sealed class ChartStrings
{
    private readonly CompositeFormat? _point;
    private readonly CompositeFormat? _summary;
    private readonly CompositeFormat? _partsSummary;
    private readonly CompositeFormat? _range;
    private readonly CompositeFormat? _valueRange;
    private readonly CompositeFormat? _part;
    private readonly CompositeFormat? _share;
    private readonly CompositeFormat? _xy;
    private readonly CompositeFormat? _percent;
    private static readonly double[] s_thousands = [1e3, 1e6, 1e9, 1e12];
    private IReadOnlyList<string>? _suffixes;
    private CompactUnit[]? _units;

    private static readonly ComponentStrings<ChartStrings> s_strings = new(static locale => new ChartStrings(locale));
    private readonly ComponentText.Snapshot _text;

    /// <summary>A table of the application's own. The strings its initializer leaves out keep their English wording.</summary>
    public ChartStrings()
    {
    }

    private ChartStrings(UiLocale locale) => _text = ComponentText.For(locale);

    /// <summary>
    /// The strings in use: the component's translation for the subtree that reads them, following a change of language.
    /// Setting a table replaces them for every language, in what is already open too.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static ChartStrings Current
    {
        get => s_strings.Current;
        set => s_strings.Current = value;
    }

    /// <summary>Goes back to the component's translations after a table was set.</summary>
    public static void UseLocale() => s_strings.UseLocale();

    internal static ChartStrings At(Node node) => s_strings.At(node);

    /// <summary>What a screen reader calls a line chart (<c>"Line chart"</c>).</summary>
    public string LineChart { get => field ?? _text.LineChart; init; }

    /// <summary>What a screen reader calls a column chart (<c>"Column chart"</c>).</summary>
    public string ColumnChart { get => field ?? _text.ColumnChart; init; }

    /// <summary>What a screen reader calls a bar chart (<c>"Bar chart"</c>).</summary>
    public string BarChart { get => field ?? _text.BarChart; init; }

    /// <summary>What a screen reader calls a scatter chart (<c>"Scatter chart"</c>).</summary>
    public string ScatterChart { get => field ?? _text.ScatterChart; init; }

    /// <summary>What a screen reader calls a segmented bar (<c>"Segmented bar"</c>).</summary>
    public string SegmentedBar { get => field ?? _text.SegmentedBar; init; }

    /// <summary>What a screen reader calls a sparkline (<c>"Sparkline"</c>).</summary>
    public string Sparkline { get => field ?? _text.Sparkline; init; }

    /// <summary>
    /// The value read for the point under the keyboard or the pointer, with the series as <c>{0}</c>, the category or x
    /// position as <c>{1}</c> and the value as <c>{2}</c> (<c>"{0}, {1}: {2}"</c>).
    /// </summary>
    public string Point
    {
        get => _point?.Format ?? _text.Point("{0}", "{1}", "{2}");
        init => _point = CompositeFormat.Parse(value);
    }

    /// <summary>
    /// The start of a chart's description, with the number of series as <c>{0}</c> and their names as <c>{1}</c>
    /// (<c>"{0} series: {1}."</c>); the ranges of the positions and the values follow it.
    /// </summary>
    public string Summary
    {
        get => _summary?.Format ?? _text.Summary(100, "{0}", "{1}");
        init => _summary = CompositeFormat.Parse(value);
    }

    /// <summary>
    /// A segmented bar's description, with the number of parts as <c>{0}</c>, their names as <c>{1}</c> and the whole as
    /// <c>{2}</c> (<c>"{0} parts: {1}. Total {2}."</c>).
    /// </summary>
    public string PartsSummary
    {
        get => _partsSummary?.Format ?? _text.PartsSummary(100, "{0}", "{1}", "{2}");
        init => _partsSummary = CompositeFormat.Parse(value);
    }

    /// <summary>The range of the positions in the description, with the first as <c>{0}</c> and the last as <c>{1}</c> (<c>"From {0} to {1}."</c>).</summary>
    public string Range
    {
        get => _range?.Format ?? _text.Range("{0}", "{1}");
        init => _range = CompositeFormat.Parse(value);
    }

    /// <summary>The range of the values in the description, with the least as <c>{0}</c> and the greatest as <c>{1}</c> (<c>"Values from {0} to {1}."</c>).</summary>
    public string ValueRange
    {
        get => _valueRange?.Format ?? _text.ValueRange("{0}", "{1}");
        init => _valueRange = CompositeFormat.Parse(value);
    }

    /// <summary>The value read for a part of a segmented bar, with its name as <c>{0}</c> and its amount and share as <c>{1}</c> (<c>"{0}: {1}"</c>).</summary>
    public string Part
    {
        get => _part?.Format ?? _text.Part("{0}", "{1}");
        init => _part = CompositeFormat.Parse(value);
    }

    /// <summary>What a missing value reads (<c>"No value"</c>).</summary>
    public string Missing { get => field ?? _text.Missing; init; }

    /// <summary>A part's amount with its share of the whole, as <c>{0}</c> and <c>{1}</c> (<c>"{0} ({1})"</c>).</summary>
    public string AmountAndShare
    {
        get => _share?.Format ?? _text.AmountAndShare("{0}", "{1}");
        init => _share = CompositeFormat.Parse(value);
    }

    /// <summary>An axis's title before a value, as <c>{0}</c> and <c>{1}</c> (<c>"{0} {1}"</c>), for a scatter chart's points.</summary>
    public string TitledValue
    {
        get => _xy?.Format ?? _text.TitledValue("{0}", "{1}");
        init => _xy = CompositeFormat.Parse(value);
    }

    /// <summary>The separator between names in a list (<c>", "</c>).</summary>
    public string ListSeparator { get => field ?? _text.ListSeparator; init; }

    /// <summary>The table view's toggle (<c>"Table"</c>).</summary>
    public string Table { get => field ?? _text.Table; init; }

    /// <summary>The header of a table's first column for a chart without categories (<c>"X"</c>).</summary>
    public string XHeader { get => field ?? _text.XHeader; init; }

    /// <summary>The header of a table's y column for a chart of points without a value axis title (<c>"Y"</c>).</summary>
    public string YHeader { get => field ?? _text.YHeader; init; }

    /// <summary>The header of a table's first column over categories (<c>"Category"</c>).</summary>
    public string CategoryHeader { get => field ?? _text.CategoryHeader; init; }

    /// <summary>The header of a parts table's amount column (<c>"Amount"</c>).</summary>
    public string AmountHeader { get => field ?? _text.AmountHeader; init; }

    /// <summary>The header of a parts table's share column (<c>"Share"</c>).</summary>
    public string ShareHeader { get => field ?? _text.ShareHeader; init; }

    /// <summary>The header of the column that names a series in a table of points (<c>"Series"</c>).</summary>
    public string SeriesHeader { get => field ?? _text.SeriesHeader; init; }

    /// <summary>
    /// The suffixes of compact numbers: thousands, millions, billions, trillions (<c>"K"</c>, <c>"M"</c>, <c>"B"</c>,
    /// <c>"T"</c>). Setting them replaces <see cref="CompactUnits"/>; read, a power the units leave out is empty.
    /// </summary>
    public IReadOnlyList<string> CompactSuffixes
    {
        get => _suffixes ??= [.. s_thousands.Select(size => Array.Find(Units, unit => unit.Size == size).Suffix ?? "")];
        init => _suffixes = value ?? throw new ArgumentNullException(nameof(value));
    }

    /// <summary>
    /// The units of compact numbers, from the smallest: each a power of ten, a colon and what follows the number,
    /// separated by <c>|</c> (<c>"3:K|6:M|9:B|12:T"</c>). Chinese counts in <c>"4:万|8:亿|12:万亿"</c>. A power may be
    /// written <c>10/9</c> for a unit of 10⁹ used from 10¹⁰, and with a plural category, <c>3few</c>, after its unit.
    /// </summary>
    /// <exception cref="FormatException">The value is not written so.</exception>
    public string CompactUnits
    {
        get => field ?? _text.CompactUnits;
        init
        {
            _units = CompactUnit.Parse(value);
            field = value;
        }
    }

    /// <summary>A percentage, with the number as <c>{0}</c> (<c>"{0}%"</c>).</summary>
    public string Percent
    {
        get => _percent?.Format ?? _text.Percent("{0}");
        init => _percent = CompositeFormat.Parse(value);
    }

    /// <summary>The units numbers are compacted in, from the smallest.</summary>
    internal CompactUnit[] Units => _units ??= _suffixes is { } suffixes
        ? [.. suffixes.Take(s_thousands.Length).Select((suffix, i) => new CompactUnit(s_thousands[i], s_thousands[i], suffix, null))]
        : CompactUnit.Parse(CompactUnits);

    internal string RoleOf(ChartKind kind) => kind switch
    {
        ChartKind.Line => LineChart,
        ChartKind.Column => ColumnChart,
        ChartKind.Bar => BarChart,
        ChartKind.Scatter => ScatterChart,
        _ => SegmentedBar,
    };

    /// <summary>Two sentences after one another: Chinese and Japanese put no space after a full stop.</summary>
    internal static string Sentences(string first, string second) => first.EndsWith('。') ? first + second : first + " " + second;

    internal string FormatPoint(string series, string at, string value) =>
        _point is { } format ? string.Format(null, format, series, at, value) : _text.Point(series, at, value);

    internal string FormatSummary(int count, string names, UiLocale locale) => _summary is { } format
        ? string.Format(locale.Numbers, format, count, names)
        : _text.Summary(count, locale.Number(count, "0"), names);

    internal string FormatPartsSummary(int count, string names, string total, UiLocale locale) => _partsSummary is { } format
        ? string.Format(locale.Numbers, format, count, names, total)
        : _text.PartsSummary(count, locale.Number(count, "0"), names, total);

    internal string FormatRange(string first, string last) =>
        _range is { } format ? string.Format(null, format, first, last) : _text.Range(first, last);

    internal string FormatValueRange(string least, string greatest) =>
        _valueRange is { } format ? string.Format(null, format, least, greatest) : _text.ValueRange(least, greatest);

    internal string FormatPart(string name, string amount) =>
        _part is { } format ? string.Format(null, format, name, amount) : _text.Part(name, amount);

    internal string FormatAmountAndShare(string amount, string share) =>
        _share is { } format ? string.Format(null, format, amount, share) : _text.AmountAndShare(amount, share);

    internal string FormatPercent(string number) =>
        _percent is { } format ? string.Format(null, format, number) : _text.Percent(number);

    internal string FormatTitled(string? title, string value) => string.IsNullOrEmpty(title) ? value
        : _xy is { } format ? string.Format(null, format, title, value) : _text.TitledValue(title, value);
}

/// <summary>A unit of compact numbers: from which magnitude it is used, what it stands for and what follows the number.</summary>
internal readonly struct CompactUnit(double from, double size, string suffix, string? fewSuffix)
{
    public double From { get; } = from;

    public double Size { get; } = size;

    public string Suffix { get; } = suffix;

    /// <summary>What follows a number of the plural category "few", where it differs.</summary>
    private string? FewSuffix { get; } = fewSuffix;

    /// <summary>What follows a number of this unit, which some languages inflect.</summary>
    public string SuffixOf(double number, UiLocale locale) =>
        FewSuffix is not null && number == Math.Floor(number) && Math.Abs(number) < int.MaxValue
            && UiLocale.PluralCategory(locale.Language, (int)number) == "few" ? FewSuffix : Suffix;

    public static CompactUnit[] Parse(string text)
    {
        ArgumentNullException.ThrowIfNull(text);
        List<CompactUnit> units = [];
        foreach (string entry in text.Split('|', StringSplitOptions.RemoveEmptyEntries))
        {
            int colon = entry.IndexOf(':', StringComparison.Ordinal);
            if (colon <= 0)
                throw new FormatException($"'{entry}' is not a power of ten, a colon and a suffix.");
            string power = entry[..colon], suffix = entry[(colon + 1)..];
            if (power.EndsWith("few", StringComparison.Ordinal))
            {
                if (units.Count == 0 || units[^1].Size != Power(power[..^3]))
                    throw new FormatException($"'{entry}' does not follow its unit.");
                units[^1] = new CompactUnit(units[^1].From, units[^1].Size, units[^1].Suffix, suffix);
                continue;
            }

            int slash = power.IndexOf('/', StringComparison.Ordinal);
            double from = Power(slash < 0 ? power : power[..slash]);
            units.Add(new CompactUnit(from, slash < 0 ? from : Power(power[(slash + 1)..]), suffix, null));
        }

        return [.. units];

        static double Power(string digits) => Math.Pow(10, int.Parse(digits, NumberStyles.None, CultureInfo.InvariantCulture));
    }
}
