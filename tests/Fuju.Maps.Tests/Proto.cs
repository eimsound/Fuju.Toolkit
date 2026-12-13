namespace Fuju.Maps.Tests;

/// <summary>Writes protocol buffer fields byte by byte, to build malformed and unusual tiles the fixtures do not cover.</summary>
internal sealed class Proto
{
    private readonly List<byte> _bytes = [];

    public byte[] ToArray() => [.. _bytes];

    public Proto Varint(ulong value)
    {
        while (value >= 0x80)
        {
            _bytes.Add((byte)(value | 0x80));
            value >>= 7;
        }

        _bytes.Add((byte)value);
        return this;
    }

    public Proto Key(int field, int wireType) => Varint((ulong)((field << 3) | wireType));

    public Proto Field(int field, ulong value) => Key(field, 0).Varint(value);

    public Proto Bytes(int field, byte[] payload)
    {
        Key(field, 2).Varint((ulong)payload.Length);
        _bytes.AddRange(payload);
        return this;
    }

    public Proto Text(int field, string text) => Bytes(field, System.Text.Encoding.UTF8.GetBytes(text));

    public Proto Raw(params byte[] bytes)
    {
        _bytes.AddRange(bytes);
        return this;
    }

    public Proto Packed(int field, params uint[] values)
    {
        Proto inner = new();
        foreach (uint v in values)
            inner.Varint(v);
        return Bytes(field, inner.ToArray());
    }

    public static uint ZigZag(int value) => (uint)((value << 1) ^ (value >> 31));

    public static uint Command(int id, int count) => (uint)((id & 7) | (count << 3));

    /// <summary>A layer message with one feature of the given type, geometry and tags, and keys and values.</summary>
    public static byte[] Layer(string name, int type, uint[] geometry, uint[]? tags = null, string[]? keys = null, string[]? values = null, ulong? id = null, int? extent = null, int version = 2)
    {
        Proto feature = new();
        if (id is { } i)
            feature.Field(1, i);
        if (tags is not null)
            feature.Packed(2, tags);
        feature.Field(3, (ulong)type).Packed(4, geometry);
        Proto layer = new Proto().Field(15, (ulong)version).Text(1, name).Bytes(2, feature.ToArray());
        foreach (string k in keys ?? [])
            layer.Text(3, k);
        foreach (string v in values ?? [])
            layer.Bytes(4, new Proto().Text(1, v).ToArray());
        if (extent is { } e)
            layer.Field(5, (ulong)e);
        return layer.ToArray();
    }

    public static byte[] Tile(params byte[][] layers)
    {
        Proto tile = new();
        foreach (byte[] layer in layers)
            tile.Bytes(3, layer);
        return tile.ToArray();
    }
}
