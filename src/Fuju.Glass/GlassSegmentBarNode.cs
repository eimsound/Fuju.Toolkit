using System.Numerics;
using Fuju.Accessibility;
using Fuju.Input;

namespace Fuju.Glass;

/// <summary>
/// A glass-on-glass segmented control matching iOS Liquid Glass (<c>_UILiquidLensView</c> + <c>_UIFlexInteraction</c>) optics and
/// multi-stage jelly physics: a recessed resting pill below crisp glyphs crossfades into an oversized zero-blur refractive lens
/// above them on press/drag/slide, driven by underdamped trailing squish-bulge, acceleration jelly oscillation, and track flex.
/// </summary>
public sealed class GlassSegmentBarNode : Layout, IAnimator
{
    private const float DragThreshold = 2.5f;
    private const float HoverIdleDecaySeconds = 1.5f;

    private static readonly GlassMaterial s_defaultTrackMaterial = GlassMaterial.Frosted
        .WithBlurRadius(16f)
        .WithTintOpacity(0.24f)
        .WithSpecularIntensity(0.78f);

    private static readonly GlassMaterial s_defaultCapsuleMaterial = GlassMaterial.Liquid
        .WithBlurRadius(0f)
        .WithBezelWidth(24f)
        .WithRefractionStrength(22f)
        .WithDispersion(0.24f)
        .WithTintOpacity(0.025f)
        .WithVibrancy(1.12f)
        .WithSpecularIntensity(1.15f);

    private static readonly Spring s_widthSpringSpec = new(240f, 0.82f, 0.05f);
    private static readonly Spring s_dragLeadSpringSpec = new(740f, 0.94f, 0.05f);
    private static readonly Spring s_liftSpringSpec = new(560f, 1.0f, 0.001f);
    private static readonly Spring s_trailSpringSpec = new(105f, 0.62f, 0.05f);
    private static readonly Spring s_stretchRiseSpringSpec = new(260f, 0.85f, 0.0005f);
    private static readonly Spring s_stretchRelaxSpringSpec = new(340f, 1.0f, 0.0005f);
    private static readonly Spring s_offsetYSpringSpec = new(240f, 0.62f, 0.05f);
    private static readonly Spring s_trackFlexSpringSpec = new(260f, 0.82f, 0.0005f);

    private readonly Func<int> _selected;
    private readonly Action<int> _select;
    private readonly Node[] _items;
    private readonly EffectPass[] _passes = new EffectPass[2];
    private readonly Vector4[] _params = new Vector4[6];

    private Rect[] _itemSlots;
    private int[] _childItemIndices;
    private int _slotCount;
    private int _semanticSelectionVersion;
    private Effect? _appearanceEffect;

    private GlassMaterial _trackMaterial = s_defaultTrackMaterial;
    private GlassMaterial _capsuleMaterial = s_defaultCapsuleMaterial;
    private Spring _motionSpring = new(270f, 0.81f, 0.05f);
    private float _gap = 4f;
    private float _rubberBandResistance = 0.018f;
    private bool _equalItemWidths;

    // Layout & target tracking
    private bool _placed;
    private bool _lastRtl;
    private int _targetSlotIndex = -1;
    private float _trackMinCenterX;
    private float _trackMaxCenterX;
    private float _slotTopY;
    private float _slotHeight;

    // Capsule translational, trailing, width, lift, 2D offset & track flex springs
    private SpringAxis _centerSpring;
    private SpringAxis _widthSpring;
    private SpringAxis _liftSpring;
    private SpringAxis _trailSpring;
    private SpringAxis _stretchPulseSpring;
    private SpringAxis _offsetYSpring;
    private SpringAxis _trackScaleSpring;
    private SpringAxis _trackShiftSpring;

    private float _capsuleCenterX;
    private float _capsuleWidth;
    private float _dragTargetCenterX;
    private float _dragTargetOffsetY;
    private float _capsuleOffsetY;
    private float _lift;
    private float _trackFlexScale = 1f;
    private float _trackFlexShift;

    // Click travel metadata for trailing landing squish, rebound & leading-wall pinning
    private float _travelDir;
    private float _dragTravelDir;
    private float _moveStartX;
    private float _moveDistance;
    private float _stretchHoldRemaining;
    private bool _passedLandingPeak;

    // Viscoelastic drag force resonator (tau 35ms, omega = 8.6, zeta = 0.36) and resolved scales
    private float _vSmooth;
    private float _prevSpeed;
    private float _dragU;
    private float _dragUd;
    private float _clickStretch;
    private float _clickFlatten;
    private float _scaleX = 1f;
    private float _scaleY = 1f;
    private float _glow;

    // Pointer / drag state
    private Point _pointerLocal;
    private Point _pressStartLocal;
    private float _grabOffsetX;
    private float _lastDragX;
    private float _dragVelX;
    private float _overdragSigned;
    private float _overdragResisted;
    private TimeSpan _lastDragTime;
    private TimeSpan _lastTickTime;
    private float _idleElapsed;
    private bool _hovered;
    private bool _pressed;
    private bool _draggingFollow;
    private bool _dragMovedPastThreshold;
    private bool _grabbedCapsule;
    private bool _hasTickTime;
    private bool _animating;

    /// <summary>Creates an elastic glass capsule navigation bar bound to a selected index.</summary>
    /// <param name="selectedIndex">Tracked selector returning the active item index.</param>
    /// <param name="select">Callback invoked when the user selects or snaps to an item.</param>
    /// <param name="items">Child item nodes (labels, icons, or custom content) arranged horizontally inside the bar.</param>
    public GlassSegmentBarNode(Func<int> selectedIndex, Action<int> select, params ReadOnlySpan<Node> items)
    {
        ArgumentNullException.ThrowIfNull(selectedIndex);
        ArgumentNullException.ThrowIfNull(select);

        _selected = selectedIndex;
        _select = select;
        _items = new Node[items.Length];
        _itemSlots = items.Length > 0 ? new Rect[items.Length] : [];
        _childItemIndices = items.Length > 0 ? new int[items.Length] : [];
        ContentPadding = new Insets(4f);
        _trackScaleSpring.SnapTo(1f);

        for (int i = 0; i < items.Length; i++)
        {
            Node item = items[i] ?? throw new ArgumentNullException(nameof(items), "A segment bar item cannot be null.");
            item.SemanticBehaviour ??= new SegmentItemSemantics(this, i);
            _items[i] = item;
            AddChild(item);
        }

        this.Role(SemanticRole.TabList);
        this.Focusable(true);
        this.OnControlKeyDown(OnKeyDown);
        this.Draggable(OnDrag, threshold: 0f, axis: Orientation.Horizontal); // A finger moving vertically scrolls the page.
        this.OnPointerMoved(HandleHoverMoved);

        Binding<int>.Start(this, () => SelectedIndex, static (n, v) => ((GlassSegmentBarNode)n).OnSelectionChanged(v));
    }

    /// <summary>The active visible item index clamped to valid items (or <c>-1</c> when empty or all hidden); tracked.</summary>
    public int SelectedIndex
    {
        get
        {
            if (_items.Length == 0)
                return -1;

            int clamped = Math.Clamp(_selected(), 0, _items.Length - 1);
            if (_items[clamped].IsVisible)
                return clamped;

            for (int i = 0; i < _items.Length; i++)
            {
                if (_items[i].IsVisible)
                    return i;
            }

            return -1;
        }
    }

    /// <summary>Optical glass material of the stationary base track behind the sliding capsule.</summary>
    public GlassMaterial TrackMaterial
    {
        get => _trackMaterial;
        set
        {
            if (_trackMaterial.Equals(value))
                return;
            _trackMaterial = value;
            InvalidatePaint();
        }
    }

    /// <summary>Optical glass material of the lifted refractive selection lens.</summary>
    public GlassMaterial CapsuleMaterial
    {
        get => _capsuleMaterial;
        set
        {
            if (_capsuleMaterial.Equals(value))
                return;
            _capsuleMaterial = value;
            InvalidatePaint();
        }
    }

    /// <summary>Damped spring controlling translational sliding of the selection lens.</summary>
    public Spring MotionSpring
    {
        get => _motionSpring;
        set
        {
            if (_motionSpring.Equals(value))
                return;
            _motionSpring = value;
        }
    }

    /// <summary>Spacing between adjacent item slots along the bar in logical pixels.</summary>
    public float Gap
    {
        get => _gap;
        set
        {
            float clamped = MathF.Max(0f, value);
            if (_gap == clamped)
                return;
            _gap = clamped;
            InvalidateLayout();
        }
    }

