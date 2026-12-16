using System.Globalization;
using System.Text;

namespace Fuju.Maps;

internal enum ValueKind : byte
{
    Null,
    Boolean,
    Number,
    String,
    Color,
    Array,
    Object,

    /// <summary>A runtime error (MapLibre's <c>RuntimeError</c>): the property falls back to its default.</summary>
    Error,
}

/// <summary>
/// A value of MapLibre's expression language (null, boolean, number, string, colour, array, object), or a runtime error,
/// carried without boxing.
/// </summary>
/// <remarks>Source: maplibre-style-spec v27.4.0 src/expression/values.ts (typeOf, valueToString).</remarks>
internal readonly struct ExprValue
{
    private ExprValue(ValueKind kind, double number, object? reference, Color color)
    {
        Kind = kind;
        Number = number;
        Ref = reference;
        Color = color;
    }

    public ValueKind Kind { get; }

    public double Number { get; }

    public object? Ref { get; }

    public Color Color { get; }

    public static ExprValue Null => default;

    public static ExprValue Error => new(ValueKind.Error, 0, null, default);

    public static ExprValue True => new(ValueKind.Boolean, 1, null, default);

    public static ExprValue False => new(ValueKind.Boolean, 0, null, default);

    public bool IsError => Kind == ValueKind.Error;

    public bool IsNull => Kind == ValueKind.Null;

    public bool Boolean => Number != 0;

    public string String => (string)Ref!;

    public ExprValue[] Array => (ExprValue[])Ref!;

    public Dictionary<string, ExprValue> Object => (Dictionary<string, ExprValue>)Ref!;

    public static ExprValue FromBoolean(bool value) => value ? True : False;

    public static ExprValue FromNumber(double value) => new(ValueKind.Number, value, null, default);

    public static ExprValue FromString(string value) => new(ValueKind.String, 0, value, default);

    public static ExprValue FromColor(Color value) => new(ValueKind.Color, 0, null, value);

    public static ExprValue FromArray(ExprValue[] value) => new(ValueKind.Array, 0, value, default);

    public static ExprValue FromObject(Dictionary<string, ExprValue> value) => new(ValueKind.Object, 0, value, default);

    public static ExprValue FromFeature(in FeatureValue value) => value.Kind switch
    {
        FeatureValueKind.String => FromString(value.AsString!),
        FeatureValueKind.Number => FromNumber(value.AsNumber),
        FeatureValueKind.Boolean => FromBoolean(value.AsBoolean),
        _ => Null,
    };

    public FeatureValue ToFeature() => Kind switch
    {
        ValueKind.String => FeatureValue.FromString(String),
        ValueKind.Number => FeatureValue.FromNumber(Number),
        ValueKind.Boolean => FeatureValue.FromBoolean(Boolean),
        _ => FeatureValue.Null,
    };

    /// <summary>JavaScript's truthiness, as <c>to-boolean</c> uses it (src/expression/definitions/coercion.ts: Boolean(value)).</summary>
    public bool IsTruthy => Kind switch
    {
        ValueKind.Boolean => Boolean,
        ValueKind.Number => Number != 0 && !double.IsNaN(Number),
        ValueKind.String => String.Length > 0,
        ValueKind.Null or ValueKind.Error => false,
        _ => true,
    };

    /// <summary>Strict equality as JavaScript's <c>===</c> on the language's values: same type and same value.</summary>
    public bool StrictEquals(in ExprValue other)
    {
        if (Kind != other.Kind)
            return false;
        return Kind switch
        {
            ValueKind.Null => true,
            ValueKind.Boolean or ValueKind.Number => Number == other.Number,
            ValueKind.String => string.Equals(String, other.String, StringComparison.Ordinal),
            _ => ReferenceEquals(Ref, other.Ref) && Color.Equals(other.Color), // Objects compare by identity in JavaScript.
        };
    }

    /// <summary>
    /// The value as <c>to-string</c> writes it (values.ts valueToString): null as empty, a number as JavaScript prints it
    /// for ordinary values, a colour as <c>rgba(r,g,b,a)</c> (types/color.ts toString), arrays and objects as JSON.
    /// </summary>
    public override string ToString()
    {
        switch (Kind)
        {
            case ValueKind.Null:
            case ValueKind.Error:
                return "";
            case ValueKind.Boolean:
                return Boolean ? "true" : "false";
            case ValueKind.Number:
                return FormatNumber(Number);
            case ValueKind.String:
                return String;
            case ValueKind.Color:
                return string.Create(CultureInfo.InvariantCulture,
                    $"rgba({Math.Round(Color.R * 255, MidpointRounding.AwayFromZero)},{Math.Round(Color.G * 255, MidpointRounding.AwayFromZero)},{Math.Round(Color.B * 255, MidpointRounding.AwayFromZero)},{FormatNumber(Color.A)})");
            default:
                StringBuilder sb = new();
                WriteJson(sb, this);
                return sb.ToString();
        }
    }

    /// <summary>A number as JavaScript's <c>String(n)</c> writes values between 1e-7 and 1e21: shortest round trip, no exponent.</summary>
    public static string FormatNumber(double n)
    {
        if (double.IsNaN(n))
            return "NaN";
        if (double.IsPositiveInfinity(n))
            return "Infinity";
        if (double.IsNegativeInfinity(n))
            return "-Infinity";
        return n.ToString("R", CultureInfo.InvariantCulture);
    }

    private static void WriteJson(StringBuilder sb, in ExprValue value)
    {
        switch (value.Kind)
        {
            case ValueKind.String:
                sb.Append('"').Append(value.String.Replace("\\", "\\\\", StringComparison.Ordinal).Replace("\"", "\\\"", StringComparison.Ordinal)).Append('"');
                break;
            case ValueKind.Array:
                sb.Append('[');
                for (int i = 0; i < value.Array.Length; i++)
                {
                    if (i > 0)
                        sb.Append(',');
                    WriteJson(sb, value.Array[i]);
                }

                sb.Append(']');
                break;
            case ValueKind.Object:
                sb.Append('{');
                bool first = true;
                foreach (KeyValuePair<string, ExprValue> member in value.Object)
                {
                    if (!first)
                        sb.Append(',');
                    first = false;
                    sb.Append('"').Append(member.Key).Append("\":");
                    WriteJson(sb, member.Value);
                }

                sb.Append('}');
                break;
            case ValueKind.Null:
                sb.Append("null");
                break;
            case ValueKind.Color:
                sb.Append('"').Append(value.ToString()).Append('"');
                break;
            default:
                sb.Append(value.ToString());
                break;
        }
    }

    /// <summary>The language's name of the value's type, as <c>typeof</c> returns it (types.ts typeToString).</summary>
    public string TypeName => Kind switch
    {
        ValueKind.Null => "null",
        ValueKind.Boolean => "boolean",
        ValueKind.Number => "number",
        ValueKind.String => "string",
        ValueKind.Color => "color",
        ValueKind.Array => "array",
        ValueKind.Object => "object",
        _ => "error",
    };
}

