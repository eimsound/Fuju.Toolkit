using System.Text.Json;

namespace Fuju.Maps;

internal enum JsonKind : byte
{
    Null,
    Boolean,
    Number,
    String,
    Array,
    Object,
}

/// <summary>
/// A JSON value read with <see cref="Utf8JsonReader"/>: a small tree that needs no reflection and keeps an object's
/// members in their written order.
/// </summary>
internal sealed class JsonValue
{
    public static readonly JsonValue Null = new(JsonKind.Null);
    public static readonly JsonValue True = new(JsonKind.Boolean) { Number = 1 };
    public static readonly JsonValue False = new(JsonKind.Boolean);

    private JsonValue(JsonKind kind) => Kind = kind;

    public JsonKind Kind { get; }

    public double Number { get; private init; }

    public string String { get; private init; } = "";

    public bool Boolean => Kind == JsonKind.Boolean && Number != 0;

    public List<JsonValue> Items { get; } = [];

    public List<KeyValuePair<string, JsonValue>> Members { get; } = [];

    public int Count => Kind == JsonKind.Array ? Items.Count : Members.Count;

    public JsonValue this[int index] => Items[index];

    public static JsonValue FromNumber(double value) => new(JsonKind.Number) { Number = value };

    public static JsonValue FromString(string value) => new(JsonKind.String) { String = value };

    public static JsonValue NewArray() => new(JsonKind.Array);

    public static JsonValue NewObject() => new(JsonKind.Object);

    public JsonValue? Get(string name)
    {
        if (Kind != JsonKind.Object)
            return null;
        foreach (KeyValuePair<string, JsonValue> member in Members)
        {
            if (member.Key == name)
                return member.Value;
        }

        return null;
    }

    public string? GetString(string name) => Get(name) is { Kind: JsonKind.String } v ? v.String : null;

    public double? GetNumber(string name) => Get(name) is { Kind: JsonKind.Number } v ? v.Number : null;

    public static JsonValue Parse(ReadOnlySpan<byte> utf8)
    {
        Utf8JsonReader reader = new(utf8, new JsonReaderOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = false });
        if (!reader.Read())
            throw new JsonException("The style is empty.");
        JsonValue value = Read(ref reader, 0);
        if (reader.Read())
            throw new JsonException("The style has more than one JSON value.");
        return value;
    }

    private static JsonValue Read(ref Utf8JsonReader reader, int depth)
    {
        if (depth > 256)
            throw new JsonException("The style is nested too deeply.");
        switch (reader.TokenType)
        {
            case JsonTokenType.Null:
                return Null;
            case JsonTokenType.True:
                return True;
            case JsonTokenType.False:
                return False;
            case JsonTokenType.Number:
                return FromNumber(reader.GetDouble());
            case JsonTokenType.String:
                return FromString(reader.GetString()!);
            case JsonTokenType.StartArray:
            {
                JsonValue array = NewArray();
                while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
                    array.Items.Add(Read(ref reader, depth + 1));
                return array;
            }

            case JsonTokenType.StartObject:
            {
                JsonValue obj = NewObject();
                while (reader.Read() && reader.TokenType != JsonTokenType.EndObject)
                {
                    string name = reader.GetString()!;
                    reader.Read();
                    obj.Members.Add(new KeyValuePair<string, JsonValue>(name, Read(ref reader, depth + 1)));
                }

                return obj;
            }

            default:
                throw new JsonException("The style holds an unexpected JSON token.");
        }
    }

    /// <summary>The value as compact JSON, for diagnostics.</summary>
    public override string ToString()
    {
        System.Text.StringBuilder sb = new();
        Write(sb, this, 0);
        return sb.ToString();
    }

    private static void Write(System.Text.StringBuilder sb, JsonValue value, int depth)
    {
        if (depth > 8 || sb.Length > 200)
        {
            sb.Append('…');
            return;
        }

        switch (value.Kind)
        {
            case JsonKind.Null:
                sb.Append("null");
                break;
            case JsonKind.Boolean:
                sb.Append(value.Boolean ? "true" : "false");
                break;
            case JsonKind.Number:
                sb.Append(value.Number.ToString(System.Globalization.CultureInfo.InvariantCulture));
                break;
            case JsonKind.String:
                sb.Append('"').Append(value.String).Append('"');
                break;
            case JsonKind.Array:
                sb.Append('[');
                for (int i = 0; i < value.Items.Count; i++)
                {
                    if (i > 0)
                        sb.Append(',');
                    Write(sb, value.Items[i], depth + 1);
                }

                sb.Append(']');
                break;
            default:
                sb.Append('{');
                for (int i = 0; i < value.Members.Count; i++)
                {
                    if (i > 0)
                        sb.Append(',');
                    sb.Append('"').Append(value.Members[i].Key).Append("\":");
                    Write(sb, value.Members[i].Value, depth + 1);
                }

                sb.Append('}');
                break;
        }
    }
}
