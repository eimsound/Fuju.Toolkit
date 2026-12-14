namespace Fuju.Camera;

/// <summary>The format a preview asks a camera for, and the frame rate within it.</summary>
internal readonly struct NegotiatedFormat : IEquatable<NegotiatedFormat>
{
    public NegotiatedFormat(CameraFormat format, double frameRate)
    {
        Format = format;
        FrameRate = frameRate;
    }

    public CameraFormat Format { get; }

    public double FrameRate { get; }

    public bool Equals(NegotiatedFormat other) =>
        Format.Equals(other.Format) && Format.PixelFormat == other.Format.PixelFormat && FrameRate == other.FrameRate;

    public override bool Equals(object? obj) => obj is NegotiatedFormat other && Equals(other);

    public override int GetHashCode() => HashCode.Combine(Format, FrameRate);

    public static bool operator ==(NegotiatedFormat left, NegotiatedFormat right) => left.Equals(right);

    public static bool operator !=(NegotiatedFormat left, NegotiatedFormat right) => !left.Equals(right);
}

/// <summary>
/// Chooses a camera's format for a wanted size and frame rate, in this order: a size that covers the wanted one, the
/// smallest such (else the largest there is), of the wanted shape where sizes tie; a frame rate that reaches the
/// wanted one, else the highest; the pixel format cheapest to draw on the system.
/// </summary>
internal static class FormatNegotiation
{
    /// <summary>The size a preview asks for when the application asks for none.</summary>
    public static readonly PixelSize DefaultSize = new(1280, 720);

    /// <summary>The frame rate a preview asks for when the application asks for none.</summary>
    public const double DefaultFrameRate = 30;

    /// <summary>The format to open, or <see langword="null"/> when the camera has none the system can draw.</summary>
    /// <param name="formats">The camera's formats.</param>
    /// <param name="wantedSize">The size wanted; zero for <see cref="DefaultSize"/>.</param>
    /// <param name="wantedRate">The frame rate wanted; zero for <see cref="DefaultFrameRate"/>.</param>
    /// <param name="backend">What each pixel format costs.</param>
    public static NegotiatedFormat? Choose(ReadOnlySpan<CameraFormat> formats, PixelSize wantedSize, double wantedRate, ICameraBackend backend)
    {
        if (wantedSize.Width <= 0 || wantedSize.Height <= 0)
            wantedSize = DefaultSize;
        if (wantedRate <= 0)
            wantedRate = DefaultFrameRate;

        int best = -1;
        for (int i = 0; i < formats.Length; i++)
        {
            if (backend.PixelFormatCost(formats[i].PixelFormat) < 0 || formats[i].Width <= 0 || formats[i].Height <= 0)
                continue;
            if (best < 0 || Compare(formats[i], formats[best], wantedSize, wantedRate, backend) < 0)
                best = i;
        }

        if (best < 0)
            return null;
        CameraFormat chosen = formats[best];
        double rate = Math.Clamp(wantedRate, chosen.MinFrameRate, chosen.MaxFrameRate);
        return new NegotiatedFormat(chosen, rate);
    }

    /// <summary>Negative when <paramref name="a"/> is the better choice.</summary>
    private static int Compare(in CameraFormat a, in CameraFormat b, PixelSize wanted, double wantedRate, ICameraBackend backend)
    {
        bool coversA = a.Width >= wanted.Width && a.Height >= wanted.Height;
        bool coversB = b.Width >= wanted.Width && b.Height >= wanted.Height;
        if (coversA != coversB)
            return coversA ? -1 : 1;

        long areaA = (long)a.Width * a.Height, areaB = (long)b.Width * b.Height;
        if (areaA != areaB)
            return coversA ? areaA.CompareTo(areaB) : areaB.CompareTo(areaA); // The smallest that covers, else the largest.

        double shape = (double)wanted.Width / wanted.Height;
        double offA = Math.Abs(((double)a.Width / a.Height) - shape), offB = Math.Abs(((double)b.Width / b.Height) - shape);
        if (offA != offB)
            return offA.CompareTo(offB);

        bool reachesA = a.MaxFrameRate >= wantedRate - 0.5, reachesB = b.MaxFrameRate >= wantedRate - 0.5;
        if (reachesA != reachesB)
            return reachesA ? -1 : 1;
        if (!reachesA && a.MaxFrameRate != b.MaxFrameRate)
            return b.MaxFrameRate.CompareTo(a.MaxFrameRate);

        return backend.PixelFormatCost(a.PixelFormat).CompareTo(backend.PixelFormatCost(b.PixelFormat));
    }
}
