using Fuju.Accessibility;
using Fuju.Platform;
using Fuju.Testing;
using static Fuju.UI;

namespace Fuju.FlipView.Tests;

[TestClass]
[DoNotParallelize]
public sealed class FlipViewTests
{
    private const float Width = 200;
    private const float Height = 120;
    private const float Inset = 20; // The page's padding: where the flip view's top-left corner is in the window.

    private static UITest MountFlipView(Signal<int> index, int count = 5, Orientation orientation = Orientation.Horizontal,
        LayoutDirection direction = LayoutDirection.LeftToRight, Action<int>? setIndex = null, Signal<IReadOnlyList<int>>? items = null)
    {
        int[] numbers = Enumerable.Range(0, count).ToArray();
        return UITest.Mount(() =>
        {
            FlipViewNode flip = FlipViewUI.FlipView(
                    () => items?.Value ?? numbers,
                    () => index.Value,
                    setIndex ?? (i => index.Value = i),
                    static n => Text($"Item {n}").TestId($"item-{n}"),
                    orientation)
                .Width(Width)
                .Height(Height)
                .AccessibleName("Photos")
                .TestId("flip");
            return Column(flip).Padding(Inset).Direction(direction);
        }, new Size(300, 200));
    }

    private static FlipViewNode Flip(UITest ui) => (FlipViewNode)ui.FindByTestId("flip");

    private static Point Centre => new(Inset + (Width / 2), Inset + (Height / 2));

    /// <summary>Where an item's node is, from the flip view's top-left corner.</summary>
    private static Point ItemPosition(UITest ui, int item)
    {
        Rect bounds = ui.FindByTestId($"item-{item}").BoundsInWindow;
        Rect flip = Flip(ui).BoundsInWindow;
        return new Point(bounds.X - flip.X, bounds.Y - flip.Y);
    }

    private static void Drag(UITest ui, Point from, float dx, float dy, int steps = 6)
    {
        ui.Window.Move(from);
        ui.Window.Down(from);
        for (int i = 1; i <= steps; i++)
            ui.Window.Move(new Point(from.X + (dx * i / steps), from.Y + (dy * i / steps)));
        ui.Window.Up(new Point(from.X + dx, from.Y + dy));
        ui.RunUntilIdle();
    }

    [TestMethod]
    public void ThePointerShowsTheButtonsWhichFlipAndHideAfterThreeSeconds()
    {
        Signal<int> index = new(0);
        using UITest ui = MountFlipView(index);
        FlipViewNode flip = Flip(ui);
        Assert.IsFalse(flip.PreviousButton.IsVisible || flip.NextButton.IsVisible, "Hidden until the pointer comes.");

        ui.Window.Move(Centre);
        ui.RunUntilIdle();
        Assert.IsFalse(flip.PreviousButton.IsVisible, "Nothing before the first item.");
        Assert.IsTrue(flip.NextButton.IsVisible);
        Rect next = flip.NextButton.BoundsInWindow;
        Assert.AreEqual(new Rect(Inset + Width - 1 - 16, Inset + ((Height - 38) / 2), 16, 38), next);

        ui.Window.Click(new Point(next.X + 8, next.Y + 19));
        ui.RunAnimations();
        Assert.AreEqual(1, index.Value);
        Assert.IsTrue(flip.PreviousButton.IsVisible);

        ui.Window.Click(new Point(flip.PreviousButton.BoundsInWindow.X + 8, next.Y + 19));
        ui.RunAnimations();
        Assert.AreEqual(0, index.Value);

        ui.Window.Move(new Point(Centre.X, Centre.Y + 10));
        ui.AdvanceTime(TimeSpan.FromMilliseconds(2900));
        Assert.IsTrue(flip.NextButton.IsVisible, "Still within the three seconds.");
        ui.AdvanceTime(TimeSpan.FromMilliseconds(200));
        Assert.IsFalse(flip.NextButton.IsVisible, "Gone three seconds after the pointer last moved.");
    }

