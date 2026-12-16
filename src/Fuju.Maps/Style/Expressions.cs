using System.Globalization;
using System.Text;

namespace Fuju.Maps;

/// <summary>What an expression's value depends on besides its literals.</summary>
[Flags]
internal enum Dependencies : byte
{
    None = 0,
    Zoom = 1,
    Feature = 2,
    Images = 4,
}

/// <summary>
/// A node of MapLibre's expression language, parsed once by <see cref="ExpressionParser"/> and evaluated against an
/// <see cref="EvaluationContext"/> without allocating (except where the expression itself builds strings or arrays).
/// Runtime errors are values (<see cref="ExprValue.Error"/>) that propagate, so that the property falls back to its
/// default as MapLibre's do (src/expression/index.ts, StyleExpression.evaluate catching RuntimeError).
/// </summary>
/// <remarks>Each operator cites its definition in maplibre-style-spec v27.4.0 src/expression/.</remarks>
internal abstract class Expression
{
    public Dependencies Dependencies { get; protected init; }

    public bool IsConstant => Dependencies == Dependencies.None;

    public abstract ExprValue Evaluate(EvaluationContext context);

    protected static Dependencies Of(ReadOnlySpan<Expression> children)
    {
        Dependencies d = Dependencies.None;
        foreach (Expression child in children)
            d |= child.Dependencies;
        return d;
    }

    protected static Dependencies Of(Expression? a, Expression? b = null, Expression? c = null) =>
        (a?.Dependencies ?? 0) | (b?.Dependencies ?? 0) | (c?.Dependencies ?? 0);
}

// MapLibre image.ts and coalesce.ts: an unavailable image yields to the next option. Even a literal
// name depends on the style, as the sheet can arrive after the style or be replaced.
internal sealed class ImageExpression : Expression
{
    private readonly Expression _name;

    public ImageExpression(Expression name)
    {
        _name = name;
        Dependencies = name.Dependencies | Dependencies.Images;
    }

    public override ExprValue Evaluate(EvaluationContext context)
    {
        ExprValue value = _name.Evaluate(context);
        return value.Kind == ValueKind.String && context.Style?.Image(value.String) is not null ? value : ExprValue.Null;
    }
}

internal sealed class LiteralExpression(ExprValue value) : Expression
{
    public ExprValue Value { get; } = value;

    public override ExprValue Evaluate(EvaluationContext context) => Value;
}

/// <summary><c>["get", key]</c> and <c>["get", key, object]</c> (compound_expression.ts: get returns null for a missing key).</summary>
internal sealed class GetExpression : Expression
{
    private readonly string? _key;
    private readonly Expression _keyExpression;
    private readonly Expression? _object;

    public GetExpression(Expression key, Expression? obj)
    {
        _keyExpression = key;
        _key = key is LiteralExpression { Value.Kind: ValueKind.String } literal ? literal.Value.String : null;
        _object = obj;
        Dependencies = Of(key, obj) | (obj is null ? Dependencies.Feature : 0);
    }

    /// <summary>The property's name when it is a literal and read from the feature.</summary>
    public string? FeatureKey => _object is null ? _key : null;

    public override ExprValue Evaluate(EvaluationContext context)
    {
        string? key = _key;
        if (key is null)
        {
            ExprValue k = _keyExpression.Evaluate(context);
            if (k.Kind != ValueKind.String)
                return ExprValue.Error;
            key = k.String;
        }

        if (_object is null)
            return context.Feature is { } f && f.TryGetProperty(key, out FeatureValue v) ? ExprValue.FromFeature(v) : ExprValue.Null;
        ExprValue o = _object.Evaluate(context);
        if (o.Kind != ValueKind.Object)
            return ExprValue.Error;
        return o.Object.TryGetValue(key, out ExprValue value) ? value : ExprValue.Null;
    }
}

/// <summary><c>["has", key]</c> and <c>["has", key, object]</c>.</summary>
internal sealed class HasExpression : Expression
{
    private readonly Expression _key;
    private readonly Expression? _object;

    public HasExpression(Expression key, Expression? obj)
    {
        _key = key;
        _object = obj;
        Dependencies = Of(key, obj) | (obj is null ? Dependencies.Feature : 0);
    }

