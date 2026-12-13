using System.Numerics;
using Fuju.Accessibility;
using Fuju.Animation;
using Fuju.Fluent;
using Fuju.Input;
using Fuju.Platform;

namespace Fuju.Swipe;

/// <summary>
/// The swipe made by <see cref="SwipeUI.Swipe(Node)"/>: content that a finger, a trackpad or the pointer slides sideways (or
/// up and down) to uncover the commands of that side, as WinUI's <c>SwipeControl</c>. The content stays interactive; the
/// items are built once and shown only while uncovered.
/// </summary>
/// <remarks>
/// The behaviour follows microsoft-ui-xaml's <c>controls/dev/SwipeControl/</c> (cited by file and line below). WinUI moves
/// the content with a composition <c>InteractionTracker</c>; this node moves it itself, from the drag, the trackpad's pan
/// and the frame clock, and settles it over a Fluent motion where WinUI's tracker coasts on inertia.
/// </remarks>
public sealed class SwipeNode : Layout, IAnimator
{
    // Source: SwipeControl_themeresources.xaml:37 and :39, SwipeItemStyle's MinWidth and MinHeight.
    internal const float ItemMinWidth = 68;
    internal const float ItemMinHeight = 40;

    // Source: SwipeControl_themeresources.xaml:57, the item's ContentRoot margin (4,4,4,2), and :62-63, the icon at most 16
    // high with 2 below it.
    private static readonly Insets ItemPadding = new(4, 4, 4, 2);
    private const float IconSize = 16;
    private const float IconGap = 2;

    // Source: SwipeControl.xaml:6-7, MinHeight and MinWidth from ListViewItemMinHeight and ListViewItemMinWidth
    // (generic.xaml:1767-1768).
    private const float MinControlWidth = 88;
    private const float MinControlHeight = 40;

    // Source: SwipeControl.cpp:21, c_ThresholdValue: a swipe opens past the smaller of this and the items' length.
    private const float MaxThreshold = 100;

    // Source: SwipeControl.cpp:20, c_epsilon: the content counts as moved past this.
    private const float Epsilon = 0.0001f;

    // Ours: the pointer moves this far before the content follows, so that a press on the content still clicks it. A
    // finger waits at least for the touch slop as well, where a scroll view around would start to pan (the drag's axis).
    private const float DragThreshold = 4;

    // Ours: WinUI's tracker coasts on inertia and opens where the coast would come to rest. Here a release faster than
    // this (logical pixels a second) counts as resting at the far end of its direction, as a flick does.
    private const float FlickVelocity = 300;

    private static Style? s_itemStyle;

    private readonly ContentHost _contentHost;
    private readonly ItemsPanel _panel;
    private readonly List<ItemView> _views = [];

    private SwipeItems? _startItems;
    private SwipeItems? _endItems;
    private SwipeItems? _topItems;
    private SwipeItems? _bottomItems;

    private Size _size;
    private float _nearExtent; // The start (or top) side's items' length along the axis, as of the last layout.
    private float _farExtent;

    private float _offset; // How far the content has moved along the axis: towards the end edge (or down) positive.
    private Side _side;    // The side whose items are shown (WinUI's m_createdContent).
    private bool _isOpen;
    private bool _lastActionWasOpening;
    private bool _lastActionWasClosing;
    private bool _thresholdReached;
    private bool _interacting;

    private Gesture _gesture;
    private float _gestureStart;
    private Side _openSideAtStart;
    private SwipeVelocity _velocity;
    private bool _releasePending;
    private float _scrollDistance;
    private ScrollClaim _scrollClaim;

    private Track _track;
    private bool _tweenPending;
    private float _tweenTarget;

    internal SwipeNode(Node content)
    {
        ClipsContent = true; // Source: SwipeControl.cpp:1034-1042, EnsureClip: the control clips to its bounds.
        _panel = new ItemsPanel(this);
        _contentHost = new ContentHost();
        _contentHost.Add(content);
        AddChild(_panel);
        AddChild(_contentHost); // Above the items: they are uncovered as it moves.
        this.OnScroll(OnScroll);
    }

