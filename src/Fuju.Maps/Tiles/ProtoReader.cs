using System.Buffers.Binary;
using System.IO;

namespace Fuju.Maps;

/// <summary>
/// Reads protocol buffer wire format from a span: varints, fixed 32 and 64-bit values and length-delimited fields. Every
/// read checks the bounds and throws <see cref="InvalidDataException"/> on truncated or malformed input.
/// </summary>
internal ref struct ProtoReader
{
    public const int Varint = 0;
    public const int Fixed64 = 1;
    public const int LengthDelimited = 2;
    public const int Fixed32 = 5;

    private readonly ReadOnlySpan<byte> _data;
    private int _position;

    public ProtoReader(ReadOnlySpan<byte> data)
    {
        _data = data;
        _position = 0;
    }

    public readonly bool AtEnd => _position >= _data.Length;

    public readonly int Position => _position;

    /// <summary>Reads the next field's key: its number and wire type. Returns false at the end of the data.</summary>
    public bool Next(out int field, out int wireType)
    {
        if (_position >= _data.Length)
        {
            field = 0;
            wireType = 0;
            return false;
        }

        ulong key = ReadVarint();
        field = (int)(key >> 3);
        wireType = (int)(key & 7);
        if (field <= 0 || key >> 3 > int.MaxValue)
            throw new InvalidDataException("A protocol buffer field number is out of range.");
        return true;
    }

    public ulong ReadVarint()
    {
        ulong value = 0;
        for (int shift = 0; shift < 70; shift += 7)
        {
            if (_position >= _data.Length)
                throw new InvalidDataException("A protocol buffer varint is truncated.");
            byte b = _data[_position++];
            if (shift == 63 && b > 1)
                throw new InvalidDataException("A protocol buffer varint is longer than 64 bits.");
            value |= (ulong)(b & 0x7F) << shift;
            if (b < 0x80)
                return value;
        }

        throw new InvalidDataException("A protocol buffer varint is longer than ten bytes.");
    }

    public uint ReadUInt32()
    {
        ulong v = ReadVarint();
        return (uint)v; // Protocol buffers truncate a wider varint to 32 bits.
    }

    public long ReadSInt64()
    {
        ulong v = ReadVarint();
        return (long)(v >> 1) ^ -(long)(v & 1);
    }

    public double ReadDouble()
    {
        if (_data.Length - _position < 8)
            throw new InvalidDataException("A protocol buffer double is truncated.");
        double v = BinaryPrimitives.ReadDoubleLittleEndian(_data.Slice(_position, 8));
        _position += 8;
        return v;
    }

    public float ReadFloat()
    {
        if (_data.Length - _position < 4)
            throw new InvalidDataException("A protocol buffer float is truncated.");
        float v = BinaryPrimitives.ReadSingleLittleEndian(_data.Slice(_position, 4));
        _position += 4;
        return v;
    }

    public ReadOnlySpan<byte> ReadBytes()
    {
        ulong length = ReadVarint();
        if (length > (ulong)(_data.Length - _position))
            throw new InvalidDataException("A protocol buffer length-delimited field runs past the end of its message.");
        ReadOnlySpan<byte> bytes = _data.Slice(_position, (int)length);
        _position += (int)length;
        return bytes;
    }

    public string ReadString() => System.Text.Encoding.UTF8.GetString(ReadBytes());

    /// <summary>Skips a field of the given wire type.</summary>
    public void Skip(int wireType)
    {
        switch (wireType)
        {
            case Varint:
                ReadVarint();
                break;
            case Fixed64:
                Advance(8);
                break;
            case LengthDelimited:
                ReadBytes();
                break;
            case Fixed32:
                Advance(4);
                break;
            default:
                throw new InvalidDataException("A protocol buffer field has an unsupported wire type.");
        }
    }

    private void Advance(int count)
    {
        if (_data.Length - _position < count)
            throw new InvalidDataException("A protocol buffer fixed-size field is truncated.");
        _position += count;
    }

    /// <summary>
    /// Reads a repeated <c>uint32</c> field's value into <paramref name="output"/>: the whole packed run for wire type 2,
    /// or one value for an unpacked field (wire type 0), as parsers must accept both.
    /// </summary>
    public void ReadRepeatedUInt32(int wireType, ref uint[] output, ref int count)
    {
        if (wireType == Varint)
        {
            Append(ref output, ref count, ReadUInt32());
            return;
        }

        if (wireType != LengthDelimited)
            throw new InvalidDataException("A repeated integer field has the wrong wire type.");
        ProtoReader packed = new(ReadBytes());
        while (!packed.AtEnd)
            Append(ref output, ref count, packed.ReadUInt32());
    }

    private static void Append(ref uint[] output, ref int count, uint value)
    {
        if (count == output.Length)
            Array.Resize(ref output, Math.Max(16, output.Length * 2));
        output[count++] = value;
    }
}
