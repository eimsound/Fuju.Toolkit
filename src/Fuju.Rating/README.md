# Fuju.Rating

A rating for [Fuju](https://github.com/eimsound/Fuju): a row of stars to read or set a rating, as WinUI's
`RatingControl`, in Fluent's style. Part of [Fuju.Toolkit](https://github.com/eimsound/Fuju.Toolkit).

```sh
dotnet add package Fuju.Rating --prerelease
```

```csharp
using Fuju;
using static Fuju.Rating.RatingUI;
using static Fuju.UI;

public sealed partial class Review : Component
{
    [State] public partial double? Stars { get; set; }

    protected override Node Build() =>
        Column(
            Rating(() => Stars, v => Stars = v)
                .Placeholder(4.2)            // shown while the user has not rated: others' average
                .Caption("1,024 ratings")
                .AccessibleName("Your rating"),
            Rating(3.5)                      // a rating that is only shown
        ).Gap(8);
}
```

- **The rating** is `null` while none is set, or from 1 to the number of stars (`maxRating`, 5 by default). A fraction
  set from code shows as part of a star; the user sets whole stars.
- **The pointer**: the stars up to the pointer preview the rating; a click sets it, and clicking the rating that is set,
  or dragging off the start of the stars, clears it (`.ClearEnabled(false)` keeps at least one star once set).
- **The keyboard**: the arrow keys move the rating by a star, `End` sets the full rating and `Home` clears it; while none
  is set, the first key sets `.InitialSetValue(...)` (1 by default).
- **Read-only**: `.ReadOnly()`, or `Rating(value)` for a rating that is only shown.
- **Accessibility**: a slider described as "Rating Slider", read as "Rating, 3 of 5"; give it a name with
  `.AccessibleName(...)`. What it reads follows the interface language, its numbers the region; a
  message such as `Fuju.Rating.RoleDescription` in the application's string table changes one of its texts and
  `RatingStrings.Current` all of them ([localisation](https://github.com/eimsound/Fuju/blob/main/docs/guide/localisation.md)).
- **Colours** follow Fluent's tokens (`RatingTokens`), in light, dark and high contrast, and it mirrors in right-to-left
  layout.