    public override ExprValue Evaluate(EvaluationContext context)
    {
        ExprValue k = _key.Evaluate(context);
        if (k.Kind != ValueKind.String)
            return ExprValue.Error;
        if (_object is null)
            return ExprValue.FromBoolean(context.Feature is { } f && f.TryGetProperty(k.String, out _));
        ExprValue o = _object.Evaluate(context);
        return o.Kind != ValueKind.Object ? ExprValue.Error : ExprValue.FromBoolean(o.Object.ContainsKey(k.String));
    }
}

/// <summary>The context's values: <c>zoom</c>, <c>geometry-type</c>, <c>id</c>, <c>properties</c> (compound_expression.ts).</summary>
internal sealed class ContextExpression : Expression
{
    public const int Zoom = 0, GeometryTypeName = 1, Id = 2, Properties = 3;

    private static readonly ExprValue s_point = ExprValue.FromString("Point");
    private static readonly ExprValue s_line = ExprValue.FromString("LineString");
    private static readonly ExprValue s_polygon = ExprValue.FromString("Polygon");
    private static readonly ExprValue s_unknown = ExprValue.FromString("Unknown");

    private readonly int _what;

    public ContextExpression(int what)
    {
        _what = what;
        Dependencies = what == Zoom ? Dependencies.Zoom : Dependencies.Feature;
    }

    public bool IsZoom => _what == Zoom;

    public override ExprValue Evaluate(EvaluationContext context)
    {
        switch (_what)
        {
            case Zoom:
                return ExprValue.FromNumber(context.Zoom);
            case GeometryTypeName:
                // evaluation_context.ts: geometryTypes = ['Unknown', 'Point', 'LineString', 'Polygon'].
                return context.Feature?.GeometryType switch
                {
                    GeometryType.Point => s_point,
                    GeometryType.LineString => s_line,
                    GeometryType.Polygon => s_polygon,
                    null => ExprValue.Null,
                    _ => s_unknown,
                };
            case Id:
                return context.Feature?.Id ?? ExprValue.Null;
            default:
                return context.Feature is { } f ? ExprValue.FromObject(f.GetProperties()) : ExprValue.FromObject([]);
        }
    }
}

/// <summary>
/// <c>["match", input, label, output, …, fallback]</c> (definitions/match.ts): the output of the label equal to the
/// input, labels being strings or integers (or arrays of them); an input of another type than the labels' takes the
/// fallback.
/// </summary>
internal sealed class MatchExpression : Expression
{
    private readonly Expression _input;
    private readonly Dictionary<string, int>? _strings;
    private readonly Dictionary<double, int>? _numbers;
    private readonly Expression[] _outputs;
    private readonly Expression _otherwise;

    public MatchExpression(Expression input, Dictionary<string, int>? strings, Dictionary<double, int>? numbers, Expression[] outputs, Expression otherwise)
    {
        _input = input;
        _strings = strings;
        _numbers = numbers;
        _outputs = outputs;
        _otherwise = otherwise;
        Dependencies = Of(outputs) | Of(input, otherwise);
    }

    public override ExprValue Evaluate(EvaluationContext context)
    {
        ExprValue input = _input.Evaluate(context);
        if (input.IsError)
            return input;
        int index = -1;
        bool found = input.Kind switch
        {
            ValueKind.String => _strings is not null && _strings.TryGetValue(input.String, out index),
            ValueKind.Number => _numbers is not null && _numbers.TryGetValue(input.Number, out index),
            _ => false,
        };
        if (!found)
            index = -1;
        return index >= 0 ? _outputs[index].Evaluate(context) : _otherwise.Evaluate(context);
    }
}

/// <summary><c>["case", condition, output, …, fallback]</c> (definitions/case.ts): the first branch whose condition is true.</summary>
internal sealed class CaseExpression : Expression
{
    private readonly Expression[] _conditions;
    private readonly Expression[] _outputs;
    private readonly Expression _otherwise;

    public CaseExpression(Expression[] conditions, Expression[] outputs, Expression otherwise)
    {
        _conditions = conditions;
        _outputs = outputs;
        _otherwise = otherwise;
        Dependencies = Of(conditions) | Of(outputs) | otherwise.Dependencies;
    }

    public override ExprValue Evaluate(EvaluationContext context)
    {
        for (int i = 0; i < _conditions.Length; i++)
        {
            ExprValue c = _conditions[i].Evaluate(context);
            if (c.Kind != ValueKind.Boolean)
                return ExprValue.Error; // A boolean is asserted.
            if (c.Boolean)
                return _outputs[i].Evaluate(context);
        }

        return _otherwise.Evaluate(context);
    }
}

