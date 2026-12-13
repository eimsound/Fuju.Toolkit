using System.Runtime.InteropServices;

namespace Fuju.Camera;

/// <summary>
/// A camera that <see cref="Cameras.Simulate"/> puts in place of the system's: it shows a still test picture (four
/// vertical bars, red, green, blue and white, with a black square in the top-left corner that shows how the picture is
/// turned), without hardware, a permission prompt or a clock. For tests, demonstrations and screenshots.
/// </summary>
public sealed class SimulatedCamera
{
    /// <summary>Creates a simulated camera.</summary>
    /// <param name="name">The name the list shows.</param>
    /// <param name="position">Where it faces; a front camera's picture is mirrored, as a real one's is.</param>
    /// <param name="rotation">How many degrees clockwise its pictures are to be turned to be upright, as <see cref="CameraDevice.Rotation"/>.</param>
    /// <param name="width">The width of its pictures, in pixels.</param>
    /// <param name="height">The height of its pictures, in pixels.</param>
    public SimulatedCamera(string name, CameraPosition position = CameraPosition.External, int rotation = 0, int width = 640, int height = 480)
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentOutOfRangeException.ThrowIfLessThan(width, 2);
        ArgumentOutOfRangeException.ThrowIfLessThan(height, 2);
        Name = name;
        Position = position;
        Rotation = rotation;
        Width = width & ~1;
        Height = height & ~1;
    }

    /// <summary>The name the list shows.</summary>
    public string Name { get; }

    /// <summary>Where it faces.</summary>
    public CameraPosition Position { get; }

    /// <summary>How many degrees clockwise its pictures are to be turned to be upright.</summary>
    public int Rotation { get; }

    /// <summary>The width of its pictures, in pixels (even).</summary>
    public int Width { get; }

    /// <summary>The height of its pictures, in pixels (even).</summary>
    public int Height { get; }
}

/// <summary>
/// The backend of <see cref="Cameras.Simulate"/>: simulated cameras whose stream publishes one NV12 frame when it opens.
/// The window copies it, so the picture stays shown; nothing runs afterwards.
/// </summary>
internal sealed class SimulatedBackend : ICameraBackend
{
    private readonly SimulatedCamera[] _cameras;
    private readonly CameraDevice[] _devices;
    private CameraPermission _permission;

    public SimulatedBackend(SimulatedCamera[] cameras, CameraPermission permission)
    {
        _cameras = cameras;
        _permission = permission;
        _devices = new CameraDevice[cameras.Length];
        for (int i = 0; i < cameras.Length; i++)
        {
            SimulatedCamera camera = cameras[i];
            _devices[i] = new CameraDevice("simulated:" + i.ToString(System.Globalization.CultureInfo.InvariantCulture), camera.Name,
                camera.Position, camera.Rotation, [new CameraFormat(camera.Width, camera.Height, 30, 30, CameraPixelFormat.Nv12)]);
        }
    }

    public CameraPermission Permission => _permission;

    /// <summary>Not determined yet: granted, as a user who allows the camera answers.</summary>
    public Task<CameraPermission> RequestPermissionAsync()
    {
        if (_permission == CameraPermission.NotDetermined)
            _permission = CameraPermission.Granted;
        return Task.FromResult(_permission);
    }

    public void Watch(Action changed)
    {
    }

    public CameraDevice[] ListDevices() => _devices;

    public int PixelFormatCost(CameraPixelFormat format) => format == CameraPixelFormat.Nv12 ? 0 : -1;

    public IDisposable Open(CameraDevice device, CameraFormat format, double frameRate, FrameMailbox mailbox, ICameraStreamListener listener)
    {
        int index = Array.IndexOf(_devices, device);
        SimulatedCamera camera = _cameras[index < 0 ? 0 : index];
        return new SimulatedStream(camera, mailbox);
    }
}

/// <summary>
/// One simulated camera open: its picture, published again each time the preview gives it back, so that it streams at
/// the display's rate as a camera would and a still finds a next frame.
/// </summary>
internal sealed class SimulatedStream : IDisposable, ICameraFrameOwner
{
    // Ours: the bars of the test picture, in order from the left.
    private static readonly (byte R, byte G, byte B)[] s_bars = [(255, 0, 0), (0, 255, 0), (0, 0, 255), (255, 255, 255)];

    private readonly FrameMailbox _mailbox;
    private readonly byte[] _planes;
    private int _disposed;

    public SimulatedStream(SimulatedCamera camera, FrameMailbox mailbox)
    {
        _mailbox = mailbox;
        int width = camera.Width, height = camera.Height;
        _planes = GC.AllocateArray<byte>((width * height) + (width * height / 2), pinned: true);
        Draw(width, height, _planes);

        var frame = new CameraFrame(this)
        {
            Width = width,
            Height = height,
            Memory = CameraFrameMemory.Nv12,
            Plane0 = Marshal.UnsafeAddrOfPinnedArrayElement(_planes, 0),
            Stride0 = width,
            Plane1 = Marshal.UnsafeAddrOfPinnedArrayElement(_planes, width * height),
            Stride1 = width,
            Colorimetry = new VideoColorimetry(VideoColorMatrix.Bt709, VideoColorRange.Full),
            Rotation = camera.Rotation,
            Mirrored = camera.Position == CameraPosition.Front,
        };
        mailbox.Publish(frame);
    }

    public void Dispose()
    {
        Volatile.Write(ref _disposed, 1);
        _mailbox.Close();
    }

    // The picture never changes, so the frame given back is the next one.
    void ICameraFrameOwner.Release(CameraFrame frame)
    {
        if (Volatile.Read(ref _disposed) == 0 && !_mailbox.IsClosed)
            _mailbox.Publish(frame);
    }

    bool ICameraFrameOwner.TryReadRgba(CameraFrame frame, Span<byte> rgba) => false;

    /// <summary>The test picture in NV12, BT.709 full range: the bars, and the black square in the top-left corner.</summary>
    private static void Draw(int width, int height, Span<byte> planes)
    {
        Span<byte> luma = planes[..(width * height)];
        Span<byte> chroma = planes[(width * height)..];
        int bar = Math.Max(1, width / s_bars.Length);
        int square = Math.Max(2, Math.Min(width, height) / 4) & ~1;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                (byte r, byte g, byte b) = x < square && y < square ? ((byte)0, (byte)0, (byte)0) : s_bars[Math.Min(x / bar, s_bars.Length - 1)];
                (byte l, byte cb, byte cr) = ToYCbCr(r, g, b);
                luma[(y * width) + x] = l;
                if ((y & 1) == 0 && (x & 1) == 0)
                {
                    int c = ((y / 2) * width) + x;
                    chroma[c] = cb;
                    chroma[c + 1] = cr;
                }
            }
        }
    }

    /// <summary>BT.709 full range (ITU-R BT.709-6, table 3: Kr 0.2126, Kb 0.0722).</summary>
    private static (byte, byte, byte) ToYCbCr(byte r, byte g, byte b)
    {
        float rf = r / 255f, gf = g / 255f, bf = b / 255f;
        float y = (0.2126f * rf) + (0.7152f * gf) + (0.0722f * bf);
        float cb = ((bf - y) / 1.8556f) + 0.5f;
        float cr = ((rf - y) / 1.5748f) + 0.5f;
        return (ToByte(y), ToByte(cb), ToByte(cr));
    }

    private static byte ToByte(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
}
