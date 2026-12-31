namespace Fuju.Charts;

// The plot: axes, gridlines, marks and labels, drawn on one canvas; the crosshair and the lifted mark on another above
// it, which hover repaints alone. Every string drawn here was made when the data changed (ChartModel) or when the size
// changed (ticks, shortened labels); painting builds none.
public sealed partial class ChartNode
{
    private const float LineWidth = 2;
    private const float MarkerRadius = 4;
    private const float RingWidth = 2;
    private const float MaxBarThickness = 24;
    private const float SurfaceGap = 2;
    private const float BarRadius = 4;
    private const float ReferenceWidth = 1.5f;
    private const float PatternAreaOpacity = 0.4f; // A pattern covers part of the area, and has to be seen to tell series apart.
    private const float AreaOpacity = 0.1f;
    private const float LabelClearance = 3; // Room left between a label's text and a line it interrupts.
    private const float HitSlop = 12; // Half of a 24 px target around a mark's edge.
    private const string Ellipsis = "…";

    private static readonly DashPattern s_referenceDash = new([5, 4]);

    private float _w;
    private float _h;
    private bool _rtl;
    private float _px0;
    private float _px1;
    private float _py0;
    private float _py1;
    private double _shownMin = double.NaN;
    private double _shownMax = double.NaN;
    private double _xMin;
    private double _xMax = 1;
    private bool _geometryValid;
    private AxisTicks _valueTicks = AxisTicks.Empty;
    private int _valueIntervals = -1;
    private AxisTicks _xTicks = AxisTicks.Empty;
    private int _xIntervals = -1;
    private string[] _totalTexts = [];
    private Rect[] _labelBoxes = new Rect[16];
    private int _labelBoxCount;
    private string[] _shortLabels = [];
    private float _shortLabelsLimit = -1;
    private ChartModel? _shortLabelsModel;

    // ---- Scales ----

    /// <summary>The range the value axis spans for the values the marks head to: zero for bars, and the reference lines.</summary>
    private void TargetExtent(out double low, out double high)
    {
        low = double.PositiveInfinity;
        high = double.NegativeInfinity;
        ChartModel model = _model;
        bool bars = _kind is ChartKind.Column or ChartKind.Bar;
        if (bars && _stacked)
        {
            for (int i = 0; i < model.Count; i++)
            {
                double positive = 0, negative = 0;
                for (int s = 0; s < model.SeriesCount; s++)
                {
                    double v = _target[s][i];
                    if (double.IsNaN(v) || _hidden.Contains(model.Names[s]))
                        continue;
                    if (v >= 0)
                        positive += v;
                    else
                        negative += v;
                }

                low = Math.Min(low, negative);
                high = Math.Max(high, positive);
            }
        }
        else
        {
            for (int s = 0; s < model.SeriesCount; s++)
            {
                if (_hidden.Contains(model.Names[s]))
                    continue;
                foreach (double v in _target[s])
                {
                    if (double.IsNaN(v))
                        continue;
                    low = Math.Min(low, v);
                    high = Math.Max(high, v);
                }
            }
        }

        foreach (ChartReferenceLine line in _references)
        {
            low = Math.Min(low, line.Value);
            high = Math.Max(high, line.Value);
        }

        if (low > high)
        {
            low = 0;
            high = 1;
        }

        if (bars)
        {
            low = Math.Min(low, 0);
            high = Math.Max(high, 0);
        }
        else if (_kind == ChartKind.Line)
        {
            // A line starts from zero when its values span much of their size (Excel's rule: a sixth). A scatter's two
            // axes both fit its points, as its x axis does.
            if (low >= 0 && high > 0 && (high - low) / high >= 1.0 / 6)
                low = 0;
            else if (high <= 0 && low < 0 && (high - low) / -low >= 1.0 / 6)
                high = 0;
        }
    }

    private void XExtent(out double low, out double high)
    {
        low = double.PositiveInfinity;
        high = double.NegativeInfinity;
        ChartModel model = _model;
        if (model.Xs is null)
        {
            low = 0;
            high = 1;
            return;
        }

        for (int s = 0; s < model.SeriesCount; s++)
        {
            if (_hidden.Contains(model.Names[s]) && _kind == ChartKind.Scatter)
                continue;
            foreach (double x in model.Xs[s])
            {
                if (double.IsNaN(x))
                    continue;
                low = Math.Min(low, x);
                high = Math.Max(high, x);
            }
        }

        if (low > high)
        {
            low = 0;
            high = 1;
        }
    }

    private void EnsureTicks(int valueIntervals, int xIntervals)
    {
        ChartStrings strings = ChartStrings.Current;
        if (_ticksDirty || valueIntervals != _valueIntervals)
        {
            TargetExtent(out double low, out double high);
            _valueTicks = ChartScale.Linear(low, high, valueIntervals, strings);
            _valueIntervals = valueIntervals;
        }

        if ((_ticksDirty || xIntervals != _xIntervals) && _model.XKind is ChartXKind.Numeric or ChartXKind.Time or ChartXKind.Points)
        {
            XExtent(out double low, out double high);
            if (_model.XKind == ChartXKind.Time)
            {
                _xTicks = ChartScale.Time(low, high, xIntervals);
                _xMin = low;
                _xMax = high > low ? high : low + 1;
            }
            else if (_model.XKind == ChartXKind.Numeric)
            {
                // A line over numbers runs from its first x to its last; the ticks fall at round values inside.
                AxisTicks nice = ChartScale.Linear(low, high, xIntervals, strings);
                List<double> inside = [];
                List<string> labels = [];
                for (int t = 0; t < nice.Count; t++)
                {
                    if (nice.Values[t] >= low - 1e-9 && nice.Values[t] <= high + 1e-9)
                    {
                        inside.Add(nice.Values[t]);
                        labels.Add(nice.Labels[t]);
                    }
                }

                _xTicks = new AxisTicks(low, high, [.. inside], [.. labels]);
                _xMin = low;
                _xMax = high > low ? high : low + 1;
            }
            else
            {
                _xTicks = ChartScale.Linear(low, high, xIntervals, strings);
                _xMin = _xTicks.Min;
                _xMax = _xTicks.Max;
            }

            _xIntervals = xIntervals;
        }

        _ticksDirty = false;
    }

    /// <summary>The totals a stack prints at its end, for the series shown.</summary>
    private string[] TotalTexts()
    {
        if (!_stacked || _kind is not (ChartKind.Column or ChartKind.Bar))
            return [];
        string[] texts = new string[_model.Count];
        for (int i = 0; i < texts.Length; i++)
        {
            double total = 0;
            for (int s = 0; s < _model.SeriesCount; s++)
            {
                double v = _model.Values[s][i];
                if (!double.IsNaN(v) && !_hidden.Contains(_model.Names[s]))
                    total += v;
            }

            texts[i] = _format(total);
        }

        return texts;
    }