/// <summary><c>["coalesce", …]</c> (definitions/coalesce.ts): the first value that is not null.</summary>
internal sealed class CoalesceExpression : Expression
{
    private readonly Expression[] _args;

    public CoalesceExpression(Expression[] args)
    {
        _args = args;
        Dependencies = Of(args);
    }

    public override ExprValue Evaluate(EvaluationContext context)
    {
        ExprValue result = ExprValue.Null;
        foreach (Expression arg in _args)
        {
            result = arg.Evaluate(context);
            if (!result.IsNull)
                break;
        }

        return result;
    }
}

/// <summary>How <c>interpolate</c> moves between stops (definitions/interpolate.ts, interpolationFactor).</summary>
internal readonly struct Interpolation
{
    public const int Linear = 0, Exponential = 1, CubicBezier = 2;

    public Interpolation(int kind, double @base, double x1 = 0, double y1 = 0, double x2 = 0, double y2 = 0)
    {
        Kind = kind;
        Base = @base;
        X1 = x1;
        Y1 = y1;
        X2 = x2;
        Y2 = y2;
    }

    public int Kind { get; }

    public double Base { get; }

    public double X1 { get; }

    public double Y1 { get; }

    public double X2 { get; }

    public double Y2 { get; }

    /// <summary>How far <paramref name="input"/> is from <paramref name="lower"/> to <paramref name="upper"/>, from 0 to 1.</summary>
    public double Factor(double input, double lower, double upper) => Kind switch
    {
        Exponential => ExponentialFactor(input, Base, lower, upper),
        CubicBezier => UnitBezier.Solve(X1, Y1, X2, Y2, ExponentialFactor(input, 1, lower, upper)),
        _ => ExponentialFactor(input, 1, lower, upper),
    };

    /// <summary>interpolate.ts exponentialInterpolation: (base^progress − 1) / (base^difference − 1), or linear for base 1.</summary>
    public static double ExponentialFactor(double input, double @base, double lower, double upper)
    {
        double difference = upper - lower, progress = input - lower;
        if (difference == 0)
            return 0;
        if (@base == 1)
            return progress / difference;
        return (Math.Pow(@base, progress) - 1) / (Math.Pow(@base, difference) - 1);
    }
}

/// <summary>
/// The cubic Bézier timing curve from (0, 0) to (1, 1) through two control points, solved for y at an x: the curve of
/// CSS's <c>cubic-bezier()</c>, as the <c>@mapbox/unitbezier</c> package that interpolate.ts uses solves it (Newton's
/// method from the input, then bisection).
/// </summary>
internal static class UnitBezier
{
    public static double Solve(double p1x, double p1y, double p2x, double p2y, double x)
    {
        double cx = 3 * p1x, bx = (3 * (p2x - p1x)) - cx, ax = 1 - cx - bx;
        double cy = 3 * p1y, by = (3 * (p2y - p1y)) - cy, ay = 1 - cy - by;
        double SampleX(double t) => ((((ax * t) + bx) * t) + cx) * t;
        double SampleY(double t) => ((((ay * t) + by) * t) + cy) * t;
        double SampleDerivativeX(double t) => (((3 * ax * t) + (2 * bx)) * t) + cx;

        const double epsilon = 1e-6;
        x = Math.Clamp(x, 0, 1);
        double t2 = x;
        for (int i = 0; i < 8; i++)
        {
            double x2 = SampleX(t2) - x;
            if (Math.Abs(x2) < epsilon)
                return SampleY(t2);
            double d2 = SampleDerivativeX(t2);
            if (Math.Abs(d2) < 1e-6)
                break;
            t2 -= x2 / d2;
        }

        double t0 = 0, t1 = 1;
        t2 = x;
        for (int i = 0; i < 64 && t0 < t1; i++)
        {
            double x2 = SampleX(t2);
            if (Math.Abs(x2 - x) < epsilon)
                break;
            if (x > x2)
                t0 = t2;
            else
                t1 = t2;
            t2 = ((t1 - t0) * 0.5) + t0;
        }

        return SampleY(t2);
    }
}

