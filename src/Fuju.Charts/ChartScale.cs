using System.Globalization;

namespace Fuju.Charts;

/// <summary>The ticks of an axis: where they are, what they read, and the range the axis spans.</summary>
internal sealed class AxisTicks
{
    public static readonly AxisTicks Empty = new(0, 1, [], []);

    public AxisTicks(double min, double max, double[] values, string[] labels)
    {
        Min = min;
        Max = max;
        Values = values;
        Labels = labels;
    }

    /// <summary>The start of the axis's range.</summary>
    public double Min { get; }

    /// <summary>The end of the axis's range.</summary>
    public double Max { get; }

    /// <summary>The ticks' values, in increasing order.</summary>
    public double[] Values { get; }

    /// <summary>What each tick reads.</summary>
    public string[] Labels { get; }

    public int Count => Values.Length;
}

/// <summary>
/// Nice round ticks and the method's number formats: numbers in full under 10,000 and compact (10K, 2.5M) on an axis
/// that reaches it, one style for the whole axis.
/// </summary>
internal static class ChartScale
{
    /// <summary>Where an axis turns compact: at 10,000, as the method's figures do.</summary>
    public const double CompactFrom = 10_000;

    private static readonly double[] s_steps = [1, 2, 5];

    /// <summary>
    /// Ticks at round steps (1, 2 or 5 times a power of ten) covering <paramref name="low"/> to <paramref name="high"/>
    /// in at most <paramref name="maxIntervals"/> intervals; the axis spans from the first tick to the last.
    /// </summary>
    public static AxisTicks Linear(double low, double high, int maxIntervals, ChartStrings strings, UiLocale locale)
    {
        (double min, double max, double step) = Nice(low, high, maxIntervals);
        int count = (int)Math.Round((max - min) / step) + 1;
        double[] values = new double[count];
        for (int i = 0; i < count; i++)
            values[i] = Clean(min + (i * step), step);
        return new AxisTicks(values[0], values[^1], values, Labels(values, step, strings, locale));
    }

    /// <summary>The round range and step that hold a range in at most a number of intervals.</summary>
    public static (double Min, double Max, double Step) Nice(double low, double high, int maxIntervals)
    {
        if (double.IsNaN(low) || double.IsNaN(high) || double.IsInfinity(low) || double.IsInfinity(high))
        {
            low = 0;
            high = 1;
        }

        if (high < low)
            (low, high) = (high, low);
        if (high == low)
        {
            if (low == 0)
            {
                high = 1;
            }
            else
            {
                double pad = Math.Abs(low) * 0.1;
                bool nonNegative = low >= 0;
                low -= pad;
                high += pad;
                if (nonNegative)
                    low = Math.Max(0, low);
            }
        }

        maxIntervals = Math.Max(1, maxIntervals);
        double raw = (high - low) / maxIntervals;
        double magnitude = Math.Pow(10, Math.Floor(Math.Log10(raw)));
        for (int power = 0; power < 4; power++)
        {
            foreach (double multiple in s_steps)
            {
                double step = multiple * magnitude * Math.Pow(10, power);
                if (step < raw * (1 - 1e-9))
                    continue;
                double min = Math.Floor((low / step) + 1e-9) * step;
                double max = Math.Ceiling((high / step) - 1e-9) * step;
                if (Math.Round((max - min) / step) <= maxIntervals)
                    return (Clean(min, step), Clean(max, step), step);
            }
        }

        return (low, high, high - low);
    }

    /// <summary>A tick's value without the float error its multiplication left, and without a negative zero.</summary>
    private static double Clean(double value, double step)
    {
        // A step under 1 divides 1 a whole number of times (0.2, 0.05): dividing by that number gives the nearest double
        // to the tick (0.6), where multiplying by the step would not (0.6000000000000001).
        double k = Math.Round(value / step);
        double perUnit = Math.Round(1 / step);
        double rounded = step < 1 && Math.Abs((1 / step) - perUnit) < 1e-9 ? k / perUnit : k * step;
        return Math.Abs(rounded) < step * 1e-9 ? 0 : rounded;
    }