    [TestMethod]
    public void AFlipToANeighbourSlidesAndAJumpShowsTheItemAtOnce()
    {
        Signal<int> index = new(0);
        using UITest ui = MountFlipView(index);

        index.Value = 1;
        ui.AdvanceTime(TimeSpan.FromMilliseconds(48));
        float x = ItemPosition(ui, 1).X;
        Assert.IsTrue(x > 0 && x < Width, $"Mid-flip, the next item is coming in from the end edge: {x}.");
        Assert.IsTrue(ItemPosition(ui, 0).X < 0, "The first is leaving towards the start.");
        ui.RunAnimations();
        Assert.AreEqual(new Point(0, 0), ItemPosition(ui, 1));

        index.Value = 4;
        ui.RunUntilIdle();
        Assert.AreEqual(new Point(0, 0), ItemPosition(ui, 4), "A jump of more than one item is not animated.");
        Assert.AreEqual(4, Flip(ui).SelectedIndex);
    }

    [TestMethod]
    public void TheKeyboardFlipsWithEveryArrowPageAndHomeAndEnd()
    {
        Signal<int> index = new(0);
        using UITest ui = MountFlipView(index);
        ui.Tab();
        ui.Expect("flip").IsFocused();
        Assert.IsTrue(Flip(ui).NextButton.IsVisible, "Keyboard focus shows the buttons.");

        ui.Press(Key.ArrowRight);
        Assert.AreEqual(1, index.Value);
        ui.Press(Key.ArrowDown);
        Assert.AreEqual(2, index.Value);
        ui.Press(Key.ArrowUp);
        Assert.AreEqual(1, index.Value);
        ui.Press(Key.ArrowLeft);
        Assert.AreEqual(0, index.Value);
        Assert.IsTrue(ui.Window.Press(Key.ArrowLeft), "Pushing against the first item is still handled.");
        Assert.AreEqual(0, index.Value);
        ui.Press(Key.PageDown);
        Assert.AreEqual(1, index.Value);
        ui.Press(Key.PageUp);
        Assert.AreEqual(0, index.Value);
        ui.Press(Key.End);
        Assert.AreEqual(4, index.Value);
        ui.Press(Key.Home);
        Assert.AreEqual(0, index.Value);
    }

    [TestMethod]
    public void DraggingPastHalfwayFlipsAndShortOfItSnapsBack()
    {
        Signal<int> index = new(2);
        using UITest ui = MountFlipView(index);

        Drag(ui, Centre, -Width * 0.3f, 0);
        Assert.AreEqual(2, index.Value);
        ui.RunAnimations();
        Assert.AreEqual(new Point(0, 0), ItemPosition(ui, 2), "Short of halfway, the item settles back.");

        Drag(ui, Centre, -Width * 0.6f, 0);
        Assert.AreEqual(3, index.Value, "Dragged towards the start, the next item comes in.");
        ui.RunAnimations();
        Assert.AreEqual(new Point(0, 0), ItemPosition(ui, 3));

        Drag(ui, Centre, Width * 2.5f, 0, steps: 10);
        Assert.AreEqual(2, index.Value, "A drag flips one item at most.");
    }

    [TestMethod]
    public void TheItemsFollowTheDragAndAFlickFinishesTheFlip()
    {
        Signal<int> index = new(1);
        using UITest ui = MountFlipView(index);

        ui.Window.Move(Centre);
        ui.Window.Down(Centre);
        ui.Window.Move(new Point(Centre.X - 20, Centre.Y));
        ui.Window.Move(new Point(Centre.X - 40, Centre.Y));
        ui.RunUntilIdle();
        Assert.AreEqual(-40, ItemPosition(ui, 1).X, 1);
        Assert.AreEqual(Width - 40, ItemPosition(ui, 2).X, 1);

        // 40 px more in 48 ms: a flick, well short of halfway.
        ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
        ui.Window.Move(new Point(Centre.X - 60, Centre.Y));
        ui.AdvanceTime(TimeSpan.FromMilliseconds(32));
        ui.Window.Move(new Point(Centre.X - 80, Centre.Y));
        ui.Window.Up(new Point(Centre.X - 80, Centre.Y));
        ui.RunAnimations();
        Assert.AreEqual(2, index.Value);
        Assert.AreEqual(new Point(0, 0), ItemPosition(ui, 2));
    }

