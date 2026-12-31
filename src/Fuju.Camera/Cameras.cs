namespace Fuju.Camera;

/// <summary>
/// The system's cameras and the permission to use them, as tracked state: a binding that reads
/// <see cref="Devices"/> or <see cref="Permission"/> follows a camera plugged in or unplugged and the user's answer.
/// </summary>
/// <remarks>
/// On a system without camera support this package can use, <see cref="IsSupported"/> is <see langword="false"/>, the
/// list is empty, and the previews say <see cref="CameraStatus.Unsupported"/>.
/// </remarks>
public static class Cameras
{
    /// <summary>Whether the system has camera support this package uses.</summary>
    public static bool IsSupported => CameraBackends.Current is not null;

    /// <summary>
    /// The cameras now, the system's default first; tracked. Read on the UI thread: the first read starts following the
    /// system's changes. Where the system lists cameras only once the application may use them (Linux's camera portal),
    /// the list is empty until then.
    /// </summary>
    public static IReadOnlyList<CameraDevice> Devices => CameraRegistry.Instance.Devices;

    /// <summary>
    /// The permission to use the cameras, Fuju's own: <see cref="SystemPermission.Status"/> (tracked) says whether the user
    /// allows it, <see cref="SystemPermission.RequestAsync"/> asks where the system asks (a prompt on macOS, iOS, Android
    /// and the web, Linux's camera portal; Windows has none for desktop applications, its privacy setting is the
    /// answer), and <see cref="SystemPermission.OpenSettingsAsync"/> shows the system's settings. A preview asks by
    /// itself, once, when it is shown. On macOS and iOS an application that gives no <c>NSCameraUsageDescription</c>
    /// is never asked for the camera (the system would end it): a status the user has not given is
    /// <see cref="PermissionStatus.Denied"/>, and one the system already has (a terminal allowed the camera) is kept.
    /// In a test, the test platform answers for it by the name <c>"camera"</c>.
    /// </summary>
    public static SystemPermission Permission { get; } = new("camera", new SystemCameraPermissionSource())
    {
        AndroidPermissions = ["android.permission.CAMERA"],
        WebPermission = "camera",
        WindowsCapability = "webcam",
    };

    /// <summary>
    /// Puts simulated cameras in place of the system's, for tests, demonstrations and screenshots: <see cref="Devices"/>
    /// lists them, and a preview shows their test picture. No hardware is touched. The permission is not simulated: a test
    /// platform answers for it by its name, see <see cref="Permission"/>. With no cameras, the previews say <see cref="CameraStatus.NoCamera"/>. Call it before any preview is shown (a test's start, an
    /// application's first window); <see cref="UseSystemCameras"/> goes back.
    /// </summary>
    /// <param name="cameras">The cameras, the default first; none for a system without cameras.</param>
    public static void Simulate(IEnumerable<SimulatedCamera> cameras)
    {
        ArgumentNullException.ThrowIfNull(cameras);
        CameraBackends.Override(new SimulatedBackend([.. cameras]));
    }

    /// <summary>Goes back to the system's cameras after <see cref="Simulate"/>; call it while no preview is shown.</summary>
    public static void UseSystemCameras() => CameraBackends.ClearOverride();
}

/// <summary>The tracked state behind <see cref="Cameras"/>: one per process (and per test, through <see cref="Reset"/>).</summary>
internal sealed class CameraRegistry : Observable
{
    private static CameraRegistry? s_instance;

    private readonly ICameraBackend? _backend;
    private CameraDevice[] _devices = [];
    private int _changes;
    private bool _watching;
    private AppWindow? _poster;
    private int _refreshQueued;
    private Action? _refresh;
    private PermissionStatus _listedFor;

    private CameraRegistry(ICameraBackend? backend)
    {
        _backend = backend;
    }

    public static CameraRegistry Instance => s_instance ??= new CameraRegistry(CameraBackends.Current);

    /// <summary>Starts again from the backend in use now: for tests, which swap backends.</summary>
    internal static void Reset() => s_instance = null;

    public ICameraBackend? Backend => _backend;

    /// <summary>Takes a window through which the system's reports reach the UI thread, if none was taken yet.</summary>
    public void UseWindow(AppWindow window) => _poster ??= window;

    public IReadOnlyList<CameraDevice> Devices
    {
        get
        {
            EnsureWatching();
            // A system that lists cameras only once the application may use them (Linux's portal) lists them again
            // when the answer comes, whoever asked: a read of the status, which the reader then follows.
            PermissionStatus status = Cameras.Permission.Status;
            if (status != _listedFor && _backend is not null)
            {
                _listedFor = status;
                _devices = _backend.ListDevices();
            }

            return Get(ref _devices);
        }
    }

    /// <summary>A number that changes whenever the system reported a change to the cameras; tracked.</summary>
    public int Changes
    {
        get
        {
            EnsureWatching();
            return Get(ref _changes);
        }
    }

    private void EnsureWatching()
    {
        if (_watching || _backend is null)
            return;
        _watching = true;
        if (_poster is null)
            AppWindow.TryGetCurrent(out _poster);
        _devices = _backend.ListDevices();
        _backend.Watch(OnBackendChanged);
        _listedFor = Cameras.Permission.Status;
    }

    private void OnBackendChanged()
    {
        if (Interlocked.Exchange(ref _refreshQueued, 1) != 0)
            return;
        Post(_refresh ??= () =>
        {
            Volatile.Write(ref _refreshQueued, 0);
            Refresh();
        });
    }

    /// <summary>Reads the list and the permission again; on the UI thread.</summary>
    private void Refresh()
    {
        if (_backend is null)
            return;
        CameraDevice[] devices = _backend.ListDevices();
        Cameras.Permission.Refresh(); // After the list: Video4Linux learns whether it may open the cameras by listing them.
        if (!SameDevices(devices, _devices))
            Set(ref _devices, devices);
        Set(ref _changes, _changes + 1);
    }

    /// <summary>
    /// Runs an action on the UI thread, through the window that first read the state: a window's posts run for as long
    /// as the application does, after the window has closed too.
    /// </summary>
    internal void Post(Action action)
    {
        if (_poster is null)
            AppWindow.TryGetCurrent(out _poster);
        _poster?.Post(action);
    }

    private static bool SameDevices(CameraDevice[] a, CameraDevice[] b)
    {
        if (a.Length != b.Length)
            return false;
        for (int i = 0; i < a.Length; i++)
        {
            if (!a[i].Equals(b[i]) || a[i].Formats.Count != b[i].Formats.Count || a[i].Name != b[i].Name)
                return false;
        }

        return true;
    }
}
