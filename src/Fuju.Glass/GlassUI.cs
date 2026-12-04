namespace Fuju.Glass;

/// <summary>
/// Fluent builders and modifiers for <see cref="GlassSurfaceNode"/> and <see cref="GlassContainerNode"/>:
/// <c>using static Fuju.Glass.GlassUI;</c>.
/// </summary>
public static class GlassUI
{
    /// <summary>Creates a glass surface node wrapping optional child nodes.</summary>
    /// <param name="children">Child nodes rendered sharp above the glass.</param>
    public static GlassSurfaceNode GlassSurface(params ReadOnlySpan<Node> children) => new(children);

    /// <summary>Creates a liquid glass merge container wrapping child nodes.</summary>
    /// <param name="children">Child nodes (up to 8 visible <see cref="GlassSurfaceNode"/> items blend cleanly).</param>
    public static GlassContainerNode GlassContainer(params ReadOnlySpan<Node> children) => new(children);

    /// <summary>Sets the optical material of a <see cref="GlassSurfaceNode"/>.</summary>
    public static GlassSurfaceNode Material(this GlassSurfaceNode node, GlassMaterial material)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.Material = material;
        return node;
    }

    /// <summary>Binds a reactive material selector to a <see cref="GlassSurfaceNode"/>.</summary>
    public static GlassSurfaceNode Material(this GlassSurfaceNode node, Func<GlassMaterial> material)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(material);
        Effect.Start(() => node.Material = material());
        return node;
    }

    /// <summary>Enables or disables pointer caustic highlights and spring elasticity on a <see cref="GlassSurfaceNode"/>.</summary>
    public static GlassSurfaceNode Interactive(this GlassSurfaceNode node, bool interactive = true)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.Material = node.Material.WithInteractive(interactive);
        return node;
    }

    /// <summary>Binds interactive elasticity to a tracked predicate on a <see cref="GlassSurfaceNode"/>.</summary>
    public static GlassSurfaceNode Interactive(this GlassSurfaceNode node, Func<bool> interactive)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(interactive);
        Effect.Start(() => node.Material = node.Material.WithInteractive(interactive()));
        return node;
    }

    /// <summary>Sets default child alignment on both axes inside a <see cref="GlassSurfaceNode"/>.</summary>
    public static GlassSurfaceNode ItemAlignment(this GlassSurfaceNode node, Align alignment)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.ItemAlignment = alignment;
        return node;
    }

    /// <summary>Sets the unified optical material of a <see cref="GlassContainerNode"/>.</summary>
    public static GlassContainerNode Material(this GlassContainerNode node, GlassMaterial material)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.Material = material;
        return node;
    }

    /// <summary>Binds a reactive material selector to a <see cref="GlassContainerNode"/>.</summary>
    public static GlassContainerNode Material(this GlassContainerNode node, Func<GlassMaterial> material)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(material);
        Effect.Start(() => node.Material = material());
        return node;
    }

    /// <summary>Sets the smooth-min liquid merge radius in logical pixels on a <see cref="GlassContainerNode"/>.</summary>
    public static GlassContainerNode MergeRadius(this GlassContainerNode node, float radius)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.MergeRadius = radius;
        return node;
    }

    /// <summary>Binds the smooth-min liquid merge radius to a tracked function on a <see cref="GlassContainerNode"/>.</summary>
    public static GlassContainerNode MergeRadius(this GlassContainerNode node, Func<float> radius)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(radius);
        Effect.Start(() => node.MergeRadius = radius());
        return node;
    }

    /// <summary>Sets spacing between adjacent children of a <see cref="GlassContainerNode"/> in logical pixels.</summary>
    public static GlassContainerNode Gap(this GlassContainerNode node, float gap)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.Gap = gap;
        return node;
    }

    /// <summary>Sets layout flow orientation on a <see cref="GlassContainerNode"/>.</summary>
    public static GlassContainerNode Orientation(this GlassContainerNode node, Orientation orientation)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.Orientation = orientation;
        return node;
    }

    /// <summary>Sets cross-axis child alignment on a <see cref="GlassContainerNode"/>.</summary>
    public static GlassContainerNode CrossAlignment(this GlassContainerNode node, Align alignment)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.CrossAlignment = alignment;
        return node;
    }

    /// <summary>Creates an elastic glass capsule navigation bar wrapping explicit item nodes.</summary>
    /// <param name="selectedIndex">Tracked selector returning the active item index.</param>
    /// <param name="select">Callback invoked when the user clicks, drags, or keyboard-selects an item.</param>
    /// <param name="items">Item nodes laid out horizontally inside the track.</param>
    public static GlassSegmentBarNode GlassSegmentBar(Func<int> selectedIndex, Action<int> select, params ReadOnlySpan<Node> items) =>
        new(selectedIndex, select, items);

    /// <summary>Creates an elastic glass capsule navigation bar from text labels.</summary>
    /// <param name="selectedIndex">Tracked selector returning the active item index.</param>
    /// <param name="select">Callback invoked when the user clicks, drags, or keyboard-selects an item.</param>
    /// <param name="labels">Item display labels.</param>
    public static GlassSegmentBarNode GlassSegmentBar(Func<int> selectedIndex, Action<int> select, params string[] labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        var items = new Node[labels.Length];
        for (int i = 0; i < labels.Length; i++)
        {
            string label = labels[i] ?? throw new ArgumentNullException(nameof(labels));
            items[i] = UI.Text(label).MaxLines(1).Padding(16, 9);
        }
        return new GlassSegmentBarNode(selectedIndex, select, items);
    }

    /// <summary>Creates an uncontrolled elastic glass capsule navigation bar from text labels starting at index <c>0</c>.</summary>
    /// <param name="labels">Item display labels.</param>
    public static GlassSegmentBarNode GlassSegmentBar(params string[] labels)
    {
        ArgumentNullException.ThrowIfNull(labels);
        var selected = new Signal<int>(0);
        return GlassSegmentBar(() => selected.Value, i => selected.Value = i, labels);
    }

    /// <summary>Creates an uncontrolled elastic glass capsule navigation bar wrapping explicit item nodes starting at index <c>0</c>.</summary>
    /// <param name="items">Item nodes laid out horizontally inside the track.</param>
    public static GlassSegmentBarNode GlassSegmentBar(params ReadOnlySpan<Node> items)
    {
        var selected = new Signal<int>(0);
        return new GlassSegmentBarNode(() => selected.Value, i => selected.Value = i, items);
    }

    /// <summary>Sets the optical material of the base track on a <see cref="GlassSegmentBarNode"/>.</summary>
    public static GlassSegmentBarNode TrackMaterial(this GlassSegmentBarNode node, GlassMaterial material)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.TrackMaterial = material;
        return node;
    }

    /// <summary>Binds a reactive optical material selector to the base track of a <see cref="GlassSegmentBarNode"/>.</summary>
    public static GlassSegmentBarNode TrackMaterial(this GlassSegmentBarNode node, Func<GlassMaterial> material)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(material);
        Effect.Start(() => node.TrackMaterial = material());
        return node;
    }

    /// <summary>Sets the optical material of the sliding selection capsule on a <see cref="GlassSegmentBarNode"/>.</summary>
    public static GlassSegmentBarNode CapsuleMaterial(this GlassSegmentBarNode node, GlassMaterial material)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.CapsuleMaterial = material;
        return node;
    }

    /// <summary>Binds a reactive optical material selector to the sliding selection capsule of a <see cref="GlassSegmentBarNode"/>.</summary>
    public static GlassSegmentBarNode CapsuleMaterial(this GlassSegmentBarNode node, Func<GlassMaterial> material)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(material);
        Effect.Start(() => node.CapsuleMaterial = material());
        return node;
    }

    /// <summary>Sets the damped spring controlling translational sliding and overshoot jiggle on a <see cref="GlassSegmentBarNode"/>.</summary>
    public static GlassSegmentBarNode MotionSpring(this GlassSegmentBarNode node, Spring spring)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.MotionSpring = spring;
        return node;
    }

    /// <summary>Sets spacing between adjacent slots in a <see cref="GlassSegmentBarNode"/> in logical pixels.</summary>
    public static GlassSegmentBarNode Gap(this GlassSegmentBarNode node, float gap)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.Gap = gap;
        return node;
    }

    /// <summary>Sets whether all slots in a <see cref="GlassSegmentBarNode"/> share equal widths.</summary>
    public static GlassSegmentBarNode EqualItemWidths(this GlassSegmentBarNode node, bool equal = true)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.EqualItemWidths = equal;
        return node;
    }

    /// <summary>Sets the boundary rubber-band resistance stiffness on a <see cref="GlassSegmentBarNode"/>.</summary>
    public static GlassSegmentBarNode RubberBandResistance(this GlassSegmentBarNode node, float resistance)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.RubberBandResistance = resistance;
        return node;
    }

    /// <summary>Overrides the glass rendering style mode for a subtree rooted at <paramref name="node"/>.</summary>
    public static TNode GlassStyle<TNode>(this TNode node, GlassStyleMode style)
        where TNode : Node
    {
        ArgumentNullException.ThrowIfNull(node);
        Glass.GlassAppearance.NodeOverrides.TryGetValue(node, out GlassAppearanceOverride? current);
        GlassAppearanceOverride updated = current is not null
            ? current.WithStyle(style)
            : GlassAppearanceOverride.FromStyle(style);
        Glass.GlassAppearance.NodeOverrides.AddOrUpdate(node, updated);
        return node.Provide(Glass.GlassAppearance.StyleModeKey, (int)style);
    }

    /// <summary>
    /// Overrides the continuous Regular tint amount in <c>[0, 1]</c> (matching macOS <c>NSGlassTintAmount</c>)
    /// for a subtree rooted at <paramref name="node"/>.
    /// </summary>
    public static TNode GlassTintAmount<TNode>(this TNode node, float tintAmount)
        where TNode : Node
    {
        ArgumentNullException.ThrowIfNull(node);
        float clamped = Glass.GlassAppearance.ClampTintAmount(tintAmount);
        Glass.GlassAppearance.NodeOverrides.TryGetValue(node, out GlassAppearanceOverride? current);
        GlassAppearanceOverride updated = current is not null
            ? current.WithTintAmount(clamped)
            : GlassAppearanceOverride.FromTintAmount(clamped);
        Glass.GlassAppearance.NodeOverrides.AddOrUpdate(node, updated);
        return node.Provide(Glass.GlassAppearance.TintAmountKey, clamped);
    }

    /// <summary>
    /// Binds a tracked continuous Regular tint amount in <c>[0, 1]</c> to a subtree rooted at
    /// <paramref name="node"/>. Must be attached before the node is mounted.
    /// </summary>
    public static TNode GlassTintAmount<TNode>(this TNode node, Func<float> tintAmount)
        where TNode : Node
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(tintAmount);
        return node.Provide(
            Glass.GlassAppearance.TintAmountKey,
            () => (float?)Glass.GlassAppearance.ClampTintAmount(tintAmount()));
    }

    /// <summary>
    /// Binds an optional tracked continuous Regular tint amount in <c>[0, 1]</c> to a subtree rooted at
    /// <paramref name="node"/>. Must be attached before the node is mounted.
    /// </summary>
    public static TNode GlassTintAmount<TNode>(this TNode node, Func<float?> tintAmount)
        where TNode : Node
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(tintAmount);
        return node.Provide(
            Glass.GlassAppearance.TintAmountKey,
            () => tintAmount() is { } t ? Glass.GlassAppearance.ClampTintAmount(t) : null);
    }

    /// <summary>Overrides the reduced-transparency fallback setting for a subtree rooted at <paramref name="node"/>.</summary>
    public static TNode GlassReducesTransparency<TNode>(this TNode node, bool reducesTransparency)
        where TNode : Node
    {
        ArgumentNullException.ThrowIfNull(node);
        Glass.GlassAppearance.NodeOverrides.TryGetValue(node, out GlassAppearanceOverride? current);
        GlassAppearanceOverride updated = current is not null
            ? current.WithReducesTransparency(reducesTransparency)
            : GlassAppearanceOverride.FromReducesTransparency(reducesTransparency);
        Glass.GlassAppearance.NodeOverrides.AddOrUpdate(node, updated);
        return node.Provide(Glass.GlassAppearance.ReducesTransparencyKey, reducesTransparency);
    }

    /// <summary>
    /// Binds a tracked reduced-transparency fallback override to a subtree rooted at <paramref name="node"/>.
    /// Must be attached before the node is mounted.
    /// </summary>
    public static TNode GlassReducesTransparency<TNode>(this TNode node, Func<bool> reducesTransparency)
        where TNode : Node
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(reducesTransparency);
        return node.Provide(Glass.GlassAppearance.ReducesTransparencyKey, () => (bool?)reducesTransparency());
    }

    /// <summary>
    /// Binds an optional tracked reduced-transparency fallback override to a subtree rooted at
    /// <paramref name="node"/>. Must be attached before the node is mounted.
    /// </summary>
    public static TNode GlassReducesTransparency<TNode>(this TNode node, Func<bool?> reducesTransparency)
        where TNode : Node
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(reducesTransparency);
        return node.Provide(Glass.GlassAppearance.ReducesTransparencyKey, reducesTransparency);
    }

    /// <summary>Applies a combined <see cref="GlassAppearanceOverride"/> to a subtree rooted at <paramref name="node"/>.</summary>
    public static TNode GlassAppearance<TNode>(this TNode node, GlassAppearanceOverride appearance)
        where TNode : Node
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(appearance);
        Glass.GlassAppearance.NodeOverrides.TryGetValue(node, out GlassAppearanceOverride? previous);
        Glass.GlassAppearance.NodeOverrides.AddOrUpdate(node, appearance);

        if (appearance.HasStyleOverride)
            node.Provide(Glass.GlassAppearance.StyleModeKey, (int)appearance.Style);
        else if (previous is { HasStyleOverride: true })
            node.Provide(Glass.GlassAppearance.StyleModeKey, -1);

        if (appearance.TintAmount is { } tint)
            node.Provide(Glass.GlassAppearance.TintAmountKey, Glass.GlassAppearance.ClampTintAmount(tint));
        else if (previous?.TintAmount is not null)
            node.Provide(Glass.GlassAppearance.TintAmountKey, (float?)null);

        if (appearance.ReducesTransparency is { } reduces)
            node.Provide(Glass.GlassAppearance.ReducesTransparencyKey, reduces);
        else if (previous?.ReducesTransparency is not null)
            node.Provide(Glass.GlassAppearance.ReducesTransparencyKey, (bool?)null);

        return node;
    }
}