    /// <summary>Whether the swipe is horizontal (start and end items) or vertical (top and bottom items).</summary>
    /// <remarks>Source: SwipeControl.cpp:1655: horizontal unless only top or bottom items are set.</remarks>
    public Orientation Orientation =>
        _startItems is null && _endItems is null && (_topItems is not null || _bottomItems is not null)
            ? Orientation.Vertical
            : Orientation.Horizontal;

    /// <summary>Whether a side's items are open: swiped past the threshold and released, and not yet closed.</summary>
    public bool IsOpen => _isOpen;

    /// <summary>The content the swipe moves.</summary>
    public Node Content => _contentHost.Children[0];

    private bool IsHorizontal => Orientation == Orientation.Horizontal;

    /// <summary>
    /// The items at the start edge (or the top), which the content uncovers moving towards the end. Layout works in
    /// start-to-end terms and is mirrored after it in right-to-left layout, so the start items are on the right there.
    /// </summary>
    private SwipeItems? NearItems => IsHorizontal ? _startItems : _topItems;

    private SwipeItems? FarItems => IsHorizontal ? _endItems : _bottomItems;

    private SwipeItems? ItemsOf(Side side) => side switch
    {
        Side.Near => NearItems,
        Side.Far => FarItems,
        _ => null,
    };

    private SwipeItems? CurrentItems => ItemsOf(_side);

    private float ExtentOf(Side side) => side == Side.Near ? _nearExtent : side == Side.Far ? _farExtent : 0;

    /// <summary>The side the content uncovers when it moves by this much: towards the end (or down) uncovers the start (or top).</summary>
    private static Side SideOf(float offset) => offset > Epsilon ? Side.Near : offset < -Epsilon ? Side.Far : Side.None;

    /// <summary>Whether the swipe is open on an Execute item that stays open: it takes no swipe and no dismissal.</summary>
    /// <remarks>Source: SwipeControl.cpp:669-679 and :1060-1068.</remarks>
    private bool IsHeldOpen =>
        _isOpen && CurrentItems is { Mode: SwipeMode.Execute } items && items[0].BehaviorOnInvoked == SwipeBehaviorOnInvoked.RemainOpen;

    // ---- Items ----

    internal void SetItems(SwipeEdge edge, SwipeItems items)
    {
        bool vertical = edge is SwipeEdge.Top or SwipeEdge.Bottom;
        bool hasHorizontal = _startItems is not null || _endItems is not null;
        bool hasVertical = _topItems is not null || _bottomItems is not null;

        // Source: SwipeControl.cpp:1647-1676, ThrowIfHasVerticalAndHorizontalContent.
        if (vertical ? hasHorizontal : hasVertical)
            throw new InvalidOperationException("A swipe can't have both horizontal items and vertical items set at the same time.");
        if ((edge switch { SwipeEdge.Start => _startItems, SwipeEdge.End => _endItems, SwipeEdge.Top => _topItems, _ => _bottomItems }) is not null)
            throw new InvalidOperationException($"The swipe's {edge} items are already set.");

        switch (edge)
        {
            case SwipeEdge.Start:
                _startItems = items;
                break;
            case SwipeEdge.End:
                _endItems = items;
                break;
            case SwipeEdge.Top:
                _topItems = items;
                break;
            default:
                _bottomItems = items;
                break;
        }

        // Source: SwipeControl.cpp:661-694 and :847-858: WinUI's tracker takes a finger, redirected on press, along the
        // swipe's axis only (rails, no chaining), so that a finger across it pans the list around. Ours: the mouse and a
        // pen drag it too, past a threshold, where WinUI's do nothing.
        _contentHost.Draggable(OnDrag, DragThreshold, axis: Orientation, pointers: DragPointers.All);
        for (int i = 0; i < items.Count; i++)
        {
            SwipeItem item = items[i];
            ItemView view = CreateView(items, item);
            _views.Add(view);
            _panel.Add(view.Node);

            // Ours: WinUI hides its items from UI Automation (SwipeControl_themeresources.xaml:40 and :66, AccessibilityView
            // Raw), leaving no way to them but the swipe. Here each item is an action assistive technology offers on the
            // swipe, run as a tap on it would run, without opening it.
            this.AccessibleAction(item.Text, () => Invoke(item));
        }

        InvalidateLayout();
    }