    private void UpdateShownDomain()
    {
        double p = _progress;
        double min = _valueTicks.Min, max = _valueTicks.Max;
        _shownMin = p >= 1 || double.IsNaN(_fromMin) ? min : _fromMin + ((min - _fromMin) * p);
        _shownMax = p >= 1 || double.IsNaN(_fromMax) ? max : _fromMax + ((max - _fromMax) * p);
        if (!(_shownMax > _shownMin))
            _shownMax = _shownMin + 1;
    }

    /// <summary>The physical x of a distance from the plot's start edge: the canvas mirrors around its own width.</summary>
    private float Phys(float fromStart) => _rtl ? _w - fromStart : fromStart;

    /// <summary>The physical left edge of a box that starts a distance from the start edge.</summary>
    private float PhysLeft(float fromStart, float width) => _rtl ? _w - fromStart - width : fromStart;

    private float ValueToY(double v) => _py1 - (float)((v - _shownMin) / (_shownMax - _shownMin) * (_py1 - _py0));

    private float ValueToX(double v) => _px0 + (float)((v - _shownMin) / (_shownMax - _shownMin) * (_px1 - _px0));

    private float XToPosition(double x) => _px0 + (float)((x - _xMin) / (_xMax - _xMin) * (_px1 - _px0));

    private float Band => (_kind == ChartKind.Bar ? _py1 - _py0 : _px1 - _px0) / Math.Max(1, _model.Count);

    /// <summary>Where a position is along x, from the start edge: on a category, a number, a time, or a point's own x.</summary>
    private float PositionX(int series, int index)
    {
        switch (_model.XKind)
        {
            case ChartXKind.Category when _kind == ChartKind.Column:
                return _px0 + ((index + 0.5f) * Band);
            case ChartXKind.Category:
                int n = _model.Count;
                return n <= 1 ? (_px0 + _px1) / 2 : _px0 + (index * (_px1 - _px0) / (n - 1));
            case ChartXKind.Points:
                return XToPosition(_shownX[series][index]);
            default:
                return XToPosition(_model.Xs![series][index]);
        }
    }

    private bool IsHidden(int series) => _hidden.Contains(_model.Names[series]);

    // ---- The plot ----

    private void PaintPlot(CanvasContext c)
    {
        _w = c.Size.Width;
        _h = c.Size.Height;
        _rtl = c.IsRightToLeft;
        _geometryValid = false;
        if (_model.SeriesCount == 0 || _w <= 0 || _h <= 0)
            return;
        switch (_kind)
        {
            case ChartKind.SegmentedBar:
                PaintSegments(c);
                break;
            case ChartKind.Bar:
                PaintHorizontal(c);
                break;
            default:
                PaintVertical(c);
                break;
        }

        _geometryValid = true;
    }

    private void PaintVertical(CanvasContext c)
    {
        float lh = c.MeasureText("0").Height;
        float top = (_yTitle is null ? 0 : lh + 6) + (lh / 2);
        float axisBand = lh + 6 + (_xTitle is null ? 0 : lh + 4);
        float plotHeight = Math.Max(1, _h - top - axisBand);
        EnsureTicks(Math.Clamp((int)(plotHeight / 48), 1, 6), Math.Clamp((int)(_w * 0.85f / 96), 1, 8));
        UpdateShownDomain();

        float gutter = 0;
        foreach (string label in _valueTicks.Labels)
            gutter = Math.Max(gutter, c.MeasureText(label).Width);
        gutter += 8;
        _py0 = top;
        _py1 = top + plotHeight;
        float endPad = 8;
        bool endLabels = EndLabelsWidth(c, lh, out float endWidth);
        if (endLabels)
            endPad = endWidth + 10;
        _px0 = gutter;
        _px1 = Math.Max(_px0 + 1, _w - endPad);

        Color secondary = c.Resolve(ChartTokens.SecondaryText);
        Color grid = c.Resolve(ChartTokens.Gridline);
        double baseValue = _kind == ChartKind.Column ? Math.Clamp(0, _shownMin, _shownMax) : _shownMin;
        CollectLabelBoxes(c, lh, _kind == ChartKind.Column && ShowsValueLabels);
        for (int t = 0; t < _valueTicks.Count; t++)
        {
            double v = _valueTicks.Values[t];
            float y = ValueToY(v);
            if (y < _py0 - 0.5f || y > _py1 + 0.5f)
                continue;
            if (Math.Abs(v - baseValue) > 1e-9 * Math.Max(1, Math.Abs(v)))
                DrawLineAroundLabels(c, new Point(Phys(_px0), y), new Point(Phys(_px1), y), grid, 1);
            string label = _valueTicks.Labels[t];
            float width = c.MeasureText(label).Width;
            c.DrawText(label, new Point(PhysLeft(gutter - 8 - width, width), y - (lh / 2)), secondary);
        }

        if (_kind == ChartKind.Scatter)
        {
            for (int t = 0; t < _xTicks.Count; t++)
            {
                float x = Phys(XToPosition(_xTicks.Values[t]));
                c.DrawLine(new Point(x, _py0), new Point(x, _py1), grid);
            }
        }

        float baseY = ValueToY(baseValue);
        c.DrawLine(new Point(Phys(_px0), baseY), new Point(Phys(_px1), baseY), c.Resolve(ChartTokens.Baseline));

        if (_yTitle is not null)
        {
            float width = c.MeasureText(_yTitle).Width;
            c.DrawText(_yTitle, new Point(PhysLeft(0, width), 0), secondary);
        }

        PaintXLabels(c, lh, secondary);
        if (_xTitle is not null)
        {
            float width = c.MeasureText(_xTitle).Width;
            c.DrawText(_xTitle, new Point(PhysLeft(Math.Max(0, _px1 - width), width), _h - lh), secondary);
        }

        c.PushClip(PlotClip());
        if (_kind == ChartKind.Column)
        {
            PaintBars(c);
            PaintReferenceLines(c);
        }
        else
        {
            PaintReferenceLines(c);
            if (_kind == ChartKind.Line)
                PaintLines(c);
            else
                PaintPoints(c);
        }

        c.PopClip();
        PaintReferenceLabels(c, lh, secondary);
        if (_kind == ChartKind.Column && ShowsValueLabels)
            ValueLabels(c, lh, paint: true);
        if (endLabels)
            PaintEndLabels(c, lh, secondary);
    }

    /// <summary>The plot with room for markers and line ends at its edges, in physical coordinates.</summary>
    private Rect PlotClip()
    {
        const float margin = MarkerRadius + RingWidth + 4;
        float left = Math.Min(Phys(_px0), Phys(_px1)) - margin;
        return new Rect(left, _py0 - margin, Math.Abs(_px1 - _px0) + (2 * margin), _py1 - _py0 + (2 * margin));
    }

