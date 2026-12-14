using System.Runtime.InteropServices;

namespace Fuju.Camera;

/// <summary>How a system delivers a format's pixels.</summary>
internal enum CameraPixelFormat : byte
{
    /// <summary>Not said: the system converts to what is asked for (AVFoundation, Media Foundation, the browser).</summary>
    Unknown = 0,

    /// <summary>8-bit Y' plane and interleaved Cb Cr plane at half size.</summary>
    Nv12 = 1,

    /// <summary>8-bit B, G, R, A.</summary>
    Bgra = 2,

    /// <summary>Packed 4:2:2, Y0 Cb Y1 Cr.</summary>
    Yuy2 = 3,

    /// <summary>Android's flexible YUV 4:2:0 (<c>YUV_420_888</c>), read plane by plane.</summary>
    Yuv420 = 4,

    /// <summary>Motion JPEG, which nothing here decodes.</summary>
    Mjpeg = 5,
}

/// <summary>The pixels of a frame the CPU can read, if the frame carries any.</summary>
internal enum CameraFrameMemory : byte
{
    /// <summary>None: only the GPU surface.</summary>
    None = 0,

    /// <summary><see cref="CameraFrame.Plane0"/> is Y', <see cref="CameraFrame.Plane1"/> interleaved Cb Cr.</summary>
    Nv12 = 1,

    /// <summary><see cref="CameraFrame.Plane0"/> is B, G, R, A.</summary>
    Bgra = 2,

    /// <summary><see cref="CameraFrame.Plane0"/> is Y0, Cb, Y1, Cr pairs.</summary>
    Yuy2 = 3,
}

/// <summary>
/// The owner of frames: the capture that made them, which takes them back when they are no longer shown.
/// </summary>
internal interface ICameraFrameOwner
{
    /// <summary>Takes a frame back. Called on any thread, once per frame published.</summary>
    void Release(CameraFrame frame);

    /// <summary>
    /// Reads a frame that has no CPU memory into opaque premultiplied RGBA, <c>Width * Height * 4</c> bytes; on the
    /// UI thread. Whether it could.
    /// </summary>
    bool TryReadRgba(CameraFrame frame, Span<byte> rgba);
}

/// <summary>
/// A frame on its way from a capture thread to the window, owned by the capture that made it, reused frame after
/// frame: published to a <see cref="FrameMailbox"/>, taken on the UI thread, and given back with <see cref="Release"/>.
/// It carries a GPU surface the window may draw as it is, CPU memory it may copy, or both.
/// </summary>
internal sealed class CameraFrame
{
    public CameraFrame(ICameraFrameOwner owner) => Owner = owner;

    /// <summary>The capture the frame belongs to.</summary>
    public ICameraFrameOwner Owner { get; }

    /// <summary>The frame's size, in pixels, as captured.</summary>
    public int Width;

    /// <summary>The frame's height, in pixels, as captured.</summary>
    public int Height;

    /// <summary>A surface the window draws without a copy: an IOSurface, a D3D11 shared handle, a browser image.</summary>
    public ExternalTextureKind SurfaceKind;

    /// <summary>The surface's handle, when <see cref="SurfaceKind"/> is not <see cref="ExternalTextureKind.None"/>.</summary>
    public nint Surface;

    /// <summary>The surface's pixel format.</summary>
    public ExternalTexturePixelFormat SurfaceFormat;

    /// <summary>How the window waits for the producer of <see cref="Surface"/> (a shared Direct3D 11 texture); none by default.</summary>
    public ExternalTextureSync SurfaceSync;

    /// <summary>An Android <c>AHardwareBuffer*</c> a video texture draws on the GPU; zero for none.</summary>
    public nint HardwareBuffer;

    /// <summary>The sync file descriptor the GPU signals when it has read <see cref="HardwareBuffer"/>, for the owner; -1 for none.</summary>
    public int ReleaseFence = -1;

    /// <summary>What CPU memory the frame carries.</summary>
    public CameraFrameMemory Memory;

    /// <summary>The first plane (Y', or B G R A).</summary>
    public nint Plane0;

    /// <summary>Bytes from one row of <see cref="Plane0"/> to the next.</summary>
    public int Stride0;

    /// <summary>The second plane (interleaved Cb Cr), for <see cref="CameraFrameMemory.Nv12"/>.</summary>
    public nint Plane1;

    /// <summary>Bytes from one row of <see cref="Plane1"/> to the next.</summary>
    public int Stride1;

    /// <summary>How the Y'CbCr samples map to RGB.</summary>
    public VideoColorimetry Colorimetry;

