using Fuju.Accessibility;

namespace Fuju.Camera;

/// <summary>
/// A live camera preview, made by <see cref="CameraUI.CameraPreview"/>: it opens a camera while it is in a window
/// that is shown, draws its frames, and closes it when the window is hidden or minimised, the application goes to the
/// background, or the node leaves the window. What it is doing is <see cref="Status"/>.
/// </summary>
/// <remarks>
/// <para>
/// The camera is <see cref="Device"/>, or the system's default while it is <see langword="null"/>; its format is the one
/// that best covers <see cref="Resolution"/> at <see cref="FrameRate"/>. The first time a preview starts while the user
/// has not answered, it asks for permission, as the system asks.
/// </para>
/// <para>
/// It fills the space it is given, 320 by 240 without any, in <see cref="CameraTokens.Background"/>, with the frame
/// fitted or filling it (<see cref="Fit"/>). Frames are drawn as the camera captures them: not turned upright and not
/// mirrored.
/// </para>
/// <para>
/// To assistive technology it is an image, exposed once the application names it (<c>.AccessibleName("Camera")</c>).
/// </para>
/// </remarks>
public sealed class CameraPreviewNode : Node
{
    private const float DefaultWidth = 320; // Ours: a 4:3 viewfinder when nothing gives a size.
    private const float DefaultHeight = 240; // Ours.

    private readonly PreviewState _state = new();
    private readonly FramePresenter _presenter = new();
    private readonly Func<long, bool> _tick;
    private AppWindow? _window;
    private Effect? _control;
    private IDisposable? _ticking;
    private IDisposable? _stream;
    private FrameMailbox? _mailbox;
    private StreamListener? _listener;
    private StreamKey _open;
    private StreamKey _failedKey;
    private int _failedChanges;
    private bool _askedPermission;
    private bool _hadCamera;
    private TaskCompletionSource<CameraStill?>? _still;

    internal CameraPreviewNode()
    {
        _tick = OnTick;
    }

    /// <summary>The camera asked for; <see langword="null"/>, the default, for the system's default camera.</summary>
    public CameraDevice? Device
    {
        get => _state.Device;
        set => _state.Device = value;
    }

    /// <summary>The size of frames asked for; empty, the default, for 1280 by 720. The camera's nearest format that covers it is used.</summary>
    public PixelSize Resolution
    {
        get => _state.Resolution;
        set => _state.Resolution = value;
    }

    /// <summary>The frames a second asked for; zero, the default, for 30.</summary>
    public double FrameRate
    {
        get => _state.FrameRate;
        set => _state.FrameRate = value;
    }

    /// <summary>How the frames fit the area; <see cref="CameraFit.Fit"/> by default.</summary>
    public CameraFit Fit
    {
        get => _state.Fit;
        set
        {
            if (_state.Fit == value)
                return;
            _state.Fit = value;
            InvalidatePaint();
        }
    }

    /// <summary>
    /// How many degrees clockwise the preview turns the picture beyond the camera's own <see cref="CameraDevice.Rotation"/>,
    /// in quarter turns: the turn of the screen from the device's natural orientation, for one. 0 by default.
    /// </summary>
    public int Rotation
    {
        get => _state.Rotation;
        set
        {
            if (_state.Rotation == value)
                return;
            _state.Rotation = value;
            InvalidatePaint();
        }
    }

    /// <summary>
    /// Whether the picture is shown mirrored: <see langword="null"/>, the default, mirrors a front camera's as a mirror
    /// would show the user, and no other.
    /// </summary>
    public bool? Mirror
    {
        get => _state.Mirror;
        set
        {
            if (_state.Mirror == value)
                return;
            _state.Mirror = value;
            InvalidatePaint();
        }
    }

    /// <summary>What the preview is doing; tracked.</summary>
    public CameraStatus Status => _state.Status;

    /// <summary>The camera open now, or <see langword="null"/>; tracked.</summary>
    public CameraDevice? ActiveDevice => _state.ActiveDevice;

    /// <summary>The format the camera captures in now, or <see langword="null"/>; tracked.</summary>
    public CameraFormat? ActiveFormat => _state.ActiveFormat;

    /// <summary>
    /// Takes the next frame the camera delivers as a bitmap, at the camera's resolution.
    /// </summary>
    /// <returns>The still, or <see langword="null"/> if the preview stops first or is not running.</returns>
    public Task<CameraStill?> CaptureStillAsync()
    {
        if (_state.Status is not (CameraStatus.Running or CameraStatus.Starting))
            return Task.FromResult<CameraStill?>(null);
        _still ??= new TaskCompletionSource<CameraStill?>(TaskCreationOptions.RunContinuationsAsynchronously);
        return _still.Task;
    }

    /// <inheritdoc/>
    protected override SemanticRole SemanticRoleHint => SemanticRole.Image;