    /// <summary>The labels along x: categories, or the ticks of numbers and times, every k-th where they would collide.</summary>
    private void PaintXLabels(CanvasContext c, float lh, Color color)
    {
        float y = _py1 + 6;
        if (_model.XKind == ChartXKind.Category)
        {
            int n = _model.Count;
            if (n == 0)
                return;
            float spacing = _kind == ChartKind.Column ? Band : n <= 1 ? _px1 - _px0 : (_px1 - _px0) / (n - 1);
            float widest = 0;
            for (int i = 0; i < n; i++)
                widest = Math.Max(widest, c.MeasureText(_model.PositionLabels[i]).Width);
            int every = Math.Max(1, (int)Math.Ceiling((widest + 12) / Math.Max(1, spacing)));
            for (int i = 0; i < n; i += every)
                DrawCentred(c, _model.PositionLabels[i], PositionX(0, i), y, color);
            return;
        }

        if (_xTicks.Count == 0)
            return;
        float widestTick = 0;
        foreach (string label in _xTicks.Labels)
            widestTick = Math.Max(widestTick, c.MeasureText(label).Width);
        float tickSpacing = _xTicks.Count > 1 ? Math.Abs(XToPosition(_xTicks.Values[1]) - XToPosition(_xTicks.Values[0])) : _px1 - _px0;
        int everyTick = Math.Max(1, (int)Math.Ceiling((widestTick + 12) / Math.Max(1, tickSpacing)));
        for (int t = 0; t < _xTicks.Count; t += everyTick)
            DrawCentred(c, _xTicks.Labels[t], XToPosition(_xTicks.Values[t]), y, color);
    }

    /// <summary>Draws a label centred on a distance from the start edge, kept inside the canvas.</summary>
    private void DrawCentred(CanvasContext c, string text, float centre, float y, Color color)
    {
        float width = c.MeasureText(text).Width;
        float start = Math.Clamp(centre - (width / 2), 0, Math.Max(0, _w - width));
        c.DrawText(text, new Point(PhysLeft(start, width), y), color);
    }

    private void PaintLines(CanvasContext c)
    {
        ChartModel model = _model;
        Color surface = c.Resolve(ChartTokens.Surface);
        bool highContrast = c.Theme.Variant == ThemeVariant.HighContrast;
        bool markers = _markers || highContrast;
        float baseY = ValueToY(Math.Clamp(0, _shownMin, _shownMax));
        for (int s = 0; s < model.SeriesCount; s++)
        {
            if (IsHidden(s))
                continue;
            int slot = model.Slots[s];
            Color color = c.Resolve(ChartTokens.Series(slot));
            double[] values = _shown[s];
            if (_area)
            {
                PathBuilder area = c.NewPath();
                bool open = false, any = false;
                float lastX = 0;
                for (int i = 0; i < values.Length; i++)
                {
                    if (double.IsNaN(values[i]))
                    {
                        if (open)
                            area.LineTo(lastX, baseY).Close();
                        open = false;
                        continue;
                    }

                    float x = Phys(PositionX(s, i)), y = ValueToY(values[i]);
                    if (!open)
                        area.MoveTo(x, baseY).LineTo(x, y);
                    else
                        area.LineTo(x, y);
                    open = any = true;
                    lastX = x;
                }

                if (open)
                    area.LineTo(lastX, baseY).Close();
                if (any && ChartPatterns.Applies(c.Theme, slot))
                {
                    c.PushClip(area);
                    c.FillRect(new Rect(0, 0, _w, _h), ChartPatterns.Brush(slot, color, PatternAreaOpacity));
                    c.PopClip();
                }
                else if (any)
                {
                    c.FillPath(area, color.WithAlpha(color.A * AreaOpacity));
                }
            }

            PathBuilder line = c.NewPath();
            int run = 0;
            bool drawn = false;
            for (int i = 0; i <= values.Length; i++)
            {
                bool missing = i == values.Length || double.IsNaN(values[i]);
                if (missing)
                {
                    if (run == 1)
                        c.FillCircle(new Point(Phys(PositionX(s, i - 1)), ValueToY(values[i - 1])), LineWidth * 1.5f, color);
                    run = 0;
                    continue;
                }

                float x = Phys(PositionX(s, i)), y = ValueToY(values[i]);
                if (run == 0)
                    line.MoveTo(x, y);
                else
                {
                    line.LineTo(x, y);
                    drawn = true;
                }

                run++;
            }

            if (drawn)
                c.StrokePath(line, color, LineWidth, StrokeJoin.Round, StrokeCap.Round);
            if (!markers)
                continue;
            for (int i = 0; i < values.Length; i++)
            {
                if (!double.IsNaN(values[i]))
                    DrawMarker(c, slot, Phys(PositionX(s, i)), ValueToY(values[i]), MarkerRadius, color, surface, highContrast);
            }
        }
    }

    private void PaintPoints(CanvasContext c)
    {
        ChartModel model = _model;
        Color surface = c.Resolve(ChartTokens.Surface);
        bool highContrast = c.Theme.Variant == ThemeVariant.HighContrast;
        for (int s = 0; s < model.SeriesCount; s++)
        {
            if (IsHidden(s))
                continue;
            int slot = model.Slots[s];
            Color color = c.Resolve(ChartTokens.Series(slot));
            for (int i = 0; i < _shown[s].Length; i++)
            {
                double v = _shown[s][i];
                if (!double.IsNaN(v) && !double.IsNaN(_shownX[s][i]))
                    DrawMarker(c, slot, Phys(PositionX(s, i)), ValueToY(v), MarkerRadius, color, surface, highContrast);
            }
        }
    }

    /// <summary>A marker of 8 px or more in a 2 px ring of the surface; in high contrast, the slot's shape.</summary>
    private static void DrawMarker(CanvasContext c, int slot, float x, float y, float radius, Color color, Color surface, bool highContrast)
    {
        if (!highContrast)
        {
            c.FillCircle(new Point(x, y), radius + RingWidth, surface);
            c.FillCircle(new Point(x, y), radius, color);
            return;
        }

        VectorPath shape = ChartMarkers.Of(slot);
        float ring = radius + RingWidth;
        c.FillPath(shape, surface, new Point(x - ring, y - ring), ring);
        c.FillPath(shape, color, new Point(x - radius, y - radius), radius);
    }

    private void PaintBars(CanvasContext c)
    {
        ChartModel model = _model;
        for (int s = 0; s < model.SeriesCount; s++)
        {
            int slot = model.Slots[s];
            Color color = c.Resolve(ChartTokens.Series(slot));
            for (int i = 0; i < model.Count; i++)
            {
                if (TryBarRect(s, i, out Rect rect, out CornerRadii radii))
                    FillMark(c, slot, rect, radii, color);
            }
        }
    }

