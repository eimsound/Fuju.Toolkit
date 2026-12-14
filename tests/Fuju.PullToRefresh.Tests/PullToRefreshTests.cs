using Fuju.Accessibility;
using Fuju.Graphics;
using Fuju.Platform;
using Fuju.Testing;
using Fuju.Theming;
using static Fuju.UI;

namespace Fuju.PullToRefresh.Tests;

[TestClass]
[DoNotParallelize]
public sealed class PullToRefreshTests
{
    private const float Size = 200;
    private const float Inset = 20; // The page's padding: where the pull to refresh's top-left corner is in the window.
    private static readonly Point Centre = new(Inset + (Size / 2), Inset + (Size / 2));

    /// <summary>What a test sees of one pull to refresh: the node, its states, its requests and the deferrals taken.</summary>
    private sealed class Probe
    {
        public PullToRefreshNode Node = null!;
        public ScrollViewNode List = null!;
        public readonly List<RefreshVisualizerState> States = [];
        public readonly List<RefreshDeferral> Deferrals = [];
        public int Requests;
        public bool Defer = true;
        public int Clicks;
        public int Swipes;
    }

    private static UITest Mount(Probe probe, RefreshPullDirection direction = RefreshPullDirection.TopToBottom,
        LayoutDirection layout = LayoutDirection.LeftToRight)
    {
        bool vertical = direction is RefreshPullDirection.TopToBottom or RefreshPullDirection.BottomToTop;
        return UITest.Mount(() =>
        {
            Node[] items = new Node[12];
            for (int i = 0; i < items.Length; i++)
            {
                Node item = i == 0
                    ? Button("First", () => probe.Clicks++).TestId("first")
                    : Text($"Item {i}");
                items[i] = vertical ? Stack(item).Height(50) : Stack(item).Width(80);
            }

            probe.List = vertical
                ? ScrollView(Column(items).AlignItems(Align.Stretch))
                : ScrollView(Row(items).AlignItems(Align.Stretch), ScrollAxes.Horizontal);
            probe.Node = PullToRefreshUI.PullToRefresh(probe.List, e =>
                {
                    probe.Requests++;
                    if (probe.Defer)
                        probe.Deferrals.Add(e.GetDeferral());
                })
                .PullDirection(direction)
                .OnRefreshStateChanged(e => probe.States.Add(e.NewState))
                .Width(Size)
                .Height(Size)
                .AccessibleName("Messages")
                .TestId("refresh");
            return Column(probe.Node).Padding(Inset).Direction(layout);
        }, new Size(300, 300));
    }

    /// <summary>Two fingers on a trackpad: the scroll deltas (positive scrolls towards the content's end) of one gesture.</summary>
    private static void Trackpad(UITest ui, float dx, float dy, int steps = 5, bool end = true, Point? at = null)
    {
        Point p = at ?? Centre;
        ui.Window.Scroll(new ScrollEvent(p, 0, 0) { IsPrecise = true, Phase = ScrollPhase.Began });
        for (int i = 0; i < steps; i++)
            ui.Window.Scroll(new ScrollEvent(p, dx / steps, dy / steps) { IsPrecise = true, Phase = ScrollPhase.Changed });
        if (end)
            ui.Window.Scroll(new ScrollEvent(p, 0, 0) { IsPrecise = true, Phase = ScrollPhase.Ended });
        ui.RunUntilIdle();
    }

    private static void Step(UITest ui, float dx, float dy)
    {
        ui.Window.Scroll(new ScrollEvent(Centre, dx, dy) { IsPrecise = true, Phase = ScrollPhase.Changed });
        ui.RunUntilIdle();
    }

    private static void EndTrackpad(UITest ui)
    {
        ui.Window.Scroll(new ScrollEvent(Centre, 0, 0) { IsPrecise = true, Phase = ScrollPhase.Ended });
        ui.RunUntilIdle();
    }

    /// <summary>Where the list is drawn, from the pull to refresh's top-left corner: how far the pull moved it.</summary>
    private static Point ListPosition(Probe probe)
    {
        Rect list = probe.List.BoundsInWindow;
        Rect box = probe.Node.BoundsInWindow;
        return new Point(list.X - box.X, list.Y - box.Y);
    }

    /// <summary>Lets the settling animations end; a refresh's spin goes on, so time is moved rather than run out.</summary>
    private static void Settle(UITest ui) => ui.AdvanceTime(TimeSpan.FromMilliseconds(400));

