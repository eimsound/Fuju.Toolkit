namespace Fuju.Lottie.Animation;

/// <summary>Collects the keyframes of a property as the parser reads them and lays them out as an <see cref="AnimatedProperty"/>.</summary>
internal sealed class KeyframeBuilder
{
    private readonly List<double> _times = [];
    private readonly List<float[]?> _start = [];
    private readonly List<float[]?> _end = [];
    private readonly List<bool> _hold = [];
    private readonly List<float[]?> _ox = [], _oy = [], _ix = [], _iy = [];
    private readonly List<float[]?> _to = [], _ti = [];

    public int Count => _times.Count;

    /// <summary>Adds a keyframe: its time, start value, legacy end value, hold flag, easing handles and spatial tangents.</summary>
    public void Add(double time, float[]? start, float[]? end, bool hold, float[]? ox, float[]? oy, float[]? ix, float[]? iy,
        float[]? to, float[]? ti)
    {
        _times.Add(time);
        _start.Add(start);
        _end.Add(end);
        _hold.Add(hold);
        _ox.Add(ox);
        _oy.Add(oy);
        _ix.Add(ix);
        _iy.Add(iy);
        _to.Add(to);
        _ti.Add(ti);
    }

    /// <summary>
    /// The property, with values of <paramref name="dimension"/> floats (0: the longest value given), shorter values padded
    /// with <paramref name="pad"/>'s floats (or zeros).
    /// </summary>
    public AnimatedProperty Build(int dimension, bool hasExpression, float[]? pad = null)
    {
        int n = _times.Count;
        if (dimension <= 0)
        {
            for (int i = 0; i < n; i++)
                dimension = Math.Max(dimension, Math.Max(_start[i]?.Length ?? 0, _end[i]?.Length ?? 0));
            dimension = Math.Max(dimension, 1);
        }

        // A keyframe without a start value (the legacy last keyframe holds only a time) starts where the one before ended.
        float[]?[] starts = new float[n][];
        for (int i = 0; i < n; i++)
            starts[i] = _start[i] ?? (i > 0 ? _end[i - 1] ?? starts[i - 1] : _end[i]);
        float[] fallback = pad ?? new float[dimension];
        for (int i = 0; i < n; i++)
            starts[i] ??= fallback;

        if (n == 1)
            return new AnimatedProperty(Fit(starts[0]!, dimension, fallback), hasExpression);

        double[] times = [.. _times];
        float[] start = new float[n * dimension];
        float[] end = new float[n * dimension];
        bool[] hold = [.. _hold];
        float[] ox = new float[n * dimension], oy = new float[n * dimension];
        float[] ix = new float[n * dimension], iy = new float[n * dimension];
        bool spatial = false;
        for (int i = 0; i < n; i++)
            spatial |= _to[i] is not null || _ti[i] is not null;
        float[]? to = spatial ? new float[n * dimension] : null;
        float[]? ti = spatial ? new float[n * dimension] : null;
        for (int i = 0; i < n; i++)
        {
            int o = i * dimension;
            Fit(starts[i]!, dimension, fallback).CopyTo(start, o);
            // The next keyframe's start, else this one's legacy end (lottie-web: nextKeyData.s || keyData.e).
            float[] e = (i + 1 < n ? _start[i + 1] : null) ?? _end[i] ?? (i + 1 < n ? starts[i + 1]! : starts[i]!);
            Fit(e, dimension, fallback).CopyTo(end, o);
            for (int k = 0; k < dimension; k++)
            {
                ox[o + k] = Handle(_ox[i], k, 0);
                oy[o + k] = Handle(_oy[i], k, 0);
                ix[o + k] = Handle(_ix[i], k, 1);
                iy[o + k] = Handle(_iy[i], k, 1);
            }

            if (spatial)
            {
                for (int k = 0; k < dimension; k++)
                {
                    to![o + k] = _to[i] is { } t && k < t.Length ? t[k] : 0;
                    ti![o + k] = _ti[i] is { } u && k < u.Length ? u[k] : 0;
                }
            }
        }

        // After the last keyframe its value holds: its own start, or for a legacy last keyframe the end before it.
        float[] last = Fit(_start[n - 1] ?? _end[n - 2] ?? starts[n - 1]!, dimension, fallback);
        return new AnimatedProperty(dimension, times, start, end, hold, ox, oy, ix, iy, to, ti, last, hasExpression);
    }

    /// <summary>An easing handle for dimension <paramref name="k"/>: its own entry, else the first, else linear.</summary>
    private static float Handle(float[]? values, int k, float linear) =>
        values is null || values.Length == 0 ? linear : values[k < values.Length ? k : 0];

    private static float[] Fit(float[] value, int dimension, float[] fallback)
    {
        if (value.Length == dimension)
            return value;
        float[] fitted = new float[dimension];
        for (int k = 0; k < dimension; k++)
            fitted[k] = k < value.Length ? value[k] : k < fallback.Length ? fallback[k] : 0;
        return fitted;
    }
}
