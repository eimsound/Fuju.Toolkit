using Fuju.Fluent;

namespace Fuju.Rating;

/// <summary>The colours a rating draws with, each following Fluent's token for its role, as WinUI's <c>RatingControl</c>'s do.</summary>
public static class RatingTokens
{
    /// <summary>The outline of every star: <c>TextFillColorSecondary</c>, WindowText in high contrast.</summary>
    public static readonly ColorToken UnselectedForeground =
        ColorToken.DefineAlias(FluentColors.TextFillColorSecondary, HighContrastRole.WindowText);

    /// <summary>The stars of the rating that is set: <c>AccentFillColorDefault</c>, Highlight in high contrast.</summary>
    public static readonly ColorToken SelectedForeground =
        ColorToken.DefineAlias(FluentColors.AccentFillColorDefault, HighContrastRole.Highlight);

    /// <summary>The stars of the placeholder shown while no rating is set: <c>TextFillColorPrimary</c>, WindowText in high contrast.</summary>
    public static readonly ColorToken PlaceholderForeground =
        ColorToken.DefineAlias(FluentColors.TextFillColorPrimary, HighContrastRole.WindowText);

    /// <summary>
    /// The stars under the pointer while no rating is set: <c>ControlAltFillColorTertiary</c>, Highlight in high contrast.
    /// </summary>
    public static readonly ColorToken PointerOverUnsetForeground =
        ColorToken.DefineAlias(FluentColors.ControlAltFillColorTertiary, HighContrastRole.Highlight);

    /// <summary>The stars under the pointer while a rating is set: <c>AccentFillColorDefault</c>, Highlight in high contrast.</summary>
    public static readonly ColorToken PointerOverSelectedForeground =
        ColorToken.DefineAlias(FluentColors.AccentFillColorDefault, HighContrastRole.Highlight);

    /// <summary>The stars of a disabled rating: <c>TextFillColorDisabled</c>, GrayText in high contrast.</summary>
    public static readonly ColorToken DisabledForeground =
        ColorToken.DefineAlias(FluentColors.TextFillColorDisabled, HighContrastRole.GrayText);

    /// <summary>The caption beside the stars: <c>TextFillColorSecondary</c>, WindowText in high contrast.</summary>
    public static readonly ColorToken CaptionForeground =
        ColorToken.DefineAlias(FluentColors.TextFillColorSecondary, HighContrastRole.WindowText);
}
