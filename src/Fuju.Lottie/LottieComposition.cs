using System.Collections.ObjectModel;
using Fuju.Lottie.Model;
using Fuju.Lottie.Parsing;

namespace Fuju.Lottie;

/// <summary>
/// A Lottie animation read from its JSON (lottie-spec 1.0 and the Bodymovin exporter's extensions): its size, frame
/// rate, frames, markers and image assets, and what in it is not played. Immutable; one composition can play in any
/// number of players at once.
/// </summary>
/// <remarks>
/// Reading is lenient as the players of the format are: a property or a feature it does not know is skipped and named
/// in <see cref="UnsupportedFeatures"/>, never an error. A file is rejected only when it is not JSON or lacks what every
/// animation has: its layers, a frame rate above zero, an out point, a width and a height.
/// </remarks>
public sealed class LottieComposition
{
    private LottieComposition(CompositionModel model)
    {
        Model = model;
        var markers = new LottieMarker[model.Markers.Length];
        for (int i = 0; i < markers.Length; i++)
            markers[i] = new LottieMarker(model.Markers[i].Name, model.Markers[i].Time, model.Markers[i].Duration);
        Markers = new ReadOnlyCollection<LottieMarker>(markers);
        var images = new LottieImageAsset[model.Images.Length];
        for (int i = 0; i < images.Length; i++)
            images[i] = new LottieImageAsset(model.Images[i]);
        Images = new ReadOnlyCollection<LottieImageAsset>(images);
        UnsupportedFeatures = new ReadOnlyCollection<string>(model.Unsupported);
    }

    internal CompositionModel Model { get; }

    /// <summary>The file's format version (<c>v</c>), such as <c>5.7.4</c>; empty when it has none.</summary>
    public string Version => Model.Version;

    /// <summary>The composition's name (<c>nm</c>); empty when it has none.</summary>
    public string Name => Model.Name;

    /// <summary>The width, in the animation's pixels.</summary>
    public float Width => Model.Width;

    /// <summary>The height, in the animation's pixels.</summary>
    public float Height => Model.Height;

    /// <summary>Frames per second.</summary>
    public double FrameRate => Model.FrameRate;

    /// <summary>The first frame (<c>ip</c>).</summary>
    public double InPoint => Model.InPoint;

    /// <summary>The frame the animation ends at (<c>op</c>), which is not shown itself.</summary>
    public double OutPoint => Model.OutPoint;

    /// <summary>How long the animation runs once, from <see cref="InPoint"/> to <see cref="OutPoint"/>.</summary>
    public TimeSpan Duration => TimeSpan.FromSeconds((Model.OutPoint - Model.InPoint) / Model.FrameRate);

    /// <summary>The named times of the animation, in the file's order, which segments may be played by.</summary>
    public IReadOnlyList<LottieMarker> Markers { get; }

    /// <summary>The image assets: embedded ones, and those in files that the source resolves.</summary>
    public IReadOnlyList<LottieImageAsset> Images { get; }

    /// <summary>
    /// What the file uses that is not played, each named once (<c>"Layer effects"</c>, <c>"3D layers"</c>,
    /// <c>"Expressions (their static values play)"</c>); empty when everything in it plays.
    /// </summary>
    public IReadOnlyList<string> UnsupportedFeatures { get; }

    /// <summary>How many properties carry an expression; each plays its static value instead.</summary>
    public int ExpressionCount => Model.ExpressionCount;

    /// <summary>Finds a marker by its name (the first of that name), ordinal and case-sensitive.</summary>
    public LottieMarker? FindMarker(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        foreach (LottieMarker marker in Markers)
        {
            if (string.Equals(marker.Name, name, StringComparison.Ordinal))
                return marker;
        }

        return null;
    }

    /// <summary>Reads a composition from UTF-8 JSON.</summary>
    /// <exception cref="LottieFormatException">The data is not JSON, or not a Lottie animation.</exception>
    public static LottieComposition Parse(ReadOnlyMemory<byte> utf8Json) => new(LottieParser.Parse(utf8Json));

    /// <summary>Reads a composition from UTF-8 JSON, copying it first.</summary>
    /// <exception cref="LottieFormatException">The data is not JSON, or not a Lottie animation.</exception>
    public static LottieComposition Parse(ReadOnlySpan<byte> utf8Json) => Parse(new ReadOnlyMemory<byte>(utf8Json.ToArray()));

    /// <summary>Reads a composition from JSON text.</summary>
    /// <exception cref="LottieFormatException">The text is not JSON, or not a Lottie animation.</exception>
    public static LottieComposition Parse(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return Parse(new ReadOnlyMemory<byte>(System.Text.Encoding.UTF8.GetBytes(json)));
    }

    /// <summary>Reads a composition from a stream of UTF-8 JSON, to its end. The stream is not closed.</summary>
    /// <exception cref="LottieFormatException">The data is not JSON, or not a Lottie animation.</exception>
    public static LottieComposition Load(Stream stream)
    {
        ArgumentNullException.ThrowIfNull(stream);
        using var buffer = new MemoryStream();
        stream.CopyTo(buffer);
        return Parse(new ReadOnlyMemory<byte>(buffer.GetBuffer(), 0, (int)buffer.Length));
    }
}

/// <summary>A named time of an animation: a segment that can be played on its own.</summary>
public sealed class LottieMarker
{
    internal LottieMarker(string name, double frame, double durationFrames)
    {
        Name = name;
        Frame = frame;
        DurationFrames = durationFrames;
    }

    /// <summary>The marker's name (its comment in After Effects).</summary>
    public string Name { get; }

    /// <summary>The frame it starts at.</summary>
    public double Frame { get; }

    /// <summary>How many frames it lasts; 0 for a single time.</summary>
    public double DurationFrames { get; }

    /// <inheritdoc/>
    public override string ToString() => $"{Name} @ {Frame} (+{DurationFrames})";
}

/// <summary>An image an animation shows: embedded in the file, or a file beside it that the source resolves.</summary>
public sealed class LottieImageAsset
{
    internal LottieImageAsset(ImageAssetModel model)
    {
        Model = model;
    }

    internal ImageAssetModel Model { get; }

    /// <summary>The asset's id, which image layers refer to.</summary>
    public string Id => Model.Id;

    /// <summary>The width the animation shows it at.</summary>
    public float Width => Model.Width;

    /// <summary>The height the animation shows it at.</summary>
    public float Height => Model.Height;

    /// <summary>The directory or URL prefix of an external image (<c>u</c>), such as <c>images/</c>; empty for an embedded one.</summary>
    public string Directory => Model.Data is null ? Model.Directory : "";

    /// <summary>The file name of an external image (<c>p</c>), such as <c>img_0.png</c>; empty for an embedded one.</summary>
    public string FileName => Model.Data is null ? Model.FileName : "";

    /// <summary>Whether the image is in the file itself, as a data URL.</summary>
    public bool IsEmbedded => Model.Data is not null;
}
