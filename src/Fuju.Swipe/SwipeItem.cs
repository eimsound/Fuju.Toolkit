namespace Fuju.Swipe;

/// <summary>
/// How the items of one side behave (WinUI's <c>SwipeMode</c>): revealed to be chosen, or one item run by the swipe itself.
/// </summary>
public enum SwipeMode : byte
{
    /// <summary>
    /// Swiping reveals the items, which stay open once swiped far enough; tapping one runs it. The default.
    /// </summary>
    Reveal,

    /// <summary>
    /// Swiping past the threshold and releasing runs the one item; the strip turns the accent colour once past it.
    /// </summary>
    Execute,
}

/// <summary>What the swipe does after an item runs (WinUI's <c>SwipeBehaviorOnInvoked</c>).</summary>
public enum SwipeBehaviorOnInvoked : byte
{
    /// <summary>Closes, as <see cref="Close"/> does. The default.</summary>
    /// <remarks>
    /// Source: SwipeItem.cpp:41-45, <c>InvokeSwipe</c> closes for <c>Auto</c> and <c>Close</c> alike in either mode. (The
    /// Windows documentation says an Execute item stays open on <c>Auto</c>; the control's code closes it.)
    /// </remarks>
    Auto,

    /// <summary>Closes the swipe after the item runs.</summary>
    Close,

    /// <summary>
    /// Leaves the swipe open after the item runs. An Execute item that stays open takes no more swipes and is not closed
    /// by a press or a key elsewhere; the application closes it with <see cref="SwipeNode.Close"/>.
    /// </summary>
    RemainOpen,
}

/// <summary>
/// A command a swipe reveals or runs (WinUI's <c>SwipeItem</c>): a label, an icon, and what it does.
/// </summary>
public sealed class SwipeItem
{
    /// <summary>Creates an item.</summary>
    /// <param name="text">The label under the icon, also the name assistive technology offers the command under.</param>
    /// <param name="invoked">Runs the command: when the item is tapped, swiped past the threshold in Execute mode, or chosen by assistive technology.</param>
    public SwipeItem(string text, Action invoked)
    {
        ArgumentException.ThrowIfNullOrEmpty(text);
        ArgumentNullException.ThrowIfNull(invoked);
        Text = text;
        Invoked = invoked;
    }

    /// <summary>The label under the icon, and the name of the command for assistive technology.</summary>
    public string Text { get; }

    /// <summary>Runs the command.</summary>
    public Action Invoked { get; }

    /// <summary>The icon above the label, drawn 16 pixels high, such as one of <c>FluentIcons</c>; none by default.</summary>
    public VectorPath? Icon { get; init; }

    /// <summary>
    /// The item's background in place of the design's, such as a critical colour for a delete; an Execute item's strip
    /// keeps it past the threshold too. Give it a high-contrast role.
    /// </summary>
    public ColorToken? Background { get; init; }

    /// <summary>The colour of the item's icon and label in place of the design's.</summary>
    public ColorToken? Foreground { get; init; }

    /// <summary>What the swipe does after the item runs: closes (the default) or stays open.</summary>
    public SwipeBehaviorOnInvoked BehaviorOnInvoked { get; init; }
}

/// <summary>
/// The items of one side of a swipe and how they behave (WinUI's <c>SwipeItems</c>): <c>SwipeItems.Reveal(reply, pin)</c>,
/// <c>SwipeItems.Execute(delete)</c>.
/// </summary>
public sealed class SwipeItems
{
    private readonly SwipeItem[] _items;

    /// <summary>Creates the items of a side.</summary>
    /// <param name="mode">Reveal (any number of items) or Execute (exactly one).</param>
    /// <param name="items">The items, laid out in reading order (top to bottom for a vertical swipe), as WinUI's stack panel lays them.</param>
    /// <exception cref="ArgumentException">There are no items, or Execute mode has more than one.</exception>
    public SwipeItems(SwipeMode mode, params ReadOnlySpan<SwipeItem> items)
    {
        if (items.IsEmpty)
            throw new ArgumentException("A side of a swipe has at least one item.", nameof(items));

        // Source: SwipeItems.cpp:24-27, 78-81, 103-106: "Execute items should only have one item."
        if (mode == SwipeMode.Execute && items.Length > 1)
            throw new ArgumentException("Execute items should only have one item.", nameof(items));
        foreach (SwipeItem item in items)
            ArgumentNullException.ThrowIfNull(item, nameof(items));
        Mode = mode;
        _items = items.ToArray();
    }

    /// <summary>Items revealed by the swipe, chosen by a tap.</summary>
    public static SwipeItems Reveal(params ReadOnlySpan<SwipeItem> items) => new(SwipeMode.Reveal, items);

    /// <summary>One item run by swiping past the threshold.</summary>
    public static SwipeItems Execute(SwipeItem item) => new(SwipeMode.Execute, [item]);

    /// <summary>How the items behave.</summary>
    public SwipeMode Mode { get; }

    /// <summary>The items, in reading order (top to bottom for a vertical swipe).</summary>
    public IReadOnlyList<SwipeItem> Items => _items;

    internal int Count => _items.Length;

    internal SwipeItem this[int index] => _items[index];
}
