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
  once, when it is first shown. Fuju.Camera answers through AVFoundation's authorisation on macOS and iOS, the camera
  portal on Linux (V4L2 asks nothing) and `getUserMedia` on the web; Fuju answers on Android (the `CAMERA` runtime
  permission) and Windows (the camera's privacy setting).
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
| macOS, iOS | AVFoundation | The capture's IOSurface-backed NV12 buffer ('420v' or '420f', as the device gives), drawn as a video texture with its colorimetry: no copy |
| Windows | Media Foundation source reader | The reader's NV12 textures shared under a keyed mutex, copied NV12 to NV12 on the GPU where they are not shared, drawn as a video texture |
| Linux | PipeWire through the camera portal (Flatpak, Snap) or directly; V4L2 where PipeWire has no camera | NV12 or YUY2 uploaded as it is into a video texture |
| Android | Camera2 (NDK) and an image reader | The image's hardware buffer, drawn as a video texture: no copy |
| The web | `getUserMedia` into a hidden video element | The browser copies the element's picture into the texture on the GPU |

Where the window's renderer cannot draw a frame's surface, the frame's memory is converted to RGBA and drawn as a
bitmap.

## Packaging

The package holds two assemblies: `net11.0`, for every system but Android, and `net11.0-android`, which an Android
application takes and whose manifest declarations are the Android bindings' attributes. The package declares what each
system must be told, as assembly attributes Fuju's build reads from every assembly the
application references (`AppleUsageDescription`, `MacEntitlement`, `AppleFramework`, `FlatpakPermission`, and
Android's `UsesPermission` and `UsesFeature`). The application gives only what is its own, the sentence the system shows
when it asks:

```xml
<ItemGroup>
  <FujuUsageDescription Include="NSCameraUsageDescription" Text="The camera shows you in the preview." />
</ItemGroup>
```

- **macOS**: the bundle (`dotnet publish -c Release -p:FujuPackage=true`) gets `NSCameraUsageDescription` in its
  `Info.plist` and the `com.apple.security.device.camera` entitlement in its signature. A bundle that references this
  package without the text stops with an error naming the key. A program run outside a bundle (`dotnet run`) has no
  `Info.plist`, and the system ends an application that asks for the camera without the key, so Fuju.Camera never asks
  there: the permission is `Denied` until the user lets the terminal or the IDE that started the program use the
  camera, and then `Granted`.
- **iOS**: the same text, the usage description and the camera entitlement in the build.
- **Linux**: the Flatpak manifest Fuju writes gets `--device=all`.
- **Android**: the `CAMERA` permission and an optional `android.hardware.camera.any` feature are merged into the
  manifest; the core asks for the permission through the activity in front.
- **The web**: browsers give cameras only to secure pages (HTTPS or `localhost`), and ask when the page first uses
  the camera. The package's build step (an empty archive naming its JavaScript library) is in its
  `buildTransitive` file.

Licensed under the [Apache License 2.0](https://github.com/eimsound/Fuju.Toolkit/blob/main/LICENSE).
