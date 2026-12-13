namespace Fuju.Editor;

/// <summary>What a run of source text is, for its colour (see <see cref="EditorTokens.Token"/>).</summary>
public enum TokenKind : byte
{
    /// <summary>Anything else: names, white space, text.</summary>
    Text,

    /// <summary>A reserved word: <c>class</c>, <c>if</c>, <c>return</c>.</summary>
    Keyword,

    /// <summary>A type's name, or a CSS selector's class or id.</summary>
    Type,

    /// <summary>A function or method being called or declared.</summary>
    Function,

    /// <summary>A number, or a colour or length in CSS.</summary>
    Number,

    /// <summary>A string or character literal, an attribute's value.</summary>
    String,

    /// <summary>An escape sequence inside a string, or an entity in markup.</summary>
    Escape,

    /// <summary>A comment.</summary>
    Comment,

    /// <summary>An operator.</summary>
    Operator,

    /// <summary>Brackets, separators and other punctuation.</summary>
    Punctuation,

    /// <summary>A preprocessor directive, a CSS at-rule, a markup declaration.</summary>
    Preprocessor,

    /// <summary>A markup element's name.</summary>
    Tag,

    /// <summary>A markup attribute's name.</summary>
    Attribute,

    /// <summary>A property name: a JSON object's key, a CSS property.</summary>
    Property,

    /// <summary>A literal constant: <c>true</c>, <c>false</c>, <c>null</c>.</summary>
    Constant,

    /// <summary>A Markdown heading.</summary>
    Heading,

    /// <summary>Markdown emphasis or strong emphasis.</summary>
    Emphasis,

    /// <summary>A Markdown link or address.</summary>
    Link,

    /// <summary>Markdown inline code or a code block without a known language.</summary>
    Code,

    /// <summary>A regular expression literal.</summary>
    Regex,

    /// <summary>Text the grammar knows to be wrong, such as an unterminated string.</summary>
    Invalid,
}

/// <summary>
/// The tokens of one line, as a grammar writes them: runs of the line's characters, each of a <see cref="TokenKind"/>.
/// Characters no token covers are <see cref="TokenKind.Text"/>. An editor reuses one writer for every line, so writing
/// tokens allocates nothing once it has grown to the longest line's count.
/// </summary>
public sealed class TokenWriter
{
    private Token[] _tokens = new Token[32];

    /// <summary>The number of tokens written.</summary>
    public int Count { get; private set; }

    /// <summary>The tokens written, in order.</summary>
    internal ReadOnlySpan<Token> Tokens => _tokens.AsSpan(0, Count);

    /// <summary>
    /// Adds a token. Tokens are added in order along the line and do not overlap; an empty one is ignored, and one that
    /// continues the previous token's kind extends it.
    /// </summary>
    public void Add(int start, int length, TokenKind kind)
    {
        if (length <= 0)
            return;
        start += Offset;
        if (Count > 0)
        {
            ref Token last = ref _tokens[Count - 1];
            if (start < last.Start + last.Length)
                throw new ArgumentException("Tokens are added in order and do not overlap.", nameof(start));
            if (last.Kind == kind && last.Start + last.Length == start)
            {
                last.Length += length;
                return;
            }
        }

        if (Count == _tokens.Length)
            Array.Resize(ref _tokens, Count * 2);
        _tokens[Count++] = new Token(start, length, kind);
    }

    /// <summary>Forgets every token, keeping the storage.</summary>
    public void Clear()
    {
        Count = 0;
        Offset = 0;
    }

    /// <summary>What is added to every token's start: where the text a grammar embeds another's starts in the line.</summary>
    internal int Offset { get; set; }

    /// <summary>The kind of the character at a position of the line.</summary>
    internal TokenKind KindAt(int index)
    {
        foreach (Token token in Tokens)
        {
            if (index < token.Start)
                break;
            if (index < token.Start + token.Length)
                return token.Kind;
        }

        return TokenKind.Text;
    }
}

/// <summary>A run of a line's characters of one kind.</summary>
internal struct Token(int start, int length, TokenKind kind)
{
    public int Start = start;
    public int Length = length;
    public TokenKind Kind = kind;
}

/// <summary>
/// A language's tokenizer: it reads a line at a time, starting from the state the line before ended in, writes the
/// line's tokens and returns the state the line ends in (inside a block comment, a multi-line string, a tag). The
/// editor keeps each line's starting state, so that an edit tokenizes again only from the changed line until a line
/// ends in the state it ended in before.
/// </summary>
/// <remarks>
/// A state is a number the grammar defines: two equal states must tokenize what follows the same way. A grammar keeps
/// nothing between calls; it may be shared by every editor.
/// </remarks>
public abstract class SyntaxGrammar
{
    /// <summary>The state the first line starts in; zero by default.</summary>
    public virtual int InitialState => 0;

    /// <summary>Writes the tokens of one line (without its line break) and returns the state it ends in.</summary>
    /// <param name="line">The line's characters.</param>
    /// <param name="state">The state the line starts in: what the line before returned, or <see cref="InitialState"/>.</param>
    /// <param name="tokens">Where to write the tokens, in order.</param>
    public abstract int Tokenize(ReadOnlySpan<char> line, int state, TokenWriter tokens);
}
