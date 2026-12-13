using Fuju.Accessibility;
using Fuju.Graphics;
using Fuju.Platform;
using Fuju.Testing;
using Fuju.Theming;
using static Fuju.UI;

namespace Fuju.Swipe.Tests;

[TestClass]
[DoNotParallelize]
public sealed class SwipeTests
{
    private const float Width = 300;
    private const float Height = 60;
    private const float ItemMinWidth = 68; // WinUI's SwipeItemStyle MinWidth.

    private sealed class Log
    {
        public readonly List<string> Invoked = [];

        public SwipeItem Item(string text, SwipeBehaviorOnInvoked behaviour = SwipeBehaviorOnInvoked.Auto, ColorToken? background = null) =>
            new(text, () => Invoked.Add(text)) { Icon = FluentIcons.Delete16Regular, BehaviorOnInvoked = behaviour, Background = background };
    }

    private static UITest Mount(Func<SwipeNode, SwipeNode> configure, LayoutDirection direction = LayoutDirection.LeftToRight,
        Node? below = null)
    {
        return UITest.Mount(() => Column(
                configure(SwipeUI.Swipe(Row(Text("Message"), Button("Open", () => { }).TestId("inner")).Padding(8)).TestId("swipe")).Width(Width).Height(Height),
                below ?? Text("Elsewhere").TestId("elsewhere"))
            .Gap(20).Padding(20).Direction(direction),
            new Size(400, 300));
    }

    private static SwipeNode SwipeOf(UITest ui) => ui.FindByTestId<SwipeNode>("swipe");

    /// <summary>Drags the content with the mouse by a distance along x, without time passing between moves (no flick).</summary>
    private static void MouseDrag(UITest ui, float dx, float dy = 0, bool release = true)
    {
        Point start = UITest.CenterOf(SwipeOf(ui));
        start = new Point(start.X + 40, start.Y); // Beside the inner button.
        ui.Window.Move(start);
        ui.Window.Down(start);
        for (int i = 1; i <= 10; i++)
            ui.Window.Move(new Point(start.X + (dx * i / 10), start.Y + (dy * i / 10)));
        ui.RunUntilIdle();
        if (!release)
            return;
        ui.Window.Up(new Point(start.X + dx, start.Y + dy));
        ui.RunAnimations();
    }

    /// <summary>Where the content is, from the swipe's start edge.</summary>
    private static float ContentOffset(UITest ui)
    {
        SwipeNode swipe = SwipeOf(ui);
        Rect content = swipe.Content.BoundsInWindow;
        Rect frame = swipe.BoundsInWindow;
        return swipe.IsRightToLeft ? frame.Right - content.Right : content.X - frame.X;
    }

    private static TextNode ItemLabel(UITest ui, string text) => ui.FindByText(text);

    [TestMethod]
    public void RevealedItemsOpenPastTheThresholdAndCloseShortOfIt()
    {
        Log log = new();
        using UITest ui = Mount(s => s.StartItems(SwipeItems.Reveal(log.Item("Reply"), log.Item("Pin"))));

        MouseDrag(ui, 60);
        Assert.IsFalse(SwipeOf(ui).IsOpen, "Short of min(136, 100): closes.");
        Assert.AreEqual(0, ContentOffset(ui));

        MouseDrag(ui, 110);
        Assert.IsTrue(SwipeOf(ui).IsOpen);
        Assert.AreEqual(2 * ItemMinWidth, ContentOffset(ui), "Open at the items' full length, two 68 px items.");
        Rect reply = ItemLabel(ui, "Reply").Parent!.Parent!.BoundsInWindow;
        Assert.AreEqual(Height, reply.Height, "As tall as the swipe.");
        Assert.AreEqual(ItemMinWidth, reply.Width);
        Assert.IsTrue(reply.X < ItemLabel(ui, "Pin").BoundsInWindow.X, "In reading order from the start edge.");

        MouseDrag(ui, -10);
        Assert.IsFalse(SwipeOf(ui).IsOpen, "Once open, moving it back by any amount closes it.");
        Assert.AreEqual(0, ContentOffset(ui));
    }

