namespace Fuju.Lottie.Animation;

/// <summary>
/// An animatable value of a fixed number of floats: a constant, or keyframes with per-dimension Bézier easing, hold
/// keyframes and, for positions, spatial tangents along which the value travels at the eased speed. Immutable, and
/// evaluated without allocating.
/// </summary>
/// <remarks>
/// <para>
/// Keyframe <c>i</c> runs to keyframe <c>i + 1</c>: from its start value to the next keyframe's <c>s</c> (or, when that
/// has none, its own legacy <c>e</c>, as lottie-web 5.12.2's <c>interpolateValue</c> takes <c>nextKeyData.s || keyData.e</c>),
/// eased per dimension by its out handle and the in handle it carries for the next keyframe, x held within 0..1 and y not
/// (lottie-spec properties.md, "Keyframe Easing"). A hold keyframe keeps its value to the next. Before the first
/// keyframe the first value holds; after the last, the last.
/// </para>
/// <para>
/// A position with spatial tangents travels along the cubic from one value to the next at the eased fraction of its
/// arc length, and an easing past 0 or 1 carries on along the end's tangent, as Skottie's
/// <c>Vec2KeyframeAnimator.cpp</c> does. (lottie-web 5.12.2 holds the end point for both overshoots, and straightens
/// tangents that lie on the line between 2D values; Skottie straightens them only when both lie on the segment, which
/// the arc length makes the same motion.)
/// </para>
/// </remarks>
internal sealed class AnimatedProperty
{
    /// <summary>The samples of a spatial segment's arc-length table.</summary>
    internal const int ArcSamples = 64;

    private readonly float[] _value;
    private readonly double[]? _times;
    private readonly float[]? _start;
    private readonly float[]? _end;
    private readonly bool[]? _hold;
    private readonly float[]? _ox, _oy, _ix, _iy;
    private readonly float[]? _to, _ti;
    private readonly float[]? _arc;
    private readonly bool[]? _spatial;

    /// <summary>A constant.</summary>
    public AnimatedProperty(float[] value, bool hasExpression = false)
    {
        _value = value;
        Dimension = value.Length;
        HasExpression = hasExpression;
    }

    /// <summary>Keyframes, as <see cref="KeyframeBuilder"/> lays them out.</summary>
    internal AnimatedProperty(int dimension, double[] times, float[] start, float[] end, bool[] hold, float[] ox, float[] oy,
        float[] ix, float[] iy, float[]? to, float[]? ti, float[] last, bool hasExpression)
    {
        Dimension = dimension;
        _times = times;
        _start = start;
        _end = end;
        _hold = hold;
        _ox = ox;
        _oy = oy;
        _ix = ix;
        _iy = iy;
        _value = last;
        HasExpression = hasExpression;
        if (to is not null && ti is not null && dimension >= 2)
        {
            _to = to;
            _ti = ti;
            _spatial = new bool[times.Length];
            _arc = new float[times.Length * (ArcSamples + 1)];
            for (int i = 0; i + 1 < times.Length; i++)
            {
                int o = i * dimension;
                bool curved = to[o] != 0 || to[o + 1] != 0 || ti[o] != 0 || ti[o + 1] != 0;
                if (!curved || hold[i])
                    continue;
                _spatial[i] = true;
                Vector2 p0 = new(start[o], start[o + 1]);
                Vector2 p3 = new(end[o], end[o + 1]);
                Vector2 p1 = p0 + new Vector2(to[o], to[o + 1]);
                Vector2 p2 = p3 + new Vector2(ti[o], ti[o + 1]);
                int a = i * (ArcSamples + 1);
                Vector2 previous = p0;
                float length = 0;
                for (int j = 1; j <= ArcSamples; j++)
                {
                    Vector2 point = CubicPoint(p0, p1, p2, p3, j / (float)ArcSamples);
                    length += Vector2.Distance(previous, point);
                    _arc[a + j] = length;
                    previous = point;
                }
            }
        }
    }

    /// <summary>How many floats the value has.</summary>
    public int Dimension { get; }

    /// <summary>Whether the value changes over time.</summary>
    public bool IsAnimated => _times is not null;

    /// <summary>Whether the file gave an expression for it, which is not run: the keyframes or constant stand.</summary>
    public bool HasExpression { get; private set; }

    /// <summary>Notes that the file gave an expression for it; the parser calls it once, before anything reads the property.</summary>
    internal AnimatedProperty WithExpression()
    {
        HasExpression = true;
        return this;
    }

    /// <summary>The keyframes' times, for tests and the time of a value; empty for a constant.</summary>
    public ReadOnlySpan<double> Times => _times;

    /// <summary>Writes the value at a frame into <paramref name="destination"/>, which holds at least <see cref="Dimension"/> floats.</summary>
    public void Evaluate(double frame, Span<float> destination)
    {
        int d = Dimension;
        if (_times is null)
        {
            _value.AsSpan().CopyTo(destination);
            return;
        }

        double[] times = _times;
        if (frame <= times[0] || times.Length == 1)
        {
            if (times.Length == 1)
                _value.AsSpan().CopyTo(destination);
            else
                _start.AsSpan(0, d).CopyTo(destination);
            return;
        }

        if (frame >= times[^1])
        {
            _value.AsSpan().CopyTo(destination);
            return;
        }

        int i = Segment(times, frame);
        int o = i * d;
        if (_hold![i])
        {
            _start.AsSpan(o, d).CopyTo(destination);
            return;
        }

        double span = times[i + 1] - times[i];
        double u = span > 0 ? (frame - times[i]) / span : 1;
        if (_spatial is not null && _spatial[i])
        {
            double eased = CubicEasing.Evaluate(_ox![o], _oy![o], _ix![o], _iy![o], u);
            SpatialPoint(i, eased, destination);
            for (int k = 2; k < d; k++)
                destination[k] = Lerp(_start![o + k], _end![o + k], eased);
            return;
        }

        for (int k = 0; k < d; k++)
        {
            int at = o + k;
            double eased = CubicEasing.Evaluate(_ox![at], _oy![at], _ix![at], _iy![at], u);
            destination[k] = Lerp(_start![at], _end![at], eased);
        }
    }