    /// <summary>
    /// Strength of the hyperbolic boundary resistance curve <c>d / (1 + d * k)</c> when dragging past either end of the bar.
    /// Higher values increase stiffness near the edges.
    /// </summary>
    public float RubberBandResistance
    {
        get => _rubberBandResistance;
        set
        {
            float clamped = MathF.Max(0.001f, value);
            if (_rubberBandResistance == clamped)
                return;
            _rubberBandResistance = clamped;
        }
    }

    /// <summary>Whether all items share equal widths based on the widest item instead of fitting individually.</summary>
    public bool EqualItemWidths
    {
        get => _equalItemWidths;
        set
        {
            if (_equalItemWidths == value)
                return;
            _equalItemWidths = value;
            InvalidateLayout();
        }
    }

    /// <summary>Item nodes contained in the bar in logical order.</summary>
    public ReadOnlySpan<Node> Items => _items;

    /// <summary>Current rendered bounds of the selection pill/lens in local logical coordinates.</summary>
    public Rect CapsuleBounds => ComputeCapsuleRect();

    /// <summary>Current horizontal velocity of the selection lens center in logical pixels per second.</summary>
    public float CapsuleVelocityX =>
        _draggingFollow
            ? (MathF.Abs(_centerSpring.Velocity) > 1f ? _centerSpring.Velocity : _dragVelX)
            : _centerSpring.Velocity;

    /// <summary>Current horizontal elastic stretch/squish factor (<c>1.0</c> at rest).</summary>
    public float CapsuleScaleX => _scaleX;

    /// <summary>Current vertical elastic flatten/bulge factor (<c>1.0</c> at rest).</summary>
    public float CapsuleScaleY => _scaleY;

    /// <summary>Current normalized lift amount (<c>0</c> = recessed resting pill, <c>1</c> = expanded clear refractive lens).</summary>
    public float CapsuleLift => _lift;

    /// <summary>Whether the lens is visibly lifted above item content (<see cref="CapsuleLift"/> &gt; <c>0.01</c>).</summary>
    public bool IsLifted => _lift > 0.01f;

    /// <summary>Current pointer caustic highlight intensity in <c>[0, 1]</c>.</summary>
    public float PointerGlow => _glow;

    /// <summary>Whether the user is actively dragging the selection capsule.</summary>
    public bool IsDragging => _draggingFollow;

    /// <summary>Whether the lens springs, jelly oscillators, or caustic highlights are currently animating.</summary>
    public bool IsAnimating => _animating;