    [TestMethod]
    public void APullPastTheThresholdPendsAndLettingGoRefreshesUntilTheDeferralCompletes()
    {
        Probe probe = new();
        using UITest ui = Mount(probe);

        ui.Window.Scroll(new ScrollEvent(Centre, 0, 0) { IsPrecise = true, Phase = ScrollPhase.Began });
        Step(ui, 0, -50);
        Assert.AreEqual(RefreshVisualizerState.Interacting, probe.Node.State);
        Assert.AreEqual(0.5f, probe.Node.InteractionRatio, 0.001f);
        Assert.AreEqual(new Point(0, 50), ListPosition(probe), "The list follows the fingers.");

        Step(ui, 0, -30);
        Assert.AreEqual(RefreshVisualizerState.Interacting, probe.Node.State, "Exactly at the threshold is not past it.");
        Step(ui, 0, -10);
        Assert.AreEqual(RefreshVisualizerState.Pending, probe.Node.State);
        Step(ui, 0, 20);
        Assert.AreEqual(RefreshVisualizerState.Interacting, probe.Node.State, "Back short of the threshold.");
        Step(ui, 0, -60);
        Assert.AreEqual(RefreshVisualizerState.Pending, probe.Node.State);
        Assert.AreEqual(1f, probe.Node.InteractionRatio, "The ratio stops at one.");
        Assert.AreEqual(new Point(0, 100), ListPosition(probe), "The list stops at the band's extent.");
        Assert.AreEqual(0, probe.List.ScrollOffset.Y, "The list itself did not scroll.");
        Assert.AreEqual(0, probe.Requests);

        EndTrackpad(ui);
        Assert.AreEqual(RefreshVisualizerState.Refreshing, probe.Node.State);
        Assert.AreEqual(1, probe.Requests);
        Settle(ui);
        Assert.AreEqual(new Point(0, 80), ListPosition(probe), "While it refreshes, the list stays at the threshold.");

        probe.Deferrals[0].Complete();
        Assert.AreEqual(RefreshVisualizerState.Idle, probe.Node.State);
        Settle(ui);
        Assert.AreEqual(new Point(0, 0), ListPosition(probe));
        CollectionAssert.AreEqual(new[]
        {
            RefreshVisualizerState.Interacting, RefreshVisualizerState.Pending, RefreshVisualizerState.Interacting,
            RefreshVisualizerState.Pending, RefreshVisualizerState.Refreshing, RefreshVisualizerState.Idle,
        }, probe.States);
    }

    [TestMethod]
    public void LettingGoShortOfTheThresholdRefreshesNothingAndTheListGoesBack()
    {
        Probe probe = new();
        using UITest ui = Mount(probe);

        Trackpad(ui, 0, -60);
        Settle(ui);
        Assert.AreEqual(RefreshVisualizerState.Idle, probe.Node.State);
        Assert.AreEqual(new Point(0, 0), ListPosition(probe));
        Assert.AreEqual(0, probe.Requests);

        // As WinUI's visualizer: idle at the release, then peeking while the content goes back, then idle.
        CollectionAssert.AreEqual(new[]
        {
            RefreshVisualizerState.Interacting, RefreshVisualizerState.Idle, RefreshVisualizerState.Peeking,
            RefreshVisualizerState.Idle,
        }, probe.States);
    }

    [TestMethod]
    public void PushingBackPastThePullScrollsTheListAndAGestureFromFurtherInOnlyPeeks()
    {
        Probe probe = new();
        using UITest ui = Mount(probe);

        ui.Window.Scroll(new ScrollEvent(Centre, 0, 0) { IsPrecise = true, Phase = ScrollPhase.Began });
        Step(ui, 0, -40);
        Step(ui, 0, 60);
        Assert.AreEqual(RefreshVisualizerState.Idle, probe.Node.State);
        Assert.AreEqual(new Point(0, 0), ListPosition(probe));
        Step(ui, 0, 30);
        Assert.AreEqual(30, probe.List.ScrollOffset.Y, 0.01f, "Once the pull is back to nothing, the list scrolls.");
        Step(ui, 0, -30);
        Step(ui, 0, -50);
        Assert.AreEqual(RefreshVisualizerState.Peeking, probe.Node.State, "The list left its start: the same gesture only peeks.");
        EndTrackpad(ui);
        Settle(ui);
        Assert.AreEqual(0, probe.Requests);
        Assert.AreEqual(RefreshVisualizerState.Idle, probe.Node.State);

        // A new gesture from further in scrolls the list to its start, then only peeks past it.
        probe.List.ScrollTo(0, 100);
        ui.RunUntilIdle();
        ui.Window.Scroll(new ScrollEvent(Centre, 0, 0) { IsPrecise = true, Phase = ScrollPhase.Began });
        for (int i = 0; i < 10; i++)
            Step(ui, 0, -20);
        Assert.AreEqual(0, probe.List.ScrollOffset.Y);
        Assert.AreEqual(RefreshVisualizerState.Peeking, probe.Node.State);
        Assert.AreEqual(new Point(0, 100), ListPosition(probe));
        EndTrackpad(ui);
        Settle(ui);
        Assert.AreEqual(0, probe.Requests);
        Assert.AreEqual(new Point(0, 0), ListPosition(probe));
    }

