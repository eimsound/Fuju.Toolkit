using System.Numerics;
using Fuju.Accessibility;
using Fuju.Animation;
using Fuju.Fluent;
using Fuju.Input;
using Fuju.Platform;

namespace Fuju.FlipView;

/// <summary>
/// The flip view made by <see cref="FlipViewUI.FlipView{T}(Func{IReadOnlyList{T}}, Func{int}, Action{int}, Func{T, Node}, Orientation)"/>:
/// one item of a collection at a time, filling the control, flipped to the previous or next with its buttons, the
/// keyboard, the wheel, or by dragging or swiping it. It creates nodes for the item shown and its neighbours only.
/// </summary>
public sealed class FlipViewNode : Layout, IAnimator
{
    // Source: FlipView_themeresources.xaml, the buttons' Width, Height and Margin.
    private const float ButtonThickness = 16;
    private const float ButtonLength = 38;
    private const float ButtonMargin = 1;

    // Source: FlipView_themeresources.xaml, the arrows are U+EDD9 to U+EDDC (CaretLeftSolid8 and the others) at 8 px, which
    // fill about 7 px of their em; Fuju's carets fill 6 of their 12 units, so a 14 px icon has WinUI's footprint, as
    // Fuju's scroll bar draws the same carets.
    private const float ArrowSize = 14;

    // Source: FlipView_themeresources.xaml, FlipViewButtonScalePressed.
    private const float ArrowScalePressed = 0.875f;

    // Source: FlipView_Partial.h, FLIP_VIEW_BUTTONS_SHOW_DURATION_MS.
    private static readonly TimeSpan ButtonsShowDuration = TimeSpan.FromMilliseconds(3000);

    // Source: FlipView_Partial.h, FLIP_VIEW_DISTINCT_SCROLL_WHEEL_DELAY_MS.
    private static readonly TimeSpan DistinctWheelDelay = TimeSpan.FromMilliseconds(200);

    // Ours: a release faster than this (logical pixels a second) finishes the flip it is heading for, as a flick does.
    private const float FlickVelocity = 300;

    // Ours: a pointer that rested longer than this before its release had no speed left.
    private static readonly TimeSpan VelocityWindow = TimeSpan.FromMilliseconds(100);

    // Ours: a press must move this far before it drags the items, so that a tap still clicks what is in them.
    private const float DragThreshold = 4;

    private static Style? s_style;
    private static Style? s_buttonStyle;
    private static Style? s_arrowStyle;

    private readonly ItemSource _source;
    private readonly Func<int> _selectedIndex;
    private readonly Action<int> _setSelectedIndex;
    private readonly Orientation _orientation;
    private readonly Scope? _ownerScope;
    private readonly StackLayout _previous;
    private readonly StackLayout _next;
    private readonly List<ItemHost> _hosts = [];

    private int _count;
    private int _selected = -1;
    private float _offset; // The position shown, in items: the selected index at rest.
    private float _extent; // The viewport's length along the axis, as of the last layout.

    private Track _track;
    private bool _tweenPending;

    private Gesture _gesture;
    private int _gestureIndex;
    private float _gestureOffset;
    private float _gestureDistance; // Towards the next item, in logical pixels.
    private float _velocity;
    private TimeSpan _sampleTime;
    private float _sampleDistance;
    private bool _releasePending;
    private ScrollClaim _scrollClaim;

    private int _wheelPending;
    private int _lastWheelDirection;
    private TimeSpan _lastWheelTime;

    private bool _showButtons;
    private bool _restartButtonsTimer;
    private TimeSpan _hideButtonsAt;
    private bool _focusVisible;

