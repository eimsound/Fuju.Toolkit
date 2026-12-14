using Fuju;
using Fuju.Camera;
using Fuju.Fluent;
using Fuju.Graphics;
using static Fuju.UI;

namespace Gallery;

/// <summary>
/// The page of <c>Fuju.Camera</c>: a live preview of a camera chosen from the system's, its permission and state, how
/// the picture is turned, mirrored and fitted, and a still taken from it. Without a camera or the permission the
/// preview says so and nothing fails.
/// </summary>
public static class CameraPage
{
    /// <summary>Builds the page.</summary>
    public static Node Content() => new CameraDemo();
}

internal sealed partial class CameraDemo : Component
{
    private const string SystemDefault = "The system's default";

    private static readonly string[] s_rotations = ["0°", "90°", "180°", "270°"];
    private static readonly string[] s_mirrors = ["As the camera faces", "Mirrored", "Not mirrored"];

    [State] public partial string Chosen { get; set; } = SystemDefault;
    [State] public partial int Turn { get; set; }
    [State] public partial int MirrorChoice { get; set; }
    [State] public partial bool Fill { get; set; }
    [State] public partial string Still { get; set; } = "";

    private static CameraDevice? DeviceNamed(string name)
    {
        foreach (CameraDevice device in Cameras.Devices)
        {
            if (device.Name == name)
                return device;
        }

        return null;
    }

    private static string[] Choices()
    {
        IReadOnlyList<CameraDevice> devices = Cameras.Devices;
        string[] choices = new string[devices.Count + 1];
        choices[0] = SystemDefault;
        for (int i = 0; i < devices.Count; i++)
            choices[i + 1] = devices[i].Name;
        return choices;
    }

    private static string Describe(CameraPreviewNode preview) => preview.Status switch
    {
        CameraStatus.Running => preview.ActiveDevice is { } device && preview.ActiveFormat is { } format
            ? $"Showing {device.Name}, {format.Width} × {format.Height}, its pictures turned {device.Rotation}° to be upright."
            : "Showing the camera.",
        CameraStatus.Starting => "Opening the camera…",
        CameraStatus.AwaitingPermission => "Waiting for the answer to the system's question about the camera.",
        CameraStatus.PermissionDenied => "Camera access is denied. Allow it in the system's privacy settings. On macOS an application has to say why it uses the camera (NSCameraUsageDescription in its Info.plist), which a program started with dotnet run has none of, so it is not asked there and is denied unless the terminal may use the camera: package the Gallery (dotnet publish samples/Gallery -c Release -p:FujuPackage=true) and open the .app in bin/Release/net11.0/<rid>/package/.",
        CameraStatus.NoCamera => "No camera is connected.",
        CameraStatus.InUse => "Another application is using the camera; it is opened again when the cameras change.",
        CameraStatus.Disconnected => "The camera was disconnected; it is opened again when it comes back.",
        CameraStatus.Paused => "Paused while the window is not on screen.",
        CameraStatus.Unsupported => "This system has no camera support Fuju.Camera can use.",
        CameraStatus.Failed => "The camera failed.",
        _ => "",
    };

    private async void TakeStill(CameraPreviewNode preview)
    {
        CameraStill? still = await preview.CaptureStillAsync();
        if (still is null)
        {
            Still = "No still: the camera is not showing.";
            return;
        }

        using Bitmap bitmap = still.Bitmap;
        Still = $"Took a still of {bitmap.Width} × {bitmap.Height}, to be turned {still.Rotation}° to be upright.";
    }

    protected override Node Build()
    {
        CameraPreviewNode preview = CameraUI.CameraPreview()
            .Device(() => Chosen == SystemDefault ? null : DeviceNamed(Chosen))
            .Rotation(() => Turn * 90)
            .Mirror(() => MirrorChoice switch { 1 => true, 2 => false, _ => null })
            .Fit(() => Fill ? CameraFit.Fill : CameraFit.Fit)
            .AccessibleName("Camera preview")
            .TestId("camera")
            .Height(360);

        return Column(
            Text("Camera").TextStyle(FluentTextStyles.Title),
            Text("A live preview of a camera, opened while the window is on screen and closed otherwise. The picture is drawn from the capture's own GPU surface where the system allows, turned upright and mirrored by the drawing.")
                .Wrap()
                .TextStyle(FluentTextStyles.Body),
            UI.Wrap(
                Dynamic(() => ComboBox(() => Chosen, v => Chosen = v, Choices()).Width(260).AccessibleName("Camera")),
                Button("Ask for permission", () => _ = Cameras.Permission.RequestAsync()),
                Button("Take a still", () => TakeStill(preview))
            ).Gap(items: 12, lines: 8),
            Text(() => $"Permission: {Cameras.Permission.Status}").TestId("permission"),
            Text(() => Describe(preview)).Wrap().TestId("status"),
            preview,
            Text(() => Still).TestId("still"),
            UI.Wrap(
                Column(Text("Turned further").TextStyle(FluentTextStyles.BodyStrong), RadioButtons(() => Turn, i => Turn = i, s_rotations)).Gap(8),
                Column(Text("Mirroring").TextStyle(FluentTextStyles.BodyStrong), RadioButtons(() => MirrorChoice, i => MirrorChoice = i, s_mirrors)).Gap(8),
                ToggleSwitch("Fill the preview", () => Fill, v => Fill = v)
            ).Gap(items: 32, lines: 16)
        ).Gap(12).Padding(24);
    }
}
