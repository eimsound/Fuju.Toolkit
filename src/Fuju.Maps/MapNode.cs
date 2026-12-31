using Fuju.Accessibility;
using Fuju.Input;
using Fuju.Platform;

namespace Fuju.Maps;

/// <summary>
/// An interactive vector map made by <see cref="MapsUI.Map(MapStyle, MapTileLoader)"/>: it draws a MapLibre style's layers
/// from the application's tiles, and its markers, children placed at geographic positions.
/// </summary>
/// <remarks>
/// <para>
/// Drag to pan (with inertia), scroll or pinch to zoom about the pointer, double-click to zoom in (Shift to zoom out). With
/// the keyboard: the arrows pan, <c>+</c> and <c>-</c> zoom (Shift doubles), Shift with the left and right arrows
/// turns the map. These follow maplibre-gl-js v6.22.0 src/ui/handler (drag_pan, scroll_zoom, click_zoom, keyboard,
/// handler_inertia). Moves are animated on the window's clock, at once when the system asks for reduced motion.
/// </para>
/// <para>
/// The map is a region to assistive technology (maplibre-gl-js src/ui/map.ts gives its canvas <c>role="region"</c>);
/// name it with <c>.AccessibleName(...)</c>. After the user moves it, it announces where it settled, politely. Markers
/// are in the Tab order; one that takes the focus out of view brings the map to it.
/// </para>
/// <para>The map is seen from straight above: there is no pitch and no 3D.</para>
/// </remarks>
public sealed class MapNode : Layout
{
    private const float DefaultWidth = 480; // Ours: the size of a map given no size.
    private const float DefaultHeight = 320;
    private const float PanStep = 100; // Source: maplibre-gl-js src/ui/handler/keyboard.ts defaultOptions panStep.
    private const float BearingStep = 15; // Source: keyboard.ts bearingStep.
    private const float InertiaLinearity = 0.3f; // Source: src/ui/handler_inertia.ts defaultInertiaOptions linearity.
    private const float InertiaDeceleration = 2500; // Source: handler_inertia.ts defaultPanInertiaOptions deceleration.
    private const float InertiaMaxSpeed = 1400; // Source: handler_inertia.ts defaultPanInertiaOptions maxSpeed.
    private const double WheelZoomRate = 1.0 / 450; // Source: src/ui/handler/scroll_zoom.ts wheelZoomRate.
    private const double DefaultZoomRate = 1.0 / 100; // Source: scroll_zoom.ts defaultZoomRate (trackpads, single wheel ticks).
    private const double WheelZoomDelta = 4.000244140625; // Source: scroll_zoom.ts wheelZoomDelta.
    private const double MaxScalePerFrame = 2; // Source: scroll_zoom.ts maxScalePerFrame.

    private static readonly TimeSpan s_stepDuration = TimeSpan.FromMilliseconds(300); // Source: keyboard.ts and click_zoom.ts easeTo duration 300.
    private static readonly TimeSpan s_easeDuration = TimeSpan.FromMilliseconds(500); // Source: src/ui/camera.ts easeTo default duration 500.
    private static readonly TimeSpan s_inertiaWindow = TimeSpan.FromMilliseconds(160); // Source: handler_inertia.ts BUFFER_CUTOFF.
    private static readonly TimeSpan s_announceDelay = TimeSpan.FromMilliseconds(750); // Ours: the camera settles before it is read.
    private static readonly Easing s_inertiaEasing = Easing.CubicBezier(0, 0, 0.3f, 1); // Source: handler_inertia.ts defaultInertiaOptions easing bezier(0, 0, 0.3, 1).
    private static readonly Easing s_defaultEasing = Easing.CubicBezier(0.25f, 0.1f, 0.25f, 1); // Source: src/util/util.ts defaultEasing bezier(0.25, 0.1, 0.25, 1).
    private static readonly Easing s_easeOut = Easing.CubicBezier(0.333f, 0.667f, 0.667f, 1); // Source: keyboard.ts easeOut t * (2 - t), a quadratic as a cubic Bézier.

