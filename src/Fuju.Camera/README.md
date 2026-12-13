# Fuju.Camera

A live camera preview for [Fuju](https://github.com/eimsound/Fuju): the system's cameras, their formats and hot-plug,
the camera permission, and a preview that opens the camera while its window is shown. Part of
[Fuju.Toolkit](https://github.com/eimsound/Fuju.Toolkit).

```sh
dotnet add package Fuju.Camera --prerelease
```

```csharp
using Fuju;
using Fuju.Camera;
using static Fuju.Camera.CameraUI;
using static Fuju.UI;

public sealed partial class Booth : Component
{
    [State] public partial CameraDevice? Chosen { get; set; }

    protected override Node Build() =>
        Column(
            CameraPreview()
                .Device(() => Chosen)            // null: the system's default camera
                .Resolution(1280, 720)
                .FrameRate(30)
                .Fit(CameraFit.Fill)
                .AccessibleName("Camera"),
            Dynamic(() => Text($"{Cameras.Devices.Count} cameras, permission {Cameras.Permission.Status}"))
        ).Gap(8);
}
```

- **Cameras**: `Cameras.Devices` lists them, the default first, each with its name, position (`Front`, `Back`,
  `External`), how far its pictures are turned (`Rotation`) and its formats (size and frame-rate range). The list is
  tracked: it changes as cameras are plugged in and out.
- **Permission**: `Cameras.Permission` is Fuju's own `SystemPermission` for the camera. Its `Status` (tracked) is
  `NotDetermined`, `Granted`, `Denied` or `Restricted`, `RequestAsync()` asks the user where the system asks,
  and `CanOpenSettings` and `OpenSettingsAsync()` open the system's settings for a refusal. A preview asks by itself,
  once, when it is first shown.
- **The preview** opens its camera while the user can see its window (`AppWindow.IsOnScreen`: shown, not minimised,
  not covered or on another space where the system says so) and the system has not suspended the application, and
  closes it otherwise. `.Resolution(...)` picks the camera's smallest format that covers the size (else
  its largest) and `.FrameRate(...)` the nearest rate that format allows. `.Fit(CameraFit.Fit)` shows the whole picture,
  `CameraFit.Fill` fills the preview and crops what overflows.
- **Its state** is `Status`: `Running`, or why not: `AwaitingPermission`, `PermissionDenied`, `NoCamera`, `InUse`,
  `Disconnected`, `Paused`, `Unsupported` or `Failed`. A camera in use or unplugged is opened again when the cameras
  change. Without a camera or a permission nothing fails: the preview shows its background and says why in `Status`.
- **Stills**: `CaptureStillAsync()` gives the next frame as a `Bitmap` at the camera's resolution, with its `Rotation`.
- **Accessibility**: the preview is an image; name it with `.AccessibleName(...)`.
- **Tests and demonstrations**: `Cameras.Simulate([new SimulatedCamera("Desk")])`, called before any preview is
  shown, replaces the system's cameras with simulated ones that show a test picture (colour bars and a black square in
  the top left), and with none gives that state; nothing touches a real camera. `Cameras.UseSystemCameras()` goes back
  to the system's. The permission is the test platform's: `ui.Platform.AnswerPermissionRequests("camera",
  PermissionStatus.Granted)`, `SetPermission("camera", status)` and `AnswerPermissionRequest` give the states.

Pictures are turned upright and a front camera's mirrored as the preview draws them, by a transform of the drawing:
`CameraDevice.Rotation` says how far a camera's pictures are to be turned (90 or 270 for most phone cameras), and the
pixels themselves are never turned. `.Rotation(degrees)` turns the picture further, clockwise, and `.Mirror(true)` or
`.Mirror(false)` overrides the mirroring (`null`, the default, mirrors front cameras); like `.Fit(...)`, both take a
binding as well.

## How each system captures

| System | Capture | How a frame reaches the screen |
|---|---|---|
| macOS, iOS | AVFoundation | The capture's IOSurface-backed BGRA buffer, drawn as an external texture: no copy |
| Windows | Media Foundation source reader, its video processor converting to BGRA on the GPU | One GPU copy into a shared D3D11 texture, drawn as an external texture |
| Linux | PipeWire through the camera portal (Flatpak, Snap) or directly; V4L2 where PipeWire has no camera | NV12 uploaded into a video texture; YUY2 converted to NV12 first |
| Android | Camera2 (NDK) and an image reader | The image's hardware buffer, drawn as a video texture: no copy |
| The web | `getUserMedia` into a hidden video element | The browser copies the element's picture into the texture on the GPU |

Where the window's renderer cannot draw a frame's surface, the frame's memory is converted to RGBA and drawn as a
bitmap.

## Packaging

- **macOS**: the bundle's `Info.plist` needs `NSCameraUsageDescription` (with `FujuInfoPlist`), and the hardened
  runtime the `com.apple.security.device.camera` entitlement (with `FujuCodesignEntitlements`). The system ends an
  application that asks for the camera without the first, so without it Fuju.Camera never asks and reports the
  permission `Denied` (as for a program run outside a bundle, with `dotnet run`).

  ```xml
  <key>NSCameraUsageDescription</key>
  <string>The camera shows you in the preview.</string>
  ```

- **iOS**: `NSCameraUsageDescription` in `Info.plist`.
- **Android**: the package adds the `CAMERA` permission and an optional `android.hardware.camera.any` feature to the
  manifest; the permission is asked through a translucent activity of its own.
- **The web**: browsers give cameras only to secure pages (HTTPS or `localhost`).

Licensed under the [Apache License 2.0](https://github.com/eimsound/Fuju.Toolkit/blob/main/LICENSE).
