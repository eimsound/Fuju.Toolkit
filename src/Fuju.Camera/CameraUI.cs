namespace Fuju.Camera;

/// <summary>The camera preview and its modifiers: <c>using static Fuju.Camera.CameraUI;</c>.</summary>
public static partial class CameraUI
{
    /// <summary>
    /// A live preview of a camera: <c>CameraPreview().Fit(CameraFit.Fill).AccessibleName("Camera")</c>. It shows the
    /// system's default camera, asking for permission the first time, while its window is shown; see
    /// <see cref="CameraPreviewNode"/>.
    /// </summary>
    public static CameraPreviewNode CameraPreview() => new();

    /// <summary>Shows a camera of <see cref="Cameras.Devices"/>; <see langword="null"/> for the system's default.</summary>
    public static CameraPreviewNode Device(this CameraPreviewNode node, CameraDevice? device)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.Device = device;
        return node;
    }

    /// <summary>Shows the camera a tracked function chooses, such as the one picked in a list.</summary>
    public static CameraPreviewNode Device(this CameraPreviewNode node, Func<CameraDevice?> device)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(device);
        Binding<CameraDevice?>.Start(node, device, static (n, v) => ((CameraPreviewNode)n).Device = v);
        return node;
    }

    /// <summary>Asks for frames of a size: the camera's smallest format that covers it is used, else its largest.</summary>
    public static CameraPreviewNode Resolution(this CameraPreviewNode node, int width, int height)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentOutOfRangeException.ThrowIfNegative(width);
        ArgumentOutOfRangeException.ThrowIfNegative(height);
        node.Resolution = new PixelSize(width, height);
        return node;
    }

    /// <summary>Asks for frames of the size a tracked function gives.</summary>
    public static CameraPreviewNode Resolution(this CameraPreviewNode node, Func<PixelSize> resolution)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(resolution);
        Binding<PixelSize>.Start(node, resolution, static (n, v) => ((CameraPreviewNode)n).Resolution = v);
        return node;
    }

    /// <summary>Asks for a frame rate, in frames a second: the nearest the chosen format allows is used.</summary>
    public static CameraPreviewNode FrameRate(this CameraPreviewNode node, double framesPerSecond)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentOutOfRangeException.ThrowIfNegative(framesPerSecond);
        node.FrameRate = framesPerSecond;
        return node;
    }

    /// <summary>Asks for the frame rate a tracked function gives.</summary>
    public static CameraPreviewNode FrameRate(this CameraPreviewNode node, Func<double> framesPerSecond)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(framesPerSecond);
        Binding<double>.Start(node, framesPerSecond, static (n, v) => ((CameraPreviewNode)n).FrameRate = v);
        return node;
    }

    /// <summary>Sets how the frames fit the area: whole (<see cref="CameraFit.Fit"/>, the default) or covering it.</summary>
    [Modifier]
    public static CameraPreviewNode Fit(this CameraPreviewNode node, CameraFit fit)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.Fit = fit;
        return node;
    }

    /// <summary>
    /// Turns the picture by more degrees clockwise than the camera's own rotation, in quarter turns: the screen's turn
    /// from the device's natural orientation, for one.
    /// </summary>
    [Modifier]
    public static CameraPreviewNode Rotation(this CameraPreviewNode node, int degrees)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.Rotation = degrees;
        return node;
    }

    /// <summary>
    /// Shows the picture mirrored or not; <see langword="null"/>, the default, mirrors a front camera's and no other.
    /// </summary>
    [Modifier]
    public static CameraPreviewNode Mirror(this CameraPreviewNode node, bool? mirrored)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.Mirror = mirrored;
        return node;
    }
}