    private readonly MapTransform _transform = new();
    private readonly MapRenderer _renderer;
    private readonly MapAnimator _animator;
    private readonly List<Action<MapCamera>> _cameraListeners = [];
    private readonly (TimeSpan Time, float X, float Y)[] _samples = new (TimeSpan, float, float)[16];
    private int _sampleStart, _sampleCount;

    private MapStyle _style;
    private MapTileLoader _loader;
    private bool _styleCamera = true;

    // A camera move in progress: from a state to another over a time, about a fixed point or not.
    private bool _easing;
    private TimeSpan _easeStart, _easeDuration;
    private Easing _easeCurve;
    private double _fromX, _fromY, _fromZoom, _fromBearing, _toX, _toY, _toZoom, _toBearing;
    private bool _easeAround;
    private double _aroundX, _aroundY;
    private Point _aroundScreen;
    private bool _easeStartPending;

    // The touches down on the map, by PointerEvent.PointerId: with two the fingers pinch and the map does not also pan with
    // one of them. A release outside the map is not reported to it; the id is then replaced by the next press that reuses it.
    private readonly uint[] _touches = new uint[10];
    private int _touchCount;

    private bool _pinching;
    private double _pinchBearing;
    private double _pinchZoom, _pinchX, _pinchY;
    private bool _announcePending;
    private TimeSpan _announceAt;
    private MapCamera _lastReported;

    internal MapNode(MapStyle style, MapTileLoader loader)
    {
        _style = style;
        _loader = loader;
        _renderer = new MapRenderer(_transform);
        _renderer.Changed += OnTilesChanged;
        _animator = new MapAnimator(this);
        if (style.Camera is { } camera)
            _transform.Jump(camera);
        _lastReported = _transform.Camera;
        ClipsContent = true;
        this.Role(SemanticRole.Region)
            .Focusable()
            .Draggable(OnDrag)
            .OnScroll(OnScroll)
            .OnPinch(OnPinch)
            .OnPointerPressed(OnPointerPressed)
            .OnPointerReleased(e => RemoveTouch(e.Event))
            .OnPointerCanceled(e =>
            {
                if (e.Event.PointerId == 0)
                    _touchCount = 0;
                else
                    RemoveTouch(e.Event);
            })
            .OnKeyDown(OnKey)
            .AccessibleAction(static () => MapStrings.Current.ZoomIn, () => StepZoom(1))
            .AccessibleAction(static () => MapStrings.Current.ZoomOut, () => StepZoom(-1))
            .AccessibleAction(static () => MapStrings.Current.ResetBearing, () => EaseTo(new MapCamera(Camera.Center, Camera.Zoom, 0), s_stepDuration));
    }

    // ---- Options ----

