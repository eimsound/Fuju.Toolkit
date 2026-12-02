using Fuju.Fluent;

namespace Fuju.Markdown;

/// <summary>The colours, fonts and sizes a <see cref="MarkdownView"/> is drawn with, each one of Fluent's.</summary>
internal static class MarkdownStyles
{
    /// <summary>The monospaced family of code: Windows', macOS's and Linux's own.</summary>
    public static readonly FontFamily Mono = new("Cascadia Mono", "Consolas", "SF Mono", "Menlo", "DejaVu Sans Mono", "Liberation Mono");

    /// <summary>A code block's fill: an expander's content fill.</summary>
    public static readonly ColorToken CodeBlockBackground = ColorToken.DefineAlias(FluentColors.CardBackgroundFillColorSecondary, HighContrastRole.Window);

    /// <summary>A code block's border, and a table's.</summary>
    public static readonly ColorToken CardBorder = ColorToken.DefineAlias(FluentColors.CardStrokeColorDefault, HighContrastRole.WindowText);

    /// <summary>The bar at the start of a block quote.</summary>
    public static readonly ColorToken QuoteBar = ColorToken.DefineAlias(FluentColors.ControlStrongStrokeColorDefault, HighContrastRole.WindowText);

    /// <summary>Secondary text: a block quote's, a code block's language, a list's markers.</summary>
    public static readonly ColorToken SecondaryText = ColorToken.DefineAlias(FluentColors.TextFillColorSecondary, HighContrastRole.WindowText);

    /// <summary>A table's header row fill.</summary>
    public static readonly ColorToken TableHeaderBackground = ColorToken.DefineAlias(FluentColors.SubtleFillColorSecondary, HighContrastRole.Window);

    /// <summary>A link still arriving, not yet followable: the hyperlink's colour.</summary>
    public static readonly ColorToken PendingLink = ColorToken.DefineAlias(FluentColors.AccentTextFillColorPrimary, HighContrastRole.Hotlight);

    /// <summary>The space between blocks. Ours: a paragraph's line height less a third, as GitHub spaces paragraphs.</summary>
    public const float BlockGap = 12;

    /// <summary>The space between the items of a tight list. Ours.</summary>
    public const float TightItemGap = 4;

    /// <summary>The width of a list's marker column. Ours: room for "10." in body text.</summary>
    public const float MarkerWidth = 24;

    /// <summary>The corner radius of code blocks and tables: Fluent's overlay corner radius.</summary>
    public const float CardRadius = 8;

    /// <summary>The corner radius of inline code: Fluent's control corner radius.</summary>
    public const float InlineCodeRadius = 4;

    /// <summary>The padding at the ends of inline code. Ours.</summary>
    public const float InlineCodePadding = 4;

    /// <summary>The padding inside a code block and a table cell. Ours: Fluent's card padding, tightened.</summary>
    public const float CardPadding = 12;

    /// <summary>The width of a block quote's bar. Ours.</summary>
    public const float QuoteBarWidth = 3;

    /// <summary>The type ramp entry of a heading of a level, 1 to 6.</summary>
    public static TextStyleToken Heading(int level) => level switch
    {
        1 => FluentTextStyles.Title,
        2 => FluentTextStyles.Subtitle,
        3 => FluentTextStyles.BodyLargeStrong,
        _ => FluentTextStyles.BodyStrong,
    };
}
