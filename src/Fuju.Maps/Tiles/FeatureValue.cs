using System.Globalization;

namespace Fuju.Maps;

/// <summary>What a <see cref="FeatureValue"/> holds.</summary>
public enum FeatureValueKind : byte
{
    /// <summary>No value: a property the feature does not have.</summary>
    Null,

    /// <summary>A string.</summary>
    String,

    /// <summary>A number. Vector tiles' integers and floats are all read as <see cref="double"/>, as MapLibre reads them.</summary>
    Number,

    /// <summary>A boolean.</summary>
    Boolean,
}

/// <summary>
/// A property value of a map feature: a string, a number, a boolean, or nothing. Integers beyond 2^53 lose precision,
/// as they do in MapLibre's styles.
/// </summary>
public readonly struct FeatureValue : IEquatable<FeatureValue>
{
    private readonly string? _string;
    private readonly double _number;

    private FeatureValue(FeatureValueKind kind, string? text, double number)
    {
        Kind = kind;
        _string = text;
        _number = number;
    }

    /// <summary>What the value holds.</summary>
    public FeatureValueKind Kind { get; }

    /// <summary>Whether the value is <see cref="FeatureValueKind.Null"/>.</summary>
    public bool IsNull => Kind == FeatureValueKind.Null;

    /// <summary>The string, or <see langword="null"/> when the value is not a string.</summary>
    public string? AsString => Kind == FeatureValueKind.String ? _string : null;

    /// <summary>The number, or NaN when the value is not a number.</summary>
    public double AsNumber => Kind == FeatureValueKind.Number ? _number : double.NaN;

    /// <summary>The boolean; false when the value is not a boolean.</summary>
    public bool AsBoolean => Kind == FeatureValueKind.Boolean && _number != 0;

    /// <summary>No value.</summary>
    public static FeatureValue Null => default;

    /// <summary>A string value.</summary>
    public static FeatureValue FromString(string value)
    {
        ArgumentNullException.ThrowIfNull(value);
        return new(FeatureValueKind.String, value, 0);
    }

    /// <summary>A number value.</summary>
    public static FeatureValue FromNumber(double value) => new(FeatureValueKind.Number, null, value);

    /// <summary>A boolean value.</summary>
    public static FeatureValue FromBoolean(bool value) => new(FeatureValueKind.Boolean, null, value ? 1 : 0);

    /// <inheritdoc/>
    public bool Equals(FeatureValue other) =>
        Kind == other.Kind && Kind switch
        {
            FeatureValueKind.String => string.Equals(_string, other._string, StringComparison.Ordinal),
            FeatureValueKind.Number => _number.Equals(other._number),
            FeatureValueKind.Boolean => _number == other._number,
            _ => true,
        };

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is FeatureValue other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => Kind switch
    {
        FeatureValueKind.String => _string!.GetHashCode(StringComparison.Ordinal),
        FeatureValueKind.Number or FeatureValueKind.Boolean => _number.GetHashCode(),
        _ => 0,
    };

    /// <summary>The value as MapLibre's <c>to-string</c> writes it: the string, the number, <c>true</c> or <c>false</c>, or empty.</summary>
    public override string ToString() => Kind switch
    {
        FeatureValueKind.String => _string!,
        FeatureValueKind.Number => _number.ToString(CultureInfo.InvariantCulture),
        FeatureValueKind.Boolean => _number != 0 ? "true" : "false",
        _ => "",
    };

    /// <summary>Whether two values are equal.</summary>
    public static bool operator ==(FeatureValue left, FeatureValue right) => left.Equals(right);

    /// <summary>Whether two values differ.</summary>
    public static bool operator !=(FeatureValue left, FeatureValue right) => !left.Equals(right);
}
