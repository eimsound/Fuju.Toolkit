using System.Numerics;
using Fuju.Accessibility;
using Fuju.Fluent;
using Fuju.Input;
using Fuju.Typography;

namespace Fuju.Charts;

/// <summary>
/// A chart made by <see cref="ChartsUI"/>'s factories: a line, column, bar or scatter chart, or a segmented bar. It
/// draws its marks and axes itself; its legend, its table toggle, its table view and its readout are nodes of Fuju and
/// the design.
/// </summary>
/// <remarks>
/// The chart is a figure to assistive technology, described by its kind, its series and their ranges, with the point
/// under the keyboard or the pointer as its value. Its points are elements inside it, each with its name and value, under
/// their series where there are several; the point the arrow keys are on has the focus. A series of more than a hundred
/// points offers ranges of them, which list their points when opened or reached. Give the chart a name with
/// <c>.AccessibleName(...)</c>.
/// </remarks>
public sealed partial class ChartNode : Layout
{
    private const float HeaderGap = 8;
    private const float DefaultWidth = 480;
    private const float DefaultHeight = 240;

    private static Style? s_style;
    private static Style? s_legendEntryStyle;

    private readonly ChartKind _kind;
    private readonly RowLayout _header;
    private readonly WrapLayout _legend;
    private readonly Node _tableToggle;
    private readonly CanvasNode _plot;
    private readonly CanvasNode _overlay;
    private readonly ShowNode _tableHost;
    private readonly List<TooltipRow> _rows = [];
    private readonly Signal<bool> _tooltipOpen = new(false);
    private readonly AnchorMark _anchorMark = new();
    private Rect _tooltipAnchor; // The active mark, in the plot's physical coordinates; the anchor mark is laid out there.
    private Node? _tooltip;
    private TextNode? _tooltipHeader;
    private ColumnLayout? _tooltipRows;
    private readonly Signal<string[]> _legendNames = new([]);
    private readonly Signal<int> _legendVersion = new(0);
    private readonly Animator _animator;
    private readonly ChartItems _items;
    private readonly Dictionary<string, int> _slotMemory = new(StringComparer.Ordinal);
    private readonly HashSet<string> _hidden = new(StringComparer.Ordinal);
    private readonly List<ChartReferenceLine> _references = [];
    private readonly Signal<ChartData?> _shownData = new(null);
    private readonly Signal<bool> _showsTable = new(false);

    private ChartData? _data;
    private ChartModel _model = ChartModel.Empty;
    private Func<double, UiLocale, string> _format = ChartScale.Full;
    private ChartStrings _strings = null!; // Both set by the binding the constructor starts.
    private UiLocale _locale = null!;
    private bool _stacked;
    private bool _area;
    private bool _markers;
    private bool? _valueLabels;
    private bool _endLabels = true;
    private bool _legendShown = true;
    private bool _tableToggleShown = true;
    private bool _tall;
    private string? _xTitle;
    private string? _yTitle;

    // What is shown: the values the marks are drawn at, moving from _from to _target while the data animates.
    private double[][] _from = [];
    private double[][] _target = [];
    private double[][] _shown = [];
    private double[][] _fromX = [];
    private double[][] _shownX = [];
    private Track _track;
    private float _progress = 1;
    private double _fromMin = double.NaN;
    private double _fromMax = double.NaN;
    private bool _ticksDirty = true;

    // The point under the keyboard or the pointer.
    private int _activeSeries = -1;
    private int _activeIndex = -1;
    private bool _activeFromPointer;
    private Point _pointer; // Where the pointer is over the plot, while it reads a point.
    private float _plotTop;