    [TestMethod]
    public void TheContentMovesNoFurtherThanTheItemsAndNotTowardsASideWithout()
    {
        Log log = new();
        using UITest ui = Mount(s => s.StartItems(SwipeItems.Reveal(log.Item("Reply"))));

        MouseDrag(ui, 200, release: false);
        Assert.AreEqual(ItemMinWidth, ContentOffset(ui));
        ui.Window.Up(Middle(ui));
        ui.RunAnimations();
        Assert.IsTrue(SwipeOf(ui).IsOpen, "A single 68 px item opens at its length, under 100.");

        SwipeOf(ui).Close();
        ui.RunAnimations();
        MouseDrag(ui, -150, release: false);
        Assert.AreEqual(0, ContentOffset(ui), "No end items: it does not move.");
        ui.Window.Up(Middle(ui));
        ui.RunAnimations();
        Assert.IsFalse(SwipeOf(ui).IsOpen);
    }

    [TestMethod]
    public void TappingARevealedItemRunsItAndClosesUnlessItRemainsOpen()
    {
        Log log = new();
        using UITest ui = Mount(s => s.StartItems(SwipeItems.Reveal(log.Item("Reply"), log.Item("Keep", SwipeBehaviorOnInvoked.RemainOpen))));

        MouseDrag(ui, 140);
        ui.Click(ItemLabel(ui, "Reply"));
        ui.RunAnimations();
        CollectionAssert.AreEqual(new[] { "Reply" }, log.Invoked);
        Assert.IsFalse(SwipeOf(ui).IsOpen);

        MouseDrag(ui, 140);
        ui.Click(ItemLabel(ui, "Keep"));
        ui.RunAnimations();
        CollectionAssert.AreEqual(new[] { "Reply", "Keep" }, log.Invoked);
        Assert.IsTrue(SwipeOf(ui).IsOpen);
    }

    [TestMethod]
    public void AnExecuteItemTurnsTheAccentPastTheThresholdAndRunsWhenReleasedThere()
    {
        Log log = new();
        using UITest ui = Mount(s => s.EndItems(SwipeItems.Execute(log.Item("Delete"))));
        Theme theme = ui.Theme;

        MouseDrag(ui, -90, release: false);
        float startX = UITest.CenterOf(SwipeOf(ui)).X + 40; // Where MouseDrag pressed.
        Point strip = new(SwipeOf(ui).BoundsInWindow.Right - 5, SwipeOf(ui).BoundsInWindow.Y + 5);
        Color accent = theme.Get(SwipeTokens.ExecuteBackgroundReached);
        Assert.IsFalse(IsNear(Sample(ui, strip), accent), "Short of 100 px: the tertiary fill, not the accent.");
        ui.Window.Move(new Point(startX - 120, strip.Y));
        ui.RunUntilIdle();
        Assert.IsTrue(IsNear(Sample(ui, strip), accent), "Past it: the accent.");
        ui.Window.Move(new Point(startX - 50, strip.Y));
        ui.RunUntilIdle();
        Assert.IsFalse(IsNear(Sample(ui, strip), accent), "Back short of it: no longer the accent.");
        ui.Window.Up(new Point(startX - 50, strip.Y));
        ui.RunAnimations();
        Assert.AreEqual(0, log.Invoked.Count, "Pulled back short of the threshold: nothing runs.");
        Assert.IsFalse(SwipeOf(ui).IsOpen);

        MouseDrag(ui, -120);
        CollectionAssert.AreEqual(new[] { "Delete" }, log.Invoked);
        Assert.IsFalse(SwipeOf(ui).IsOpen, "Auto closes after running.");
        Assert.AreEqual(0, ContentOffset(ui));
    }

    [TestMethod]
    public void AnExecuteItemIsAsLongAsTheSwipeAfterItsSizeChanges()
    {
        Log log = new();
        Signal<float> width = new(0);
        using UITest ui = UITest.Mount(() => Column(
                SwipeUI.Swipe(Text("Row").Padding(8)).TestId("swipe")
                    .EndItems(SwipeItems.Execute(log.Item("Archive", SwipeBehaviorOnInvoked.RemainOpen)))
                    .Width(() => width.Value).Height(Height))
            .Padding(20), new Size(400, 200));
        width.Value = Width;
        ui.RunUntilIdle();

        MouseDrag(ui, -120);
        CollectionAssert.AreEqual(new[] { "Archive" }, log.Invoked);
        Assert.AreEqual(-Width, ContentOffset(ui));
    }

