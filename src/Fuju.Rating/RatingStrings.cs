using System.Text;

namespace Fuju.Rating;

/// <summary>
/// What a rating reports to assistive technology.
/// They follow the interface language. An application changes one string by adding <c>Fuju.Rating.</c> and its name to
/// its own <c>FujuStrings</c> table, or all of them by setting <see cref="Current"/>.
/// </summary>
public sealed class RatingStrings
{
    private readonly CompositeFormat? _rating;
    private readonly CompositeFormat? _placeholder;

    private static readonly ComponentStrings<RatingStrings> s_strings = new(static locale => new RatingStrings(locale));
    private readonly ComponentText.Snapshot _text;

    /// <summary>A table of the application's own. The strings its initializer leaves out keep their English wording.</summary>
    public RatingStrings()
    {
    }

    private RatingStrings(UiLocale locale) => _text = ComponentText.For(locale);

    /// <summary>
    /// The strings in use: the component's translation for the subtree that reads them, following a change of language.
    /// Setting a table replaces them for every language, in what is already open too.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static RatingStrings Current
    {
        get => s_strings.Current;
        set => s_strings.Current = value;
    }

    /// <summary>Goes back to the component's translations after a table was set.</summary>
    public static void UseLocale() => s_strings.UseLocale();

    internal static RatingStrings At(Node node) => s_strings.At(node);

    /// <summary>The value read for a rating that is set, with the rating as <c>{0}</c> and the number of stars as <c>{1}</c> (<c>"Rating, {0} of {1}"</c>).</summary>
    public string Rating
    {
        get => _rating?.Format ?? _text.Rating("{0}", "{1}");
        init => _rating = CompositeFormat.Parse(value);
    }

    /// <summary>The value read while no rating is set and a placeholder shows, with the placeholder as <c>{0}</c> and the number of stars as <c>{1}</c> (<c>"Community Rating, {0} of {1}"</c>).</summary>
    public string Placeholder
    {
        get => _placeholder?.Format ?? _text.Placeholder("{0}", "{1}");
        init => _placeholder = CompositeFormat.Parse(value);
    }

    /// <summary>The value read while no rating is set and no placeholder shows (<c>"Rating Unset"</c>).</summary>
    public string Unset { get => field ?? _text.Unset; init; }

    /// <summary>What a screen reader calls the control (<c>"Rating Slider"</c>).</summary>
    public string RoleDescription { get => field ?? _text.RoleDescription; init; }

    internal string FormatRating(double rating, int maxRating, UiLocale locale)
    {
        (string value, string stars) = (locale.FormatNumber(rating, "0.##"), locale.FormatNumber(maxRating, "0"));
        return _rating is { } format ? string.Format(null, format, value, stars) : _text.Rating(value, stars);
    }

    internal string FormatPlaceholder(double placeholder, int maxRating, UiLocale locale)
    {
        (string value, string stars) = (locale.FormatNumber(placeholder, "0.##"), locale.FormatNumber(maxRating, "0"));
        return _placeholder is { } format ? string.Format(null, format, value, stars) : _text.Placeholder(value, stars);
    }
}
