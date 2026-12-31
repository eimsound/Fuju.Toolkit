namespace Fuju.Editor;

/// <summary>
/// A language the editor knows: its grammar, which colours its text, and what editing needs to know of it (its
/// comments, its brackets, the characters typed in pairs). The built-in languages are static properties; an
/// application describes another with the constructor and a <see cref="SyntaxGrammar"/> of its own.
/// </summary>
public sealed class SyntaxLanguage
{
    private static SyntaxLanguage? s_plainText, s_csharp, s_json, s_javaScript, s_typeScript, s_xml, s_html, s_css, s_markdown, s_yaml;

    /// <summary>Describes a language.</summary>
    /// <param name="name">The name shown to users: "C#", "JSON".</param>
    /// <param name="grammar">The tokenizer that colours its text.</param>
    /// <param name="lineComment">What starts a comment to the end of the line (<c>//</c>), or <see langword="null"/> if the language has none.</param>
    /// <param name="blockComment">What starts and ends a block comment (<c>/*</c> and <c>*/</c>), or <see langword="null"/>; used to toggle comments where the language has no line comment.</param>
    /// <param name="brackets">The bracket pairs, as opening and closing characters in turn: <c>"()[]{}"</c>. They are matched, highlighted and typed in pairs.</param>
    /// <param name="quotes">The characters typed in pairs as quotes: <c>"\"'"</c>.</param>
    public SyntaxLanguage(string name, SyntaxGrammar grammar, string? lineComment = null, (string Start, string End)? blockComment = null,
        string brackets = "()[]{}", string quotes = "\"'")
    {
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(grammar);
        ArgumentNullException.ThrowIfNull(brackets);
        ArgumentNullException.ThrowIfNull(quotes);
        if (brackets.Length % 2 != 0)
            throw new ArgumentException("Brackets come in pairs: an opening and a closing character each.", nameof(brackets));
        Name = name;
        Grammar = grammar;
        LineComment = lineComment;
        BlockComment = blockComment;
        Brackets = brackets;
        Quotes = quotes;
    }

    /// <summary>The name shown to users.</summary>
    public string Name { get; }

    /// <summary>The tokenizer that colours the language's text.</summary>
    public SyntaxGrammar Grammar { get; }

    /// <summary>The grammar as Fuju.Markdown's view takes it; one object, so that a block shown again is not coloured again.</summary>
    internal GrammarHighlighter LineHighlighter => field ??= new GrammarHighlighter(Grammar);

    /// <summary>What starts a comment to the end of the line, or <see langword="null"/>.</summary>
    public string? LineComment { get; }

    /// <summary>What starts and ends a block comment, or <see langword="null"/>.</summary>
    public (string Start, string End)? BlockComment { get; }

    /// <summary>The bracket pairs, opening and closing characters in turn.</summary>
    public string Brackets { get; }

    /// <summary>The characters typed in pairs as quotes.</summary>
    public string Quotes { get; }

    /// <summary>Text without colours.</summary>
    public static SyntaxLanguage PlainText => s_plainText ??= new("Plain text", PlainTextGrammar.Instance, brackets: "", quotes: "");

    /// <summary>C#, with its preprocessor, verbatim, raw and interpolated strings.</summary>
    public static SyntaxLanguage CSharp => s_csharp ??= new("C#", new CLikeGrammar(CLikeDialect.CSharp), "//", ("/*", "*/"));

    /// <summary>JSON, with the comments JSONC allows.</summary>
    public static SyntaxLanguage Json => s_json ??= new("JSON", JsonGrammar.Instance, "//", ("/*", "*/"), "[]{}", "\"");

    /// <summary>JavaScript, with template literals and regular expressions.</summary>
    public static SyntaxLanguage JavaScript => s_javaScript ??= new("JavaScript", new CLikeGrammar(CLikeDialect.JavaScript), "//", ("/*", "*/"), quotes: "\"'`");

    /// <summary>TypeScript: JavaScript with its type keywords.</summary>
    public static SyntaxLanguage TypeScript => s_typeScript ??= new("TypeScript", new CLikeGrammar(CLikeDialect.TypeScript), "//", ("/*", "*/"), quotes: "\"'`");

    /// <summary>XML: elements, attributes, comments, CDATA sections, processing instructions and entities.</summary>
    public static SyntaxLanguage Xml => s_xml ??= new("XML", new MarkupGrammar(html: false), null, ("<!--", "-->"), "<>", "\"'");

    /// <summary>HTML, with the scripts and styles inside it coloured as JavaScript and CSS.</summary>
    public static SyntaxLanguage Html => s_html ??= new("HTML", new MarkupGrammar(html: true), null, ("<!--", "-->"), "<>", "\"'");

    /// <summary>CSS: selectors, at-rules, properties and their values.</summary>
    public static SyntaxLanguage Css => s_css ??= new("CSS", CssGrammar.Instance, null, ("/*", "*/"));

    /// <summary>Markdown: headings, emphasis, links, lists, quotes, and code, fenced code in a known language coloured as that language.</summary>
    public static SyntaxLanguage Markdown => s_markdown ??= new("Markdown", MarkdownGrammar.Instance, null, ("<!--", "-->"), "()[]", "");

