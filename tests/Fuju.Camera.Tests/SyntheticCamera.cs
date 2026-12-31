using System.Runtime.InteropServices;
using Fuju.Graphics;
using Fuju.Platform;
using Fuju.Testing;

namespace Fuju.Camera.Tests;

/// <summary>
/// A camera system made up by the test: cameras it plugs and unplugs, a permission it answers, and streams whose frames
/// it pushes by hand, a generated pattern of four colour bars (red, green, blue, white) from left to right. Nothing runs
/// on a thread of its own and nothing depends on time.
/// </summary>
internal sealed class SyntheticCamera : ICameraBackend
{
    public static readonly Color[] Bars = [Color.Hex(0xFF0000), Color.Hex(0x00FF00), Color.Hex(0x0000FF), Color.Hex(0xFFFFFF)];

    private readonly List<CameraDevice> _devices = [];
    private Action? _changed;

    public List<SyntheticStream> Streams { get; } = [];

    public SyntheticStream? Open => Streams.Count > 0 && !Streams[^1].IsDisposed ? Streams[^1] : null;

    public static CameraDevice Device(string id, CameraPosition position = CameraPosition.Front, int rotation = 0, params CameraFormat[] formats) =>
        new(id, "Camera " + id, position, rotation, formats.Length > 0 ? formats : [Nv12(64, 48, 30)]);

    public static CameraFormat Nv12(int width, int height, double rate) => new(width, height, 1, rate, CameraPixelFormat.Nv12);

    public static CameraFormat Format(int width, int height, double rate, CameraPixelFormat pixels) => new(width, height, 1, rate, pixels);

    public void Plug(CameraDevice device)
    {
        _devices.Add(device);
        _changed?.Invoke();
    }

    public void Unplug(CameraDevice device)
    {
        _devices.Remove(device);
        _changed?.Invoke();
    }

    /// <summary>
    /// The camera system's own code for the permission. The test platform answers by name before it is reached, unless
    /// <see cref="TestOptions.AnswersPermissionsByName"/> is off.
    /// </summary>
    public PermissionSource? PermissionSource { get; init; }

    /// <summary>The camera system reports, as a real one does from a thread of its own, that something changed.</summary>
    public void Report() => _changed?.Invoke();


    void ICameraBackend.Watch(Action changed) => _changed = changed;

    CameraDevice[] ICameraBackend.ListDevices() => [.. _devices];

    int ICameraBackend.PixelFormatCost(CameraPixelFormat format) => format switch
    {
        CameraPixelFormat.Nv12 => 0,
        CameraPixelFormat.Bgra => 1,
        CameraPixelFormat.Yuy2 => 2,
        _ => -1,
    };

    IDisposable ICameraBackend.Open(CameraDevice device, CameraFormat format, double frameRate, FrameMailbox mailbox, ICameraStreamListener listener)
    {
        var stream = new SyntheticStream(device, format, frameRate, mailbox, listener);
        Streams.Add(stream);
        return stream;
    }
}

/// <summary>A camera system's own permission, as the backends of macOS, Linux and the web have it, which the test answers.</summary>
internal sealed class SyntheticPermission : ICameraPermission
{
    private TaskCompletionSource<PermissionStatus>? _question;

    public PermissionStatus Status { get; set; }

    /// <summary>How often the user was asked.</summary>
    public int Questions { get; private set; }

    public PermissionStatus Query() => Status;

    public Task<PermissionStatus> RequestAsync()
    {
        Questions++;
        _question = new TaskCompletionSource<PermissionStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        return _question.Task;
    }

    public void Answer(PermissionStatus status)
    {
        Status = status;
        _question!.SetResult(status);
    }

    /// <summary>The system's question ends without an answer, by an error.</summary>
    public void Fail() => _question!.SetException(new InvalidOperationException("The question could not be shown."));
}

/// <summary>A synthetic camera's open stream: its frames are pushed by the test.</summary>
internal sealed class SyntheticStream : IDisposable, ICameraFrameOwner
{
    private const int Pool = 3;