/// <summary>A feature as expressions read it: its geometry type, id and properties.</summary>
internal abstract class FeatureAccessor
{
    public abstract GeometryType GeometryType { get; }

    /// <summary>The id, null when the feature has none.</summary>
    public abstract ExprValue Id { get; }

    public abstract bool TryGetProperty(string key, out FeatureValue value);

    /// <summary>All properties, for the <c>properties</c> expression.</summary>
    public abstract Dictionary<string, ExprValue> GetProperties();
}

/// <summary>A feature of a decoded tile layer; one instance is moved from feature to feature.</summary>
internal sealed class TileFeatureAccessor : FeatureAccessor
{
    public VectorTileLayer? Layer { get; private set; }

    public int Index { get; private set; }

    public void MoveTo(VectorTileLayer layer, int index)
    {
        Layer = layer;
        Index = index;
    }

    public override GeometryType GeometryType => Layer!.GetGeometryType(Index);

    public override ExprValue Id => Layer!.GetId(Index) is { } id ? ExprValue.FromNumber(id) : ExprValue.Null;

    public override bool TryGetProperty(string key, out FeatureValue value) => Layer!.TryGetProperty(Index, key, out value);

    public override Dictionary<string, ExprValue> GetProperties()
    {
        Dictionary<string, ExprValue> properties = new(StringComparer.Ordinal);
        int count = Layer!.GetPropertyCount(Index);
        for (int i = 0; i < count; i++)
        {
            Layer.GetProperty(Index, i, out string key, out FeatureValue value);
            properties[key] = ExprValue.FromFeature(value);
        }

        return properties;
    }
}

/// <summary>A feature from a dictionary of properties.</summary>
internal sealed class DictionaryFeature(GeometryType type, IReadOnlyDictionary<string, FeatureValue> properties, ulong? id = null) : FeatureAccessor
{
    public override GeometryType GeometryType => type;

    public override ExprValue Id => id is { } v ? ExprValue.FromNumber(v) : ExprValue.Null;

    public override bool TryGetProperty(string key, out FeatureValue value) => properties.TryGetValue(key, out value);

    public override Dictionary<string, ExprValue> GetProperties()
    {
        Dictionary<string, ExprValue> result = new(StringComparer.Ordinal);
        foreach (KeyValuePair<string, FeatureValue> p in properties)
            result[p.Key] = ExprValue.FromFeature(p.Value);
        return result;
    }
}

/// <summary>What an expression is evaluated against: the zoom level and the feature (null for camera-only properties).</summary>
internal sealed class EvaluationContext
{
    public MapStyle? Style { get; set; }

    public double Zoom { get; set; }

    public FeatureAccessor? Feature { get; set; }
}
