using Fuju.Platform;

namespace Fuju.Camera;

/// <summary>
/// A system's own code for the camera permission, as Fuju's <see cref="PermissionSource"/>: AVFoundation's
/// authorisation, the camera portal, the browser's <c>getUserMedia</c>. Android and Windows have none; the core
/// answers for them (<c>SystemPermission.AndroidPermissions</c>, <c>WindowsCapability</c>).
/// </summary>
internal sealed class CameraPermissionSource(ICameraPermission system, Uri? settings = null) : PermissionSource
{
    public override PermissionStatus Query() => system.Query();

    public override Task<PermissionStatus> RequestAsync() => system.RequestAsync();

    public override Uri? SettingsUri => settings;
}

/// <summary>What a backend says of the camera permission: its system's own code, which <see cref="CameraPermissionSource"/> hands to Fuju.</summary>
internal interface ICameraPermission
{
    /// <summary>The status as the system has it now; on the UI thread, cheap.</summary>
    PermissionStatus Query();

    /// <summary>Asks the user where the system asks; completes on any thread with the status after the answer.</summary>
    Task<PermissionStatus> RequestAsync();
}

/// <summary>
/// The camera permission's source: the system backend's, found when first asked, so that a test that overrides the
/// backend (and a test platform, which answers by name) never creates the system's. Where the system has none, the
/// cameras cannot be used: <see cref="PermissionStatus.Denied"/>. Windows reads the status from its privacy settings and
/// asks nothing, so a request there, which reaches this source, answers the status the platform has.
/// </summary>
internal sealed class SystemCameraPermissionSource : PermissionSource
{
    private static PermissionSource? Inner => CameraBackends.SystemPermissionSource;

    public override PermissionStatus Query() => Inner?.Query() ?? PermissionStatus.Denied;

    public override Task<PermissionStatus> RequestAsync() => Inner?.RequestAsync() ?? Task.FromResult(Cameras.Permission.Status);

    public override Uri? SettingsUri => Inner?.SettingsUri;
}
