namespace Fuju.FlipView;

/// <summary>
/// What a flip view reports to assistive technology beyond Fuju's own strings (its buttons are named by
/// <see cref="ControlStrings.Previous"/> and <see cref="ControlStrings.Next"/>).
/// They follow the interface language. An application changes one string by adding <c>Fuju.FlipView.</c> and its name to
/// its own <c>FujuStrings</c> table, or all of them by setting <see cref="Current"/>.
/// </summary>
public sealed class FlipViewStrings
{
    private static readonly ComponentStrings<FlipViewStrings> s_strings = new(static locale => new FlipViewStrings(locale));
    private readonly ComponentText.Snapshot _text;

    /// <summary>A table of the application's own. The strings its initializer leaves out keep their English wording.</summary>
    public FlipViewStrings()
    {
    }

    private FlipViewStrings(UiLocale locale) => _text = ComponentText.For(locale);

    /// <summary>
    /// The strings in use: the component's translation for the subtree that reads them, following a change of language.
    /// Setting a table replaces them for every language, in what is already open too.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static FlipViewStrings Current
    {
        get => s_strings.Current;
        set => s_strings.Current = value;
    }

    /// <summary>Goes back to the component's translations after a table was set.</summary>
    public static void UseLocale() => s_strings.UseLocale();

    internal static FlipViewStrings At(Node node) => s_strings.At(node);

    /// <summary>What a screen reader calls the control (<c>"flip view"</c>, UI Automation's name for WinUI's).</summary>
    public string RoleDescription { get => field ?? _text.RoleDescription; init; }
}
