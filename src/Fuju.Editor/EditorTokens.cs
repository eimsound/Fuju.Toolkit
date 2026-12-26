using Fuju.Accessibility;
using Fuju.Fluent;

namespace Fuju.Editor;

/// <summary>
/// The colours and the text style the code editor draws with. The surface follows Fluent's focused text box; the
/// syntax colours are those of Visual Studio Code's default light and dark themes ("Light+" and "Dark+"). In high
/// contrast every colour is one of the system's: text in WindowText, keywords, tags and links in Hotlight, comments in
/// GrayText, the selection in Highlight.
/// </summary>
/// <remarks>Set a token in <c>AppTheme.Light</c>, <c>AppTheme.Dark</c> or a subtree's <c>.Theme(...)</c> to change it.</remarks>
public static class EditorTokens
{
    private static readonly ColorToken[] s_tokenColors = new ColorToken[(int)TokenKind.Invalid + 1];

    /// <summary>
    /// The editor's text: the core's code style (<see cref="ThemeTextStyles.Code"/>), the system's monospaced family
    /// (<see cref="FontFamily.Monospace"/>: Cascadia Mono, else Consolas, on Windows; SF Mono on Apple systems; the
    /// system's <c>monospace</c> elsewhere), 14 px on 20 px lines.
    /// </summary>
    public static readonly TextStyleToken Text = TextStyleToken.Define(new TextStyle(FontFamily.Monospace, 14, 20));

    /// <summary>The editor's background: Fluent's focused text box (<c>ControlFillColorInputActive</c>), Window in high contrast.</summary>
    public static readonly ColorToken Background = ColorToken.DefineAlias(FluentColors.ControlFillColorInputActive, HighContrastRole.Window);

    /// <summary>The editor's frame: <c>ControlStrokeColorDefault</c>, WindowText in high contrast.</summary>
    public static readonly ColorToken Border = ColorToken.DefineAlias(FluentColors.ControlStrokeColorDefault, HighContrastRole.WindowText);

    /// <summary>Text without a token of its own: <c>TextFillColorPrimary</c>, WindowText in high contrast.</summary>
    public static readonly ColorToken Foreground = ColorToken.DefineAlias(FluentColors.TextFillColorPrimary, HighContrastRole.WindowText);

    /// <summary>The caret: <c>TextFillColorPrimary</c>, WindowText in high contrast.</summary>
    public static readonly ColorToken Caret = ColorToken.DefineAlias(FluentColors.TextFillColorPrimary, HighContrastRole.WindowText);

    /// <summary>The line numbers: <c>TextFillColorTertiary</c>, GrayText in high contrast.</summary>
    public static readonly ColorToken LineNumber = ColorToken.DefineAlias(FluentColors.TextFillColorTertiary, HighContrastRole.GrayText);

    /// <summary>The number of the caret's line: <c>TextFillColorPrimary</c>, WindowText in high contrast.</summary>
    public static readonly ColorToken CurrentLineNumber = ColorToken.DefineAlias(FluentColors.TextFillColorPrimary, HighContrastRole.WindowText);

    /// <summary>An error in the text and gutter.</summary>
    public static readonly ColorToken Error = ColorToken.DefineAlias(ThemeColors.Critical, HighContrastRole.WindowText);

    /// <summary>A warning in the text and gutter.</summary>
    public static readonly ColorToken Warning = ColorToken.DefineAlias(ThemeColors.Caution, HighContrastRole.WindowText);

    /// <summary>An informational diagnostic in the text and gutter.</summary>
    public static readonly ColorToken Information = ColorToken.DefineAlias(ThemeColors.Accent, HighContrastRole.Hotlight);

    internal static ColorToken Diagnostic(TextAnnotationKind kind) => kind switch
    {
        TextAnnotationKind.Error => Error,
        TextAnnotationKind.Warning => Warning,
        _ => Information,
    };

    /// <summary>Behind the caret's line: <c>SubtleFillColorSecondary</c>, nothing in high contrast.</summary>
    public static readonly ColorToken CurrentLine = ColorToken.DefineAlias(FluentColors.SubtleFillColorSecondary, HighContrastRole.Transparent);

    /// <summary>Behind selected text while the editor has focus. Source: Visual Studio Code's <c>editor.selectionBackground</c>; Highlight in high contrast.</summary>
    public static readonly ColorToken Selection = ColorToken.Define(Color.Hex(0xADD6FF), Color.Hex(0x264F78), HighContrastRole.Highlight);

