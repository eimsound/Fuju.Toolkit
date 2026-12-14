using Fuju.Accessibility;
using Fuju.Imaging;
using Fuju.Lottie.Playback;
using Fuju.Lottie.Rendering;

namespace Fuju.Lottie;

/// <summary>A Lottie player; see <see cref="LottieUI.Lottie(LottieSource)"/>.</summary>
/// <remarks>
/// <para>
/// The player moves on with its window's clock (<see cref="WindowHost.Clock"/>), by the time between frames times the
/// frame rate times the speed, so a slow frame does not slow the animation; it runs only while it is playing and shown,
/// and asks for no frame otherwise. Each paint evaluates the animation at the frame into a display list: layers, groups,
/// masks, mattes and painted paths, every shape modifier applied.
/// </para>
/// <para>
/// The display list is drawn with Fuju's paint context: paths filled and stroked with colours and linear and radial
/// gradients (with the highlight's focal point) and dashes, layers composited at their opacity and blend mode,
/// precompositions clipped, track mattes and masks (as clips or layer operators), images (each asset loaded through
/// Fuju's image cache while the player is shown, drawn once it is decoded), and text in a system font, stroked where the
/// file says, where the file does not carry its glyphs.
/// </para>
/// </remarks>
public sealed class LottieNode : Node, IAnimator
{
    private readonly LottiePlayback _playback = new();
    private readonly DisplayList _list = new();
    private readonly DisplayListPainter _painter = new();
    private LottieSource? _source;
    private LottieComposition? _composition;
    private LottieEvaluator? _evaluator;
    private Exception? _failure;
    private bool _playing = true;
    private bool _started; // Playing turned on after the node was shown: an explicit play, which reduced motion lets run.
    private int _loops = 1;
    private double _speed = 1;
    private double? _segmentFrom;
    private double? _segmentTo;
    private string? _markerFrom;
    private string? _markerTo;
    private double? _still;
    private Stretch _stretch = Fuju.Stretch.Uniform;
    private Action? _completed;
    private Action<Exception>? _failed;
    private Action<double>? _setProgress;
    private double _written = double.NaN; // The progress last written to the application, whose echo is not a seek.
    private double _requested = double.NaN; // A progress the application set before the animation was read.
    private AnimationClock? _clock;
    private long _last = -1;
    private ImageHandle?[] _images = [];
    private Bitmap?[] _bitmaps = [];

    internal LottieNode(LottieSource? source)
    {
        _source = source;
    }

    /// <summary>The animation shown, once read; null before the player is shown, without a source, or when reading it failed.</summary>
    public LottieComposition? Composition => _composition;

    /// <summary>Why the animation could not be read, or null.</summary>
    public Exception? Failure => _failure;

    /// <summary>The frame shown, in the animation's frames.</summary>
    public double Frame => _playback.Frame;

    /// <summary>The position in the segment played, from 0 at its first frame to 1 at its last.</summary>
    public double Progress => _playback.Progress;

    /// <summary>Whether the player is moving on with the clock now.</summary>
    public bool IsRunning => _clock is { } clock && clock.IsAnimating(this);

    /// <summary>Whether a play that does not repeat for ever has reached its end.</summary>
    public bool IsCompleted => _playback.IsFinished;

    internal LottiePlayback Playback => _playback;

    /// <summary>The display list of the last paint, for tests.</summary>
    internal DisplayList DisplayList => _list;

    // ---- Settings (the modifiers of LottieUI) ----

    internal void SetSource(LottieSource? source)
    {
        if (ReferenceEquals(source, _source))
            return;
        _source = source;
        if (IsMounted)
        {
            Load();
            Reset();
        }
    }

    internal void SetPlaying(bool playing)
    {
        if (playing == _playing)
            return;
        _playing = playing;
        if (!IsMounted)
            return;
        if (playing)
        {
            _started = true;
            if (_playback.IsFinished)
                _playback.Restart(_speed < 0); // Playing again after the end plays from the start.
            StartIfDue();
        }
        else
        {
            Stop();
        }
    }

