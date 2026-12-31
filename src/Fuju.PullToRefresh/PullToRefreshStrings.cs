namespace Fuju.PullToRefresh;

/// <summary>
/// What a pull to refresh reports to assistive technology.
/// They follow the interface language. An application changes one string by adding <c>Fuju.PullToRefresh.</c> and its name to
/// its own <c>FujuStrings</c> table, or all of them by setting <see cref="Current"/>.
/// </summary>
public sealed class PullToRefreshStrings
{
    private static readonly ComponentStrings<PullToRefreshStrings> s_strings = new(static locale => new PullToRefreshStrings(locale));
    private readonly ComponentText.Snapshot _text;

    /// <summary>A table of the application's own. The strings its initializer leaves out keep their English wording.</summary>
    public PullToRefreshStrings()
    {
    }

    private PullToRefreshStrings(UiLocale locale) => _text = ComponentText.For(locale);

    /// <summary>
    /// The strings in use: the component's translation for the subtree that reads them, following a change of language.
    /// Setting a table replaces them for every language, in what is already open too.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static PullToRefreshStrings Current
    {
        get => s_strings.Current;
        set => s_strings.Current = value;
    }

    /// <summary>Goes back to the component's translations after a table was set.</summary>
    public static void UseLocale() => s_strings.UseLocale();

    internal static PullToRefreshStrings At(Node node) => s_strings.At(node);

    /// <summary>The action assistive technology offers to refresh the content (<c>"Refresh"</c>).</summary>
    public string Refresh { get => field ?? _text.Refresh; init; }
}