    /// <summary>Advances springs, lift transition, three-part jelly dynamics, and caustic glow by one frame.</summary>
    public bool Tick(TimeSpan now, bool reduceMotion)
    {
        if (!_animating)
            return false;

        float dt;
        if (!_hasTickTime || now < _lastTickTime)
        {
            _lastTickTime = now;
            _hasTickTime = true;
            dt = 1f / 60f;
        }
        else if (now == _lastTickTime)
        {
            return true;
        }
        else
        {
            dt = Math.Clamp((float)(now - _lastTickTime).TotalSeconds, 0.001f, 0.05f);
            _lastTickTime = now;
        }

        if (!_pressed && _hovered)
        {
            _idleElapsed += dt;
            if (_idleElapsed > HoverIdleDecaySeconds)
                _hovered = false;
        }

        float targetGlow = _pressed ? 1.0f : (_hovered ? 0.55f : 0f);
        float targetSlotCenterX = (_placed && (uint)_targetSlotIndex < (uint)_slotCount)
            ? _itemSlots[_targetSlotIndex].X + _itemSlots[_targetSlotIndex].Width * 0.5f
            : _capsuleCenterX;
        float activeSlotW = (_placed && (uint)_targetSlotIndex < (uint)_slotCount)
            ? MathF.Max(_itemSlots[_targetSlotIndex].Width, 1f)
            : MathF.Max(_capsuleWidth, 1f);

        if (reduceMotion)
        {
            if (_placed && !_draggingFollow && (uint)_targetSlotIndex < (uint)_slotCount)
            {
                _capsuleCenterX = targetSlotCenterX;
                _capsuleWidth = activeSlotW;
            }
            else if (_draggingFollow)
            {
                _capsuleCenterX = _dragTargetCenterX;
                _capsuleWidth = InterpolateSlotWidth(Math.Clamp(_capsuleCenterX, _trackMinCenterX, _trackMaxCenterX));
            }
            _centerSpring.SnapTo(_capsuleCenterX);
            _widthSpring.SnapTo(_capsuleWidth);
            _trailSpring.SnapTo(_capsuleCenterX);
            float rmLift = (_pressed || _draggingFollow) ? 1f : 0f;
            _lift = rmLift;
            _liftSpring.SnapTo(rmLift);
            _capsuleOffsetY = _draggingFollow ? _dragTargetOffsetY : 0f;
            _offsetYSpring.SnapTo(_capsuleOffsetY);
            _stretchPulseSpring.SnapTo(0f);
            _stretchHoldRemaining = 0f;
            _trackScaleSpring.SnapTo(1f);
            _trackShiftSpring.SnapTo(0f);
            _trackFlexScale = 1f;
            _trackFlexShift = 0f;
            _vSmooth = 0f;
            _prevSpeed = 0f;
            _dragU = 0f;
            _dragUd = 0f;
            _passedLandingPeak = false;
            _clickStretch = 0f;
            _clickFlatten = 0f;
            _travelDir = 0f;
            _dragTravelDir = 0f;
            _scaleX = 1f;
            _scaleY = 1f;
            _dragVelX = 0f;
            _glow = targetGlow;
            _animating = _pressed || _hovered || _draggingFollow;
            InvalidatePaint();
            return _animating;
        }

        float glowRate = MathF.Min(1f, dt * 14f);
        _glow += (targetGlow - _glow) * glowRate;

        float leadPrev = _capsuleCenterX;

        // 1. Primary translation & width adaptation (lead spring 740, 0.94 during drag; motion spring on click/release)
        if (!_draggingFollow)
        {
            _centerSpring.Advance(dt, false);
            _widthSpring.Advance(dt, false);
            _capsuleCenterX = _centerSpring.Value;
            _capsuleWidth = MathF.Max(1f, _widthSpring.Value);
        }
        else
        {
            _centerSpring.Retarget(_dragTargetCenterX, s_dragLeadSpringSpec);
            _centerSpring.Advance(dt, false);
            _capsuleCenterX = _centerSpring.Value;

            float interpW = InterpolateSlotWidth(Math.Clamp(_capsuleCenterX, _trackMinCenterX, _trackMaxCenterX));
            _widthSpring.Retarget(interpW, s_dragLeadSpringSpec);
            _widthSpring.Advance(dt, false);
            _capsuleWidth = MathF.Max(1f, _widthSpring.Value);
            _dragVelX *= MathF.Exp(-dt * 8f);
        }

        float leadNow = _capsuleCenterX;

        // 2. Dual-state lift (critically damped spring ~250ms without overshoot)
        bool shouldLift = _pressed || _draggingFollow ||
            MathF.Abs(_capsuleCenterX - targetSlotCenterX) > MathF.Max(4f, activeSlotW * 0.05f);
        float desiredLift = shouldLift ? 1f : 0f;
        _liftSpring.Retarget(desiredLift, s_liftSpringSpec);
        _liftSpring.Advance(dt, false);
        _lift = Math.Clamp(_liftSpring.Value, -0.02f, 1.18f);

        // 3. Base track _UIFlexInteraction micro-scale (1.025x) & subtle boundary overdrag shift
        float desiredTrackScale = (_pressed || _draggingFollow) ? 1.025f : 1f;
        float desiredTrackShift = _draggingFollow ? Math.Clamp(_overdragSigned * 0.08f, -3.5f, 3.5f) : 0f;
        _trackScaleSpring.Retarget(desiredTrackScale, s_trackFlexSpringSpec);
        _trackScaleSpring.Advance(dt, false);
        _trackShiftSpring.Retarget(desiredTrackShift, s_trackFlexSpringSpec);
        _trackShiftSpring.Advance(dt, false);
        _trackFlexScale = _trackScaleSpring.Value;
        _trackFlexShift = _trackShiftSpring.Value;

        // 4. 2D vertical rubber-band offset spring
        float desiredOffsetY = _draggingFollow ? _dragTargetOffsetY : 0f;
        _offsetYSpring.Retarget(desiredOffsetY, s_offsetYSpringSpec);
        _offsetYSpring.Advance(dt, false);
        _capsuleOffsetY = _offsetYSpring.Value;

        // 5. Part B: Trailing underdamped spring (105, 0.62) for multi-round landing rebound
        _trailSpring.Retarget(_capsuleCenterX, s_trailSpringSpec);
        _trailSpring.Advance(dt, false);

        // 6. Part A: Two-stage click stretch hold & relaxation wave
        if (_draggingFollow)
        {
            _stretchHoldRemaining = 0f;
            _stretchPulseSpring.Retarget(0f, s_stretchRelaxSpringSpec);
        }
        else if (_stretchHoldRemaining > 0f)
        {
            _stretchHoldRemaining -= dt;
            if (_stretchHoldRemaining <= 0f)
            {
                _stretchHoldRemaining = 0f;
                _stretchPulseSpring.Start(_stretchPulseSpring.Value, 0f, _stretchPulseSpring.Velocity, s_stretchRelaxSpringSpec);
            }
        }
        _stretchPulseSpring.Advance(dt, false);
        _clickStretch = _draggingFollow ? 0f : Math.Clamp(_stretchPulseSpring.Value, 0f, 0.22f);
        _clickFlatten = _clickStretch * 0.45f;

        // 7. Part C: Fixed-substep viscoelastic drag force resonator (h <= 1/120s, omega = 8.6 rad/s, zeta = 0.36)
        float cellW = MathF.Max(activeSlotW, 40f);
        float vCells = _draggingFollow ? (leadNow - leadPrev) / (dt * cellW) : 0f;
        int substeps = Math.Max(1, (int)MathF.Ceiling(dt * 120f));
        float h = dt / substeps;
        for (int s = 0; s < substeps; s++)
        {
            _vSmooth += (1f - MathF.Exp(-h / 0.035f)) * (vCells - _vSmooth);
            float speed = MathF.Abs(_vSmooth);
            float dspeedDt = (speed - _prevSpeed) / h;
            _prevSpeed = speed;
            float forceTarget = Math.Clamp(0.0068f * speed + 0.0033f * dspeedDt, -0.50f, 0.50f);
            float accel = 73.96f * (forceTarget - _dragU) - 6.192f * _dragUd;
            _dragUd += accel * h;
            _dragU += _dragUd * h;
        }
        if (_draggingFollow && MathF.Abs(_vSmooth) > 0.35f)
            _dragTravelDir = MathF.Sign(_vSmooth);
        else if (!_draggingFollow)
            _dragTravelDir = 0f;

        float dragScaleXDelta;
        float dragScaleYDelta;
        if (_dragU >= 0f)
        {
            float dx = SoftLimit(_dragU, 0.16f);
            dragScaleXDelta = dx;
            dragScaleYDelta = -1.35f * dx;
        }
        else
        {
            float sq = SoftLimit(-_dragU, 0.15f);
            dragScaleXDelta = -0.92f * sq;
            dragScaleYDelta = 1.85f * sq;
        }

        // 8. Compose Part A + Part B + Part C + overdrag stretch into final capsule scales
        float flightStretch = 0f;
        float reboundStretch = 0f;
        float landingSquish = 0f;
        if (!_draggingFollow && _travelDir != 0f)
        {
            float headVel = _centerSpring.Velocity;
            float trailLag = _travelDir * (_capsuleCenterX - _trailSpring.Value);
            float trailOvershoot = MathF.Max(0f, -trailLag);
            if (trailOvershoot > 2f)
                _passedLandingPeak = true;

            float relImpactVel = _travelDir * (_trailSpring.Velocity - headVel);
            if (trailLag > 0f)
            {
                if (_passedLandingPeak)
                    reboundStretch = 0.06f * MathF.Tanh(trailLag / MathF.Max(activeSlotW * 0.45f, 32f));
                else
                    flightStretch = 0.04f * MathF.Tanh(trailLag / MathF.Max(activeSlotW * 2.0f, 90f));
            }

            float progress = _moveDistance > 1f
                ? Math.Clamp(_travelDir * (_capsuleCenterX - _moveStartX) / _moveDistance, 0f, 1.5f)
                : 1f;
            float brakingFactor = Math.Clamp((progress - 0.50f) / 0.35f, 0f, 1f);
            float overshootNorm = trailOvershoot / MathF.Max(activeSlotW * 0.50f, 36f);
            float closingNorm = brakingFactor * MathF.Max(0f, relImpactVel) / 1350f;
            landingSquish = 0.16f * MathF.Tanh(overshootNorm * 1.45f + closingNorm * 0.70f);
        }

        float overdragStretch = _draggingFollow
            ? 0.025f * MathF.Tanh(MathF.Abs(_overdragSigned) / 32f)
            : 0f;

        float positiveStretch = _clickStretch + flightStretch + reboundStretch + overdragStretch + MathF.Max(0f, dragScaleXDelta);
        float totalSquish = landingSquish + MathF.Max(0f, -dragScaleXDelta);

        _scaleX = Math.Clamp(1f + positiveStretch - totalSquish, 0.78f, 1.32f);

        float nonDragFlatten = MathF.Min(
            0.09f,
            _clickFlatten + (flightStretch + reboundStretch + overdragStretch) * 0.22f);
        float landingBulge = landingSquish * 1.45f;
        _scaleY = Math.Clamp(1f + landingBulge + dragScaleYDelta - nonDragFlatten, 0.84f, 1.34f);

        InvalidatePaint();

        bool settled =
            !_draggingFollow &&
            !_pressed &&
            !_hovered &&
            !_centerSpring.Active &&
            !_widthSpring.Active &&
            !_liftSpring.Active &&
            !_trailSpring.Active &&
            !_stretchPulseSpring.Active &&
            _stretchHoldRemaining <= 0f &&
            !_offsetYSpring.Active &&
            !_trackScaleSpring.Active &&
            !_trackShiftSpring.Active &&
            MathF.Abs(_glow) < 0.004f &&
            MathF.Abs(_lift - desiredLift) < 0.001f &&
            MathF.Abs(_capsuleOffsetY) < 0.02f &&
            MathF.Abs(_dragU) < 0.0005f &&
            MathF.Abs(_dragUd) < 0.005f &&
            MathF.Abs(_vSmooth) < 0.005f &&
            MathF.Abs(_prevSpeed) < 0.005f &&
            MathF.Abs(_scaleX - 1f) < 0.0008f &&
            MathF.Abs(_scaleY - 1f) < 0.0008f;

        if (settled)
        {
            _glow = 0f;
            _lift = desiredLift;
            _liftSpring.SnapTo(desiredLift);
            _trailSpring.SnapTo(_capsuleCenterX);
            _offsetYSpring.SnapTo(0f);
            _capsuleOffsetY = 0f;
            _dragTargetOffsetY = 0f;
            _stretchPulseSpring.SnapTo(0f);
            _stretchHoldRemaining = 0f;
            _trackScaleSpring.SnapTo(1f);
            _trackShiftSpring.SnapTo(0f);
            _trackFlexScale = 1f;
            _trackFlexShift = 0f;
            _vSmooth = 0f;
            _prevSpeed = 0f;
            _dragU = 0f;
            _dragUd = 0f;
            _passedLandingPeak = false;
            _scaleX = 1f;
            _scaleY = 1f;
            _clickStretch = 0f;
            _clickFlatten = 0f;
            _travelDir = 0f;
            _dragTravelDir = 0f;
            _dragVelX = 0f;
            _hasTickTime = false;
            _animating = false;
            return false;
        }

        return true;
    }

