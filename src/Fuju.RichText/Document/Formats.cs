namespace Fuju.RichText;

/// <summary>
/// How a character format's on-off property is set or read, as WinUI's <c>Microsoft.UI.Text.FormatEffect</c>, value for
/// value. Source: https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.ui.text.formateffect ("Off 0:
/// Turns off the property. On 1: Turns on the property. Toggle 2: Toggles the current setting. Undefined 3: No change.").
/// </summary>
/// <remarks>
/// Read from a range (<see cref="RichTextDocument.GetCharacterFormatState"/>), <see cref="Undefined"/> means the range is
/// mixed: some of it has the property and some does not, as WinUI reports a range of "at least two text runs with
/// different values" (<c>TextConstants.UndefinedFloatValue</c>,
/// https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.ui.text.textconstants.undefinedfloatvalue).
/// Applied to a range, <see cref="Undefined"/> leaves the property as it is.
/// </remarks>
public enum FormatEffect : byte
{
    /// <summary>The property is off; applied, turns it off.</summary>
    Off = 0,

    /// <summary>The property is on; applied, turns it on.</summary>
    On = 1,

    /// <summary>
    /// Applied, toggles the current setting: on where all of the range has it off or is mixed, and off where all of it
    /// has it on. Ours for a mixed range: WinUI's documentation leaves it unsaid; turning it on, as the toolbar's
    /// buttons of word processors do, makes a second press undo the first.
    /// </summary>
    Toggle = 2,

    /// <summary>Read, the range is mixed; applied, no change.</summary>
    Undefined = 3,
}

/// <summary>How a paragraph's lines are placed between its indents, from the start side of the editor's direction.</summary>
/// <remarks>WinUI's <c>ParagraphAlignment</c> names the sides Left and Right; here they follow the layout direction, so that a mirrored interface keeps its text at the start.</remarks>
public enum ParagraphAlignment : byte
{
    /// <summary>At the start side: the left in left-to-right layout.</summary>
    Start,

    /// <summary>Centred.</summary>
    Center,

    /// <summary>At the end side: the right in left-to-right layout.</summary>
    End,

    /// <summary>Wrapped lines stretched to both sides; the last line at the start.</summary>
    Justify,
}

/// <summary>Whether a paragraph is an item of a list, and of which kind (WinUI's <c>MarkerType</c>, its two common kinds).</summary>
public enum ListKind : byte
{
    /// <summary>Not a list item.</summary>
    None,

    /// <summary>A bulleted item, marked with U+2022, as WinUI's <c>MarkerType.Bullet</c>.</summary>
    Bullet,

    /// <summary>A numbered item (1., 2., ...), counting the numbered items of its level before it, as WinUI's <c>MarkerType.Arabic</c>.</summary>
    Numbered,
}

/// <summary>
/// The formatting of a stretch of characters: weight, slant, lines, font, size, colours and link, or an inline object.
/// Immutable: change one with a <c>with</c> expression (<c>format with { Bold = true }</c>). A property left at its
/// default takes the editor's: its font, size and colours follow the theme.
/// </summary>
public sealed record CharacterFormat
{
    /// <summary>The format of text no format was given to: the editor's font, size and colours, nothing else.</summary>
    public static CharacterFormat Default { get; } = new();

    /// <summary>Bold (weight 700).</summary>
    public bool Bold { get; init; }

    /// <summary>Italic.</summary>
    public bool Italic { get; init; }

    /// <summary>Underlined.</summary>
    public bool Underline { get; init; }

    /// <summary>Struck through.</summary>
    public bool Strikethrough { get; init; }

    /// <summary>The font family, or <see langword="null"/> for the editor's (<see cref="RichTextTokens.Text"/>).</summary>
    public string? FontFamily { get; init; }

    /// <summary>The size in logical pixels, or 0 for the editor's (the paragraph's: a heading's is larger).</summary>
    public float FontSize { get; init; }

    /// <summary>The text's colour, or <see langword="null"/> for the theme's (a link's for a link).</summary>
    public Color? Foreground { get; init; }

    /// <summary>The colour behind the text, a highlight, or <see langword="null"/> for none.</summary>
    public Color? Background { get; init; }

    /// <summary>The address the text links to, or <see langword="null"/> when it is not a link.</summary>
    public string? Link { get; init; }

    /// <summary>
    /// The object shown in place of the character, which is then U+FFFC (<see cref="InlineObject.Character"/>), or
    /// <see langword="null"/> for text.
    /// </summary>
    public InlineObject? Object { get; init; }

    /// <summary>Whether the format changes how the text is laid out (its font, size or object), not only how it is painted.</summary>
    internal bool LaysOutLike(CharacterFormat other) =>
        Bold == other.Bold && Italic == other.Italic && FontFamily == other.FontFamily && FontSize == other.FontSize && ReferenceEquals(Object, other.Object);
}

/// <summary>
/// The formatting of a paragraph: alignment, indents, list, spacing, heading level and direction. Immutable: change
/// one with a <c>with</c> expression.
/// </summary>
public sealed record ParagraphFormat
{
    /// <summary>A body paragraph at the start side, not indented, not a list item, spaced as the editor spaces paragraphs.</summary>
    public static ParagraphFormat Default { get; } = new();

    /// <summary>How the lines are placed between the indents.</summary>
    public ParagraphAlignment Alignment { get; init; }

    /// <summary>The space at the paragraph's start side, in logical pixels (a list item adds its level's indent).</summary>
    public float StartIndent { get; init; }

    /// <summary>The space at the paragraph's end side, in logical pixels.</summary>
    public float EndIndent { get; init; }

    /// <summary>Whether, and how, the paragraph is a list item.</summary>
    public ListKind List { get; init; }

    /// <summary>The list item's nesting level, from 0; each level indents by <see cref="RichTextTokens.ListIndent"/>.</summary>
    public int ListLevel { get; init; }

    /// <summary>The space above the paragraph, in logical pixels.</summary>
    public float SpaceBefore { get; init; }

    /// <summary>The space below the paragraph, in logical pixels.</summary>
    public float SpaceAfter { get; init; }

    /// <summary>The line spacing, as a multiple of the font's line height (WinUI's <c>LineSpacingRule.Multiple</c>): 1 by default.</summary>
    public float LineSpacing { get; init; } = 1;

    /// <summary>The heading level, 1 to 6, or 0 for a body paragraph; a heading's text takes the type ramp's size and weight.</summary>
    public int HeadingLevel { get; init; }

    /// <summary>How the paragraph's base direction is chosen: from its first strong character by default.</summary>
    public TextDirection Direction { get; init; }
}