    [TestMethod]
    public void AFingerPullsWhileTheMouseAndTheWheelLeaveTheListAlone()
    {
        Probe probe = new();
        using UITest ui = Mount(probe);

        // A finger at the start, pulling down past the threshold.
        ui.Window.TouchDown(new Point(Centre.X, 60));
        for (int y = 70; y <= 160; y += 10)
            ui.Window.TouchMove(new Point(Centre.X, y));
        ui.RunUntilIdle();
        Assert.AreEqual(RefreshVisualizerState.Pending, probe.Node.State);
        Assert.AreEqual(new Point(0, 100), ListPosition(probe));
        ui.Window.TouchUp(new Point(Centre.X, 160));
        ui.RunUntilIdle();
        Assert.AreEqual(RefreshVisualizerState.Refreshing, probe.Node.State);
        Assert.AreEqual(0, probe.Clicks, "The press on the button became the pull: no click.");
        probe.Deferrals[0].Complete();
        Settle(ui);

        // A finger pushing up scrolls the list; pulling down again first scrolls it back.
        ui.Window.TouchDown(new Point(Centre.X, 180));
        for (int y = 170; y >= 120; y -= 10)
            ui.Window.TouchMove(new Point(Centre.X, y));
        ui.Window.TouchUp(new Point(Centre.X, 120));
        ui.RunUntilIdle();
        Assert.AreEqual(60, probe.List.ScrollOffset.Y, 1f);
        Assert.AreEqual(RefreshVisualizerState.Idle, probe.Node.State);

        // A finger that pulls, then goes back past where it pressed, scrolls the list with what is beyond the pull.
        probe.List.ScrollTo(0, 0);
        ui.RunUntilIdle();
        ui.Window.TouchDown(new Point(Centre.X, 100));
        for (int y = 110; y <= 140; y += 10)
            ui.Window.TouchMove(new Point(Centre.X, y));
        ui.RunUntilIdle();
        float pulled = ListPosition(probe).Y;
        Assert.IsGreaterThan(0, pulled);
        for (int y = 130; y >= 60; y -= 10)
            ui.Window.TouchMove(new Point(Centre.X, y));
        ui.Window.TouchUp(new Point(Centre.X, 60));
        Settle(ui);
        Assert.AreEqual(new Point(0, 0), ListPosition(probe));
        Assert.AreEqual(80 - pulled, probe.List.ScrollOffset.Y, 1f);

        // The mouse: a press that wanders down still clicks, and nothing pulls.
        probe.List.ScrollTo(0, 0);
        ui.RunUntilIdle();
        probe.States.Clear();
        Point first = UITest.CenterOf(ui.FindByTestId("first"));
        ui.Window.Move(first);
        ui.Window.Down(first);
        ui.Window.Move(new Point(first.X, first.Y + 4));
        ui.Window.Move(new Point(first.X, first.Y + 8));
        ui.Window.Up(new Point(first.X, first.Y + 8));
        ui.RunUntilIdle();
        Assert.AreEqual(1, probe.Clicks);
        Assert.AreEqual(0, ListPosition(probe).Y);

        // The wheel at the start: nothing pulls.
        ui.Window.Scroll(Centre, 0, -120, precise: false);
        ui.RunUntilIdle();
        Assert.IsEmpty(probe.States);
        Assert.AreEqual(new Point(0, 0), ListPosition(probe));
    }

