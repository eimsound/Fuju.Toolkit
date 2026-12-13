namespace Fuju.Maps;

/// <summary>How a property's value is found, which decides when it is evaluated.</summary>
internal enum PropertyKind : byte
{
    /// <summary>One value: evaluated once, when the style is read.</summary>
    Constant,

    /// <summary>Depends on the zoom only: evaluated once per frame (paint) or per tile (layout).</summary>
    Camera,

    /// <summary>Depends on the feature only: evaluated once per feature when a tile's display list is built.</summary>
    Source,

    /// <summary>
    /// Depends on both, as a top-level zoom curve whose outputs read the feature: each feature's output at each zoom stop is
    /// evaluated when the display list is built, and per frame only the curve's position between two stops is found.
    /// </summary>
    Composite,

    /// <summary>Depends on both otherwise: evaluated per feature per frame.</summary>
    General,
}

/// <summary>A property's value type: how an expression's result becomes it, and how two values mix.</summary>
internal abstract class PropertyType<T>
{
    public abstract bool TryConvert(in ExprValue value, out T result);

    /// <summary>Mixes two values; types that do not interpolate take the lower until the upper is reached.</summary>
    public virtual T Mix(T lower, T upper, double t) => t < 1 ? lower : upper;

    public virtual bool IsColor => false;
}

internal sealed class NumberType : PropertyType<float>
{
    public static readonly NumberType Instance = new();

    public override bool TryConvert(in ExprValue value, out float result)
    {
        result = (float)value.Number;
        return value.Kind == ValueKind.Number;
    }

    public override float Mix(float lower, float upper, double t) => (float)(lower + ((upper - lower) * t));
}

internal sealed class ColorType : PropertyType<Color>
{
    public static readonly ColorType Instance = new();

    public override bool IsColor => true;

    public override bool TryConvert(in ExprValue value, out Color result)
    {
        result = value.Color;
        if (value.Kind == ValueKind.Color)
            return true;
        // A colour property coerces a string at run time (coercion.ts, 'color').
        return value.Kind == ValueKind.String && CssColor.TryParse(value.String, out result);
    }

    public override Color Mix(Color lower, Color upper, double t) => CurveExpression.MixColor(lower, upper, t);
}

internal sealed class BooleanType : PropertyType<bool>
{
    public static readonly BooleanType Instance = new();

    public override bool TryConvert(in ExprValue value, out bool result)
    {
        result = value.Boolean;
        return value.Kind == ValueKind.Boolean;
    }
}

/// <summary>A string, for <c>text-field</c>: any value is written as <c>to-string</c> writes it (a formatted value's implicit coercion).</summary>
internal sealed class TextType : PropertyType<string>
{
    public static readonly TextType Instance = new();

    public override bool TryConvert(in ExprValue value, out string result)
    {
        result = value.Kind == ValueKind.String ? value.String : value.ToString();
        return !value.IsError;
    }
}

/// <summary>One of a property's enumerated values, as its index.</summary>
internal sealed class EnumType(params string[] names) : PropertyType<int>
{
    public string[] Names { get; } = names;

    public override bool TryConvert(in ExprValue value, out int result)
    {
        result = value.Kind == ValueKind.String ? Array.IndexOf(Names, value.String) : -1;
        return result >= 0;
    }
}

/// <summary>An array of numbers, of a fixed length or any (<paramref name="length"/> 0).</summary>
internal sealed class NumberArrayType(int length) : PropertyType<float[]>
{
    public override bool TryConvert(in ExprValue value, out float[] result)
    {
        result = [];
        if (value.Kind != ValueKind.Array || (length > 0 && value.Array.Length != length))
            return false;
        float[] numbers = new float[value.Array.Length];
        for (int i = 0; i < numbers.Length; i++)
        {
            if (value.Array[i].Kind != ValueKind.Number)
                return false;
            numbers[i] = (float)value.Array[i].Number;
        }

        result = numbers;
        return true;
    }

