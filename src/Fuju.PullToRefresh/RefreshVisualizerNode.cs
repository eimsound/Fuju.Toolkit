namespace Fuju.PullToRefresh;

/// <summary>
/// The indicator of a pull to refresh, WinUI's <c>RefreshVisualizer</c>: a band of the indicator's extent across the
/// content, coming in with the pull, with the refresh arrow in its middle, turned, scaled and faded as its owner's state
/// says.
/// </summary>
internal sealed class RefreshVisualizerNode : Node
{
    private readonly PullToRefreshNode _owner;

    public RefreshVisualizerNode(PullToRefreshNode owner)
    {
        _owner = owner;
        this.AccessibilityHidden(); // What it shows, the owner reports (its busy state).
    }

    protected override Size MeasureContent(LayoutPass pass, in Constraints constraints, in Edges padding) =>
        constraints.Constrain(default);

    protected override void PaintContent(PaintContext context)
    {
        if (_owner.Shift <= 0)
            return; // Out of sight.

        // Source: RefreshVisualizer.cpp:61-63 and 229-231, the default content: Symbol.Refresh, whose Fluent counterpart
        // in Fuju's icons is ArrowClockwise.
        VectorPath icon = FluentIcons.ArrowClockwise20Regular;
        Theme theme = context.Theme;
        float glyph = theme.Get(PullToRefreshTokens.GlyphSize);
        Size size = Bounds.Size;
        TimeSpan now = WindowHost?.Clock.Now ?? default;

        // The box's centre, moved towards the content by the parallax.
        float parallax = _owner.IndicatorParallax;
        bool near = _owner.FromNearSide;
        float along = near ? parallax : -parallax;
        Point centre = _owner.Vertical
            ? new Point(size.Width / 2, (size.Height / 2) + along)
            : new Point((size.Width / 2) + along, size.Height / 2);

        float angle = _owner.StartingAngle + _owner.IndicatorTurn(now);
        float scale = _owner.IndicatorScale(now);
        Color color = theme.Get(PullToRefreshTokens.Foreground);
        color = color.WithAlpha(color.A * _owner.IndicatorOpacity);

        AffineTransform transform = AffineTransform.CreateRotation(angle, centre).Then(AffineTransform.CreateScale(scale, centre));
        PaintContext.TransformState saved = context.PushTransform(transform);
        Rect box = icon.ViewBox;
        float unit = glyph / MathF.Max(box.Width, box.Height);
        Point origin = new(centre.X - (glyph / 2) - (box.X * unit), centre.Y - (glyph / 2) - (box.Y * unit));
        context.FillPath(icon, origin, unit, color);
        context.PopTransform(saved);
    }
}