    /// <inheritdoc />
    protected override Size Arrange(LayoutChildren children, Constraints constraints)
    {
        if (_items.Length == 0)
        {
            _slotCount = 0;
            _placed = false;
            SetTargetSlotIndex(-1);
            return constraints.Constrain(Size.Zero);
        }

        if (_itemSlots.Length < _items.Length)
            _itemSlots = new Rect[_items.Length];
        Array.Clear(_itemSlots, 0, _items.Length);

        int count = children.Count;
        if (_childItemIndices.Length < count)
            _childItemIndices = new int[count];

        int visibleCount = 0;
        int itemCursor = 0;
        for (int c = 0; c < count; c++)
        {
            Node childNode = children[c].Node;
            int mapped = -1;
            for (int k = itemCursor; k < _items.Length; k++)
            {
                if (ReferenceEquals(_items[k], childNode))
                {
                    mapped = k;
                    itemCursor = k + 1;
                    break;
                }
            }

            if (mapped < 0)
            {
                for (int k = 0; k < _items.Length; k++)
                {
                    if (ReferenceEquals(_items[k], childNode))
                    {
                        mapped = k;
                        break;
                    }
                }
            }

            _childItemIndices[c] = mapped;
            if (childNode.IsVisible)
                visibleCount++;
        }

        if (visibleCount == 0)
        {
            for (int c = 0; c < count; c++)
            {
                LayoutChild child = children[c];
                child.Measure(Constraints.Tight(Size.Zero));
                child.Place(0f, 0f);
            }

            _slotCount = _items.Length;
            _placed = false;
            SetTargetSlotIndex(-1);
            return constraints.Constrain(Size.Zero);
        }

        bool stretched = constraints.HasBoundedWidth &&
            ((HorizontalSelfAlignment is { } align && (byte)align == (byte)Align.Stretch) ||
             constraints.MinWidth >= constraints.MaxWidth - 0.01f);

        float totalGap = visibleCount > 1 ? _gap * (visibleCount - 1) : 0f;
        float maxW = constraints.HasBoundedWidth ? MathF.Max(0f, constraints.MaxWidth - totalGap) : float.PositiveInfinity;
        float maxChildW = 0f;
        float maxChildH = 0f;
        float totalMeasuredW = 0f;

        for (int c = 0; c < count; c++)
        {
            LayoutChild child = children[c];
            if (!child.Node.IsVisible)
            {
                child.Measure(Constraints.Tight(Size.Zero));
                continue;
            }

            Size measured = child.Measure(new Constraints(0f, maxW, 0f, constraints.MaxHeight));
            maxChildW = MathF.Max(maxChildW, measured.Width);
            maxChildH = MathF.Max(maxChildH, measured.Height);
            totalMeasuredW += measured.Width;
        }

        float rowHeight = Math.Clamp(maxChildH, constraints.MinHeight, constraints.MaxHeight);
        float targetTotalContentW = _equalItemWidths ? maxChildW * visibleCount : totalMeasuredW;
        if (stretched && targetTotalContentW + totalGap < constraints.MaxWidth)
            targetTotalContentW = MathF.Max(0f, constraints.MaxWidth - totalGap);
        else if (constraints.MinWidth > 0f && targetTotalContentW + totalGap < constraints.MinWidth)
            targetTotalContentW = MathF.Max(0f, constraints.MinWidth - totalGap);

        float equalSlotW = targetTotalContentW / visibleCount;
        float extraPerItem = (!_equalItemWidths && totalMeasuredW > 0f && targetTotalContentW > totalMeasuredW)
            ? (targetTotalContentW - totalMeasuredW) / visibleCount
            : 0f;

        bool rtl = (byte)children.Direction == (byte)LayoutDirection.RightToLeft;
        float x = 0f;
        int visibleSeen = 0;
        for (int c = 0; c < count; c++)
        {
            LayoutChild child = children[c];
            if (!child.Node.IsVisible)
            {
                child.Place(0f, 0f);
                continue;
            }

            float slotW = _equalItemWidths ? equalSlotW : (child.Size.Width + extraPerItem);
            float childX = x + MathF.Max(0f, (slotW - child.Size.Width) * 0.5f);
            float childY = MathF.Max(0f, (rowHeight - child.Size.Height) * 0.5f);
            child.Place(childX, childY);

            int origIdx = _childItemIndices[c];
            if ((uint)origIdx < (uint)_itemSlots.Length)
                _itemSlots[origIdx] = new Rect(x, 0f, slotW, rowHeight);

            visibleSeen++;
            x += slotW + (visibleSeen < visibleCount ? _gap : 0f);
        }

        _slotCount = _items.Length;
        Size own = constraints.Constrain(new Size(MathF.Max(0f, x), rowHeight));

        float padLeft = ResolvedPadding.Left;
        float padTop = ResolvedPadding.Top;
        float minCenter = float.PositiveInfinity;
        float maxCenter = float.NegativeInfinity;
        for (int i = 0; i < _slotCount; i++)
        {
            Rect logicalSlot = _itemSlots[i];
            if (logicalSlot.Width <= 0f)
                continue;
            float physicalX = padLeft + (rtl ? own.Width - logicalSlot.X - logicalSlot.Width : logicalSlot.X);
            float physicalY = padTop + logicalSlot.Y;
            var physicalSlot = new Rect(physicalX, physicalY, logicalSlot.Width, logicalSlot.Height);
            _itemSlots[i] = physicalSlot;

            float center = physicalSlot.X + physicalSlot.Width * 0.5f;
            minCenter = MathF.Min(minCenter, center);
            maxCenter = MathF.Max(maxCenter, center);
        }

        _trackMinCenterX = float.IsFinite(minCenter) ? minCenter : own.Width * 0.5f;
        _trackMaxCenterX = float.IsFinite(maxCenter) ? maxCenter : own.Width * 0.5f;
        _slotTopY = padTop;
        _slotHeight = rowHeight;

        SyncSelectionLayout(SelectedIndexUntracked(), rtl);
        return own;
    }

    /// <inheritdoc />
    protected override void OnMount()
    {
        base.OnMount();
        GlassAppearance.Changed += InvalidatePaint;
        if (WindowHost is { } host)
        {
            _appearanceEffect = host.RootScope.Run(() => Effect.Start(() =>
            {
                _ = GlassAppearance.StyleModeKey.Get(this);
                _ = GlassAppearance.TintAmountKey.Get(this);
                _ = GlassAppearance.ReducesTransparencyKey.Get(this);
                InvalidatePaint();
            }));
            if (_animating)
                host.Clock.Add(this);
        }
    }

    /// <inheritdoc />
    protected override void OnUnmount()
    {
        _appearanceEffect?.Dispose();
        _appearanceEffect = null;
        GlassAppearance.Changed -= InvalidatePaint;
        if (WindowHost is { } host)
            host.Clock.Remove(this);
        _animating = false;
        base.OnUnmount();
    }

    /// <inheritdoc />
    protected override void PaintContent(PaintContext context)
    {
        Size size = Bounds.Size;
        if (size.Width <= 0f || size.Height <= 0f || _slotCount == 0 || !_placed)
            return;

        float ts = _trackFlexScale;
        float tw = size.Width * ts;
        float th = size.Height * ts;
        float tx = (size.Width - tw) * 0.5f + _trackFlexShift;
        float ty = (size.Height - th) * 0.5f;
        Rect trackRect = new(tx, ty, tw, th);
        CornerRadii trackRadii = ResolveTrackRadii(trackRect);

        Theme theme = context.Theme;
        if ((byte)theme.Variant == (byte)ThemeVariant.HighContrast)
        {
            HighContrastColors hc = theme.HighContrastColors;
            Rect hcCap = ComputeCapsuleRect();
            CornerRadii hcCapRadii = ResolveCapsuleRadii(hcCap);
            context.FillQuad(trackRect, hc.Window, hc.WindowText, new Edges(1f), trackRadii);
            context.FillQuad(hcCap, hc.Window, hc.Highlight, new Edges(3f), hcCapRadii);
            return;
        }

        bool dark = theme.IsDark;
        GlassAppearance.Resolve(this, context.ReducesTransparency, out GlassStyleMode styleMode, out float tintAmount, out bool reducesTransparency);
        GlassMaterial trackMat = GlassAppearance.ApplyStyleMode(_trackMaterial, styleMode);
        GlassMaterial capMat = GlassAppearance.ApplyStyleMode(_capsuleMaterial, styleMode);

        if ((byte)styleMode == (byte)GlassStyleMode.Identity)
        {
            Rect idRect = ComputeRestingPillRect();
            CornerRadii idRadii = ResolveCapsuleRadii(idRect);
            if (reducesTransparency)
            {
                // Ours: opaque selected indicator pill without a full-width track under Identity + Reduce Transparency.
                Color idOpaqueFill = dark ? Color.Rgb(64, 68, 78) : Color.Rgb(255, 255, 255);
                Color idOpaqueBorder = dark ? Color.White with { A = 0.24f } : Color.Black with { A = 0.16f };
                context.FillQuad(idRect, idOpaqueFill, idOpaqueBorder, new Edges(1f), idRadii);
            }
            else
            {
                Color idFill = dark
                    ? Color.White with { A = 0.14f }
                    : Color.Black with { A = 0.085f };
                Color idBorder = dark
                    ? Color.White with { A = 0.10f }
                    : Color.Black with { A = 0.05f };
                context.FillQuad(idRect, idFill, idBorder, new Edges(0.75f), idRadii);
            }
            return;
        }

        if (reducesTransparency)
        {
            if ((byte)trackMat.Kind != (byte)GlassKind.Identity)
                GlassSurfaceNode.EmitReducedTransparencyQuad(context, trackRect, trackRadii, trackMat, dark);

            Rect rtCap = _lift > 0.01f ? ComputeCapsuleRect() : ComputeRestingPillRect();
            CornerRadii rtCapRadii = ResolveCapsuleRadii(rtCap);
            // Ours: crisp opaque capsule tones when accessibility Reduce Transparency is enabled.
            Color baseCapFill = dark ? Color.Rgb(64, 68, 78) : Color.Rgb(255, 255, 255);
            Color capFill = baseCapFill;
            if (capMat.Tint.A > 0f)
            {
                float mix = Math.Clamp(0.35f * capMat.Tint.A, 0f, 1f);
                capFill = new Color(
                    baseCapFill.R + (capMat.Tint.R - baseCapFill.R) * mix,
                    baseCapFill.G + (capMat.Tint.G - baseCapFill.G) * mix,
                    baseCapFill.B + (capMat.Tint.B - baseCapFill.B) * mix,
                    1f);
            }
            Color capBorder = dark ? Color.White with { A = 0.24f } : Color.Black with { A = 0.16f };
            context.FillQuad(rtCap, capFill, capBorder, new Edges(1f), rtCapRadii);
            return;
        }

        if ((byte)trackMat.Kind != (byte)GlassKind.Identity)
        {
            Color trackTint = GlassSurfaceNode.ResolveTint(trackMat, dark);
            var trackPtr = new Point(_pointerLocal.X - trackRect.X, _pointerLocal.Y - trackRect.Y);
            GlassSurfaceNode.EmitMaterialLayer(
                context, _passes, _params, trackRect, trackRadii, trackMat, trackTint, dark, trackPtr, _glow, tintAmount: tintAmount);
        }

        // Recessed resting pill drawn beneath child labels/icons, quickly crossfading out as lift passes 0.15.
        float restingAlpha = (byte)capMat.Kind == (byte)GlassKind.Identity
            ? 1f
            : Math.Clamp(1f - MathF.Max(_lift, 0f) / 0.15f, 0f, 1f);
        if (restingAlpha > 0.005f)
        {
            Rect restingRect = ComputeRestingPillRect();
            CornerRadii restingRadii = ResolveCapsuleRadii(restingRect);
            Color pillFill = dark
                ? Color.White with { A = 0.14f * restingAlpha }
                : Color.Black with { A = 0.085f * restingAlpha };
            Color pillBorder = dark
                ? Color.White with { A = 0.10f * restingAlpha }
                : Color.Black with { A = 0.05f * restingAlpha };
            context.FillQuad(restingRect, pillFill, pillBorder, new Edges(0.75f), restingRadii);
        }
    }

