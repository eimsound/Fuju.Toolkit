using System.Numerics;
using Fuju.Accessibility;
using Fuju.Animation;
using Fuju.Input;
using Fuju.Platform;

namespace Fuju.PullToRefresh;

/// <summary>
/// The pull to refresh made by <see cref="PullToRefreshUI.PullToRefresh(Scroller, Action{RefreshRequestedEventArgs})"/>: a
/// scroller that a finger or a trackpad pulls past its start to refresh it, with the indicator that shows how far, as
/// WinUI's <c>RefreshContainer</c> around a <c>ScrollViewer</c> with its <c>RefreshVisualizer</c>.
/// </summary>
public sealed class PullToRefreshNode : Layout, IAnimator
{
    // Source: RefreshInfoProviderImpl.h:6 (DEFAULT_EXECUTION_RATIO) and RefreshVisualizer.h:91: a pull past this share
    // of the indicator's extent refreshes when let go.
    internal const float ExecutionRatio = 0.8f;

    // Source: ScrollViewerIRefreshInfoProviderAdapter.cpp:14 and 397-412 (INITIAL_OFFSET_THRESHOLD): a gesture that
    // starts with the list further than this from its start only peeks.
    internal const float InitialOffsetThreshold = 1;

    // Source: RefreshVisualizer.cpp:14 (MINIMUM_INDICATOR_OPACITY), the arrow's opacity while idle or short of the threshold.
    internal const float MinimumIndicatorOpacity = 0.4f;

    // Source: RefreshVisualizer.cpp:20 (PARALLAX_POSITION_RATIO), 292-307 and 364-374: the arrow moves towards the content
    // by this share of what the threshold leaves of the band.
    private const float ParallaxPositionRatio = 0.5f;

    // Source: RefreshVisualizer.cpp:411 (the pulse's middle key frame).
    private const float PulseScale = 1.5f;

    private static readonly KeyChord RefreshKey = new(NamedKey.F5);
    private static readonly KeyChord RefreshChord = new(Key.FromCodePoint('r'), KeyModifiers.Primary);

    private readonly Scroller _content;
    private readonly RefreshVisualizerNode _visualizer;
    private readonly Action<RefreshRequestedEventArgs> _onRefresh;
    private readonly RefreshStateChangedEventArgs _stateArgs = new();
    private Action<RefreshStateChangedEventArgs>? _onStateChanged;
    private RefreshPullDirection _direction;
    private RefreshVisualizerState _state;
    private byte _trackedState; // The state as its integer, which tracking compares without boxing the enumeration.

    // The interaction, as WinUI's IRefreshInfoProvider reports it to the visualizer.
    private float _ratio;
    private bool _interactingForRefresh;
    private bool _peeking;
    private Gesture _gesture;
    private bool _dragMirrored; // The layout direction the drag's direction was set for.
    private float _peekPull; // How far the list's own overscroll pulls it past the pull's edge, while the list keeps the finger.
    private float _pull; // How far the content is pulled past its edge by the gesture, in logical pixels.

    // What shows: how far the content is moved along the pull, and its animation.
    private float _shift;
    private float _extent = 100;
    private Track _settle;
    private float _settleTarget;
    private bool _settlePending;
    private bool _settleFeedsRatio;

    private bool _pulsePending;
    private bool _pulsing;
    private TimeSpan _pulseStart;
    private bool _spinPending;
    private TimeSpan _spinStart;

    private int _request;

    internal PullToRefreshNode(Scroller content, Action<RefreshRequestedEventArgs> onRefresh)
    {
        _content = content;
        _onRefresh = onRefresh;
        ClipsContent = true;
        _visualizer = new RefreshVisualizerNode(this);
        AddChild(content);
        AddChild(_visualizer);

        // The trackpad: before the scroller's own handling, so that a pull in progress keeps every step of its gesture,
        // towards the content too, rather than the scroller taking them (adapter: CapableTouchpadOnly, :311).
        content.OnScroll(OnContentScroll, first: true);

        // A finger or a pen's tip, which pans a list as a finger does (WinUI redirects touch,
        // ScrollViewerIRefreshInfoProviderAdapter.cpp:159); a mouse's press is left to the content. Along the pull's axis
        // only, so that one across it pans what it would pan.
        ApplyDrag();
        Effect.Start(SyncPeek); // The list's own pull past its start, which shows Peeking.

        this.OnKeyDown(OnKey).AccessibleAction(static () => PullToRefreshStrings.Current.Refresh, RequestRefresh);
    }

