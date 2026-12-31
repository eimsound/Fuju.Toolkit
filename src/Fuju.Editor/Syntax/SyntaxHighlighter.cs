using Fuju.Markdown;

namespace Fuju.Editor;

/// <summary>
/// Colours the code blocks of <c>Fuju.Markdown</c>'s view as the code editor colours text, with its languages and its
/// colours: <c>Markdown(text).HighlightCode(SyntaxHighlighter.Default)</c>.
/// </summary>
public sealed class SyntaxHighlighter : ICodeHighlighter
{
    private readonly Func<string, SyntaxLanguage?>? _languages;

    /// <summary>A highlighter that knows further languages.</summary>
    /// <param name="languages">
    /// The language for a code block's language name, asked first; <see langword="null"/> from it leaves the name to
    /// <see cref="SyntaxLanguage.FromName"/>.
    /// </param>
    public SyntaxHighlighter(Func<string, SyntaxLanguage?> languages)
    {
        ArgumentNullException.ThrowIfNull(languages);
        _languages = languages;
    }

    private SyntaxHighlighter()
    {
    }

    /// <summary>The highlighter of the built-in languages.</summary>
    public static SyntaxHighlighter Default => field ??= new SyntaxHighlighter();

    /// <inheritdoc/>
    public ICodeLineHighlighter? ForLanguage(string language)
    {
        ArgumentNullException.ThrowIfNull(language);
        SyntaxLanguage found = _languages?.Invoke(language) ?? SyntaxLanguage.FromName(language);
        return ReferenceEquals(found, SyntaxLanguage.PlainText) ? null : found.LineHighlighter;
    }
}

/// <summary>A grammar as the Markdown view takes it: its tokens in the editor's colours.</summary>
internal sealed class GrammarHighlighter(SyntaxGrammar grammar) : ICodeLineHighlighter
{
    // Views are of the UI thread, but nothing keeps an application from highlighting on others.
    [ThreadStatic]
    private static TokenWriter? s_writer;

    public int InitialState => grammar.InitialState;

    public int HighlightLine(ReadOnlySpan<char> line, int state, List<CodeToken> tokens)
    {
        TokenWriter writer = s_writer ??= new TokenWriter();
        writer.Clear();
        int end = grammar.Tokenize(line, state, writer);
        foreach (Token token in writer.Tokens)
        {
            if (token.Kind != TokenKind.Text)
                tokens.Add(new CodeToken(token.Start, token.Length, EditorTokens.Token(token.Kind)));
        }

        return end;
    }
}
