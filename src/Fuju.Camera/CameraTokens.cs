namespace Fuju.Camera;

/// <summary>The colours a camera preview draws with.</summary>
public static class CameraTokens
{
    /// <summary>
    /// Behind the frames, where a fitted frame leaves the area uncovered and before the first frame: black in light and
    /// dark themes, as a viewfinder is; Window in high contrast.
    /// </summary>
    public static readonly ColorToken Background =
        ColorToken.Define(Color.Hex(0x000000), Color.Hex(0x000000), HighContrastRole.Window); // Ours: a viewfinder's black, which no design names.
}