    internal void SetLoops(int loops)
    {
        _loops = Math.Max(0, loops);
        _playback.Loops = _loops;
    }

    internal void SetSpeed(double speed)
    {
        _speed = double.IsFinite(speed) ? speed : 1;
        if (IsMounted)
            StartIfDue();
    }

    internal void SetSegment(double? from, double? to, string? markerFrom, string? markerTo)
    {
        if (from == _segmentFrom && to == _segmentTo && markerFrom == _markerFrom && markerTo == _markerTo)
            return;
        (_segmentFrom, _segmentTo, _markerFrom, _markerTo) = (from, to, markerFrom, markerTo);
        if (IsMounted)
            Reset();
    }

    internal void SetStillFrame(double? progress) => _still = progress;

    internal void SetStretch(Stretch stretch)
    {
        if (stretch == _stretch)
            return;
        _stretch = stretch;
        InvalidateLayout();
    }

    internal void AddCompleted(Action completed) => _completed += completed;

    internal void AddFailed(Action<Exception> failed)
    {
        _failed += failed;
        if (_failure is { } failure)
            failed(failure);
    }

    internal void SetProgressWriter(Action<double> write) => _setProgress = write;

    internal void RequestProgress(double progress)
    {
        if (progress.Equals(_written))
            return; // The echo of the player's own write.
        if (_composition is null)
        {
            _requested = progress;
            return;
        }

        _playback.Seek(progress);
        _written = progress;
        Report();
        InvalidatePaint();
        StartIfDue();
    }

    // ---- Lifetime ----

    /// <inheritdoc/>
    protected override void OnMount()
    {
        _started = false;
        Load();
        Reset();
    }

    /// <inheritdoc/>
    protected override void OnUnmount()
    {
        Stop();
        _clock = null;
        ReleaseImages();
    }

    private void Load()
    {
        _composition = null;
        _evaluator = null;
        _failure = null;
        ReleaseImages();
        if (_source is { } source)
        {
            try
            {
                _composition = source.Load();
                _evaluator = new LottieEvaluator(_composition.Model);
                LoadImages(source, _composition);
            }
            catch (Exception e) when (e is LottieFormatException or IOException or UnauthorizedAccessException)
            {
                _failure = e;
                _failed?.Invoke(e);
            }
        }

        InvalidateLayout();
    }

    /// <summary>
    /// Starts loading the image of each image asset, embedded or resolved (<see cref="LottieSource.ResolveImage"/>), at its
    /// natural size, which is drawn stretched over the asset's; the cache repaints the player when one is ready.
    /// </summary>
    private void LoadImages(LottieSource source, LottieComposition composition)
    {
        if (composition.Images.Count == 0 || !IsMounted)
            return;
        _images = new ImageHandle?[composition.Images.Count];
        _bitmaps = new Bitmap?[_images.Length];
        for (int i = 0; i < _images.Length; i++)
        {
            LottieImageAsset asset = composition.Images[i];
            if (source.ResolveImage(asset) is { } image)
                _images[i] = ImageCache.Load(image, this);
        }
    }

    /// <summary>Whether every image the animation shows has been decoded (or has failed), for the tests.</summary>
    internal bool ImagesReady => Array.TrueForAll(_images, h => h is null || h.IsLoaded || h.Error is not null);

    private void ReleaseImages()
    {
        foreach (ImageHandle? handle in _images)
            handle?.Dispose();
        _images = [];
        _bitmaps = [];
    }

    /// <summary>Starts a play of the segment: at mount, and when the source or the segment changes.</summary>
    private void Reset()
    {
        Stop();
        if (_composition is not { } composition)
            return;
        (double from, double to) = Segment(composition);
        _playback.SetRange(from, to);
        _playback.Loops = _loops;
        _playback.Restart(_speed < 0);
        if (ReducesMotion && !_started)
            ShowStill();
        if (!double.IsNaN(_requested))
        {
            _playback.Seek(_requested);
            _written = _requested;
            _requested = double.NaN;
        }

        Report();
        InvalidatePaint();
        StartIfDue();
    }

