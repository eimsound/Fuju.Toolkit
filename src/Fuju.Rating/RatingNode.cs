using Fuju.Accessibility;
using Fuju.Fluent;
using Fuju.Input;
using Fuju.Platform;

namespace Fuju.Rating;

/// <summary>
/// The rating made by <see cref="RatingUI.Rating(Func{double?}, Action{double?}, int)"/>: a row of stars that shows a rating, or a placeholder while none is
/// set, and sets it from the pointer and the keyboard. It draws its stars itself; the caption beside them is a text
/// child.
/// </summary>
public sealed class RatingNode : Layout
{
    private const float StarSize = 16;
    private const float ItemSpacing = 8;
    private const float CaptionSpacing = 12;
    private const float Height = 32;

    private static Style? s_style;

    private readonly Func<double?> _value;
    private readonly Action<double?> _setValue;
    private readonly int _maxRating;
    private TextNode? _caption;
    private double? _placeholder;
    private bool _clearEnabled = true;
    private bool _readOnly;
    private int _initialSetValue = 1;

    private float _pointerX = float.NaN; // Over the stars, from their start edge; NaN while the pointer is elsewhere.
    private bool _pressed;
    private bool _dragging;
    private bool _dragEnded;

    internal RatingNode(Func<double?> value, Action<double?> setValue, int maxRating)
    {
        _value = value;
        _setValue = setValue;
        _maxRating = Math.Max(1, maxRating);
        this.Style(s_style ??= Freeze(new Style().FocusVisible(static s => s.FocusVisual())))
            .Focusable()
            .Draggable(OnDrag, axis: Orientation.Horizontal) // A finger moving vertically scrolls the page (Drag.cs: axis).
            .OnPointerMoved(OnPointerMoved)
            .OnPointerPressed(OnPointerPressed)
            .OnPointerReleased(OnPointerReleased)
            .OnControlKeyDown(OnKey);
        Binding<double?>.Start(this, value, static (node, _) => ((RatingNode)node).OnShownValueChanged());
        HoverProbe probe = new(this);
        AttachFragment(probe);
        probe.InteractionStateFrom(this);
    }

    /// <summary>How many stars the rating has: the largest rating it can be set to.</summary>
    public int MaxRating => _maxRating;

    /// <summary>
    /// The rating shown while none is set (WinUI's <c>PlaceholderValue</c>), such as an average of other people's ratings,
    /// in its own colour; <see langword="null"/>, the default, for none.
    /// </summary>
    public double? PlaceholderValue
    {
        get => _placeholder;
        set
        {
            if (_placeholder == value)
                return;
            _placeholder = value;
            OnShownValueChanged();
        }
    }

    /// <summary>
    /// Whether choosing the rating that is set again clears it, as does dragging off the start of the stars and pressing
    /// <c>Home</c>. On by default; when off, the rating goes no lower than one star once it is set.
    /// </summary>
    public bool IsClearEnabled
    {
        get => _clearEnabled;
        set => _clearEnabled = value;
    }

    /// <summary>Whether the rating is only shown: the pointer and the keyboard do not change it.</summary>
    public bool IsReadOnly
    {
        get => _readOnly;
        set
        {
            if (_readOnly == value)
                return;
            _readOnly = value;
            _pointerX = float.NaN;
            InvalidatePaint();
            InvalidateSemantics();
        }
    }

    /// <summary>The rating the keyboard sets first when none is set (WinUI's <c>InitialSetValue</c>); 1 by default.</summary>
    public int InitialSetValue
    {
        get => _initialSetValue;
        set => _initialSetValue = Math.Clamp(value, 1, _maxRating);
    }

    /// <summary>The text beside the stars, such as the number of ratings; empty for none.</summary>
    public string Caption
    {
        get => _caption?.Content ?? "";
        set
        {
            if (Caption == value)
                return;
            if (_caption is null)
            {
                _caption = UI.Text(value)
                    .TextStyle(FluentTextStyles.Caption)
                    .Foreground(RatingTokens.CaptionForeground)
                    .AccessibilityHidden();
                AddChild(_caption);
            }
            else
            {
                _caption.Content = value;
            }

            _caption.IsVisible = value.Length > 0;
            InvalidateLayout();
        }
    }

    /// <summary>The rating that is set, coerced as WinUI's is: none, or from 1 to <see cref="MaxRating"/>.</summary>
    private double? Current => Coerce(Reactive.Untracked(_value));

    private double? Coerce(double? value) =>
        value is not { } v || double.IsNaN(v) || v < 0 ? null : Math.Min(Math.Max(v, 1), _maxRating);

    private float StarsWidth => (_maxRating * StarSize) + ((_maxRating - 1) * ItemSpacing);

    private bool IsPointerOver => !float.IsNaN(_pointerX) && !_readOnly;

    private void OnShownValueChanged()
    {
        if (!IsMounted)
            return;
        InvalidatePaint();
        InvalidateSemantics();
    }