    /// <summary>Behind selected text while it does not. Source: Visual Studio Code's <c>editor.inactiveSelectionBackground</c>; GrayText in high contrast.</summary>
    public static readonly ColorToken InactiveSelection = ColorToken.Define(Color.Hex(0xE5EBF1), Color.Hex(0x3A3D41), HighContrastRole.GrayText);

    /// <summary>Selected text in high contrast (HighlightText); elsewhere selected text keeps its syntax colours.</summary>
    public static readonly ColorToken SelectedText = ColorToken.DefineAlias(FluentColors.TextFillColorPrimary, HighContrastRole.HighlightText);

    /// <summary>The minus sign beside a removed line, WindowText in high contrast.</summary>
    public static readonly ColorToken RemovedLineMarker = ColorToken.DefineAlias(FluentColors.SystemFillColorCritical, HighContrastRole.WindowText);

    /// <summary>The plus sign beside an added line, WindowText in high contrast.</summary>
    public static readonly ColorToken AddedLineMarker = ColorToken.DefineAlias(FluentColors.SystemFillColorSuccess, HighContrastRole.WindowText);

    /// <summary>Behind a removed line, Window in high contrast.</summary>
    public static readonly ColorToken RemovedLineBackground = ColorToken.DefineAlias(FluentColors.SystemFillColorCriticalBackground, HighContrastRole.Window);

    /// <summary>Behind an added line, Window in high contrast.</summary>
    public static readonly ColorToken AddedLineBackground = ColorToken.DefineAlias(FluentColors.SystemFillColorSuccessBackground, HighContrastRole.Window);

    /// <summary>Behind each match of a search. Source: Visual Studio Code's <c>editor.findMatchHighlightBackground</c>; Hotlight in high contrast.</summary>
    public static readonly ColorToken FindMatch = ColorToken.Define(Color.Argb(0x55EA5C00), Color.Argb(0x55EA5C00), HighContrastRole.Hotlight);

    /// <summary>Behind the current match. Source: Visual Studio Code's <c>editor.findMatchBackground</c>; Highlight in high contrast.</summary>
    public static readonly ColorToken CurrentFindMatch = ColorToken.Define(Color.Hex(0xA8AC94), Color.Hex(0x515C6A), HighContrastRole.Highlight);

    /// <summary>The box around a bracket and its match. Source: Visual Studio Code's <c>editorBracketMatch.border</c>; Hotlight in high contrast.</summary>
    public static readonly ColorToken BracketMatch = ColorToken.Define(Color.Hex(0xB9B9B9), Color.Hex(0x888888), HighContrastRole.Hotlight);

    /// <summary>The underline of an input method's composition: <c>TextFillColorPrimary</c>, WindowText in high contrast.</summary>
    public static readonly ColorToken Composition = ColorToken.DefineAlias(FluentColors.TextFillColorPrimary, HighContrastRole.WindowText);

    /// <summary>A keyword. Source: Light+ and Dark+ <c>keyword</c>.</summary>
    public static readonly ColorToken Keyword = Syntax(TokenKind.Keyword, 0x0000FF, 0x569CD6, HighContrastRole.Hotlight);

    /// <summary>A type's name. Source: Light+ and Dark+ <c>entity.name.type</c>.</summary>
    public static readonly ColorToken Type = Syntax(TokenKind.Type, 0x267F99, 0x4EC9B0, HighContrastRole.WindowText);

    /// <summary>A function's name. Source: Light+ and Dark+ <c>entity.name.function</c>.</summary>
    public static readonly ColorToken Function = Syntax(TokenKind.Function, 0x795E26, 0xDCDCAA, HighContrastRole.WindowText);

    /// <summary>A number. Source: Light+ and Dark+ <c>constant.numeric</c>.</summary>
    public static readonly ColorToken Number = Syntax(TokenKind.Number, 0x098658, 0xB5CEA8, HighContrastRole.WindowText);

    /// <summary>A string. Source: Light+ and Dark+ <c>string</c>.</summary>
    public static readonly ColorToken String = Syntax(TokenKind.String, 0xA31515, 0xCE9178, HighContrastRole.WindowText);