    [TestMethod]
    public void LettingGoSelectsTheItemInTheReleaseItselfWithoutAFrameBetween()
    {
        Signal<int> index = new(0);
        using UITest ui = MountFlipView(index);

        ui.Window.Move(Centre);
        ui.Window.Down(Centre);
        ui.Window.Move(new Point(Centre.X - 60, Centre.Y));
        ui.Window.Move(new Point(Centre.X - 150, Centre.Y));
        ui.Window.Up(new Point(Centre.X - 150, Centre.Y));
        Assert.AreEqual(1, index.Value, "A drag.");
        Assert.AreEqual(1, Flip(ui).SelectedIndex);
        ui.RunAnimations();
        Assert.AreEqual(new Point(0, 0), ItemPosition(ui, 1));

        Swipe(ui, 0);
        Assert.AreEqual(2, index.Value, "A trackpad's swipe.");
        ui.RunAnimations();
        Assert.AreEqual(new Point(0, 0), ItemPosition(ui, 2));
    }

    [TestMethod]
    public void AFlipViewRemovedDuringADragSelectsNothing()
    {
        Signal<int> index = new(0);
        Signal<bool> shown = new(true);
        using UITest ui = UITest.Mount(() => Column(Show(() => shown.Value, () => FlipViewUI.FlipView(
                () => new[] { 0, 1, 2 }, () => index.Value, i => index.Value = i, static n => Text($"Item {n}"))
            .Width(Width).Height(Height).TestId("flip"))).Padding(Inset), new Size(300, 200));

        ui.Window.Move(Centre);
        ui.Window.Down(Centre);
        ui.Window.Move(new Point(Centre.X - 60, Centre.Y));
        ui.Window.Move(new Point(Centre.X - 150, Centre.Y));
        ui.RunUntilIdle();
        shown.Value = false;
        ui.RunUntilIdle();
        ui.Window.Up(new Point(Centre.X - 150, Centre.Y));
        ui.RunUntilIdle();
        Assert.AreEqual(0, index.Value);
    }

    [TestMethod]
    public void AFingerSwipesAndHidesTheButtons()
    {
        Signal<int> index = new(0);
        using UITest ui = MountFlipView(index);
        ui.Window.Move(Centre);
        ui.RunUntilIdle();
        Assert.IsTrue(Flip(ui).NextButton.IsVisible);

        ui.Window.TouchDown(Centre);
        ui.RunUntilIdle();
        Assert.IsFalse(Flip(ui).NextButton.IsVisible, "A touch hides the buttons at once.");
        ui.Window.TouchMove(new Point(Centre.X - 25, Centre.Y));
        ui.Window.TouchMove(new Point(Centre.X - 150, Centre.Y));
        ui.Window.TouchUp(new Point(Centre.X - 150, Centre.Y));
        ui.RunAnimations();
        Assert.AreEqual(1, index.Value);
    }

    [TestMethod]
    public void ATrackpadSwipeLetGoAtSpeedFlicksToTheNextItemAndOneLetGoAtRestSettlesBack()
    {
        Signal<int> index = new(0);
        using UITest ui = MountFlipView(index);

        // 45 pixels is short of half an item, but over a few frames it is faster than the flick speed (ScrollEventArgs.Velocity).
        Swipe(ui, 0);
        ui.RunAnimations();
        Assert.AreEqual(1, index.Value, "Let go at speed.");

        index.Value = 0;
        ui.RunAnimations();
        Swipe(ui, 300); // The fingers rested before lifting.
        ui.RunAnimations();
        Assert.AreEqual(0, index.Value, "Let go at rest.");
    }

    private static void Swipe(UITest ui, int restMilliseconds)
    {
        ui.Window.Scroll(new ScrollEvent(Centre, 0, 0) { IsPrecise = true, Phase = ScrollPhase.Began });
        for (int i = 0; i < 3; i++)
        {
            ui.Window.Wait(TimeSpan.FromMilliseconds(10));
            ui.Window.Scroll(new ScrollEvent(Centre, 15, 0) { IsPrecise = true, Phase = ScrollPhase.Changed });
        }

        ui.Window.Wait(TimeSpan.FromMilliseconds(restMilliseconds));
        ui.Window.Scroll(new ScrollEvent(Centre, 0, 0) { IsPrecise = true, Phase = ScrollPhase.Ended });
    }