    /// <inheritdoc/>
    protected override Size MeasureContent(LayoutPass pass, in Constraints constraints, in Edges padding) =>
        constraints.Constrain(new Size(
            constraints.HasBoundedWidth ? constraints.MaxWidth : DefaultWidth,
            constraints.HasBoundedHeight ? constraints.MaxHeight : DefaultHeight));

    /// <inheritdoc/>
    protected override void PaintContent(PaintContext context)
    {
        var area = new Rect(0, 0, Bounds.Width, Bounds.Height);
        context.FillRect(area, context.Theme.Get(CameraTokens.Background));
        _presenter.Paint(context, area, _state.Fit, _state.Rotation, _state.Mirror);
    }

    /// <inheritdoc/>
    protected override void OnMount()
    {
        base.OnMount();
        _window = WindowHost!.AppWindow;
        _askedPermission = false;
        _hadCamera = false;
        _control = Effect.Start(Reconcile);
    }

    /// <inheritdoc/>
    protected override void OnUnmount()
    {
        _control?.Dispose();
        _control = null;
        Close();
        _state.Status = CameraStatus.Idle;
        _window = null;
        base.OnUnmount();
    }

    /// <summary>Opens, keeps or closes the camera for the state now; runs again when anything it read changes.</summary>
    private void Reconcile()
    {
        AppWindow window = _window!;
        CameraRegistry registry = CameraRegistry.Instance;
        registry.UseWindow(window);
        // Seen by the user and not suspended by the system: otherwise the camera goes back, as AppWindow.IsOnScreen asks.
        bool shown = window.IsOnScreen && AppLifecycle.State != AppState.Suspended;
        if (registry.Backend is not { } backend)
        {
            Stop(CameraStatus.Unsupported);
            return;
        }

        SystemPermission permission = Cameras.Permission;
        PermissionStatus status = permission.Status;
        IReadOnlyList<CameraDevice> devices = registry.Devices;
        int changes = registry.Changes;
        CameraDevice? wanted = _state.Device;
        PixelSize resolution = _state.Resolution;
        double frameRate = _state.FrameRate;
        CameraStatus failure = _state.Failure;

        if (!shown)
        {
            Stop(CameraStatus.Paused);
            return;
        }

        if (status == PermissionStatus.NotDetermined)
        {
            Stop(CameraStatus.AwaitingPermission);
            if (!_askedPermission)
            {
                _askedPermission = true;
                _ = permission.RequestAsync();
            }

            return;
        }

        if (status is PermissionStatus.Denied or PermissionStatus.Restricted)
        {
            Stop(CameraStatus.PermissionDenied);
            return;
        }

        CameraDevice? device = Resolve(devices, wanted);
        if (device is null)
        {
            Stop(devices.Count == 0 && wanted is null && !_hadCamera ? CameraStatus.NoCamera : CameraStatus.Disconnected);
            return;
        }

        if (FormatNegotiation.Choose(device.NativeFormats, resolution, frameRate, backend) is not { } format)
        {
            Stop(CameraStatus.Unsupported);
            return;
        }

        var key = new StreamKey(device, format);
        if (failure != CameraStatus.Idle)
        {
            // A failed camera is opened again when the cameras change (it came back, another application let it go)
            // or the window is shown again (Stop forgot the failure), not in a loop.
            if (key == _failedKey && changes == _failedChanges)
            {
                Close();
                _state.Status = failure;
                return;
            }

            _state.Failure = CameraStatus.Idle;
        }

        if (_stream is not null && key == _open)
            return;

        Close();
        Open(backend, key);
    }

    private static CameraDevice? Resolve(IReadOnlyList<CameraDevice> devices, CameraDevice? wanted)
    {
        if (wanted is null)
            return devices.Count > 0 ? devices[0] : null;
        foreach (CameraDevice device in devices)
        {
            if (device.Equals(wanted))
                return device;
        }

        return null;
    }

    private void Open(ICameraBackend backend, StreamKey key)
    {
        _open = key;
        _hadCamera = true;
        _mailbox = new FrameMailbox();
        _listener = new StreamListener(this);
        _state.ActiveDevice = key.Device;
        _state.ActiveFormat = key.Format.Format;
        _state.Status = CameraStatus.Starting;
        try
        {
            _stream = backend.Open(key.Device, key.Format.Format, key.Format.FrameRate, _mailbox, _listener);
        }
        catch (Exception)
        {
            _mailbox.Close();
            _mailbox = null;
            _listener = null;
            _state.ActiveDevice = null;
            _state.ActiveFormat = null;
            Fail(key, CameraStatus.Failed);
            return;
        }

        _ticking = _window!.OnFrameTick(_tick, (float)key.Format.FrameRate);
    }

    /// <summary>Closes the camera and shows a status that is not a failure.</summary>
    private void Stop(CameraStatus status)
    {
        Close();
        _state.Failure = CameraStatus.Idle;
        _state.Status = status;
    }