    /// <summary>Fills a bar or a block: in its colour, or where high contrast repeats that colour, in the slot's pattern and an outline.</summary>
    private static void FillMark(CanvasContext c, int slot, Rect rect, CornerRadii radii, Color color)
    {
        if (!ChartPatterns.Applies(c.Theme, slot))
        {
            c.FillRoundedRect(rect, radii, color);
            return;
        }

        c.FillRoundedRect(rect, radii, ChartPatterns.Brush(slot, color));
        c.DrawRect(rect, Color.Transparent, color, 1, radii);
    }

    /// <summary>
    /// Where a bar or a stack segment is, in physical coordinates: at most 24 px thick, rounded 4 px at its data end and
    /// square at the baseline, 2 px of surface between it and the bar or segment it touches.
    /// </summary>
    private bool TryBarRect(int series, int index, out Rect rect, out CornerRadii radii)
    {
        rect = default;
        radii = default;
        double v = _shown[series][index];
        if (double.IsNaN(v) || (!_stacked && IsHidden(series)))
            return false;
        float band = Band;
        float centre = (_kind == ChartKind.Bar ? _py0 : _px0) + ((index + 0.5f) * band);
        float thickness, offset;
        double from, to;
        bool first = true, last = true;
        if (_stacked)
        {
            if (Math.Abs(v) < 1e-12)
                return false;
            thickness = Math.Min(MaxBarThickness, band * 0.6f);
            offset = -thickness / 2;
            double before = 0;
            for (int s = 0; s < _shown.Length; s++)
            {
                double other = _shown[s][index];
                if (s == series || double.IsNaN(other) || Math.Abs(other) < 1e-12 || other > 0 != v > 0)
                    continue;
                if (s < series)
                {
                    before += other;
                    first = false;
                }
                else
                {
                    last = false;
                }
            }

            from = before;
            to = before + v;
        }
        else
        {
            int shown = 0, rank = 0;
            for (int s = 0; s < _shown.Length; s++)
            {
                if (IsHidden(s))
                    continue;
                if (s < series)
                    rank++;
                shown++;
            }

            thickness = Math.Clamp((band * 0.8f - (SurfaceGap * (shown - 1))) / shown, 1, MaxBarThickness);
            float group = (shown * thickness) + (SurfaceGap * (shown - 1));
            offset = (-group / 2) + (rank * (thickness + SurfaceGap));
            from = 0;
            to = v;
        }

        bool positive = v >= 0;
        if (_kind == ChartKind.Bar)
        {
            float a = ValueToX(from), b = ValueToX(to);
            float low = Math.Min(a, b), high = Math.Max(a, b);
            if (!first)
            {
                if (positive)
                    low += SurfaceGap;
                else
                    high -= SurfaceGap;
            }

            if (high - low <= 0)
                return false;
            rect = new Rect(PhysLeft(low, high - low), centre + offset, high - low, thickness);
            float r = last ? Math.Min(BarRadius, Math.Min(thickness / 2, high - low)) : 0;
            bool endIsRight = positive != _rtl;
            radii = endIsRight ? new CornerRadii(0, r, r, 0) : new CornerRadii(r, 0, 0, r);
        }
        else
        {
            float a = ValueToY(from), b = ValueToY(to);
            float top = Math.Min(a, b), bottom = Math.Max(a, b);
            if (!first)
            {
                if (positive)
                    bottom -= SurfaceGap;
                else
                    top += SurfaceGap;
            }

            if (bottom - top <= 0)
                return false;
            rect = new Rect(PhysLeft(centre + offset, thickness), top, thickness, bottom - top);
            float r = last ? Math.Min(BarRadius, Math.Min(thickness / 2, bottom - top)) : 0;
            radii = positive ? new CornerRadii(r, r, 0, 0) : new CornerRadii(0, 0, r, r);
        }

        return true;
    }

    /// <summary>Works out where the value labels go, before anything is drawn, so that lines leave their boxes clear.</summary>
    private void CollectLabelBoxes(CanvasContext c, float lh, bool labels)
    {
        _labelBoxCount = 0;
        if (labels)
            ValueLabels(c, lh, paint: false);
    }

    /// <summary>Draws the bars' value labels, or, with <paramref name="paint"/> unset, records their boxes.</summary>
    private void ValueLabels(CanvasContext c, float lh, bool paint)
    {
        Color color = paint ? c.Resolve(ChartTokens.PrimaryText) : default;
        ChartModel model = _model;
        for (int i = 0; i < model.Count; i++)
        {
            if (_stacked)
            {
                // The total at the end of the stack.
                Rect end = default;
                bool any = false;
                for (int s = 0; s < model.SeriesCount; s++)
                {
                    if (!TryBarRect(s, i, out Rect rect, out _) || IsHidden(s))
                        continue;
                    end = !any ? rect : Union(end, rect);
                    any = true;
                }

                if (any && i < _totalTexts.Length)
                    ValueLabel(c, _totalTexts[i], end, lh, color, paint);
                continue;
            }

            for (int s = 0; s < model.SeriesCount; s++)
            {
                if (TryBarRect(s, i, out Rect rect, out _))
                    ValueLabel(c, model.ValueTexts[s][i], rect, lh, color, paint, negative: _shown[s][i] < 0);
            }
        }
    }

    private static Rect Union(Rect a, Rect b)
    {
        float left = Math.Min(a.X, b.X), top = Math.Min(a.Y, b.Y);
        return new Rect(left, top, Math.Max(a.Right, b.Right) - left, Math.Max(a.Bottom, b.Bottom) - top);
    }

    /// <summary>A bar's value outside its end: above a column's cap, after a bar's tip.</summary>
    private void ValueLabel(CanvasContext c, string text, Rect bar, float lh, Color color, bool paint, bool negative = false)
    {
        float width = c.MeasureText(text).Width;
        Point at;
        if (_kind == ChartKind.Column)
        {
            at = new Point(bar.X + ((bar.Width - width) / 2), negative ? bar.Bottom + 2 : bar.Y - lh - 2);
        }
        else
        {
            bool endIsRight = !negative != _rtl;
            at = new Point(endIsRight ? bar.Right + 6 : bar.X - 6 - width, bar.Y + ((bar.Height - lh) / 2));
        }

        if (paint)
        {
            c.DrawText(text, at, color);
            return;
        }

        if (_labelBoxCount == _labelBoxes.Length)
            Array.Resize(ref _labelBoxes, _labelBoxes.Length * 2);
        _labelBoxes[_labelBoxCount++] = new Rect(at.X - LabelClearance, at.Y, width + (2 * LabelClearance), lh);
    }