    [TestMethod]
    public void APensTipPullsAsAFingerDoes()
    {
        static PointerEvent Pen(PointerEventKind kind, float y, PointerButton button) =>
            new(kind, new Point(Centre.X, y), button) { PointerType = PointerType.Pen, PointerId = 3 };

        Probe probe = new();
        using UITest ui = Mount(probe);

        ui.Window.Pointer(Pen(PointerEventKind.Down, 60, PointerButton.Primary));
        for (int y = 70; y <= 160; y += 10)
            ui.Window.Pointer(Pen(PointerEventKind.Move, y, PointerButton.None));
        ui.RunUntilIdle();
        Assert.AreEqual(RefreshVisualizerState.Pending, probe.Node.State);
        ui.Window.Pointer(Pen(PointerEventKind.Up, 160, PointerButton.Primary));
        ui.RunUntilIdle();
        Assert.AreEqual(RefreshVisualizerState.Refreshing, probe.Node.State);
        Assert.AreEqual(0, probe.Clicks, "The press on the button became the pull: no click.");
        probe.Deferrals[0].Complete();
        Settle(ui);
        Assert.AreEqual(RefreshVisualizerState.Idle, probe.Node.State);
    }

    [TestMethod]
    [DataRow(RefreshPullDirection.TopToBottom)]
    [DataRow(RefreshPullDirection.BottomToTop)]
    [DataRow(RefreshPullDirection.LeftToRight)]
    [DataRow(RefreshPullDirection.RightToLeft)]
    public void EachDirectionPullsPastItsOwnEdge(RefreshPullDirection direction)
    {
        Probe probe = new();
        using UITest ui = Mount(probe, direction);
        bool vertical = direction is RefreshPullDirection.TopToBottom or RefreshPullDirection.BottomToTop;
        bool atStart = direction is RefreshPullDirection.TopToBottom or RefreshPullDirection.LeftToRight;
        float toStart = atStart ? -1 : 1; // The scroll delta's sign that goes past the edge.
        if (!atStart)
        {
            probe.List.ScrollTo(float.PositiveInfinity, float.PositiveInfinity);
            ui.RunUntilIdle();
        }

        Trackpad(ui, vertical ? 0 : 90 * toStart, vertical ? 90 * toStart : 0, end: false);
        Assert.AreEqual(RefreshVisualizerState.Pending, probe.Node.State);
        Point moved = ListPosition(probe);
        Point expected = vertical ? new Point(0, -90 * toStart) : new Point(-90 * toStart, 0);
        Assert.AreEqual(expected, moved, "The content moves away from the edge it is pulled past.");

        // The other way at that edge scrolls the list instead.
        EndTrackpad(ui);
        probe.Deferrals[0].Complete();
        Settle(ui);
        Point before = probe.List.ScrollOffset;
        Trackpad(ui, vertical ? 0 : -60 * toStart, vertical ? -60 * toStart : 0);
        Assert.AreNotEqual(before, probe.List.ScrollOffset);
        Assert.AreEqual(1, probe.Requests);
    }

    [TestMethod]
    public void RightToLeftPullsAHorizontalListFromItsStartAtTheRight()
    {
        Probe probe = new();
        using UITest ui = Mount(probe, RefreshPullDirection.LeftToRight, LayoutDirection.RightToLeft);

        // Towards the start in right-to-left layout is a positive physical delta: the content moves left, away from
        // the right edge, where the list starts.
        Trackpad(ui, 90, 0, end: false);
        Assert.AreEqual(RefreshVisualizerState.Pending, probe.Node.State);
        Assert.AreEqual(new Point(-90, 0), ListPosition(probe), $"{ListPosition(probe).X},{ListPosition(probe).Y} offset {probe.List.ScrollOffset.X} max {probe.List.MaxScrollOffset.X}");

        // The indicator comes in from the right: its arrow is drawn there, nowhere on the left.
        Image image = ui.Capture();
        Color arrow = probe.Node.WindowHost!.Theme.Get(PullToRefreshTokens.Foreground);
        Rect box = probe.Node.BoundsInWindow;
        Assert.IsTrue(Shows(ui, image, new Rect(box.Right - 90, box.Y, 90, box.Height), arrow), "The arrow at the right.");
        Assert.IsFalse(Shows(ui, image, new Rect(box.X, box.Y, 90, box.Height), arrow), "Nothing at the left.");
        EndTrackpad(ui);
        Assert.AreEqual(1, probe.Requests);

        // A finger: dragging left from the start pulls.
        probe.Deferrals[0].Complete();
        Settle(ui);
        ui.Window.TouchDown(new Point(Inset + 150, Centre.Y));
        for (float x = Inset + 140; x >= Inset + 40; x -= 10)
            ui.Window.TouchMove(new Point(x, Centre.Y));
        ui.RunUntilIdle();
        Assert.AreEqual(RefreshVisualizerState.Pending, probe.Node.State);
        ui.Window.TouchUp(new Point(Inset + 40, Centre.Y));
        ui.RunUntilIdle();
        Assert.AreEqual(2, probe.Requests);
    }