    private ItemView CreateView(SwipeItems items, SwipeItem item)
    {
        TextNode label = UI.Text(item.Text)
            .TextStyle(FluentTextStyles.Caption) // Source: SwipeControl_themeresources.xaml:65-66, FontSize 12.
            .TextAlign(TextAlignment.Center)
            .Wrap();
        Node face = item.Icon is { } path
            ? UI.Column(UI.Icon(path).Width(IconSize).Height(IconSize), label).Gap(IconGap).AlignItems(Align.Center)
            : label;
        StackLayout node = UI.Stack(face.Padding(ItemPadding))
            .AlignItems(Align.Center)
            .Style(s_itemStyle ??= Freeze(new Style()
                .Background(SwipeTokens.ItemBackground)
                .Foreground(SwipeTokens.ItemForeground)
                .Pressed(static s => s.Background(SwipeTokens.ItemBackgroundPressed)))) // Source: SwipeControl_themeresources.xaml:50-54.
            .Clickable(() => Invoke(item))
            .Focusable(false) // Source: SwipeControl.cpp:725-731: any key closes the swipe, so the items are not keyboard stops.
            .AccessibilityHidden(); // The items are the swipe's accessible actions instead.
        if (items.Mode == SwipeMode.Execute)
        {
            // Source: SwipeControl.cpp:1383-1384: the strip carries the colour, the item is transparent over it.
            node.Background(FluentColors.SubtleFillColorTransparent).Foreground(item.Foreground ?? SwipeTokens.ExecuteForeground);
        }
        else
        {
            // Source: SwipeControl.cpp:1270-1284 and SwipeItem.cpp:65-76: the item's own colours over the design's.
            if (item.Background is { } background)
                node.Background(background);
            if (item.Foreground is { } foreground)
                node.Foreground(foreground);
        }

        return new ItemView(items, item, node);
    }

    private static Style Freeze(Style style)
    {
        style.Freeze();
        return style;
    }

    /// <summary>
    /// Shows the items of a side (WinUI's <c>CreateContent</c>). Every item stays laid out, as its length decides how far
    /// the content moves; the others are placed outside the strip, which clips them.
    /// </summary>
    private void ShowSide(Side side)
    {
        if (_side == side)
            return;
        _side = side;
        UpdateExecuteColors();
        InvalidateLayout();
    }

    /// <summary>Runs an item, then closes the swipe unless the item stays open (WinUI's <c>SwipeItem.InvokeSwipe</c>).</summary>
    /// <remarks>Source: SwipeItem.cpp:24-46.</remarks>
    private void Invoke(SwipeItem item)
    {
        item.Invoked();
        if (item.BehaviorOnInvoked is SwipeBehaviorOnInvoked.Close or SwipeBehaviorOnInvoked.Auto)
            Close();
    }

    // ---- Opening and closing ----

    /// <summary>
    /// Closes the swipe: the content slides back over the items. Does nothing while it is closed or being swiped.
    /// </summary>
    /// <remarks>Source: SwipeControl.cpp:67-121, <c>Close</c>.</remarks>
    public void Close()
    {
        if (!_isOpen || _lastActionWasClosing || _interacting)
            return;
        _lastActionWasClosing = true;
        UpdateIsOpen(false);
        SettleTo(0);
    }

    /// <summary>Closes the swipe unless an Execute item holds it open (WinUI's <c>CloseIfNotRemainOpenExecuteItem</c>).</summary>
    /// <remarks>Source: SwipeControl.cpp:1056-1070.</remarks>
    internal void CloseIfNotHeldOpen()
    {
        if (!IsHeldOpen)
            Close();
    }

    /// <summary>Back to closed at once, its items hidden (WinUI's <c>CloseWithoutAnimation</c>).</summary>
    /// <remarks>Source: SwipeControl.cpp:1044-1054.</remarks>
    private void CloseWithoutAnimation()
    {
        _tweenPending = false;
        _track.Stop();
        _gesture = Gesture.None;
        _interacting = false;
        _releasePending = false;
        SetOffset(0);
        Idle();
    }

    /// <summary>
    /// The content came to rest (WinUI's <c>IdleStateEntered</c>): open, an Execute item runs; closed, the items go.
    /// </summary>
    /// <remarks>Source: SwipeControl.cpp:204-249.</remarks>
    private void Idle()
    {
        _interacting = false;
        UpdateIsOpen(_offset != 0);
        if (_isOpen)
        {
            if (CurrentItems is { Mode: SwipeMode.Execute } items)
                Invoke(items[0]);
        }
        else
        {
            ShowSide(Side.None);
        }
    }