    internal FlipViewNode(ItemSource source, Func<int> selectedIndex, Action<int> setSelectedIndex, Orientation orientation)
    {
        _source = source;
        _selectedIndex = selectedIndex;
        _setSelectedIndex = setSelectedIndex;
        _orientation = orientation;
        _ownerScope = Scope.Current;
        ClipsContent = true;

        bool horizontal = orientation == Orientation.Horizontal;
        _previous = CreateButton(horizontal ? Glyphs.CaretStart : Glyphs.CaretUp, MovePrevious);
        _previous.Semantics(static s => s.Name(ControlStrings.Current.Previous));
        _next = CreateButton(horizontal ? Glyphs.CaretEnd : Glyphs.CaretDown, MoveNext);
        _next.Semantics(static s => s.Name(ControlStrings.Current.Next));
        AddChild(_previous);
        AddChild(_next);

        this.Style(s_style ??= Freeze(new Style()
                .Background(FlipViewTokens.Background)
                .CornerRadius(FluentMetrics.ControlCornerRadius)
                .FocusVisible(static s => s.FocusVisual())))
            .Focusable()
            .Draggable(OnDrag, DragThreshold, systemMultiple: 1)
            .OnScroll(OnScroll)
            .OnPointerMoved(OnPointerMoved)
            .OnPointerPressed(OnPointerPressed)
            .OnControlKeyDown(OnKey);

        StateProbe probe = new(this);
        AttachFragment(probe);
        probe.InteractionStateFrom(this);

        source.Start(this);
        Binding<int>.Start(this, selectedIndex, static (node, index) => Reactive.Untracked(() =>
        {
            ((FlipViewNode)node).OnSelectedIndexChanged(index); // Only the index is followed, not what showing it reads.
            return 0;
        }));
    }

    /// <summary>The axis the items are laid out along and flipped across.</summary>
    public Orientation Orientation => _orientation;

    /// <summary>How many items there are.</summary>
    public int ItemCount => _count;

    /// <summary>
    /// The index of the item shown, or -1 while there are none: the bound index, kept within the items (an index past
    /// the end shows the last item, a negative one the first).
    /// </summary>
    public int SelectedIndex => _selected;

    /// <summary>The button that flips to the previous item, shown while the pointer is over the flip view.</summary>
    public Node PreviousButton => _previous;

    /// <summary>The button that flips to the next item, shown while the pointer is over the flip view.</summary>
    public Node NextButton => _next;

    private bool IsHorizontal => _orientation == Orientation.Horizontal;

    private ItemHost? SelectedHost
    {
        get
        {
            foreach (ItemHost host in _hosts)
            {
                if (host.Index == _selected)
                    return host;
            }

            return null;
        }
    }

    private bool CanAnimate => IsMounted && WindowHost is { IsShowing: true } host && !host.Clock.ReducesMotion;

    private static Style Freeze(Style style)
    {
        style.Freeze();
        return style;
    }

    private StackLayout CreateButton(VectorPath glyph, Action onClick)
    {
        bool horizontal = IsHorizontal;
        IconNode arrow = UI.Icon(glyph)
            .Width(ArrowSize)
            .Height(ArrowSize)
            .Style(s_arrowStyle ??= Freeze(new Style().Pressed(static s => s.Scale(ArrowScalePressed))));
        StackLayout button = UI.Stack(arrow);
        arrow.InteractionStateFrom(button); // The arrow shrinks while the button is pressed.
        button.AlignItems(Align.Center)
            .Width(horizontal ? ButtonThickness : ButtonLength)
            .Height(horizontal ? ButtonLength : ButtonThickness)
            .Style(s_buttonStyle ??= Freeze(new Style()
                .Background(FlipViewTokens.ButtonBackground)
                .Foreground(FlipViewTokens.ArrowForeground)
                .Border(1, FlipViewTokens.ButtonBorder)
                .CornerRadius(FluentMetrics.ControlCornerRadius)
                .Cursor(CursorShape.Arrow)
                .Hover(static s => s.Background(FlipViewTokens.ButtonBackgroundPointerOver).Foreground(FlipViewTokens.ArrowForegroundPointerOver))
                .Pressed(static s => s.Background(FlipViewTokens.ButtonBackgroundPressed).Foreground(FlipViewTokens.ArrowForegroundPressed))))
            .Clickable(onClick)
            .Focusable(false)
            .Role(SemanticRole.Button);
        button.IsVisible = false;
        return button;
    }

    // ---- Items and selection ----

    /// <summary>The items changed: keep the selected index within them and rebuild the items that are no longer the same.</summary>
    internal void OnItemsChanged()
    {
        _count = _source.Count;
        for (int i = _hosts.Count - 1; i >= 0; i--)
        {
            if (_hosts[i].Index >= _count || !_source.IsUnchanged(_hosts[i].Index))
                Release(_hosts[i]);
        }

        int index = Coerce(Reactive.Untracked(_selectedIndex));
        bool inGesture = _gesture != Gesture.None || _releasePending;
        EndGestureNow(); // A drag or swipe over items that changed ends where it is: the items settle on the index.
        if (index != _selected || _hosts.Count == 0 || inGesture)
        {
            GoTo(index, animate: false);
        }
        else
        {
            Refresh();
            InvalidateItemSemantics(); // The position among the items.
        }
    }