    /// <inheritdoc />
    protected override void PaintChildren(PaintContext context)
    {
        base.PaintChildren(context);

        Size size = Bounds.Size;
        if (size.Width <= 0f || size.Height <= 0f || _slotCount == 0 || !_placed)
            return;

        Theme theme = context.Theme;
        if ((byte)theme.Variant == (byte)ThemeVariant.HighContrast)
            return;

        GlassAppearance.Resolve(this, context.ReducesTransparency, out GlassStyleMode styleMode, out float tintAmount, out bool reducesTransparency);
        if (reducesTransparency || (byte)styleMode == (byte)GlassStyleMode.Identity)
            return;

        GlassMaterial capMat = GlassAppearance.ApplyStyleMode(_capsuleMaterial, styleMode);
        if ((byte)capMat.Kind == (byte)GlassKind.Identity)
            return;

        float fade = Math.Clamp(_lift, 0f, 1f);
        if (fade <= 0.01f)
            return;

        // Stabilized fade avoids glyph-edge shimmer during initial/final micro-lift frames.
        float stableFade = 1f - (1f - fade) * (1f - fade);
        Rect capsuleRect = ComputeCapsuleRect();
        bool dark = theme.IsDark;
        Color capsuleTint = GlassSurfaceNode.ResolveTint(capMat, dark);
        byte matKind = (byte)capMat.Kind;
        if (matKind == (byte)GlassKind.Liquid ||
            matKind == (byte)GlassKind.Clear ||
            matKind == (byte)GlassKind.Prismatic)
        {
            GlassSurfaceNode.EmitLiquidLensLayer(
                context,
                _passes,
                _params,
                capsuleRect,
                capMat,
                capsuleTint,
                dark,
                _pointerLocal,
                _glow,
                lift: stableFade,
                lensOpacity: stableFade);
        }
        else
        {
            var capsulePtr = new Point(_pointerLocal.X - capsuleRect.X, _pointerLocal.Y - capsuleRect.Y);
            CornerRadii capsuleRadii = ResolveCapsuleRadii(capsuleRect);
            GlassSurfaceNode.EmitMaterialLayer(
                context,
                _passes,
                _params,
                capsuleRect,
                capsuleRadii,
                capMat,
                capsuleTint,
                dark,
                capsulePtr,
                _glow,
                opacity: stableFade,
                tintAmount: tintAmount);
        }
    }

    private int SelectedIndexUntracked()
    {
        if (_items.Length == 0)
            return -1;

        int clamped = Math.Clamp(Reactive.Untracked(_selected), 0, _items.Length - 1);
        if (_items[clamped].IsVisible)
            return clamped;

        for (int i = 0; i < _items.Length; i++)
        {
            if (_items[i].IsVisible)
                return i;
        }

        return -1;
    }

    private int ReadTrackedSelectedIndex()
    {
        Track(ref _semanticSelectionVersion);
        return SelectedIndex;
    }

    private void SetTargetSlotIndex(int index)
    {
        if (_targetSlotIndex == index)
            return;
        _targetSlotIndex = index;
        Changed(ref _semanticSelectionVersion);
    }

    private void SyncSelectionLayout(int selected, bool rtl)
    {
        if ((uint)selected >= (uint)_slotCount || _itemSlots[selected].Width <= 0f)
        {
            int fallback = FindFirstVisibleSlot();
            if (fallback < 0)
            {
                _placed = false;
                SetTargetSlotIndex(-1);
                return;
            }
            selected = fallback;
        }

        Rect slot = _itemSlots[selected];
        float targetCenter = slot.X + slot.Width * 0.5f;
        float targetWidth = MathF.Max(slot.Width, 1f);

        bool rtlChanged = _placed && _lastRtl != rtl;
        if (!_placed || rtlChanged)
        {
            _centerSpring.SnapTo(targetCenter);
            _widthSpring.SnapTo(targetWidth);
            _trailSpring.SnapTo(targetCenter);
            _liftSpring.SnapTo(0f);
            _offsetYSpring.SnapTo(0f);
            _stretchPulseSpring.SnapTo(0f);
            _stretchHoldRemaining = 0f;
            _trackScaleSpring.SnapTo(1f);
            _trackShiftSpring.SnapTo(0f);
            _capsuleCenterX = targetCenter;
            _dragTargetCenterX = targetCenter;
            _dragTargetOffsetY = 0f;
            _capsuleOffsetY = 0f;
            _capsuleWidth = targetWidth;
            _lift = 0f;
            _vSmooth = 0f;
            _prevSpeed = 0f;
            _dragU = 0f;
            _dragUd = 0f;
            _passedLandingPeak = false;
            _dragTravelDir = 0f;
            SetTargetSlotIndex(selected);
            _placed = true;
            _lastRtl = rtl;
            return;
        }

        _lastRtl = rtl;
        if (!_draggingFollow && selected != _targetSlotIndex)
        {
            AnimateToSlot(selected, preserveVelocity: true);
        }
        else if (!_draggingFollow && !_centerSpring.Active && !_widthSpring.Active)
        {
            _capsuleCenterX = targetCenter;
            _dragTargetCenterX = targetCenter;
            _capsuleWidth = targetWidth;
            _centerSpring.SnapTo(targetCenter);
            _widthSpring.SnapTo(targetWidth);
            _trailSpring.SnapTo(targetCenter);
        }
    }

    private void OnSelectionChanged(int selected)
    {
        if (_placed && (uint)selected < (uint)_slotCount && _itemSlots[selected].Width > 0f && selected != _targetSlotIndex && !_draggingFollow)
            AnimateToSlot(selected, preserveVelocity: true);
        else
            InvalidatePaint();
    }

    private void AnimateToSlot(int index, bool preserveVelocity)
    {
        if ((uint)index >= (uint)_slotCount || _itemSlots[index].Width <= 0f)
            return;

        SetTargetSlotIndex(index);
        Rect slot = _itemSlots[index];
        float targetCenter = slot.X + slot.Width * 0.5f;
        float targetWidth = MathF.Max(slot.Width, 1f);

        if (WindowHost is { } host && host.Clock.ReducesMotion)
        {
            SnapAllReducedMotion(targetCenter, targetWidth);
            return;
        }

        float delta = targetCenter - _capsuleCenterX;
        float absDelta = MathF.Abs(delta);
        if (absDelta > 4f)
        {
            _travelDir = MathF.Sign(delta);
            _moveStartX = _capsuleCenterX;
            _moveDistance = absDelta;
            _passedLandingPeak = false;

            float targetAmp = 0.14f * Math.Clamp(absDelta / MathF.Max(targetWidth, 72f), 0.55f, 1.15f);
            _stretchPulseSpring.Start(_stretchPulseSpring.Value, targetAmp, _stretchPulseSpring.Velocity, s_stretchRiseSpringSpec);
            _stretchHoldRemaining = 0.100f;
        }

        float velX = preserveVelocity ? _centerSpring.Velocity : 0f;
        float velW = preserveVelocity ? _widthSpring.Velocity : 0f;
        _centerSpring.Start(_capsuleCenterX, targetCenter, velX, _motionSpring);
        _widthSpring.Start(_capsuleWidth, targetWidth, velW, s_widthSpringSpec);
        _trailSpring.Retarget(_capsuleCenterX, s_trailSpringSpec);

        bool shouldLift = _pressed || absDelta > MathF.Max(4f, targetWidth * 0.05f);
        _liftSpring.Retarget(shouldLift ? 1f : 0f, s_liftSpringSpec);

        BeginAnimation(WindowHost?.Clock);
        InvalidatePaint();
    }