    private enum Gesture : byte
    {
        None,
        Trackpad,
        Touch,
    }

    /// <summary>The scroller pulled to refresh.</summary>
    public Scroller Content => _content;

    /// <summary>Which way the content is pulled to refresh it; <see cref="RefreshPullDirection.TopToBottom"/> by default.</summary>
    public RefreshPullDirection PullDirection
    {
        get => _direction;
        set
        {
            if (value == _direction)
                return;
            _direction = value;
            ApplyDrag(); // The direction along the axis changes with it.
            CancelGesture();
            SyncPeek();
            InvalidateLayout();
        }
    }

    /// <summary>Where the pull to refresh is. Tracked: reading it in a computation follows it.</summary>
    public RefreshVisualizerState State => (RefreshVisualizerState)Get(ref _trackedState);

    /// <summary>How far the content is pulled, as a share of the indicator's extent, from 0 to 1.</summary>
    public float InteractionRatio => _ratio;

    internal Action<RefreshStateChangedEventArgs>? StateChanged
    {
        get => _onStateChanged;
        set => _onStateChanged = value;
    }

    /// <summary>How far the indicator's band has come in: with the content's shift, or the list's own pull if that is more.</summary>
    internal float Shift => MathF.Max(_shift, MathF.Min(_extent, _peekPull));

    internal float Extent => _extent;

    /// <summary>Whether the pull is up or down.</summary>
    internal bool Vertical => IsVertical(_direction);

    private static bool IsVertical(RefreshPullDirection direction) =>
        direction is RefreshPullDirection.TopToBottom or RefreshPullDirection.BottomToTop;

    /// <summary>
    /// Whether the indicator comes in from the top or the left of the screen, as opposed to the bottom or the right: the
    /// horizontal directions follow the layout direction.
    /// </summary>
    internal bool FromNearSide => _direction switch
    {
        RefreshPullDirection.TopToBottom => true,
        RefreshPullDirection.BottomToTop => false,
        RefreshPullDirection.LeftToRight => !IsRightToLeft,
        _ => IsRightToLeft,
    };

    private bool PullsPastStart => _direction is RefreshPullDirection.TopToBottom or RefreshPullDirection.LeftToRight;

    /// <summary>
    /// Refreshes as if the user had pulled: the indicator comes in and spins, and the refresh handler runs. Does nothing
    /// while a refresh runs.
    /// </summary>
    public void RequestRefresh()
    {
        // Ours: WinUI raises RefreshRequested again for a request while one runs (RefreshVisualizer.cpp:76-85); one refresh
        // at a time keeps an impatient user from starting the same work twice.
        if (_state == RefreshVisualizerState.Refreshing)
            return;
        EndGestureQuietly();
        UpdateState(RefreshVisualizerState.Refreshing);

        // Source: ScrollViewerIRefreshInfoProviderDefaultAnimationHandler.cpp:122-163: the content to the threshold and
        // the indicator with it.
        StartSettle(_extent * ExecutionRatio, feedsRatio: false);
        RaiseRefreshRequested();
    }

    private void RaiseRefreshRequested()
    {
        RefreshRequestedEventArgs args = new(this, ++_request);
        try
        {
            _onRefresh(args);
        }
        finally
        {
            args.Release();
        }
    }

    /// <summary>Ends the refresh asked for by request number <paramref name="request"/>, if it is still the one running.</summary>
    internal void CompleteRefresh(int request)
    {
        if (request != _request || _state != RefreshVisualizerState.Refreshing)
            return;

        // Source: RefreshVisualizer.cpp:483-491 and the handler's :166-217: idle, and the content back.
        UpdateState(RefreshVisualizerState.Idle);
        StartSettle(0, feedsRatio: false);
    }

    // ---- The state machine: RefreshVisualizer.cpp ----

