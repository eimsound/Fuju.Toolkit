using Fuju.Accessibility;
using Fuju.Graphics;
using Fuju.Testing;
using Fuju.Theming;
using static Fuju.Rating.RatingUI;
using static Fuju.UI;

namespace Fuju.Rating.Tests;

[TestClass]
[DoNotParallelize]
public sealed class RatingTests
{
    private const float Pitch = 24; // A 16 px star and the 8 px after it.

    private static UITest MountRating(Signal<double?> stars, Func<RatingNode, RatingNode>? configure = null,
        LayoutDirection direction = LayoutDirection.LeftToRight)
    {
        return UITest.Mount(() =>
        {
            RatingNode rating = RatingUI.Rating(() => stars.Value, v => stars.Value = v).TestId("rating");
            return Column(configure is null ? rating : configure(rating)).Padding(20).Direction(direction);
        }, new Size(300, 100));
    }

    /// <summary>The centre of a star, counted from the start edge, in window coordinates.</summary>
    private static Point StarCentre(UITest ui, int index)
    {
        Node rating = ui.FindByTestId("rating");
        Point centre = UITest.CenterOf(rating);
        float left = centre.X - (rating.Bounds.Width / 2);
        float starsWidth = (5 * 16) + (4 * 8);
        float x = left + (index * Pitch) + 8;
        if (rating.IsRightToLeft)
            x = left + rating.Bounds.Width - (index * Pitch) - 8; // The stars start at the right edge, the caption after them.
        _ = starsWidth;
        return new Point(x, centre.Y);
    }

    private static void ClickStar(UITest ui, int index)
    {
        ui.Window.Click(StarCentre(ui, index));
        ui.RunUntilIdle();
    }

    private static UITest MountRatingInScrollView(Signal<double?> stars, out ScrollViewNode scroll)
    {
        ScrollViewNode view = null!;
        UITest ui = UITest.Mount(() => view = ScrollView(Column(
            RatingUI.Rating(() => stars.Value, v => stars.Value = v).TestId("rating"),
            Stack().Height(600))).Height(100), new Size(300, 100));
        scroll = view;
        return ui;
    }

    [TestMethod]
    public void AVerticalTouchDragInAScrollViewScrollsItAndLeavesTheRating()
    {
        Signal<double?> stars = new(null);
        using UITest ui = MountRatingInScrollView(stars, out ScrollViewNode scroll);

        ui.Swipe(ui.FindByTestId("rating"), 0, -40);

        Assert.IsGreaterThan(0f, scroll.ScrollOffset.Y);
        Assert.IsNull(stars.Value);
    }

    [TestMethod]
    public void AHorizontalTouchDragInAScrollViewSetsTheRatingAndDoesNotScroll()
    {
        Signal<double?> stars = new(null);
        using UITest ui = MountRatingInScrollView(stars, out ScrollViewNode scroll);

        ui.Swipe(ui.FindByTestId("rating"), 40, 0);

        Assert.AreEqual(0f, scroll.ScrollOffset.Y);
        Assert.IsNotNull(stars.Value);
    }

    [TestMethod]
    public void ClickingAStarSetsTheRatingAndClickingItAgainClearsIt()
    {
        Signal<double?> stars = new(null);
        using UITest ui = MountRating(stars);

        Assert.AreEqual(new Size(112, 32), ui.FindByTestId("rating").Bounds.Size);
        ClickStar(ui, 2);
        Assert.AreEqual(3.0, stars.Value);
        ClickStar(ui, 4);
        Assert.AreEqual(5.0, stars.Value);
        ClickStar(ui, 4);
        Assert.IsNull(stars.Value);
    }

    [TestMethod]
    public void WithClearingOffTheSameStarKeepsTheRatingAndHomeLeavesOneStar()
    {
        Signal<double?> stars = new(3);
        using UITest ui = MountRating(stars, r => r.ClearEnabled(false));

        ClickStar(ui, 2);
        Assert.AreEqual(3.0, stars.Value);
        ui.Press(Key.Home);
        Assert.AreEqual(1.0, stars.Value);
    }