    /// <summary>Source: SwipeControl.cpp:1562-1623, <c>UpdateIsOpen</c>.</summary>
    private void UpdateIsOpen(bool open)
    {
        if (open == _isOpen)
            return;
        _isOpen = open;
        if (open)
        {
            _lastActionWasOpening = true;
            _lastActionWasClosing = false;

            // Source: SwipeControl.cpp:1592-1595: a press or a key elsewhere closes revealed items, not an Execute item.
            if (CurrentItems is { Mode: SwipeMode.Reveal } && WindowHost is { } host)
                SwipeDismissal.For(host).Opened(this);
        }
        else
        {
            _lastActionWasClosing = true;
            if (WindowHost is { } host)
                SwipeDismissal.Get(host)?.Closed(this);
        }

        InvalidateSemantics();
    }

    /// <summary>
    /// Whether the content has moved far enough for an Execute item to run, which colours it (WinUI's
    /// <c>UpdateThresholdReached</c>).
    /// </summary>
    /// <remarks>Source: SwipeControl.cpp:1625-1645.</remarks>
    private void UpdateThresholdReached(float value)
    {
        bool old = _thresholdReached;
        float effectiveSize = ExtentOf(_side) - 1;
        _thresholdReached = !_isOpen || _lastActionWasOpening
            ? MathF.Abs(value) > MathF.Min(effectiveSize, MaxThreshold) // Opening: past the threshold.
            : MathF.Abs(value) < effectiveSize;                         // Open: closing by any amount.
        if (_thresholdReached != old)
            UpdateExecuteColors();
    }

    /// <summary>Source: SwipeControl.cpp:1305-1387, the Execute item's colours before and past the threshold.</summary>
    private void UpdateExecuteColors()
    {
        if (CurrentItems is not { Mode: SwipeMode.Execute } items)
            return;
        SwipeItem item = items[0];
        foreach (ItemView view in _views)
        {
            if (view.Item == item)
                view.Node.Foreground(item.Foreground ?? (_thresholdReached ? SwipeTokens.ExecuteForegroundReached : SwipeTokens.ExecuteForeground));
        }

        _panel.InvalidatePaint();
    }

    /// <summary>The colour behind the uncovered strip.</summary>
    internal ColorToken? StripBackground
    {
        get
        {
            if (CurrentItems is not { } items)
                return null;
            if (items.Mode == SwipeMode.Execute)
            {
                // Source: SwipeControl.cpp:1323-1351.
                return items[0].Background ?? (_thresholdReached ? SwipeTokens.ExecuteBackgroundReached : SwipeTokens.ExecuteBackground);
            }

            // Source: SwipeControl.cpp:1389-1440: the item next to the content gives the strip its colour, the last of the
            // left or top items and the first of the right or bottom ones.
            bool lastItem = items == NearItems;
            return items[lastItem ? items.Count - 1 : 0].Background ?? SwipeTokens.ItemBackground;
        }
    }

    // ---- Moving ----

    private void SetOffset(float offset)
    {
        if (offset == _offset && SideOf(offset) == _side)
            return;
        _offset = offset;

        // Source: SwipeControl.cpp:374-400, ValuesChanged: moving past zero shows the items of the side it uncovers.
        Side side = SideOf(offset);
        if (side != Side.None && side != _side && ItemsOf(side) is not null)
            ShowSide(side);
        UpdateThresholdReached(offset);
        InvalidateLayout();
    }

    /// <summary>
    /// The range the content may move in, as WinUI's tracker allows: as far as the items of a side that has them, and only
    /// towards the open side while open.
    /// </summary>
    /// <remarks>Source: SwipeControl.cpp:651-659 (the tracker's limits are the items' length) and :883-897 (the swipe
    /// expression: no movement towards a side without items, and only the open side's while open).</remarks>
    private (float Low, float High) Range(Side openSide) => openSide switch
    {
        Side.Near => (0, _nearExtent),
        Side.Far => (-_farExtent, 0),
        _ => (FarItems is null ? 0 : -_farExtent, NearItems is null ? 0 : _nearExtent),
    };

