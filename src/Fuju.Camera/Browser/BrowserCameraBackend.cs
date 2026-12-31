using System.Runtime.InteropServices;

namespace Fuju.Camera.Browser;

/// <summary>
/// The imports <c>js/fuju_camera.lib.js</c> implements, which Fuju's build links into the application (the project's
/// <c>FujuWebScriptLibrary</c> item).
/// </summary>
internal static unsafe class BrowserCamera
{
    public const string Library = "fuju_camera";

    /// <summary>The callback slots, in the order of the script's own.</summary>
    internal static class Callbacks
    {
        public const int Scratch = 0;
        public const int Changed = 1;
        public const int Permission = 2;
        public const int Frame = 3;
        public const int Failed = 4;
        public const int Count = 5;
    }

    // Bound directly: Fuju's build lists the module of a FujuWebScriptLibrary, which the check does not read.
#pragma warning disable FUJU0202
    [DllImport(Library)]
    public static extern void fuju_camera_init(void** callbacks, int count, char* scratch, int scratchChars);

    [DllImport(Library)]
    public static extern int fuju_camera_supported();

    [DllImport(Library)]
    public static extern int fuju_camera_permission();

    [DllImport(Library)]
    public static extern void fuju_camera_request();

    [DllImport(Library)]
    public static extern int fuju_camera_list();

    [DllImport(Library)]
    public static extern void fuju_camera_open(int id, char* deviceId, int deviceIdLength, int width, int height, double frameRate);

    [DllImport(Library)]
    public static extern void fuju_camera_close(int id);

    [DllImport(Library)]
    public static extern int fuju_camera_read(int id, byte* pixels, int width, int height);
#pragma warning restore FUJU0202
}

/// <summary>
/// The cameras of a browser through <c>getUserMedia</c>. The page's own thread runs everything. A camera plays into a
/// hidden video element registered with the web host's external image table, and each new video frame is drawn as an
/// external texture over that element: the browser copies the picture into the texture on the GPU, once a frame.
/// </summary>
internal sealed unsafe class BrowserCameraBackend : ICameraBackend, ICameraPermission
{
    private static BrowserCameraBackend? s_instance;
    private static char* s_scratch;
    private static int s_scratchChars;

    private readonly Dictionary<int, BrowserCaptureStream> _streams = [];
    private Action? _changed;
    private TaskCompletionSource<PermissionStatus>? _request;
    private int _nextStream = 1;

    private BrowserCameraBackend()
    {
    }

    /// <summary>The backend, or <see langword="null"/> outside a browser or where the page cannot reach cameras (not a secure context).</summary>
    public static BrowserCameraBackend? Create()
    {
        if (!OperatingSystem.IsBrowser())
            return null;
        if (s_instance is not null)
            return s_instance;
        if (BrowserCamera.fuju_camera_supported() == 0)
            return null;

        s_instance = new BrowserCameraBackend();
        s_scratchChars = 256;
        s_scratch = (char*)NativeMemory.Alloc((nuint)(s_scratchChars * sizeof(char)));
        void** callbacks = stackalloc void*[BrowserCamera.Callbacks.Count];
        callbacks[BrowserCamera.Callbacks.Scratch] = (delegate* unmanaged<int, nint>)&OnGrowScratch;
        callbacks[BrowserCamera.Callbacks.Changed] = (delegate* unmanaged<void>)&OnChanged;
        callbacks[BrowserCamera.Callbacks.Permission] = (delegate* unmanaged<int, void>)&OnPermission;
        callbacks[BrowserCamera.Callbacks.Frame] = (delegate* unmanaged<int, int, int, int, void>)&OnFrame;
        callbacks[BrowserCamera.Callbacks.Failed] = (delegate* unmanaged<int, int, void>)&OnFailed;
        BrowserCamera.fuju_camera_init(callbacks, BrowserCamera.Callbacks.Count, s_scratch, s_scratchChars);
        return s_instance;
    }

    private PermissionSource? _source;

    // The core reads the status through the Permissions API (WebPermission), but a browser asks only when getUserMedia
    // is used, which this source does: the platform's request is null.
    public PermissionSource? PermissionSource => _source ??= new CameraPermissionSource(this);