    /// <summary>How many degrees clockwise the frame is to be turned to be upright.</summary>
    public int Rotation;

    /// <summary>Whether the preview shows the frame mirrored, as a front camera's is.</summary>
    public bool Mirrored;

    /// <summary>What the owner keeps with the frame (a native buffer it gives back on release).</summary>
    public nint Token;

    /// <summary>A second value the owner keeps with the frame.</summary>
    public nint Token2;

    /// <summary>Gives the frame back to its owner.</summary>
    public void Release() => Owner.Release(this);

    /// <summary>The luma plane as a span: <see cref="Height"/> rows.</summary>
    public unsafe ReadOnlySpan<byte> LumaSpan =>
        new((void*)Plane0, checked(Stride0 * (Height - 1) + Width));

    /// <summary>The chroma plane as a span: half the rows, rounded up.</summary>
    public unsafe ReadOnlySpan<byte> ChromaSpan =>
        new((void*)Plane1, checked(Stride1 * (((Height + 1) / 2) - 1) + (((Width + 1) / 2) * 2)));

    /// <summary>The packed YUY2 rows as a span: pairs of pixels, four bytes a pair.</summary>
    public unsafe ReadOnlySpan<byte> PackedSpan =>
        new((void*)Plane0, checked(Stride0 * (Height - 1) + (((Width + 1) / 2) * 4)));

    /// <summary>The B G R A plane as a span.</summary>
    public unsafe ReadOnlySpan<byte> BgraSpan =>
        new((void*)Plane0, checked(Stride0 * (Height - 1) + (Width * 4)));

    /// <summary>Clears what one capture's frame said, before the owner fills it in again.</summary>
    public void Reset()
    {
        Width = Height = 0;
        SurfaceKind = ExternalTextureKind.None;
        Surface = 0;
        SurfaceFormat = ExternalTexturePixelFormat.Bgra8Unorm;
        SurfaceSync = default;
        HardwareBuffer = 0;
        ReleaseFence = -1;
        Memory = CameraFrameMemory.None;
        Plane0 = Plane1 = 0;
        Stride0 = Stride1 = 0;
        Rotation = 0;
        Mirrored = false;
        Token = Token2 = 0;
    }
}

/// <summary>
/// The newest frame of a capture, waiting for the UI thread: a capture thread publishes, the window's frame tick
/// takes. A frame published while another waits replaces it, and the one replaced goes back to its owner at once, so a
/// window that draws less often than the camera captures shows the newest frame and holds no more than one.
/// </summary>
internal sealed class FrameMailbox
{
    private CameraFrame? _pending;
    private int _closed;

    /// <summary>Publishes a frame from any thread. After <see cref="Close"/>, the frame goes straight back.</summary>
    public void Publish(CameraFrame frame)
    {
        if (Volatile.Read(ref _closed) != 0)
        {
            frame.Release();
            return;
        }

        Interlocked.Exchange(ref _pending, frame)?.Release();
        if (Volatile.Read(ref _closed) != 0)
            Interlocked.Exchange(ref _pending, null)?.Release(); // Closed meanwhile: what Close missed.
    }

    /// <summary>Takes the waiting frame, if any; on the UI thread.</summary>
    public CameraFrame? Take() => Interlocked.Exchange(ref _pending, null);

    /// <summary>Whether a frame waits.</summary>
    public bool HasFrame => Volatile.Read(ref _pending) is not null;

    /// <summary>Whether <see cref="Close"/> was called: frames published now go straight back.</summary>
    public bool IsClosed => Volatile.Read(ref _closed) != 0;

    /// <summary>Refuses frames from now on and gives back the one waiting.</summary>
    public void Close()
    {
        Volatile.Write(ref _closed, 1);
        Interlocked.Exchange(ref _pending, null)?.Release();
    }
}

/// <summary>Frames of a capture kept in native memory, for owners that copy into memory of their own.</summary>
internal static unsafe class NativeBuffer
{
    /// <summary>Allocates at least <paramref name="bytes"/>, or reuses <paramref name="buffer"/> if it is large enough.</summary>
    public static nint Ensure(nint buffer, ref nuint capacity, nuint bytes)
    {
        if (buffer != 0 && capacity >= bytes)
            return buffer;
        if (buffer != 0)
            NativeMemory.Free((void*)buffer);
        capacity = bytes;
        return (nint)NativeMemory.Alloc(bytes);
    }

    /// <summary>Frees a buffer from <see cref="Ensure"/>.</summary>
    public static void Free(ref nint buffer, ref nuint capacity)
    {
        if (buffer != 0)
            NativeMemory.Free((void*)buffer);
        buffer = 0;
        capacity = 0;
    }
}