    private bool BeginGesture(Gesture gesture)
    {
        if (_gesture != Gesture.None || !IsEffectivelyEnabled || (NearItems is null && FarItems is null))
            return false;
        if (IsHeldOpen)
            return false; // Source: SwipeControl.cpp:669-679.

        // Source: SwipeControl.cpp:351-372: interacting with a swipe closes the one interacted with before.
        if (WindowHost is { } host)
            SwipeDismissal.For(host).Interacted(this);

        _gesture = gesture;
        _interacting = true;
        _tweenPending = false;
        _track.Stop();
        _releasePending = false;
        _gestureStart = _offset;
        _openSideAtStart = _isOpen ? _side : Side.None;

        // Source: SwipeControl.cpp:251-280, InteractingStateEntered.
        _lastActionWasClosing = false;
        _lastActionWasOpening = false;
        _velocity.Reset();
        return true;
    }

    private void TrackGesture(float moved)
    {
        (float low, float high) = Range(_openSideAtStart);
        SetOffset(Math.Clamp(_gestureStart + moved, low, high));

        if (WindowHost is { } host && _velocity.Moved())
            host.Clock.Add(this); // The speed is sampled at the frame (SwipeVelocity says why).
    }

    private void EndGesture()
    {
        _gesture = Gesture.None;
        _releasePending = true; // Decided at the next frame, whose time says whether the pointer was still moving.
        if (WindowHost is { } host)
            host.Clock.Add(this);
        else
            FinishGesture(default);
    }

    /// <summary>
    /// Where the released content goes (WinUI's inertia resting values): open if it would come to rest past the threshold
    /// on a side with items, else closed.
    /// </summary>
    private void FinishGesture(TimeSpan now)
    {
        _interacting = false;
        float velocity = _velocity.At(now);
        float resting = MathF.Abs(velocity) >= FlickVelocity ? (velocity > 0 ? float.PositiveInfinity : float.NegativeInfinity) : _offset;

        // Source: SwipeControl.cpp:300-310: a flick from one side towards the other closes at once.
        if (MathF.Abs(_offset) > Epsilon && resting * _offset < 0)
        {
            CloseWithoutAnimation();
            return;
        }

        // Source: SwipeControl.cpp:936-1006, the resting values: a side with items opens if the content would rest past
        // the smaller of its items' length and 100 pixels; one already open stays open only at its full length, so that
        // any movement back closes it; the other side does not open while one is.
        Side side = SideOf(_offset);
        bool open = false;
        if (side != Side.None && ItemsOf(side) is not null && (_openSideAtStart == Side.None || _openSideAtStart == side))
        {
            float extent = ExtentOf(side);
            float threshold = _openSideAtStart == side ? extent : MathF.Min(extent, MaxThreshold);
            open = extent > 0 && MathF.Abs(resting) >= threshold;
        }

        UpdateIsOpen(open); // Source: SwipeControl.cpp:312, InertiaStateEntered.
        SettleTo(open ? (side == Side.Near ? _nearExtent : -_farExtent) : 0);
    }

    /// <summary>Moves the content to where it rests, over Fluent's motion, and comes to rest there.</summary>
    private void SettleTo(float target)
    {
        _tweenTarget = target;
        if (_offset == target)
        {
            _tweenPending = false;
            _track.Stop();
            Idle();
            return;
        }

        if (IsMounted && WindowHost is { IsShowing: true } host && !host.Clock.ReducesMotion)
        {
            _tweenPending = true; // Started at the next frame, where the theme gives the motion and the clock the time.
            host.Clock.Add(this);
            return;
        }

        _tweenPending = false;
        _track.Stop();
        SetOffset(target);
        Idle();
    }