    private void AnimateToSlotWithVelocity(int index, float velocityX)
    {
        if ((uint)index >= (uint)_slotCount || _itemSlots[index].Width <= 0f)
            return;

        SetTargetSlotIndex(index);
        Rect slot = _itemSlots[index];
        float targetCenter = slot.X + slot.Width * 0.5f;
        float targetWidth = MathF.Max(slot.Width, 1f);

        if (WindowHost is { } host && host.Clock.ReducesMotion)
        {
            SnapAllReducedMotion(targetCenter, targetWidth);
            return;
        }

        float delta = targetCenter - _capsuleCenterX;
        if (MathF.Abs(delta) > 4f)
        {
            _travelDir = MathF.Sign(delta);
            _moveStartX = _capsuleCenterX;
            _moveDistance = MathF.Abs(delta);
            _passedLandingPeak = false;
        }

        float initialVel = Math.Clamp(velocityX, -2200f, 2200f);
        _centerSpring.Start(_capsuleCenterX, targetCenter, initialVel, _motionSpring);
        _widthSpring.Start(_capsuleWidth, targetWidth, 0f, s_widthSpringSpec);
        _trailSpring.Retarget(_capsuleCenterX, s_trailSpringSpec);

        bool shouldLift = _pressed || MathF.Abs(delta) > MathF.Max(4f, targetWidth * 0.05f);
        _liftSpring.Retarget(shouldLift ? 1f : 0f, s_liftSpringSpec);

        BeginAnimation(WindowHost?.Clock);
        InvalidatePaint();
    }

    private void SnapAllReducedMotion(float targetCenter, float targetWidth)
    {
        _centerSpring.SnapTo(targetCenter);
        _widthSpring.SnapTo(targetWidth);
        _trailSpring.SnapTo(targetCenter);
        _stretchPulseSpring.SnapTo(0f);
        _stretchHoldRemaining = 0f;
        _offsetYSpring.SnapTo(0f);
        _trackScaleSpring.SnapTo(1f);
        _trackShiftSpring.SnapTo(0f);
        _capsuleCenterX = targetCenter;
        _dragTargetCenterX = targetCenter;
        _dragTargetOffsetY = 0f;
        _capsuleOffsetY = 0f;
        _capsuleWidth = targetWidth;
        _trackFlexScale = 1f;
        _trackFlexShift = 0f;
        _lift = 0f;
        _liftSpring.SnapTo(0f);
        _scaleX = 1f;
        _scaleY = 1f;
        _clickStretch = 0f;
        _clickFlatten = 0f;
        _travelDir = 0f;
        _dragTravelDir = 0f;
        _passedLandingPeak = false;
        _vSmooth = 0f;
        _prevSpeed = 0f;
        _dragU = 0f;
        _dragUd = 0f;
        InvalidatePaint();
    }

    private void HandleHoverMoved(PointerEventArgs e)
    {
        if (_draggingFollow)
            return;

        _hovered = true;
        _idleElapsed = 0f;
        _pointerLocal = e.Position;
        BeginAnimation(e.Window.Clock);
        InvalidatePaint();
    }

    private void OnDrag(DragEventArgs e)
    {
        if (_slotCount == 0 || !_placed)
            return;

        TimeSpan now = WindowHost?.Clock.Now ?? TimeSpan.Zero;
        byte phase = (byte)e.Phase;
        if (phase == (byte)DragPhase.Started)
        {
            _pressed = true;
            _hovered = true;
            _idleElapsed = 0f;
            _draggingFollow = false;
            _dragMovedPastThreshold = false;
            _overdragSigned = 0f;
            _overdragResisted = 0f;
            _dragTargetCenterX = _capsuleCenterX;
            _dragTargetOffsetY = 0f;
            _passedLandingPeak = false;
            _dragTravelDir = 0f;
            _pressStartLocal = e.Position;
            _pointerLocal = e.Position;
            _lastDragX = e.Position.X;
            _lastDragTime = now;
            _dragVelX = _centerSpring.Velocity;

            Rect capsule = ComputeCapsuleRect();
            _grabbedCapsule = e.Position.X >= capsule.X && e.Position.X <= capsule.Right;
            _grabOffsetX = _grabbedCapsule ? (_capsuleCenterX - e.Position.X) : 0f;

            _liftSpring.Retarget(1f, s_liftSpringSpec);
            _trackScaleSpring.Retarget(1.025f, s_trackFlexSpringSpec);
            BeginAnimation(WindowHost?.Clock);
            InvalidatePaint();
            return;
        }

        if (phase == (byte)DragPhase.Moved)
        {
            float dxFromStart = e.Position.X - _pressStartLocal.X;
            float dyFromStart = e.Position.Y - _pressStartLocal.Y;
            if (!_dragMovedPastThreshold && (dxFromStart * dxFromStart + dyFromStart * dyFromStart) > DragThreshold * DragThreshold)
            {
                _dragMovedPastThreshold = true;
                _draggingFollow = true;
                _travelDir = 0f;
                _dragTravelDir = 0f;
                _passedLandingPeak = false;
                _stretchHoldRemaining = 0f;
                _stretchPulseSpring.Retarget(0f, s_stretchRelaxSpringSpec);
                _vSmooth = 0f;
                _prevSpeed = 0f;
                if (!_grabbedCapsule)
                    _grabOffsetX = 0f;
            }

            _pointerLocal = e.Position;
            _idleElapsed = 0f;

            if (_draggingFollow)
            {
                float dt = now > _lastDragTime
                    ? Math.Clamp((float)(now - _lastDragTime).TotalSeconds, 0.004f, 0.05f)
                    : (1f / 60f);
                float instantVx = (e.Position.X - _lastDragX) / dt;
                _dragVelX = _dragVelX * 0.45f + instantVx * 0.55f;
                _lastDragX = e.Position.X;
                _lastDragTime = now;

                float rawCenter = e.Position.X + _grabOffsetX;
                UpdateDraggedPosition(rawCenter);
                float dy = e.Position.Y - (_slotTopY + _slotHeight * 0.5f);
                _dragTargetOffsetY = MathF.Sign(dy) * MathF.Min(5.5f, MathF.Abs(dy) / (1f + MathF.Abs(dy) * 0.14f));

                if (WindowHost?.Clock.ReducesMotion == true)
                {
                    _capsuleCenterX = _dragTargetCenterX;
                    _capsuleWidth = MathF.Max(1f, InterpolateSlotWidth(Math.Clamp(_capsuleCenterX, _trackMinCenterX, _trackMaxCenterX)));
                    _centerSpring.SnapTo(_capsuleCenterX);
                    _widthSpring.SnapTo(_capsuleWidth);
                    _trailSpring.SnapTo(_capsuleCenterX);
                }
                else
                {
                    _centerSpring.Retarget(_dragTargetCenterX, s_dragLeadSpringSpec);
                    float targetW = InterpolateSlotWidth(Math.Clamp(_dragTargetCenterX, _trackMinCenterX, _trackMaxCenterX));
                    _widthSpring.Retarget(targetW, s_dragLeadSpringSpec);
                    _liftSpring.Retarget(1f, s_liftSpringSpec);
                    _offsetYSpring.Retarget(_dragTargetOffsetY, s_offsetYSpringSpec);
                }
            }

            BeginAnimation(WindowHost?.Clock);
            InvalidatePaint();
            return;
        }

        if (phase == (byte)DragPhase.Ended)
        {
            _pressed = false;
            _pointerLocal = e.Position;
            _idleElapsed = 0f;
            _dragTargetOffsetY = 0f;
            _offsetYSpring.Retarget(0f, s_offsetYSpringSpec);
            _passedLandingPeak = false;
            _dragTravelDir = 0f;

            int target;
            if (_draggingFollow)
            {
                float overdrag = _overdragSigned;
                _draggingFollow = false;
                _overdragSigned = 0f;
                _overdragResisted = 0f;

                if (WindowHost?.Clock.ReducesMotion == true)
                {
                    _capsuleCenterX = _dragTargetCenterX;
                    _capsuleWidth = MathF.Max(1f, InterpolateSlotWidth(Math.Clamp(_capsuleCenterX, _trackMinCenterX, _trackMaxCenterX)));
                    _centerSpring.SnapTo(_capsuleCenterX);
                    _widthSpring.SnapTo(_capsuleWidth);
                    _trailSpring.SnapTo(_capsuleCenterX);

                    if (overdrag < -0.5f)
                        target = FindBoundarySlot(findLeftmost: true);
                    else if (overdrag > 0.5f)
                        target = FindBoundarySlot(findLeftmost: false);
                    else
                        target = FindNearestSlot(_dragTargetCenterX);

                    if (target >= 0)
                    {
                        SetTargetSlotIndex(target);
                        Rect slot = _itemSlots[target];
                        SnapAllReducedMotion(slot.X + slot.Width * 0.5f, MathF.Max(slot.Width, 1f));
                    }
                }
                else
                {
                    float springVel = _centerSpring.Velocity;
                    float chosenVel = MathF.Abs(springVel) >= MathF.Abs(_dragVelX) * 0.5f ? springVel : _dragVelX;
                    float releaseVel = Math.Clamp(chosenVel, -2200f, 2200f);

                    if (overdrag < -0.5f)
                        target = FindBoundarySlot(findLeftmost: true);
                    else if (overdrag > 0.5f)
                        target = FindBoundarySlot(findLeftmost: false);
                    else
                        target = FindNearestSlot(_capsuleCenterX + releaseVel * 0.08f);

                    if (target >= 0)
                        AnimateToSlotWithVelocity(target, releaseVel);
                }
            }
            else
            {
                _overdragSigned = 0f;
                _overdragResisted = 0f;
                target = FindNearestSlot(e.Position.X);
                if (target >= 0)
                    AnimateToSlot(target, preserveVelocity: true);
            }

            if (target >= 0)
                _select(target);
            BeginAnimation(WindowHost?.Clock);
            InvalidatePaint();
            return;
        }

        // Cancelled
        _pressed = false;
        _draggingFollow = false;
        _dragMovedPastThreshold = false;
        _overdragSigned = 0f;
        _overdragResisted = 0f;
        _dragTargetOffsetY = 0f;
        _offsetYSpring.Retarget(0f, s_offsetYSpringSpec);
        _passedLandingPeak = false;
        _dragTravelDir = 0f;
        AnimateToSlot(SelectedIndexUntracked(), preserveVelocity: false);
        BeginAnimation(WindowHost?.Clock);
        InvalidatePaint();
    }

