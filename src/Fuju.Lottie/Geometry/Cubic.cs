namespace Fuju.Lottie.Geometry;

/// <summary>A cubic Bézier segment: its two ends and two control points.</summary>
internal readonly struct Cubic
{
    public readonly Vector2 P0, P1, P2, P3;

    public Cubic(Vector2 p0, Vector2 p1, Vector2 p2, Vector2 p3)
    {
        P0 = p0;
        P1 = p1;
        P2 = p2;
        P3 = p3;
    }

    /// <summary>Whether its control points lie on its ends: a straight line, as Lottie writes one.</summary>
    public bool IsLine => P1 == P0 && P2 == P3;

    /// <summary>
    /// The point at <paramref name="t"/>; on a straight line, <paramref name="t"/> is the fraction of its length, which is
    /// what lottie-web's <c>PolynomialBezier</c> gives when it linearises a segment with both control points on its ends.
    /// </summary>
    public Vector2 Point(float t)
    {
        if (IsLine)
            return Vector2.Lerp(P0, P3, t);
        float u = 1 - t;
        return (u * u * u * P0) + (3 * u * u * t * P1) + (3 * u * t * t * P2) + (t * t * t * P3);
    }

    /// <summary>The derivative at <paramref name="t"/>; constant on a straight line.</summary>
    public Vector2 Derivative(float t)
    {
        if (IsLine)
            return P3 - P0;
        float u = 1 - t;
        return (3 * u * u * (P1 - P0)) + (6 * u * t * (P2 - P1)) + (3 * t * t * (P3 - P2));
    }

    /// <summary>Splits at <paramref name="t"/> (de Casteljau).</summary>
    public void Split(float t, out Cubic left, out Cubic right)
    {
        if (IsLine)
        {
            // A straight line stays one, its control points on its ends, split at the fraction t of its length.
            Vector2 at = Vector2.Lerp(P0, P3, t);
            left = new Cubic(P0, P0, at, at);
            right = new Cubic(at, at, P3, P3);
            return;
        }

        Vector2 p01 = Vector2.Lerp(P0, P1, t);
        Vector2 p12 = Vector2.Lerp(P1, P2, t);
        Vector2 p23 = Vector2.Lerp(P2, P3, t);
        Vector2 p012 = Vector2.Lerp(p01, p12, t);
        Vector2 p123 = Vector2.Lerp(p12, p23, t);
        Vector2 mid = Vector2.Lerp(p012, p123, t);
        left = new Cubic(P0, p01, p012, mid);
        right = new Cubic(mid, p123, p23, P3);
    }

    /// <summary>The part from <paramref name="t0"/> to <paramref name="t1"/>.</summary>
    public Cubic Sub(float t0, float t1)
    {
        if (t0 <= 0 && t1 >= 1)
            return this;
        Cubic c = this;
        if (t1 < 1)
        {
            c.Split(t1, out c, out _);
            t0 = t1 > 0 ? t0 / t1 : 0;
        }

        if (t0 > 0)
            c.Split(t0, out _, out c);
        return c;
    }

    // Arrays rather than spans over constant data: an unoptimised build reads such a span through reflection, allocating.
    private static readonly float[] GaussX =
    [
        -0.9602898564975363f, -0.7966664774136267f, -0.5255324099163290f, -0.1834346424956498f,
        0.1834346424956498f, 0.5255324099163290f, 0.7966664774136267f, 0.9602898564975363f,
    ];

    private static readonly float[] GaussW =
    [
        0.1012285362903763f, 0.2223810344533745f, 0.3137066458778873f, 0.3626837833783620f,
        0.3626837833783620f, 0.3137066458778873f, 0.2223810344533745f, 0.1012285362903763f,
    ];

    /// <summary>The arc length from 0 to <paramref name="t"/>, by eight-point Gauss–Legendre quadrature on halves.</summary>
    public float Length(float t = 1)
    {
        if (t <= 0)
            return 0;
        if (IsLine)
            return Vector2.Distance(P0, P3) * t;
        // Two halves: quadrature is exact for polynomials and these speeds are smooth but not polynomial.
        return Integrate(0, t * 0.5f) + Integrate(t * 0.5f, t);
    }

    private float Integrate(float a, float b)
    {
        float half = (b - a) / 2, mid = (a + b) / 2, sum = 0;
        ReadOnlySpan<float> x = GaussX, w = GaussW;
        for (int i = 0; i < 8; i++)
            sum += w[i] * Derivative(mid + (half * x[i])).Length();
        return sum * half;
    }

    /// <summary>The parameter at which the arc length from the start is <paramref name="length"/>.</summary>
    public float ParameterAt(float length, float total)
    {
        if (length <= 0)
            return 0;
        if (length >= total)
            return 1;
        if (IsLine)
            return length / total;
        float lo = 0, hi = 1, t = length / total;
        for (int i = 0; i < 12; i++)
        {
            float error = Length(t) - length;
            if (MathF.Abs(error) < total * 1e-6f)
                break;
            if (error > 0)
                hi = t;
            else
                lo = t;
            float speed = Derivative(t).Length();
            float next = speed > 1e-6f ? t - (error / speed) : (lo + hi) / 2;
            t = next > lo && next < hi ? next : (lo + hi) / 2;
        }

        return t;
    }

    public Cubic Transformed(in Matrix3x2 m) =>
        new(Vector2.Transform(P0, m), Vector2.Transform(P1, m), Vector2.Transform(P2, m), Vector2.Transform(P3, m));
}