    [TestMethod]
    public void AnExecuteItemThatRemainsOpenTakesNoSwipeAndNoDismissalUntilClosed()
    {
        Log log = new();
        using UITest ui = Mount(s => s.EndItems(SwipeItems.Execute(log.Item("Archive", SwipeBehaviorOnInvoked.RemainOpen))));

        MouseDrag(ui, -150);
        CollectionAssert.AreEqual(new[] { "Archive" }, log.Invoked);
        Assert.IsTrue(SwipeOf(ui).IsOpen);
        Assert.AreEqual(-Width, ContentOffset(ui), "An Execute item is as long as the swipe.");

        ui.Click(ui.FindByTestId("elsewhere"));
        ui.Press(Key.Escape);
        ui.RunAnimations();
        Assert.IsTrue(SwipeOf(ui).IsOpen);

        SwipeOf(ui).Close();
        ui.RunAnimations();
        Assert.IsFalse(SwipeOf(ui).IsOpen);
        Assert.AreEqual(1, log.Invoked.Count);
    }

    [TestMethod]
    public void WhileOpenTheOtherSideIsBlockedAndAFlickTowardsItCloses()
    {
        Log log = new();
        using UITest ui = Mount(s => s
            .StartItems(SwipeItems.Reveal(log.Item("Reply"), log.Item("Pin")))
            .EndItems(SwipeItems.Reveal(log.Item("Flag"))));

        MouseDrag(ui, 140);
        Assert.IsTrue(SwipeOf(ui).IsOpen);
        MouseDrag(ui, -250, release: false);
        Assert.AreEqual(0, ContentOffset(ui), "Swiping back stops at closed.");
        Assert.IsFalse(SwipeOf(ui).BoundsInWindow.Intersects(ui.FindByText("Flag").BoundsInWindow), "The end items are not uncovered.");
        ui.Window.Up(Middle(ui));
        ui.RunAnimations();
        Assert.IsFalse(SwipeOf(ui).IsOpen);

        // A fast release from the start side towards the end side closes at once.
        MouseDrag(ui, 60, release: false);
        Point at = new(UITest.CenterOf(SwipeOf(ui)).X + 100, UITest.CenterOf(SwipeOf(ui)).Y);
        ui.Window.Wait(TimeSpan.FromMilliseconds(16));
        ui.Window.Move(at with { X = at.X - 30 });
        ui.Window.Up(at with { X = at.X - 30 });
        ui.RunUntilIdle();
        Assert.IsFalse(SwipeOf(ui).IsOpen);
        Assert.AreEqual(0, ContentOffset(ui), "Closed without animating.");
    }

    [TestMethod]
    public void AFlickOpensShortOfTheThreshold()
    {
        Log log = new();
        using UITest ui = Mount(s => s.StartItems(SwipeItems.Reveal(log.Item("Reply"), log.Item("Pin"))));
        Point start = UITest.CenterOf(SwipeOf(ui)) with { X = UITest.CenterOf(SwipeOf(ui)).X + 40 };
        ui.Window.Move(start);
        ui.Window.Down(start);
        for (int i = 1; i <= 4; i++)
        {
            ui.Window.Wait(TimeSpan.FromMilliseconds(16));
            ui.Window.Move(start with { X = start.X + (i * 12) });
        }

        ui.Window.Up(start with { X = start.X + 48 });
        ui.RunAnimations();
        Assert.IsTrue(SwipeOf(ui).IsOpen);
    }

    [TestMethod]
    public void APointerHeldStillBeforeTheReleaseDoesNotFlick()
    {
        Log log = new();
        using UITest ui = Mount(s => s.StartItems(SwipeItems.Reveal(log.Item("Reply"), log.Item("Pin"))));
        Point start = UITest.CenterOf(SwipeOf(ui)) with { X = UITest.CenterOf(SwipeOf(ui)).X + 40 };

        // The distance of the flick above, with no frame drawn between the moves, and the pointer rested before the release.
        ui.Window.Move(start);
        ui.Window.Down(start);
        for (int i = 1; i <= 4; i++)
        {
            ui.Window.Wait(TimeSpan.FromMilliseconds(16));
            ui.Window.Move(start with { X = start.X + (i * 12) });
        }

        ui.Window.Wait(TimeSpan.FromMilliseconds(300));
        ui.Window.Up(start with { X = start.X + 48 });
        ui.RunAnimations();
        Assert.IsFalse(SwipeOf(ui).IsOpen);
    }