    [TestMethod]
    public void ATrackpadSwipePansAndSettlesWhileTheWheelFlipsANotchAtATime()
    {
        Signal<int> index = new(0);
        using UITest ui = MountFlipView(index);

        ui.Window.Scroll(new ScrollEvent(Centre, 0, 0) { IsPrecise = true, Phase = ScrollPhase.Began });
        ui.Window.Scroll(new ScrollEvent(Centre, -20, 0) { IsPrecise = true, Phase = ScrollPhase.Changed });
        for (int i = 0; i < 3; i++)
            ui.Window.Scroll(new ScrollEvent(Centre, 40, 0) { IsPrecise = true, Phase = ScrollPhase.Changed });
        ui.RunUntilIdle();
        Assert.AreEqual(new Point(0, 0), ItemPosition(ui, 0), "A swipe that first heads before the first item goes on to the containers around.");
        ui.Window.Scroll(new ScrollEvent(Centre, 0, 0) { IsPrecise = true, Phase = ScrollPhase.Ended });
        ui.RunUntilIdle();

        ui.Window.Scroll(new ScrollEvent(Centre, 0, 0) { IsPrecise = true, Phase = ScrollPhase.Began });
        for (int i = 0; i < 6; i++)
            ui.Window.Scroll(new ScrollEvent(Centre, 20, 2) { IsPrecise = true, Phase = ScrollPhase.Changed });
        ui.RunUntilIdle();
        Assert.AreEqual(-120, ItemPosition(ui, 0).X, 1, "The items follow the fingers.");
        ui.Window.Scroll(new ScrollEvent(Centre, 0, 0) { IsPrecise = true, Phase = ScrollPhase.Ended });
        ui.RunAnimations();
        Assert.AreEqual(1, index.Value);

        ui.Window.Scroll(Centre, 0, 40, precise: false);
        ui.RunUntilIdle();
        Assert.AreEqual(2, index.Value);
        ui.Window.Scroll(Centre, 0, 40, precise: false);
        ui.RunUntilIdle();
        Assert.AreEqual(2, index.Value, "A notch right after the last one in the same direction is the same flick.");
        ui.AdvanceTime(TimeSpan.FromMilliseconds(300));
        ui.Window.Scroll(Centre, 0, 40, precise: false);
        ui.RunUntilIdle();
        Assert.AreEqual(3, index.Value, "After a pause, the next notch flips again.");
        ui.Window.Scroll(Centre, 0, -40, precise: false);
        ui.RunUntilIdle();
        Assert.AreEqual(2, index.Value, "So does one the other way, at once.");
    }

    [TestMethod]
    public void TheBoundIndexDecidesWhatIsShown()
    {
        Signal<int> index = new(0);
        Signal<IReadOnlyList<int>> items = new([0, 1, 2, 3, 4]);
        using UITest ui = MountFlipView(index, items: items, setIndex: i =>
        {
            if (i != 3)
                index.Value = i; // The application refuses the fourth item.
        });

        ui.Tab();
        ui.Press(Key.ArrowRight);
        ui.Press(Key.ArrowRight);
        Assert.AreEqual(2, Flip(ui).SelectedIndex);
        ui.Press(Key.ArrowRight);
        ui.RunAnimations();
        Assert.AreEqual(2, Flip(ui).SelectedIndex, "Refused: it stays.");
        Assert.AreEqual(new Point(0, 0), ItemPosition(ui, 2));

        index.Value = 9;
        ui.RunUntilIdle();
        Assert.AreEqual(4, Flip(ui).SelectedIndex, "Past the end shows the last item.");
        items.Value = [0, 1];
        ui.RunAnimations();
        Assert.AreEqual(1, Flip(ui).SelectedIndex, "Fewer items: the last one.");
        Assert.AreEqual(new Point(0, 0), ItemPosition(ui, 1));
        items.Value = [];
        ui.RunUntilIdle();
        Assert.AreEqual(-1, Flip(ui).SelectedIndex);
        Assert.AreEqual(0, ui.FindAccessible(SemanticRole.ListBox).Children.Count(e => e.Role == SemanticRole.ListBoxOption));
    }