    internal ChartNode(ChartKind kind, Func<ChartData> data)
    {
        _kind = kind;
        _animator = new Animator(this);
        _items = new ChartItems(this);
        _plot = new CanvasNode(PaintPlot);
        _overlay = new CanvasNode(PaintOverlay);
        // Tabular figures: the axis's numbers stand in a column and the labels at bar ends line up, as the method sets
        // numbers that align (proportional figures are for a number standing alone, which a chart does not draw).
        _plot.TextStyle(FluentTextStyles.Caption).FontFeatures(FontFeatures.TabularFigures).AccessibilityHidden();
        _overlay.AccessibilityHidden();

        _legend = UI.Wrap(UI.For(() => _legendNames.Value, static name => name, BuildLegendEntry)).Gap(4);
        _tableHost = UI.Show(() => _showsTable.Value, () => ChartTable.Build(() => _shownData.Value, () => new ChartTable.TableOptions(_format, _references, _xTitle, _yTitle)));
        // The toggle shows and hides the table, so it controls it, as a disclosure button controls its region.
        _tableToggle = FluentUI.ToggleButton((Func<string>)(static () => ChartStrings.Current.Table), () => _showsTable.Value, ShowTable).Controls(_tableHost);
        _header = UI.Row(_legend.Grow(), _tableToggle).Gap(8).AlignItems(Align.Start);

        AddChild(_header);
        AddChild(_plot);
        AddChild(_overlay);
        AddChild(_tableHost);
        AddChild(_anchorMark);

        // The readout opens in a popup, as the design's tooltips do, so that it shows over whatever follows the chart. It
        // is anchored to a node laid out over the active mark, so that it moves with the chart, scrolled or laid out anew.
        PopupPresenter look = AppTheme.Design.Popups;
        PopupOptions tooltip = new()
        {
            Direction = kind == ChartKind.Line ? PopupDirection.End : PopupDirection.Above,
            Align = PopupAlign.Center,
            Gap = kind == ChartKind.Line ? 12 : 8,
            Margin = look.ToolTipShadowMargin,
            Backdrop = look.ToolTipBackdrop,
            LightDismiss = false,
            TakesKeyboard = false,
            Anchor = _anchorMark,
        };
        AttachFragment(UI.ShowPopup(() => _tooltipOpen.Value, BuildTooltip, tooltip));

        this.Style(s_style ??= Freeze(new Style().FocusVisible(static s => s.FocusVisual())))
            .Focusable()
            .OnPointerMoved(OnPointerMoved)
            .OnControlKeyDown(OnKey)
            .OnFocusChanged(OnFocusChanged);
        HoverProbe probe = new(this);
        AttachFragment(probe);
        probe.InteractionStateFrom(this);

        Binding<Wording<ChartStrings>>.Start(this, static () => new(ChartStrings.Current, UiLocale.Current), static (node, words) =>
        {
            var chart = (ChartNode)node;
            (chart._strings, chart._locale) = (words.Strings, words.Locale);
            chart.Rebuild(animate: false);
        });
        Binding<ChartData>.Start(this, data, static (node, d) => ((ChartNode)node).SetData(d));
    }

    // ---- Options ----

    /// <summary>What the chart is.</summary>
    public ChartKind Kind => _kind;

    /// <summary>Whether a column or bar chart stacks its series in one bar per category instead of setting them side by side.</summary>
    public bool IsStacked
    {
        get => _stacked;
        set => Change(ref _stacked, value, retarget: true);
    }

    /// <summary>Whether a line chart washes the area under each line in its colour, at a tenth of its opacity.</summary>
    public bool ShowsArea
    {
        get => _area;
        set => Change(ref _area, value);
    }

    /// <summary>Whether a line chart marks each point with an 8 px marker in a 2 px ring of the surface. Always on in high contrast.</summary>
    public bool ShowsMarkers
    {
        get => _markers;
        set => Change(ref _markers, value);
    }

    /// <summary>
    /// Whether bars and columns carry their value at their end (a stack its total). By default a bar chart of one series
    /// does, and other charts do not.
    /// </summary>
    public bool ShowsValueLabels
    {
        get => _valueLabels ?? (_kind == ChartKind.Bar && _model.SeriesCount == 1);
        set
        {
            _valueLabels = value;
            Invalidate(layout: true);
        }
    }

    /// <summary>Whether a line chart of two to four series names each line at its end, where the ends sit apart. On by default.</summary>
    public bool ShowsEndLabels
    {
        get => _endLabels;
        set => Change(ref _endLabels, value);
    }

    /// <summary>
    /// Whether the legend shows. It lists two or more series (none for one series) and toggles them; on by default. Turn
    /// it off only where something else names the series, such as one legend for a table of segmented bars.
    /// </summary>
    public bool ShowsLegend
    {
        get => _legendShown;
        set
        {
            _legendShown = value;
            UpdateHeader();
        }
    }

    /// <summary>
    /// Whether the chart offers the toggle that shows its values as a table. On by default: tooltips never gate a value.
    /// Turn it off only where the application shows the same values another way (<see cref="ChartsUI.DataTable"/>).
    /// </summary>
    public bool ShowsTableToggle
    {
        get => _tableToggleShown;
        set
        {
            _tableToggleShown = value;
            UpdateHeader();
        }
    }

    /// <summary>Whether the table view shows in place of the plot.</summary>
    public bool ShowsTable
    {
        get => _showsTable.Peek();
        set => ShowTable(value);
    }