    [TestMethod]
    public void RightToLeftUncoversTheStartItemsAtTheRightBySwipingLeft()
    {
        Log log = new();
        using UITest ui = Mount(s => s.StartItems(SwipeItems.Reveal(log.Item("Reply"), log.Item("Pin"))), LayoutDirection.RightToLeft);

        MouseDrag(ui, 110);
        Assert.IsFalse(SwipeOf(ui).IsOpen, "Towards the right is towards the start: nothing there.");
        MouseDrag(ui, -110);
        Assert.IsTrue(SwipeOf(ui).IsOpen);
        Rect frame = SwipeOf(ui).BoundsInWindow;
        Rect reply = ItemLabel(ui, "Reply").BoundsInWindow;
        Assert.IsTrue(reply.X > frame.Right - ItemMinWidth, "The first start item at the right edge.");
        Assert.IsTrue(ItemLabel(ui, "Pin").BoundsInWindow.X < reply.X, "The next to its left.");
        Assert.AreEqual(2 * ItemMinWidth, ContentOffset(ui));
    }

    [TestMethod]
    public void VerticalItemsSwipeUpAndDownAndTheSidesMayNotMix()
    {
        Log log = new();
        using UITest ui = UITest.Mount(() => SwipeUI.Swipe(Text("Tall content").Padding(8)).TestId("swipe")
            .TopItems(SwipeItems.Reveal(log.Item("Up")))
            .Width(200).Height(160), new Size(300, 300));
        Assert.AreEqual(Orientation.Vertical, SwipeOf(ui).Orientation);

        Point start = UITest.CenterOf(SwipeOf(ui));
        ui.Window.Move(start);
        ui.Window.Down(start);
        for (int i = 1; i <= 10; i++)
            ui.Window.Move(start with { Y = start.Y + (i * 6) });
        ui.Window.Up(start with { Y = start.Y + 60 });
        ui.RunAnimations();
        Assert.IsTrue(SwipeOf(ui).IsOpen);
        Assert.AreEqual(SwipeOf(ui).Bounds.Width, ItemLabel(ui, "Up").Parent!.Parent!.BoundsInWindow.Width, "As wide as the swipe.");
        Assert.AreEqual(SwipeOf(ui).BoundsInWindow.Y, ItemLabel(ui, "Up").Parent!.Parent!.BoundsInWindow.Y, "At the top.");

        Assert.ThrowsExactly<InvalidOperationException>(() => SwipeOf(ui).StartItems(SwipeItems.Reveal(log.Item("No"))));
        Assert.ThrowsExactly<ArgumentException>(() => new SwipeItems(SwipeMode.Execute, log.Item("A"), log.Item("B")));
    }

    [TestMethod]
    public void APressOutsideAKeyOrAnotherSwipeClosesRevealedItems()
    {
        Log log = new();
        using UITest ui = Mount(s => s.StartItems(SwipeItems.Reveal(log.Item("Reply"), log.Item("Pin"))),
            below: Column(
                SwipeUI.Swipe(Text("Second").Padding(8)).TestId("second").StartItems(SwipeItems.Reveal(log.Item("Other"))).Width(Width).Height(Height),
                Text("Handles its presses").TestId("handled").OnPointerPressed(e => e.Handled = true)));

        MouseDrag(ui, 140);
        ui.Window.Click(UITest.CenterOf(SwipeOf(ui)) with { X = UITest.CenterOf(SwipeOf(ui)).X + 100 });
        ui.RunAnimations();
        Assert.IsTrue(SwipeOf(ui).IsOpen, "A press on the swipe itself leaves it open.");
        ui.Window.Click(new Point(390, 290));
        ui.RunAnimations();
        Assert.IsFalse(SwipeOf(ui).IsOpen, "A press outside closes it.");

        MouseDrag(ui, 140);
        ui.Click(ui.FindByTestId("handled"));
        ui.RunAnimations();
        Assert.IsFalse(SwipeOf(ui).IsOpen, "Even on a node that handles the press.");

        MouseDrag(ui, 140);
        ui.Press(Key.ArrowDown);
        ui.RunAnimations();
        Assert.IsFalse(SwipeOf(ui).IsOpen, "A key closes it.");

        MouseDrag(ui, 140);
        Point second = UITest.CenterOf(ui.FindByTestId("second"));
        ui.Window.Move(second);
        ui.Window.Down(second);
        ui.Window.Move(second with { X = second.X + 20 });
        Assert.IsFalse(SwipeOf(ui).IsOpen, "Swiping another closes it.");
        ui.Window.Up(second with { X = second.X + 20 });
        ui.RunAnimations();

        MouseDrag(ui, 140);
        ui.Size = new Size(420, 300);
        ui.RunAnimations();
        Assert.IsFalse(SwipeOf(ui).IsOpen, "The window changing size closes it.");
    }

