namespace Fuju.Markdown;

/// <summary>
/// Colours the code in a <see cref="MarkdownView"/>'s code blocks; given to the view with
/// <see cref="MarkdownView.HighlightCode"/>. The view has none of its own: <c>Fuju.Editor</c> brings one with the code
/// editor's languages (<c>SyntaxHighlighter.Default</c>), and an application can write another over any tokenizer.
/// </summary>
public interface ICodeHighlighter
{
    /// <summary>What colours the lines of a language, or <see langword="null"/> to show its code in one colour.</summary>
    /// <param name="language">The language a block names (<see cref="CodeBlock.Language"/>: <c>csharp</c>, <c>json</c>), as written; empty when it names none.</param>
    ICodeLineHighlighter? ForLanguage(string language);
}

/// <summary>
/// Colours code of one language a line at a time, each line starting in the state the line before ended in (inside a
/// block comment, a multi-line string). The view keeps the states, so that code streamed in is coloured from the line
/// it reaches, not from the block's start.
/// </summary>
/// <remarks>
/// A state is a number the highlighter defines: a line is coloured the same whenever it starts in the same one. A
/// highlighter keeps nothing between calls, as every block of its language shares it.
/// </remarks>
public interface ICodeLineHighlighter
{
    /// <summary>The state a block's first line starts in.</summary>
    int InitialState { get; }

    /// <summary>Adds the coloured parts of a line and returns the state it ends in.</summary>
    /// <param name="line">The line, without its line break. While code is streamed in, the last line may be only its start.</param>
    /// <param name="state">The state the line starts in.</param>
    /// <param name="tokens">Where to add them, in order and without overlaps; characters in none keep the text's colour.</param>
    int HighlightLine(ReadOnlySpan<char> line, int state, List<CodeToken> tokens);
}

/// <summary>A part of a line of code and its colour, a token, so that it follows the theme.</summary>
/// <param name="start">Where it starts in the line.</param>
/// <param name="length">Its length.</param>
/// <param name="color">Its colour.</param>
public readonly struct CodeToken(int start, int length, ColorToken color)
{
    /// <summary>Where it starts in the line.</summary>
    public int Start { get; } = start;

    /// <summary>Its length.</summary>
    public int Length { get; } = length;

    /// <summary>Its colour.</summary>
    public ColorToken Color { get; } = color;
}