    private static Style Freeze(Style style)
    {
        style.Freeze();
        return style;
    }

    // ---- Layout and painting ----

    /// <inheritdoc/>
    protected override Size Arrange(LayoutChildren children, Constraints constraints)
    {
        float width = StarsWidth;
        for (int i = 0; i < children.Count; i++)
        {
            LayoutChild child = children[i];
            if (!child.Node.IsVisible)
                continue;
            Size size = child.Measure(Constraints.Loose(new Size(float.PositiveInfinity, Height)));
            child.Place(width + CaptionSpacing, (Height - size.Height) / 2);
            width += CaptionSpacing + size.Width;
        }

        return constraints.Constrain(new Size(width, Height));
    }

    /// <inheritdoc/>
    protected override void PaintContent(PaintContext context)
    {
        Theme theme = context.Theme;
        bool disabled = context.IsDisabled;
        double? current = Current;
        double shown;
        ColorToken fill;
        if (IsPointerOver)
        {
            shown = Math.Clamp(Math.Ceiling(_pointerX / StarsWidth * _maxRating), 0, _maxRating);
            fill = current is null ? RatingTokens.PointerOverUnsetForeground : RatingTokens.PointerOverSelectedForeground;
        }
        else if (current is { } c)
        {
            shown = c;
            fill = RatingTokens.SelectedForeground;
        }
        else if (Coerce(_placeholder) is { } p)
        {
            shown = p;
            fill = RatingTokens.PlaceholderForeground;
        }
        else
        {
            shown = 0;
            fill = RatingTokens.SelectedForeground;
        }

        Color outline = theme.Get(disabled ? RatingTokens.DisabledForeground : RatingTokens.UnselectedForeground);
        Color filled = theme.Get(disabled ? RatingTokens.DisabledForeground : fill);
        VectorPath outlinePath = FluentIcons.Star16Regular;
        VectorPath filledPath = FluentIcons.Star16Filled;
        float top = (Height - StarSize) / 2;
        bool rtl = IsRightToLeft;
        for (int i = 0; i < _maxRating; i++)
        {
            float x = i * (StarSize + ItemSpacing);
            if (rtl)
                x = Bounds.Width - x - StarSize; // The stars start at the right edge; the caption follows them leftwards.
            Point origin = new(x, top);
            context.FillPath(outlinePath, origin, 1, outline, snap: true);

            double part = Math.Clamp(shown - i, 0, 1);
            if (part <= 0)
                continue;
            if (part >= 1)
            {
                context.FillPath(filledPath, origin, 1, filled, snap: true);
                continue;
            }

            // A fraction of a star: its start side, as WinUI clips it.
            float width = (float)(StarSize * part);
            float clipX = rtl ? x + StarSize - width : x;
            if (context.PushClip(new Rect(clipX, top, width, StarSize), default))
            {
                context.FillPath(filledPath, origin, 1, filled, snap: true);
                context.PopClip();
            }
        }
    }

    // ---- Pointer ----

    /// <summary>The pointer's distance from the stars' start edge, which is the node's.</summary>
    private float FromStart(float x) => IsRightToLeft ? Bounds.Width - x : x;

    private void OnPointerMoved(PointerEventArgs e)
    {
        if (_readOnly || _dragging)
            return;
        float along = FromStart(e.Position.X);
        float over = along >= 0 && along <= StarsWidth ? along : float.NaN;
        if (!SameHover(over, _pointerX))
        {
            _pointerX = over;
            InvalidatePaint();
        }
    }

    private void OnPointerPressed(PointerEventArgs e)
    {
        if (_readOnly || e.Button != PointerButton.Primary)
            return;
        _pressed = true;
        _dragEnded = false;
    }

    private void OnPointerReleased(PointerEventArgs e)
    {
        if (_readOnly || e.Button != PointerButton.Primary || !_pressed)
            return;
        _pressed = false;
        if (_dragging || _dragEnded)
            return; // The drag sets the rating where it ends.
        SetFromPointer(FromStart(e.Position.X));
    }

    private void OnDrag(DragEventArgs e)
    {
        if (_readOnly)
            return;
        switch (e.Phase)
        {
            case DragPhase.Started:
                _dragging = true;
                Track(e.Position.X);
                break;
            case DragPhase.Moved:
                Track(e.Position.X);
                break;
            default:
                _dragging = false;
                _dragEnded = true;
                _pressed = false;
                if (e.Phase == DragPhase.Ended)
                    SetFromPointer(FromStart(e.Position.X)); // Off the start edge, this clears the rating.
                _pointerX = float.NaN;
                InvalidatePaint();
                break;
        }

        void Track(float x)
        {
            // While dragging the preview follows the pointer anywhere, so that the stars empty as it leaves the start edge.
            _pointerX = Math.Clamp(FromStart(x), 0, StarsWidth);
            InvalidatePaint();
        }
    }