    /// <summary>An escape sequence. Source: Light+ and Dark+ <c>constant.character.escape</c>.</summary>
    public static readonly ColorToken Escape = Syntax(TokenKind.Escape, 0xEE0000, 0xD7BA7D, HighContrastRole.WindowText);

    /// <summary>A comment. Source: Light+ and Dark+ <c>comment</c>.</summary>
    public static readonly ColorToken Comment = Syntax(TokenKind.Comment, 0x008000, 0x6A9955, HighContrastRole.GrayText);

    /// <summary>An operator: the text colour.</summary>
    public static readonly ColorToken Operator = Follow(TokenKind.Operator, Foreground);

    /// <summary>Punctuation: the text colour.</summary>
    public static readonly ColorToken Punctuation = Follow(TokenKind.Punctuation, Foreground);

    /// <summary>A preprocessor directive or declaration. Source: Light+ and Dark+ <c>meta.preprocessor</c>.</summary>
    public static readonly ColorToken Preprocessor = Syntax(TokenKind.Preprocessor, 0x0000FF, 0x569CD6, HighContrastRole.Hotlight);

    /// <summary>A markup element's name. Source: Light+ and Dark+ <c>entity.name.tag</c>.</summary>
    public static readonly ColorToken Tag = Syntax(TokenKind.Tag, 0x800000, 0x569CD6, HighContrastRole.Hotlight);

    /// <summary>A markup attribute's name. Source: Light+ and Dark+ <c>entity.other.attribute-name</c>.</summary>
    public static readonly ColorToken Attribute = Syntax(TokenKind.Attribute, 0xE50000, 0x9CDCFE, HighContrastRole.WindowText);

    /// <summary>A property's name. Source: Light+ and Dark+ <c>support.type.property-name</c>.</summary>
    public static readonly ColorToken Property = Syntax(TokenKind.Property, 0x0451A5, 0x9CDCFE, HighContrastRole.WindowText);

    /// <summary>A literal constant. Source: Light+ and Dark+ <c>constant.language</c>.</summary>
    public static readonly ColorToken Constant = Syntax(TokenKind.Constant, 0x0000FF, 0x569CD6, HighContrastRole.Hotlight);

    /// <summary>A Markdown heading. Source: Light+ and Dark+ <c>markup.heading</c>.</summary>
    public static readonly ColorToken Heading = Syntax(TokenKind.Heading, 0x800000, 0x569CD6, HighContrastRole.Hotlight);

    /// <summary>Markdown emphasis. Source: Light+ and Dark+ <c>markup.bold</c>.</summary>
    public static readonly ColorToken Emphasis = Syntax(TokenKind.Emphasis, 0x000080, 0x569CD6, HighContrastRole.WindowText);

    /// <summary>A link. Source: Light+ and Dark+ <c>markup.underline.link</c>.</summary>
    public static readonly ColorToken Link = Syntax(TokenKind.Link, 0x0451A5, 0x3794FF, HighContrastRole.Hotlight);

    /// <summary>Inline code. Source: Light+ and Dark+ <c>markup.inline.raw</c>.</summary>
    public static readonly ColorToken Code = Syntax(TokenKind.Code, 0x800000, 0xCE9178, HighContrastRole.WindowText);

    /// <summary>A regular expression. Source: Light+ and Dark+ <c>string.regexp</c>.</summary>
    public static readonly ColorToken Regex = Syntax(TokenKind.Regex, 0x811F3F, 0xD16969, HighContrastRole.WindowText);

    /// <summary>Text a grammar knows to be wrong. Source: Light+ and Dark+ <c>invalid</c>.</summary>
    public static readonly ColorToken Invalid = Syntax(TokenKind.Invalid, 0xCD3131, 0xF44747, HighContrastRole.WindowText);

    /// <summary>The colour of a kind of token.</summary>
    public static ColorToken Token(TokenKind kind) => kind == TokenKind.Text || (int)kind >= s_tokenColors.Length ? Foreground : s_tokenColors[(int)kind];

    private static ColorToken Syntax(TokenKind kind, uint light, uint dark, HighContrastRole highContrast) =>
        s_tokenColors[(int)kind] = ColorToken.Define(Color.Hex(light), Color.Hex(dark), highContrast);

    private static ColorToken Follow(TokenKind kind, ColorToken token) =>
        s_tokenColors[(int)kind] = ColorToken.DefineAlias(token, HighContrastRole.WindowText);
}