    /// <summary>The style drawn.</summary>
    public MapStyle Style
    {
        get => _style;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _style = value;
            if (IsMounted)
                _renderer.SetStyle(value, _loader);
            InvalidatePaint();
        }
    }

    /// <summary>Where tiles come from.</summary>
    public MapTileLoader TileLoader
    {
        get => _loader;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            _loader = value;
            if (IsMounted)
                _renderer.SetStyle(_style, value);
            InvalidatePaint();
        }
    }

    /// <summary>Whether dragging pans the map (on by default).</summary>
    public bool PanEnabled { get; set; } = true;

    /// <summary>Whether scrolling, pinching and double-clicking zoom the map (on by default).</summary>
    public bool ZoomEnabled { get; set; } = true;

    /// <summary>Whether the keyboard turns the map (on by default); the bearing can always be set.</summary>
    public bool RotateEnabled { get; set; } = true;

    /// <summary>Whether the keyboard moves the map when it has the focus (on by default).</summary>
    public bool KeyboardEnabled { get; set; } = true;

    /// <summary>The camera: where the map looks. Setting it jumps there; see <see cref="EaseTo"/> to move.</summary>
    public MapCamera Camera
    {
        get => _transform.Camera;
        set => Jump(value, fromUser: false);
    }

    /// <summary>The lowest and highest zoom levels the camera takes (-2 and 22 by default, as maplibre-gl-js src/ui/map.ts).</summary>
    public (double Min, double Max) ZoomRange
    {
        get => (_transform.MinZoom, _transform.MaxZoom);
        set
        {
            _transform.SetZoomRange(value.Min, value.Max);
            CameraMoved(fromUser: false);
        }
    }

    /// <summary>The area the camera keeps in view, or null for the whole world.</summary>
    public GeoBounds? MaxBounds
    {
        get => _transform.MaxBounds;
        set
        {
            _transform.SetMaxBounds(value);
            CameraMoved(fromUser: false);
        }
    }

    /// <summary>The last error the tile loader threw, if any.</summary>
    public Exception? LastTileError
    {
        get
        {
            foreach (TileStore store in _renderer.Stores)
            {
                if (store.LastError is { } e)
                    return e;
            }

            return null;
        }
    }

    internal MapRenderer Renderer => _renderer;

    internal MapTransform Transform => _transform;

    /// <summary>Raised when the camera changes, by the user or by code.</summary>
    public event Action<MapCamera>? CameraChanged;

    internal void AddCameraListener(Action<MapCamera> listener) => _cameraListeners.Add(listener);

    // ---- Camera ----

    /// <summary>Moves the camera to <paramref name="camera"/> over <paramref name="duration"/> (500 ms by default, as maplibre-gl-js easeTo), at once under reduced motion.</summary>
    public void EaseTo(MapCamera camera, TimeSpan? duration = null) =>
        StartEase(camera, duration ?? s_easeDuration, s_defaultEasing, around: null, fromUser: false);

    /// <summary>Moves the camera to show <paramref name="bounds"/> inside <paramref name="padding"/>, at the current bearing.</summary>
    /// <param name="bounds">The area to show.</param>
    /// <param name="padding">Space to leave at each edge, in pixels.</param>
    /// <param name="animate">Whether to ease there.</param>
    /// <param name="maxZoom">The highest zoom to go to.</param>
    public void FitBounds(GeoBounds bounds, Edges padding = default, bool animate = true, double maxZoom = double.PositiveInfinity)
    {
        EnsureSize();
        MapCamera target = _transform.CameraForBounds(bounds, _transform.Bearing, padding, maxZoom);
        if (animate)
            EaseTo(target);
        else
            Camera = target;
    }

    /// <summary>The geographic position under a point of the map.</summary>
    public LngLat ScreenToLngLat(Point point) => _transform.ScreenToLngLat(point.X, point.Y);

    /// <summary>Where a geographic position is on the map (its copy nearest the centre).</summary>
    public Point LngLatToScreen(LngLat position)
    {
        (double x, double y) = _transform.LngLatToScreen(position);
        return new Point((float)x, (float)y);
    }

    /// <summary>
    /// The features drawn under a point of the map, top layer first: fills that contain it, lines and circles within their
    /// width of it (and <paramref name="radius"/> more), and symbols whose text or icon bounds contain it.
    /// </summary>
    public IReadOnlyList<MapFeature> QueryFeatures(Point point, float radius = 0) => _renderer.QueryFeatures(point, radius);

    private void Jump(MapCamera camera, bool fromUser)
    {
        _styleCamera = false;
        _easing = false;
        if (camera == _transform.Camera)
            return;
        _transform.Jump(camera);
        CameraMoved(fromUser);
    }

    private void CameraMoved(bool fromUser)
    {
        InvalidatePaint();
        if (ChildCount > 0)
            InvalidateLayout();
        MapCamera camera = _transform.Camera;
        if (camera != _lastReported)
        {
            _lastReported = camera;
            CameraChanged?.Invoke(camera);
            foreach (Action<MapCamera> listener in _cameraListeners)
                listener(camera);
        }

        if (fromUser && WindowHost is { } host)
        {
            _announcePending = true;
            _announceAt = host.Clock.Now + s_announceDelay;
            _animator.Start();
        }
    }

    private int ChildCount => Children.Length;

    private void EnsureSize()
    {
        if (_transform.Width <= 0 && Bounds.Width > 0)
            _transform.Resize(Bounds.Width, Bounds.Height);
    }

    // ---- Moves ----

    private void StartEase(MapCamera target, TimeSpan duration, Easing easing, Point? around, bool fromUser)
    {
        _styleCamera = false;
        WindowHost? host = WindowHost;
        if (host is null || host.Clock.ReducesMotion || duration <= TimeSpan.Zero)
        {
            _easing = false;
            if (around is { } point)
                ZoomAround(target.Zoom, point);
            else
                _transform.Jump(target);
            CameraMoved(fromUser);
            return;
        }

        (_fromX, _fromY) = (_transform.CenterWorld.X / _transform.WorldSize, _transform.CenterWorld.Y / _transform.WorldSize);
        _fromZoom = _transform.Zoom;
        _fromBearing = _transform.Bearing;
        (double tx, double ty) = WebMercator.Project(target.Center);
        tx -= Math.Round(tx - _fromX); // The shorter way round the world.
        (_toX, _toY) = (tx, ty);
        _toZoom = Math.Clamp(target.Zoom, _transform.MinZoom, _transform.MaxZoom);
        _toBearing = _fromBearing + Math.IEEERemainder(target.Bearing - _fromBearing, 360);
        _easeAround = around.HasValue;
        if (around is { } a)
        {
            _aroundScreen = a;
            (double wx, double wy) = _transform.ScreenToWorld(a.X, a.Y);
            (_aroundX, _aroundY) = (wx / _transform.WorldSize, wy / _transform.WorldSize);
        }

        _easeDuration = duration;
        _easeCurve = easing;
        _easeStartPending = true;
        _easing = true;
        _easeFromUser = fromUser;
        _animator.Start();
    }

    private bool _easeFromUser;

    private void StepEase(TimeSpan now)
    {
        if (_easeStartPending)
        {
            _easeStart = now;
            _easeStartPending = false;
        }

        double t = Math.Clamp((now - _easeStart).TotalMilliseconds / _easeDuration.TotalMilliseconds, 0, 1);
        double k = _easeCurve.Evaluate((float)t);
        double zoom = _fromZoom + ((_toZoom - _fromZoom) * k);
        double bearing = _fromBearing + ((_toBearing - _fromBearing) * k);
        if (_easeAround)
        {
            _transform.SetState(_transform.CenterWorld.X / _transform.WorldSize, _transform.CenterWorld.Y / _transform.WorldSize, zoom, bearing);
            PlaceAround(_aroundX, _aroundY, _aroundScreen);
        }
        else
        {
            _transform.SetState(_fromX + ((_toX - _fromX) * k), _fromY + ((_toY - _fromY) * k), zoom, bearing);
        }

        if (t >= 1)
            _easing = false;
        CameraMoved(_easeFromUser);
    }

    /// <summary>Moves the centre so that the world point (normalised) is at a screen point, at the current zoom and bearing.</summary>
    private void PlaceAround(double wx, double wy, Point screen)
    {
        double world = _transform.WorldSize;
        double dx = screen.X - (_transform.Width / 2.0), dy = screen.Y - (_transform.Height / 2.0);
        double b = _transform.Bearing * Math.PI / 180;
        double cos = Math.Cos(b), sin = Math.Sin(b);
        double cx = (wx * world) - ((dx * cos) - (dy * sin));
        double cy = (wy * world) - ((dx * sin) + (dy * cos));
        _transform.SetState(cx / world, cy / world, _transform.Zoom, _transform.Bearing);
    }

    private void ZoomAround(double zoom, Point screen)
    {
        (double wx, double wy) = _transform.ScreenToWorld(screen.X, screen.Y);
        double world = _transform.WorldSize;
        _transform.SetState(_transform.CenterWorld.X / world, _transform.CenterWorld.Y / world, zoom, _transform.Bearing);
        PlaceAround(wx / world, wy / world, screen);
    }

    private void PanBy(float dx, float dy)
    {
        (double wx, double wy) = _transform.ScreenToWorld((_transform.Width / 2.0) - dx, (_transform.Height / 2.0) - dy);
        double world = _transform.WorldSize;
        _transform.SetState(wx / world, wy / world, _transform.Zoom, _transform.Bearing);
    }

    private void StepZoom(int direction)
    {
        EnsureSize();
        MapCamera c = Camera;
        StartEase(new MapCamera(c.Center, c.Zoom + direction, c.Bearing), s_stepDuration, s_easeOut, null, fromUser: true);
    }

    // ---- Input ----

    private void OnDrag(DragEventArgs e)
    {
        if (!PanEnabled)
            return;
        EnsureSize();
        TimeSpan now = WindowHost?.Clock.Now ?? TimeSpan.Zero;
        switch (e.Phase)
        {
            case DragPhase.Started:
                _easing = false;
                _sampleStart = _sampleCount = 0;
                AddSample(now, 0, 0);
                break;
            case DragPhase.Moved:
                if (_pinching || _touchCount >= 2)
                    break;
                PanBy(e.Delta.X, e.Delta.Y);
                AddSample(now, e.Delta.X, e.Delta.Y);
                CameraMoved(fromUser: true);
                break;
            case DragPhase.Ended:
                if (!_pinching && _touchCount < 2)
                    StartInertia(now);
                break;
        }
    }

    private void AddSample(TimeSpan time, float dx, float dy)
    {
        int index = (_sampleStart + _sampleCount) % _samples.Length;
        _samples[index] = (time, dx, dy);
        if (_sampleCount < _samples.Length)
            _sampleCount++;
        else
            _sampleStart = (_sampleStart + 1) % _samples.Length;
    }

    /// <summary>
    /// handler_inertia.ts: the pan of the last 160 ms carries on, at its speed times the linearity (at most 1,400 px/s),
    /// slowing at 2,500 px/s² times the linearity, along bezier(0, 0, 0.3, 1).
    /// </summary>
    private void StartInertia(TimeSpan now)
    {
        WindowHost? host = WindowHost;
        if (host is null || host.Clock.ReducesMotion)
            return;

        // drain the samples older than the window (handler_inertia.ts _drainInertiaBuffer).
        while (_sampleCount > 0 && now - _samples[_sampleStart].Time > s_inertiaWindow)
        {
            _sampleStart = (_sampleStart + 1) % _samples.Length;
            _sampleCount--;
        }

        if (_sampleCount < 2)
            return;
        float px = 0, py = 0;
        for (int i = 1; i < _sampleCount; i++)
        {
            (_, float x, float y) = _samples[(_sampleStart + i) % _samples.Length];
            px += x;
            py += y;
        }

        float amount = MathF.Sqrt((px * px) + (py * py));
        if (amount == 0)
            return;
        double seconds = (now - _samples[_sampleStart].Time).TotalSeconds;
        double speed = seconds > 0 ? Math.Min(amount * InertiaLinearity / seconds, InertiaMaxSpeed) : InertiaMaxSpeed; // clamp(amount * linearity / duration).
        double duration = speed / (InertiaDeceleration * InertiaLinearity);
        double travel = speed * (duration / 2);
        float fx = (float)(px / amount * travel), fy = (float)(py / amount * travel);
        Point centre = new(_transform.Width / 2, _transform.Height / 2);
        LngLat target = _transform.ScreenToLngLat(centre.X - fx, centre.Y - fy);
        StartEase(new MapCamera(target, _transform.Zoom, _transform.Bearing), TimeSpan.FromSeconds(duration), s_inertiaEasing, null, fromUser: true);
    }

    private void OnScroll(ScrollEventArgs e)
    {
        if (!ZoomEnabled || e.DeltaY == 0)
            return;
        EnsureSize();
        _easing = false;

        // scroll_zoom.ts: a trackpad's deltas and single wheel ticks at the default rate, larger wheel steps at the wheel
        // rate, through a sigmoid that keeps each step under a doubling; scrolling down zooms out.
        double delta = -e.DeltaY;
        double rate = !e.IsPrecise && Math.Abs(delta) > WheelZoomDelta ? WheelZoomRate : DefaultZoomRate;
        double scale = MaxScalePerFrame / (1 + Math.Exp(-Math.Abs(delta * rate)));
        if (delta < 0)
            scale = 1 / scale;
        ZoomAround(_transform.Zoom + Math.Log2(scale), e.Position);
        CameraMoved(fromUser: true);
        e.Handled = true;
    }

    private void OnPinch(PinchEventArgs e)
    {
        if (!ZoomEnabled)
            return;
        EnsureSize();
        switch (e.Phase)
        {
            case PinchPhase.Started:
                _easing = false;
                _pinching = true;
                _pinchZoom = _transform.Zoom;
                _pinchBearing = _transform.Bearing;
                (double wx, double wy) = _transform.ScreenToWorld(e.Centre.X, e.Centre.Y);
                (_pinchX, _pinchY) = (wx / _transform.WorldSize, wy / _transform.WorldSize);
                break;
            case PinchPhase.Changed when _pinching:
                if (e.Scale > 0)
                {
                    double world = _transform.WorldSize;
                    // The fingers turn the map under them: PinchEventArgs.Rotation is clockwise on the screen and a bearing
                    // turns the map counter-clockwise (north is bearing degrees anticlockwise of up), so it is subtracted.
                    double bearing = RotateEnabled ? _pinchBearing - (e.Rotation * 180 / Math.PI) : _transform.Bearing;
                    _transform.SetState(_transform.CenterWorld.X / world, _transform.CenterWorld.Y / world, _pinchZoom + Math.Log2(e.Scale), bearing);
                    PlaceAround(_pinchX, _pinchY, e.Centre); // The point under the fingers stays under them.
                    CameraMoved(fromUser: true);
                }

                break;
            case PinchPhase.Ended:
            case PinchPhase.Cancelled:
                _pinching = false;
                break;
        }
    }

    private void RemoveTouch(in PointerEvent e)
    {
        if (e.PointerType != PointerType.Touch)
            return;
        for (int i = 0; i < _touchCount; i++)
        {
            if (_touches[i] == e.PointerId)
            {
                _touches[i] = _touches[--_touchCount];
                return;
            }
        }
    }

    private void OnPointerPressed(PointerEventArgs e)
    {
        if (e.Event.PointerType == PointerType.Touch)
        {
            uint id = e.Event.PointerId;
            if (Array.IndexOf(_touches, id, 0, _touchCount) < 0 && _touchCount < _touches.Length)
                _touches[_touchCount++] = id;
            if (_touchCount > 1)
                return; // A second finger is a pinch, not a double tap.
        }

        // click_zoom.ts: a double click zooms in by one level about the point, Shift zooms out.
        if (e.ClickCount != 2 || e.Button != PointerButton.Primary || !ZoomEnabled)
            return;
        EnsureSize();
        int direction = (e.Modifiers & KeyModifiers.Shift) != 0 ? -1 : 1;
        MapCamera c = Camera;
        StartEase(new MapCamera(c.Center, c.Zoom + direction, c.Bearing), s_stepDuration, s_defaultEasing, e.Position, fromUser: true);
        e.Handled = true;
    }

    private void OnKey(KeyEventArgs e)
    {
        if (!KeyboardEnabled || e.Target != this)
            return;
        EnsureSize();
        bool shift = (e.Modifiers & KeyModifiers.Shift) != 0;
        int x = 0, y = 0, zoom = 0, turn = 0;
        Key key = e.Key;
        if (key == Key.ArrowLeft)
        {
            if (shift)
                turn = -1;
            else
                x = -1;
        }
        else if (key == Key.ArrowRight)
        {
            if (shift)
                turn = 1;
            else
                x = 1;
        }
        else if (key == Key.ArrowUp && !shift)
        {
            y = -1;
        }
        else if (key == Key.ArrowDown && !shift)
        {
            y = 1;
        }
        else if (key.IsCharacter && key.CodePoint is '+' or '=')
        {
            zoom = 1;
        }
        else if (key.IsCharacter && key.CodePoint is '-' or '_')
        {
            zoom = -1;
        }
        else
        {
            return;
        }

        if (turn != 0 && !RotateEnabled)
            return;
        if (zoom != 0 && !ZoomEnabled)
            return;
        if ((x != 0 || y != 0) && !PanEnabled)
            return;

        MapCamera c = Camera;
        LngLat center = c.Center;
        if (x != 0 || y != 0)
            center = _transform.ScreenToLngLat((_transform.Width / 2.0) + (x * PanStep), (_transform.Height / 2.0) + (y * PanStep));
        double z = c.Zoom + (zoom * (shift ? 2 : 1));
        StartEase(new MapCamera(center, z, c.Bearing + (turn * BearingStep)), s_stepDuration, s_easeOut, null, fromUser: true);
        e.Handled = true;
    }

    // ---- Frames ----

    private bool Tick(TimeSpan now, bool reduceMotion)
    {
        bool running = false;
        if (_easing)
        {
            if (reduceMotion)
            {
                _easeStartPending = false;
                _easeStart = now - _easeDuration;
            }

            StepEase(now);
            running |= _easing;
        }

        if (_renderer.Placement.IsFading)
        {
            running |= _renderer.Fade(now, reduceMotion);
            InvalidatePaint(); // Include the frame which reaches the target, also under reduced motion.
        }

        if (_announcePending)
        {
            if (now >= _announceAt && !_easing)
            {
                _announcePending = false;
                WindowHost?.Announce(MapStrings.At(this).FormatCamera(Camera, UiLocale.At(this)), LiveRegion.Polite);
            }
            else
            {
                running = true;
            }
        }

        return running;
    }

    private void OnTilesChanged()
    {
        InvalidatePaint();
    }

    /// <inheritdoc/>
    protected override void OnMount()
    {
        base.OnMount();
        if (WindowHost is { } host)
            _renderer.Shaper = new TextSystemShaper(host.TextSystem);
        _renderer.SetStyle(_style, _loader);
    }

    /// <inheritdoc/>
    protected override void OnUnmount()
    {
        _animator.Stop();
        _renderer.SetStyle(null, null);
        _renderer.Shaper = null;
        base.OnUnmount();
    }

    /// <inheritdoc/>
    protected override Size Arrange(LayoutChildren children, Constraints constraints)
    {
        float width = constraints.HasBoundedWidth ? constraints.MaxWidth : DefaultWidth;
        float height = constraints.HasBoundedHeight ? constraints.MaxHeight : DefaultHeight;
        Size size = constraints.Constrain(new Size(width, height));
        if (size.Width != _transform.Width || size.Height != _transform.Height)
        {
            _transform.Resize(size.Width, size.Height);
            if (_styleCamera && _style.Camera is { } camera)
                _transform.Jump(camera);
            InvalidatePaint();
        }

        for (int i = 0; i < children.Count; i++)
        {
            LayoutChild child = children[i];
            Size s = child.Measure(Constraints.Loose(size));
            Point p = child.Node is MapMarker marker ? LngLatToScreen(marker.Position) : new Point(size.Width / 2, size.Height / 2);
            child.Place(p.X - (s.Width / 2), p.Y - (s.Height / 2));
        }

        return size;
    }

    /// <inheritdoc/>
    protected override void PaintContent(PaintContext context)
    {
        base.PaintContent(context);
        _renderer.Update();
        _renderer.Paint(context);
        if (_renderer.Placement.IsFading)
            _animator.Start();
    }

    // ---- Markers ----

    internal void AddMarker(MapMarker marker)
    {
        AddChild(marker);
        marker.Map = this;
    }

    internal void InvalidateMarkers() => InvalidateLayout();

    /// <summary>Brings a marker that takes the keyboard's focus into view.</summary>
    internal void Reveal(MapMarker marker)
    {
        Point p = LngLatToScreen(marker.Position);
        if (p.X >= 0 && p.Y >= 0 && p.X <= _transform.Width && p.Y <= _transform.Height)
            return;
        MapCamera c = Camera;
        StartEase(new MapCamera(marker.Position, c.Zoom, c.Bearing), s_easeDuration, s_defaultEasing, null, fromUser: false);
    }

    private sealed class MapAnimator(MapNode map) : IAnimator
    {
        private bool _running;

        public void Start()
        {
            if (_running || map.WindowHost is not { } host)
                return;
            _running = true;
            map._renderer.Placement.Pause();
            host.Clock.Add(this);
        }

        public void Stop()
        {
            if (!_running)
                return;
            _running = false;
            map.WindowHost?.Clock.Remove(this);
        }

        public bool Tick(TimeSpan now, bool reduceMotion)
        {
            bool running = map.Tick(now, reduceMotion);
            if (!running)
                _running = false;
            return running;
        }
    }
}