    /// <inheritdoc/>
    bool IAnimator.Tick(TimeSpan now, bool reduceMotion)
    {
        if (_velocity.IsPending)
            _velocity.Sample(now, _offset);

        if (_releasePending)
        {
            _releasePending = false;
            FinishGesture(now);
        }

        if (_tweenPending)
        {
            _tweenPending = false;

            // Ours: WinUI's tracker coasts to rest on inertia, which has no duration; this settles over Fluent's
            // point-to-point motion (250 ms), as Fuju's flip view does.
            Motion motion = WindowHost?.Theme.Get(FluentMotion.PointToPoint) ?? default;
            _track.StartTween(new Vector4(_offset, 0, 0, 0), new Vector4(_tweenTarget, 0, 0, 0), motion);
        }

        if (!_track.IsActive)
            return _tweenPending;
        if (_track.Advance(now, reduceMotion))
        {
            SetOffset(_track.Value.X);
            return true;
        }

        SetOffset(_track.Value.X);
        Idle(); // May run an Execute item, which may close the swipe: a new tween to start at the next frame.
        return _tweenPending || _track.IsActive;
    }

    // ---- Input ----

    /// <summary>The pointer's movement along the axis, towards the end edge (or down): x is physical, so mirrored in right-to-left layout.</summary>
    private float Along(Point total) => IsHorizontal ? (IsRightToLeft ? -total.X : total.X) : total.Y;

    private void OnDrag(DragEventArgs e)
    {
        switch (e.Phase)
        {
            case DragPhase.Started:
                if (BeginGesture(Gesture.Drag))
                    TrackGesture(Along(e.Total));
                break;
            case DragPhase.Moved when _gesture == Gesture.Drag:
                TrackGesture(Along(e.Total));
                break;
            case DragPhase.Ended when _gesture == Gesture.Drag:
                EndGesture();
                break;
            case DragPhase.Cancelled when _gesture == Gesture.Drag:
                _velocity.Reset(); // A cancelled drag does not flick.
                EndGesture();
                break;
        }
    }

    /// <summary>
    /// A precision touchpad's pan moves the content as a finger does (WinUI redirects it to the tracker,
    /// <c>CapableTouchpadOnly</c>, SwipeControl.cpp:849); a wheel's notches do nothing.
    /// </summary>
    private void OnScroll(ScrollEventArgs e)
    {
        if (!e.IsPrecise || e.Phase == ScrollPhase.None)
            return;
        if (e.IsMomentum)
        {
            e.Handled = _scrollClaim == ScrollClaim.Claimed; // The pan was the swipe's: its glide moves nothing else.
            return;
        }

        bool horizontal = IsHorizontal;
        float dx = IsRightToLeft ? -e.DeltaX : e.DeltaX; // Towards the end edge.
        float along = -(horizontal ? dx : e.DeltaY); // The content follows the fingers, as scrolled content does.
        float across = horizontal ? e.DeltaY : dx;
        switch (e.Phase)
        {
            case ScrollPhase.MayBegin:
                _scrollClaim = ScrollClaim.Undecided;
                return;
            case ScrollPhase.Began:
            case ScrollPhase.Changed:
                if (e.Phase == ScrollPhase.Began && _gesture != Gesture.Scroll)
                    _scrollClaim = ScrollClaim.Undecided;
                if (_scrollClaim == ScrollClaim.Undecided && (along != 0 || across != 0))
                {
                    // The pan is the swipe's if it first moves along the axis where the content can go, as a scroll view
                    // takes a pan whose first movement moves it; otherwise it goes on to the scroll views around.
                    (float low, float high) = Range(_isOpen ? _side : Side.None);
                    bool canMove = along > 0 ? _offset < high : along < 0 && _offset > low;
                    _scrollClaim = MathF.Abs(along) >= MathF.Abs(across) && canMove && BeginGesture(Gesture.Scroll)
                        ? ScrollClaim.Claimed
                        : ScrollClaim.Declined;
                    _scrollDistance = 0;
                }

                if (_scrollClaim != ScrollClaim.Claimed || _gesture != Gesture.Scroll)
                    return;
                _scrollDistance += along;
                TrackGesture(_scrollDistance);
                e.Handled = true;
                return;
            default:
                if (_gesture == Gesture.Scroll)
                {
                    EndGesture();
                    e.Handled = true;
                }

                if (_scrollClaim != ScrollClaim.Claimed)
                    _scrollClaim = ScrollClaim.Undecided;
                return;
        }
    }

    // ---- Life ----

    /// <inheritdoc/>
    protected override void OnMount()
    {
        base.OnMount();

        // Source: SwipeControl.cpp:540-553: a swipe added to the tree again (a list's recycled item) starts closed.
        CloseWithoutAnimation();
    }