    [TestMethod]
    public void TheDeferralsEndTheRefreshOnceAllAreCompleteAndOnlyTheirOwn()
    {
        Probe probe = new();
        int extra = 0;
        RefreshDeferral? second = null;
        using UITest ui = UITest.Mount(() => Column(probe.Node = PullToRefreshUI.PullToRefresh(probe.List = ScrollView(Stack().Height(600)), e =>
            {
                probe.Requests++;
                if (extra++ == 0)
                {
                    probe.Deferrals.Add(e.GetDeferral());
                    second = e.GetDeferral();
                }
            }).Height(Size)).Padding(Inset), new Size(300, 300));

        probe.Node.RequestRefresh();
        Assert.AreEqual(RefreshVisualizerState.Refreshing, probe.Node.State);
        probe.Node.RequestRefresh();
        Assert.AreEqual(1, probe.Requests, "One refresh at a time.");
        probe.Deferrals[0].Complete();
        probe.Deferrals[0].Complete();
        Assert.AreEqual(RefreshVisualizerState.Refreshing, probe.Node.State, "Completing one twice does not complete the other.");
        second!.Dispose();
        Assert.AreEqual(RefreshVisualizerState.Idle, probe.Node.State);

        // Without a deferral, the refresh ends as the handler returns.
        probe.Node.RequestRefresh();
        Assert.AreEqual(2, probe.Requests);
        Assert.AreEqual(RefreshVisualizerState.Idle, probe.Node.State);
        Settle(ui);
        Assert.AreEqual(new Point(0, 0), ListPosition(probe));
    }

    [TestMethod]
    public void CompletingADeferralAfterTheContainerIsUnmountedDoesNothing()
    {
        Probe probe = new();
        Signal<bool> shown = new(true);
        using UITest ui = UITest.Mount(() => Column(Dynamic(() => shown.Value
            ? probe.Node = PullToRefreshUI.PullToRefresh(probe.List = ScrollView(Stack().Height(600)), e => probe.Deferrals.Add(e.GetDeferral())).Height(Size)
            : Text("Gone"))).Padding(Inset), new Size(300, 300));

        PullToRefreshNode node = probe.Node;
        node.RequestRefresh();
        Assert.AreEqual(RefreshVisualizerState.Refreshing, node.State);
        WindowHost host = node.WindowHost!;

        shown.Value = false;
        ui.RunUntilIdle();
        Assert.IsNull(node.WindowHost, "The container is unmounted.");
        ui.RunAnimations();
        int running = host.Clock.RunningCount;

        probe.Deferrals[0].Complete();
        probe.Deferrals[0].Dispose();
        Assert.AreEqual(RefreshVisualizerState.Idle, node.State);
        Assert.AreEqual(running, host.Clock.RunningCount, "No animation is registered on the window's clock.");
        ui.RunUntilIdle();
        ui.AdvanceTime(TimeSpan.FromMilliseconds(400));
        Assert.AreEqual(running, host.Clock.RunningCount);
    }

    [TestMethod]
    public void TheKeyboardAndAssistiveTechnologyRefresh()
    {
        Probe probe = new();
        using UITest ui = Mount(probe);

        ui.Tab();
        Assert.IsTrue(ui.Press(Key.FromNamed(NamedKey.F5)));
        Assert.AreEqual(RefreshVisualizerState.Refreshing, probe.Node.State);
        Assert.IsTrue(ui.FindAccessible(SemanticRole.Group, "Messages").IsBusy);
        probe.Deferrals[0].Complete();
        Assert.IsTrue(ui.PressShortcut(Key.FromCodePoint('r')));
        Assert.AreEqual(2, probe.Requests);
        probe.Deferrals[1].Complete();
        Assert.IsTrue(ui.Press(Key.ArrowDown), "The list's own keys still scroll it.");
        Assert.AreEqual(Scroller.LineStep, probe.List.ScrollOffset.Y);

        AccessibleElement group = ui.FindAccessible(SemanticRole.Group, "Messages");
        Assert.IsFalse(group.IsBusy);
        Assert.AreEqual("Refresh", group.CustomActions.Single().Name);
        Assert.IsTrue(ui.PerformAccessibilityAction(group, new SemanticActionRequest { Action = SemanticAction.CustomAction, CustomAction = group.CustomActions[0].Id }));
        Assert.AreEqual(3, probe.Requests);
        Assert.AreEqual(RefreshVisualizerState.Refreshing, probe.Node.State);
        Settle(ui);
        ui.Audit();
    }