    private void UpdateState(RefreshVisualizerState state)
    {
        if (state == _state)
            return;
        RefreshVisualizerState old = _state;
        _state = state;
        Set(ref _trackedState, (byte)state);
        if (state == RefreshVisualizerState.Pending)
        {
            _pulsePending = true; // Source: :282-286, the pulse as the threshold is passed.
            WindowHost?.Clock.Add(this);
        }
        else if (state == RefreshVisualizerState.Refreshing)
        {
            _spinPending = true; // Source: :287-288.
            WindowHost?.Clock.Add(this);
        }

        _visualizer.InvalidatePaint();
        InvalidateSemantics();
        if (_onStateChanged is { } handler)
        {
            _stateArgs.Set(old, state);
            handler(_stateArgs);
        }
    }

    // Source: RefreshVisualizer.cpp:493-517, RefreshInfoProvider_InteractingForRefreshChanged.
    private void SetInteractingForRefresh(bool value)
    {
        // Source: RefreshInfoProviderImpl.cpp:42-51: a gesture that began away from the start only peeks.
        bool interacting = value && !_peeking;
        if (interacting == _interactingForRefresh)
            return;
        _interactingForRefresh = interacting;
        if (interacting)
            return;
        switch (_state)
        {
            case RefreshVisualizerState.Pending:
                RequestRefresh(); // Let go past the threshold.
                break;
            case RefreshVisualizerState.Refreshing:
                break; // A refresh that runs goes on.
            default:
                UpdateState(RefreshVisualizerState.Idle);
                break;
        }
    }

    // Source: RefreshVisualizer.cpp:519-586, RefreshInfoProvider_InteractionRatioChanged.
    private void SetRatio(float ratio)
    {
        bool wasAtZero = _ratio == 0;
        _ratio = ratio;
        _visualizer.InvalidatePaint();
        if (_interactingForRefresh)
        {
            switch (_state)
            {
                case RefreshVisualizerState.Idle:
                    if (wasAtZero)
                    {
                        if (ratio > ExecutionRatio)
                            UpdateState(RefreshVisualizerState.Pending);
                        else if (ratio > 0)
                            UpdateState(RefreshVisualizerState.Interacting);
                    }
                    else if (ratio > 0)
                    {
                        UpdateState(RefreshVisualizerState.Peeking);
                    }

                    break;
                case RefreshVisualizerState.Interacting:
                    if (ratio <= 0)
                        UpdateState(RefreshVisualizerState.Idle);
                    else if (ratio > ExecutionRatio)
                        UpdateState(RefreshVisualizerState.Pending);
                    break;
                case RefreshVisualizerState.Pending:
                    if (ratio <= ExecutionRatio)
                        UpdateState(RefreshVisualizerState.Interacting);
                    break;
            }
        }
        else if (_state != RefreshVisualizerState.Refreshing)
        {
            UpdateState(ratio > 0 ? RefreshVisualizerState.Peeking : RefreshVisualizerState.Idle);
        }
    }

    // ---- The interaction: ScrollViewerIRefreshInfoProviderAdapter.cpp and RefreshInfoProviderImpl.cpp ----

    /// <summary>Whether the scroller is within a pixel of the edge the pull goes past (the adapter's IsWithinOffsetThreshold, :397-412).</summary>
    private bool IsWithinOffsetThreshold()
    {
        Point offset = _content.ScrollOffset;
        Point max = _content.MaxScrollOffset;
        return _direction switch
        {
            RefreshPullDirection.TopToBottom => offset.Y < InitialOffsetThreshold,
            RefreshPullDirection.BottomToTop => offset.Y > max.Y - InitialOffsetThreshold,
            RefreshPullDirection.LeftToRight => offset.X < InitialOffsetThreshold,
            _ => offset.X > max.X - InitialOffsetThreshold,
        };
    }

    private void BeginGesture(Gesture gesture)
    {
        _gesture = gesture;
        _pull = 0;
        _peeking = !IsWithinOffsetThreshold(); // Source: adapter :187, peeking decided where the gesture starts.
        _settle.Stop();
        _settlePending = false;
        SetInteractingForRefresh(true); // Source: RefreshInfoProviderImpl.cpp:83-87, InteractingStateEntered.
    }