/// <summary>
/// <c>["step", input, output0, stop1, output1, …]</c> and <c>["interpolate", type, input, stop, output, …]</c>
/// (definitions/step.ts, definitions/interpolate.ts, stops.ts findStopLessThanOrEqualTo): at or below the first stop the
/// first output, at or above the last the last; between, the stop at or below the input (step) or the outputs on both
/// sides mixed by the interpolation's factor. Interpolate mixes numbers, colours in RGB with straight alpha
/// (types/color.ts interpolate, 'rgb') and arrays of numbers element by element.
/// </summary>
internal sealed class CurveExpression : Expression
{
    private readonly Expression _input;
    private readonly double[] _stops;
    private readonly Expression[] _outputs;

    public CurveExpression(bool interpolate, Interpolation interpolation, Expression input, double[] stops, Expression[] outputs)
    {
        IsInterpolate = interpolate;
        Interpolation = interpolation;
        _input = input;
        _stops = stops;
        _outputs = outputs;
        Dependencies = Of(outputs) | input.Dependencies;
    }

    public bool IsInterpolate { get; }

    public Interpolation Interpolation { get; }

    public Expression Input => _input;

    public ReadOnlySpan<double> Stops => _stops;

    public ReadOnlySpan<Expression> Outputs => _outputs;

    /// <summary>Whether this is a curve over the zoom level whose outputs do not read the zoom: a zoom function.</summary>
    public bool IsZoomCurve
    {
        get
        {
            if (_input is not ContextExpression { IsZoom: true })
                return false;
            foreach (Expression output in _outputs)
            {
                if ((output.Dependencies & Dependencies.Zoom) != 0)
                    return false;
            }

            return true;
        }
    }

    /// <summary>The stop at or below the input and the factor towards the next (0 for step and at the ends).</summary>
    public void Locate(double input, out int index, out double factor)
    {
        factor = 0;
        int last = _stops.Length - 1;
        if (_stops.Length == 1 || input <= _stops[0])
        {
            index = 0;
            return;
        }

        if (input >= _stops[last])
        {
            index = last;
            return;
        }

        index = FindStopLessThanOrEqualTo(_stops, input);
        if (IsInterpolate)
            factor = Interpolation.Factor(input, _stops[index], _stops[index + 1]);
    }

    public override ExprValue Evaluate(EvaluationContext context)
    {
        ExprValue input = _input.Evaluate(context);
        if (input.Kind != ValueKind.Number)
            return ExprValue.Error;
        Locate(input.Number, out int index, out double t);
        if (!IsInterpolate || t == 0 || index >= _stops.Length - 1)
            return _outputs[index].Evaluate(context);
        ExprValue lower = _outputs[index].Evaluate(context);
        ExprValue upper = _outputs[index + 1].Evaluate(context);
        return Mix(lower, upper, t);
    }

    public static ExprValue Mix(in ExprValue lower, in ExprValue upper, double t)
    {
        if (lower.Kind == ValueKind.Number && upper.Kind == ValueKind.Number)
            return ExprValue.FromNumber(lower.Number + ((upper.Number - lower.Number) * t));
        if (lower.Kind == ValueKind.Color && upper.Kind == ValueKind.Color)
            return ExprValue.FromColor(MixColor(lower.Color, upper.Color, t));
        if (lower.Kind == ValueKind.Array && upper.Kind == ValueKind.Array && lower.Array.Length == upper.Array.Length)
        {
            ExprValue[] result = new ExprValue[lower.Array.Length];
            for (int i = 0; i < result.Length; i++)
            {
                ExprValue m = Mix(lower.Array[i], upper.Array[i], t);
                if (m.IsError)
                    return m;
                result[i] = m;
            }

            return ExprValue.FromArray(result);
        }

        return ExprValue.Error;
    }

    public static Color MixColor(Color a, Color b, double t) => new(
        (float)(a.R + ((b.R - a.R) * t)), (float)(a.G + ((b.G - a.G) * t)),
        (float)(a.B + ((b.B - a.B) * t)), (float)(a.A + ((b.A - a.A) * t)));

    /// <summary>stops.ts findStopLessThanOrEqualTo: the last stop at or below the input, by bisection.</summary>
    public static int FindStopLessThanOrEqualTo(ReadOnlySpan<double> stops, double input)
    {
        int lower = 0, upper = stops.Length - 1;
        while (lower <= upper)
        {
            int current = (lower + upper) / 2;
            double value = stops[current];
            if (value <= input)
            {
                if (current == stops.Length - 1 || input < stops[current + 1])
                    return current;
                lower = current + 1;
            }
            else
            {
                upper = current - 1;
            }
        }

        return 0;
    }
}

