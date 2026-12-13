namespace Fuju.Camera;

/// <summary>
/// Puts a capture's frames into a window's textures and draws the newest, on the UI thread. Each frame takes the
/// cheapest way the window draws: its GPU surface as an external texture (an IOSurface, a D3D11 shared texture, a
/// browser video), an Android hardware buffer or NV12 planes as a video texture, and otherwise its pixels converted to
/// RGBA in a bitmap (a window that paints into a sink, a test window). A frame whose surface is shown is held until
/// two newer frames have been shown, so that the capture does not write into a surface the GPU may still read;
/// any other frame is given back as soon as it is copied.
/// </summary>
internal sealed class FramePresenter
{
    private const int MaxSurfaces = 8;

    private enum Sink : byte
    {
        None,
        Surface,
        Video,
        Bitmap,
    }

    private struct SurfaceEntry
    {
        public nint Handle;
        public ExternalTexture? Texture;
        public long LastUsed;
    }

    private readonly SurfaceEntry[] _surfaces = new SurfaceEntry[MaxSurfaces];
    private Sink _sink;
    private ExternalTexture? _surface;
    private VideoTexture? _video;
    private Bitmap? _bitmap;
    private byte[]? _rgba;
    private CameraFrame? _held;
    private CameraFrame? _heldBefore;
    private long _clock;
    private int _width;
    private int _height;

    /// <summary>Whether a frame is shown.</summary>
    public bool HasFrame => _sink != Sink.None;

    /// <summary>The size of the frame shown, as captured.</summary>
    public PixelSize FrameSize => new(_width, _height);

    /// <summary>How many degrees clockwise the frame shown is turned from upright.</summary>
    public int Rotation { get; private set; }

    /// <summary>Whether the frame shown is to be mirrored, as a front camera's preview is.</summary>
    public bool Mirrored { get; private set; }

    /// <summary>
    /// Shows a frame, and takes ownership of it. Whether the window must paint the node again (another texture, another
    /// size); a new frame in the same texture is drawn again without it. <see langword="false"/> with
    /// <paramref name="drawn"/> unset when the window can draw the frame in no way.
    /// </summary>
    public bool Present(CameraFrame frame, AppWindow window, out bool drawn)
    {
        Sink before = _sink;
        int width = _width, height = _height;
        object? texture = Shown;
        drawn = true;
        try
        {
            if (frame.SurfaceKind != ExternalTextureKind.None && frame.Surface != 0 && window.SupportsExternalTexture(frame.SurfaceKind))
            {
                ShowSurface(frame, window);
                frame = null!; // Held.
            }
            else if (frame.HardwareBuffer != 0 && window.SupportsVideoHardwareBuffers)
            {
                EnsureVideo(window, frame.Width, frame.Height);
                frame.ReleaseFence = _video!.Update(frame.HardwareBuffer, new PixelRect(0, 0, frame.Width, frame.Height), frame.Colorimetry);
                SetSink(Sink.Video, frame);
            }
            else if (frame.Memory == CameraFrameMemory.Nv12 && window.SupportsVideoTexture)
            {
                EnsureVideo(window, frame.Width, frame.Height);
                _video!.Update(frame.LumaSpan, frame.Stride0, frame.ChromaSpan, frame.Stride1, frame.Colorimetry);
                SetSink(Sink.Video, frame);
            }
            else if (EnsureRgba(frame.Width, frame.Height) is { } rgba && PixelConversion.TryRead(frame, rgba))
            {
                if (_bitmap is { } bitmap && bitmap.Width == frame.Width && bitmap.Height == frame.Height)
                {
                    bitmap.Update(rgba);
                }
                else
                {
                    _bitmap?.Dispose();
                    _bitmap = new Bitmap(frame.Width, frame.Height, rgba);
                }

                SetSink(Sink.Bitmap, frame);
            }
            else
            {
                drawn = false;
            }
        }
        finally
        {
            frame?.Release();
        }

        return before != _sink || width != _width || height != _height || !ReferenceEquals(texture, Shown);
    }

    /// <summary>Reads a frame into a new opaque bitmap, for a still; on the UI thread, before the frame is presented.</summary>
    public static Bitmap? ReadStill(CameraFrame frame)
    {
        byte[] rgba = new byte[frame.Width * frame.Height * 4];
        return PixelConversion.TryRead(frame, rgba) ? new Bitmap(frame.Width, frame.Height, rgba) : null;
    }

    /// <summary>
    /// Draws the frame shown into an area, fitted or filling it. The frame is drawn as captured: its
    /// <see cref="Rotation"/> and <see cref="Mirrored"/> are applied here once the renderer takes rotations and
    /// mirroring.
    /// </summary>
    public void Paint(PaintContext context, Rect area, CameraFit fit)
    {
        if (_sink == Sink.None || _width <= 0 || _height <= 0)
            return;
        Rect placed = Place(new Size(_width, _height), area, fit);
        bool clipped = fit == CameraFit.Fill && context.PushClip(area, default);
        switch (_sink)
        {
            case Sink.Surface:
                context.DrawExternalTexture(_surface!, placed);
                break;
            case Sink.Video:
                context.DrawVideoTexture(_video!, placed);
                break;
            case Sink.Bitmap:
                context.DrawImage(_bitmap!, placed);
                break;
        }

        if (clipped)
            context.PopClip();
    }