    /// <summary>
    /// Draws a horizontal or vertical line, left out where it would cross a value label's box: a gridline or a reference
    /// line passes behind the label's text without striking through it.
    /// </summary>
    private void DrawLineAroundLabels(CanvasContext c, Point from, Point to, Color color, float width, DashPattern? dash = null)
    {
        bool horizontal = from.Y == to.Y;
        float across = horizontal ? from.Y : from.X;
        float start = horizontal ? Math.Min(from.X, to.X) : Math.Min(from.Y, to.Y);
        float end = horizontal ? Math.Max(from.X, to.X) : Math.Max(from.Y, to.Y);
        float half = width / 2;
        float cursor = start;
        while (cursor < end)
        {
            // The box that starts first along the line from the cursor on, among those the line crosses.
            float gapStart = end, gapEnd = end;
            for (int b = 0; b < _labelBoxCount; b++)
            {
                Rect box = _labelBoxes[b];
                float lo = horizontal ? box.X : box.Y, hi = horizontal ? box.Right : box.Bottom;
                float a = horizontal ? box.Y : box.X, z = horizontal ? box.Bottom : box.Right;
                if (across + half <= a || across - half >= z || hi <= cursor)
                    continue;
                float from2 = Math.Max(lo, cursor);
                if (from2 < gapStart || (from2 == gapStart && hi > gapEnd))
                {
                    gapStart = from2;
                    gapEnd = hi;
                }
            }

            if (gapStart > cursor)
            {
                Point a = horizontal ? new Point(cursor, across) : new Point(across, cursor);
                Point b = horizontal ? new Point(gapStart, across) : new Point(across, gapStart);
                if (dash is null)
                    c.DrawLine(a, b, color, width);
                else
                    c.StrokePath(c.NewPath().MoveTo(a.X, a.Y).LineTo(b.X, b.Y), color, width, dash: dash);
            }

            cursor = Math.Max(gapEnd, gapStart);
            if (gapStart >= end)
                break;
        }
    }

    /// <summary>
    /// The reference lines, 1.5 px dashed in the secondary text colour across the plot, which tells them from the solid
    /// gridlines and series.
    /// </summary>
    private void PaintReferenceLines(CanvasContext c)
    {
        if (_references.Count == 0)
            return;
        Color color = c.Resolve(ChartTokens.ReferenceLine);
        foreach (ChartReferenceLine line in _references)
        {
            if (_kind == ChartKind.Bar)
            {
                float x = Phys(ValueToX(line.Value));
                DrawLineAroundLabels(c, new Point(x, _py0), new Point(x, _py1), color, ReferenceWidth, s_referenceDash);
            }
            else
            {
                float y = ValueToY(line.Value);
                DrawLineAroundLabels(c, new Point(Phys(_px0), y), new Point(Phys(_px1), y), color, ReferenceWidth, s_referenceDash);
            }
        }
    }

    /// <summary>Each reference line's name and value at its end.</summary>
    private void PaintReferenceLabels(CanvasContext c, float lh, Color color)
    {
        for (int r = 0; r < _references.Count && r < _model.ReferenceLabels.Length; r++)
        {
            string label = _model.ReferenceLabels[r];
            float width = c.MeasureText(label).Width;
            if (_kind == ChartKind.Bar)
            {
                float x = ValueToX(_references[r].Value);
                c.DrawText(label, new Point(PhysLeft(Math.Min(x + 4, _w - width), width), _py0 - lh - 2), color);
            }
            else
            {
                float y = ValueToY(_references[r].Value);
                c.DrawText(label, new Point(PhysLeft(Math.Max(_px0, _px1 - width), width), y - lh - 1), color);
            }
        }
    }

    /// <summary>
    /// Whether two to four lines are named at their ends, and the room the names take: only when every shown line runs
    /// to the last position, the names fit in under a third of the width, and no two ends (where the lines come to
    /// rest) sit closer than a line of text. Otherwise the legend names them alone.
    /// </summary>
    private bool EndLabelsWidth(CanvasContext c, float lh, out float width)
    {
        width = 0;
        if (_kind != ChartKind.Line || !_endLabels)
            return false;
        Span<float> ys = stackalloc float[ChartTokens.SlotCount];
        int count = 0;
        for (int s = 0; s < _model.SeriesCount; s++)
        {
            if (IsHidden(s))
                continue;
            double[] values = _target[s];
            if (values.Length == 0 || double.IsNaN(values[^1]))
                return false;
            ys[count++] = ValueToY(values[^1]);
            width = Math.Max(width, c.MeasureText(_model.Names[s]).Width);
        }

        if (count is < 2 or > 4 || width + 10 > _w * 0.3f)
            return false;
        for (int a = 0; a < count; a++)
        {
            for (int b = a + 1; b < count; b++)
            {
                if (Math.Abs(ys[a] - ys[b]) < lh)
                    return false;
            }
        }

        return true;
    }

    /// <summary>Each shown line's name beside its last point.</summary>
    private void PaintEndLabels(CanvasContext c, float lh, Color color)
    {
        for (int s = 0; s < _model.SeriesCount; s++)
        {
            if (IsHidden(s))
                continue;
            double last = _shown[s][^1];
            if (double.IsNaN(last))
                continue;
            string name = _model.Names[s];
            float width = c.MeasureText(name).Width;
            c.DrawText(name, new Point(PhysLeft(_px1 + 8, width), ValueToY(last) - (lh / 2)), color);
        }
    }

