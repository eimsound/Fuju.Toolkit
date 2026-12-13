using Fuju.Fluent;

namespace Fuju.FlipView;

/// <summary>
/// The colours a flip view draws with, each following Fluent's token for its role, as WinUI's
/// <c>FlipView_themeresources.xaml</c> names them.
/// </summary>
public static class FlipViewTokens
{
    /// <summary>Behind the items (<c>FlipViewBackground</c>): <c>SolidBackgroundFillColorBase</c>, ButtonFace in high contrast.</summary>
    public static readonly ColorToken Background =
        ColorToken.DefineAlias(FluentColors.SolidBackgroundFillColorBase, HighContrastRole.ButtonFace);

    /// <summary>
    /// The previous and next buttons at rest (<c>FlipViewNextPreviousButtonBackground</c>): the colour in-app acrylic
    /// falls back to (<c>AcrylicInAppFillColorDefault</c>), ButtonFace in high contrast.
    /// </summary>
    public static readonly ColorToken ButtonBackground =
        ColorToken.DefineAlias(FlyoutStyles.Background, HighContrastRole.ButtonFace);

    /// <summary>The previous and next buttons under the pointer: as at rest, Highlight in high contrast.</summary>
    public static readonly ColorToken ButtonBackgroundPointerOver =
        ColorToken.DefineAlias(FlyoutStyles.Background, HighContrastRole.Highlight);

    /// <summary>The previous and next buttons while pressed: as at rest, Highlight in high contrast.</summary>
    public static readonly ColorToken ButtonBackgroundPressed =
        ColorToken.DefineAlias(FlyoutStyles.Background, HighContrastRole.Highlight);

    /// <summary>
    /// The buttons' border (<c>FlipViewNextPreviousButtonBorderBrush</c>): drawn only in high contrast, in ButtonText, as
    /// WinUI's is 1 px there and 0 px in light and dark.
    /// </summary>
    public static readonly ColorToken ButtonBorder =
        ColorToken.DefineAlias(FluentColors.SubtleFillColorTransparent, HighContrastRole.ButtonText);

    /// <summary>The buttons' arrow at rest (<c>FlipViewNextPreviousArrowForeground</c>): <c>ControlStrongFillColorDefault</c>, ButtonText in high contrast.</summary>
    public static readonly ColorToken ArrowForeground =
        ColorToken.DefineAlias(FluentColors.ControlStrongFillColorDefault, HighContrastRole.ButtonText);

    /// <summary>The buttons' arrow under the pointer: <c>TextFillColorSecondary</c>, HighlightText in high contrast.</summary>
    public static readonly ColorToken ArrowForegroundPointerOver =
        ColorToken.DefineAlias(FluentColors.TextFillColorSecondary, HighContrastRole.HighlightText);

    /// <summary>The buttons' arrow while pressed: <c>TextFillColorSecondary</c>, HighlightText in high contrast.</summary>
    public static readonly ColorToken ArrowForegroundPressed =
        ColorToken.DefineAlias(FluentColors.TextFillColorSecondary, HighContrastRole.HighlightText);
}