    private readonly FrameMailbox _mailbox;
    private readonly ICameraStreamListener _listener;
    private readonly CameraFrame[] _frames = new CameraFrame[Pool];
    private readonly bool[] _inUse = new bool[Pool];
    private readonly byte[][] _planes = new byte[Pool][]; // Pinned: frames carry their addresses.
    private readonly byte[][] _solid = new byte[Pool][]; // Pinned: the pixels of PushSolid, room for packed 4:2:2.
    private readonly int _width;
    private readonly int _height;

    public SyntheticStream(CameraDevice device, CameraFormat format, double frameRate, FrameMailbox mailbox, ICameraStreamListener listener)
    {
        Device = device;
        Format = format;
        FrameRate = frameRate;
        _mailbox = mailbox;
        _listener = listener;
        _width = format.Width;
        _height = format.Height;
        int lumaBytes = _width * _height, chromaBytes = ((_width + 1) / 2) * 2 * ((_height + 1) / 2);
        for (int i = 0; i < Pool; i++)
        {
            _frames[i] = new CameraFrame(this);
            _planes[i] = GC.AllocateArray<byte>(lumaBytes + chromaBytes, pinned: true);
            _solid[i] = GC.AllocateArray<byte>(Math.Max(lumaBytes + chromaBytes, ((_width + 1) / 2) * 4 * _height), pinned: true);
            Fill(_planes[i].AsSpan(0, lumaBytes), _planes[i].AsSpan(lumaBytes));
        }
    }

    public CameraDevice Device { get; }

    public CameraFormat Format { get; }

    public double FrameRate { get; }

    public bool IsDisposed { get; private set; }

    /// <summary>Frames published and not yet given back.</summary>
    public int Outstanding { get; private set; }

    public int Released { get; private set; }

    /// <summary>The sync fence a released frame came back with, if any.</summary>
    public int LastFence { get; private set; } = -1;

    /// <summary>Publishes the pattern as NV12 planes, rotated and mirrored as given.</summary>
    public void PushNv12(int rotation = 0, bool mirrored = false)
    {
        CameraFrame frame = Next();
        int i = Array.IndexOf(_frames, frame);
        frame.Width = _width;
        frame.Height = _height;
        frame.Memory = CameraFrameMemory.Nv12;
        frame.Plane0 = Marshal.UnsafeAddrOfPinnedArrayElement(_planes[i], 0);
        frame.Stride0 = _width;
        frame.Plane1 = Marshal.UnsafeAddrOfPinnedArrayElement(_planes[i], _width * _height);
        frame.Stride1 = ((_width + 1) / 2) * 2;
        frame.Colorimetry = new VideoColorimetry(VideoColorMatrix.Bt709, VideoColorRange.Full);
        frame.Rotation = rotation;
        frame.Mirrored = mirrored;
        _mailbox.Publish(frame);
    }

    /// <summary>
    /// Publishes a frame of one colour, as the samples (Y', Cb, Cr) say, in NV12 or packed YUY2 with the colorimetry
    /// given: the pixels a camera's driver writes, for the preview to convert.
    /// </summary>
    public void PushSolid(CameraFrameMemory memory, byte luma, byte cb, byte cr, VideoColorimetry colorimetry)
    {
        CameraFrame frame = Next();
        int i = Array.IndexOf(_frames, frame);
        byte[] bytes = _solid[i];
        frame.Width = _width;
        frame.Height = _height;
        frame.Memory = memory;
        frame.Colorimetry = colorimetry;
        frame.Plane0 = Marshal.UnsafeAddrOfPinnedArrayElement(bytes, 0);
        if (memory == CameraFrameMemory.Yuy2)
        {
            int pairs = (_width + 1) / 2;
            for (int y = 0; y < _height; y++)
            {
                for (int p = 0; p < pairs; p++)
                {
                    int at = (y * pairs * 4) + (p * 4);
                    bytes[at] = luma;
                    bytes[at + 1] = cb;
                    bytes[at + 2] = luma;
                    bytes[at + 3] = cr;
                }
            }

            frame.Stride0 = pairs * 4;
        }
        else
        {
            int lumaBytes = _width * _height, chromaStride = ((_width + 1) / 2) * 2;
            bytes.AsSpan(0, lumaBytes).Fill(luma);
            for (int c = lumaBytes; c < lumaBytes + (chromaStride * ((_height + 1) / 2)); c += 2)
            {
                bytes[c] = cb;
                bytes[c + 1] = cr;
            }

            frame.Stride0 = _width;
            frame.Plane1 = Marshal.UnsafeAddrOfPinnedArrayElement(bytes, lumaBytes);
            frame.Stride1 = chromaStride;
        }

        _mailbox.Publish(frame);
    }

