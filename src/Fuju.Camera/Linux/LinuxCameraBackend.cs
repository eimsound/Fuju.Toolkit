namespace Fuju.Camera.Linux;

/// <summary>
/// The cameras of Linux. In a sandbox (Flatpak, Snap) through the camera portal, which asks the user and hands over a
/// PipeWire remote; outside one through PipeWire directly when it lists cameras; otherwise through V4L2's
/// <c>/dev/video*</c> nodes. Frames reach the window as NV12 in CPU memory (PipeWire's or the driver's mapped
/// buffers), which it uploads into a video texture: one copy, to the GPU. YUY2 cameras are converted to NV12 first.
/// </summary>
internal sealed class LinuxCameraBackend : ICameraBackend, ICameraPermission
{
    private enum Mode
    {
        PipeWire,
        Portal,
        V4L2,
    }

    private readonly Mode _mode;
    private readonly Lock _lock = new();
    private PipeWireCameras? _pipewire;
    private Action? _changed;
    private PermissionStatus _portalPermission = PermissionStatus.NotDetermined;
    private Task<PermissionStatus>? _request;
    private bool _accessDenied;

    private LinuxCameraBackend(Mode mode, PipeWireCameras? pipewire)
    {
        _mode = mode;
        _pipewire = pipewire;
    }

    /// <summary>The backend, or <see langword="null"/> off Linux or without the C library.</summary>
    public static ICameraBackend? Create()
    {
        if (!OperatingSystem.IsLinux() || !Libc.IsAvailable)
            return null;

        if (CameraPortal.IsSandboxed && PW.IsAvailable && CameraPortal.IsAvailable())
            return new LinuxCameraBackend(Mode.Portal, null);

        if (!CameraPortal.IsSandboxed && PipeWireCameras.Connect(-1) is { } pipewire)
        {
            // PipeWire owns the cameras when its session manager lists them; a session without a camera monitor
            // leaves them to V4L2.
            if (pipewire.HasCameras || V4L2Devices.List(out _).Length == 0)
                return new LinuxCameraBackend(Mode.PipeWire, pipewire);
            pipewire.Dispose();
        }

        return new LinuxCameraBackend(Mode.V4L2, null);
    }

    private PermissionSource? _source;

    // The desktop has no settings page for the portal's answer: SettingsUri stays null.
    public PermissionSource? PermissionSource => _source ??= new CameraPermissionSource(this);

    public PermissionStatus Query() => _mode switch
    {
        Mode.Portal => _portalPermission,
        Mode.V4L2 => _accessDenied ? PermissionStatus.Denied : PermissionStatus.Granted,
        _ => PermissionStatus.Granted,
    };

    public Task<PermissionStatus> RequestAsync()
    {
        if (_mode != Mode.Portal || _portalPermission != PermissionStatus.NotDetermined)
            return Task.FromResult(Query());
        lock (_lock)
        {
            if (_request is not null)
                return _request;
            var answer = new TaskCompletionSource<PermissionStatus>(TaskCreationOptions.RunContinuationsAsynchronously);
            var thread = new Thread(() => AskPortal(answer)) { IsBackground = true, Name = "Camera portal" };
            thread.Start();
            return _request = answer.Task;
        }
    }

    /// <summary>On a thread of its own: asks the portal, and on access connects to the PipeWire remote it gives.</summary>
    private void AskPortal(TaskCompletionSource<PermissionStatus> answer)
    {
        PermissionStatus permission;
        try
        {
            int response = CameraPortal.RequestAccess(out int remote);
            // Request.xml: 0 granted, 1 refused by the user; 2, ended another way (the dialog closed with its window),
            // leaves the question unanswered: the preview waits for the permission, and RequestAsync asks again.
            permission = response switch
            {
                0 => PermissionStatus.Granted,
                2 => PermissionStatus.NotDetermined,
                _ => PermissionStatus.Denied,
            };
            if (remote >= 0)
            {
                PipeWireCameras? pipewire = PipeWireCameras.Connect(remote);
                Action? changed;
                lock (_lock)
                {
                    _pipewire = pipewire;
                    changed = _changed;
                }

                if (pipewire is not null && changed is not null)
                    pipewire.Changed = changed;
            }
        }
        catch (Exception)
        {
            permission = PermissionStatus.Denied;
        }

        _portalPermission = permission;
        lock (_lock)
            _request = null;
        answer.TrySetResult(permission);
        _changed?.Invoke();
    }

    public void Watch(Action changed)
    {
        lock (_lock)
            _changed = changed;
        if (_mode == Mode.V4L2)
            V4L2Devices.Watch(changed);
        else if (_pipewire is { } pipewire)
            pipewire.Changed = changed;
    }

    public CameraDevice[] ListDevices()
    {
        if (_mode == Mode.V4L2)
        {
            CameraDevice[] devices = V4L2Devices.List(out bool denied);
            _accessDenied = denied;
            return devices;
        }

        PipeWireCameras? pipewire;
        lock (_lock)
            pipewire = _pipewire;
        return pipewire?.ListDevices() ?? [];
    }

    /// <summary>NV12 goes to the video texture as it is; YUY2 takes a conversion first; MJPEG is not decoded.</summary>
    public int PixelFormatCost(CameraPixelFormat format) => format switch
    {
        CameraPixelFormat.Nv12 => 0,
        CameraPixelFormat.Yuy2 => 1,
        _ => -1,
    };

    public IDisposable Open(CameraDevice device, CameraFormat format, double frameRate, FrameMailbox mailbox, ICameraStreamListener listener)
    {
        if (device.Native is V4L2Node node)
            return new V4L2Stream(node, device, format, frameRate, mailbox, listener);
        PipeWireCameras? pipewire;
        lock (_lock)
            pipewire = _pipewire;
        if (device.Native is PipeWireNode pipewireNode && pipewire is not null)
            return pipewire.Open(pipewireNode, device, format, frameRate, mailbox, listener);
        listener.OnFailed(CameraFailure.Disconnected);
        return new Gone();
    }

    private sealed class Gone : IDisposable
    {
        public void Dispose()
        {
        }
    }
}