/// <summary>
/// The coercions <c>to-number</c>, <c>to-string</c>, <c>to-boolean</c>, <c>to-color</c> (definitions/coercion.ts) and the
/// assertions <c>number</c>, <c>string</c>, <c>boolean</c>, <c>object</c>, <c>array</c> (definitions/assertion.ts): each
/// tries its arguments in turn.
/// </summary>
internal sealed class ConvertExpression : Expression
{
    public const int ToNumber = 0, ToText = 1, ToBoolean = 2, ToColor = 3,
        AssertNumber = 4, AssertString = 5, AssertBoolean = 6, AssertObject = 7, AssertArray = 8;

    private readonly int _kind;
    private readonly Expression[] _args;

    public ConvertExpression(int kind, Expression[] args)
    {
        _kind = kind;
        _args = args;
        Dependencies = Of(args);
    }

    public override ExprValue Evaluate(EvaluationContext context)
    {
        switch (_kind)
        {
            case ToText:
            {
                ExprValue v = _args[0].Evaluate(context);
                return v.IsError ? v : v.Kind == ValueKind.String ? v : ExprValue.FromString(v.ToString());
            }

            case ToBoolean:
            {
                ExprValue v = _args[0].Evaluate(context);
                return v.IsError ? v : ExprValue.FromBoolean(v.IsTruthy);
            }

            case ToNumber:
                // coercion.ts: null is 0; a value Number() reads is that number; otherwise the next argument.
                foreach (Expression arg in _args)
                {
                    ExprValue v = arg.Evaluate(context);
                    if (v.IsError)
                        return v;
                    switch (v.Kind)
                    {
                        case ValueKind.Null:
                            return ExprValue.FromNumber(0);
                        case ValueKind.Number:
                            return v;
                        case ValueKind.Boolean:
                            return ExprValue.FromNumber(v.Boolean ? 1 : 0);
                        case ValueKind.String when TryParseJsNumber(v.String, out double n):
                            return ExprValue.FromNumber(n);
                    }
                }

                return ExprValue.Error;
            case ToColor:
                foreach (Expression arg in _args)
                {
                    ExprValue v = arg.Evaluate(context);
                    if (v.Kind == ValueKind.Color)
                        return v;
                    if (v.Kind == ValueKind.String && CssColor.TryParse(v.String, out Color c))
                        return ExprValue.FromColor(c);
                    if (v.Kind == ValueKind.Array && RgbaExpression.FromArray(v.Array) is { IsError: false } fromArray)
                        return fromArray;
                }

                return ExprValue.Error;
            default:
            {
                ValueKind wanted = _kind switch
                {
                    AssertNumber => ValueKind.Number,
                    AssertString => ValueKind.String,
                    AssertBoolean => ValueKind.Boolean,
                    AssertObject => ValueKind.Object,
                    _ => ValueKind.Array,
                };
                foreach (Expression arg in _args)
                {
                    ExprValue v = arg.Evaluate(context);
                    if (v.Kind == wanted)
                        return v;
                }

                return ExprValue.Error;
            }
        }
    }

    /// <summary>JavaScript's <c>Number(string)</c> for decimal text: trimmed, empty is 0, <c>Infinity</c>, hexadecimal <c>0x</c>.</summary>
    public static bool TryParseJsNumber(string text, out double value)
    {
        string s = text.Trim();
        if (s.Length == 0)
        {
            value = 0;
            return true;
        }

        if (s is "Infinity" or "+Infinity")
        {
            value = double.PositiveInfinity;
            return true;
        }

        if (s == "-Infinity")
        {
            value = double.NegativeInfinity;
            return true;
        }

        if (s.Length > 2 && s[0] == '0' && (s[1] == 'x' || s[1] == 'X'))
        {
            bool ok = ulong.TryParse(s.AsSpan(2), NumberStyles.AllowHexSpecifier, CultureInfo.InvariantCulture, out ulong hex);
            value = hex;
            return ok;
        }

        return double.TryParse(s, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
            CultureInfo.InvariantCulture, out value);
    }
}

/// <summary><c>["rgb", r, g, b]</c>, <c>["rgba", r, g, b, a]</c> (compound_expression.ts rgba with values.ts validateRGBA).</summary>
internal sealed class RgbaExpression : Expression
{
    private readonly Expression[] _args;

