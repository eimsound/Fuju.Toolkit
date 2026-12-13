namespace Fuju.Swipe;

/// <summary>The swipe and its modifiers: <c>using static Fuju.Swipe.SwipeUI;</c>.</summary>
public static class SwipeUI
{
    /// <summary>
    /// A swipe: WinUI's <c>SwipeControl</c>, content that slides sideways (or up and down) to uncover commands:
    /// <c>Swipe(Row(...)).StartItems(SwipeItems.Reveal(reply, pin)).EndItems(SwipeItems.Execute(delete))</c>.
    /// </summary>
    /// <param name="content">What the swipe moves: a list item's row. It stays interactive; a press on it that moves along the swipe's axis swipes.</param>
    /// <remarks>
    /// <para>
    /// It takes all the width (and height) it is given, and its content's size along an axis left unbounded, at least 88
    /// by 40. A finger, a pen, the mouse or a precision touchpad's pan moves the content along the axis of its items, as far
    /// as the items of that side are long, uncovering them on <see cref="SwipeTokens.ItemBackground"/>. A finger across the
    /// axis pans the scroll view around instead.
    /// </para>
    /// <para>
    /// Released past the smaller of the items' length and 100 pixels, or flicked open, the swipe opens; otherwise it closes.
    /// Revealed items (<see cref="SwipeMode.Reveal"/>) stay open until one is tapped, the content is swiped back, another
    /// swipe is swiped, or a press outside, a key, or the window's size or state changing closes them. An Execute item
    /// (<see cref="SwipeMode.Execute"/>) colours its strip with the accent once past the threshold, and runs when released
    /// there. <see cref="SwipeItem.BehaviorOnInvoked"/> says whether the swipe closes after an item runs.
    /// </para>
    /// <para>
    /// Start and end items are mirrored in right-to-left layout: the start items are uncovered at the start edge. Each item
    /// is at least 68 pixels long, as tall as the swipe, its icon above a 12-pixel label. A swipe added to the tree again
    /// (a list's recycled row) starts closed.
    /// </para>
    /// <para>
    /// Accessibility: every item is an action assistive technology offers on the swipe, under its text, run as a tap would
    /// run it. The swipe is not a keyboard stop, as WinUI's is not; give the commands another way in too (a context menu).
    /// </para>
    /// </remarks>
    public static SwipeNode Swipe(Node content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return new SwipeNode(content);
    }

    /// <summary>The items uncovered at the start edge, by swiping towards the end (WinUI's <c>LeftItems</c>, mirrored in right-to-left layout).</summary>
    /// <exception cref="InvalidOperationException">The swipe has top or bottom items, or start items already.</exception>
    public static SwipeNode StartItems(this SwipeNode swipe, SwipeItems items) => Set(swipe, SwipeEdge.Start, items);

    /// <summary>The items uncovered at the end edge, by swiping towards the start (WinUI's <c>RightItems</c>, mirrored in right-to-left layout).</summary>
    /// <exception cref="InvalidOperationException">The swipe has top or bottom items, or end items already.</exception>
    public static SwipeNode EndItems(this SwipeNode swipe, SwipeItems items) => Set(swipe, SwipeEdge.End, items);

    /// <summary>The items uncovered at the top, by swiping down (WinUI's <c>TopItems</c>).</summary>
    /// <exception cref="InvalidOperationException">The swipe has start or end items, or top items already.</exception>
    public static SwipeNode TopItems(this SwipeNode swipe, SwipeItems items) => Set(swipe, SwipeEdge.Top, items);

    /// <summary>The items uncovered at the bottom, by swiping up (WinUI's <c>BottomItems</c>).</summary>
    /// <exception cref="InvalidOperationException">The swipe has start or end items, or bottom items already.</exception>
    public static SwipeNode BottomItems(this SwipeNode swipe, SwipeItems items) => Set(swipe, SwipeEdge.Bottom, items);

    private static SwipeNode Set(SwipeNode swipe, SwipeEdge edge, SwipeItems items)
    {
        ArgumentNullException.ThrowIfNull(swipe);
        ArgumentNullException.ThrowIfNull(items);
        swipe.SetItems(edge, items);
        return swipe;
    }
}
