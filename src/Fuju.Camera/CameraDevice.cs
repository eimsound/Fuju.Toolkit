namespace Fuju.Camera;

/// <summary>Where a camera faces.</summary>
public enum CameraPosition : byte
{
    /// <summary>The system does not say.</summary>
    Unknown = 0,

    /// <summary>Towards the user: a phone's front camera, a laptop's built-in camera.</summary>
    Front = 1,

    /// <summary>Away from the user: a phone's main camera.</summary>
    Back = 2,

    /// <summary>A camera plugged in or connected: a USB webcam, a phone used as a webcam.</summary>
    External = 3,
}

/// <summary>A size and a range of frame rates a camera captures at.</summary>
public readonly struct CameraFormat : IEquatable<CameraFormat>
{
    /// <summary>Creates a format.</summary>
    /// <param name="width">The width of the frames, in pixels.</param>
    /// <param name="height">The height of the frames, in pixels.</param>
    /// <param name="minFrameRate">The lowest frame rate, in frames a second.</param>
    /// <param name="maxFrameRate">The highest frame rate, in frames a second.</param>
    public CameraFormat(int width, int height, double minFrameRate, double maxFrameRate)
        : this(width, height, minFrameRate, maxFrameRate, CameraPixelFormat.Unknown)
    {
    }

    internal CameraFormat(int width, int height, double minFrameRate, double maxFrameRate, CameraPixelFormat pixelFormat)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        Width = width;
        Height = height;
        MinFrameRate = Math.Min(minFrameRate, maxFrameRate);
        MaxFrameRate = Math.Max(minFrameRate, maxFrameRate);
        PixelFormat = pixelFormat;
    }

    /// <summary>The width of the frames, in pixels, as the sensor delivers them.</summary>
    public int Width { get; }

    /// <summary>The height of the frames, in pixels, as the sensor delivers them.</summary>
    public int Height { get; }

    /// <summary>The lowest frame rate, in frames a second.</summary>
    public double MinFrameRate { get; }

    /// <summary>The highest frame rate, in frames a second.</summary>
    public double MaxFrameRate { get; }

    /// <summary>How the system delivers the pixels; not part of equality.</summary>
    internal CameraPixelFormat PixelFormat { get; }

    /// <inheritdoc/>
    public bool Equals(CameraFormat other) =>
        Width == other.Width && Height == other.Height && MinFrameRate == other.MinFrameRate && MaxFrameRate == other.MaxFrameRate;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is CameraFormat other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Width, Height, MinFrameRate, MaxFrameRate);

    /// <summary>Whether two formats have the same size and frame rates.</summary>
    public static bool operator ==(CameraFormat left, CameraFormat right) => left.Equals(right);

    /// <summary>Whether two formats differ in size or frame rates.</summary>
    public static bool operator !=(CameraFormat left, CameraFormat right) => !left.Equals(right);
}

/// <summary>
/// A camera of the system, as <see cref="Cameras.Devices"/> lists it: what it is called, where it faces, and the
/// formats it captures in. Two instances are equal when they name the same camera, even from different lists.
/// </summary>
public sealed class CameraDevice : IEquatable<CameraDevice>
{
    private readonly CameraFormat[] _nativeFormats;

    internal CameraDevice(string id, string name, CameraPosition position, int rotation, CameraFormat[] nativeFormats, object? native = null)
    {
        Id = id;
        Name = name;
        Position = position;
        Rotation = rotation;
        _nativeFormats = nativeFormats;
        Formats = Distinct(nativeFormats);
        Native = native;
    }

    /// <summary>The system's identifier of the camera, the same for as long as it stays connected.</summary>
    public string Id { get; }

    /// <summary>The camera's name, as the system shows it.</summary>
    public string Name { get; }

    /// <summary>Where the camera faces.</summary>
    public CameraPosition Position { get; }

    /// <summary>
    /// How many degrees clockwise the camera's frames are to be turned to be upright while the device is held in its
    /// natural orientation, as Android's sensor orientation says it: 90 or 270 for most phone cameras, 0 for a webcam.
    /// The preview turns them.
    /// </summary>
    public int Rotation { get; }

    /// <summary>The sizes and frame rates the camera captures at, largest first.</summary>
    public IReadOnlyList<CameraFormat> Formats { get; }

    /// <summary>Every format with how the system delivers its pixels, which <see cref="Formats"/> merges.</summary>
    internal ReadOnlySpan<CameraFormat> NativeFormats => _nativeFormats;

    /// <summary>What the backend needs to open the camera again (a native handle, a node identifier).</summary>
    internal object? Native { get; }

    /// <inheritdoc/>
    public bool Equals(CameraDevice? other) => other is not null && string.Equals(Id, other.Id, StringComparison.Ordinal);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is CameraDevice other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => StringComparer.Ordinal.GetHashCode(Id);

    private static CameraFormat[] Distinct(CameraFormat[] formats)
    {
        var list = new List<CameraFormat>(formats.Length);
        foreach (CameraFormat format in formats)
        {
            int at = -1;
            for (int i = 0; i < list.Count; i++)
            {
                if (list[i].Width == format.Width && list[i].Height == format.Height)
                {
                    at = i;
                    break;
                }
            }

            if (at < 0)
            {
                list.Add(new CameraFormat(format.Width, format.Height, format.MinFrameRate, format.MaxFrameRate));
                continue;
            }

            CameraFormat known = list[at];
            list[at] = new CameraFormat(format.Width, format.Height,
                Math.Min(known.MinFrameRate, format.MinFrameRate), Math.Max(known.MaxFrameRate, format.MaxFrameRate));
        }

        CameraFormat[] result = list.ToArray();
        Array.Sort(result, static (a, b) =>
        {
            long areaA = (long)a.Width * a.Height, areaB = (long)b.Width * b.Height;
            return areaA != areaB ? areaB.CompareTo(areaA) : b.MaxFrameRate.CompareTo(a.MaxFrameRate);
        });
        return result;
    }
}
