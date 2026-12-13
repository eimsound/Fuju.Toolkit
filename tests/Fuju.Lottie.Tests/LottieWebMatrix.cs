namespace Fuju.Lottie.Tests;

/// <summary>
/// A transcription, for the tests' expected values, of the 2D part of lottie-web 5.12.2's matrix
/// (player/js/3rd_party/transformation-matrix.js): a row-vector matrix that each operation multiplies on the right. It
/// is written from that file and not from the code under test, so that what it computes is the reference's.
/// </summary>
internal sealed class LottieWebMatrix
{
    // props[0], props[1], props[4], props[5], props[12], props[13] of lottie-web's 4×4 props.
    private double _a = 1, _b, _c, _d = 1, _e, _f;

    /// <summary><c>_t(a2, b2, 0, 0, c2, d2, 0, 0, 0, 0, 1, 0, e2, f2, 0, 1)</c>: this × the given matrix.</summary>
    public LottieWebMatrix Transform(double a2, double b2, double c2, double d2, double e2, double f2)
    {
        (double a1, double b1, double c1, double d1, double e1, double f1) = (_a, _b, _c, _d, _e, _f);
        _a = (a1 * a2) + (b1 * c2);
        _b = (a1 * b2) + (b1 * d2);
        _c = (c1 * a2) + (d1 * c2);
        _d = (c1 * b2) + (d1 * d2);
        _e = (e1 * a2) + (f1 * c2) + e2;
        _f = (e1 * b2) + (f1 * d2) + f2;
        return this;
    }

    /// <summary><c>rotate(angle)</c>: <c>_t(cos, −sin, 0, 0, sin, cos, …)</c>.</summary>
    public LottieWebMatrix Rotate(double angle) => angle == 0 ? this : Transform(Math.Cos(angle), -Math.Sin(angle), Math.Sin(angle), Math.Cos(angle), 0, 0);

    /// <summary><c>scale(sx, sy)</c>.</summary>
    public LottieWebMatrix Scale(double sx, double sy) => Transform(sx, 0, 0, sy, 0, 0);

    /// <summary><c>translate(tx, ty)</c>.</summary>
    public LottieWebMatrix Translate(double tx, double ty) => Transform(1, 0, 0, 1, tx, ty);

    /// <summary><c>skewFromAxis(ax, angle)</c>: <c>_t(cos, sin, −sin, cos)</c>, <c>_t(1, 0, tan(ax), 1)</c>, <c>_t(cos, −sin, sin, cos)</c>.</summary>
    public LottieWebMatrix SkewFromAxis(double ax, double angle)
    {
        double cos = Math.Cos(angle), sin = Math.Sin(angle);
        return Transform(cos, sin, -sin, cos, 0, 0).Transform(1, 0, Math.Tan(ax), 1, 0, 0).Transform(cos, -sin, sin, cos, 0, 0);
    }

    /// <summary><c>multiply(matrix)</c>: this × <paramref name="m"/>.</summary>
    public LottieWebMatrix Multiply(LottieWebMatrix m) => Transform(m._a, m._b, m._c, m._d, m._e, m._f);

    /// <summary><c>applyToPoint(x, y)</c>: <c>x·props[0] + y·props[4] + props[12]</c>, and so on.</summary>
    public Vector2 Apply(Vector2 p) => new((float)((p.X * _a) + (p.Y * _c) + _e), (float)((p.X * _b) + (p.Y * _d) + _f));

    /// <summary>
    /// A layer or group transform as lottie-web's <c>TransformProperty.processKeys</c> builds it: translate(−a),
    /// scale(s), skewFromAxis(−sk, sa), rotate(−r), translate(p); angles in degrees, scale in percent.
    /// </summary>
    public static LottieWebMatrix Of(Vector2 anchor, Vector2 position, Vector2 scale, double rotation, double skew = 0, double skewAxis = 0)
    {
        const double Rad = Math.PI / 180;
        var m = new LottieWebMatrix().Translate(-anchor.X, -anchor.Y).Scale(scale.X / 100, scale.Y / 100);
        if (skew != 0)
            m.SkewFromAxis(-skew * Rad, skewAxis * Rad);
        return m.Rotate(-rotation * Rad).Translate(position.X, position.Y);
    }
}
