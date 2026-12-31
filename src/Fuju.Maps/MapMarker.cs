using Fuju.Accessibility;

namespace Fuju.Maps;

/// <summary>
/// A marker: a node of the application's placed on the map, centred on a geographic position, upright whatever the
/// bearing. Made by <see cref="MapsUI.Marker(LngLat, Node)"/> and added with <see cref="MapsUI.Markers"/>.
/// </summary>
/// <remarks>
/// A marker is in the Tab order (as maplibre-gl-js src/ui/marker.ts gives its element <c>tabindex="0"</c>); one that takes
/// the keyboard's focus out of view brings the map to it. Name it with <c>.AccessibleName(...)</c>; it is read as
/// "Map marker" (<see cref="MapStrings.Marker"/>) otherwise (maplibre-gl-js src/ui/default_locale.ts <c>Marker.Title</c>).
/// </remarks>
public sealed class MapMarker : Layout
{
    private LngLat _position;

    internal MapMarker(Node content)
    {
        AddChild(content);
        this.Focusable()
            .Role(SemanticRole.Group)
            .Semantics(static s => s.DefaultName(MapStrings.Current.Marker))
            .OnFocusChanged(OnFocusChanged);
    }

    /// <summary>Where the marker is.</summary>
    public LngLat Position
    {
        get => _position;
        set
        {
            if (_position == value)
                return;
            _position = value;
            Map?.InvalidateMarkers();
        }
    }

    internal MapNode? Map { get; set; }

    private void OnFocusChanged(bool focused)
    {
        if (focused && IsFocusVisible)
            Map?.Reveal(this);
    }

    /// <inheritdoc/>
    protected override Size Arrange(LayoutChildren children, Constraints constraints)
    {
        Size size = default;
        for (int i = 0; i < children.Count; i++)
        {
            LayoutChild child = children[i];
            Size s = child.Measure(constraints);
            child.Place(0, 0);
            size = new Size(MathF.Max(size.Width, s.Width), MathF.Max(size.Height, s.Height));
        }

        return size;
    }
}