    // JS: 0 not determined, 1 granted, 2 denied.
    public PermissionStatus Query() => BrowserCamera.fuju_camera_permission() switch
    {
        1 => PermissionStatus.Granted,
        2 => PermissionStatus.Denied,
        _ => PermissionStatus.NotDetermined,
    };

    public Task<PermissionStatus> RequestAsync()
    {
        if (Query() != PermissionStatus.NotDetermined)
            return Task.FromResult(Query());
        if (_request is { } pending)
            return pending.Task;
        _request = new TaskCompletionSource<PermissionStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
        Task<PermissionStatus> task = _request.Task;
        BrowserCamera.fuju_camera_request();
        return task;
    }

    public void Watch(Action changed) => _changed = changed;

    public CameraDevice[] ListDevices()
    {
        int length = BrowserCamera.fuju_camera_list();
        if (length <= 0)
            return [];
        var text = new ReadOnlySpan<char>(s_scratch, length);
        var list = new List<CameraDevice>();
        Span<Range> fields = stackalloc Range[7];
        foreach (Range line in text.Split('\u001e'))
        {
            ReadOnlySpan<char> entry = text[line];
            if (entry.Split(fields, '\u001f') < 6)
                continue;
            string id = entry[fields[0]].ToString();
            string label = entry[fields[1]].ToString();
            CameraPosition position = Number(entry[fields[2]]) switch
            {
                1 => CameraPosition.Front,
                2 => CameraPosition.Back,
                _ => CameraPosition.Unknown,
            };
            int width = (int)Number(entry[fields[3]]);
            int height = (int)Number(entry[fields[4]]);
            double rate = Number(entry[fields[5]]);
            // Until the page has captured, browsers give an empty id and label: the entry is the default camera.
            string name = label.Length > 0 ? label : $"Camera {list.Count + 1}";
            list.Add(new CameraDevice(id, name, position, 0, Formats(width, height, rate)));
        }

        return [.. list];
    }

    private static double Number(ReadOnlySpan<char> text) =>
        double.TryParse(text, System.Globalization.NumberStyles.Float, System.Globalization.CultureInfo.InvariantCulture, out double value) ? value : 0;

    /// <summary>
    /// What a camera offers, as far as the browser says: the common sizes up to its largest, at frame rates up to its
    /// highest. Where it says nothing, 1280x720 and 640x480 at 30 frames a second. The browser chooses the nearest it
    /// can and the frames carry the size it chose.
    /// </summary>
    private static CameraFormat[] Formats(int maxWidth, int maxHeight, double maxRate)
    {
        double rate = maxRate > 0 ? maxRate : 30;
        var list = new List<CameraFormat>();
        if (maxWidth <= 0 || maxHeight <= 0)
        {
            list.Add(new CameraFormat(1280, 720, 1, rate));
            list.Add(new CameraFormat(640, 480, 1, rate));
            return [.. list];
        }

        list.Add(new CameraFormat(maxWidth, maxHeight, 1, rate));
        foreach ((int w, int h) in (ReadOnlySpan<(int, int)>)[(1920, 1080), (1280, 720), (640, 480)])
        {
            if (w <= maxWidth && h <= maxHeight && w * h < maxWidth * maxHeight)
                list.Add(new CameraFormat(w, h, 1, rate));
        }

        return [.. list];
    }

    /// <summary>The browser converts to what the page draws: every format costs the same.</summary>
    public int PixelFormatCost(CameraPixelFormat format) => 0;

    public IDisposable Open(CameraDevice device, CameraFormat format, double frameRate, FrameMailbox mailbox, ICameraStreamListener listener)
    {
        int id = _nextStream++;
        var stream = new BrowserCaptureStream(this, id, device.Position == CameraPosition.Front, mailbox, listener);
        _streams[id] = stream;
        fixed (char* deviceId = device.Id)
            BrowserCamera.fuju_camera_open(id, deviceId, device.Id.Length, format.Width, format.Height, frameRate);
        return stream;
    }

    internal void Closed(int id)
    {
        _streams.Remove(id);
        BrowserCamera.fuju_camera_close(id);
    }