    [TestMethod]
    public void EveryThemeDrawsTheArrowInItsColour()
    {
        Probe probe = new();
        using UITest ui = Mount(probe);
        ui.Window.Scroll(new ScrollEvent(Centre, 0, 0) { IsPrecise = true, Phase = ScrollPhase.Began });
        Step(ui, 0, -95);
        Settle(ui); // The pulse ends: the arrow at full size and opacity, in its band above the list.
        Rect box = probe.Node.BoundsInWindow;
        Rect band = new(box.X, box.Y, box.Width, 95);
        foreach (ThemeMode mode in new[] { ThemeMode.Light, ThemeMode.Dark, ThemeMode.HighContrast })
        {
            ui.SetThemeMode(mode);
            ui.RunUntilIdle();
            Image image = ui.Capture();
            Color arrow = probe.Node.WindowHost!.Theme.Get(PullToRefreshTokens.Foreground);
            Assert.IsTrue(Shows(ui, image, band, arrow), $"{mode}: the arrow in {arrow}");
        }
    }

    [TestMethod]
    public void PullingAndSpinningAllocateNothing()
    {
        Probe probe = new();
        using UITest ui = Mount(probe);
        ui.Window.Scroll(new ScrollEvent(Centre, 0, 0) { IsPrecise = true, Phase = ScrollPhase.Began });
        Step(ui, 0, -40);
        probe.States.Capacity = 256; // The test's own record of the states grows without the frames allocating.

        // Back and forth across the threshold: the states change, the arrow turns and pulses, the list moves.
        Allocations.AssertNone(24, i =>
        {
            ui.Window.Scroll(new ScrollEvent(Centre, 0, i % 2 == 0 ? -50 : 50) { IsPrecise = true, Phase = ScrollPhase.Changed });
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
        }, "pulling frames");

        Step(ui, 0, -50);
        EndTrackpad(ui);
        Assert.AreEqual(RefreshVisualizerState.Refreshing, probe.Node.State);
        Settle(ui);
        Allocations.AssertNone(30, _ => ui.AdvanceTime(TimeSpan.FromMilliseconds(16)), "spinning frames");
    }

    /// <summary>A pull to refresh around a list, itself in a page that scrolls; the list's first item swipes across when asked.</summary>
    private static UITest MountInPage(Probe probe, out ScrollViewNode page, bool swipingItem = false)
    {
        ScrollViewNode pageNode = null!;
        UITest ui = UITest.Mount(() =>
        {
            Node first = Stack().Height(50);
            if (swipingItem)
                first = first.Draggable(_ => probe.Swipes++, axis: Orientation.Horizontal, pointers: DragPointers.Touch);
            probe.List = ScrollView(Column(first, Stack().Height(600)).AlignItems(Align.Stretch));
            probe.Node = PullToRefreshUI.PullToRefresh(probe.List, e =>
                {
                    probe.Requests++;
                    if (probe.Defer)
                        probe.Deferrals.Add(e.GetDeferral());
                })
                .OnRefreshStateChanged(e => probe.States.Add(e.NewState))
                .Width(Size)
                .Height(Size);
            return (pageNode = ScrollView(Column(probe.Node, Stack().Height(400)))).Width(Size).Height(Size + 50);
        }, new Size(300, 300));
        page = pageNode;
        return ui;
    }