    /// <summary>Publishes a GPU surface the test renderer imports (<see cref="ExternalTextureKind.SoftwarePixels"/>), with no CPU memory.</summary>
    public void PushSurface(nint handle)
    {
        CameraFrame frame = Next();
        frame.Width = _width;
        frame.Height = _height;
        frame.SurfaceKind = ExternalTextureKind.SoftwarePixels;
        frame.Surface = handle;
        _mailbox.Publish(frame);
    }

    /// <summary>The camera reports that it stopped.</summary>
    public void Fail(CameraFailure failure) => _listener.OnFailed(failure);

    public void Dispose()
    {
        IsDisposed = true;
        _mailbox.Close();
    }

    void ICameraFrameOwner.Release(CameraFrame frame)
    {
        int i = Array.IndexOf(_frames, frame);
        _inUse[i] = false;
        Outstanding--;
        Released++;
        LastFence = frame.ReleaseFence;
    }

    bool ICameraFrameOwner.TryReadRgba(CameraFrame frame, Span<byte> rgba) => false;

    private CameraFrame Next()
    {
        for (int i = 0; i < Pool; i++)
        {
            if (_inUse[i])
                continue;
            _inUse[i] = true;
            Outstanding++;
            _frames[i].Reset();
            return _frames[i];
        }

        throw new InvalidOperationException("Every frame of the pool is held.");
    }

    /// <summary>Four vertical bars in NV12, BT.709 full range.</summary>
    private void Fill(Span<byte> luma, Span<byte> chroma)
    {
        int bar = _width / SyntheticCamera.Bars.Length;
        for (int y = 0; y < _height; y++)
        {
            for (int x = 0; x < _width; x++)
            {
                (byte l, byte cb, byte cr) = ToYCbCr(SyntheticCamera.Bars[Math.Min(x / bar, SyntheticCamera.Bars.Length - 1)]);
                luma[(y * _width) + x] = l;
                if ((y & 1) == 0 && (x & 1) == 0)
                {
                    int c = ((y / 2) * (((_width + 1) / 2) * 2)) + x;
                    chroma[c] = cb;
                    chroma[c + 1] = cr;
                }
            }
        }
    }

    private static (byte, byte, byte) ToYCbCr(Color color)
    {
        float y = (0.2126f * color.R) + (0.7152f * color.G) + (0.0722f * color.B);
        float cb = ((color.B - y) / 1.8556f) + 0.5f;
        float cr = ((color.R - y) / 1.5748f) + 0.5f;
        return (ToByte(y), ToByte(cb), ToByte(cr));
    }

    private static byte ToByte(float v) => (byte)Math.Clamp((int)MathF.Round(v * 255f), 0, 255);
}

/// <summary>What the camera tests do with the user's answer on the test platform.</summary>
internal static class PermissionAnswers
{
    /// <summary>
    /// The user allows the camera: answers the question the preview asked when it was mounted, and runs on. The test
    /// platform starts every permission not determined, so a preview asks as soon as it is shown.
    /// </summary>
    public static UITest Granted(this UITest ui) => ui.Platform.PendingPermissionRequests > 0 ? ui.Answer(PermissionStatus.Granted) : ui;

    /// <summary>The user answers the question that waits; the next run until idle delivers it and the request completes.</summary>
    public static UITest Answer(this UITest ui, PermissionStatus status)
    {
        ui.Platform.AnswerPermissionRequest("camera", status);
        ui.RunUntilIdle();
        return ui;
    }
}