    private void PaintHorizontal(CanvasContext c)
    {
        float lh = c.MeasureText("0").Height;
        float top = (_xTitle is null ? 0 : lh + 6) + (_references.Count > 0 ? lh + 4 : 0);
        float axisBand = lh + 6 + (_yTitle is null ? 0 : lh + 4);
        float plotHeight = Math.Max(1, _h - top - axisBand);
        ChartModel model = _model;

        string[] labels = ShortLabels(c, _w * 0.4f);
        float gutter = 0;
        foreach (string label in labels)
            gutter = Math.Max(gutter, c.MeasureText(label).Width);
        gutter += 12;

        float endPad = 12;
        if (ShowsValueLabels)
        {
            float widest = 0;
            if (_stacked)
            {
                foreach (string text in _totalTexts)
                    widest = Math.Max(widest, c.MeasureText(text).Width);
            }
            else
            {
                for (int s = 0; s < model.SeriesCount; s++)
                {
                    foreach (string text in model.ValueTexts[s])
                        widest = Math.Max(widest, c.MeasureText(text).Width);
                }
            }

            endPad = widest + 12;
        }

        _px0 = gutter;
        _px1 = Math.Max(_px0 + 1, _w - endPad);
        _py0 = top;
        _py1 = top + plotHeight;
        EnsureTicks(Math.Clamp((int)((_px1 - _px0) / 96), 1, 6), 0);
        UpdateShownDomain();

        Color secondary = c.Resolve(ChartTokens.SecondaryText);
        Color grid = c.Resolve(ChartTokens.Gridline);
        double baseValue = Math.Clamp(0, _shownMin, _shownMax);
        CollectLabelBoxes(c, lh, ShowsValueLabels);
        float widestTick = 0;
        foreach (string label in _valueTicks.Labels)
            widestTick = Math.Max(widestTick, c.MeasureText(label).Width);
        float tickSpacing = _valueTicks.Count > 1 ? Math.Abs(ValueToX(_valueTicks.Values[1]) - ValueToX(_valueTicks.Values[0])) : _px1 - _px0;
        int every = Math.Max(1, (int)Math.Ceiling((widestTick + 12) / Math.Max(1, tickSpacing)));
        for (int t = 0; t < _valueTicks.Count; t++)
        {
            double v = _valueTicks.Values[t];
            float x = ValueToX(v);
            if (x < _px0 - 0.5f || x > _px1 + 0.5f)
                continue;
            if (Math.Abs(v - baseValue) > 1e-9 * Math.Max(1, Math.Abs(v)))
                DrawLineAroundLabels(c, new Point(Phys(x), _py0), new Point(Phys(x), _py1), grid, 1);
            if (t % every == 0)
                DrawCentred(c, _valueTicks.Labels[t], x, _py1 + 6, secondary);
        }

        float baseX = Phys(ValueToX(baseValue));
        c.DrawLine(new Point(baseX, _py0), new Point(baseX, _py1), c.Resolve(ChartTokens.Baseline));

        float band = Band;
        for (int i = 0; i < labels.Length; i++)
        {
            float width = c.MeasureText(labels[i]).Width;
            float y = _py0 + ((i + 0.5f) * band) - (lh / 2);
            c.DrawText(labels[i], new Point(PhysLeft(gutter - 12 - width, width), y), secondary);
        }

        if (_xTitle is not null)
        {
            float width = c.MeasureText(_xTitle).Width;
            c.DrawText(_xTitle, new Point(PhysLeft(0, width), 0), secondary);
        }

        if (_yTitle is not null)
        {
            float width = c.MeasureText(_yTitle).Width;
            c.DrawText(_yTitle, new Point(PhysLeft(Math.Max(0, _px1 - width), width), _h - lh), secondary);
        }

        c.PushClip(PlotClip());
        PaintBars(c);
        PaintReferenceLines(c);
        c.PopClip();
        PaintReferenceLabels(c, lh, secondary);
        if (ShowsValueLabels)
            ValueLabels(c, lh, paint: true);
    }

    /// <summary>The categories' names, each shortened with an ellipsis to fit a width; worked out again only when the width or the data changes.</summary>
    private string[] ShortLabels(CanvasContext c, float limit)
    {
        if (_shortLabelsModel == _model && Math.Abs(_shortLabelsLimit - limit) < 0.5f)
            return _shortLabels;
        string[] labels = new string[_model.Count];
        for (int i = 0; i < labels.Length; i++)
        {
            string label = _model.PositionLabels[i];
            if (c.MeasureText(label).Width > limit)
            {
                int keep = label.Length - 1;
                while (keep > 1 && c.MeasureText(string.Concat(label.AsSpan(0, keep), Ellipsis)).Width > limit)
                    keep--;
                label = string.Concat(label.AsSpan(0, keep).TrimEnd(), Ellipsis);
            }

            labels[i] = label;
        }

        _shortLabels = labels;
        _shortLabelsLimit = limit;
        _shortLabelsModel = _model;
        return labels;
    }

    // ---- The segmented bar ----

    private float SegmentHeight => _tall ? 28 : 8;

    private void PaintSegments(CanvasContext c)
    {
        float lh = c.MeasureText("0").Height;
        ChartModel model = _model;
        for (int s = 0; s < model.SeriesCount; s++)
        {
            if (!TrySegmentRect(s, out Rect rect, out CornerRadii radii))
                continue;
            int slot = model.Slots[s];
            Color color = c.Resolve(ChartTokens.Series(slot));
            FillMark(c, slot, rect, radii, color);
            if (!_tall)
                continue;

            // The share at the block's leading edge, where it fits with room on both sides.
            string share = model.ShareTexts![s];
            float width = c.MeasureText(share).Width;
            if (width + 16 > rect.Width)
                continue;
            float x = _rtl ? rect.Right - 8 - width : rect.X + 8;
            if (ChartPatterns.Applies(c.Theme, slot))
                c.FillRoundedRect(new Rect(x - 4, rect.Y + ((rect.Height - lh) / 2), width + 8, lh), new CornerRadii(2), color); // The text stands on the colour, not on the pattern.
            c.DrawText(share, new Point(x, rect.Y + ((rect.Height - lh) / 2)), c.Resolve(ChartTokens.OnSeries(slot)));
        }
    }

    /// <summary>
    /// Where a part's block is: widths in proportion to the values, 2 px of surface between blocks, nothing for a part at
    /// zero. A thin bar is rounded fully at its two ends; a tall one rounds every block 4 px.
    /// </summary>
    private bool TrySegmentRect(int series, out Rect rect, out CornerRadii radii)
    {
        rect = default;
        radii = default;
        double total = 0;
        int parts = 0, firstPart = -1, lastPart = -1;
        for (int s = 0; s < _shown.Length; s++)
        {
            double v = _shown[s][0];
            if (!(v > 1e-12))
                continue;
            total += v;
            parts++;
            if (firstPart < 0)
                firstPart = s;
            lastPart = s;
        }

        double mine = _shown[series][0];
        if (!(mine > 1e-12) || total <= 0)
            return false;
        float height = SegmentHeight;
        float top = Math.Max(0, (_h - height) / 2);
        float available = Math.Max(0, _w - (SurfaceGap * (parts - 1)));
        float start = 0;
        for (int s = 0; s < series; s++)
        {
            double v = _shown[s][0];
            if (v > 1e-12)
                start += (float)(v / total * available) + SurfaceGap;
        }

        float width = (float)(mine / total * available);
        rect = new Rect(PhysLeft(start, width), top, width, height);
        if (_tall)
        {
            radii = new CornerRadii(Math.Min(BarRadius, width / 2));
        }
        else
        {
            float r = Math.Min(height / 2, width / 2);
            bool startEnd = series == firstPart, endEnd = series == lastPart;
            float left = (_rtl ? endEnd : startEnd) ? r : 0;
            float right = (_rtl ? startEnd : endEnd) ? r : 0;
            radii = new CornerRadii(left, right, right, left);
        }

        return true;
    }

    // ---- The overlay: the crosshair and the lifted mark ----