    [TestMethod]
    public void TheContentStaysInteractiveAndADragOnItClicksNothing()
    {
        int clicks = 0;
        Log log = new();
        using UITest ui = UITest.Mount(() => SwipeUI.Swipe(Row(Button("Open", () => clicks++).TestId("inner")).Padding(8)).TestId("swipe")
            .StartItems(SwipeItems.Reveal(log.Item("Reply"), log.Item("Pin"))).Width(Width).Height(Height), new Size(400, 200));

        ui.Click(ui.FindByTestId("inner"));
        Assert.AreEqual(1, clicks);

        Point at = UITest.CenterOf(ui.FindByTestId("inner"));
        ui.Window.Move(at);
        ui.Window.Down(at);
        for (int i = 1; i <= 10; i++)
            ui.Window.Move(at with { X = at.X + (i * 14) });
        ui.Window.Up(at with { X = at.X + 140 });
        ui.RunAnimations();
        Assert.IsTrue(SwipeOf(ui).IsOpen, "A press on the button that moves swipes.");
        Assert.AreEqual(1, clicks, "And clicks nothing.");

        ui.Click(ui.FindByTestId("inner"));
        Assert.AreEqual(2, clicks, "Open, the content still takes clicks.");
    }

    [TestMethod]
    public void AssistiveTechnologyRunsEveryItemAsAnAction()
    {
        Log log = new();
        using UITest ui = Mount(s => s
            .StartItems(SwipeItems.Reveal(log.Item("Reply"), log.Item("Pin")))
            .EndItems(SwipeItems.Execute(log.Item("Delete"))));

        AccessibleElement element = ui.AccessibleElementOf(SwipeOf(ui))
            ?? throw new AssertFailedException("The swipe is an accessible element.");
        CollectionAssert.AreEqual(new[] { "Reply", "Pin", "Delete" }, element.CustomActions.Select(a => a.Name).ToArray());
        Assert.IsNull(ui.TryFind(n => n is TextNode t && t.Content == "Reply" && ui.AccessibleElementOf(t)?.Node == t),
            "The items themselves are not read: they are the swipe's actions.");

        ui.PerformAccessibilityAction(element, new SemanticActionRequest(SemanticAction.CustomAction) { CustomAction = element.CustomActions[2].Id });
        ui.PerformAccessibilityAction(element, new SemanticActionRequest(SemanticAction.CustomAction) { CustomAction = element.CustomActions[0].Id });
        CollectionAssert.AreEqual(new[] { "Delete", "Reply" }, log.Invoked);
        Assert.IsFalse(SwipeOf(ui).IsOpen, "Run without opening.");

        MouseDrag(ui, 140);
        ui.Audit();
    }

    [TestMethod]
    public void AFingerAcrossTheSwipeScrollsTheListAndAlongItSwipes()
    {
        Log log = new();
        using UITest ui = UITest.Mount(() => ScrollView(Column(
                SwipeUI.Swipe(Text("Row 0").Padding(8)).TestId("swipe").StartItems(SwipeItems.Reveal(log.Item("Reply"), log.Item("Pin"))).Height(Height),
                Column(Enumerable.Range(1, 20).Select(i => (Node)Text($"Row {i}").Height(Height)).ToArray()))).TestId("scroll"),
            new Size(300, 300));
        ScrollViewNode scroll = ui.FindByTestId<ScrollViewNode>("scroll");

        ui.Swipe(SwipeOf(ui), 0, -80);
        ui.RunAnimations();
        Assert.IsTrue(scroll.ScrollOffset.Y > 0, "Up across the swipe: the list scrolls.");
        Assert.IsFalse(SwipeOf(ui).IsOpen);

        scroll.ScrollTo(0, 0);
        ui.RunAnimations();
        ui.Swipe(SwipeOf(ui), 120, 0);
        ui.RunAnimations();
        Assert.IsTrue(SwipeOf(ui).IsOpen, "Along it: the swipe opens.");
        Assert.AreEqual(0, scroll.ScrollOffset.Y);
    }

