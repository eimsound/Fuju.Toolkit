namespace Fuju.Charts;

/// <summary>How a key mirrors its series' mark.</summary>
internal enum KeyShape
{
    /// <summary>A short line, for a line.</summary>
    Line,

    /// <summary>A marker alone, for a scatter's points.</summary>
    Point,

    /// <summary>A square, for bars and blocks.</summary>
    Swatch,

    /// <summary>A short dashed line in the reference lines' colour.</summary>
    Reference,
}

/// <summary>
/// The key beside a series' name in the legend and the tooltip, which mirrors the series' mark: a short line for lines,
/// a marker for points, a square for bars and blocks. In high contrast, and wherever the chart draws markers, a line key
/// carries the series' marker shape, a point key is that shape, and a square has the pattern of the bars. A hidden series' key is an outline.
/// </summary>
internal sealed class ChartKey : Node
{
    private const float Extent = 16;

    private int _slot = 1;
    private KeyShape _shape;
    private bool _marker;
    private bool _hollow;

    /// <summary>A key set by its owner (<see cref="Set"/>), as the tooltip's rows are.</summary>
    public ChartKey() => this.AccessibilityHidden();

    /// <summary>A legend entry's key, which follows how the chart shows its series.</summary>
    public ChartKey(ChartNode chart, string name)
        : this()
    {
        _chart = chart;
        _name = name;
        Binding<int>.Start(this, () => chart.LegendVersion, static (node, _) => ((ChartKey)node).Refresh());
    }

    private readonly ChartNode? _chart;
    private readonly string? _name;

    private void Refresh()
    {
        _chart!.LegendKeyLook(_name!, out int slot, out KeyShape shape, out bool marker, out bool hollow);
        Set(slot, shape, marker, hollow);
    }

    /// <summary>Sets the series' slot, the shape of its mark, whether its line carries markers, and whether it is hidden.</summary>
    public void Set(int slot, KeyShape shape, bool marker, bool hollow = false)
    {
        if (_slot == slot && _shape == shape && _marker == marker && _hollow == hollow)
            return;
        _slot = slot;
        _shape = shape;
        _marker = marker;
        _hollow = hollow;
        InvalidatePaint();
    }

    /// <inheritdoc/>
    protected override Size MeasureContent(LayoutPass pass, in Constraints constraints, in Edges padding) =>
        constraints.Constrain(new Size(Extent, Extent));

    /// <inheritdoc/>
    protected override bool HitsContent(float x, float y) => false;

    /// <inheritdoc/>
    protected override void PaintContent(PaintContext context)
    {
        Theme theme = context.Theme;
        bool reference = _shape == KeyShape.Reference;
        Color color = theme.Get(reference ? ChartTokens.ReferenceLine : ChartTokens.Series(_slot));
        float cx = Extent / 2, cy = Extent / 2;
        bool highContrast = theme.Variant == ThemeVariant.HighContrast;
        if (_shape != KeyShape.Swatch)
        {
            // A 2 px stroke, 14 px long, with round ends; a point's key is its marker alone.
            Rect line = new(cx - 7, cy - 1, 14, 2);
            if (reference)
            {
                context.FillQuad(new Rect(line.X, line.Y, 5, 2), color, default, default, default);
                context.FillQuad(new Rect(line.Right - 5, line.Y, 5, 2), color, default, default, default);
            }
            else if (_shape != KeyShape.Point)
            {
                if (_hollow)
                    context.FillQuad(line, Color.Transparent, color, new Edges(1, 1, 1, 1), new CornerRadii(1));
                else
                    context.FillQuad(line, color, default, default, new CornerRadii(1));
            }
            if (_shape == KeyShape.Point || (!reference && (_marker || highContrast)))
            {
                const float r = 4;
                Color surface = theme.Get(ChartTokens.Surface);
                VectorPath shape = ChartMarkers.Of(highContrast ? _slot : 1); // Circles, as the chart draws them, until high contrast tells series apart by shape.
                context.FillPath(shape, new Point(cx - r - 1.5f, cy - r - 1.5f), r + 1.5f, surface);
                if (_hollow)
                    context.FillPath(shape, new Point(cx - r, cy - r), r, color.WithAlpha(color.A * 0.35f));
                else
                    context.FillPath(shape, new Point(cx - r, cy - r), r, color);
            }

            return;
        }

        // A 10 px square with 2 px corners, as a bar's or an area's swatch.
        Rect square = new(cx - 5, cy - 5, 10, 10);
        if (_hollow)
            context.FillQuad(square, Color.Transparent, color, new Edges(1.5f, 1.5f, 1.5f, 1.5f), new CornerRadii(2));
        else if (ChartPatterns.Applies(theme, _slot))
        {
            context.FillRect(square, new CornerRadii(2), ChartPatterns.Brush(_slot, color));
            context.FillQuad(square, Color.Transparent, color, new Edges(1, 1, 1, 1), new CornerRadii(2));
        }
        else
            context.FillQuad(square, color, default, default, new CornerRadii(2));
    }
}
