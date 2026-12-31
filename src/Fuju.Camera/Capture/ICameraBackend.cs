using Fuju.Platform;

namespace Fuju.Camera;

/// <summary>Why a capture stopped.</summary>
internal enum CameraFailure : byte
{
    /// <summary>Another application holds the camera.</summary>
    InUse = 0,

    /// <summary>The camera went away.</summary>
    Disconnected = 1,

    /// <summary>The system refused access.</summary>
    Denied = 2,

    /// <summary>Anything else.</summary>
    Other = 3,
}

/// <summary>What a capture reports, from any thread.</summary>
internal interface ICameraStreamListener
{
    /// <summary>The camera stopped and will deliver no more frames.</summary>
    void OnFailed(CameraFailure failure);
}

/// <summary>
/// A system's cameras: how Fuju.Camera reaches AVFoundation, Media Foundation, PipeWire or V4L2, Camera2 or the
/// browser, and how a test puts a synthetic camera in their place (<see cref="CameraBackends.Override"/>).
/// </summary>
internal interface ICameraBackend
{
    /// <summary>
    /// The system's own code for the camera permission, or <see langword="null"/> where the core answers (Android, Windows)
    /// or the system asks nothing.
    /// </summary>
    PermissionSource? PermissionSource { get; }

    /// <summary>
    /// Starts following the cameras: <paramref name="changed"/> is called on any thread whenever the list or the
    /// permission may have changed (a camera plugged in, the user answered elsewhere). Called once.
    /// </summary>
    void Watch(Action changed);

    /// <summary>The cameras now, the system's default first; called on the UI thread.</summary>
    CameraDevice[] ListDevices();

    /// <summary>
    /// The relative cost of a pixel format on this system: lower is cheaper to draw, negative cannot be drawn.
    /// </summary>
    int PixelFormatCost(CameraPixelFormat format);

    /// <summary>
    /// Opens a camera and starts capturing in a format, without blocking: frames go to <paramref name="mailbox"/> and
    /// failures to <paramref name="listener"/>, on the capture's threads. Disposing the stream stops it, also without
    /// blocking; frames still shown are released afterwards and must stay valid until then.
    /// </summary>
    IDisposable Open(CameraDevice device, CameraFormat format, double frameRate, FrameMailbox mailbox, ICameraStreamListener listener);
}

/// <summary>The backend of the system the application runs on.</summary>
internal static class CameraBackends
{
    private static ICameraBackend? s_system;
    private static bool s_resolved;
    private static ICameraBackend? s_override;
    private static bool s_overridden;

    /// <summary>The permission source of the backend in use, else (for an override that has none) of the system's own, which asks the system.</summary>
    internal static PermissionSource? SystemPermissionSource => s_override?.PermissionSource ?? System?.PermissionSource;

    /// <summary>The backend in use, or <see langword="null"/> where the system has none this package can use.</summary>
    public static ICameraBackend? Current => s_overridden ? s_override : System;

    /// <summary>
    /// Puts a backend in place of the system's, <see langword="null"/> for a system without cameras, and starts the
    /// cameras' state again: for tests.
    /// </summary>
    internal static void Override(ICameraBackend? backend)
    {
        s_override = backend;
        s_overridden = true;
        CameraRegistry.Reset();
    }

    /// <summary>Goes back to the system's backend.</summary>
    internal static void ClearOverride()
    {
        s_override = null;
        s_overridden = false;
        CameraRegistry.Reset();
    }

    private static ICameraBackend? System
    {
        get
        {
            if (!s_resolved)
            {
                s_system = Resolve();
                s_resolved = true;
            }

            return s_system;
        }
    }

    private static ICameraBackend? Resolve()
    {
#if ANDROID
        return Android.AndroidCameraBackend.Create();
#else
        if (OperatingSystem.IsMacOS() || OperatingSystem.IsIOS() || OperatingSystem.IsMacCatalyst())
            return Apple.AppleCameraBackend.Create();
        if (OperatingSystem.IsWindows())
            return Windows.MediaFoundationBackend.Create();
        if (OperatingSystem.IsLinux())
            return Linux.LinuxCameraBackend.Create();
        if (OperatingSystem.IsBrowser())
            return Browser.BrowserCameraBackend.Create();
        return null;
#endif
    }
}