    [TestMethod]
    public void ItemsChangingDuringADragEndItWhereTheIndexIs()
    {
        Signal<int> index = new(4);
        Signal<IReadOnlyList<int>> items = new([0, 1, 2, 3, 4]);
        using UITest ui = MountFlipView(index, items: items);

        ui.Window.Move(Centre);
        ui.Window.Down(Centre);
        ui.Window.Move(new Point(Centre.X + 30, Centre.Y));
        ui.Window.Move(new Point(Centre.X + 60, Centre.Y));
        ui.RunUntilIdle();
        items.Value = [0, 1];
        ui.RunUntilIdle();
        ui.Window.Move(new Point(Centre.X + 120, Centre.Y));
        ui.Window.Up(new Point(Centre.X + 120, Centre.Y));
        ui.RunAnimations();
        Assert.AreEqual(1, Flip(ui).SelectedIndex);
        Assert.AreEqual(new Point(0, 0), ItemPosition(ui, 1));

        ui.Window.Down(Centre);
        ui.Window.Move(new Point(Centre.X + 60, Centre.Y));
        items.Value = [];
        ui.RunUntilIdle();
        ui.Window.Up(new Point(Centre.X + 60, Centre.Y));
        ui.RunAnimations();
        Assert.AreEqual(-1, Flip(ui).SelectedIndex);
    }

    [TestMethod]
    public void RightToLeftMirrorsTheItemsTheButtonsTheDragAndTheHorizontalArrows()
    {
        Signal<int> index = new(1);
        using UITest ui = MountFlipView(index, direction: LayoutDirection.RightToLeft);
        FlipViewNode flip = Flip(ui);
        Rect bounds = flip.BoundsInWindow;
        Point centre = new(bounds.X + (Width / 2), bounds.Y + (Height / 2));
        ui.Window.Move(centre);
        ui.RunUntilIdle();
        Assert.AreEqual(bounds.X + Width - 1 - 16, flip.PreviousButton.BoundsInWindow.X, "Previous is at the start edge: the right.");
        Assert.AreEqual(bounds.X + 1, flip.NextButton.BoundsInWindow.X);

        Drag(ui, centre, Width * 0.6f, 0);
        Assert.AreEqual(2, index.Value, "Dragged towards the right, the next item comes in from the left.");
        ui.RunAnimations();

        ui.Tab();
        ui.Press(Key.ArrowLeft);
        Assert.AreEqual(3, index.Value, "Left goes towards the end edge.");
        ui.Press(Key.ArrowRight);
        Assert.AreEqual(2, index.Value);
        ui.Press(Key.ArrowDown);
        Assert.AreEqual(3, index.Value, "Up and down are not mirrored.");

        index.Value = 4;
        ui.AdvanceTime(TimeSpan.FromMilliseconds(48));
        Assert.IsTrue(ItemPosition(ui, 4).X < 0, "The next item comes in from the left.");
    }

    [TestMethod]
    public void AVerticalFlipViewStacksItsItemsAndButtons()
    {
        Signal<int> index = new(1);
        using UITest ui = MountFlipView(index, orientation: Orientation.Vertical);
        FlipViewNode flip = Flip(ui);
        ui.Window.Move(Centre);
        ui.RunUntilIdle();
        Assert.AreEqual(new Rect(Inset + ((Width - 38) / 2), Inset + 1, 38, 16), flip.PreviousButton.BoundsInWindow);
        Assert.AreEqual(new Rect(Inset + ((Width - 38) / 2), Inset + Height - 1 - 16, 38, 16), flip.NextButton.BoundsInWindow);

        Drag(ui, Centre, 0, -Height * 0.6f);
        Assert.AreEqual(2, index.Value);
        ui.RunAnimations();
        Assert.AreEqual(new Point(0, 0), ItemPosition(ui, 2));
        Drag(ui, Centre, -Width * 0.6f, 0);
        Assert.AreEqual(2, index.Value, "Across the axis, nothing flips.");

        ui.Tab();
        ui.Press(Key.ArrowUp);
        Assert.AreEqual(1, index.Value);
        ui.Press(Key.ArrowRight);
        Assert.AreEqual(2, index.Value);
    }

    [TestMethod]
    public void AssistiveTechnologySeesTheItemShownAndTheButtons()
    {
        Signal<int> index = new(2);
        using UITest ui = MountFlipView(index);
        ui.Window.Move(Centre);
        ui.RunUntilIdle();

        AccessibleElement list = ui.FindAccessible(SemanticRole.ListBox, "Photos");
        Assert.AreEqual("flip view", list.RoleDescription);
        AccessibleElement[] options = list.DescendantsAndSelf().Where(e => e.Role == SemanticRole.ListBoxOption).ToArray();
        Assert.AreEqual(1, options.Length, "Only the item shown, as WinUI's peer exposes it.");
        Assert.AreEqual(true, options[0].Selected);
        Assert.AreEqual(3, options[0].PositionInSet);
        Assert.AreEqual(5, options[0].SizeOfSet);

        AccessibleElement next = ui.FindAccessible(SemanticRole.Button, "Next");
        ui.FindAccessible(SemanticRole.Button, "Previous");
        ui.PerformAccessibilityAction(next, SemanticAction.Click);
        Assert.AreEqual(3, index.Value);
        ui.RunAnimations();
        options = ui.FindAccessible(SemanticRole.ListBox).DescendantsAndSelf().Where(e => e.Role == SemanticRole.ListBoxOption).ToArray();
        Assert.AreEqual(1, options.Length);
        Assert.AreEqual(4, options[0].PositionInSet);
        ui.Audit();
    }