    [UnmanagedCallersOnly]
    private static nint OnGrowScratch(int chars)
    {
        NativeMemory.Free(s_scratch);
        s_scratchChars = Math.Max(chars, s_scratchChars * 2);
        s_scratch = (char*)NativeMemory.Alloc((nuint)(s_scratchChars * sizeof(char)));
        return (nint)s_scratch;
    }

    [UnmanagedCallersOnly]
    private static void OnChanged()
    {
        try
        {
            s_instance?._changed?.Invoke();
        }
        catch (Exception)
        {
            // Nothing unwinds into the page's script.
        }
    }

    [UnmanagedCallersOnly]
    private static void OnPermission(int state)
    {
        if (s_instance is not { } backend)
            return;
        TaskCompletionSource<PermissionStatus>? request = backend._request;
        backend._request = null;
        request?.TrySetResult(state switch { 1 => PermissionStatus.Granted, 2 => PermissionStatus.Denied, _ => PermissionStatus.NotDetermined });
        try
        {
            backend._changed?.Invoke();
        }
        catch (Exception)
        {
            // As above.
        }
    }

    [UnmanagedCallersOnly]
    private static void OnFrame(int id, int handle, int width, int height)
    {
        if (s_instance is { } backend && backend._streams.TryGetValue(id, out BrowserCaptureStream? stream))
            stream.Deliver(handle, width, height);
    }

    [UnmanagedCallersOnly]
    private static void OnFailed(int id, int code)
    {
        if (s_instance is { } backend && backend._streams.TryGetValue(id, out BrowserCaptureStream? stream))
            stream.Fail((CameraFailure)code);
    }
}

/// <summary>
/// One camera playing in the page. Its frames all name the same video element; a frame is published for each new
/// picture, and the window copies the element's current picture when it draws.
/// </summary>
internal sealed unsafe class BrowserCaptureStream : IDisposable, ICameraFrameOwner
{
    private const int Pool = 3;

    private readonly BrowserCameraBackend _backend;
    private readonly int _id;
    private readonly bool _mirrored;
    private readonly FrameMailbox _mailbox;
    private readonly ICameraStreamListener _listener;
    private readonly CameraFrame[] _frames = new CameraFrame[Pool];
    private readonly bool[] _inUse = new bool[Pool];
    private bool _closed;
    private bool _failed;

    public BrowserCaptureStream(BrowserCameraBackend backend, int id, bool mirrored, FrameMailbox mailbox, ICameraStreamListener listener)
    {
        _backend = backend;
        _id = id;
        _mirrored = mirrored;
        _mailbox = mailbox;
        _listener = listener;
        for (int i = 0; i < Pool; i++)
            _frames[i] = new CameraFrame(this);
    }

    public void Deliver(int handle, int width, int height)
    {
        if (_closed)
            return;
        int slot = Array.IndexOf(_inUse, false);
        if (slot < 0)
            return; // Every frame is held by the window: this picture is dropped.
        _inUse[slot] = true;
        CameraFrame frame = _frames[slot];
        frame.Reset();
        frame.Width = width;
        frame.Height = height;
        frame.SurfaceKind = ExternalTextureKind.BrowserExternalImage;
        frame.Surface = handle;
        frame.SurfaceFormat = ExternalTexturePixelFormat.Rgba8Unorm;
        frame.Mirrored = _mirrored;
        frame.Token = _id;
        _mailbox.Publish(frame);
    }

    public void Fail(CameraFailure failure)
    {
        if (_closed || _failed)
            return;
        _failed = true;
        _listener.OnFailed(failure);
    }

    public void Dispose()
    {
        if (_closed)
            return;
        _closed = true;
        _mailbox.Close();
        _backend.Closed(_id);
    }

    void ICameraFrameOwner.Release(CameraFrame frame) => _inUse[Array.IndexOf(_frames, frame)] = false;

    bool ICameraFrameOwner.TryReadRgba(CameraFrame frame, Span<byte> rgba)
    {
        if (_closed || rgba.Length < frame.Width * frame.Height * 4)
            return false;
        fixed (byte* pixels = rgba)
            return BrowserCamera.fuju_camera_read(_id, pixels, frame.Width, frame.Height) != 0;
    }
}
