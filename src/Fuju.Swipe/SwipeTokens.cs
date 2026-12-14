using Fuju.Fluent;

namespace Fuju.Swipe;

/// <summary>
/// The colours a swipe draws its items with, each following Fluent's token for its role, as WinUI's
/// <c>SwipeControl_themeresources.xaml</c> names them. High contrast follows the system brushes WinUI's generic theme gives
/// those resources (<c>generic.xaml</c>, the HighContrast dictionary): all of them button face and button text.
/// </summary>
public static class SwipeTokens
{
    /// <summary>
    /// A revealed item, and the strip behind the items (<c>SwipeItemBackground</c>): <c>ControlFillColorTertiary</c>,
    /// ButtonFace in high contrast.
    /// </summary>
    /// <remarks>Source: SwipeControl_themeresources.xaml:5, :23; generic.xaml:2010 (SystemControlBackgroundBaseLowBrush).</remarks>
    public static readonly ColorToken ItemBackground =
        ColorToken.DefineAlias(FluentColors.ControlFillColorTertiary, HighContrastRole.ButtonFace);

    /// <summary>A revealed item's icon and label (<c>SwipeItemForeground</c>): <c>TextFillColorPrimary</c>, ButtonText in high contrast.</summary>
    /// <remarks>Source: SwipeControl_themeresources.xaml:6, :24; generic.xaml:2039 (SystemControlForegroundBaseHighBrush).</remarks>
    public static readonly ColorToken ItemForeground =
        ColorToken.DefineAlias(FluentColors.TextFillColorPrimary, HighContrastRole.ButtonText);

    /// <summary>A revealed item while pressed (<c>SwipeItemBackgroundPressed</c>): <c>ControlAltFillColorQuarternary</c>, ButtonFace in high contrast.</summary>
    /// <remarks>Source: SwipeControl_themeresources.xaml:7, :25, :52; generic.xaml:2013 (SystemControlBackgroundBaseMediumLowBrush).</remarks>
    public static readonly ColorToken ItemBackgroundPressed =
        ColorToken.DefineAlias(FluentColors.ControlAltFillColorQuarternary, HighContrastRole.ButtonFace);

    /// <summary>
    /// An Execute item's strip before the threshold (<c>SwipeItemPreThresholdExecuteBackground</c>):
    /// <c>ControlFillColorTertiary</c>, ButtonFace in high contrast.
    /// </summary>
    /// <remarks>Source: SwipeControl_themeresources.xaml:9, :27; generic.xaml:2010.</remarks>
    public static readonly ColorToken ExecuteBackground =
        ColorToken.DefineAlias(FluentColors.ControlFillColorTertiary, HighContrastRole.ButtonFace);

    /// <summary>
    /// An Execute item's icon and label before the threshold (<c>SwipeItemPreThresholdExecuteForeground</c>):
    /// <c>ControlStrongFillColorDefault</c>, ButtonText in high contrast.
    /// </summary>
    /// <remarks>
    /// Source: SwipeControl_themeresources.xaml:8. Ours: ButtonText in high contrast. WinUI gives it
    /// SystemControlBackgroundBaseMediumBrush (:26), which is button face (generic.xaml:2011), the colour of the strip
    /// behind it, so the item could not be seen.
    /// </remarks>
    public static readonly ColorToken ExecuteForeground =
        ColorToken.DefineAlias(FluentColors.ControlStrongFillColorDefault, HighContrastRole.ButtonText);

    /// <summary>
    /// An Execute item's strip past the threshold (<c>SwipeItemPostThresholdExecuteBackground</c>):
    /// <c>AccentFillColorDefault</c>, ButtonFace in high contrast.
    /// </summary>
    /// <remarks>Source: SwipeControl_themeresources.xaml:11, :29; generic.xaml:2004 (SystemControlBackgroundAccentBrush).</remarks>
    public static readonly ColorToken ExecuteBackgroundReached =
        ColorToken.DefineAlias(FluentColors.AccentFillColorDefault, HighContrastRole.ButtonFace);

    /// <summary>
    /// An Execute item's icon and label past the threshold (<c>SwipeItemPostThresholdExecuteForeground</c>):
    /// <c>TextOnAccentFillColorPrimary</c>, ButtonText in high contrast.
    /// </summary>
    /// <remarks>Source: SwipeControl_themeresources.xaml:10, :28; generic.xaml:2048 (SystemControlForegroundChromeWhiteBrush).</remarks>
    public static readonly ColorToken ExecuteForegroundReached =
        ColorToken.DefineAlias(FluentColors.TextOnAccentFillColorPrimary, HighContrastRole.ButtonText);
}