    /// <summary>
    /// The segment's frames: the markers', or the frames given, held within the animation. The whole animation runs from
    /// <c>round(ip)</c> for <c>floor(op − ip)</c> frames, and a marker from <c>tm</c> for <c>dr</c> frames (to the end
    /// without one), as lottie-web 5.12.2's <c>AnimationItem</c> sets them (<c>configAnimation</c>, <c>goToAndPlay</c>).
    /// </summary>
    private (double From, double To) Segment(LottieComposition composition)
    {
        double start = Math.Floor(composition.InPoint + 0.5);
        double stop = start + Math.Floor(composition.OutPoint - composition.InPoint);
        double from = start, to = stop;
        if (_markerFrom is { } first && composition.FindMarker(first) is { } a)
        {
            from = a.Frame;
            if (_markerTo is { } last && composition.FindMarker(last) is { } b)
                to = b.Frame;
            else if (_markerTo is null && a.DurationFrames > 0)
                to = a.Frame + a.DurationFrames;
        }
        else if (_markerFrom is null)
        {
            from = _segmentFrom ?? from;
            to = _segmentTo ?? to;
        }

        from = Math.Clamp(from, start, Math.Max(start, stop));
        to = Math.Clamp(to, from, Math.Max(from, stop));
        return (from, to);
    }

    private bool ReducesMotion => WindowHost?.Clock.ReducesMotion ?? false;

    /// <summary>Reduced motion: the still frame, the end of a single play or the start of a repeating one unless the application chose.</summary>
    private void ShowStill()
    {
        if (_still is { } still)
            _playback.Seek(still);
        else if (_loops == 1)
            _playback.Finish(_speed < 0);
        else
            _playback.Seek(_speed < 0 ? 1 : 0);
    }

    private bool Due => _composition is not null && _playing && _speed != 0 && !_playback.IsFinished && (_started || !ReducesMotion);

    private void StartIfDue()
    {
        if (!Due || WindowHost is not { IsShowing: true } host || host.Clock.IsAnimating(this))
            return;
        _clock = host.Clock;
        _last = -1;
        host.Clock.Add(this);
    }

    private void Stop()
    {
        _clock?.Remove(this);
        _last = -1;
    }

    /// <summary>Writes the progress to the application when it has a progress binding and the progress changed.</summary>
    private void Report()
    {
        double progress = _playback.Progress;
        if (_setProgress is null || progress.Equals(_written))
            return;
        _written = progress;
        _setProgress(progress);
    }

    bool IAnimator.Tick(TimeSpan now, bool reduceMotion)
    {
        if (!IsEffectivelyVisible || _composition is not { } composition)
        {
            _last = -1; // Hidden: no frames, and the time hidden does not count; painting it again starts the clock again.
            return false;
        }

        if (reduceMotion && !_started)
        {
            ShowStill();
            Report();
            InvalidatePaint();
            _last = -1;
            return false;
        }

        if (!Due)
        {
            _last = -1;
            return false;
        }

        long ticks = now.Ticks;
        if (_last < 0)
        {
            _last = ticks; // The first frame shows where the play starts.
            InvalidatePaint();
            return true;
        }

        double seconds = (ticks - _last) / (double)TimeSpan.TicksPerSecond;
        _last = ticks;
        bool completed = _playback.Advance(seconds * composition.FrameRate * _speed);
        Report();
        InvalidatePaint();
        if (completed)
        {
            _last = -1;
            _completed?.Invoke(); // It may play again (a new segment, Playing on again): then the clock keeps it.
        }

        return Due;
    }

    // ---- Layout, painting, accessibility ----

