namespace Fuju.FlipView;

/// <summary>The flip view: <c>using static Fuju.FlipView.FlipViewUI;</c>.</summary>
public static class FlipViewUI
{
    /// <summary>
    /// A flip view: WinUI's <c>FlipView</c>, one item at a time from a tracked list, bound to the index of the item shown:
    /// <c>FlipView(() =&gt; Photos, () =&gt; Index, i =&gt; Index = i, photo =&gt; Image(photo.Path))</c>.
    /// </summary>
    /// <param name="items">Reads the items; tracked, and each item is read, so a <see cref="StateList{T}"/> changed in place is followed. An item that is still at its index keeps its node.</param>
    /// <param name="selectedIndex">Reads the index of the item shown; tracked. It is kept within the items: past the end shows the last one, a negative index the first.</param>
    /// <param name="setSelectedIndex">Writes the index the user flipped to. The flip view shows whatever the index then reads, so an application may refuse a flip by keeping its index.</param>
    /// <param name="template">Builds the node of an item, which fills the flip view. It runs for the item shown and its neighbours, each in a scope of its own, disposed when the item is dropped.</param>
    /// <param name="orientation">The axis the items are laid out along: <see cref="Orientation.Horizontal"/> (the default) or <see cref="Orientation.Vertical"/>.</param>
    /// <remarks>
    /// <para>
    /// It fills the space it is given (give it a size, or <c>.Grow()</c>); along an axis left unbounded it takes the size
    /// of the item shown. The background is <c>SolidBackgroundFillColorBase</c>, corners of <c>ControlCornerRadius</c>, and
    /// the items are clipped to it.
    /// </para>
    /// <para>
    /// While a mouse or pen moves over it, previous and next buttons show at its edges (16 by 38, or 38 by 16 when
    /// vertical), where there is an item to flip to, and hide 3 seconds after it last moved, or at once when a finger
    /// touches it; keyboard focus shows them too. A flip to the next or previous item slides over Fluent's point-to-point
    /// motion (250 ms); a jump further shows the item at once.
    /// </para>
    /// <para>
    /// The keyboard: the arrow keys and <c>Page Up</c> and <c>Page Down</c> flip to the previous or next item (left and
    /// right mirrored in right-to-left layout), <c>Home</c> and <c>End</c> to the first and last. The wheel flips once a
    /// notch, a trackpad's flick once. Dragging with the pointer or a finger, or swiping a trackpad, moves the items with
    /// it, as far as the neighbours, and settles on the nearest item when it ends, or on the next one along a flick.
    /// </para>
    /// <para>
    /// Accessibility: a list box described as "flip view" (<see cref="FlipViewStrings"/>) whose one option is the item
    /// shown, with its position among the items; the buttons are "Previous" and "Next" (<see cref="ControlStrings"/>).
    /// Name it with <c>.AccessibleName(...)</c>.
    /// </para>
    /// </remarks>
    public static FlipViewNode FlipView<T>(Func<IReadOnlyList<T>> items, Func<int> selectedIndex, Action<int> setSelectedIndex,
        Func<T, Node> template, Orientation orientation = Orientation.Horizontal)
    {
        ArgumentNullException.ThrowIfNull(items);
        ArgumentNullException.ThrowIfNull(selectedIndex);
        ArgumentNullException.ThrowIfNull(setSelectedIndex);
        ArgumentNullException.ThrowIfNull(template);
        return new FlipViewNode(new ItemSource<T>(items, template), selectedIndex, setSelectedIndex, orientation);
    }

    /// <summary>A flip view over items that do not change: <c>FlipView(Pages, () =&gt; Page, p =&gt; Page = p, page =&gt; Text(page))</c>.</summary>
    /// <param name="items">The items.</param>
    /// <param name="selectedIndex">Reads the index of the item shown; tracked.</param>
    /// <param name="setSelectedIndex">Writes the index the user flipped to.</param>
    /// <param name="template">Builds the node of an item.</param>
    /// <param name="orientation">The axis the items are laid out along.</param>
    /// <remarks><inheritdoc cref="FlipView{T}(Func{IReadOnlyList{T}}, Func{int}, Action{int}, Func{T, Node}, Orientation)" path="/remarks"/></remarks>
    public static FlipViewNode FlipView<T>(IReadOnlyList<T> items, Func<int> selectedIndex, Action<int> setSelectedIndex,
        Func<T, Node> template, Orientation orientation = Orientation.Horizontal)
    {
        ArgumentNullException.ThrowIfNull(items);
        return FlipView(() => items, selectedIndex, setSelectedIndex, template, orientation);
    }
}
