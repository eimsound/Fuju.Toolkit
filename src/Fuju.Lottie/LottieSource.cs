using System.Reflection;
using Fuju.Imaging;

namespace Fuju.Lottie;

/// <summary>
/// Where an animation comes from: a file, bytes, JSON text, a stream, an embedded resource or a composition already read,
/// and how the images it names are found. A source reads its animation once, the first time a player shows it, and
/// keeps it: share one source between players to read the file once.
/// </summary>
/// <remarks>
/// Images embedded in the file need nothing. An image in a file of its own is found by the resolver given with
/// <see cref="WithImages"/>; without one, a source made with <see cref="File"/> looks for it beside the animation
/// (its <c>u</c> directory and <c>p</c> name under the animation's directory), and other sources show nothing for it.
/// </remarks>
public sealed class LottieSource
{
    private readonly Func<LottieComposition> _load;
    private readonly string? _directory;
    private readonly Func<LottieImageAsset, ImageSource?>? _images;
    private readonly Lock _gate;
    private readonly Holder _holder;

    private LottieSource(Func<LottieComposition> load, string? directory, Func<LottieImageAsset, ImageSource?>? images, Lock gate, Holder holder)
    {
        _load = load;
        _directory = directory;
        _images = images;
        _gate = gate;
        _holder = holder;
    }

    private LottieSource(Func<LottieComposition> load, string? directory = null)
        : this(load, directory, null, new Lock(), new Holder())
    {
    }

    /// <summary>The animation in a JSON file. It is read when first shown.</summary>
    public static LottieSource File(string path)
    {
        ArgumentException.ThrowIfNullOrEmpty(path);
        string full = Path.GetFullPath(path);
        return new LottieSource(() =>
        {
            using FileStream stream = System.IO.File.OpenRead(full);
            return LottieComposition.Load(stream);
        }, Path.GetDirectoryName(full));
    }

    /// <summary>The animation in UTF-8 JSON bytes, which must not change afterwards.</summary>
    public static LottieSource FromBytes(ReadOnlyMemory<byte> utf8Json) => new(() => LottieComposition.Parse(utf8Json));

    /// <summary>The animation in JSON text.</summary>
    public static LottieSource FromString(string json)
    {
        ArgumentNullException.ThrowIfNull(json);
        return new LottieSource(() => LottieComposition.Parse(json));
    }

    /// <summary>The animation in a stream that <paramref name="open"/> opens when it is first shown; the stream is read to its end and disposed.</summary>
    public static LottieSource FromStream(Func<Stream> open)
    {
        ArgumentNullException.ThrowIfNull(open);
        return new LottieSource(() =>
        {
            using Stream stream = open();
            return LottieComposition.Load(stream);
        });
    }

    /// <summary>The animation in a manifest resource of an assembly.</summary>
    public static LottieSource FromResource(Assembly assembly, string name)
    {
        ArgumentNullException.ThrowIfNull(assembly);
        ArgumentNullException.ThrowIfNull(name);
        return new LottieSource(() =>
        {
            using Stream stream = assembly.GetManifestResourceStream(name)
                ?? throw new FileNotFoundException($"The assembly {assembly.GetName().Name} has no resource named '{name}'.", name);
            return LottieComposition.Load(stream);
        });
    }

    /// <summary>A composition already read.</summary>
    public static LottieSource FromComposition(LottieComposition composition)
    {
        ArgumentNullException.ThrowIfNull(composition);
        var source = new LottieSource(() => composition);
        source._holder.Composition = composition;
        return source;
    }

    /// <summary>
    /// The same animation, its images in files of their own found by <paramref name="resolve"/>: given an asset, it
    /// returns the image to show, or <see langword="null"/> to show nothing. The animation is read once for both sources.
    /// </summary>
    public LottieSource WithImages(Func<LottieImageAsset, ImageSource?> resolve)
    {
        ArgumentNullException.ThrowIfNull(resolve);
        return new LottieSource(_load, _directory, resolve, _gate, _holder);
    }

    /// <summary>The animation, read now if it has not been. Reading it again after it failed tries again.</summary>
    /// <exception cref="LottieFormatException">The data is not a Lottie animation.</exception>
    /// <exception cref="IOException">The file or stream could not be read.</exception>
    public LottieComposition Load()
    {
        lock (_gate)
            return _holder.Composition ??= _load();
    }

    /// <summary>The image an image asset shows: embedded, resolved, or beside the animation's file; null when there is none.</summary>
    internal ImageSource? ResolveImage(LottieImageAsset asset)
    {
        if (asset.Model.Data is { } data)
            return ImageSource.FromBytes(data);
        if (_images is not null)
            return _images(asset);
        // lottie-web's getAssetsPath: the animation's own path, then the asset's u, then its p. A u that is a web address
        // is not a file to read; a file: URL is the file it names.
        if (_directory is null || asset.FileName.Length == 0)
            return null;
        string directory = asset.Directory;
        if (Uri.TryCreate(directory, UriKind.Absolute, out Uri? uri) && !Path.IsPathRooted(directory))
        {
            if (!uri.IsFile)
                return null;
            directory = uri.LocalPath;
        }

        return ImageSource.File(Path.Combine(_directory, directory, asset.FileName));
    }

    private sealed class Holder
    {
        public LottieComposition? Composition;
    }
}
