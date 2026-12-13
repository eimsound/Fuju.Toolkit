namespace Fuju.Camera;

/// <summary>Whether the application may use the cameras.</summary>
public enum CameraPermission : byte
{
    /// <summary>
    /// The user has not been asked yet. <see cref="Cameras.RequestPermissionAsync"/> asks, and a preview asks when it
    /// starts.
    /// </summary>
    NotDetermined = 0,

    /// <summary>The user or the system allows it.</summary>
    Granted = 1,

    /// <summary>
    /// The user refused, or the system does not allow it (a policy, a privacy setting); only the user can change it, in
    /// the system's settings.
    /// </summary>
    Denied = 2,
}

/// <summary>What a <see cref="CameraPreviewNode"/> is doing.</summary>
public enum CameraStatus : byte
{
    /// <summary>The preview is not in a window.</summary>
    Idle = 0,

    /// <summary>The system is asking the user for permission to use the cameras.</summary>
    AwaitingPermission = 1,

    /// <summary>The camera is being opened; no frame has arrived yet.</summary>
    Starting = 2,

    /// <summary>Frames arrive and are shown.</summary>
    Running = 3,

    /// <summary>
    /// The window is hidden or minimised, or the application is in the background: the camera is closed until it is
    /// shown again.
    /// </summary>
    Paused = 4,

    /// <summary>The user or the system does not allow the application to use the cameras.</summary>
    PermissionDenied = 5,

    /// <summary>The system has no camera.</summary>
    NoCamera = 6,

    /// <summary>Another application is using the camera. The preview tries again when the camera list changes or the window is shown again.</summary>
    InUse = 7,

    /// <summary>The chosen camera was unplugged or went away. The preview resumes when it comes back.</summary>
    Disconnected = 8,

    /// <summary>
    /// The system has no camera support this package can use, or the window cannot draw the frames it delivers. Nothing
    /// is reported as an error.
    /// </summary>
    Unsupported = 9,

    /// <summary>The camera reported an error other than the above.</summary>
    Failed = 10,
}

/// <summary>How a preview fits its frames into its area.</summary>
public enum CameraFit : byte
{
    /// <summary>The whole frame shows, as large as fits, centred; the rest of the area is the background.</summary>
    Fit = 0,

    /// <summary>The frame covers the whole area, centred; what overflows is cut off.</summary>
    Fill = 1,
}