    private void UpdateDraggedPosition(float rawCenterX)
    {
        if (rawCenterX < _trackMinCenterX)
        {
            float over = _trackMinCenterX - rawCenterX;
            _overdragSigned = -over;
            float resisted = over / (1f + over * _rubberBandResistance);
            _overdragResisted = -resisted;
            _dragTargetCenterX = _trackMinCenterX - resisted;
        }
        else if (rawCenterX > _trackMaxCenterX)
        {
            float over = rawCenterX - _trackMaxCenterX;
            _overdragSigned = over;
            float resisted = over / (1f + over * _rubberBandResistance);
            _overdragResisted = resisted;
            _dragTargetCenterX = _trackMaxCenterX + resisted;
        }
        else
        {
            _overdragSigned = 0f;
            _overdragResisted = 0f;
            _dragTargetCenterX = rawCenterX;
        }
    }

    private float InterpolateSlotWidth(float centerX)
    {
        int leftIdx = -1;
        float leftCenter = float.NegativeInfinity;
        int rightIdx = -1;
        float rightCenter = float.PositiveInfinity;

        for (int i = 0; i < _slotCount; i++)
        {
            Rect s = _itemSlots[i];
            if (s.Width <= 0f)
                continue;
            float cx = s.X + s.Width * 0.5f;
            if (cx <= centerX && cx > leftCenter)
            {
                leftCenter = cx;
                leftIdx = i;
            }
            if (cx >= centerX && cx < rightCenter)
            {
                rightCenter = cx;
                rightIdx = i;
            }
        }

        if (leftIdx >= 0 && rightIdx >= 0 && leftIdx != rightIdx)
        {
            float span = rightCenter - leftCenter;
            float t = span > 0.001f ? Math.Clamp((centerX - leftCenter) / span, 0f, 1f) : 0f;
            return _itemSlots[leftIdx].Width + (_itemSlots[rightIdx].Width - _itemSlots[leftIdx].Width) * t;
        }

        int fallback = leftIdx >= 0 ? leftIdx : rightIdx;
        return fallback >= 0 ? _itemSlots[fallback].Width : _capsuleWidth;
    }

    private int FindNearestSlot(float x)
    {
        int best = -1;
        float bestDist = float.PositiveInfinity;
        for (int i = 0; i < _slotCount; i++)
        {
            Rect s = _itemSlots[i];
            if (s.Width <= 0f)
                continue;
            if (x >= s.X && x <= s.Right)
                return i;
            float dist = MathF.Abs((s.X + s.Width * 0.5f) - x);
            if (dist < bestDist)
            {
                bestDist = dist;
                best = i;
            }
        }
        return best;
    }

    private int FindBoundarySlot(bool findLeftmost)
    {
        int best = -1;
        float bestX = findLeftmost ? float.PositiveInfinity : float.NegativeInfinity;
        for (int i = 0; i < _slotCount; i++)
        {
            Rect s = _itemSlots[i];
            if (s.Width <= 0f)
                continue;
            float cx = s.X + s.Width * 0.5f;
            if (findLeftmost ? (cx < bestX) : (cx > bestX))
            {
                bestX = cx;
                best = i;
            }
        }
        return best;
    }

    private int FindFirstVisibleSlot()
    {
        for (int i = 0; i < _slotCount; i++)
        {
            if (_itemSlots[i].Width > 0f)
                return i;
        }
        return -1;
    }

    private int FindLastVisibleSlot()
    {
        for (int i = _slotCount - 1; i >= 0; i--)
        {
            if (_itemSlots[i].Width > 0f)
                return i;
        }
        return -1;
    }

    private int FindAdjacentVisibleSlot(int from, int step)
    {
        int start = from < 0 ? (step > 0 ? 0 : _slotCount - 1) : (from + step);
        for (int i = start; i >= 0 && i < _slotCount; i += step)
        {
            if (_itemSlots[i].Width > 0f)
                return i;
        }
        return -1;
    }

    private void OnKeyDown(KeyEventArgs e)
    {
        if (_slotCount == 0)
            return;

        int current = SelectedIndexUntracked();
        bool rtl = IsRightToLeft;
        ushort key = (ushort)e.Key.Named;
        int next;

        if (key == (ushort)NamedKey.ArrowLeft)
            next = FindAdjacentVisibleSlot(current, rtl ? 1 : -1);
        else if (key == (ushort)NamedKey.ArrowRight)
            next = FindAdjacentVisibleSlot(current, rtl ? -1 : 1);
        else if (key == (ushort)NamedKey.Home)
            next = FindFirstVisibleSlot();
        else if (key == (ushort)NamedKey.End)
            next = FindLastVisibleSlot();
        else
            return;

        if (next >= 0 && next != current)
        {
            AnimateToSlot(next, preserveVelocity: true);
            _select(next);
        }
        e.Handled = true;
    }

    private void ActivateItemFromSemantics(int index)
    {
        if ((uint)index >= (uint)_items.Length || !_items[index].IsVisible)
            return;

        if (_placed && (uint)index < (uint)_slotCount && _itemSlots[index].Width > 0f)
            AnimateToSlot(index, preserveVelocity: true);
        _select(index);
    }

    private void DescribeItemPositionInSet(SemanticsBuilder semantics, int index)
    {
        int visibleCount = 0;
        int position = 0;
        for (int i = 0; i < _items.Length; i++)
        {
            if (!_items[i].IsVisible)
                continue;
            visibleCount++;
            if (i == index)
                position = visibleCount;
        }

        if (position > 0 && visibleCount > 0)
            semantics.PositionInSet(position, visibleCount);
    }

