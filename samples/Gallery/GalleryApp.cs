using Fuju;

namespace Gallery;

/// <summary>The gallery. Its entry point, which starts the platform the build targets, is generated from [Main].</summary>
[Main]
public sealed class GalleryApp : App
{
    protected override Window MainWindow() => Window("Gallery", new Size(1000, 700), () => new Shell());
}