    /// <inheritdoc/>
    protected override Size MeasureContent(LayoutPass pass, in Constraints constraints, in Edges padding)
    {
        if (_composition is not { } composition)
            return constraints.Constrain(default);
        return constraints.Constrain(Natural(new Size(composition.Width, composition.Height), constraints, _stretch));
    }

    /// <summary>The size of the content for the animation's size under constraints, as Fuju's image measures (ImageNode.Natural).</summary>
    internal static Size Natural(Size natural, in Constraints c, Stretch stretch)
    {
        if (!(natural.Width > 0 && natural.Height > 0))
            return default;
        switch (stretch)
        {
            case Fuju.Stretch.None:
                return natural;
            case Fuju.Stretch.Fill:
                return new Size(Math.Clamp(natural.Width, c.MinWidth, c.MaxWidth), Math.Clamp(natural.Height, c.MinHeight, c.MaxHeight));
            default:
                float fit = MathF.Min(c.MaxWidth / natural.Width, c.MaxHeight / natural.Height); // Infinite when unbounded.
                float k = MathF.Min(1, fit);
                float demand = MathF.Max(c.MinWidth / natural.Width, c.MinHeight / natural.Height);
                if (demand > k)
                    k = MathF.Min(demand, fit);
                return new Size(natural.Width * k, natural.Height * k);
        }
    }

    /// <summary>The transform from the animation's coordinates to a box's: stretched as asked, centred.</summary>
    internal static Matrix3x2 Place(Size natural, Rect box, Stretch stretch)
    {
        if (!(natural.Width > 0 && natural.Height > 0))
            return Matrix3x2.Identity;
        float sx = box.Width / natural.Width, sy = box.Height / natural.Height;
        (sx, sy) = stretch switch
        {
            Fuju.Stretch.None => (1f, 1f),
            Fuju.Stretch.Fill => (sx, sy),
            Fuju.Stretch.UniformToFill => (MathF.Max(sx, sy), MathF.Max(sx, sy)),
            _ => (MathF.Min(sx, sy), MathF.Min(sx, sy)),
        };
        float x = box.X + ((box.Width - (natural.Width * sx)) / 2);
        float y = box.Y + ((box.Height - (natural.Height * sy)) / 2);
        return Matrix3x2.CreateScale(sx, sy) * Matrix3x2.CreateTranslation(x, y);
    }

    /// <inheritdoc/>
    protected override void PaintContent(PaintContext context)
    {
        if (_evaluator is null || _composition is not { } composition)
            return;
        if (Due && !IsRunning)
            StartIfDue(); // Shown again after it was hidden.
        Edges padding = ResolvedPadding;
        var box = new Rect(padding.Left, padding.Top, Bounds.Size.Width - padding.Horizontal, Bounds.Size.Height - padding.Vertical);
        if (!(box.Width > 0 && box.Height > 0))
            return;
        Matrix3x2 view = Place(new Size(composition.Width, composition.Height), box, _stretch);

        // The frame, in the node's coordinates, its curves flattened (where they must be) within a quarter of a device pixel.
        _evaluator.Evaluate(_playback.Frame, _list, view, 0.25f / MathF.Max(context.Scale, 1e-3f));
        // Filled or unscaled, the animation may be larger than the box: what lies outside it is not shown, as an image's.
        bool clips = _stretch is Fuju.Stretch.UniformToFill or Fuju.Stretch.None;
        if (clips && !context.PushClip(box, default))
            return;
        for (int i = 0; i < _images.Length; i++)
            _bitmaps[i] = _images[i]?.Bitmap;
        _painter.Paint(context, _list, WindowHost?.TextSystem, new Rect(0, 0, Bounds.Size.Width, Bounds.Size.Height), _bitmaps);
        if (clips)
            context.PopClip();
    }

    /// <inheritdoc/>
    protected override SemanticRole SemanticRoleHint => SemanticRole.Image;
}
