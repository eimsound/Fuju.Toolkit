using System.Globalization;
using System.Text;

namespace Fuju.Rating;

/// <summary>
/// What a rating reports to assistive technology. Replace <see cref="Current"/> with an instance that sets the strings to
/// translate; the others keep their English wording. Open ratings take the new strings the next time they describe
/// themselves.
/// </summary>
public sealed class RatingStrings
{
    private readonly CompositeFormat _rating = CompositeFormat.Parse("Rating, {0} of {1}");
    private readonly CompositeFormat _placeholder = CompositeFormat.Parse("Community Rating, {0} of {1}");

    /// <summary>The strings in use.</summary>
    public static RatingStrings Current { get; set; } = new();

    /// <summary>The value read for a rating that is set, with the rating as <c>{0}</c> and the number of stars as <c>{1}</c> (<c>"Rating, {0} of {1}"</c>).</summary>
    public string Rating
    {
        get => _rating.Format;
        init => _rating = CompositeFormat.Parse(value);
    }

    /// <summary>The value read while no rating is set and a placeholder shows, with the placeholder as <c>{0}</c> and the number of stars as <c>{1}</c> (<c>"Community Rating, {0} of {1}"</c>).</summary>
    public string Placeholder
    {
        get => _placeholder.Format;
        init => _placeholder = CompositeFormat.Parse(value);
    }

    /// <summary>The value read while no rating is set and no placeholder shows (<c>"Rating Unset"</c>).</summary>
    public string Unset { get; init; } = "Rating Unset";

    /// <summary>What a screen reader calls the control (<c>"Rating Slider"</c>).</summary>
    public string RoleDescription { get; init; } = "Rating Slider";

    internal string FormatRating(double rating, int maxRating) =>
        string.Format(CultureInfo.CurrentCulture, _rating, rating, maxRating);

    internal string FormatPlaceholder(double placeholder, int maxRating) =>
        string.Format(CultureInfo.CurrentCulture, _placeholder, placeholder, maxRating);
}