    private void OnSelectedIndexChanged(int value)
    {
        int index = Coerce(value);
        if (index == _selected)
            return;
        EndGestureNow();
        GoTo(index, animate: _selected >= 0 && Math.Abs(index - _selected) == 1);
    }

    /// <summary>An index within the items, as WinUI keeps <c>SelectedIndex</c>: -1 only while there are none.</summary>
    private int Coerce(int index) => _count == 0 ? -1 : Math.Clamp(index, 0, _count - 1);

    private void MovePrevious() => Select(_selected - 1);

    private void MoveNext() => Select(_selected + 1);

    /// <summary>
    /// Asks for an item to be selected, as the user did, and shows the index the application then holds: it may have
    /// taken another one, or kept its own.
    /// </summary>
    private void Select(int index)
    {
        if (_count == 0)
            return;
        index = Math.Clamp(index, 0, _count - 1);
        int before = _selected;
        if (index != before)
            _setSelectedIndex(index);
        int now = Coerce(Reactive.Untracked(_selectedIndex));
        if (now != _selected)
            GoTo(now, animate: before >= 0 && Math.Abs(now - before) == 1);
    }

    /// <summary>Shows an item: flipping to it over Fluent's point-to-point motion, or at once.</summary>
    private void GoTo(int index, bool animate)
    {
        int focusedItem = -1;
        if (WindowHost?.FocusedNode is { } focused && focused != this && IsAncestorOrSelf(focused))
        {
            foreach (ItemHost host in _hosts)
            {
                if (host.IsAncestorOrSelf(focused))
                    focusedItem = host.Index;
            }
        }

        _selected = index;
        if (index >= 0 && animate && CanAnimate && _offset != index)
        {
            _tweenPending = true; // Started at the next frame, where the theme gives the motion and the clock the time.
            WindowHost!.Clock.Add(this);
        }
        else
        {
            _tweenPending = false;
            _track.SnapTo(new Vector4(Math.Max(index, 0), 0, 0, 0));
            _offset = Math.Max(index, 0);
        }

        Refresh();
        InvalidateLayout();
        InvalidateItemSemantics();
        if (focusedItem >= 0 && focusedItem != index)
            Focus(); // The item that had focus is leaving: the flip view keeps it, as WinUI moves it to the new item.
    }

    private void InvalidateItemSemantics()
    {
        InvalidateSemantics();
        foreach (ItemHost host in _hosts)
            host.InvalidateSemantics();
    }

    /// <summary>Creates the items around what is shown and drops the others, and shows only what is in view.</summary>
    private void Refresh()
    {
        EnsureRealized();
        UpdateHosts();
        UpdateButtons();
    }

    private void EnsureRealized()
    {
        int first = 0, last = -1;
        if (_selected >= 0)
        {
            float target = _tweenPending || _track.IsActive ? _track.Target.X : _selected;
            float low = MathF.Min(MathF.Min(_offset, _selected), target);
            float high = MathF.Max(MathF.Max(_offset, _selected), target);
            first = Math.Max(0, (int)MathF.Floor(low) - 1);
            last = Math.Min(_count - 1, (int)MathF.Ceiling(high) + 1);
        }

        for (int i = _hosts.Count - 1; i >= 0; i--)
        {
            if (_hosts[i].Index < first || _hosts[i].Index > last)
                Release(_hosts[i]);
        }

        for (int index = first; index <= last; index++)
        {
            if (!HasHost(index))
                Realize(index);
        }
    }

    private bool HasHost(int index)
    {
        foreach (ItemHost host in _hosts)
        {
            if (host.Index == index)
                return true;
        }

        return false;
    }

    private void Realize(int index)
    {
        ItemHost host = new(this, index);
        host.Scope = new Scope(_ownerScope ?? WindowHost?.RootScope, host);
        host.SetContent(host.Scope.Run(() => _source.Build(index)));
        host.IsVisible = false;
        _hosts.Add(host);
        InsertChild(0, host); // Behind the buttons.
    }

    private void Release(ItemHost host)
    {
        _hosts.Remove(host);
        host.Scope?.Dispose();
        int at = IndexOfChild(host);
        if (at >= 0)
            RemoveChildAt(at);
    }

