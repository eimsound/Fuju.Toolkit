namespace Fuju.Camera;

/// <summary>
/// The system's cameras and the permission to use them, as tracked state: a binding that reads
/// <see cref="Devices"/> or <see cref="Permission"/> follows a camera plugged in or unplugged and the user's answer.
/// </summary>
/// <remarks>
/// On a system without camera support this package can use, <see cref="IsSupported"/> is <see langword="false"/>, the
/// list is empty, and asking for permission answers <see cref="CameraPermission.Denied"/> without asking anyone.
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

    /// <summary>Whether the application may use the cameras; tracked. Read on the UI thread.</summary>
    public static CameraPermission Permission => CameraRegistry.Instance.Permission;

    /// <summary>
    /// Asks for permission to use the cameras, as the system asks: its prompt on macOS, iOS, Android, the web and Linux's
    /// camera portal; on Windows, whose privacy setting has no prompt for desktop applications, the answer is the
    /// setting. Answers at once when the user has already answered. <see cref="Permission"/> follows the answer.
    /// </summary>
    /// <returns>The permission after asking.</returns>
    public static Task<CameraPermission> RequestPermissionAsync() => CameraRegistry.Instance.RequestPermissionAsync();

    /// <summary>
    /// Puts simulated cameras in place of the system's, for tests, demonstrations and screenshots: <see cref="Devices"/>
    /// lists them, <see cref="Permission"/> is <paramref name="permission"/> (a request grants one not determined), and a
    /// preview shows their test picture. No hardware is touched and nothing is asked of the user; with no cameras, the
    /// previews say <see cref="CameraStatus.NoCamera"/>. Call it before any preview is shown (a test's start, an
    /// application's first window); <see cref="UseSystemCameras"/> goes back.
    /// </summary>
    /// <param name="cameras">The cameras, the default first; none for a system without cameras.</param>
    /// <param name="permission">The permission to use them.</param>
    public static void Simulate(IEnumerable<SimulatedCamera> cameras, CameraPermission permission = CameraPermission.Granted)
    {
        ArgumentNullException.ThrowIfNull(cameras);
        CameraBackends.Override(new SimulatedBackend([.. cameras], permission));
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
    private byte _permission;
    private int _changes;
    private bool _watching;
    private AppWindow? _poster;
    private Task<CameraPermission>? _request;
    private int _refreshQueued;
    private Action? _refresh;

    private CameraRegistry(ICameraBackend? backend)
    {
        _backend = backend;
        _permission = (byte)(backend?.Permission ?? CameraPermission.Denied);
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
            return Get(ref _devices);
        }
    }

    public CameraPermission Permission
    {
        get
        {
            EnsureWatching();
            return (CameraPermission)Get(ref _permission);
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

    public Task<CameraPermission> RequestPermissionAsync()
    {
        if (_backend is null)
            return Task.FromResult(CameraPermission.Denied);
        EnsureWatching();
        return _request ??= Request(_backend);
    }

    private async Task<CameraPermission> Request(ICameraBackend backend)
    {
        try
        {
            CameraPermission answer = await backend.RequestPermissionAsync().ConfigureAwait(false);
            Post(() =>
            {
                Set(ref _permission, (byte)answer);
                Refresh();
            });
            return answer;
        }
        finally
        {
            _request = null;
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
        _permission = (byte)_backend.Permission;
        _backend.Watch(OnBackendChanged);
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
        if (!SameDevices(devices, _devices))
            Set(ref _devices, devices);
        Set(ref _permission, (byte)_backend.Permission);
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