    private void BeginAnimation(AnimationClock? clock)
    {
        if (clock is null)
            return;

        if (clock.ReducesMotion)
        {
            if (_draggingFollow)
            {
                _capsuleCenterX = _dragTargetCenterX;
                _capsuleWidth = MathF.Max(1f, InterpolateSlotWidth(Math.Clamp(_capsuleCenterX, _trackMinCenterX, _trackMaxCenterX)));
                _centerSpring.SnapTo(_capsuleCenterX);
                _widthSpring.SnapTo(_capsuleWidth);
                _trailSpring.SnapTo(_capsuleCenterX);
            }
            float rmLift = (_pressed || _draggingFollow) ? 1f : 0f;
            _lift = rmLift;
            _liftSpring.SnapTo(rmLift);
            _capsuleOffsetY = _draggingFollow ? _dragTargetOffsetY : 0f;
            _offsetYSpring.SnapTo(_capsuleOffsetY);
            _stretchPulseSpring.SnapTo(0f);
            _stretchHoldRemaining = 0f;
            _trackScaleSpring.SnapTo(1f);
            _trackShiftSpring.SnapTo(0f);
            _trackFlexScale = 1f;
            _trackFlexShift = 0f;
            _vSmooth = 0f;
            _prevSpeed = 0f;
            _dragU = 0f;
            _dragUd = 0f;
            _passedLandingPeak = false;
            _clickStretch = 0f;
            _clickFlatten = 0f;
            _travelDir = 0f;
            _dragTravelDir = 0f;
            _scaleX = 1f;
            _scaleY = 1f;
            _glow = _pressed ? 1.0f : (_hovered ? 0.55f : 0f);
            _hasTickTime = false;
            _animating = false;
            return;
        }

        if (!_animating)
        {
            _animating = true;
            _lastTickTime = clock.Now;
            _hasTickTime = true;
            clock.Add(this);
        }
    }

    private Rect ComputeRestingPillRect()
    {
        float w = MathF.Max(_capsuleWidth, 2f);
        float h = MathF.Max(_slotHeight, 2f);
        float cy = _slotTopY + h * 0.5f;
        return new Rect(_capsuleCenterX - w * 0.5f, cy - h * 0.5f, w, h);
    }

    private Rect ComputeCapsuleRect()
    {
        float baseW = MathF.Max(_capsuleWidth, 2f);
        float baseH = MathF.Max(_slotHeight, 2f);

        float liftPos = MathF.Max(_lift, 0f);
        float geomLift = liftPos <= 0f
            ? 0f
            : liftPos <= 1.15f
                ? 1f - MathF.Pow(MathF.Max(0f, 1.15f - liftPos) / 1.15f, 2.2f)
                : 1.04f;
        if (liftPos > 1f)
            geomLift = MathF.Max(geomLift, MathF.Min(1.06f, liftPos));

        float padV = (ResolvedPadding.Top + ResolvedPadding.Bottom) * 0.5f;
        float expandEachSideY = (padV + 5.5f) * geomLift;
        float liftedH = baseH + expandEachSideY * 2f;

        float expandWantX = 11f * geomLift;
        float halfBaseW = baseW * 0.5f;
        float maxLeftFromEdge = Bounds.Width > 0f
            ? MathF.Max(0f, _capsuleCenterX - halfBaseW)
            : expandWantX;
        float maxRightFromEdge = Bounds.Width > 0f
            ? MathF.Max(0f, Bounds.Width - (_capsuleCenterX + halfBaseW))
            : expandWantX;

        float expandLeftX = MathF.Min(expandWantX, maxLeftFromEdge + MathF.Max(0f, -_overdragResisted));
        float expandRightX = MathF.Min(expandWantX, maxRightFromEdge + MathF.Max(0f, _overdragResisted));
        float liftedW = baseW + expandLeftX + expandRightX;
        float horizCenterOffset = (expandRightX - expandLeftX) * 0.5f;

        float scaledW = MathF.Max(liftedW * _scaleX, 2f);
        float scaledH = MathF.Max(liftedH * _scaleY, 2f);

        // Pin leading wall during both click landing squish and drag-stop deceleration squish.
        float wallAnchorOffset = 0f;
        if (_scaleX < 1f)
        {
            if (!_draggingFollow && _travelDir != 0f)
                wallAnchorOffset = _travelDir * 0.95f * (liftedW * 0.5f - scaledW * 0.5f);
            else if (_draggingFollow && _dragTravelDir != 0f)
                wallAnchorOffset = _dragTravelDir * 1.25f * (liftedW * 0.5f - scaledW * 0.5f);
        }

        float cx = _capsuleCenterX + horizCenterOffset + wallAnchorOffset;
        float cy = _slotTopY + baseH * 0.5f + _capsuleOffsetY;
        return new Rect(cx - scaledW * 0.5f, cy - scaledH * 0.5f, scaledW, scaledH);
    }

    private static float SoftLimit(float x, float limit) => limit * MathF.Tanh(x / limit);

    private CornerRadii ResolveTrackRadii(Rect rect)
    {
        CornerRadii custom = CornerRadii;
        if (custom.TopLeft > 0f || custom.TopRight > 0f || custom.BottomRight > 0f || custom.BottomLeft > 0f)
            return GlassSurfaceNode.ClampCornerRadii(custom, rect.Width, rect.Height);
        return new CornerRadii(MathF.Min(rect.Width, rect.Height) * 0.5f);
    }

    private static CornerRadii ResolveCapsuleRadii(Rect rect) =>
        new(MathF.Min(rect.Width, rect.Height) * 0.5f);

    /// <summary>Zero-allocation exact damped spring solver matching <see cref="Fuju.Animation.Spring"/>.</summary>
    private struct SpringAxis
    {
        public float Value;
        public float Velocity;
        public bool Active;

        private float _to;
        private float _x0;
        private float _v0;
        private float _elapsed;
        private Spring _spring;

        public void SnapTo(float value)
        {
            Active = false;
            Value = value;
            _to = value;
            _x0 = 0f;
            _v0 = 0f;
            _elapsed = 0f;
            Velocity = 0f;
        }

        public void Start(float from, float to, float initialVelocity, Spring spring)
        {
            Value = from;
            _to = to;
            _x0 = from - to;
            _v0 = initialVelocity;
            _elapsed = 0f;
            _spring = spring;
            Velocity = initialVelocity;

            bool alreadyAtRest = MathF.Abs(_x0) < spring.Threshold && MathF.Abs(_v0) < spring.Threshold * 10f;
            if (alreadyAtRest)
            {
                SnapTo(to);
                return;
            }

            Active = true;
        }

        public void Retarget(float to, Spring spring)
        {
            if (Active && _spring.Equals(spring) && MathF.Abs(_to - to) < 0.0005f)
                return;

            Start(Value, to, Velocity, spring);
        }

        public void Stop()
        {
            Active = false;
            Velocity = 0f;
        }

        public void Advance(float dt, bool reduceMotion)
        {
            if (!Active)
                return;

            if (reduceMotion)
            {
                SnapTo(_to);
                return;
            }

            _elapsed += dt;
            float t = _elapsed;
            float w0 = MathF.Sqrt(_spring.Stiffness);
            float zeta = _spring.DampingRatio;
            float x;
            float v;

            if (zeta < 1f)
            {
                float wd = w0 * MathF.Sqrt(1f - zeta * zeta);
                float decay = MathF.Exp(-zeta * w0 * t);
                float a = _x0;
                float b = (_v0 + zeta * w0 * _x0) / wd;
                float cos = MathF.Cos(wd * t);
                float sin = MathF.Sin(wd * t);
                x = decay * (a * cos + b * sin);
                v = decay * ((b * wd - zeta * w0 * a) * cos - (a * wd + zeta * w0 * b) * sin);
            }
            else if (zeta == 1f)
            {
                float decay = MathF.Exp(-w0 * t);
                float b = _v0 + w0 * _x0;
                x = decay * (_x0 + b * t);
                v = decay * (b - w0 * (_x0 + b * t));
            }
            else
            {
                float root = MathF.Sqrt(zeta * zeta - 1f);
                float r1 = -w0 * (zeta - root);
                float r2 = -w0 * (zeta + root);
                float c1 = (_v0 - r2 * _x0) / (r1 - r2);
                float c2 = _x0 - c1;
                float e1 = MathF.Exp(r1 * t);
                float e2 = MathF.Exp(r2 * t);
                x = c1 * e1 + c2 * e2;
                v = c1 * r1 * e1 + c2 * r2 * e2;
            }

            Value = _to + x;
            Velocity = v;

            float thr = _spring.Threshold;
            if (MathF.Abs(x) < thr && MathF.Abs(v) < thr * 10f)
                SnapTo(_to);
        }
    }

    private sealed class SegmentItemSemantics(GlassSegmentBarNode bar, int index) : ISemanticBehaviour
    {
        public void Describe(SemanticsBuilder semantics)
        {
            if (semantics.CurrentRole is SemanticRole.None or SemanticRole.Label)
                semantics.Role(SemanticRole.Tab);
            semantics.Selected(bar.ReadTrackedSelectedIndex() == index);
            bar.DescribeItemPositionInSet(semantics, index);
            if (semantics.Node.IsEffectivelyEnabled)
                semantics.Actions(SemanticActions.Click);
        }

        public bool Perform(Node node, in SemanticActionRequest request)
        {
            if (request.Action == SemanticAction.Click && node.IsEffectivelyEnabled && node.IsVisible)
            {
                bar.ActivateItemFromSemantics(index);
                return true;
            }

            return false;
        }
    }
}