    public RgbaExpression(Expression[] args)
    {
        _args = args;
        Dependencies = Of(args);
    }

    public override ExprValue Evaluate(EvaluationContext context)
    {
        Span<double> c = stackalloc double[4];
        c[3] = 1;
        for (int i = 0; i < _args.Length; i++)
        {
            ExprValue v = _args[i].Evaluate(context);
            if (v.Kind != ValueKind.Number)
                return ExprValue.Error;
            c[i] = v.Number;
        }

        return Make(c[0], c[1], c[2], c[3]);
    }

    /// <summary>validateRGBA: r, g, b from 0 to 255, alpha from 0 to 1.</summary>
    public static ExprValue Make(double r, double g, double b, double a)
    {
        if (!(r is >= 0 and <= 255) || !(g is >= 0 and <= 255) || !(b is >= 0 and <= 255) || !(a is >= 0 and <= 1))
            return ExprValue.Error;
        return ExprValue.FromColor(new Color((float)(r / 255), (float)(g / 255), (float)(b / 255), (float)a));
    }

    public static ExprValue FromArray(ExprValue[] array)
    {
        if (array.Length is < 3 or > 4)
            return ExprValue.Error;
        foreach (ExprValue v in array)
        {
            if (v.Kind != ValueKind.Number)
                return ExprValue.Error;
        }

        return Make(array[0].Number, array[1].Number, array[2].Number, array.Length == 4 ? array[3].Number : 1);
    }
}

/// <summary>Operators on strings: <c>concat</c>, <c>upcase</c>, <c>downcase</c>, and <c>format</c> read as plain text.</summary>
internal sealed class StringExpression : Expression
{
    public const int Concat = 0, Upcase = 1, Downcase = 2;

    private readonly int _kind;
    private readonly Expression[] _args;

    public StringExpression(int kind, Expression[] args)
    {
        _kind = kind;
        _args = args;
        Dependencies = Of(args);
    }

    public override ExprValue Evaluate(EvaluationContext context)
    {
        if (_kind == Concat)
        {
            // compound_expression.ts concat: each value through valueToString, joined.
            if (_args.Length == 1)
            {
                ExprValue only = _args[0].Evaluate(context);
                return only.IsError ? only : only.Kind == ValueKind.String ? only : ExprValue.FromString(only.ToString());
            }

            System.Text.StringBuilder sb = new();
            foreach (Expression arg in _args)
            {
                ExprValue v = arg.Evaluate(context);
                if (v.IsError)
                    return v;
                sb.Append(v.ToString());
            }

            return ExprValue.FromString(sb.ToString());
        }

        ExprValue s = _args[0].Evaluate(context);
        if (s.Kind != ValueKind.String)
            return ExprValue.Error;
        return ExprValue.FromString(_kind == Upcase ? s.String.ToUpperInvariant() : s.String.ToLowerInvariant());
    }
}

/// <summary>
/// <c>==</c>, <c>!=</c>, <c>&lt;</c>, <c>&lt;=</c>, <c>&gt;</c>, <c>&gt;=</c> (definitions/comparison.ts): equality is
/// strict (a number never equals a string); ordering needs two numbers or two strings, and is a runtime error otherwise.
/// </summary>
internal sealed class ComparisonExpression : Expression
{
    public const int Equal = 0, NotEqual = 1, Less = 2, LessOrEqual = 3, Greater = 4, GreaterOrEqual = 5;

    private readonly int _op;
    private readonly Expression _lhs, _rhs;

    public ComparisonExpression(int op, Expression lhs, Expression rhs)
    {
        _op = op;
        _lhs = lhs;
        _rhs = rhs;
        Dependencies = Of(lhs, rhs);
    }

    public override ExprValue Evaluate(EvaluationContext context)
    {
        ExprValue a = _lhs.Evaluate(context);
        if (a.IsError)
            return a;
        ExprValue b = _rhs.Evaluate(context);
        if (b.IsError)
            return b;
        if (_op == Equal)
            return ExprValue.FromBoolean(a.StrictEquals(b));
        if (_op == NotEqual)
            return ExprValue.FromBoolean(!a.StrictEquals(b));
        int order;
        if (a.Kind == ValueKind.Number && b.Kind == ValueKind.Number)
        {
            if (double.IsNaN(a.Number) || double.IsNaN(b.Number))
                return ExprValue.False;
            order = a.Number.CompareTo(b.Number);
        }
        else if (a.Kind == ValueKind.String && b.Kind == ValueKind.String)
        {
            order = string.CompareOrdinal(a.String, b.String); // JavaScript compares strings by UTF-16 code units.
        }
        else
        {
            return ExprValue.Error;
        }

        return ExprValue.FromBoolean(_op switch
        {
            Less => order < 0,
            LessOrEqual => order <= 0,
            Greater => order > 0,
            _ => order >= 0,
        });
    }
}