    [TestMethod]
    public void DraggingOffTheStartOfTheStarsClearsTheRating()
    {
        Signal<double?> stars = new(4);
        using UITest ui = MountRating(stars);

        Point from = StarCentre(ui, 3);
        ui.Window.Move(from);
        ui.Window.Down(from);
        for (int i = 1; i <= 8; i++)
            ui.Window.Move(new Point(from.X - (i * 20), from.Y));
        ui.Window.Up(new Point(from.X - 160, from.Y));
        ui.RunUntilIdle();

        Assert.IsNull(stars.Value);
    }

    [TestMethod]
    public void TheKeyboardMovesTheRatingByWholeStars()
    {
        Signal<double?> stars = new(null);
        using UITest ui = MountRating(stars, r => r.InitialSetValue(2));
        ui.Tab();
        ui.Expect("rating").IsFocused();

        ui.Press(Key.ArrowRight);
        Assert.AreEqual(2.0, stars.Value, "The first key sets the initial rating.");
        ui.Press(Key.ArrowRight);
        Assert.AreEqual(3.0, stars.Value);
        ui.Press(Key.ArrowDown);
        Assert.AreEqual(2.0, stars.Value);
        ui.Press(Key.ArrowUp);
        Assert.AreEqual(3.0, stars.Value);
        ui.Press(Key.End);
        Assert.AreEqual(5.0, stars.Value);
        ui.Press(Key.ArrowRight);
        Assert.AreEqual(5.0, stars.Value, "Pushing against the top keeps the full rating.");
        ui.Press(Key.Home);
        Assert.IsNull(stars.Value);

        stars.Value = 3.5;
        ui.RunUntilIdle();
        ui.Press(Key.ArrowLeft);
        Assert.AreEqual(3.0, stars.Value, "A fraction is dropped before moving down.");
        stars.Value = 3.5;
        ui.RunUntilIdle();
        ui.Press(Key.ArrowRight);
        Assert.AreEqual(4.0, stars.Value);
    }

    [TestMethod]
    public void RightToLeftMirrorsTheStarsAndTheHorizontalArrows()
    {
        Signal<double?> stars = new(null);
        using UITest ui = MountRating(stars, r => r.Caption("A caption after the stars"), LayoutDirection.RightToLeft);
        Node rating = ui.FindByTestId("rating");
        Node caption = ui.FindByText("A caption after the stars");
        Assert.IsTrue(caption.BoundsInWindow.Right <= rating.BoundsInWindow.Right - 112, "The caption is on the stars' left.");

        ClickStar(ui, 1); // The second star from the right.
        Assert.AreEqual(2.0, stars.Value);
        ui.Press(Key.ArrowLeft);
        Assert.AreEqual(3.0, stars.Value, "Left goes towards the end edge.");
        ui.Press(Key.ArrowRight);
        Assert.AreEqual(2.0, stars.Value);
    }

    [TestMethod]
    public void AReadOnlyRatingIgnoresThePointerAndTheKeyboard()
    {
        Signal<double?> stars = new(2);
        using UITest ui = MountRating(stars, r => r.ReadOnly());

        ClickStar(ui, 4);
        ui.Press(Key.ArrowRight);
        Assert.AreEqual(2.0, stars.Value);
        AccessibleElement element = ui.FindAccessible(SemanticRole.Slider);
        Assert.IsTrue(element.IsReadOnly);
    }