    /// <summary>The pointer left the stars: the preview ends.</summary>
    private void OnInteractionChanged()
    {
        if (!_dragging && GetInteraction() is not { IsHovered: true } && !float.IsNaN(_pointerX))
        {
            _pointerX = float.NaN;
            InvalidatePaint();
        }
    }

    /// <summary>Hears the rating's hover, press and focus change, as a node following its state does.</summary>
    private sealed class HoverProbe : Node
    {
        private readonly RatingNode _owner;

        public HoverProbe(RatingNode owner)
        {
            _owner = owner;
            MarkAsFragment();
        }

        /// <inheritdoc/>
        protected override Size MeasureContent(LayoutPass pass, in Constraints constraints, in Edges padding) => default;

        /// <inheritdoc/>
        protected override void OnStateSourceChanged() => _owner.OnInteractionChanged();
    }

    private static bool SameHover(float a, float b) => float.IsNaN(a) ? float.IsNaN(b) : a == b;

    private void SetFromPointer(float along) => SetRatingTo(Math.Ceiling(along / StarsWidth * _maxRating), fromPointer: true);

    // ---- Keyboard ----

    private void OnKey(KeyEventArgs e)
    {
        if (_readOnly || (e.Modifiers & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta | KeyModifiers.Shift)) != 0)
            return;
        bool rtl = IsRightToLeft;
        switch (e.Key.Named)
        {
            case NamedKey.ArrowRight:
                ChangeRatingBy(rtl ? -1 : 1);
                break;
            case NamedKey.ArrowLeft:
                ChangeRatingBy(rtl ? 1 : -1);
                break;
            case NamedKey.ArrowUp:
                ChangeRatingBy(1);
                break;
            case NamedKey.ArrowDown:
                ChangeRatingBy(-1);
                break;
            case NamedKey.Home:
                SetRatingTo(0, fromPointer: false);
                break;
            case NamedKey.End:
                SetRatingTo(_maxRating, fromPointer: false);
                break;
            default:
                return;
        }

        e.Handled = true;
    }

    /// <summary>Moves the rating by whole stars, as WinUI's keyboard does: a fraction set from code is dropped first.</summary>
    private void ChangeRatingBy(int change)
    {
        double next;
        if (Current is { } current)
        {
            double whole = Math.Floor(current);
            next = whole != current ? (change < 0 ? whole : whole + change) : current + change;
        }
        else
        {
            next = _initialSetValue;
        }

        SetRatingTo(next, fromPointer: false);
    }

    /// <summary>
    /// Sets the rating as WinUI's <c>SetRatingTo</c> does: zero clears it if clearing is on, and choosing the rating that is
    /// set clears it too, except that the keyboard pushing against the top leaves the full rating.
    /// </summary>
    private void SetRatingTo(double rating, bool fromPointer)
    {
        rating = Math.Clamp(rating, 0, _maxRating);
        double? old = Current;
        if (old is null && rating == 0)
            return;

        double? next;
        if (!_clearEnabled && rating <= 0)
            next = 1;
        else if (old == rating && _clearEnabled && (rating != _maxRating || fromPointer))
            next = null;
        else if (rating > 0)
            next = rating;
        else
            next = null;

        if (next != old)
            _setValue(next);
    }

    // ---- Accessibility ----

    /// <inheritdoc/>
    protected override SemanticRole SemanticRoleHint => SemanticRole.Slider;

    /// <inheritdoc/>
    protected override void DescribeSemantics(SemanticsBuilder semantics)
    {
        RatingStrings strings = RatingStrings.Current;
        UiLocale locale = UiLocale.Current;
        double? current = Current;
        semantics.RoleDescription(strings.RoleDescription)
            .Range(current ?? 0, 0, _maxRating, 1, 1)
            .Orientation(Orientation.Horizontal)
            .ReadOnly(_readOnly);
        if (current is { } c)
            semantics.Value(strings.FormatRating(c, _maxRating, locale));
        else if (Coerce(_placeholder) is { } p)
            semantics.Value(strings.FormatPlaceholder(p, _maxRating, locale));
        else
            semantics.Value(strings.Unset);
        if (!_readOnly)
            semantics.Actions(SemanticActions.Increment | SemanticActions.Decrement | SemanticActions.SetValue);
    }

    /// <inheritdoc/>
    protected override bool PerformSemanticAction(in SemanticActionRequest request)
    {
        if (_readOnly)
            return false;
        switch (request.Action)
        {
            case SemanticAction.Increment:
                ChangeRatingBy(1);
                return true;
            case SemanticAction.Decrement:
                ChangeRatingBy(-1);
                return true;
            case SemanticAction.SetValue when !double.IsNaN(request.Number):
                _setValue(Coerce(request.Number));
                return true;
            default:
                return base.PerformSemanticAction(request);
        }
    }
}