    public override float[] Mix(float[] lower, float[] upper, double t)
    {
        if (lower.Length != upper.Length)
            return t < 1 ? lower : upper;
        float[] mixed = new float[lower.Length];
        for (int i = 0; i < mixed.Length; i++)
            mixed[i] = (float)(lower[i] + ((upper[i] - lower[i]) * t));
        return mixed;
    }
}

internal sealed class StringArrayType : PropertyType<string[]>
{
    public static readonly StringArrayType Instance = new();

    public override bool TryConvert(in ExprValue value, out string[] result)
    {
        result = [];
        if (value.Kind != ValueKind.Array)
            return false;
        string[] strings = new string[value.Array.Length];
        for (int i = 0; i < strings.Length; i++)
        {
            if (value.Array[i].Kind != ValueKind.String)
                return false;
            strings[i] = value.Array[i].String;
        }

        result = strings;
        return true;
    }
}

/// <summary>
/// A layout or paint property of a style layer: its default (from maplibre-style-spec v27.4.0 src/reference/v8.json), and
/// the expression the style gives, sorted by what it depends on (<see cref="PropertyKind"/>) so that each part is
/// evaluated as seldom as it can be. A runtime error gives the default, as MapLibre's StyleExpression.evaluate does.
/// </summary>
internal sealed class PropertyValue<T>
{
    private readonly Expression? _expression;
    private readonly CurveExpression? _curve;
    private readonly T _constant;

    private PropertyValue(PropertyType<T> type, T defaultValue, Expression? expression)
    {
        Type = type;
        Default = defaultValue;
        _constant = defaultValue;
        _expression = expression;
        if (expression is null)
        {
            Kind = PropertyKind.Constant;
            return;
        }

        Dependencies d = expression.Dependencies;
        if (d == Dependencies.None)
        {
            Kind = PropertyKind.Constant;
            _constant = Convert(expression.Evaluate(new EvaluationContext()));
        }
        else if (d == Dependencies.Zoom)
        {
            Kind = PropertyKind.Camera;
        }
        else if (d == Dependencies.Feature)
        {
            Kind = PropertyKind.Source;
        }
        else if (expression is CurveExpression { IsZoomCurve: true } curve)
        {
            Kind = PropertyKind.Composite;
            _curve = curve;
        }
        else
        {
            Kind = PropertyKind.General;
        }
    }

    public PropertyType<T> Type { get; }

    public T Default { get; }

    public PropertyKind Kind { get; }

    public bool IsSet => _expression is not null;

    public bool IsConstant => Kind == PropertyKind.Constant;

    /// <summary>Whether each feature has a value of its own.</summary>
    public bool IsDataDriven => Kind is PropertyKind.Source or PropertyKind.Composite or PropertyKind.General;

    public static PropertyValue<T> Of(PropertyType<T> type, T defaultValue, Expression? expression = null) => new(type, defaultValue, expression);

    public T Constant => _constant;

    private T Convert(in ExprValue value) => Type.TryConvert(value, out T result) ? result : Default;

    /// <summary>The value at a zoom level, for a property that does not read the feature (constant or camera).</summary>
    public T Evaluate(double zoom, EvaluationContext context)
    {
        if (Kind == PropertyKind.Constant)
            return _constant;
        context.Zoom = zoom;
        FeatureAccessor? feature = context.Feature;
        context.Feature = null;
        T result = Convert(_expression!.Evaluate(context));
        context.Feature = feature;
        return result;
    }

    /// <summary>The value for the context's feature at its zoom.</summary>
    public T EvaluateFeature(EvaluationContext context) =>
        Kind == PropertyKind.Constant ? _constant : Convert(_expression!.Evaluate(context));

    // ---- Composite curves ----

    public int StopCount => _curve?.Stops.Length ?? 0;

    public bool CurveInterpolates => _curve?.IsInterpolate ?? false;

    /// <summary>A composite property's output at one zoom stop, for the context's feature.</summary>
    public T EvaluateStop(int stop, EvaluationContext context) => Convert(_curve!.Outputs[stop].Evaluate(context));

    /// <summary>Where a zoom falls on a composite property's curve: the stop at or below and the factor towards the next.</summary>
    public void Locate(double zoom, out int stop, out double factor) => _curve!.Locate(zoom, out stop, out factor);
}
