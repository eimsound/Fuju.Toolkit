namespace Fuju.Camera;

/// <summary>A frame taken from a running preview (<see cref="CameraPreviewNode.CaptureStillAsync"/>).</summary>
public sealed class CameraStill
{
    internal CameraStill(Bitmap bitmap, int rotation)
    {
        Bitmap = bitmap;
        Rotation = rotation;
    }

    /// <summary>
    /// The frame as the camera captured it, at the camera's resolution: opaque, not mirrored, and turned as
    /// <see cref="Rotation"/> says. The caller owns it and disposes it.
    /// </summary>
    public Bitmap Bitmap { get; }

    /// <summary>How many degrees clockwise the picture is to be turned to be upright (<see cref="CameraDevice.Rotation"/>).</summary>
    public int Rotation { get; }
}
