namespace Fuju.RichText;

/// <summary>
/// The rich text editor's words: what assistive technology hears and what the toolbar's buttons are called (their
/// accessible names and tooltips). Replace <see cref="Current"/> with an instance that sets the strings to translate;
/// the others keep their English wording. Toolbars take the new strings when they are built.
/// </summary>
public sealed class RichTextStrings
{
    /// <summary>The strings in use.</summary>
    public static RichTextStrings Current { get; set; } = new();

    /// <summary>What a screen reader calls the editor (<c>"Rich text editor"</c>).</summary>
    public string RoleDescription { get; init; } = "Rich text editor";

    /// <summary>The formatting toolbar's name (<c>"Text formatting"</c>).</summary>
    public string Toolbar { get; init; } = "Text formatting";

    /// <summary>The bold button (<c>"Bold"</c>).</summary>
    public string Bold { get; init; } = "Bold";

    /// <summary>The italic button (<c>"Italic"</c>).</summary>
    public string Italic { get; init; } = "Italic";

    /// <summary>The underline button (<c>"Underline"</c>).</summary>
    public string Underline { get; init; } = "Underline";

    /// <summary>The strikethrough button (<c>"Strikethrough"</c>).</summary>
    public string Strikethrough { get; init; } = "Strikethrough";

    /// <summary>The bulleted list button (<c>"Bulleted list"</c>).</summary>
    public string BulletedList { get; init; } = "Bulleted list";

    /// <summary>The numbered list button (<c>"Numbered list"</c>).</summary>
    public string NumberedList { get; init; } = "Numbered list";

    /// <summary>The button that indents less (<c>"Decrease indent"</c>).</summary>
    public string DecreaseIndent { get; init; } = "Decrease indent";

    /// <summary>The button that indents more (<c>"Increase indent"</c>).</summary>
    public string IncreaseIndent { get; init; } = "Increase indent";

    /// <summary>The button that aligns to the start edge (<c>"Align to start"</c>).</summary>
    public string AlignStart { get; init; } = "Align to start";

    /// <summary>The button that centres (<c>"Center"</c>).</summary>
    public string AlignCenter { get; init; } = "Center";

    /// <summary>The button that aligns to the end edge (<c>"Align to end"</c>).</summary>
    public string AlignEnd { get; init; } = "Align to end";

    /// <summary>The link button (<c>"Link"</c>).</summary>
    public string Link { get; init; } = "Link";

    /// <summary>The address field of the link flyout (<c>"Address"</c>).</summary>
    public string LinkAddress { get; init; } = "Address";

    /// <summary>The link flyout's button that applies the address (<c>"Apply"</c>).</summary>
    public string ApplyLink { get; init; } = "Apply";

    /// <summary>The link flyout's button that removes the link (<c>"Remove link"</c>).</summary>
    public string RemoveLink { get; init; } = "Remove link";

    /// <summary>The undo button (<c>"Undo"</c>).</summary>
    public string Undo { get; init; } = "Undo";

    /// <summary>The redo button (<c>"Redo"</c>).</summary>
    public string Redo { get; init; } = "Redo";
}