    /// <inheritdoc/>
    protected override void OnUnmount()
    {
        if (WindowHost is { } host)
        {
            host.Clock.Remove(this);
            SwipeDismissal.Get(host)?.Forget(this);
        }

        _tweenPending = _releasePending = false;
        _velocity.Reset();
        _track.Stop();
        _gesture = Gesture.None;
        base.OnUnmount();
    }

    // ---- Layout ----

    /// <inheritdoc/>
    protected override Size Arrange(LayoutChildren children, Constraints constraints)
    {
        // Source: SwipeControl.cpp:156-176, MeasureOverride: the control takes all the space it is given, and its content's
        // size where the space is unbounded; at least ListViewItem's minimum size (SwipeControl.xaml:6-7).
        float minWidth = constraints.HasBoundedWidth ? constraints.MaxWidth : Math.Max(constraints.MinWidth, MinControlWidth);
        float minHeight = constraints.HasBoundedHeight ? constraints.MaxHeight : Math.Max(constraints.MinHeight, MinControlHeight);
        Constraints content = new(
            Math.Min(minWidth, constraints.MaxWidth), constraints.MaxWidth,
            Math.Min(minHeight, constraints.MaxHeight), constraints.MaxHeight);

        bool horizontal = IsHorizontal;
        Size size = default;
        for (int i = 0; i < children.Count; i++)
        {
            if (children[i].Node == _contentHost)
            {
                size = constraints.Constrain(children[i].Measure(content));
                children[i].Measure(Constraints.Tight(size));
                children[i].Place(horizontal ? _offset : 0, horizontal ? 0 : _offset);
            }
        }

        _size = size;
        float revealed = MathF.Abs(_offset);
        Rect strip = _side == Side.None || revealed <= 0
            ? default
            : horizontal
                ? new Rect(_side == Side.Near ? 0 : size.Width - revealed, 0, revealed, size.Height)
                : new Rect(0, _side == Side.Near ? 0 : size.Height - revealed, size.Width, revealed);
        for (int i = 0; i < children.Count; i++)
        {
            if (children[i].Node == _panel)
            {
                // The strip's size, within the swipe's: the swipe's size is in the constraints so that the panel lays its
                // items out again when it changes, as an Execute item's length and the end items' place follow it.
                _panel.Strip = strip;
                children[i].Measure(new Constraints(strip.Width, size.Width, strip.Height, size.Height));
                children[i].Place(strip.X, strip.Y);
            }
        }

        return size;
    }

    /// <summary>
    /// Measures the items of every side (their length decides how far the content moves) and places the shown side's, each
    /// where it stays while the strip over it grows.
    /// </summary>
    internal void ArrangeItems(LayoutChildren children, Rect strip)
    {
        bool horizontal = IsHorizontal;
        Size size = _size;
        float near = 0, far = 0;
        SwipeItems? nearItems = NearItems, farItems = FarItems, shown = CurrentItems;
        for (int i = 0; i < children.Count; i++)
        {
            ItemView view = ViewOf(children[i].Node);
            float length = view.Items.Mode == SwipeMode.Execute
                ? (horizontal ? size.Width : size.Height) // Source: SwipeControl.cpp:1286-1301: an Execute item is as long as the control.
                : MeasureRevealItem(children[i], horizontal, size);
            view.Length = length;
            if (view.Items == nearItems)
                near += length;
            else if (view.Items == farItems)
                far += length;
        }

        _nearExtent = near;
        _farExtent = far;
        if (shown is null)
        {
            PlaceAway(children, null);
            return;
        }

        if (shown.Mode == SwipeMode.Execute)
        {
            // Source: SwipeControl.cpp:906-914, the execute expression: the item moves at half the content's speed, so that
            // its icon and label stay centred in the uncovered strip. Here it fills the strip and centres them.
            PlaceAway(children, shown);
            for (int i = 0; i < children.Count; i++)
            {
                if (ViewOf(children[i].Node).Items != shown)
                    continue;
                children[i].Measure(Constraints.Tight(strip.Size));
                children[i].Place(0, 0);
            }

            return;
        }

        // Source: SwipeControl.cpp:1126-1175, AlignStackPanel: the items stack at their side's edge, in a stack panel that
        // flows in reading order, and stay there while the strip over them (the clip, :924-930 and :1219-1249) grows.
        // Placed from the start edge; the layout mirrors it in right-to-left layout.
        PlaceAway(children, shown);
        float extent = shown == nearItems ? near : far;
        float groupStart = shown == nearItems ? 0 : (horizontal ? size.Width : size.Height) - extent;
        float run = 0;
        for (int i = 0; i < children.Count; i++)
        {
            ItemView view = ViewOf(children[i].Node);
            if (view.Items != shown)
                continue;
            float at = groupStart + run;
            run += view.Length;
            if (horizontal)
                children[i].Place(at - strip.X, 0);
            else
                children[i].Place(0, at - strip.Y);
        }
    }