    /// <summary>The first float of the value at a frame.</summary>
    public float EvaluateScalar(double frame) => EvaluateComponent(frame, 0);

    /// <summary>The first two floats of the value at a frame (a missing second is 0).</summary>
    public Vector2 EvaluateVector(double frame)
    {
        if (_spatial is not null && Dimension <= 4)
        {
            Span<float> value = stackalloc float[4];
            Evaluate(frame, value);
            return new Vector2(value[0], value[1]);
        }

        return new Vector2(EvaluateComponent(frame, 0), Dimension > 1 ? EvaluateComponent(frame, 1) : 0);
    }

    /// <summary>The first four floats of the value at a frame, the missing ones taken from <paramref name="fallback"/>.</summary>
    public Vector4 EvaluateVector4(double frame, Vector4 fallback)
    {
        int n = Dimension;
        return new Vector4(n > 0 ? EvaluateComponent(frame, 0) : fallback.X, n > 1 ? EvaluateComponent(frame, 1) : fallback.Y,
            n > 2 ? EvaluateComponent(frame, 2) : fallback.Z, n > 3 ? EvaluateComponent(frame, 3) : fallback.W);
    }

    /// <summary>One float of the value at a frame; a spatial segment is evaluated whole.</summary>
    public float EvaluateComponent(double frame, int k)
    {
        int d = Dimension;
        if (_times is null)
            return _value[k];
        double[] times = _times;
        if (times.Length == 1 || frame >= times[^1])
            return _value[k];
        if (frame <= times[0])
            return _start![k];
        int i = Segment(times, frame);
        int at = (i * d) + k;
        if (_hold![i])
            return _start![at];
        if (_spatial is not null && _spatial[i] && k < 2)
        {
            Span<float> value = stackalloc float[2];
            double e = CubicEasing.Evaluate(_ox![i * d], _oy![i * d], _ix![i * d], _iy![i * d], Fraction(times, i, frame));
            SpatialPoint(i, e, value);
            return value[k];
        }

        double eased = CubicEasing.Evaluate(_ox![at], _oy![at], _ix![at], _iy![at], Fraction(times, i, frame));
        return Lerp(_start![at], _end![at], eased);
    }

    private static double Fraction(double[] times, int i, double frame)
    {
        double span = times[i + 1] - times[i];
        return span > 0 ? (frame - times[i]) / span : 1;
    }

    /// <summary>The last keyframe that starts at or before <paramref name="frame"/>, which lies inside the keyframes.</summary>
    private static int Segment(double[] times, double frame)
    {
        int lo = 0, hi = times.Length - 1;
        while (hi - lo > 1)
        {
            int mid = (lo + hi) >>> 1;
            if (times[mid] <= frame)
                lo = mid;
            else
                hi = mid;
        }

        return lo;
    }

    /// <summary>The point a fraction <paramref name="eased"/> of the way along segment <paramref name="i"/>'s spatial curve, by arc length.</summary>
    private void SpatialPoint(int i, double eased, Span<float> destination)
    {
        int d = Dimension;
        int o = i * d;
        Vector2 p0 = new(_start![o], _start[o + 1]);
        Vector2 p3 = new(_end![o], _end[o + 1]);
        Vector2 p1 = p0 + new Vector2(_to![o], _to[o + 1]);
        Vector2 p2 = p3 + new Vector2(_ti![o], _ti[o + 1]);
        int a = i * (ArcSamples + 1);
        float total = _arc![a + ArcSamples];
        if (total <= 0)
        {
            destination[0] = p0.X;
            destination[1] = p0.Y;
            return;
        }

        if (eased <= 0 || eased >= 1)
        {
            // Overshoot of the easing: along the tangent beyond the end, as a value interpolation would go.
            Vector2 from = eased <= 0 ? p0 : p3;
            Vector2 direction = eased <= 0 ? CubicTangent(p0, p1, p2, p3, 0) : CubicTangent(p0, p1, p2, p3, 1);
            float beyond = (float)(eased <= 0 ? eased : eased - 1) * total;
            Vector2 point = direction.LengthSquared() > 0 ? from + (Vector2.Normalize(direction) * beyond) : from;
            destination[0] = point.X;
            destination[1] = point.Y;
            return;
        }

        float target = (float)eased * total;
        int j = 1;
        while (j < ArcSamples && _arc[a + j] < target)
            j++;
        float before = _arc[a + j - 1];
        float after = _arc[a + j];
        float fraction = after > before ? (target - before) / (after - before) : 0;
        float u = (j - 1 + fraction) / ArcSamples;
        Vector2 result = CubicPoint(p0, p1, p2, p3, u);
        destination[0] = result.X;
        destination[1] = result.Y;
    }

    private static float Lerp(float a, float b, double t) => (float)(a + ((b - a) * t));

    internal static Vector2 CubicPoint(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        float u = 1 - t;
        return (u * u * u * p0) + (3 * u * u * t * p1) + (3 * u * t * t * p2) + (t * t * t * p3);
    }

    private static Vector2 CubicTangent(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3, float t)
    {
        float u = 1 - t;
        Vector2 tangent = (3 * u * u * (p1 - p0)) + (6 * u * t * (p2 - p1)) + (3 * t * t * (p3 - p2));
        return tangent.LengthSquared() > 1e-12f ? tangent : p3 - p0;
    }
}