/// <summary><c>!</c>, <c>all</c>, <c>any</c> (compound_expression.ts), their arguments asserted to be booleans.</summary>
internal sealed class LogicalExpression : Expression
{
    public const int Not = 0, All = 1, Any = 2;

    private readonly int _op;
    private readonly Expression[] _args;

    public LogicalExpression(int op, Expression[] args)
    {
        _op = op;
        _args = args;
        Dependencies = Of(args);
    }

    public override ExprValue Evaluate(EvaluationContext context)
    {
        if (_op == Not)
        {
            ExprValue v = _args[0].Evaluate(context);
            return v.Kind != ValueKind.Boolean ? ExprValue.Error : ExprValue.FromBoolean(!v.Boolean);
        }

        bool all = _op == All;
        foreach (Expression arg in _args)
        {
            ExprValue v = arg.Evaluate(context);
            if (v.Kind != ValueKind.Boolean)
                return ExprValue.Error;
            if (v.Boolean != all)
                return ExprValue.FromBoolean(!all);
        }

        return ExprValue.FromBoolean(all);
    }
}

/// <summary><c>["in", needle, haystack]</c> (definitions/in.ts): a substring of a string or an element of an array.</summary>
internal sealed class InExpression : Expression
{
    private readonly Expression _needle, _haystack;

    public InExpression(Expression needle, Expression haystack)
    {
        _needle = needle;
        _haystack = haystack;
        Dependencies = Of(needle, haystack);
    }

    public override ExprValue Evaluate(EvaluationContext context)
    {
        ExprValue needle = _needle.Evaluate(context);
        ExprValue haystack = _haystack.Evaluate(context);
        if (needle.IsError || haystack.IsError)
            return ExprValue.Error;
        if (!haystack.IsTruthy)
            return ExprValue.False;
        if (needle.Kind is not (ValueKind.Boolean or ValueKind.String or ValueKind.Number or ValueKind.Null))
            return ExprValue.Error;
        if (haystack.Kind == ValueKind.String)
        {
            // String.prototype.indexOf converts the needle to a string: null searches for "null".
            string text = needle.IsNull ? "null" : needle.ToString();
            return ExprValue.FromBoolean(haystack.String.Contains(text, StringComparison.Ordinal));
        }

        if (haystack.Kind != ValueKind.Array)
            return ExprValue.Error;
        foreach (ExprValue item in haystack.Array)
        {
            if (item.StrictEquals(needle))
                return ExprValue.True;
        }

        return ExprValue.False;
    }
}

/// <summary>Arithmetic and the other numeric operators of compound_expression.ts.</summary>
internal sealed class MathExpression : Expression
{
    private readonly string _op;
    private readonly Expression[] _args;

    public MathExpression(string op, Expression[] args)
    {
        _op = op;
        _args = args;
        Dependencies = Of(args);
    }

    public static bool IsOperator(string op, int argumentCount) => op switch
    {
        "+" or "*" or "min" or "max" => argumentCount >= 1 || op is "+" or "*",
        "-" => argumentCount is 1 or 2,
        "/" or "%" or "^" => argumentCount == 2,
        "abs" or "floor" or "ceil" or "round" or "sqrt" or "ln" or "log10" or "log2" or "sin" or "cos" or "tan" or "asin" or "acos" or "atan" => argumentCount == 1,
        "pi" or "e" or "ln2" => argumentCount == 0,
        _ => false,
    };