    /// <summary>A revealed item: as long as its label and icon, at least 68 by 40, as tall (or wide) as the control.</summary>
    private static float MeasureRevealItem(LayoutChild child, bool horizontal, Size size)
    {
        if (horizontal)
        {
            Size natural = child.Measure(new Constraints(ItemMinWidth, float.PositiveInfinity, size.Height, size.Height));
            return natural.Width;
        }

        Size tall = child.Measure(new Constraints(size.Width, size.Width, ItemMinHeight, float.PositiveInfinity));
        return tall.Height;
    }

    /// <summary>Places the items of the sides not shown beyond the strip's end, where its clip hides them.</summary>
    private void PlaceAway(LayoutChildren children, SwipeItems? shown)
    {
        float away = (IsHorizontal ? _size.Width : _size.Height) * 2;
        for (int i = 0; i < children.Count; i++)
        {
            if (ViewOf(children[i].Node).Items == shown)
                continue;
            if (IsHorizontal)
                children[i].Place(away, 0);
            else
                children[i].Place(0, away);
        }
    }

    private ItemView ViewOf(Node node)
    {
        foreach (ItemView view in _views)
        {
            if (view.Node == node)
                return view;
        }

        throw new InvalidOperationException("A swipe's items panel holds only its items.");
    }

    /// <summary>None: the content moves, so a swipe has no line for others to align by.</summary>
    protected override TextLine GetFirstLine() => TextLine.None;

    private enum Side : byte
    {
        None,
        Near,
        Far,
    }

    private enum Gesture : byte
    {
        None,
        Drag,
        Scroll,
    }

    private enum ScrollClaim : byte
    {
        Undecided,
        Claimed,
        Declined,
    }

    private sealed class ItemView(SwipeItems items, SwipeItem item, StackLayout node)
    {
        public SwipeItems Items { get; } = items;

        public SwipeItem Item { get; } = item;

        public StackLayout Node { get; } = node;

        public float Length { get; set; }
    }

    /// <summary>The content's frame: it moves, and is hit everywhere in its bounds, so that a press anywhere on it swipes.</summary>
    private sealed class ContentHost : Layout
    {
        public void Add(Node node) => AddChild(node);

        protected override Size Arrange(LayoutChildren children, Constraints constraints)
        {
            Size size = default;
            for (int i = 0; i < children.Count; i++)
            {
                size = children[i].Measure(constraints);
                children[i].Place(0, 0);
            }

            return constraints.Constrain(size);
        }
    }

    /// <summary>The uncovered strip: its colour, and the shown side's items, clipped to it.</summary>
    private sealed class ItemsPanel : Layout
    {
        private readonly SwipeNode _owner;

        public ItemsPanel(SwipeNode owner)
        {
            _owner = owner;
            ClipsContent = true;
        }

        public Rect Strip { get; set; }

        public void Add(Node node) => AddChild(node);

        protected override Size Arrange(LayoutChildren children, Constraints constraints)
        {
            _owner.ArrangeItems(children, Strip);
            return constraints.Constrain(Strip.Size);
        }

        protected override void PaintContent(PaintContext context)
        {
            if (Bounds.Width <= 0 || Bounds.Height <= 0 || _owner.StripBackground is not { } background)
                return;
            context.FillRect(new Rect(0, 0, Bounds.Width, Bounds.Height), context.Theme.Get(background));
        }
    }
}

/// <summary>The side of a swipe a set of items is on.</summary>
internal enum SwipeEdge : byte
{
    Start,
    End,
    Top,
    Bottom,
}