    /// <summary>
    /// The labels of ticks a step apart: in full with digit grouping while every tick is under 10,000, or the language
    /// has no unit for the largest; otherwise every one compact in the unit of the largest (10K, 20K; 1.5M, 2M), so that
    /// the axis reads in one style.
    /// </summary>
    public static string[] Labels(ReadOnlySpan<double> values, double step, ChartStrings strings, UiLocale locale)
    {
        double largest = 0;
        foreach (double v in values)
            largest = Math.Max(largest, Math.Abs(v));
        string[] labels = new string[values.Length];
        if (largest >= CompactFrom && strings.Units is null)
        {
            // A step of the axis is exact in six decimals of the unit, and zeros at the end are not written.
            for (int i = 0; i < labels.Length; i++)
                labels[i] = values[i] == 0 ? locale.FormatNumber(0, "N0") : locale.FormatCompactAs(values[i], largest, decimals: 6);
            return labels;
        }

        if (largest < CompactFrom || UnitOf(largest, strings) is not { } unit)
        {
            string format = "N" + Decimals(step).ToString(CultureInfo.InvariantCulture);
            for (int i = 0; i < labels.Length; i++)
                labels[i] = locale.FormatNumber(values[i], format);
            return labels;
        }

        // Four digits before a unit are not grouped (1290万), as CLDR's compact forms ask.
        string compactFormat = (largest / unit.Size < 10_000 ? "F" : "N") + Decimals(step / unit.Size).ToString(CultureInfo.InvariantCulture);
        for (int i = 0; i < labels.Length; i++)
            labels[i] = values[i] == 0 ? locale.FormatNumber(0, "N0") : locale.FormatNumber(values[i] / unit.Size, compactFormat) + unit.SuffixOf(values[i] / unit.Size, locale);
        return labels;
    }

    /// <summary>A value in full (<c>1,284</c>, <c>3.25</c>): digit grouping and at most two decimals.</summary>
    public static string Full(double value, UiLocale locale) =>
        double.IsNaN(value) ? "" : locale.FormatNumber(value, "#,0.##");

    /// <summary>A value as the method's figures read it: in full under 10,000, compact above (<c>12.9K</c>, <c>4.2M</c>).</summary>
    public static string Compact(double value, ChartStrings strings, UiLocale locale)
    {
        double magnitude = Math.Abs(value);
        if (double.IsNaN(value) || magnitude < CompactFrom)
            return Full(value, locale);
        if (strings.Units is null)
            return locale.FormatCompact(value);
        if (UnitOf(magnitude, strings) is not { } unit)
            return Full(value, locale);
        double number = Math.Round(value / unit.Size, 1, MidpointRounding.AwayFromZero);
        if (UnitOf(Math.Abs(number) * unit.Size, strings) is { } reached && reached.Size > unit.Size)
        {
            unit = reached; // Rounded, it reaches the next unit: 999,960 is 1M, not 1000K.
            number = Math.Round(value / unit.Size, 1, MidpointRounding.AwayFromZero);
        }

        return locale.FormatNumber(number, Math.Abs(number) < 10_000 ? "0.#" : "#,0.#") + unit.SuffixOf(number, locale);
    }

    /// <summary>A share of a whole as a whole percentage (<c>46%</c>).</summary>
    public static string Share(double share, UiLocale locale) => locale.FormatNumber(share, "P0");

    /// <summary>The largest of the application's units a magnitude reaches, if any.</summary>
    private static CompactUnit? UnitOf(double magnitude, ChartStrings strings)
    {
        CompactUnit[] units = strings.Units ?? [];
        for (int i = units.Length - 1; i >= 0; i--)
        {
            if (magnitude >= units[i].From)
                return units[i];
        }

        return null;
    }

    /// <summary>How many decimals show a step exactly: none for 5, one for 0.5, two for 0.25.</summary>
    private static int Decimals(double step)
    {
        int decimals = 0;
        double scaled = Math.Abs(step);
        while (decimals < 6 && Math.Abs(scaled - Math.Round(scaled)) > 1e-6 * Math.Max(1, scaled))
        {
            scaled *= 10;
            decimals++;
        }

        return decimals;
    }

    // ---- Time ----

    private enum TimeUnit
    {
        Second,
        Minute,
        Hour,
        Day,
        Month,
        Year,
    }

    private static readonly (TimeUnit Unit, int Count, double Days)[] s_timeSteps =
    [
        (TimeUnit.Second, 1, 1 / 86400.0), (TimeUnit.Second, 5, 5 / 86400.0), (TimeUnit.Second, 15, 15 / 86400.0), (TimeUnit.Second, 30, 30 / 86400.0),
        (TimeUnit.Minute, 1, 1 / 1440.0), (TimeUnit.Minute, 5, 5 / 1440.0), (TimeUnit.Minute, 15, 15 / 1440.0), (TimeUnit.Minute, 30, 30 / 1440.0),
        (TimeUnit.Hour, 1, 1 / 24.0), (TimeUnit.Hour, 3, 3 / 24.0), (TimeUnit.Hour, 6, 6 / 24.0), (TimeUnit.Hour, 12, 12 / 24.0),
        (TimeUnit.Day, 1, 1), (TimeUnit.Day, 2, 2), (TimeUnit.Day, 7, 7),
        (TimeUnit.Month, 1, 30.44), (TimeUnit.Month, 3, 91.3), (TimeUnit.Month, 6, 182.6),
        (TimeUnit.Year, 1, 365.25), (TimeUnit.Year, 2, 730.5), (TimeUnit.Year, 5, 1826), (TimeUnit.Year, 10, 3652), (TimeUnit.Year, 25, 9131), (TimeUnit.Year, 50, 18262), (TimeUnit.Year, 100, 36525),
    ];