    [TestMethod]
    public void FlippingAndDraggingAllocateNothing()
    {
        Signal<int> index = new(1);
        using UITest ui = MountFlipView(index);

        ui.Window.Move(Centre);
        ui.Window.Down(Centre);
        Allocations.AssertNone(20, i =>
        {
            ui.Window.Move(new Point(Centre.X - (i % 4 * 10), Centre.Y));
            ui.Window.Frame();
        }, "frames of a drag");
        ui.Window.Up(Centre);
        ui.RunAnimations();

        index.Value = 2;
        ui.RunUntilIdle();
        Allocations.AssertNone(4, _ => ui.Window.Frame(), "mid-flip frames");
        float x = ItemPosition(ui, 2).X;
        Assert.IsTrue(x > 0 && x < Width, "The measured frames were mid-flip.");
    }

    private static UITest MountInScrollView(Signal<int> index, out ScrollViewNode scroll)
    {
        ScrollViewNode view = null!;
        UITest ui = UITest.Mount(() => view = ScrollView(Column(
            FlipViewUI.FlipView(() => new[] { 0, 1, 2, 3, 4 }, () => index.Value, i => index.Value = i,
                    static n => Text($"Item {n}").TestId($"item-{n}"))
                .Width(Width).Height(Height).AccessibleName("Photos").TestId("flip"),
            Stack().Height(600))).Height(Height + 2 * Inset), new Size(300, Height + 2 * Inset));
        scroll = view;
        return ui;
    }

    [TestMethod]
    public void AVerticalTouchDragScrollsThePageInsteadOfFlipping()
    {
        Signal<int> index = new(1);
        using UITest ui = MountInScrollView(index, out ScrollViewNode scroll);

        ui.Swipe(ui.FindByTestId("flip"), 0, -40);
        ui.RunAnimations();

        Assert.IsGreaterThan(0f, scroll.ScrollOffset.Y);
        Assert.AreEqual(1, index.Value);
    }

    [TestMethod]
    public void AClickSurvivesASmallMouseMove()
    {
        Signal<int> index = new(1);
        int clicks = 0;
        using UITest ui = UITest.Mount(() => Column(
            FlipViewUI.FlipView(() => new[] { 0, 1, 2 }, () => index.Value, i => index.Value = i,
                    n => Button($"Item {n}", () => clicks++).TestId($"item-{n}").Width(Width).Height(Height))
                .Width(Width).Height(Height).TestId("flip")).Padding(Inset), new Size(300, 200));

        ui.Window.Move(Centre);
        ui.Window.Down(Centre);
        ui.Window.Move(new Point(Centre.X + 2, Centre.Y + 1));
        ui.Window.Up(new Point(Centre.X + 2, Centre.Y + 1));
        ui.RunAnimations();

        Assert.AreEqual(1, clicks);
        Assert.AreEqual(1, index.Value);
    }

    [TestMethod]
    public void WhatItIsCalledFollowsTheLanguage()
    {
        var locale = new Signal<UiLocale>(new UiLocale("en"));
        using UITest ui = UITest.Mount(() => Column(FlipViewUI.FlipView(() => new[] { "A", "B" }, static () => 0, static _ => { }, static s => Text(s))
            .Width(200).Height(100)).Provide(UiLocale.Key, locale));
        Assert.AreEqual("flip view", ui.FindAccessible(SemanticRole.ListBox).RoleDescription);
        locale.Value = new UiLocale("zh-Hans");
        ui.RunUntilIdle();
        Assert.AreEqual("翻转视图", ui.FindAccessible(SemanticRole.ListBox).RoleDescription);
    }
}
