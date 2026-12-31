using System.Numerics;
using Fuju.Accessibility;
using Fuju.Fluent;

namespace Fuju.Charts;

/// <summary>
/// The sparkline made by <see cref="ChartsUI.Sparkline(Func{IReadOnlyList{double}})"/>: a small 2 px line of a trend in
/// the de-emphasis grey, its current (last) value marked in series slot 1's colour, for a stat tile. No axes, no hover.
/// </summary>
/// <remarks>
/// An image to assistive technology once the application names it (<c>.AccessibleName("Revenue, last 12 weeks")</c>),
/// described by its first, last, lowest and highest values; unnamed, it is decoration beside a figure that says the same.
/// </remarks>
public sealed class SparklineNode : Node
{
    private const float DefaultWidth = 96;
    private const float DefaultHeight = 28;
    private const float Inset = 4; // Room for the current value's dot and its ring.

    private readonly PathBuilder _path = new();
    private readonly Animator _animator;
    private double[] _from = [];
    private double[] _target = [];
    private double[] _shown = [];
    private double _fromLow = double.NaN;
    private double _fromHigh = double.NaN;
    private double _low;
    private double _high = 1;
    private Track _track;
    private float _progress = 1;
    private string _summary = "";

    internal SparklineNode(Func<IReadOnlyList<double>> values)
    {
        _animator = new Animator(this);
        Binding<Wording<ChartStrings>>.Start(this, static () => new(ChartStrings.Current, UiLocale.Current), static (node, words) =>
        {
            var sparkline = (SparklineNode)node;
            sparkline._summary = Describe(sparkline._target, words.Strings, words.Locale);
            sparkline.InvalidateSemantics();
        });
        Binding<IReadOnlyList<double>>.Start(this, values, static (node, v) => ((SparklineNode)node).SetValues(v));
    }

    /// <summary>The values shown, oldest first.</summary>
    public IReadOnlyList<double> Values => _target;

    internal string Summary => _summary;

    private void SetValues(IReadOnlyList<double> values)
    {
        ArgumentNullException.ThrowIfNull(values);
        double[] target = new double[values.Count];
        for (int i = 0; i < target.Length; i++)
            target[i] = values[i];
        bool animate = IsMounted && WindowHost is not null && _shown.Length > 0;
        double[] from = new double[target.Length];
        for (int i = 0; i < from.Length; i++)
            from[i] = animate && i < _shown.Length && !double.IsNaN(_shown[i]) ? _shown[i] : target[i];
        (double oldLow, double oldHigh) = (_low, _high);
        _from = from;
        _target = target;
        _shown = (double[])from.Clone();

        double low = double.PositiveInfinity, high = double.NegativeInfinity;
        foreach (double v in target)
        {
            if (double.IsNaN(v))
                continue;
            low = Math.Min(low, v);
            high = Math.Max(high, v);
        }

        if (low > high)
            (low, high) = (0, 1);
        _fromLow = animate ? oldLow : double.NaN;
        _fromHigh = animate ? oldHigh : double.NaN;
        _low = low;
        _high = high;
        _summary = Describe(target, ChartStrings.At(this), this.CurrentLocale);
        if (animate)
        {
            _track.SnapTo(Vector4.Zero);
            _track.StartTween(Vector4.Zero, Vector4.UnitX, WindowHost!.Theme.Get(FluentMotion.PointToPoint));
            _progress = 0;
            WindowHost.Clock.Add(_animator);
        }
        else
        {
            _progress = 1;
            Array.Copy(target, _shown, target.Length);
        }

        InvalidatePaint();
        InvalidateSemantics();
    }

