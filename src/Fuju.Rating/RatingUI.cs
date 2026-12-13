namespace Fuju.Rating;

/// <summary>The rating and its modifiers: <c>using static Fuju.Rating.RatingUI;</c>.</summary>
public static class RatingUI
{
    /// <summary>
    /// A rating: WinUI's <c>RatingControl</c>, a row of stars bound to a rating that may be unset:
    /// <c>Rating(() =&gt; Stars, v =&gt; Stars = v)</c>.
    /// </summary>
    /// <param name="value">Reads the rating, from 1 to <paramref name="maxRating"/>, or <see langword="null"/> while none is set; tracked. A fraction shows as part of a star.</param>
    /// <param name="setValue">Writes the rating the user chose, a whole number of stars, or <see langword="null"/> when they cleared it.</param>
    /// <param name="maxRating">How many stars there are; 5 by default.</param>
    /// <remarks>
    /// <para>
    /// 16 px stars 8 px apart, 32 px high, outlined in the secondary text colour and filled with the accent colour up to the
    /// rating; while none is set, a <see cref="Placeholder(RatingNode, double?)"/> shows in the text colour. Under the
    /// pointer, the stars up to the pointer fill to preview the rating a click sets. Mirrored in right-to-left layout.
    /// </para>
    /// <para>
    /// Clicking a star sets the rating to it; clicking the rating that is set clears it, as does dragging off the start of
    /// the stars. Keyboard: the arrow keys move the rating by a star (towards the end edge, and up, raise it), <c>End</c>
    /// sets it to the full rating and <c>Home</c> clears it. While none is set, the first key sets
    /// <see cref="RatingNode.InitialSetValue"/>.
    /// </para>
    /// <para>Accessibility: a slider described as "Rating Slider", its range from 0 to the number of stars, its value read as "Rating, 3 of 5" (<see cref="RatingStrings"/>).</para>
    /// </remarks>
    public static RatingNode Rating(Func<double?> value, Action<double?> setValue, int maxRating = 5)
    {
        ArgumentNullException.ThrowIfNull(value);
        ArgumentNullException.ThrowIfNull(setValue);
        ArgumentOutOfRangeException.ThrowIfLessThan(maxRating, 1);
        return new RatingNode(value, setValue, maxRating);
    }

    /// <summary>A rating that is only shown: <c>Rating(4.5)</c>, the pointer and the keyboard do not change it.</summary>
    /// <param name="value">The rating, from 1 to <paramref name="maxRating"/>; a fraction shows as part of a star.</param>
    /// <param name="maxRating">How many stars there are; 5 by default.</param>
    public static RatingNode Rating(double value, int maxRating = 5) =>
        Rating(() => value, static _ => { }, maxRating).ReadOnly();

    /// <summary>Shows a rating while none is set, such as the average of others' ratings, in its own colour.</summary>
    public static RatingNode Placeholder(this RatingNode node, double? placeholder)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.PlaceholderValue = placeholder;
        return node;
    }

    /// <summary>Shows a placeholder that follows a tracked function.</summary>
    public static RatingNode Placeholder(this RatingNode node, Func<double?> placeholder)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(placeholder);
        Binding<double?>.Start(node, placeholder, static (n, v) => ((RatingNode)n).PlaceholderValue = v);
        return node;
    }

    /// <summary>Sets the text beside the stars, such as the number of ratings.</summary>
    public static RatingNode Caption(this RatingNode node, string caption)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(caption);
        node.Caption = caption;
        return node;
    }

    /// <summary>Sets the text beside the stars from a tracked function.</summary>
    public static RatingNode Caption(this RatingNode node, Func<string> caption)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(caption);
        Binding<string>.Start(node, caption, static (n, v) => ((RatingNode)n).Caption = v);
        return node;
    }

    /// <summary>Sets whether choosing the rating that is set again clears it (on by default).</summary>
    public static RatingNode ClearEnabled(this RatingNode node, bool enabled = true)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.IsClearEnabled = enabled;
        return node;
    }

    /// <summary>Sets whether choosing the rating that is set again clears it from a tracked function.</summary>
    public static RatingNode ClearEnabled(this RatingNode node, Func<bool> enabled)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(enabled);
        Binding<bool>.Start(node, enabled, static (n, v) => ((RatingNode)n).IsClearEnabled = v);
        return node;
    }

    /// <summary>Makes the rating only shown: the pointer and the keyboard do not change it.</summary>
    public static RatingNode ReadOnly(this RatingNode node, bool readOnly = true)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.IsReadOnly = readOnly;
        return node;
    }

    /// <summary>Makes the rating only shown while a tracked condition holds.</summary>
    public static RatingNode ReadOnly(this RatingNode node, Func<bool> readOnly)
    {
        ArgumentNullException.ThrowIfNull(node);
        ArgumentNullException.ThrowIfNull(readOnly);
        Binding<bool>.Start(node, readOnly, static (n, v) => ((RatingNode)n).IsReadOnly = v);
        return node;
    }

    /// <summary>Sets the rating the keyboard sets first while none is set (1 by default).</summary>
    public static RatingNode InitialSetValue(this RatingNode node, int value)
    {
        ArgumentNullException.ThrowIfNull(node);
        node.InitialSetValue = value;
        return node;
    }
}
