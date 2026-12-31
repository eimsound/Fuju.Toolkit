using Fuju.Accessibility;

namespace Fuju.Charts;

/// <summary>
/// A chart's points as elements for assistive technology: each point with its name and value, under its series where
/// there are several. A series of more than <see cref="Fan"/> points lists ranges of its points instead, and a range
/// lists what is in it only while the active point is there or an assistive technology expanded it.
/// </summary>
internal sealed class ChartItems(ChartNode chart) : SemanticItems
{
    /// <summary>The most elements a series or a range lists.</summary>
    internal const int Fan = 100;

    // A key is the series' slot (a series keeps it while others come and go), what the item is, and its place: a point's
    // index in the data, or a range's number among those of its level. A range of level n holds Fan^n points.
    private const int SlotShift = 40;
    private const int LevelShift = 32;
    private const uint PointLevel = 0;
    private const uint SeriesLevel = 0xFF;

    private int _openSlot; // The series and place (in reading order) an assistive technology expanded a range at, or 0.
    private int _openPlace;

    private static ulong Key(int slot, uint level, int number) => ((ulong)slot << SlotShift) | ((ulong)level << LevelShift) | (uint)number;

    internal static ulong PointKey(int slot, int index) => Key(slot, PointLevel, index);

    private static long Span(uint level)
    {
        long span = 1;
        for (uint l = 0; l < level; l++)
            span *= Fan;
        return span;
    }

    /// <summary>The series and place a key names; whether the chart still shows it.</summary>
    private bool TryRead(ulong key, out int series, out uint level, out int number)
    {
        level = (uint)(key >> LevelShift) & 0xFF;
        number = (int)(uint)key;
        ChartModel model = chart.Model;
        series = Array.IndexOf(model.Slots, (int)(key >> SlotShift));
        if (series < 0)
            return false;
        int count = model.Values[series].Length;
        return level == SeriesLevel || (level == PointLevel ? number < count : number * Span(level) < count);
    }

    /// <inheritdoc/>
    protected override void GetChildren(ulong parent, List<ulong> keys)
    {
        ChartModel model = chart.Model;
        if (chart.ShowsTable)
            return; // The table's cells are the values then.
        if (parent == 0)
        {
            for (int s = 0; s < model.SeriesCount; s++)
            {
                if (!chart.IsSeriesVisible(model.Names[s]))
                    continue;
                if (chart.Kind == ChartKind.SegmentedBar)
                    keys.Add(PointKey(model.Slots[s], 0));
                else if (model.SeriesCount == 1)
                    ListSeries(s, keys);
                else
                    keys.Add(Key(model.Slots[s], SeriesLevel, 0));
            }

            return;
        }

        if (!TryRead(parent, out int series, out uint level, out int number) || level == PointLevel)
            return;
        if (level == SeriesLevel)
            ListSeries(series, keys);
        else if (IsOpen(series, level, number))
            List(series, level - 1, number * Span(level), Span(level), keys);
    }

    private void ListSeries(int series, List<ulong> keys)
    {
        int count = chart.Model.Values[series].Length;
        uint level = 0;
        while (count > Span(level) * Fan)
            level++;
        List(series, level, 0, count, keys);
    }

    private void List(int series, uint level, long start, long length, List<ulong> keys)
    {
        ChartModel model = chart.Model;
        int slot = model.Slots[series];
        long end = Math.Min(start + length, model.Values[series].Length), span = Span(level);
        for (long at = start; at < end; at += span)
            keys.Add(level == PointLevel ? PointKey(slot, model.IndexAt(series, (int)at)) : Key(slot, level, (int)(at / span)));
    }

    private bool IsOpen(int series, uint level, int number)
    {
        long span = Span(level);
        return (chart.ActiveSeries == series && chart.Model.PlaceOf(series, chart.ActiveIndex) / span == number)
            || (_openSlot == chart.Model.Slots[series] && _openPlace / span == number);
    }

    /// <inheritdoc/>
    protected override void Describe(ulong key, SemanticsBuilder semantics)
    {
        if (!TryRead(key, out int series, out uint level, out int number))
            return;
        ChartModel model = chart.Model;
        int count = model.Values[series].Length;
        if (level == PointLevel)
        {
            bool part = chart.Kind == ChartKind.SegmentedBar;
            semantics.Role(SemanticRole.GraphicsSymbol).Name(model.PointName(series, number)).Value(model.PointValue(series, number))
                .PositionInSet(part ? series + 1 : model.PlaceOf(series, number) + 1, part ? model.SeriesCount : count)
                .Actions(SemanticActions.Focus | SemanticActions.Click);
            return;
        }

        semantics.Role(SemanticRole.GraphicsObject);
        if (level == SeriesLevel)
        {
            semantics.Name(model.Names[series]).Description(model.DescribeValues(series, 0, count, chart.ValueFormat));
            return;
        }

        Places(series, level, number, out int first, out int last);
        semantics.Name(ChartStrings.Current.FormatRange(model.PositionName(series, model.IndexAt(series, first)), model.PositionName(series, model.IndexAt(series, last))))
            .Description(model.DescribeValues(series, first, last + 1, chart.ValueFormat))
            .Expanded(IsOpen(series, level, number))
            .Actions(SemanticActions.Focus | SemanticActions.Click | SemanticActions.Expand | SemanticActions.Collapse);
    }

    private void Places(int series, uint level, int number, out int first, out int last)
    {
        long span = Span(level);
        first = (int)(number * span);
        last = (int)Math.Min(first + span, chart.Model.Values[series].Length) - 1;
    }

    /// <inheritdoc/>
    protected override Rect GetBounds(ulong key)
    {
        if (!TryRead(key, out int series, out uint level, out int number))
            return default;
        if (level == PointLevel)
            return chart.ItemBounds(series, number);
        if (level == SeriesLevel)
            return chart.ItemSpan(series, 0, chart.Model.Values[series].Length - 1);
        Places(series, level, number, out int first, out int last);
        return chart.ItemSpan(series, first, last);
    }

    /// <inheritdoc/>
    protected override bool Perform(ulong key, in SemanticActionRequest request)
    {
        if (!TryRead(key, out int series, out uint level, out int number) || level == SeriesLevel)
            return false;
        int first = 0;
        if (level != PointLevel)
            Places(series, level, number, out first, out _);
        switch (request.Action)
        {
            case SemanticAction.Focus:
            case SemanticAction.Click:
                // A range takes the reader to its first point.
                chart.ActivateForReader(series, level == PointLevel ? number : chart.Model.IndexAt(series, first));
                return true;
            case SemanticAction.Expand when level != PointLevel:
                _openSlot = chart.Model.Slots[series];
                _openPlace = first;
                Invalidate();
                return true;
            case SemanticAction.Collapse when level != PointLevel:
                _openSlot = 0;
                if (IsOpen(series, level, number))
                    chart.ClearActive();
                Invalidate();
                return true;
            default:
                return false;
        }
    }

    /// <inheritdoc/>
    public override ulong FocusedItem =>
        chart.ActiveSeries >= 0 && !chart.ShowsTable ? PointKey(chart.Model.Slots[chart.ActiveSeries], chart.ActiveIndex) : 0;
}