    /// <summary>Where a frame of a size goes in an area: centred, as large as fits or as small as covers.</summary>
    public static Rect Place(Size frame, Rect area, CameraFit fit)
    {
        if (frame.Width <= 0 || frame.Height <= 0 || area.Width <= 0 || area.Height <= 0)
            return area;
        float sx = area.Width / frame.Width, sy = area.Height / frame.Height;
        float scale = fit == CameraFit.Fill ? MathF.Max(sx, sy) : MathF.Min(sx, sy);
        float width = frame.Width * scale, height = frame.Height * scale;
        return new Rect(area.X + ((area.Width - width) / 2), area.Y + ((area.Height - height) / 2), width, height);
    }

    /// <summary>Gives back every frame and releases every texture: the capture stopped or the node left the window.</summary>
    public void Clear()
    {
        _heldBefore?.Release();
        _held?.Release();
        _heldBefore = _held = null;
        for (int i = 0; i < _surfaces.Length; i++)
        {
            _surfaces[i].Texture?.Dispose();
            _surfaces[i] = default;
        }

        _surface = null;
        _video?.Dispose();
        _video = null;
        _bitmap?.Dispose();
        _bitmap = null;
        _rgba = null;
        _sink = Sink.None;
        _width = _height = 0;
    }

    private object? Shown => _sink switch
    {
        Sink.Surface => _surface,
        Sink.Video => _video,
        Sink.Bitmap => _bitmap,
        _ => null,
    };

    private void ShowSurface(CameraFrame frame, AppWindow window)
    {
        var descriptor = new ExternalTextureDescriptor(frame.SurfaceKind, frame.Surface, frame.Width, frame.Height, frame.SurfaceFormat);
        _clock++;
        int at = -1, oldest = 0;
        for (int i = 0; i < _surfaces.Length; i++)
        {
            if (_surfaces[i].Handle == frame.Surface && _surfaces[i].Texture is { IsReset: false, IsDisposed: false })
            {
                at = i;
                break;
            }

            if (_surfaces[i].LastUsed < _surfaces[oldest].LastUsed)
                oldest = i;
        }

        if (at >= 0)
        {
            ExternalTexture texture = _surfaces[at].Texture!;
            if (texture.Descriptor == descriptor)
                texture.NotifyUpdated(); // The same surface, written again in place.
            else
                texture.Replace(descriptor);
        }
        else
        {
            at = oldest;
            _surfaces[at].Texture?.Dispose();
            _surfaces[at].Handle = frame.Surface;
            _surfaces[at].Texture = window.CreateExternalTexture(descriptor);
        }

        _surfaces[at].LastUsed = _clock;
        _surface = _surfaces[at].Texture;
        DisposeOthers(Sink.Surface);
        _sink = Sink.Surface;
        Take(frame);
        _heldBefore?.Release();
        _heldBefore = _held;
        _held = frame;
    }

    private void SetSink(Sink sink, CameraFrame frame)
    {
        DisposeOthers(sink);
        _sink = sink;
        Take(frame);
        // A copied frame needs no holding, nor do the surfaces held before it: the window draws the copy now.
        _heldBefore?.Release();
        _held?.Release();
        _heldBefore = _held = null;
    }

    private void Take(CameraFrame frame)
    {
        _width = frame.Width;
        _height = frame.Height;
        Rotation = frame.Rotation;
        Mirrored = frame.Mirrored;
    }

    private void DisposeOthers(Sink keep)
    {
        if (keep != Sink.Surface && _surface is not null)
        {
            for (int i = 0; i < _surfaces.Length; i++)
            {
                _surfaces[i].Texture?.Dispose();
                _surfaces[i] = default;
            }

            _surface = null;
        }

        if (keep != Sink.Video && _video is not null)
        {
            _video.Dispose();
            _video = null;
        }

        if (keep != Sink.Bitmap && _bitmap is not null)
        {
            _bitmap.Dispose();
            _bitmap = null;
            _rgba = null;
        }
    }

    private void EnsureVideo(AppWindow window, int width, int height)
    {
        if (_video is { IsReset: false, IsDisposed: false } video && video.Width == width && video.Height == height)
            return;
        _video?.Dispose();
        _video = window.CreateVideoTexture(width, height);
    }

    private byte[]? EnsureRgba(int width, int height)
    {
        if (width <= 0 || height <= 0)
            return null;
        int length = width * height * 4;
        if (_rgba is null || _rgba.Length != length)
            _rgba = new byte[length];
        return _rgba;
    }
}