    /// <summary>
    /// Ticks on whole seconds, minutes, hours, days, months or years inside a range of days (as <see cref="ChartData.X"/>
    /// holds time), at most <paramref name="maxIntervals"/> + 1 of them; the axis spans the range itself.
    /// </summary>
    public static AxisTicks Time(double low, double high, int maxIntervals, UiLocale locale)
    {
        if (!(high > low))
        {
            high = low + 1;
        }

        maxIntervals = Math.Max(1, maxIntervals);
        (TimeUnit unit, int count, _) = s_timeSteps[^1];
        foreach ((TimeUnit Unit, int Count, double Days) step in s_timeSteps)
        {
            if ((high - low) / step.Days <= maxIntervals)
            {
                (unit, count, _) = step;
                break;
            }
        }

        List<double> values = [];
        DateTime start = ToDate(low);
        DateTime end = ToDate(high);
        DateTimeFormatInfo info = locale.Dates.Format;
        DateTime t = Floor(start, unit, count, info.FirstDayOfWeek);
        while (t <= end && values.Count < 1000)
        {
            if (t >= start)
                values.Add((double)t.Ticks / TimeSpan.TicksPerDay);
            t = Add(t, unit, count);
        }

        string format = TimeFormat(unit, locale.Dates);
        string[] labels = new string[values.Count];
        for (int i = 0; i < labels.Length; i++)
            labels[i] = locale.Dates.LocalizeDigits(ToDate(values[i]).ToString(format, info));
        return new AxisTicks(low, high, [.. values], labels);
    }

    /// <summary>A moment as the tooltip and the table read it: the short date, with the short time when it has one.</summary>
    public static string TimeLabel(double days, UiLocale locale)
    {
        DateTime t = ToDate(days);
        return locale.Dates.LocalizeDigits(t.ToString(t.TimeOfDay == TimeSpan.Zero ? "d" : "g", locale.Dates.Format));
    }

    private static DateTime ToDate(double days) =>
        new((long)Math.Clamp(Math.Round(days * TimeSpan.TicksPerDay), DateTime.MinValue.Ticks, DateTime.MaxValue.Ticks));

    private static DateTime Floor(DateTime t, TimeUnit unit, int count, DayOfWeek weekStart) => unit switch
    {
        TimeUnit.Second => new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute, t.Second - (t.Second % count)),
        TimeUnit.Minute => new DateTime(t.Year, t.Month, t.Day, t.Hour, t.Minute - (t.Minute % count), 0),
        TimeUnit.Hour => new DateTime(t.Year, t.Month, t.Day, t.Hour - (t.Hour % count), 0, 0),
        TimeUnit.Day => count == 7 ? t.Date.AddDays(-(((int)t.DayOfWeek - (int)weekStart + 7) % 7)) : t.Date,
        TimeUnit.Month => new DateTime(t.Year, t.Month - ((t.Month - 1) % count), 1),
        _ => new DateTime(Math.Max(1, t.Year - (t.Year % count)), 1, 1),
    };

    private static DateTime Add(DateTime t, TimeUnit unit, int count)
    {
        try
        {
            return unit switch
            {
                TimeUnit.Second => t.AddSeconds(count),
                TimeUnit.Minute => t.AddMinutes(count),
                TimeUnit.Hour => t.AddHours(count),
                TimeUnit.Day => t.AddDays(count),
                TimeUnit.Month => t.AddMonths(count),
                _ => t.AddYears(count),
            };
        }
        catch (ArgumentOutOfRangeException)
        {
            return DateTime.MaxValue;
        }
    }

    private static string TimeFormat(TimeUnit unit, UiDateFormats dates)
    {
        DateTimeFormatInfo info = dates.Format;
        return unit switch
        {
            TimeUnit.Second => info.LongTimePattern,
            TimeUnit.Minute or TimeUnit.Hour => info.ShortTimePattern,
            TimeUnit.Day => dates.AbbreviatedMonthDayPattern,
            TimeUnit.Month => dates.AbbreviatedYearMonthPattern,
            _ => "yyyy",
        };
    }
}