    [TestMethod]
    public void AssistiveTechnologyReadsTheRatingAndCanChangeIt()
    {
        Signal<double?> stars = new(null);
        using UITest ui = MountRating(stars, r => r.Placeholder(3.5).Caption("(1,024)").AccessibleName("Your rating"));

        AccessibleElement element = ui.FindAccessible(SemanticRole.Slider);
        Assert.AreEqual("Rating Slider", element.RoleDescription);
        Assert.AreEqual("Community Rating, 3.5 of 5", element.Value);
        Assert.AreEqual(0, element.Minimum);
        Assert.AreEqual(5, element.Maximum);
        Assert.IsNull(ui.TryFind(n => n is TextNode t && ui.AccessibleElementOf(t)?.Node == t), "The caption is not read on its own.");

        ui.PerformAccessibilityAction(element, SemanticAction.Increment);
        Assert.AreEqual(1.0, stars.Value);
        element = ui.FindAccessible(SemanticRole.Slider);
        Assert.AreEqual("Rating, 1 of 5", element.Value);
        Assert.AreEqual(1, element.Number);

        ui.PerformAccessibilityAction(element, new SemanticActionRequest(SemanticAction.SetValue) { Number = 4 });
        Assert.AreEqual(4.0, stars.Value);
        ui.Audit();
    }

    [TestMethod]
    public void ARatingWithNothingToShowIsReadAsUnset()
    {
        using UITest ui = MountRating(new Signal<double?>(null));
        Assert.AreEqual("Rating Unset", ui.FindAccessible(SemanticRole.Slider).Value);
    }

    [TestMethod]
    public void TheStarsFillWithTheAccentUpToTheRatingAndPreviewUnderThePointer()
    {
        Signal<double?> stars = new(2);
        using UITest ui = MountRating(stars);
        Theme theme = ui.FindByTestId("rating").WindowHost!.Theme;
        Color accent = theme.Get(RatingTokens.SelectedForeground);

        Image image = ui.Capture();
        Assert.IsTrue(IsNear(Sample(ui, image, 1), accent), "The second star is filled.");
        Assert.IsFalse(IsNear(Sample(ui, image, 3), accent), "The fourth star is not.");

        ui.Window.Move(StarCentre(ui, 3));
        image = ui.Capture();
        Assert.IsTrue(IsNear(Sample(ui, image, 3), theme.Get(RatingTokens.PointerOverSelectedForeground)), "The pointer previews four stars.");

        ui.Window.Leave();
        image = ui.Capture();
        Assert.IsFalse(IsNear(Sample(ui, image, 3), accent), "Leaving ends the preview.");
    }

    [TestMethod]
    public void EveryThemeResolvesTheRatingsColours()
    {
        Signal<double?> stars = new(3);
        using UITest ui = MountRating(stars, r => r.Caption("Caption"));
        foreach (ThemeMode mode in new[] { ThemeMode.Light, ThemeMode.Dark, ThemeMode.HighContrast })
        {
            ui.SetThemeMode(mode);
            ui.RunAnimations();
            Image image = ui.Capture();
            Theme theme = ui.FindByTestId("rating").WindowHost!.Theme;
            Assert.IsTrue(IsNear(Sample(ui, image, 0), theme.Get(RatingTokens.SelectedForeground)), $"{mode}: {Sample(ui, image, 0)} {Pixel.Of(theme.Get(RatingTokens.SelectedForeground))}");
        }
    }

    [TestMethod]
    public void HoveringAcrossTheStarsAllocatesNothing()
    {
        Signal<double?> stars = new(2);
        using UITest ui = MountRating(stars);
        Point a = StarCentre(ui, 1), b = StarCentre(ui, 3);
        Allocations.AssertNone(20, i =>
        {
            ui.Window.Move(i % 2 == 0 ? a : b);
            ui.Window.Frame();
        }, "frames of the pointer moving across the stars");
    }

    private static Pixel Sample(UITest ui, Image image, int star)
    {
        Point p = StarCentre(ui, star);
        float scale = ui.Window.Scale;
        return image[(int)(p.X * scale), (int)(p.Y * scale)];
    }

    private static bool IsNear(Pixel pixel, Color color) => Pixel.Distance(pixel, Pixel.Of(color)) <= 24;
}