    /// <summary>YAML, with multiple documents, tags, anchors, aliases and block scalars.</summary>
    public static SyntaxLanguage Yaml => s_yaml ??= new("YAML", YamlGrammar.Instance, "#", brackets: "[]{}");

    /// <summary>The built-in languages, for a picker.</summary>
    public static IReadOnlyList<SyntaxLanguage> BuiltIn =>
        [PlainText, CSharp, Css, Html, JavaScript, Json, Markdown, TypeScript, Xml, Yaml];

    /// <summary>
    /// The built-in language for a file name's extension (<c>.cs</c>, <c>.json</c>, <c>.ts</c>, <c>.html</c>, ...), or
    /// <see cref="PlainText"/> for one it does not know.
    /// </summary>
    public static SyntaxLanguage FromFileName(string fileName)
    {
        ArgumentNullException.ThrowIfNull(fileName);
        ReadOnlySpan<char> extension = Path.GetExtension(fileName.AsSpan());
        return extension switch
        {
            _ when Is(extension, ".cs") || Is(extension, ".csx") => CSharp,
            _ when Is(extension, ".json") || Is(extension, ".jsonc") => Json,
            _ when Is(extension, ".js") || Is(extension, ".mjs") || Is(extension, ".cjs") || Is(extension, ".jsx") => JavaScript,
            _ when Is(extension, ".ts") || Is(extension, ".mts") || Is(extension, ".cts") || Is(extension, ".tsx") => TypeScript,
            _ when Is(extension, ".html") || Is(extension, ".htm") => Html,
            _ when Is(extension, ".xml") || Is(extension, ".xaml") || Is(extension, ".csproj") || Is(extension, ".props") ||
                Is(extension, ".targets") || Is(extension, ".svg") || Is(extension, ".slnx") => Xml,
            _ when Is(extension, ".css") => Css,
            _ when Is(extension, ".md") || Is(extension, ".markdown") => Markdown,
            _ when Is(extension, ".yaml") || Is(extension, ".yml") => Yaml,
            _ => PlainText,
        };

        static bool Is(ReadOnlySpan<char> extension, string known) => extension.Equals(known, StringComparison.OrdinalIgnoreCase);
    }

    /// <summary>
    /// The built-in language for a name as Markdown's fenced code blocks give it, in any case (<c>cs</c>, <c>csharp</c>,
    /// <c>js</c>, <c>yml</c>, <c>md</c>, ...), or <see cref="PlainText"/> for one it does not know.
    /// </summary>
    public static SyntaxLanguage FromName(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return FenceLanguage(FenceIndex(name)) ??
            (name.Equals("md", StringComparison.OrdinalIgnoreCase) || name.Equals("markdown", StringComparison.OrdinalIgnoreCase) ? Markdown : PlainText);
    }

    /// <summary>The number Markdown's state keeps for a fenced block's language: 0 for none it colours.</summary>
    internal static int FenceIndex(ReadOnlySpan<char> name)
    {
        if (name.Equals("cs", StringComparison.OrdinalIgnoreCase) || name.Equals("csharp", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("c#", StringComparison.OrdinalIgnoreCase))
            return 1;
        if (name.Equals("json", StringComparison.OrdinalIgnoreCase) || name.Equals("jsonc", StringComparison.OrdinalIgnoreCase))
            return 2;
        if (name.Equals("js", StringComparison.OrdinalIgnoreCase) || name.Equals("javascript", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("jsx", StringComparison.OrdinalIgnoreCase))
            return 3;
        if (name.Equals("ts", StringComparison.OrdinalIgnoreCase) || name.Equals("typescript", StringComparison.OrdinalIgnoreCase) ||
            name.Equals("tsx", StringComparison.OrdinalIgnoreCase))
            return 4;
        if (name.Equals("xml", StringComparison.OrdinalIgnoreCase) || name.Equals("xaml", StringComparison.OrdinalIgnoreCase))
            return 5;
        if (name.Equals("html", StringComparison.OrdinalIgnoreCase))
            return 6;
        if (name.Equals("css", StringComparison.OrdinalIgnoreCase))
            return 7;
        if (name.Equals("yaml", StringComparison.OrdinalIgnoreCase) || name.Equals("yml", StringComparison.OrdinalIgnoreCase))
            return 8;
        return 0;
    }

    /// <summary>The language of a fenced block by the number <see cref="FenceIndex"/> gave.</summary>
    private static SyntaxLanguage? FenceLanguage(int index) => index switch
    {
        1 => CSharp,
        2 => Json,
        3 => JavaScript,
        4 => TypeScript,
        5 => Xml,
        6 => Html,
        7 => Css,
        8 => Yaml,
        _ => null,
    };

    /// <summary>The grammar of a fenced block's language by the number <see cref="FenceIndex"/> gave.</summary>
    internal static SyntaxGrammar? FenceGrammar(int index) => FenceLanguage(index)?.Grammar;

    /// <inheritdoc/>
    public override string ToString() => Name;
}

/// <summary>No tokens: every character is text.</summary>
internal sealed class PlainTextGrammar : SyntaxGrammar
{
    public static readonly PlainTextGrammar Instance = new();

    public override int Tokenize(ReadOnlySpan<char> line, int state, TokenWriter tokens) => state;
}