    /// <summary>
    /// A step of the gesture away from the content (positive) or back towards it, in logical pixels: pulls the content
    /// past its edge, or takes back from the pull. Returns what is left over towards the content once the pull is
    /// back to nothing, for the scroller.
    /// </summary>
    private float PullBy(float outward)
    {
        float next = _pull + outward;
        float rest = next < 0 ? -next : 0;
        SetPull(MathF.Max(0, next));
        return rest;
    }

    private void SetPull(float pull)
    {
        _pull = pull;
        // Source: the handler's :63-67, the content follows the pull up to the band's extent; the ratio is the pull's share
        // of the extent, at most one (RefreshInfoProviderImpl.cpp:59-75).
        SetShift(MathF.Min(_extent, pull));
        SetRatio(_extent <= 0 ? 1 : MathF.Min(1, pull / _extent));
    }

    /// <summary>The gesture ended: what it pulled settles, and a pull past the threshold refreshes.</summary>
    private void EndGesture()
    {
        if (_gesture == Gesture.None)
            return;
        _gesture = Gesture.None;

        // Source: RefreshInfoProviderImpl.cpp:89-93, InertiaStateEntered: no longer interacting.
        SetInteractingForRefresh(false);
        if (_state != RefreshVisualizerState.Refreshing && _shift > 0)
            StartSettle(0, feedsRatio: true); // The tracker goes back to rest, its ratio with it (RefreshVisualizer.cpp:571-585).
        else if (_state != RefreshVisualizerState.Refreshing)
            SetRatio(0);
        _pull = 0;
    }

    /// <summary>The gesture was taken away (a cancelled pointer, a new direction): it settles without refreshing.</summary>
    private void CancelGesture()
    {
        if (_gesture == Gesture.None)
            return;
        // Ours: WinUI has no cancelled manipulation; one the system takes away refreshes nothing.
        if (_state == RefreshVisualizerState.Pending)
            UpdateState(RefreshVisualizerState.Interacting);
        EndGesture();
    }

    private void EndGestureQuietly()
    {
        _gesture = Gesture.None;
        _interactingForRefresh = false;
        _pull = 0;
        _ratio = 0;
    }

    private void OnContentScroll(ScrollEventArgs e)
    {
        // A wheel's notches and scrolling without a gesture (a system that reports no phases) do not pull, as WinUI's
        // pull takes touch and precision touchpads only. Momentum is not a pull: inertia ends the interaction (:89-93).
        if (!e.IsPrecise || e.Phase == ScrollPhase.None || e.IsMomentum || !IsEffectivelyEnabled)
            return;

        switch (e.Phase)
        {
            case ScrollPhase.MayBegin:
            case ScrollPhase.Began:
                if (_gesture == Gesture.Touch)
                    return;
                if (_state == RefreshVisualizerState.Refreshing)
                {
                    _gesture = Gesture.None;
                    return; // The content stays where the refresh shows it until it completes.
                }

                if (_gesture == Gesture.None || e.Phase == ScrollPhase.Began && _pull == 0)
                    BeginGesture(Gesture.Trackpad);
                break;
            case ScrollPhase.Ended:
            case ScrollPhase.Cancelled:
                if (_gesture == Gesture.Trackpad)
                {
                    bool pulled = _pull > 0;
                    EndGesture();
                    e.Handled |= pulled;
                }

                return;
        }

        if (_gesture != Gesture.Trackpad)
            return;

        // The delta in content terms (positive towards the end), as the scroller takes it: mirrored in right-to-left layout.
        float dx = IsRightToLeft ? -e.DeltaX : e.DeltaX;
        float along = Vertical ? e.DeltaY : dx;
        float outward = PullsPastStart ? -along : along;
        if (_pull > 0 || (outward > 0 && IsWithinOffsetThreshold() && AtEdge()))
        {
            PullBy(outward);
            e.Handled = true;
            return;
        }

        // Source: adapter :276-287: a view that moves away from the start while interacting ends the interaction.
        if (_interactingForRefresh && !IsWithinOffsetThreshold())
            SetInteractingForRefresh(false);
    }

    /// <summary>Whether the scroller is at the edge the pull goes past, so that a step outward cannot scroll it.</summary>
    private bool AtEdge()
    {
        Point offset = _content.ScrollOffset;
        Point max = _content.MaxScrollOffset;
        return _direction switch
        {
            RefreshPullDirection.TopToBottom => offset.Y <= 0,
            RefreshPullDirection.BottomToTop => offset.Y >= max.Y,
            RefreshPullDirection.LeftToRight => offset.X <= 0,
            _ => offset.X >= max.X,
        };
    }