    /// <summary>Shows the items in view and the selected one, and hides the others from assistive technology and the keyboard.</summary>
    private void UpdateHosts()
    {
        foreach (ItemHost host in _hosts)
        {
            bool selected = host.Index == _selected;
            host.IsVisible = selected || MathF.Abs(host.Index - _offset) < 1;
            host.AccessibilityHidden(!selected);
        }
    }

    private void UpdateButtons()
    {
        bool show = _showButtons && IsEffectivelyEnabled && _selected >= 0;
        _previous.IsVisible = show && _selected > 0;
        _next.IsVisible = show && _selected < _count - 1;
    }

    private void SetOffset(float offset)
    {
        if (offset == _offset)
            return;
        _offset = offset;
        UpdateHosts();
        InvalidateOwnLayout();
    }

    // ---- Frames ----

    /// <inheritdoc/>
    bool IAnimator.Tick(TimeSpan now, bool reduceMotion)
    {
        if (_releasePending)
        {
            _releasePending = false;
            FinishGesture(now);
        }

        if (_wheelPending != 0)
            Wheel(now);

        if (_restartButtonsTimer)
        {
            _restartButtonsTimer = false;
            _hideButtonsAt = now + ButtonsShowDuration;
            WindowHost?.WakeAt(this, _hideButtonsAt);
        }
        else if (_showButtons && now >= _hideButtonsAt && !KeepButtons)
        {
            HideButtons();
        }

        if (_tweenPending)
        {
            _tweenPending = false;
            Motion motion = WindowHost?.Theme.Get(FluentMotion.PointToPoint) ?? default;
            _track.StartTween(new Vector4(_offset, 0, 0, 0), new Vector4(_selected, 0, 0, 0), motion);
        }

        if (!_track.IsActive)
            return false;
        bool running = _track.Advance(now, reduceMotion);
        SetOffset(_track.Value.X);
        if (!running)
            Refresh(); // The neighbours of the item the flip ended at, and no others.
        return running;
    }

    /// <inheritdoc/>
    protected override void OnUnmount()
    {
        WindowHost?.Clock.Remove(this);
        WindowHost?.CancelWake(this);
        _releasePending = _tweenPending = _restartButtonsTimer = false;
        _wheelPending = 0;
        _gesture = Gesture.None;
        _track.SnapTo(new Vector4(Math.Max(_selected, 0), 0, 0, 0));
        _offset = Math.Max(_selected, 0);
        _showButtons = false;
        base.OnUnmount();
    }

    /// <inheritdoc/>
    protected override void OnMount()
    {
        base.OnMount();
        Refresh(); // At rest on the selected item, without the buttons, whatever it was showing when it left.
        InvalidateLayout();
    }

    // ---- Layout ----

    /// <inheritdoc/>
    protected override Size Arrange(LayoutChildren children, Constraints constraints)
    {
        bool horizontal = IsHorizontal;
        ItemHost? selected = SelectedHost;
        bool selectedMeasured = false;
        Size size;
        if (constraints.HasBoundedWidth && constraints.HasBoundedHeight)
        {
            size = constraints.Max;
        }
        else
        {
            // Unbounded along an axis: as long there as the item shown, as WinUI's measures it.
            Size content = default;
            for (int i = 0; i < children.Count && selected is { IsVisible: true }; i++)
            {
                if (children[i].Node != selected)
                    continue;
                content = children[i].Measure(new Constraints(
                    constraints.HasBoundedWidth ? constraints.MaxWidth : constraints.MinWidth, constraints.MaxWidth,
                    constraints.HasBoundedHeight ? constraints.MaxHeight : constraints.MinHeight, constraints.MaxHeight));
                selectedMeasured = true;
            }

            size = constraints.Constrain(content);
        }

        _extent = horizontal ? size.Width : size.Height;
        Size buttonSize = horizontal ? new Size(ButtonThickness, ButtonLength) : new Size(ButtonLength, ButtonThickness);
        for (int i = 0; i < children.Count; i++)
        {
            LayoutChild child = children[i];
            Node node = child.Node;
            if (!node.IsVisible)
                continue;
            if (node is ItemHost host)
            {
                if (!(selectedMeasured && host == selected))
                    child.Measure(Constraints.Tight(size));
                float along = (host.Index - _offset) * _extent;
                if (horizontal)
                    child.Place(along, 0);
                else
                    child.Place(0, along);
            }
            else
            {
                child.Measure(Constraints.Tight(buttonSize));
                bool previous = node == _previous;
                if (horizontal)
                    child.Place(previous ? ButtonMargin : size.Width - ButtonMargin - ButtonThickness, (size.Height - ButtonLength) / 2);
                else
                    child.Place((size.Width - ButtonLength) / 2, previous ? ButtonMargin : size.Height - ButtonMargin - ButtonThickness);
            }
        }

        return size;
    }

