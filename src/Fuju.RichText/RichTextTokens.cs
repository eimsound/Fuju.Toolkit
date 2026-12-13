using Fuju.Fluent;

namespace Fuju.RichText;

/// <summary>
/// The colours, text styles and sizes the rich text editor draws with, each following Fluent's token for its role, as
/// WinUI's <c>RichEditBox</c> does. In high contrast every colour is one of the system's.
/// </summary>
/// <remarks>Set a token in <c>AppTheme.Light</c>, <c>AppTheme.Dark</c> or a subtree's <c>.Theme(...)</c> to change it.</remarks>
public static class RichTextTokens
{
    /// <summary>The text of a body paragraph: Fluent's body style (14 px on 20 px lines).</summary>
    public static TextStyleToken Text => FluentTextStyles.Body;

    /// <summary>The text of monospaced runs (Markdown's code): the core's code style.</summary>
    public static TextStyleToken Code => ThemeTextStyles.Code;

    /// <summary>
    /// The text of a heading of a level, 1 to 6: Fluent's type ramp, as Fuju.Markdown shows headings (Title, Subtitle,
    /// BodyLargeStrong, then BodyStrong).
    /// </summary>
    public static TextStyleToken Heading(int level) => level switch
    {
        1 => FluentTextStyles.Title,
        2 => FluentTextStyles.Subtitle,
        3 => FluentTextStyles.BodyLargeStrong,
        _ => FluentTextStyles.BodyStrong,
    };

    /// <summary>The editor's background: Fluent's focused text box (<c>ControlFillColorInputActive</c>), Window in high contrast.</summary>
    public static readonly ColorToken Background = ColorToken.DefineAlias(FluentColors.ControlFillColorInputActive, HighContrastRole.Window);

    /// <summary>Text without a colour of its own: <c>TextFillColorPrimary</c>, WindowText in high contrast.</summary>
    public static readonly ColorToken Foreground = ColorToken.DefineAlias(FluentColors.TextFillColorPrimary, HighContrastRole.WindowText);

    /// <summary>The caret: <c>TextFillColorPrimary</c>, WindowText in high contrast.</summary>
    public static readonly ColorToken Caret = ColorToken.DefineAlias(FluentColors.TextFillColorPrimary, HighContrastRole.WindowText);

    /// <summary>Behind selected text: the core's selection colour (the accent), as Fuju's text boxes select.</summary>
    public static readonly ColorToken Selection = ColorToken.DefineAlias(ThemeColors.SelectionBackground, HighContrastRole.Highlight);

    /// <summary>Selected text: the core's selected text colour, HighlightText in high contrast.</summary>
    public static readonly ColorToken SelectedText = ColorToken.DefineAlias(ThemeColors.SelectionForeground, HighContrastRole.HighlightText);

    /// <summary>A link without a colour of its own: the core's link colour (<c>AccentTextFillColorPrimary</c>), Hotlight in high contrast.</summary>
    public static readonly ColorToken Link = ColorToken.DefineAlias(ThemeColors.Link, HighContrastRole.Hotlight);

    /// <summary>A list's bullets and numbers: <c>TextFillColorPrimary</c>, WindowText in high contrast.</summary>
    public static readonly ColorToken ListMarker = ColorToken.DefineAlias(FluentColors.TextFillColorPrimary, HighContrastRole.WindowText);

    /// <summary>The frame of an inline object with nothing to draw yet: <c>ControlStrokeColorDefault</c>, GrayText in high contrast.</summary>
    public static readonly ColorToken ObjectPlaceholder = ColorToken.DefineAlias(FluentColors.ControlStrokeColorDefault, HighContrastRole.GrayText);

    /// <summary>
    /// The space between the frame and the text. Source: WinUI's <c>TextControlThemePadding</c> 10,5,6,6
    /// (<c>Common_themeresources.xaml</c> line 12), as Fuju's text boxes are padded.
    /// </summary>
    public static readonly Insets TextPadding = new(10, 5, 6, 6);

    /// <summary>How far each list level indents, the marker standing in it. Ours: room for "10." in body text, as Fuju.Markdown's marker column.</summary>
    public const float ListIndent = 24;

    /// <summary>The caret's width. Ours: 2 device pixels' worth, rounded, as Fuju.Editor draws its caret.</summary>
    public const float CaretWidth = 2;
}
