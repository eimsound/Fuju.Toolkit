using System.IO;
using System.IO.Compression;

namespace Fuju.Maps;

/// <summary>Undoes the compression a tile server or an MBTiles file applies to vector tiles.</summary>
internal static class TileBytes
{
    /// <summary>
    /// The decompressed bytes of a gzip (RFC 1952, magic <c>1F 8B</c>) or zlib (RFC 1950: CM 8 and a header whose
    /// 16-bit value is a multiple of 31) stream, or <see langword="null"/> when the data is neither, as an uncompressed
    /// tile is: a vector tile's first byte is a field key (layers are field 3, <c>0x1A</c>), which is neither magic.
    /// Corrupt compressed data throws <see cref="InvalidDataException"/>.
    /// </summary>
    public static byte[]? Decompress(ReadOnlySpan<byte> data)
    {
        bool gzip = data.Length >= 2 && data[0] == 0x1F && data[1] == 0x8B;
        bool zlib = !gzip && data.Length >= 2 && (data[0] & 0x0F) == 8 && (data[0] >> 4) <= 7 && ((data[0] << 8) | data[1]) % 31 == 0;
        if (!gzip && !zlib)
            return null;

        // The streams read from a copy: a span cannot back a Stream, and tiles are small.
        using MemoryStream input = new(data.ToArray(), writable: false);
        using Stream decompressor = gzip
            ? new GZipStream(input, CompressionMode.Decompress)
            : new ZLibStream(input, CompressionMode.Decompress);
        using MemoryStream output = new(data.Length * 4);
        decompressor.CopyTo(output);

        // A truncated gzip stream decompresses to what it holds without an error; its trailer's ISIZE, the length of
        // the input modulo 2^32 (RFC 1952 §2.3.1), tells. A tile is one member, so the trailer is its last four bytes.
        if (gzip && (data.Length < 18 || System.Buffers.Binary.BinaryPrimitives.ReadUInt32LittleEndian(data[^4..]) != (uint)output.Length))
            throw new InvalidDataException("A gzip-compressed tile is truncated or corrupt.");
        return output.ToArray();
    }
}
