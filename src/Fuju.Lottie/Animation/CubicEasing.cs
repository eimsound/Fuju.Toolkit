namespace Fuju.Lottie.Animation;

/// <summary>
/// A keyframe's easing curve: a cubic Bézier from (0, 0) to (1, 1) through the out handle of one keyframe and the in
/// handle of the next, mapping the elapsed fraction of the interval (x) to the fraction of the change (y). x is clamped
/// to 0..1 as the format says; y is not, so a curve may overshoot.
/// </summary>
internal static class CubicEasing
{
    /// <summary>The fraction of the change at an elapsed fraction <paramref name="t"/> of the interval.</summary>
    public static double Evaluate(double x1, double y1, double x2, double y2, double t)
    {
        if (t <= 0)
            return 0;
        if (t >= 1)
            return 1;
        x1 = Math.Clamp(x1, 0, 1);
        x2 = Math.Clamp(x2, 0, 1);
        if (x1 == y1 && x2 == y2)
            return t; // A straight line: linear.
        double u = SolveForX(x1, x2, t);
        return Bezier(y1, y2, u);
    }

    /// <summary>The coordinate of the curve with inner control values <paramref name="a"/> and <paramref name="b"/> at parameter <paramref name="u"/>.</summary>
    private static double Bezier(double a, double b, double u)
    {
        double v = 1 - u;
        return (3 * v * v * u * a) + (3 * v * u * u * b) + (u * u * u);
    }

    private static double Slope(double a, double b, double u)
    {
        double v = 1 - u;
        return (3 * v * v * a) + (6 * v * u * (b - a)) + (3 * u * u * (1 - b));
    }

    /// <summary>The parameter at which the x coordinate is <paramref name="x"/>: Newton's method, then bisection where it stalls.</summary>
    private static double SolveForX(double x1, double x2, double x)
    {
        double u = x;
        for (int i = 0; i < 8; i++)
        {
            double error = Bezier(x1, x2, u) - x;
            if (Math.Abs(error) < 1e-9)
                return u;
            double slope = Slope(x1, x2, u);
            if (Math.Abs(slope) < 1e-9)
                break;
            u -= error / slope;
            if (u is < 0 or > 1)
                break;
        }

        double lo = 0, hi = 1;
        u = x;
        for (int i = 0; i < 60; i++)
        {
            double value = Bezier(x1, x2, u);
            if (Math.Abs(value - x) < 1e-10)
                break;
            if (value < x)
                lo = u;
            else
                hi = u;
            u = (lo + hi) / 2;
        }

        return u;
    }
}