    [TestMethod]
    public void ATrackpadPanSwipesAndAWheelDoesNot()
    {
        Log log = new();
        using UITest ui = Mount(s => s.StartItems(SwipeItems.Reveal(log.Item("Reply"), log.Item("Pin"))));
        Point at = UITest.CenterOf(SwipeOf(ui));
        ui.Window.Move(at);

        ui.Window.Scroll(new ScrollEvent(at, -60, 0) { IsPrecise = true, Phase = ScrollPhase.None });
        ui.RunAnimations();
        Assert.IsFalse(SwipeOf(ui).IsOpen, "A wheel does nothing.");

        ui.Window.Scroll(new ScrollEvent(at, 0, 0) { IsPrecise = true, Phase = ScrollPhase.MayBegin });
        ui.Window.Scroll(new ScrollEvent(at, -20, 0) { IsPrecise = true, Phase = ScrollPhase.Began });
        for (int i = 0; i < 5; i++)
            ui.Window.Scroll(new ScrollEvent(at, -20, 0) { IsPrecise = true, Phase = ScrollPhase.Changed });
        ui.RunUntilIdle();
        Assert.AreEqual(120, ContentOffset(ui), "The content follows the fingers.");
        ui.Window.Scroll(new ScrollEvent(at, 0, 0) { IsPrecise = true, Phase = ScrollPhase.Ended });
        ui.RunAnimations();
        Assert.IsTrue(SwipeOf(ui).IsOpen);
    }

    [TestMethod]
    public void ATrackpadPanLetGoAtSpeedFlicksOpenAndOneLetGoAtRestDoesNot()
    {
        Log log = new();
        using UITest ui = Mount(s => s.StartItems(SwipeItems.Reveal(log.Item("Reply"), log.Item("Pin"))));
        Point at = UITest.CenterOf(SwipeOf(ui));
        ui.Window.Move(at);

        // 30 pixels over a few frames is faster than the flick speed (ScrollEventArgs.Velocity) yet short of the threshold: it opens.
        Pan(ui, at, 0);
        ui.RunAnimations();
        Assert.IsTrue(SwipeOf(ui).IsOpen, "Let go at speed.");

        SwipeOf(ui).Close();
        ui.RunAnimations();
        Pan(ui, at, 300); // The fingers rested before lifting: the velocity is zero, and 30 pixels is short of the threshold.
        ui.RunAnimations();
        Assert.IsFalse(SwipeOf(ui).IsOpen, "Let go at rest.");
    }

    private static void Pan(UITest ui, Point at, int restMilliseconds)
    {
        ui.Window.Scroll(new ScrollEvent(at, 0, 0) { IsPrecise = true, Phase = ScrollPhase.Began });
        for (int i = 0; i < 3; i++)
        {
            ui.Window.Wait(TimeSpan.FromMilliseconds(10));
            ui.Window.Scroll(new ScrollEvent(at, -10, 0) { IsPrecise = true, Phase = ScrollPhase.Changed });
        }

        ui.Window.Wait(TimeSpan.FromMilliseconds(restMilliseconds));
        ui.Window.Scroll(new ScrollEvent(at, 0, 0) { IsPrecise = true, Phase = ScrollPhase.Ended });
    }

    [TestMethod]
    public void ASwipeAddedAgainStartsClosed()
    {
        Log log = new();
        Signal<bool> shown = new(true);
        SwipeNode swipe = SwipeUI.Swipe(Text("Row").Padding(8)).TestId("swipe").StartItems(SwipeItems.Reveal(log.Item("Reply"), log.Item("Pin")))
            .Width(Width).Height(Height);
        using UITest ui = UITest.Mount(() => Column(Show(() => shown.Value, () => swipe)), new Size(400, 200));

        MouseDrag(ui, 140);
        Assert.IsTrue(swipe.IsOpen);
        shown.Value = false;
        ui.RunUntilIdle();
        shown.Value = true;
        ui.RunUntilIdle();
        Assert.IsFalse(swipe.IsOpen);
        Assert.AreEqual(0, ContentOffset(ui));
    }

