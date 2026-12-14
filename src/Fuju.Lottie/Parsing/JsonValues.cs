using System.Buffers.Text;
using System.Text.Json;

namespace Fuju.Lottie.Parsing;

/// <summary>
/// Reads the values of Lottie's JSON leniently, as players do: a number where an array is expected is its one element,
/// an array where a number is expected gives its first, booleans are numbers, and anything else is skipped.
/// </summary>
internal static class JsonValues
{
    /// <summary>Moves from a property name to its value.</summary>
    public static void Value(ref Utf8JsonReader reader)
    {
        if (!reader.Read())
            throw new JsonException("The JSON ends inside an object.");
    }

    /// <summary>Skips the value the reader is on, with whatever it contains.</summary>
    public static void Skip(ref Utf8JsonReader reader) => reader.Skip();

    public static double Number(ref Utf8JsonReader reader, double fallback = 0)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.Number:
                return reader.TryGetDouble(out double d) ? d : fallback;
            case JsonTokenType.True:
                return 1;
            case JsonTokenType.False:
                return 0;
            case JsonTokenType.String:
                ReadOnlySpan<byte> text = reader.ValueSpan; // One buffer: never a sequence.
                return Utf8Parser.TryParse(text, out double parsed, out int consumed) && consumed == text.Length ? parsed : fallback;
            case JsonTokenType.StartArray:
            {
                double first = fallback;
                bool taken = false;
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                {
                    if (!taken && reader.TokenType is JsonTokenType.Number or JsonTokenType.True or JsonTokenType.False)
                    {
                        first = Number(ref reader, fallback);
                        taken = true;
                    }
                    else
                    {
                        reader.Skip();
                    }
                }

                return first;
            }

            default:
                reader.Skip();
                return fallback;
        }
    }

    public static int Integer(ref Utf8JsonReader reader, int fallback = 0)
    {
        double value = Number(ref reader, fallback);
        return double.IsFinite(value) ? (int)Math.Clamp(Math.Round(value), int.MinValue, int.MaxValue) : fallback;
    }

    public static bool Boolean(ref Utf8JsonReader reader) => Number(ref reader) != 0;

    public static string String(ref Utf8JsonReader reader)
    {
        switch (reader.TokenType)
        {
            case JsonTokenType.String:
                return reader.GetString() ?? "";
            case JsonTokenType.Number:
                return reader.TryGetDouble(out double d) ? d.ToString(System.Globalization.CultureInfo.InvariantCulture) : "";
            default:
                reader.Skip();
                return "";
        }
    }

    /// <summary>The numbers of an array (nested arrays flattened), or a lone number as one.</summary>
    public static float[] Floats(ref Utf8JsonReader reader)
    {
        if (reader.TokenType is JsonTokenType.Number or JsonTokenType.True or JsonTokenType.False or JsonTokenType.String)
            return [(float)Number(ref reader)];
        if (reader.TokenType != JsonTokenType.StartArray)
        {
            reader.Skip();
            return [];
        }

        List<float> values = [];
        AddFloats(ref reader, values);
        return [.. values];
    }

    private static void AddFloats(ref Utf8JsonReader reader, List<float> values)
    {
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            if (reader.TokenType == JsonTokenType.StartArray)
                AddFloats(ref reader, values);
            else if (reader.TokenType is JsonTokenType.Number or JsonTokenType.True or JsonTokenType.False)
                values.Add((float)Number(ref reader));
            else
                reader.Skip();
        }
    }

    /// <summary>
    /// Looks ahead in the object the reader is on, without moving it, for a member's value as a string (a number is
    /// given as its text): what decides how the object's other members read, whatever their order.
    /// </summary>
    public static string? Peek(Utf8JsonReader reader, ReadOnlySpan<byte> name)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            return null;
        int depth = reader.CurrentDepth;
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject && reader.CurrentDepth == depth)
                return null;
            if (reader.TokenType != JsonTokenType.PropertyName)
                continue;
            bool match = reader.ValueTextEquals(name);
            reader.Read();
            if (match)
            {
                if (reader.TokenType == JsonTokenType.String)
                    return reader.GetString();
                if (reader.TokenType == JsonTokenType.Number)
                    return reader.TryGetDouble(out double d) ? d.ToString(System.Globalization.CultureInfo.InvariantCulture) : null;
                return null;
            }

            reader.Skip();
        }

        return null;
    }

    /// <summary>Whether the object the reader is on has a member, looking ahead without moving the reader.</summary>
    public static bool Has(Utf8JsonReader reader, ReadOnlySpan<byte> name)
    {
        if (reader.TokenType != JsonTokenType.StartObject)
            return false;
        int depth = reader.CurrentDepth;
        while (reader.Read())
        {
            if (reader.TokenType == JsonTokenType.EndObject && reader.CurrentDepth == depth)
                return false;
            if (reader.TokenType != JsonTokenType.PropertyName)
                continue;
            if (reader.ValueTextEquals(name))
                return true;
            reader.Read();
            reader.Skip();
        }

        return false;
    }

    /// <summary>The token after the start of the array the reader is on, without moving the reader.</summary>
    public static JsonTokenType FirstInArray(Utf8JsonReader reader) =>
        reader.TokenType == JsonTokenType.StartArray && reader.Read() ? reader.TokenType : JsonTokenType.None;
}