    public override ExprValue Evaluate(EvaluationContext context)
    {
        Span<double> values = _args.Length <= 8 ? stackalloc double[_args.Length] : new double[_args.Length];
        for (int i = 0; i < _args.Length; i++)
        {
            ExprValue v = _args[i].Evaluate(context);
            if (v.Kind != ValueKind.Number)
                return ExprValue.Error;
            values[i] = v.Number;
        }

        double r;
        switch (_op)
        {
            case "+":
                r = 0;
                foreach (double v in values)
                    r += v;
                break;
            case "*":
                r = 1;
                foreach (double v in values)
                    r *= v;
                break;
            case "min":
                r = double.PositiveInfinity;
                foreach (double v in values)
                    r = double.IsNaN(v) || double.IsNaN(r) ? double.NaN : Math.Min(r, v);
                break;
            case "max":
                r = double.NegativeInfinity;
                foreach (double v in values)
                    r = double.IsNaN(v) || double.IsNaN(r) ? double.NaN : Math.Max(r, v);
                break;
            case "-":
                r = values.Length == 1 ? -values[0] : values[0] - values[1];
                break;
            case "/":
                r = values[0] / values[1];
                break;
            case "%":
                r = values[0] % values[1]; // C#'s % is JavaScript's: the result takes the dividend's sign.
                break;
            case "^":
                r = Math.Pow(values[0], values[1]);
                break;
            case "abs":
                r = Math.Abs(values[0]);
                break;
            case "floor":
                r = Math.Floor(values[0]);
                break;
            case "ceil":
                r = Math.Ceiling(values[0]);
                break;
            case "round":
                // compound_expression.ts: halfway values round away from zero.
                r = Math.Round(values[0], MidpointRounding.AwayFromZero);
                break;
            case "sqrt":
                r = Math.Sqrt(values[0]);
                break;
            case "ln":
                r = Math.Log(values[0]);
                break;
            case "log10":
                r = Math.Log10(values[0]);
                break;
            case "log2":
                r = Math.Log2(values[0]);
                break;
            case "sin":
                r = Math.Sin(values[0]);
                break;
            case "cos":
                r = Math.Cos(values[0]);
                break;
            case "tan":
                r = Math.Tan(values[0]);
                break;
            case "asin":
                r = Math.Asin(values[0]);
                break;
            case "acos":
                r = Math.Acos(values[0]);
                break;
            case "atan":
                r = Math.Atan(values[0]);
                break;
            case "pi":
                r = Math.PI;
                break;
            case "e":
                r = Math.E;
                break;
            default: // "ln2"
                r = Math.Log(2);
                break;
        }

        return ExprValue.FromNumber(r);
    }
}

/// <summary><c>length</c>, <c>at</c>, <c>typeof</c>, <c>to-rgba</c> (definitions/length.ts, at.ts, compound_expression.ts).</summary>
internal sealed class AccessExpression : Expression
{
    public const int Length = 0, At = 1, TypeOf = 2, ToRgba = 3;

    private readonly int _kind;
    private readonly Expression[] _args;

    public AccessExpression(int kind, Expression[] args)
    {
        _kind = kind;
        _args = args;
        Dependencies = Of(args);
    }

    public override ExprValue Evaluate(EvaluationContext context)
    {
        switch (_kind)
        {
            case Length:
            {
                ExprValue v = _args[0].Evaluate(context);
                if (v.Kind == ValueKind.String)
                {
                    int count = 0;
                    foreach (Rune _ in v.String.EnumerateRunes())
                        count++;
                    return ExprValue.FromNumber(count); // Code points, as [...input].length counts them.
                }

                return v.Kind == ValueKind.Array ? ExprValue.FromNumber(v.Array.Length) : ExprValue.Error;
            }

            case At:
            {
                ExprValue index = _args[0].Evaluate(context);
                ExprValue array = _args[1].Evaluate(context);
                if (index.Kind != ValueKind.Number || array.Kind != ValueKind.Array)
                    return ExprValue.Error;
                double i = index.Number;
                if (i < 0 || i >= array.Array.Length || i != Math.Floor(i))
                    return ExprValue.Error;
                return array.Array[(int)i];
            }

            case TypeOf:
            {
                ExprValue v = _args[0].Evaluate(context);
                return v.IsError ? v : ExprValue.FromString(v.TypeName);
            }

            default:
            {
                ExprValue v = _args[0].Evaluate(context);
                if (v.Kind != ValueKind.Color)
                    return ExprValue.Error;
                Color c = v.Color;
                return ExprValue.FromArray([ExprValue.FromNumber(c.R * 255), ExprValue.FromNumber(c.G * 255), ExprValue.FromNumber(c.B * 255), ExprValue.FromNumber(c.A)]);
            }
        }
    }
}