    /// <summary>None: what is in view moves as it flips, so a flip view has no line for others to align by.</summary>
    protected override TextLine GetFirstLine() => TextLine.None;

    // ---- The previous and next buttons ----

    /// <summary>Shows the buttons and starts their time again, as the pointer moving over the flip view does in WinUI.</summary>
    private void ShowButtons()
    {
        if (!IsEffectivelyEnabled || WindowHost is not { } host)
            return;
        _restartButtonsTimer = true; // The time is taken at the next frame: between frames the clock shows the last one's.
        host.Clock.Add(this);
        if (!_showButtons)
        {
            _showButtons = true;
            UpdateButtons();
        }
    }

    private void HideButtons()
    {
        if (!_showButtons)
            return;
        WindowHost?.CancelWake(this);
        _restartButtonsTimer = false;
        if (KeepButtons)
            return;
        _showButtons = false;
        UpdateButtons();
    }

    /// <summary>While the pointer is over a button, the buttons stay.</summary>
    private bool KeepButtons => (_previous.IsVisible && _previous.IsHovered) || (_next.IsVisible && _next.IsHovered);

    private void OnPointerMoved(PointerEventArgs e)
    {
        if (e.PointerType != PointerType.Touch)
            ShowButtons();
    }

    private void OnPointerPressed(PointerEventArgs e)
    {
        if (e.PointerType == PointerType.Touch)
            HideButtons();
    }

    /// <summary>The flip view's hover, press or focus changed.</summary>
    private void OnInteractionChanged()
    {
        NodeInteraction interaction = GetInteraction();
        if (interaction.IsFocusVisible && !_focusVisible)
            ShowButtons(); // Keyboard focus shows the buttons, as in WinUI.
        _focusVisible = interaction.IsFocusVisible;
        if (!interaction.IsHovered && _showButtons && WindowHost is { } host)
        {
            _restartButtonsTimer = true; // Leaving from a button, which kept them: their time starts again.
            host.Clock.Add(this);
        }
    }

    // ---- Keyboard ----

    private void OnKey(KeyEventArgs e)
    {
        if (e.Handled || _count == 0 || (e.Modifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) != 0)
            return;
        bool rtl = IsRightToLeft;
        int target;
        switch (e.Key.Named)
        {
            // As WinUI's Selector.HandleNavigationKey: every arrow flips in either orientation, left and right mirrored.
            case NamedKey.ArrowLeft:
                target = _selected + (rtl ? 1 : -1);
                break;
            case NamedKey.ArrowRight:
                target = _selected + (rtl ? -1 : 1);
                break;
            case NamedKey.ArrowUp:
            case NamedKey.PageUp:
                target = _selected - 1;
                break;
            case NamedKey.ArrowDown:
            case NamedKey.PageDown:
                target = _selected + 1;
                break;
            case NamedKey.Home:
                target = 0;
                break;
            case NamedKey.End:
                target = _count - 1;
                break;
            default:
                return;
        }

        e.Handled = true; // At either end too, as WinUI's FlipViewItem marks it.
        if (_gesture != Gesture.None)
            return;
        Select(target);
    }

    // ---- Dragging and swiping ----

    /// <summary>The pointer's distance along the axis towards the next item: against the drag, as the items follow it.</summary>
    private float TowardsNext(Point total) => IsHorizontal ? (IsRightToLeft ? total.X : -total.X) : -total.Y;

    private void OnDrag(DragEventArgs e)
    {
        switch (e.Phase)
        {
            case DragPhase.Started:
                if (BeginGesture(Gesture.Drag))
                    TrackGesture(TowardsNext(e.Total));
                break;
            case DragPhase.Moved when _gesture == Gesture.Drag:
                TrackGesture(TowardsNext(e.Total));
                break;
            case DragPhase.Ended when _gesture == Gesture.Drag:
                EndGesture();
                break;
            case DragPhase.Cancelled when _gesture == Gesture.Drag:
                _velocity = 0;
                EndGesture();
                break;
        }
    }