    [TestMethod]
    public void EveryThemeResolvesTheItemsColours()
    {
        Log log = new();
        using UITest ui = Mount(s => s.EndItems(SwipeItems.Execute(log.Item("Delete"))));
        foreach (ThemeMode mode in new[] { ThemeMode.Light, ThemeMode.Dark, ThemeMode.HighContrast })
        {
            ui.SetThemeMode(mode);
            ui.RunAnimations();
            MouseDrag(ui, -150, release: false);
            Theme theme = ui.Theme;
            Point strip = new(SwipeOf(ui).BoundsInWindow.Right - 5, SwipeOf(ui).BoundsInWindow.Y + 5);
            Assert.IsTrue(IsNear(Sample(ui, strip), theme.Get(SwipeTokens.ExecuteBackgroundReached)), $"{mode}: {Sample(ui, strip)}");
            ui.Window.Move(UITest.CenterOf(SwipeOf(ui)));
            ui.Window.Up(UITest.CenterOf(SwipeOf(ui)));
            ui.RunAnimations();
        }
    }

    [TestMethod]
    public void DragFramesAllocateNothing()
    {
        Log log = new();
        using UITest ui = Mount(s => s
            .StartItems(SwipeItems.Reveal(log.Item("Reply"), log.Item("Pin")))
            .EndItems(SwipeItems.Execute(log.Item("Delete"))));
        Point start = UITest.CenterOf(SwipeOf(ui)) with { X = UITest.CenterOf(SwipeOf(ui)).X + 40 };
        ui.Window.Move(start);
        ui.Window.Down(start);
        ui.Window.Move(start with { X = start.X + 10 });
        ui.Window.Frame(TimeSpan.FromMilliseconds(16));

        // Back and forth across both sides and the Execute threshold, a frame drawn after each move.
        Allocations.AssertNone(24, i =>
        {
            ui.Window.Move(start with { X = start.X + (i % 4 switch { 0 => 120, 1 => 30, 2 => -150, _ => -40 }) });
            ui.Window.Frame(TimeSpan.FromMilliseconds(16));
        }, "a drag's frames");
        ui.Window.Up(start);
    }

    [TestMethod]
    public void PressesAndKeysElsewhereAllocateNothing()
    {
        Log log = new();
        using UITest ui = Mount(s => s.StartItems(SwipeItems.Reveal(log.Item("Reply"), log.Item("Pin"))));
        MouseDrag(ui, 140);
        Point elsewhere = UITest.CenterOf(ui.FindByTestId("elsewhere"));
        Rect bounds = SwipeOf(ui).BoundsInWindow;
        Point inside = new(bounds.Right - 10, bounds.Y + bounds.Height / 2);

        // The window hears every press for the swipes' sake: with one open, a press inside it costs nothing and keeps it.
        Allocations.AssertNone(16, i =>
        {
            ui.Window.Down(inside);
            ui.Window.Up(inside);
            ui.Window.Frame(TimeSpan.FromMilliseconds(16));
        }, "presses inside an open swipe");
        Assert.IsTrue(SwipeOf(ui).IsOpen, "A press inside the open swipe keeps it open.");

        // And with none open, presses and keys elsewhere cost nothing either.
        Allocations.AssertNone(16, i =>
        {
            ui.Window.Down(elsewhere);
            ui.Window.Up(elsewhere);
            ui.Window.KeyDown(Key.FromNamed(NamedKey.Shift));
            ui.Window.KeyUp(Key.FromNamed(NamedKey.Shift));
            ui.Window.Frame(TimeSpan.FromMilliseconds(16));
        }, "presses and keys");
    }

    private static Point Middle(UITest ui) => new(ui.Window.Size.Width / 2, ui.Window.Size.Height / 2);

    private static Pixel Sample(UITest ui, Point p)
    {
        Image image = ui.Capture();
        float scale = ui.Window.Scale;
        return image[(int)(p.X * scale), (int)(p.Y * scale)];
    }

    private static bool IsNear(Pixel pixel, Color color) => Pixel.Distance(pixel, Pixel.Of(color)) <= 24;
}