    private void PaintOverlay(CanvasContext c)
    {
        if (!_geometryValid || _activeSeries < 0 || _activeSeries >= _model.SeriesCount)
            return;
        int series = _activeSeries, index = _activeIndex;
        bool highContrast = c.Theme.Variant == ThemeVariant.HighContrast;
        Color surface = c.Resolve(ChartTokens.Surface);
        switch (_kind)
        {
            case ChartKind.Line:
            {
                float x = Phys(PositionX(series, index));
                c.DrawLine(new Point(x, _py0), new Point(x, _py1), c.Resolve(ChartTokens.Crosshair));
                for (int s = 0; s < _model.SeriesCount; s++)
                {
                    double v = _shown[s][index];
                    if (IsHidden(s) || double.IsNaN(v))
                        continue;
                    int slot = _model.Slots[s];
                    DrawMarker(c, slot, x, ValueToY(v), MarkerRadius, c.Resolve(ChartTokens.Series(slot)), surface, highContrast);
                }

                break;
            }

            case ChartKind.Scatter:
            {
                int slot = _model.Slots[series];
                float x = Phys(PositionX(series, index)), y = ValueToY(_shown[series][index]);
                DrawMarker(c, slot, x, y, MarkerRadius + 2, c.Resolve(ChartTokens.Series(slot)), surface, highContrast);
                Lift(c, new Rect(x - MarkerRadius - 4, y - MarkerRadius - 4, (MarkerRadius + 4) * 2, (MarkerRadius + 4) * 2), new CornerRadii(MarkerRadius + 4));
                break;
            }

            case ChartKind.SegmentedBar:
                if (TrySegmentRect(series, out Rect block, out CornerRadii blockRadii))
                    Lift(c, block, blockRadii);
                break;
            default:
                if (TryBarRect(series, index, out Rect bar, out CornerRadii barRadii))
                    Lift(c, bar, barRadii);
                break;
        }
    }

    /// <summary>The active mark lifts: a light wash over it, and in high contrast an outline around it in Highlight.</summary>
    private static void Lift(CanvasContext c, Rect mark, CornerRadii radii)
    {
        Color wash = c.Resolve(ChartTokens.HoverOverlay);
        if (wash.A > 0)
            c.FillRoundedRect(mark, radii, wash);
        Color outline = c.Resolve(ChartTokens.HoverOutline);
        if (outline.A > 0)
        {
            Rect ring = new(mark.X - 3, mark.Y - 3, mark.Width + 6, mark.Height + 6);
            c.DrawRect(ring, Color.Transparent, outline, 2, new CornerRadii(radii.TopLeft + 3, radii.TopRight + 3, radii.BottomRight + 3, radii.BottomLeft + 3));
        }
    }

    // ---- Hit testing ----

    /// <summary>
    /// The point under the pointer, in the plot's coordinates: the nearest x on a line chart (a crosshair snaps to it), the
    /// bar or segment within the category band under it, the nearest point of a scatter chart.
    /// </summary>
    private bool HitTest(Point p, out int series, out int index)
    {
        series = -1;
        index = -1;
        if (!_geometryValid || _model.SeriesCount == 0)
            return false;
        float along = _rtl ? _w - p.X : p.X;
        switch (_kind)
        {
            case ChartKind.Line:
                if (along < _px0 - HitSlop || along > _px1 + HitSlop || p.Y < _py0 - HitSlop || p.Y > _py1 + HitSlop || _model.Count == 0)
                    return false;
                index = NearestPosition(along);
                float best = float.PositiveInfinity;
                for (int s = 0; s < _model.SeriesCount; s++)
                {
                    if (IsHidden(s))
                        continue;
                    double v = _shown[s][index];
                    float d = double.IsNaN(v) ? float.MaxValue : Math.Abs(ValueToY(v) - p.Y);
                    if (series < 0 || d < best)
                    {
                        best = d;
                        series = s;
                    }
                }

                return series >= 0;
            case ChartKind.Scatter:
            {
                if (along < _px0 - HitSlop || along > _px1 + HitSlop || p.Y < _py0 - HitSlop || p.Y > _py1 + HitSlop)
                    return false;
                float nearest = float.PositiveInfinity;
                for (int s = 0; s < _model.SeriesCount; s++)
                {
                    if (IsHidden(s))
                        continue;
                    for (int i = 0; i < _shown[s].Length; i++)
                    {
                        double v = _shown[s][i];
                        if (double.IsNaN(v))
                            continue;
                        float dx = PositionX(s, i) - along, dy = ValueToY(v) - p.Y;
                        float d = (dx * dx) + (dy * dy);
                        if (d < nearest)
                        {
                            nearest = d;
                            series = s;
                            index = i;
                        }
                    }
                }

                return series >= 0;
            }

            case ChartKind.SegmentedBar:
            {
                if (p.Y < 0 || p.Y > _h)
                    return false;
                float nearest = float.PositiveInfinity;
                for (int s = 0; s < _model.SeriesCount; s++)
                {
                    if (!TrySegmentRect(s, out Rect rect, out _))
                        continue;
                    float d = p.X < rect.X ? rect.X - p.X : p.X > rect.Right ? p.X - rect.Right : 0;
                    if (d < nearest)
                    {
                        nearest = d;
                        series = s;
                    }
                }

                index = 0;
                return series >= 0 && nearest <= HitSlop;
            }

            default:
            {
                bool bars = _kind == ChartKind.Bar;
                float across = bars ? p.Y : along;
                float lengthwise = bars ? along : p.Y;
                float low = bars ? _py0 : _px0, high = bars ? _py1 : _px1;
                float lengthLow = bars ? _px0 : _py0, lengthHigh = bars ? _px1 : _py1;
                if (across < low || across >= high || lengthwise < lengthLow - HitSlop || lengthwise > lengthHigh + HitSlop || _model.Count == 0)
                    return false;
                index = Math.Clamp((int)((across - low) / Band), 0, _model.Count - 1);
                float nearest = float.PositiveInfinity;
                for (int s = 0; s < _model.SeriesCount; s++)
                {
                    if (IsHidden(s) || !TryBarRect(s, index, out Rect rect, out _))
                        continue;
                    float d;
                    if (_stacked)
                    {
                        // The segment the pointer is level with, or the nearest one along the stack.
                        float start = bars ? rect.X : rect.Y, end = bars ? rect.Right : rect.Bottom;
                        float at = bars ? p.X : p.Y;
                        d = at < start ? start - at : at > end ? at - end : 0;
                    }
                    else
                    {
                        float mid = bars ? rect.Y + (rect.Height / 2) : rect.X + (rect.Width / 2);
                        d = Math.Abs(mid - (bars ? p.Y : p.X));
                    }

                    if (d < nearest)
                    {
                        nearest = d;
                        series = s;
                    }
                }

                return series >= 0;
            }
        }
    }