    [TestMethod]
    public void APushAtTheListsFarEndGoesToThePageAround()
    {
        Probe probe = new();
        using UITest ui = MountInPage(probe, out ScrollViewNode page);
        probe.List.ScrollTo(0, 10000);
        ui.RunUntilIdle();

        // The list is at its end: a finger pushing up is not the pull's (a pull down), so the page scrolls.
        ui.Window.TouchDown(new Point(100, 150));
        ui.Window.TouchMove(new Point(100, 130));
        ui.Window.TouchMove(new Point(100, 90));
        ui.Window.TouchUp(new Point(100, 90));
        ui.RunUntilIdle();
        Assert.AreEqual(60, page.ScrollOffset.Y, 1f);
        Assert.AreEqual(0, probe.Requests);
        Assert.IsEmpty(probe.States);
    }

    [TestMethod]
    public void APullOverAnItemWithItsOwnHorizontalDragRefreshes()
    {
        Probe probe = new();
        using UITest ui = MountInPage(probe, out _, swipingItem: true);

        ui.Window.TouchDown(new Point(100, 30));
        for (int y = 40; y <= 140; y += 10)
            ui.Window.TouchMove(new Point(100, y));
        ui.RunUntilIdle();
        Assert.AreEqual(RefreshVisualizerState.Pending, probe.Node.State);
        ui.Window.TouchUp(new Point(100, 140));
        ui.RunUntilIdle();
        Assert.AreEqual(1, probe.Requests);
        Assert.AreEqual(0, probe.Swipes, "The item's own drag does not take the pull.");
    }

    [TestMethod]
    public void AFingerPanningTheListPastItsStartShowsPeekingFromItsOverscroll()
    {
        Probe probe = new();
        using UITest ui = Mount(probe);
        ui.Platform.TouchOverscroll = TouchOverscroll.Bounce;
        probe.List.ScrollTo(0, 60);
        ui.RunUntilIdle();

        // The finger started away from the start: the list keeps it, pans to the start and bounces past it.
        ui.Window.TouchDown(new Point(Centre.X, 60));
        for (int y = 70; y <= 160; y += 10)
            ui.Window.TouchMove(new Point(Centre.X, y));
        ui.RunUntilIdle();
        Assert.IsLessThan(0, probe.List.Overscroll.Y, "The list is pulled past its start.");
        Assert.AreEqual(RefreshVisualizerState.Peeking, probe.Node.State);
        Assert.IsGreaterThan(0, probe.Node.InteractionRatio);
        Assert.AreEqual(0, probe.Requests);

        // Let go: the list springs back and the peek ends, without a refresh.
        ui.Window.TouchUp(new Point(Centre.X, 160));
        Settle(ui);
        Assert.AreEqual(RefreshVisualizerState.Idle, probe.Node.State);
        Assert.AreEqual(0, probe.Requests);
    }

    [TestMethod]
    public void ItemsARefreshAtTheTopBringsShowWithoutScrollingToThem()
    {
        Signal<int[]> items = new([3, 4, 5, 6, 7, 8]);
        ListNode<int, int> list = null!;
        List<RefreshDeferral> deferrals = [];
        using UITest ui = UITest.Mount(() =>
        {
            list = List(() => items.Value, static i => i, static i => Stack(Text($"Message {i}")).Height(50));
            return Column(PullToRefreshUI.PullToRefresh(list, e => deferrals.Add(e.GetDeferral())).Width(Size).Height(Size)).Padding(Inset);
        }, new Size(300, 300));

        Trackpad(ui, 0, -120);
        Assert.HasCount(1, deferrals);

        // The refresh brings items before the first: a list at its very top shows them (Fuju's List keeps its place only below the top).
        items.Value = [1, 2, .. items.Value];
        deferrals[0].Complete();
        Settle(ui);
        Assert.AreEqual(0, list.FirstVisibleIndex);
        Assert.AreEqual(0, list.ScrollOffset.Y);
        Assert.IsNotNull(ui.TryFind(n => n is TextNode t && t.Content == "Message 1"), "The first of the new items is shown.");
    }

    /// <summary>Whether a pixel within a rectangle (window coordinates) is close to a colour.</summary>
    private static bool Shows(UITest ui, Image image, Rect area, Color color)
    {
        float scale = ui.Window.Scale;
        Pixel wanted = Pixel.Of(color);
        for (int y = (int)(area.Y * scale); y < (int)(area.Bottom * scale); y++)
        {
            for (int x = (int)(area.X * scale); x < (int)(area.Right * scale); x++)
            {
                if (x >= 0 && y >= 0 && x < image.Width && y < image.Height && Pixel.Distance(image[x, y], wanted) <= 24)
                    return true;
            }
        }

        return false;
    }
}
