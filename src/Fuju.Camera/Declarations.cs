using Fuju.Platform;

// What an application that shows a camera must tell each system, read by Fuju's build from this assembly
// (docs/architecture/system-resources.md of Fuju, "Declarations"). Android's manifest entries are in Android/AndroidManifest.cs.

// The question's text is the application's: <FujuUsageDescription Include="NSCameraUsageDescription" Text="..." />.
[assembly: AppleUsageDescription("NSCameraUsageDescription")]

// The hardened runtime a packaged macOS application is signed with refuses the camera without it.
[assembly: MacEntitlement("com.apple.security.device.camera")]

// The frameworks Apple/AppleNative.cs binds directly under Native AOT.
[assembly: AppleFramework("CoreMedia")]
[assembly: AppleFramework("CoreVideo")]
[assembly: AppleFramework("CoreFoundation")]
// Loaded by name at run time (AppleLibraries.AVFoundation), so a native build links it in as well.
[assembly: AppleFramework("AVFoundation")]

// Flatpak: the camera portal hands over a PipeWire remote, and V4L2 opens /dev/video*.
[assembly: FlatpakPermission("--device=all")]