    /// <summary>
    /// The container claims only the pull towards refresh: a finger the other way, or one that starts as the list pans
    /// towards its start, goes to the scroll views (Fuju's nested arbitration asks the list first). The drag's direction is
    /// physical, so a horizontal pull follows the layout direction.
    /// </summary>
    private void ApplyDrag()
    {
        // The finger moves towards the content's end for a pull past the start, away from it for a pull past the end.
        bool towardsEnd = PullsPastStart;
        _dragMirrored = IsRightToLeft;
        if (!Vertical && _dragMirrored)
            towardsEnd = !towardsEnd; // A horizontal list's end is at the left in right-to-left layout.
        this.Draggable(OnDrag, axis: Vertical ? Orientation.Vertical : Orientation.Horizontal, pointers: DragPointers.Touch | DragPointers.Pen,
            direction: towardsEnd ? DragDirection.Forward : DragDirection.Backward);
    }

    /// <summary>
    /// Shows Peeking from the list's own pull past the edge, while a finger that started further in pans the list to its
    /// start and beyond, and as it springs back (<see cref="Scroller.Overscroll"/>, tracked; RefreshVisualizer.cpp:571-585
    /// shows Peeking for a pull the container does not hold).
    /// </summary>
    private void SyncPeek()
    {
        Point overscroll = _content.Overscroll;
        float along = Vertical ? overscroll.Y : overscroll.X; // Negative past the start, in the content's own terms.
        float pull = MathF.Max(0, PullsPastStart ? -along : along);
        if (_gesture != Gesture.None || _state == RefreshVisualizerState.Refreshing)
            pull = 0; // The container holds the finger, or a refresh holds the content.
        if (pull == _peekPull)
            return;
        _peekPull = pull;
        InvalidateOwnLayout(); // The indicator comes in with the list.
        SetRatio(_extent <= 0 ? (pull > 0 ? 1 : 0) : MathF.Min(1, pull / _extent));
    }

    private void OnDrag(DragEventArgs e)
    {
        switch (e.Phase)
        {
            case DragPhase.Started:
                if (_state == RefreshVisualizerState.Refreshing || _gesture == Gesture.Trackpad)
                    return;
                BeginGesture(Gesture.Touch);
                Follow(e.Total); // The slop the finger moved before the drag was decided is part of the pull.
                break;
            case DragPhase.Moved when _gesture == Gesture.Touch:
                Follow(e.Delta);
                break;
            case DragPhase.Ended when _gesture == Gesture.Touch:
                EndGesture();
                break;
            case DragPhase.Cancelled when _gesture == Gesture.Touch:
                CancelGesture();
                break;
        }
    }

    /// <summary>A finger's step (physical, in window coordinates): pulls, and scrolls the list with what goes back past the pull.</summary>
    private void Follow(Point moved)
    {
        float x = IsRightToLeft ? -moved.X : moved.X; // Towards the end edge.
        float along = Vertical ? moved.Y : x; // The finger towards the content's end: the content towards its start.
        float outward = PullsPastStart ? along : -along;
        if (_pull <= 0 && outward < 0)
        {
            ScrollContent(-outward); // Not a pull: the finger pushes the list, which the drag holds.
            return;
        }

        float rest = PullBy(outward);
        if (rest > 0)
            ScrollContent(rest);
    }

    /// <summary>Scrolls the content by a step towards its inside from the edge the pull goes past.</summary>
    private void ScrollContent(float inward)
    {
        float step = PullsPastStart ? inward : -inward;
        if (Vertical)
            _content.ScrollBy(0, step);
        else
            _content.ScrollBy(step, 0);
    }

    private void OnKey(KeyEventArgs e)
    {
        // Ours: WinUI's container is not a tab stop and has no keys (RefreshContainer.xaml:7); the systems' refresh keys
        // refresh while focus is inside it: F5 and Ctrl+R on Windows
        // (https://support.microsoft.com/en-us/windows/keyboard-shortcuts-in-windows-dcc61a57-8ff0-cffe-9796-cb9706c75eec),
        // Command-R on macOS (https://support.apple.com/en-us/102650).
        if (e.Handled || !IsEffectivelyEnabled || !(e.Matches(RefreshKey) || e.Matches(RefreshChord)))
            return;
        RequestRefresh();
        e.Handled = true;
    }