    /// <summary>
    /// Whether a segmented bar is the tall form (28 px blocks with their shares printed where they fit) rather than the
    /// thin one (an 8 px bar with no text).
    /// </summary>
    public bool IsTall
    {
        get => _tall;
        set => Change(ref _tall, value, retarget: false, layout: true);
    }

    /// <summary>How values are written in the tooltip, the table, value labels and the description; <c>1,284.5</c> as the region writes it by default.</summary>
    public Func<double, string> ValueFormat
    {
        get => FormatValue;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            FormatValues((number, _) => value(number));
        }
    }

    internal void FormatValues(Func<double, UiLocale, string> format)
    {
        _format = format;
        Rebuild(animate: false);
    }

    private string FormatValue(double value) => _format(value, _locale);

    /// <summary>The title of the horizontal axis, shown at its end and before x values in a scatter chart's readout.</summary>
    public string? XAxisTitle
    {
        get => _xTitle;
        set
        {
            _xTitle = value;
            Rebuild(animate: false);
        }
    }

    /// <summary>The title of the value axis, shown above it, at its start.</summary>
    public string? ValueAxisTitle
    {
        get => _yTitle;
        set
        {
            _yTitle = value;
            Rebuild(animate: false);
        }
    }

    /// <summary>The reference lines, in the order added.</summary>
    public IReadOnlyList<ChartReferenceLine> ReferenceLines => _references;

    /// <summary>Adds a reference line: a target, a limit or an average across the plot, named at its end.</summary>
    public void AddReferenceLine(ChartReferenceLine line)
    {
        ArgumentNullException.ThrowIfNull(line.Name);
        _references.Add(line);
        Rebuild(animate: false);
    }

    /// <summary>Whether a series shows: a series the legend hid does not, and the others keep their colours.</summary>
    public bool IsSeriesVisible(string name) => !_hidden.Contains(name);

    /// <summary>Shows or hides a series, as its legend entry does. The others keep their colours; the axis follows the series shown.</summary>
    public void SetSeriesVisible(string name, bool visible)
    {
        ArgumentNullException.ThrowIfNull(name);
        if (visible ? !_hidden.Remove(name) : !_hidden.Add(name))
            return;
        _legendVersion.Value = _legendVersion.Peek() + 1;

        if (_activeSeries >= 0 && _model.Names[_activeSeries] == name)
            ClearActive();
        Retarget(animate: IsMounted);
        Invalidate(layout: true);
        InvalidateSemantics();
    }

    private void Change(ref bool field, bool value, bool retarget = false, bool layout = true)
    {
        if (field == value)
            return;
        field = value;
        if (retarget)
            Retarget(animate: IsMounted);
        UpdateLegendKeys();
        Invalidate(layout);
    }

    private void Invalidate(bool layout)
    {
        _ticksDirty = true;
        _plot.Invalidate();
        _overlay.Invalidate();
        if (layout)
            InvalidateLayout();
    }

    private static Style Freeze(Style style)
    {
        style.Freeze();
        return style;
    }

    // ---- Data ----

    private void SetData(ChartData data)
    {
        ArgumentNullException.ThrowIfNull(data);
        ChartModel.Validate(_kind, data);
        _data = data;
        Rebuild(animate: IsMounted);
    }

    private void Rebuild(bool animate)
    {
        if (_data is null)
            return;
        ChartModel previous = _model;
        _model = ChartModel.Build(_kind, _data, _slotMemory, FormatValue, _references, _xTitle, _yTitle, _strings, _locale);
        if (_activeSeries >= 0)
        {
            // Keep the point under the keyboard where it is, if it still exists.
            int series = Array.IndexOf(_model.Names, previous.Names[_activeSeries]);
            if (series < 0 || _activeIndex >= _model.Values[series].Length)
                ClearActive();
            else
                _activeSeries = series;
        }

        Retarget(animate, previous);
        RebuildLegend();
        RebuildTooltipRows();
        UpdateTooltip();
        _shownData.Value = _data;
        Invalidate(layout: true);
        InvalidateSemantics();
    }

    /// <summary>
    /// Works out the values the marks head for (a hidden series' share of a stack goes to zero) and starts the marks moving
    /// there from where they are, matched by series name and position.
    /// </summary>
    private void Retarget(bool animate, ChartModel? previous = null)
    {
        ChartModel model = _model;
        previous ??= model;
        int count = model.SeriesCount;
        bool collapses = _stacked || _kind == ChartKind.SegmentedBar;
        double[][] target = new double[count][];
        for (int s = 0; s < count; s++)
        {
            double[] values = model.Values[s];
            target[s] = new double[values.Length];
            bool hidden = _hidden.Contains(model.Names[s]);
            for (int i = 0; i < values.Length; i++)
                target[s][i] = hidden && collapses ? 0 : values[i];
        }

        double[][] from = new double[count][];
        double[][] fromX = new double[count][];
        double[][] shownX = new double[count][];
        bool grows = _kind is ChartKind.Column or ChartKind.Bar or ChartKind.SegmentedBar;
        for (int s = 0; s < count; s++)
        {
            int before = Array.IndexOf(previous.Names, model.Names[s]);
            double[]? old = animate && before >= 0 && before < _shown.Length ? _shown[before] : null;
            double[]? oldX = animate && before >= 0 && before < _shownX.Length ? _shownX[before] : null;
            from[s] = new double[target[s].Length];
            fromX[s] = new double[target[s].Length];
            shownX[s] = new double[target[s].Length];
            double[]? x = model.Xs?[s];
            for (int i = 0; i < target[s].Length; i++)
            {
                double t = target[s][i];
                double o = old is not null && i < old.Length ? old[i] : double.NaN;
                from[s][i] = !animate ? t : !double.IsNaN(o) ? o : grows ? 0 : t;
                double tx = x is null ? 0 : x[i];
                double ox = oldX is not null && i < oldX.Length ? oldX[i] : double.NaN;
                fromX[s][i] = animate && !double.IsNaN(ox) ? ox : tx;
                shownX[s][i] = fromX[s][i];
            }
        }

        _target = target;
        _from = from;
        _fromX = fromX;
        _shownX = shownX;
        _shown = new double[count][];
        for (int s = 0; s < count; s++)
            _shown[s] = (double[])from[s].Clone();
        _totalTexts = TotalTexts();
        _fromMin = animate ? _shownMin : double.NaN;
        _fromMax = animate ? _shownMax : double.NaN;
        _ticksDirty = true;

        if (animate && WindowHost is { } host)
        {
            Motion motion = host.Theme.Get(FluentMotion.PointToPoint);
            _track.SnapTo(Vector4.Zero);
            _track.StartTween(Vector4.Zero, Vector4.UnitX, motion);
            _progress = 0;
            host.Clock.Add(_animator);
        }
        else
        {
            _track.SnapTo(Vector4.UnitX);
            _progress = 1;
            Interpolate();
        }
    }

    private bool Tick(TimeSpan now, bool reduceMotion)
    {
        bool running = _track.Advance(now, reduceMotion);
        _progress = running ? Math.Clamp(_track.Value.X, 0, 1) : 1;
        Interpolate();
        _plot.Invalidate();
        _overlay.Invalidate();
        UpdateTooltipAnchor(); // The readout follows its mark.
        if (!running)
            InvalidateSemantics(); // The points' elements are where their marks came to rest.
        return running;
    }

    private void Interpolate()
    {
        double p = _progress;
        for (int s = 0; s < _shown.Length; s++)
        {
            double[] shown = _shown[s], from = _from[s], target = _target[s];
            for (int i = 0; i < shown.Length; i++)
            {
                double t = target[i], f = from[i];
                shown[i] = p >= 1 || double.IsNaN(t) || double.IsNaN(f) ? t : f + ((t - f) * p);
            }

            if (_model.Xs?[s] is { } x)
            {
                double[] shownX = _shownX[s], fromX = _fromX[s];
                for (int i = 0; i < shownX.Length && i < x.Length; i++)
                    shownX[i] = p >= 1 ? x[i] : fromX[i] + ((x[i] - fromX[i]) * p);
            }
        }
    }

    private sealed class Animator(ChartNode owner) : IAnimator
    {
        public bool Tick(TimeSpan now, bool reduceMotion) => owner.Tick(now, reduceMotion);
    }

    /// <inheritdoc/>
    protected override void OnUnmount()
    {
        WindowHost?.Clock.Remove(_animator);
        base.OnUnmount();
    }

    // ---- Legend and table ----

    private bool LegendShows => _legendShown && (_model.SeriesCount >= 2 || _kind == ChartKind.SegmentedBar);

    private KeyShape KeyShapeOfSeries => _kind switch
    {
        ChartKind.Line => KeyShape.Line,
        ChartKind.Scatter => KeyShape.Point,
        _ => KeyShape.Swatch,
    };

    private void RebuildLegend()
    {
        string[] names = _legendNames.Peek();
        if (!names.AsSpan().SequenceEqual(_model.Names))
            _legendNames.Value = _model.Names;
        UpdateLegendKeys();
        UpdateHeader();
    }

    private void UpdateLegendKeys() => _legendVersion.Value = _legendVersion.Peek() + 1;

    /// <summary>The version of what the legend shows (visibility, slots, key shapes); legend entries follow it.</summary>
    internal int LegendVersion => _legendVersion.Value;

    /// <summary>Whether a series shows, read as tracked state for the legend.</summary>
    private bool IsShownTracked(string name)
    {
        _ = _legendVersion.Value;
        return !_hidden.Contains(name);
    }

    /// <summary>How a series' legend key looks now.</summary>
    internal void LegendKeyLook(string name, out int slot, out KeyShape shape, out bool marker, out bool hollow)
    {
        int s = Array.IndexOf(_model.Names, name);
        slot = s >= 0 ? _model.Slots[s] : 1;
        shape = KeyShapeOfSeries;
        marker = _markers;
        hollow = _hidden.Contains(name);
    }

    private void UpdateHeader()
    {
        _legend.IsVisible = LegendShows;
        _tableToggle.IsVisible = _tableToggleShown;
        _header.IsVisible = _legend.IsVisible || _tableToggle.IsVisible;
        InvalidateLayout();
    }

    private void ShowTable(bool show)
    {
        if (_showsTable.Peek() == show)
            return;
        _showsTable.Value = show;
        ClearActive();
        _plot.IsVisible = !show;
        _overlay.IsVisible = !show;
        InvalidateLayout();
        InvalidateSemantics();
    }

    private static Style LegendEntryStyle => s_legendEntryStyle ??= Freeze(new Style()
        .Padding(new Insets(6, 4, 8, 4))
        .CornerRadius(FluentMetrics.ControlCornerRadius)
        .Background(FluentColors.SubtleFillColorTransparent)
        .Hover(static s => s.Background(FluentColors.SubtleFillColorSecondary))
        .Pressed(static s => s.Background(FluentColors.SubtleFillColorTertiary))
        .FocusVisible(static s => s.FocusVisual()));

    /// <summary>A legend entry: the series' key and name, a check box that shows or hides the series.</summary>
    private Node BuildLegendEntry(string name)
    {
        TextNode label = UI.Text(name)
            .TextStyle(FluentTextStyles.Caption)
            .Foreground(() => IsShownTracked(name) ? ChartTokens.SecondaryText : ChartTokens.HiddenText);
        return UI.Row(new ChartKey(this, name), label)
            .Gap(6)
            .AlignItems(Align.Baseline)
            .Style(LegendEntryStyle)
            .Checkable(() => IsShownTracked(name), v => SetSeriesVisible(name, v));
    }

    // ---- The readout ----

    /// <summary>A row of the tooltip: a line key, the value (strong) and the series' name (secondary).</summary>
    private sealed class TooltipRow
    {
        public TooltipRow()
        {
            Key = new ChartKey();
            Value = UI.Text("").FontWeight(600).FontFeatures(FontFeatures.TabularFigures).AccessibilityHidden(); // A column of values.
            Name = UI.Text("").Foreground(ChartTokens.SecondaryText).AccessibilityHidden();
            Node = UI.Row(Key, Value, Name).Gap(6).AlignItems(Align.Baseline);
        }

        public ChartKey Key { get; }

        public TextNode Value { get; }

        public TextNode Name { get; }

        public RowLayout Node { get; }
    }

    /// <summary>The readout's content, made each time its popup opens: a header and a row per series it lists.</summary>
    private Node BuildTooltip()
    {
        _tooltipHeader = UI.Text("");
        _tooltipRows = UI.Column().Gap(2);
        _rows.Clear();
        RebuildTooltipRows();
        FillTooltip();
        PopupPresenter look = AppTheme.Design.Popups;
        _tooltip = look.AnimateToolTip(look.ToolTip(UI.Column(_tooltipHeader, _tooltipRows).Gap(4))).AccessibilityHidden();
        return _tooltip;
    }

    private void RebuildTooltipRows()
    {
        if (_tooltipRows is null)
            return;
        int wanted = Math.Max(1, _kind == ChartKind.Line ? _model.SeriesCount : 1) + _references.Count;
        if (_rows.Count >= wanted)
            return;
        while (_rows.Count < wanted)
            _rows.Add(new TooltipRow());
        Node[] nodes = new Node[_rows.Count];
        for (int r = 0; r < nodes.Length; r++)
            nodes[r] = _rows[r].Node;
        _tooltipRows.ReplaceChildren(nodes);
    }

    /// <summary>Opens, fills and points the readout at the active point, or closes it while there is none.</summary>
    private void UpdateTooltip()
    {
        if (_activeSeries < 0 || _activeSeries >= _model.SeriesCount)
        {
            _tooltipOpen.Value = false;
            return;
        }

        UpdateTooltipAnchor();
        FillTooltip();
        _tooltipOpen.Value = true;
    }

    /// <summary>Moves the anchor mark to the active mark, if it moved: a layout of the chart places it there.</summary>
    private void UpdateTooltipAnchor()
    {
        if (_activeSeries >= 0 && TryGetAnchor(out Rect anchor) && anchor != _tooltipAnchor)
        {
            _tooltipAnchor = anchor;
            InvalidateLayout();
        }
    }

    /// <summary>
    /// An empty node over the active mark, which the readout's popup is anchored to: the popup follows a node wherever it
    /// moves in the window.
    /// </summary>
    private sealed class AnchorMark : Node
    {
        public AnchorMark() => this.AccessibilityHidden();

        /// <inheritdoc/>
        protected override Size MeasureContent(LayoutPass pass, in Constraints constraints, in Edges padding) =>
            constraints.Constrain(default);

        /// <inheritdoc/>
        protected override bool HitsContent(float x, float y) => false;
    }

    /// <summary>Where the readout's popup is anchored now, in the window's coordinates.</summary>
    internal Rect TooltipAnchorBounds => _anchorMark.BoundsInWindow;

    private void FillTooltip()
    {
        ChartModel model = _model;
        if (_tooltipHeader is null || _activeSeries < 0 || _activeSeries >= model.SeriesCount)
            return;

        int used = 0;
        int s0 = _activeSeries, i = _activeIndex;
        bool markers = _kind == ChartKind.Scatter || _markers;
        switch (_kind)
        {
            case ChartKind.Line:
                _tooltipHeader!.Content = model.PositionLabels[i];
                for (int s = 0; s < model.SeriesCount; s++)
                {
                    if (_hidden.Contains(model.Names[s]))
                        continue;
                    SetRow(used++, model.Slots[s], model.ValueTexts[s][i], model.Names[s], markers, reference: false);
                }

                break;
            case ChartKind.Scatter:
                _tooltipHeader.Content = model.XTexts![s0][i];
                SetRow(used++, model.Slots[s0], model.ValueTexts[s0][i], model.Names[s0], markers, reference: false);
                break;
            case ChartKind.SegmentedBar:
                _tooltipHeader.Content = model.Names[s0];
                SetRow(used++, model.Slots[s0], model.ValueTexts[s0][0], model.ShareTexts![s0], markers: false, reference: false);
                break;
            default:
                _tooltipHeader.Content = model.PositionLabels[i];
                SetRow(used++, model.Slots[s0], model.ValueTexts[s0][i], model.Names[s0], markers: false, reference: false);
                break;
        }

        if (_kind != ChartKind.SegmentedBar)
        {
            for (int r = 0; r < _references.Count; r++)
                SetRow(used++, 1, model.ReferenceTexts[r], _references[r].Name, markers: false, reference: true);
        }

        for (int r = used; r < _rows.Count; r++)
            _rows[r].Node.IsVisible = false;
    }

    private void SetRow(int index, int slot, string value, string name, bool markers, bool reference)
    {
        TooltipRow row = _rows[index];
        row.Node.IsVisible = true;
        row.Key.Set(slot, reference ? KeyShape.Reference : KeyShapeOfSeries, markers);
        row.Value.Content = value;
        row.Name.Content = name;
    }

    // ---- Layout ----

    private float NaturalPlotHeight(float lineHeight) => _kind switch
    {
        ChartKind.SegmentedBar => _tall ? 28 : 24,
        ChartKind.Bar => Math.Max(3, _model.Count) * 36 + lineHeight + 8 + (_xTitle is null ? 0 : lineHeight + 4),
        _ => DefaultHeight,
    };

    /// <inheritdoc/>
    protected override Size Arrange(LayoutChildren children, Constraints constraints)
    {
        float width = constraints.HasBoundedWidth ? constraints.MaxWidth : DefaultWidth;
        float headerHeight = 0;
        float plotHeight = 0;
        if (_activeSeries >= 0 && TryGetAnchor(out Rect anchor))
            _tooltipAnchor = anchor;
        for (int c = 0; c < children.Count; c++)
        {
            LayoutChild child = children[c];
            if (child.Node == _header)
            {
                if (_header.IsVisible)
                {
                    headerHeight = child.Measure(Constraints.Loose(new Size(width, float.PositiveInfinity))).Height;
                    child.Place(0, 0);
                }

                _plotTop = headerHeight > 0 ? headerHeight + HeaderGap : 0;
                float natural = _plotTop + NaturalPlotHeight(16);
                float height = constraints.Constrain(new Size(width, natural)).Height;
                plotHeight = Math.Max(0, height - _plotTop);
            }
            else if (child.Node == _anchorMark)
            {
                Rect a = _tooltipAnchor;
                child.Measure(Constraints.Tight(new Size(a.Width, a.Height)));
                child.Place(IsRightToLeft ? width - a.X - a.Width : a.X, _plotTop + a.Y); // Start-relative; mirrored after.
            }
            else if (child.Node == _tableHost)
            {
                float tableHeight = _showsTable.Peek() ? Math.Max(plotHeight, 160) : 0;
                child.Measure(Constraints.Tight(new Size(width, tableHeight)));
                child.Place(0, _plotTop);
            }
            else
            {
                child.Measure(Constraints.Tight(new Size(width, plotHeight)));
                child.Place(0, _plotTop);
            }
        }

        float total = _plotTop + (_showsTable.Peek() ? Math.Max(plotHeight, 160) : plotHeight);
        return constraints.Constrain(new Size(width, total));
    }

    // ---- Pointer ----

    private void OnPointerMoved(PointerEventArgs e)
    {
        if (_showsTable.Peek())
            return;
        Point p = new(e.Position.X, e.Position.Y - _plotTop);
        if (HitTest(p, out int series, out int index))
        {
            _pointer = p;
            SetActive(series, index, fromPointer: true);
            UpdateTooltipAnchor();
        }
        else if (_activeFromPointer)
            ClearActive();
    }

    /// <summary>The pointer left the chart: its readout goes.</summary>
    private void OnInteractionChanged()
    {
        if (_activeFromPointer && GetInteraction() is not { IsHovered: true })
            ClearActive();
    }

    /// <summary>Hears the chart's hover change, as a node following its state does.</summary>
    private sealed class HoverProbe : Node
    {
        private readonly ChartNode _owner;

        public HoverProbe(ChartNode owner)
        {
            _owner = owner;
            MarkAsFragment();
        }

        /// <inheritdoc/>
        protected override Size MeasureContent(LayoutPass pass, in Constraints constraints, in Edges padding) => default;

        /// <inheritdoc/>
        protected override void OnStateSourceChanged() => _owner.OnInteractionChanged();
    }

    // ---- Keyboard ----

    private void OnFocusChanged(bool focused)
    {
        if (focused && IsFocusVisible && _activeSeries < 0)
            ActivateFirst(last: false);
        else if (!focused && !_activeFromPointer)
            ClearActive();
    }

    private void OnKey(KeyEventArgs e)
    {
        if ((e.Modifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta | KeyModifiers.Shift)) != 0 || _showsTable.Peek())
            return;
        NamedKey key = e.Key.Named;
        if (key == NamedKey.Escape)
        {
            if (_activeSeries < 0)
                return;
            ClearActive();
            e.Handled = true;
            return;
        }

        bool rtl = IsRightToLeft;
        int along = 0, across = 0;
        switch (key)
        {
            case NamedKey.ArrowRight:
                if (_kind == ChartKind.Bar)
                    across = rtl ? -1 : 1;
                else
                    along = rtl ? -1 : 1;
                break;
            case NamedKey.ArrowLeft:
                if (_kind == ChartKind.Bar)
                    across = rtl ? 1 : -1;
                else
                    along = rtl ? 1 : -1;
                break;
            case NamedKey.ArrowDown:
                if (_kind == ChartKind.Bar)
                    along = 1;
                else
                    across = 1;
                break;
            case NamedKey.ArrowUp:
                if (_kind == ChartKind.Bar)
                    along = -1;
                else
                    across = -1;
                break;
            case NamedKey.Home:
                if (!ActivateFirst(last: false))
                    return;
                e.Handled = true;
                return;
            case NamedKey.End:
                if (!ActivateFirst(last: true))
                    return;
                e.Handled = true;
                return;
            default:
                return;
        }

        e.Handled = true;
        if (_activeSeries < 0)
        {
            ActivateFirst(last: false);
            return;
        }

        if (_kind == ChartKind.SegmentedBar)
        {
            MoveSeries(along + across);
            return;
        }

        if (along != 0)
            MoveAlong(along);
        else
            MoveSeries(across);
    }

    private bool ActivateFirst(bool last)
    {
        int series = _activeSeries >= 0 && !_hidden.Contains(_model.Names[_activeSeries]) ? _activeSeries : NextVisibleSeries(-1, 1);
        if (series < 0)
            return false;
        if (_kind == ChartKind.SegmentedBar)
        {
            series = last ? NextVisibleSeries(_model.SeriesCount, -1) : NextVisibleSeries(-1, 1);
            SetActive(series, 0, fromPointer: false);
            return true;
        }

        int count = _model.Values[series].Length;
        if (count == 0)
            return false;
        int index = _kind == ChartKind.Scatter ? _model.Order![series][last ? count - 1 : 0] : last ? count - 1 : 0;
        SetActive(series, index, fromPointer: false);
        return true;
    }

    private void MoveAlong(int step)
    {
        int series = _activeSeries;
        int count = _model.Values[series].Length;
        if (_kind == ChartKind.Scatter)
        {
            int[] order = _model.Order![series];
            int at = Array.IndexOf(order, _activeIndex);
            SetActive(series, order[Math.Clamp(at + step, 0, count - 1)], fromPointer: false);
            return;
        }

        SetActive(series, Math.Clamp(_activeIndex + step, 0, count - 1), fromPointer: false);
    }

    private void MoveSeries(int step)
    {
        int series = NextVisibleSeries(_activeSeries, step);
        if (series < 0)
            return;
        int index = _activeIndex;
        if (_kind == ChartKind.Scatter)
        {
            // The point of the next series nearest in x.
            double x = _model.Xs![_activeSeries][_activeIndex];
            double best = double.PositiveInfinity;
            for (int i = 0; i < _model.Xs[series].Length; i++)
            {
                double d = Math.Abs(_model.Xs[series][i] - x);
                if (d < best)
                {
                    best = d;
                    index = i;
                }
            }
        }

        SetActive(series, Math.Min(index, _model.Values[series].Length - 1), fromPointer: false);
    }

    private int NextVisibleSeries(int from, int step)
    {
        for (int s = from + step; s >= 0 && s < _model.SeriesCount; s += step)
        {
            if (!_hidden.Contains(_model.Names[s]) && _model.Values[s].Length > 0)
                return s;
        }

        return -1;
    }

    // ---- The active point ----

    /// <summary>The series of the point under the keyboard or the pointer, or -1.</summary>
    internal int ActiveSeries => _activeSeries;

    /// <summary>The position of the point under the keyboard or the pointer, or -1.</summary>
    internal int ActiveIndex => _activeIndex;

    /// <summary>The readout of the active point, as assistive technology reads it; <see langword="null"/> while there is none.</summary>
    internal string? ActiveText => _activeSeries >= 0 ? _model.PointTexts[_activeSeries][_activeIndex] : null;

    internal ChartModel Model => _model;

    /// <summary>The chart's points as elements for assistive technology.</summary>
    internal ChartItems Items => _items;

    /// <summary>The canvas the axes, marks and labels are drawn on.</summary>
    internal CanvasNode Plot => _plot;

    /// <summary>The readout's content while its popup is open, else <see langword="null"/>.</summary>
    internal Node? Tooltip => _tooltipOpen.Peek() ? _tooltip : null;

    private void SetActive(int series, int index, bool fromPointer)
    {
        _activeFromPointer = fromPointer;
        if (series == _activeSeries && index == _activeIndex)
            return;
        _activeSeries = series;
        _activeIndex = index;
        UpdateTooltip();
        _overlay.Invalidate();
        InvalidateLayout();
        InvalidateSemantics();
    }

    /// <summary>Makes a point the active one and gives the chart the focus, as an assistive technology asks.</summary>
    internal void ActivateForReader(int series, int index)
    {
        SetActive(series, index, fromPointer: false);
        Focus();
    }

    internal void ClearActive()
    {
        _activeFromPointer = false;
        if (_activeSeries < 0)
            return;
        _activeSeries = -1;
        _activeIndex = -1;
        _tooltipOpen.Value = false;
        _overlay.Invalidate();
        InvalidateLayout();
        InvalidateSemantics();
    }

    // ---- Accessibility ----

    /// <inheritdoc/>
    protected override SemanticRole SemanticRoleHint => SemanticRole.Figure;

    /// <inheritdoc/>
    protected override SemanticItems? SemanticItems => _items;

    /// <inheritdoc/>
    protected override void DescribeSemantics(SemanticsBuilder semantics)
    {
        semantics.RoleDescription(ChartStrings.Current.RoleOf(_kind)).Description(_model.Summary);
        // While it shows, the table is where the chart's values are in full: the chart's details. Only then, so that a
        // table the application shows elsewhere (.Details(table) on the chart) is not replaced.
        if (_showsTable.Peek())
            semantics.Relation(SemanticRelation.Details, _tableHost);
        if (ActiveText is { } text)
            semantics.Value(text);
    }
}
