namespace Fuju.RichText;

/// <summary>
/// The rich text editor's words: what assistive technology hears and what the toolbar's buttons are called (their
/// accessible names and tooltips).
/// They follow the interface language. An application changes one string by adding <c>Fuju.RichText.</c> and its name to
/// its own <c>FujuStrings</c> table, or all of them by setting <see cref="Current"/>.
/// </summary>
public sealed class RichTextStrings
{
    private static readonly ComponentStrings<RichTextStrings> s_strings = new(static locale => new RichTextStrings(locale));
    private readonly ComponentText.Snapshot _text;

    /// <summary>A table of the application's own. The strings its initializer leaves out keep their English wording.</summary>
    public RichTextStrings()
    {
    }

    private RichTextStrings(UiLocale locale) => _text = ComponentText.For(locale);

    /// <summary>
    /// The strings in use: the component's translation for the subtree that reads them, following a change of language.
    /// Setting a table replaces them for every language, in what is already open too.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static RichTextStrings Current
    {
        get => s_strings.Current;
        set => s_strings.Current = value;
    }

    /// <summary>Goes back to the component's translations after a table was set.</summary>
    public static void UseLocale() => s_strings.UseLocale();

    internal static RichTextStrings At(Node node) => s_strings.At(node);

    /// <summary>What a screen reader calls the editor (<c>"Rich text editor"</c>).</summary>
    public string RoleDescription { get => field ?? _text.RoleDescription; init; }

    /// <summary>The formatting toolbar's name (<c>"Text formatting"</c>).</summary>
    public string Toolbar { get => field ?? _text.Toolbar; init; }

    /// <summary>The bold button (<c>"Bold"</c>).</summary>
    public string Bold { get => field ?? _text.Bold; init; }

    /// <summary>The italic button (<c>"Italic"</c>).</summary>
    public string Italic { get => field ?? _text.Italic; init; }

    /// <summary>The underline button (<c>"Underline"</c>).</summary>
    public string Underline { get => field ?? _text.Underline; init; }

    /// <summary>The strikethrough button (<c>"Strikethrough"</c>).</summary>
    public string Strikethrough { get => field ?? _text.Strikethrough; init; }

    /// <summary>The bulleted list button (<c>"Bulleted list"</c>).</summary>
    public string BulletedList { get => field ?? _text.BulletedList; init; }

    /// <summary>The numbered list button (<c>"Numbered list"</c>).</summary>
    public string NumberedList { get => field ?? _text.NumberedList; init; }

    /// <summary>The button that indents less (<c>"Decrease indent"</c>).</summary>
    public string DecreaseIndent { get => field ?? _text.DecreaseIndent; init; }

    /// <summary>The button that indents more (<c>"Increase indent"</c>).</summary>
    public string IncreaseIndent { get => field ?? _text.IncreaseIndent; init; }

    /// <summary>The button that aligns to the start edge (<c>"Align to start"</c>).</summary>
    public string AlignStart { get => field ?? _text.AlignStart; init; }

    /// <summary>The button that centres (<c>"Center"</c>).</summary>
    public string AlignCenter { get => field ?? _text.AlignCenter; init; }

    /// <summary>The button that aligns to the end edge (<c>"Align to end"</c>).</summary>
    public string AlignEnd { get => field ?? _text.AlignEnd; init; }

    /// <summary>The link button (<c>"Link"</c>).</summary>
    public string Link { get => field ?? _text.Link; init; }

    /// <summary>The address field of the link flyout (<c>"Address"</c>).</summary>
    public string LinkAddress { get => field ?? _text.LinkAddress; init; }

    /// <summary>The link flyout's button that applies the address (<c>"Apply"</c>).</summary>
    public string ApplyLink { get => field ?? _text.ApplyLink; init; }

    /// <summary>The link flyout's button that removes the link (<c>"Remove link"</c>).</summary>
    public string RemoveLink { get => field ?? _text.RemoveLink; init; }

    /// <summary>The undo button (<c>"Undo"</c>).</summary>
    public string Undo { get => field ?? _text.Undo; init; }

    /// <summary>The redo button (<c>"Redo"</c>).</summary>
    public string Redo { get => field ?? _text.Redo; init; }
}
