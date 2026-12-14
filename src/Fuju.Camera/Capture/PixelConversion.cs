namespace Fuju.Camera;

/// <summary>
/// Frames turned into opaque RGBA on the CPU: for a window that draws neither video textures nor the capture's
/// surfaces (one that paints into a sink), and for stills.
/// </summary>
internal static class PixelConversion
{
    /// <summary>Converts NV12 planes to opaque RGBA with the colorimetry's matrix.</summary>
    public static void Nv12ToRgba(ReadOnlySpan<byte> luma, int lumaStride, ReadOnlySpan<byte> chroma, int chromaStride,
        int width, int height, VideoColorimetry colorimetry, Span<byte> rgba)
    {
        Span<float> m = stackalloc float[12];
        colorimetry.ToRgbMatrix(m);
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> lumaRow = luma.Slice(y * lumaStride, width);
            ReadOnlySpan<byte> chromaRow = chroma.Slice((y >> 1) * chromaStride, ((width + 1) >> 1) * 2);
            Span<byte> row = rgba.Slice(y * width * 4, width * 4);
            for (int x = 0; x < width; x++)
            {
                float l = lumaRow[x] / 255f;
                int c = (x >> 1) * 2;
                float cb = chromaRow[c] / 255f, cr = chromaRow[c + 1] / 255f;
                row[(x * 4) + 0] = ToByte((m[0] * l) + (m[1] * cb) + (m[2] * cr) + m[3]);
                row[(x * 4) + 1] = ToByte((m[4] * l) + (m[5] * cb) + (m[6] * cr) + m[7]);
                row[(x * 4) + 2] = ToByte((m[8] * l) + (m[9] * cb) + (m[10] * cr) + m[11]);
                row[(x * 4) + 3] = 255;
            }
        }
    }

    /// <summary>Converts B G R A rows to opaque RGBA.</summary>
    public static void BgraToRgba(ReadOnlySpan<byte> bgra, int stride, int width, int height, Span<byte> rgba)
    {
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> source = bgra.Slice(y * stride, width * 4);
            Span<byte> row = rgba.Slice(y * width * 4, width * 4);
            for (int x = 0; x < width * 4; x += 4)
            {
                row[x] = source[x + 2];
                row[x + 1] = source[x + 1];
                row[x + 2] = source[x];
                row[x + 3] = 255;
            }
        }
    }

    /// <summary>Converts packed 4:2:2 (Y0 Cb Y1 Cr) rows to opaque RGBA with the colorimetry's matrix.</summary>
    public static void Yuy2ToRgba(ReadOnlySpan<byte> yuy2, int stride, int width, int height, VideoColorimetry colorimetry, Span<byte> rgba)
    {
        Span<float> m = stackalloc float[12];
        colorimetry.ToRgbMatrix(m);
        int pairs = (width + 1) >> 1;
        for (int y = 0; y < height; y++)
        {
            ReadOnlySpan<byte> source = yuy2.Slice(y * stride, pairs * 4);
            Span<byte> row = rgba.Slice(y * width * 4, width * 4);
            for (int x = 0; x < width; x++)
            {
                int p = (x >> 1) * 4;
                float l = source[p + ((x & 1) * 2)] / 255f, cb = source[p + 1] / 255f, cr = source[p + 3] / 255f;
                row[(x * 4) + 0] = ToByte((m[0] * l) + (m[1] * cb) + (m[2] * cr) + m[3]);
                row[(x * 4) + 1] = ToByte((m[4] * l) + (m[5] * cb) + (m[6] * cr) + m[7]);
                row[(x * 4) + 2] = ToByte((m[8] * l) + (m[9] * cb) + (m[10] * cr) + m[11]);
                row[(x * 4) + 3] = 255;
            }
        }
    }

    /// <summary>Reads any frame with CPU memory into opaque RGBA; whether it had any.</summary>
    public static bool TryRead(CameraFrame frame, Span<byte> rgba)
    {
        switch (frame.Memory)
        {
            case CameraFrameMemory.Nv12:
                Nv12ToRgba(frame.LumaSpan, frame.Stride0, frame.ChromaSpan, frame.Stride1, frame.Width, frame.Height, frame.Colorimetry, rgba);
                return true;
            case CameraFrameMemory.Yuy2:
                Yuy2ToRgba(frame.PackedSpan, frame.Stride0, frame.Width, frame.Height, frame.Colorimetry, rgba);
                return true;
            case CameraFrameMemory.Bgra:
                BgraToRgba(frame.BgraSpan, frame.Stride0, frame.Width, frame.Height, rgba);
                return true;
            default:
                return frame.Owner.TryReadRgba(frame, rgba);
        }
    }

    private static byte ToByte(float value) => (byte)Math.Clamp((int)((value * 255f) + 0.5f), 0, 255);
}