    // ---- Frames ----

    private void StartSettle(float target, bool feedsRatio)
    {
        _settleTarget = target;
        _settleFeedsRatio = feedsRatio;
        if (_shift == target || WindowHost is not { IsShowing: true } host || host.Clock.ReducesMotion)
        {
            _settle.SnapTo(new Vector4(target, 0, 0, 0));
            _settlePending = false;
            SetShift(target);
            if (feedsRatio)
                SetRatio(0);
            return;
        }

        _settlePending = true; // Started at the next frame, where the theme gives the motion and the clock the time.
        host.Clock.Add(this);
    }

    private void SetShift(float shift)
    {
        if (shift == _shift)
            return;
        _shift = shift;
        InvalidateOwnLayout();
        _visualizer.InvalidatePaint();
    }

    /// <inheritdoc/>
    bool IAnimator.Tick(TimeSpan now, bool reduceMotion)
    {
        bool running = false;
        Theme? theme = WindowHost?.Theme;
        if (_settlePending)
        {
            _settlePending = false;
            Motion motion = theme?.Get(PullToRefreshTokens.Settle) ?? default;
            _settle.StartTween(new Vector4(_shift, 0, 0, 0), new Vector4(_settleTarget, 0, 0, 0), motion);
        }

        if (_settle.IsActive)
        {
            bool settling = _settle.Advance(now, reduceMotion);
            SetShift(_settle.Value.X);
            if (_settleFeedsRatio && _gesture == Gesture.None)
                SetRatio(_extent <= 0 ? 0 : MathF.Min(1, _shift / _extent));
            running |= settling;
        }

        if (_pulsePending)
        {
            _pulsePending = false;
            _pulsing = !reduceMotion;
            _pulseStart = now;
        }

        if (_pulsing)
        {
            TimeSpan duration = theme?.Get(PullToRefreshTokens.Pulse).Duration ?? TimeSpan.Zero;
            _pulsing = now - _pulseStart < duration;
            _visualizer.InvalidatePaint();
            running |= _pulsing;
        }

        if (_spinPending)
        {
            _spinPending = false;
            _spinStart = now;
        }

        if (_state == RefreshVisualizerState.Refreshing && !reduceMotion)
        {
            _visualizer.InvalidatePaint(); // Spins for as long as the refresh runs.
            running = true;
        }

        return running;
    }

    /// <summary>The arrow's scale now: 1, or the pulse's 1.5 at its middle (RefreshVisualizer.cpp:410-413).</summary>
    internal float IndicatorScale(TimeSpan now)
    {
        if (!_pulsing)
            return 1;
        double duration = (WindowHost?.Theme.Get(PullToRefreshTokens.Pulse).Duration ?? TimeSpan.Zero).TotalSeconds;
        if (duration <= 0)
            return 1;
        float t = (float)Math.Clamp((now - _pulseStart).TotalSeconds / duration, 0, 1);
        return t < 0.5f ? 1 + ((PulseScale - 1) * t * 2) : PulseScale - ((PulseScale - 1) * (t - 0.5f) * 2);
    }

    /// <summary>How far the arrow is turned now, in radians, clockwise from its starting angle (RefreshVisualizer.cpp:267-313).</summary>
    internal float IndicatorTurn(TimeSpan now)
    {
        switch (_state)
        {
            case RefreshVisualizerState.Interacting:
                // Source: :335-338, a turn as the pull reaches the threshold.
                return 2 * MathF.PI * Math.Clamp(_ratio, 0, ExecutionRatio) / ExecutionRatio;
            case RefreshVisualizerState.Refreshing when WindowHost is { } host && !host.Clock.ReducesMotion:
                double period = host.Theme.Get(PullToRefreshTokens.Spin).Duration.TotalSeconds;
                if (period <= 0)
                    return 0;
                double turns = (now - _spinStart).TotalSeconds / period;
                return (float)(2 * Math.PI * (turns - Math.Floor(turns)));
            default:
                return 0;
        }
    }

