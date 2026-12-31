namespace Fuju.Editor;

/// <summary>
/// The code editor's words: what assistive technology hears and what its find bar shows.
/// They follow the interface language. An application changes one string by adding <c>Fuju.Editor.</c> and its name to
/// its own <c>FujuStrings</c> table, or all of them by setting <see cref="Current"/>.
/// </summary>
public sealed partial class EditorStrings
{
    private static readonly ComponentStrings<EditorStrings> s_strings = new(static locale => new EditorStrings(locale));
    private readonly ComponentText.Snapshot _text;
    private readonly string? _matchOf;
    private readonly string? _matchCount;
    private readonly string? _goToLineRange;

    /// <summary>A table of the application's own. The strings its initializer leaves out keep their English wording.</summary>
    public EditorStrings()
    {
    }

    private EditorStrings(UiLocale locale) => _text = ComponentText.For(locale);

    /// <summary>
    /// The strings in use: the component's translation for the subtree that reads them, following a change of language.
    /// Setting a table replaces them for every language, in what is already open too.
    /// </summary>
    /// <exception cref="ArgumentNullException"><paramref name="value"/> is <see langword="null"/>.</exception>
    public static EditorStrings Current
    {
        get => s_strings.Current;
        set => s_strings.Current = value;
    }

    /// <summary>Goes back to the component's translations after a table was set.</summary>
    public static void UseLocale() => s_strings.UseLocale();

    internal static EditorStrings At(Node node) => s_strings.At(node);

    /// <summary>What a screen reader calls the editor (<c>"Code editor"</c>).</summary>
    public string RoleDescription { get => field ?? _text.RoleDescription; init; }

    /// <summary>The find bar's name (<c>"Find and replace"</c>).</summary>
    public string FindAndReplace { get => field ?? _text.FindAndReplace; init; }

    /// <summary>The text to find (<c>"Find"</c>).</summary>
    public string Find { get => field ?? _text.Find; init; }

    /// <summary>The text to replace it with (<c>"Replace"</c>).</summary>
    public string Replace { get => field ?? _text.Replace; init; }

    /// <summary>The replacement field's name (<c>"Replace with"</c>).</summary>
    public string ReplaceWith { get => field ?? _text.ReplaceWith; init; }

    /// <summary>The toggle for matching case (<c>"Match case"</c>).</summary>
    public string MatchCase { get => field ?? _text.MatchCase; init; }

    /// <summary>The toggle for whole words (<c>"Match whole word"</c>).</summary>
    public string WholeWord { get => field ?? _text.WholeWord; init; }

    /// <summary>The toggle for regular expressions (<c>"Use regular expression"</c>).</summary>
    public string UseRegularExpression { get => field ?? _text.UseRegularExpression; init; }

    /// <summary>The button to the previous match (<c>"Previous match"</c>).</summary>
    public string PreviousMatch { get => field ?? _text.PreviousMatch; init; }

    /// <summary>The button to the next match (<c>"Next match"</c>).</summary>
    public string NextMatch { get => field ?? _text.NextMatch; init; }

    /// <summary>The button that replaces the selected match (<c>"Replace"</c>).</summary>
    public string ReplaceOne { get => field ?? _text.ReplaceOne; init; }

    /// <summary>The button that replaces every match (<c>"Replace all"</c>).</summary>
    public string ReplaceAll { get => field ?? _text.ReplaceAll; init; }

    /// <summary>The button that closes the bar (<c>"Close"</c>).</summary>
    public string Close { get => field ?? _text.Close; init; }

    /// <summary>Shown when nothing matches (<c>"No results"</c>).</summary>
    public string NoResults { get => field ?? _text.NoResults; init; }

    /// <summary>Shown when the regular expression does not parse (<c>"Invalid expression"</c>).</summary>
    public string InvalidExpression { get => field ?? _text.InvalidExpression; init; }

    /// <summary>The selected match's place among them, with the place as <c>{0}</c> and the count as <c>{1}</c> (<c>"{0} of {1}"</c>).</summary>
    public string MatchOf
    {
        get => _matchOf ?? _text.MatchOf("{0}", "{1}");
        init => _matchOf = value;
    }

    /// <summary>The number of matches when none is selected, as <c>{0}</c> (<c>"{0} results"</c>).</summary>
    public string MatchCount
    {
        get => _matchCount ?? _text.MatchCount(100, "{0}");
        init => _matchCount = value;
    }

    /// <summary>The field that takes a line number (<c>"Go to line"</c>).</summary>
    public string GoToLine { get => field ?? _text.GoToLine; init; }

    /// <summary>Its placeholder, with the number of lines as <c>{0}</c> (<c>"Line number, 1 to {0}"</c>).</summary>
    public string GoToLineRange
    {
        get => _goToLineRange ?? _text.GoToLineRange("1", "{0}");
        init => _goToLineRange = value;
    }

    internal string FormatMatchOf(int index, int count, bool more, UiLocale locale) =>
        _matchOf is { } format
            ? string.Format(null, format, locale.FormatNumber(index, "0"), Total(count, more, locale))
            : _text.MatchOf(locale.FormatNumber(index, "0"), Total(count, more, locale));

    internal string FormatMatchCount(int count, bool more, UiLocale locale) =>
        _matchCount is { } format
            ? string.Format(null, format, Total(count, more, locale))
            : _text.MatchCount(count, Total(count, more, locale));

    internal string FormatGoToLineRange(int lines, UiLocale locale) =>
        _goToLineRange is { } format
            ? string.Format(null, format, locale.FormatNumber(lines, "0"))
            : _text.GoToLineRange(locale.FormatNumber(1, "0"), locale.FormatNumber(lines, "0"));

    private static string Total(int count, bool more, UiLocale locale) => locale.FormatNumber(count, "0") + (more ? "+" : "");
}
