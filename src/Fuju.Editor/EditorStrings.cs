namespace Fuju.Editor;

/// <summary>
/// The code editor's words: what assistive technology hears and what its find bar shows. Replace <see cref="Current"/>
/// with an instance that sets the strings to translate; the others keep their English wording. Editors take the new
/// strings the next time they describe themselves or open their find bar.
/// </summary>
public sealed partial class EditorStrings
{
    /// <summary>The strings in use.</summary>
    public static EditorStrings Current { get; set; } = new();

    /// <summary>What a screen reader calls the editor (<c>"Code editor"</c>).</summary>
    public string RoleDescription { get; init; } = "Code editor";

    /// <summary>The find bar's name (<c>"Find and replace"</c>).</summary>
    public string FindAndReplace { get; init; } = "Find and replace";

    /// <summary>The text to find (<c>"Find"</c>).</summary>
    public string Find { get; init; } = "Find";

    /// <summary>The text to replace it with (<c>"Replace"</c>).</summary>
    public string Replace { get; init; } = "Replace";

    /// <summary>The replacement field's name (<c>"Replace with"</c>).</summary>
    public string ReplaceWith { get; init; } = "Replace with";

    /// <summary>The toggle for matching case (<c>"Match case"</c>).</summary>
    public string MatchCase { get; init; } = "Match case";

    /// <summary>The toggle for whole words (<c>"Match whole word"</c>).</summary>
    public string WholeWord { get; init; } = "Match whole word";

    /// <summary>The toggle for regular expressions (<c>"Use regular expression"</c>).</summary>
    public string UseRegularExpression { get; init; } = "Use regular expression";

    /// <summary>The button to the previous match (<c>"Previous match"</c>).</summary>
    public string PreviousMatch { get; init; } = "Previous match";

    /// <summary>The button to the next match (<c>"Next match"</c>).</summary>
    public string NextMatch { get; init; } = "Next match";

    /// <summary>The button that replaces the selected match (<c>"Replace"</c>).</summary>
    public string ReplaceOne { get; init; } = "Replace";

    /// <summary>The button that replaces every match (<c>"Replace all"</c>).</summary>
    public string ReplaceAll { get; init; } = "Replace all";

    /// <summary>The button that closes the bar (<c>"Close"</c>).</summary>
    public string Close { get; init; } = "Close";

    /// <summary>Shown when nothing matches (<c>"No results"</c>).</summary>
    public string NoResults { get; init; } = "No results";

    /// <summary>Shown when the regular expression does not parse (<c>"Invalid expression"</c>).</summary>
    public string InvalidExpression { get; init; } = "Invalid expression";

    /// <summary>The selected match's place among them, with the place as <c>{0}</c> and the count as <c>{1}</c> (<c>"{0} of {1}"</c>).</summary>
    public string MatchOf { get; init; } = "{0} of {1}";

    /// <summary>The number of matches when none is selected, as <c>{0}</c> (<c>"{0} results"</c>).</summary>
    public string MatchCount { get; init; } = "{0} results";

    /// <summary>The field that takes a line number (<c>"Go to line"</c>).</summary>
    public string GoToLine { get; init; } = "Go to line";

    /// <summary>Its placeholder, with the number of lines as <c>{0}</c> (<c>"Line number, 1 to {0}"</c>).</summary>
    public string GoToLineRange { get; init; } = "Line number, 1 to {0}";
}