    private void OnScroll(ScrollEventArgs e)
    {
        if (_count == 0 || _selected < 0 || (e.Modifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0)
            return;

        bool horizontal = IsHorizontal;
        float dx = IsRightToLeft ? -e.DeltaX : e.DeltaX; // Positive towards the end edge.
        float along = horizontal ? dx : e.DeltaY;
        float across = horizontal ? e.DeltaY : dx;

        if (e.IsPrecise && e.Phase != ScrollPhase.None)
        {
            // A trackpad's gesture pans the items as a finger does and settles on one when it ends.
            if (e.IsMomentum)
            {
                e.Handled = _scrollClaim == ScrollClaim.Claimed; // The flick was ours: its glide moves nothing else.
                return;
            }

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
                        // The gesture is the flip view's if it first moves along its axis towards an item, as a
                        // scroll view takes a gesture whose first movement moves it; otherwise it goes on to the
                        // containers around.
                        bool canMove = along > 0 ? _selected < _count - 1 : along < 0 && _selected > 0;
                        _scrollClaim = MathF.Abs(along) >= MathF.Abs(across) && canMove && BeginGesture(Gesture.Scroll)
                            ? ScrollClaim.Claimed
                            : ScrollClaim.Declined;
                    }

                    if (_scrollClaim != ScrollClaim.Claimed || _gesture != Gesture.Scroll)
                        return;
                    TrackGesture(_gestureDistance + along);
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

        // A wheel's notch flips once, as WinUI's OnPointerWheelChanged does.
        if (_gesture != Gesture.None)
            return;
        float delta = e.DeltaY != 0 ? e.DeltaY : dx;
        if (delta == 0)
            return;
        int direction = delta > 0 ? 1 : -1;
        if (direction < 0 ? _selected <= 0 : _selected >= _count - 1)
            return; // At the end: the scroll goes on to the containers around.
        e.Handled = true;
        _wheelPending = direction;
        WindowHost?.Clock.Add(this); // Decided at the next frame, which has the time.
    }

    /// <summary>
    /// A wheel notch flips if it turned the other way from the last flip, or came after a pause: a touchpad's flick, which
    /// arrives as a stream of notches, flips once.
    /// </summary>
    private void Wheel(TimeSpan now)
    {
        int direction = _wheelPending;
        _wheelPending = 0;
        bool canFlip = direction != _lastWheelDirection || now - _lastWheelTime > DistinctWheelDelay;
        _lastWheelTime = now;
        if (!canFlip)
            return;
        int before = _selected;
        Select(_selected + direction);
        if (_selected != before)
            _lastWheelDirection = direction;
    }

    private bool BeginGesture(Gesture gesture)
    {
        if (_count < 2 || _selected < 0 || _gesture != Gesture.None)
            return false;
        _gesture = gesture;
        _tweenPending = false;
        _track.Stop();
        _releasePending = false;
        _gestureIndex = _selected;
        _gestureOffset = _offset;
        _gestureDistance = 0;
        _velocity = 0;
        _sampleTime = WindowHost?.Clock.Now ?? default;
        _sampleDistance = 0;
        return true;
    }

    private void TrackGesture(float distance)
    {
        _gestureDistance = distance;
        if (WindowHost is { } host && host.Clock.Now > _sampleTime)
        {
            TimeSpan now = host.Clock.Now;
            _velocity = (float)((distance - _sampleDistance) / (now - _sampleTime).TotalSeconds);
            _sampleTime = now;
            _sampleDistance = distance;
        }

        if (_extent <= 0)
            return;
        // As far as the neighbours on either side, as WinUI's single mandatory snap points allow.
        float low = Math.Max(0, _gestureIndex - 1);
        float high = Math.Max(low, Math.Min(_count - 1, _gestureIndex + 1));
        SetOffset(Math.Clamp(_gestureOffset + (distance / _extent), low, high));
    }

    private void EndGesture()
    {
        _gesture = Gesture.None;
        _releasePending = true; // Settled at the next frame, whose time says whether the pointer was still moving.
        WindowHost?.Clock.Add(this);
    }

    /// <summary>A gesture was taken over by a change of the selected index from outside.</summary>
    private void EndGestureNow()
    {
        _gesture = Gesture.None;
        _releasePending = false;
    }

    private void FinishGesture(TimeSpan now)
    {
        float velocity = now - _sampleTime > VelocityWindow ? 0 : _velocity;
        int target = MathF.Abs(velocity) >= FlickVelocity
            ? (int)(velocity > 0 ? MathF.Ceiling(_offset) : MathF.Floor(_offset))
            : (int)MathF.Round(_offset);
        target = Math.Clamp(target, Math.Max(0, _gestureIndex - 1), Math.Min(_count - 1, _gestureIndex + 1));
        if (target != _selected)
            _setSelectedIndex(target);
        // Whatever the application holds, settle on it from where the gesture left the items.
        GoTo(Coerce(Reactive.Untracked(_selectedIndex)), animate: true);
    }

    // ---- Accessibility ----

    /// <inheritdoc/>
    protected override SemanticRole SemanticRoleHint => SemanticRole.ListBox;

    /// <inheritdoc/>
    protected override void DescribeSemantics(SemanticsBuilder semantics)
    {
        semantics.RoleDescription(FlipViewStrings.Current.RoleDescription).Orientation(_orientation);
        if (SelectedHost is { } host)
            semantics.ActiveDescendant(host);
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

    /// <summary>Hears the flip view's hover, press and focus change, as a node following its state does.</summary>
    private sealed class StateProbe : Node
    {
        private readonly FlipViewNode _owner;

        public StateProbe(FlipViewNode owner)
        {
            _owner = owner;
            MarkAsFragment();
        }

        /// <inheritdoc/>
        protected override Size MeasureContent(LayoutPass pass, in Constraints constraints, in Edges padding) => default;

        /// <inheritdoc/>
        protected override void OnStateSourceChanged() => _owner.OnInteractionChanged();
    }

    /// <summary>Holds one item's node at the size of the flip view: an option of the list box the flip view is.</summary>
    private sealed class ItemHost(FlipViewNode owner, int index) : Layout
    {
        public int Index { get; } = index;

        public Scope? Scope { get; set; }

        public void SetContent(Node content) => AddChild(content);

        /// <inheritdoc/>
        protected override Size Arrange(LayoutChildren children, Constraints constraints)
        {
            Size size = constraints.Constrain(default);
            for (int i = 0; i < children.Count; i++)
            {
                Size child = children[i].Measure(constraints);
                children[i].Place(0, 0);
                size = constraints.Constrain(new Size(MathF.Max(size.Width, child.Width), MathF.Max(size.Height, child.Height)));
            }

            return size;
        }

        /// <inheritdoc/>
        protected override SemanticRole SemanticRoleHint => SemanticRole.ListBoxOption;

        /// <inheritdoc/>
        protected override void DescribeSemantics(SemanticsBuilder semantics) =>
            semantics.Selected(Index == owner._selected).PositionInSet(Index + 1, owner._count);
    }
}

/// <summary>The items of a flip view, whatever their type.</summary>
internal abstract class ItemSource
{
    /// <summary>The number of items.</summary>
    public abstract int Count { get; }

    /// <summary>Starts following the items: the flip view hears every change.</summary>
    public abstract void Start(FlipViewNode owner);

    /// <summary>Builds the node of an item.</summary>
    public abstract Node Build(int index);

    /// <summary>Whether the item at an index is the one that was there before the last change.</summary>
    public abstract bool IsUnchanged(int index);
}

/// <summary>Items from a tracked list, each shown by a template.</summary>
internal sealed class ItemSource<T>(Func<IReadOnlyList<T>> items, Func<T, Node> template) : ItemSource
{
    private List<T> _current = [];
    private List<T> _previous = [];

    /// <inheritdoc/>
    public override int Count => _current.Count;

    /// <inheritdoc/>
    public override void Start(FlipViewNode owner) =>
        Effect.Start(() =>
        {
            IReadOnlyList<T> list = items();
            (_previous, _current) = (_current, _previous);
            _current.Clear();
            for (int i = 0; i < list.Count; i++)
                _current.Add(list[i]); // Read through the list, so that a tracked list's changes are heard.
            Reactive.Untracked(() =>
            {
                owner.OnItemsChanged();
                return 0;
            });
        });

    /// <inheritdoc/>
    public override Node Build(int index) => template(_current[index]);

    /// <inheritdoc/>
    public override bool IsUnchanged(int index) =>
        index < _previous.Count && EqualityComparer<T>.Default.Equals(_previous[index], _current[index]);
}