    private static string Describe(double[] values, ChartStrings strings, UiLocale locale)
    {
        double first = double.NaN, last = double.NaN, low = double.PositiveInfinity, high = double.NegativeInfinity;
        foreach (double v in values)
        {
            if (double.IsNaN(v))
                continue;
            if (double.IsNaN(first))
                first = v;
            last = v;
            low = Math.Min(low, v);
            high = Math.Max(high, v);
        }

        if (double.IsNaN(first))
            return "";
        return ChartStrings.Sentences(strings.FormatRange(ChartScale.Full(first, locale), ChartScale.Full(last, locale)),
            strings.FormatValueRange(ChartScale.Full(low, locale), ChartScale.Full(high, locale)));
    }

    private bool Tick(TimeSpan now, bool reduceMotion)
    {
        bool running = _track.Advance(now, reduceMotion);
        _progress = running ? Math.Clamp(_track.Value.X, 0, 1) : 1;
        for (int i = 0; i < _shown.Length; i++)
        {
            double f = _from[i], t = _target[i];
            _shown[i] = _progress >= 1 || double.IsNaN(f) || double.IsNaN(t) ? t : f + ((t - f) * _progress);
        }

        InvalidatePaint();
        return running;
    }

    private sealed class Animator(SparklineNode owner) : IAnimator
    {
        public bool Tick(TimeSpan now, bool reduceMotion) => owner.Tick(now, reduceMotion);
    }

    /// <inheritdoc/>
    protected override void OnUnmount()
    {
        WindowHost?.Clock.Remove(_animator);
        base.OnUnmount();
    }

    /// <inheritdoc/>
    protected override Size MeasureContent(LayoutPass pass, in Constraints constraints, in Edges padding) =>
        constraints.Constrain(new Size(DefaultWidth, DefaultHeight));

    /// <inheritdoc/>
    protected override void PaintContent(PaintContext context)
    {
        int n = _shown.Length;
        if (n == 0)
            return;
        Theme theme = context.Theme;
        Size size = Bounds.Size;
        double p = _progress;
        double low = p >= 1 || double.IsNaN(_fromLow) ? _low : _fromLow + ((_low - _fromLow) * p);
        double high = p >= 1 || double.IsNaN(_fromHigh) ? _high : _fromHigh + ((_high - _fromHigh) * p);
        if (!(high > low))
        {
            low -= 0.5;
            high += 0.5;
        }

        float width = Math.Max(0, size.Width - (2 * Inset)), height = Math.Max(0, size.Height - (2 * Inset));
        bool rtl = IsRightToLeft;
        _path.Clear();
        int run = 0, last = -1;
        bool drawn = false;
        for (int i = 0; i < n; i++)
        {
            if (double.IsNaN(_shown[i]))
            {
                run = 0;
                continue;
            }

            float x = X(i), y = Y(_shown[i]);
            if (run++ == 0)
                _path.MoveTo(x, y);
            else
            {
                _path.LineTo(x, y);
                drawn = true;
            }

            last = i;
        }

        if (drawn)
            context.StrokePath(_path, default, 1, theme.Get(ChartTokens.DeEmphasis), 2, StrokeJoin.Round, StrokeCap.Round);
        if (last < 0)
            return;

        // The current value: a 6 px dot in a 1 px ring of the surface.
        float cx = X(last), cy = Y(_shown[last]);
        context.FillQuad(new Rect(cx - 4, cy - 4, 8, 8), theme.Get(ChartTokens.Surface), default, default, new CornerRadii(4));
        context.FillQuad(new Rect(cx - 3, cy - 3, 6, 6), theme.Get(ChartTokens.Series1), default, default, new CornerRadii(3));

        float X(int i)
        {
            float along = Inset + (n <= 1 ? width / 2 : i * width / (n - 1));
            return rtl ? size.Width - along : along;
        }

        float Y(double v) => Inset + height - (float)((v - low) / (high - low) * height);
    }

    /// <inheritdoc/>
    protected override SemanticRole SemanticRoleHint => SemanticRole.Image;

    /// <inheritdoc/>
    protected override void DescribeSemantics(SemanticsBuilder semantics) =>
        semantics.RoleDescription(ChartStrings.Current.Sparkline).Description(_summary);
}