    private void Close()
    {
        _ticking?.Dispose();
        _ticking = null;
        if (_listener is not null)
            _listener.Node = null;
        _listener = null;
        _stream?.Dispose();
        _stream = null;
        _mailbox?.Close();
        _mailbox = null;
        _open = default;
        _state.ActiveDevice = null;
        _state.ActiveFormat = null;
        if (_presenter.HasFrame)
        {
            _presenter.Clear();
            InvalidatePaint();
        }

        _still?.TrySetResult(null);
        _still = null;
    }

    private void Fail(StreamKey key, CameraStatus status)
    {
        _failedKey = key;
        _failedChanges = CameraRegistry.Instance.Changes;
        _state.Failure = status; // Reconcile runs again, keeps the camera closed and shows it.
        _state.Status = status;
    }

    /// <summary>A frame of the display: shows the newest frame the camera delivered since the last.</summary>
    private bool OnTick(long ticks)
    {
        if (_mailbox?.Take() is not { } frame || _window is not { } window)
            return _stream is not null;

        if (_still is { } still)
        {
            _still = null;
            Bitmap? bitmap = FramePresenter.ReadStill(frame);
            still.TrySetResult(bitmap is null ? null : new CameraStill(bitmap, frame.Rotation));
        }

        if (_presenter.Present(frame, window, out bool drawn))
            InvalidatePaint();
        if (!drawn)
        {
            StreamKey key = _open;
            Close();
            Fail(key, CameraStatus.Unsupported);
            return false;
        }

        if (_state.Status != CameraStatus.Running)
            _state.Status = CameraStatus.Running;
        return true;
    }

    private void OnStreamFailed(CameraFailure failure)
    {
        if (_stream is null)
            return;
        StreamKey key = _open;
        Close();
        Fail(key, failure switch
        {
            CameraFailure.InUse => CameraStatus.InUse,
            CameraFailure.Disconnected => CameraStatus.Disconnected,
            CameraFailure.Denied => CameraStatus.PermissionDenied,
            _ => CameraStatus.Failed,
        });
    }

    /// <summary>The camera and format a stream was opened with.</summary>
    private readonly struct StreamKey : IEquatable<StreamKey>
    {
        public StreamKey(CameraDevice device, NegotiatedFormat format)
        {
            Device = device;
            Format = format;
        }

        public CameraDevice Device { get; }

        public NegotiatedFormat Format { get; }

        public bool Equals(StreamKey other) => Equals(Device, other.Device) && Format == other.Format;

        public override bool Equals(object? obj) => obj is StreamKey other && Equals(other);

        public override int GetHashCode() => HashCode.Combine(Device, Format);

        public static bool operator ==(StreamKey left, StreamKey right) => left.Equals(right);

        public static bool operator !=(StreamKey left, StreamKey right) => !left.Equals(right);
    }

    /// <summary>Takes a capture's reports to the UI thread, for as long as its node still listens.</summary>
    private sealed class StreamListener(CameraPreviewNode node) : ICameraStreamListener
    {
        public CameraPreviewNode? Node = node;

        public void OnFailed(CameraFailure failure)
        {
            if (Volatile.Read(ref Node)?._window is not { } window)
                return;
            window.Post(() =>
            {
                if (Node is { } current && ReferenceEquals(current._listener, this))
                    current.OnStreamFailed(failure);
            });
        }
    }

    /// <summary>The node's tracked state.</summary>
    private sealed class PreviewState : Observable
    {
        private CameraDevice? _device;
        private PixelSize _resolution;
        private double _frameRate;
        private byte _fit;
        private int _rotation;
        private bool? _mirror;
        private byte _status;
        private byte _failure;
        private CameraDevice? _activeDevice;
        private CameraFormat? _activeFormat;

        public CameraDevice? Device { get => Get(ref _device); set => Set(ref _device, value); }

        public PixelSize Resolution { get => Get(ref _resolution); set => Set(ref _resolution, value); }

        public double FrameRate { get => Get(ref _frameRate); set => Set(ref _frameRate, value); }

        public CameraFit Fit { get => (CameraFit)Get(ref _fit); set => Set(ref _fit, (byte)value); }

        public int Rotation { get => Get(ref _rotation); set => Set(ref _rotation, value); }

        public bool? Mirror { get => Get(ref _mirror); set => Set(ref _mirror, value); }

        public CameraStatus Status { get => (CameraStatus)Get(ref _status); set => Set(ref _status, (byte)value); }

        /// <summary>The failure that keeps the camera closed, or <see cref="CameraStatus.Idle"/> for none.</summary>
        public CameraStatus Failure { get => (CameraStatus)Get(ref _failure); set => Set(ref _failure, (byte)value); }

        public CameraDevice? ActiveDevice { get => Get(ref _activeDevice); set => Set(ref _activeDevice, value); }

        public CameraFormat? ActiveFormat { get => Get(ref _activeFormat); set => Set(ref _activeFormat, value); }
    }
}
