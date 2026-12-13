using Fuju;
using Fuju.Fluent;
using Fuju.Rating;
using static Fuju.UI;

namespace Gallery;

/// <summary>The page of <c>Fuju.Rating</c>: a rating to set, with a placeholder and a caption, and ratings only shown.</summary>
public static class RatingPage
{
    /// <summary>Builds the page.</summary>
    public static Node Content() => new RatingDemo();
}

internal sealed partial class RatingDemo : Component
{
    [State] public partial double? Stars { get; set; }
    [State] public partial bool ClearEnabled { get; set; } = true;
    [State] public partial bool ReadOnly { get; set; }

    protected override Node Build() =>
        Column(
            Text("Rating").TextStyle(FluentTextStyles.Title),
            Text("A row of stars to read or set a rating. Click a star to rate, click it again or drag off the start to clear; the arrow keys, Home and End work once it has focus.")
                .Wrap()
                .TextStyle(FluentTextStyles.Body),

            Text("A rating to set").TextStyle(FluentTextStyles.Subtitle),
            RatingUI.Rating(() => Stars, v => Stars = v)
                .Placeholder(3.5)
                .Caption(() => Stars is { } s ? $"You rated {s}" : "3.5 on average")
                .ClearEnabled(() => ClearEnabled)
                .ReadOnly(() => ReadOnly)
                .AccessibleName("Your rating")
                .TestId("rating"),
            ToggleSwitch("Clearing", () => ClearEnabled, v => ClearEnabled = v),
            ToggleSwitch("Read-only", () => ReadOnly, v => ReadOnly = v),

            Text("Only shown").TextStyle(FluentTextStyles.Subtitle),
            RatingUI.Rating(4.5).Caption("4.5 of 5").AccessibleName("Average rating"),
            RatingUI.Rating(7, maxRating: 10).AccessibleName("Score out of ten"),
            RatingUI.Rating(2).Enabled(false).AccessibleName("Disabled rating"),
            RatingUI.Rating(3).Direction(LayoutDirection.RightToLeft).AccessibleName("Right to left")
        ).Gap(12).Padding(24);
}