    /// <summary>The arrow's opacity in the state (RefreshVisualizer.cpp:267-289; the ratio-driven opacity at :349-358 is not started).</summary>
    internal float IndicatorOpacity => _state is RefreshVisualizerState.Idle or RefreshVisualizerState.Interacting ? MinimumIndicatorOpacity : 1;

    /// <summary>How far the arrow is moved from the band's centre towards the content, in logical pixels (RefreshVisualizer.cpp:292-307, 361-395).</summary>
    internal float IndicatorParallax => _state switch
    {
        RefreshVisualizerState.Interacting => (1 - ExecutionRatio) * _extent * ParallaxPositionRatio * MathF.Min(_ratio / ExecutionRatio, 1),
        RefreshVisualizerState.Pending or RefreshVisualizerState.Refreshing => (1 - ExecutionRatio) * _extent * ParallaxPositionRatio,
        _ => 0,
    };

    /// <summary>The arrow's angle at rest, in radians, clockwise: a quarter turn for a sideways pull (RefreshVisualizer.cpp:165-183).</summary>
    internal float StartingAngle => Vertical ? 0 : FromNearSide ? -MathF.PI / 2 : MathF.PI / 2;

    /// <inheritdoc/>
    protected override void OnMount()
    {
        base.OnMount();
        if (_state == RefreshVisualizerState.Refreshing)
            WindowHost?.Clock.Add(this);
    }

    /// <inheritdoc/>
    protected override void OnUnmount()
    {
        WindowHost?.Clock.Remove(this);
        EndGestureQuietly();
        _peekPull = 0;
        _settle.SnapTo(new Vector4(_state == RefreshVisualizerState.Refreshing ? _extent * ExecutionRatio : 0, 0, 0, 0));
        _shift = _settle.Value.X;
        _settlePending = _pulsePending = _pulsing = false;
        if (_state is not RefreshVisualizerState.Refreshing and not RefreshVisualizerState.Idle)
            UpdateState(RefreshVisualizerState.Idle);
        base.OnUnmount();
    }

    // ---- Layout ----

    /// <inheritdoc/>
    protected override Size Arrange(LayoutChildren children, Constraints constraints)
    {
        _extent = WindowHost?.Theme.Get(PullToRefreshTokens.VisualizerExtent) ?? _extent;
        if (IsRightToLeft != _dragMirrored)
            ApplyDrag(); // A layout direction is known once mounted, and can change.
        Size size = constraints.Constrain(default);
        for (int i = 0; i < children.Count; i++)
        {
            if (children[i].Node != _content)
                continue;
            Size content = children[i].Measure(constraints);
            size = constraints.Constrain(content);
        }

        // Logical: Place mirrors x in right-to-left layout, where a horizontal list starts at the right.
        bool vertical = Vertical;
        bool start = PullsPastStart;
        float band = Shift; // The indicator follows the list's own pull too.
        float shift = start ? _shift : -_shift; // The content moves away from the edge the indicator comes in at.
        for (int i = 0; i < children.Count; i++)
        {
            LayoutChild child = children[i];
            if (child.Node == _content)
            {
                if (vertical)
                    child.Place(0, shift);
                else
                    child.Place(shift, 0);
                continue;
            }

            // Source: RefreshContainer.cpp:165-206 and the handler's :63-91: a band of the extent across the content,
            // coming in with the pull from beyond the edge.
            if (vertical)
            {
                child.Measure(Constraints.Tight(new Size(size.Width, _extent)));
                child.Place(0, start ? band - _extent : size.Height - band);
            }
            else
            {
                child.Measure(Constraints.Tight(new Size(_extent, size.Height)));
                child.Place(start ? band - _extent : size.Width - band, 0);
            }
        }

        return size;
    }

    /// <summary>None: the content moves with the pull, so the pull to refresh has no line for others to align by.</summary>
    protected override TextLine GetFirstLine() => TextLine.None;

    // ---- Accessibility ----

    /// <inheritdoc/>
    protected override SemanticRole SemanticRoleHint => SemanticRole.Group;

    /// <inheritdoc/>
    protected override void DescribeSemantics(SemanticsBuilder semantics) =>
        semantics.Busy(_state == RefreshVisualizerState.Refreshing); // Ours: WinUI's container has no peer.
}