    private int NearestPosition(float along)
    {
        int n = _model.Count;
        if (_model.XKind == ChartXKind.Category)
        {
            if (n <= 1)
                return 0;
            return Math.Clamp((int)MathF.Round((along - _px0) / ((_px1 - _px0) / (n - 1))), 0, n - 1);
        }

        int best = 0;
        float distance = float.PositiveInfinity;
        for (int i = 0; i < n; i++)
        {
            float d = Math.Abs(PositionX(0, i) - along);
            if (d < distance)
            {
                distance = d;
                best = i;
            }
        }

        return best;
    }

    /// <summary>
    /// Where the readout points, in the plot's physical coordinates: the active mark (a bar's or a block's rectangle, a
    /// point's marker) and the pointer reading it, so that the readout never opens under the pointer; for a line chart,
    /// the span around the crosshair the pointer snaps to it from, from the plot's top to its bottom.
    /// </summary>
    private bool TryGetAnchor(out Rect anchor)
    {
        anchor = default;
        if (!_geometryValid || _activeSeries < 0 || _activeSeries >= _model.SeriesCount)
            return false;
        int series = _activeSeries, index = _activeIndex;
        switch (_kind)
        {
            case ChartKind.Line:
            {
                int n = _model.Count;
                float x = PositionX(series, index);
                float before = index > 0 ? (x - PositionX(series, index - 1)) / 2 : HitSlop;
                float after = index < n - 1 ? (PositionX(series, index + 1) - x) / 2 : HitSlop;
                float a = Phys(x - before), b = Phys(x + after);
                anchor = new Rect(Math.Min(a, b), _py0, Math.Abs(b - a), _py1 - _py0);
                return true;
            }

            case ChartKind.Scatter:
                double v = _shown[series][index];
                if (double.IsNaN(v))
                    return false;
                const float r = MarkerRadius + RingWidth;
                anchor = new Rect(Phys(PositionX(series, index)) - r, ValueToY(v) - r, 2 * r, 2 * r);
                break;
            case ChartKind.SegmentedBar:
                if (!TrySegmentRect(series, out anchor, out _))
                    return false;
                break;
            default:
                if (!TryBarRect(series, index, out anchor, out _))
                {
                    float centre = (_kind == ChartKind.Bar ? _py0 : _px0) + ((index + 0.5f) * Band);
                    anchor = _kind == ChartKind.Bar
                        ? new Rect(PhysLeft(_px0, 0), centre, 0, 0)
                        : new Rect(Phys(centre), ValueToY(Math.Clamp(0, _shownMin, _shownMax)), 0, 0);
                }

                break;
        }

        if (_activeFromPointer)
            anchor = Union(anchor, new Rect(_pointer.X, _pointer.Y, 0, 0));
        return true;
    }

    /// <summary>
    /// Where a mark is drawn now, in window coordinates: a bar's or a block's rectangle, or a point's centre as an empty
    /// rectangle there. What tests aim the pointer at.
    /// </summary>
    internal bool TryGetMarkBounds(int series, int index, out Rect bounds)
    {
        bounds = default;
        if (!TryGetMarkRect(series, index, out Rect local))
            return false;
        Rect plot = _plot.BoundsInWindow;
        bounds = new Rect(plot.X + local.X, plot.Y + local.Y, local.Width, local.Height);
        return true;
    }

    /// <summary>A point's element, in the chart's coordinates: its mark, or its place on the baseline where it draws none.</summary>
    internal Rect ItemBounds(int series, int index)
    {
        if (!_geometryValid || series >= _shown.Length)
            return default;
        const float r = MarkerRadius + RingWidth;
        if (!TryGetMarkRect(series, index, out Rect mark))
        {
            if (_kind == ChartKind.SegmentedBar)
                return default;
            float x = _kind == ChartKind.Bar ? Phys(ValueToX(Math.Clamp(0, _shownMin, _shownMax))) : Phys(PositionX(series, index));
            float y = _kind == ChartKind.Bar ? _py0 + ((index + 0.5f) * Band) : ValueToY(Math.Clamp(0, _shownMin, _shownMax));
            mark = float.IsFinite(x) ? new Rect(x, y, 0, 0) : new Rect(Phys(_px0), y, 0, 0);
        }

        if (mark.Width == 0 && mark.Height == 0)
            mark = new Rect(mark.X - r, mark.Y - r, 2 * r, 2 * r);
        return new Rect(mark.X, mark.Y + _plotTop, mark.Width, mark.Height);
    }

    /// <summary>The part of the plot a run of points takes, from one place in reading order to another, in the chart's coordinates.</summary>
    internal Rect ItemSpan(int series, int first, int last)
    {
        if (!_geometryValid || last < first)
            return default;
        float half = _kind is ChartKind.Column or ChartKind.Bar ? Band / 2 : MarkerRadius + RingWidth;
        if (_kind == ChartKind.Bar)
            return new Rect(PhysLeft(_px0, _px1 - _px0), _plotTop + _py0 + (first * Band), _px1 - _px0, (last - first + 1) * Band);
        float a = PositionX(series, _model.IndexAt(series, first)) - half, b = PositionX(series, _model.IndexAt(series, last)) + half;
        return float.IsFinite(a) && float.IsFinite(b)
            ? new Rect(PhysLeft(a, b - a), _plotTop + _py0, b - a, _py1 - _py0)
            : new Rect(PhysLeft(_px0, _px1 - _px0), _plotTop + _py0, _px1 - _px0, _py1 - _py0);
    }

    /// <summary>Where a mark is drawn now, in the plot's physical coordinates.</summary>
    private bool TryGetMarkRect(int series, int index, out Rect local)
    {
        local = default;
        if (!_geometryValid || series < 0 || series >= _model.SeriesCount)
            return false;
        switch (_kind)
        {
            case ChartKind.Line:
            case ChartKind.Scatter:
                double v = _shown[series][index];
                if (double.IsNaN(v))
                    return false;
                local = new Rect(Phys(PositionX(series, index)), ValueToY(v), 0, 0);
                break;
            case ChartKind.SegmentedBar:
                if (!TrySegmentRect(series, out local, out _))
                    return false;
                break;
            default:
                if (!TryBarRect(series, index, out local, out _))
                    return false;
                break;
        }

        return true;
    }

    /// <summary>A value label's box as last drawn, in window coordinates: what lines leave clear.</summary>
    internal bool TryGetLabelBox(int index, out Rect bounds)
    {
        bounds = default;
        if (index < 0 || index >= _labelBoxCount)
            return false;
        Rect box = _labelBoxes[index];
        Rect plot = _plot.BoundsInWindow;
        bounds = new Rect(plot.X + box.X, plot.Y + box.Y, box.Width, box.Height);
        return true;
    }
}
