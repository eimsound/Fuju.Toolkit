namespace Fuju.Markdown;

/// <summary>
/// Shows GitHub Flavored Markdown in Fluent's style. Made by <see cref="MarkdownUI.Markdown(string)"/> and its
/// overloads; set up with the methods below before it is shown.
/// </summary>
/// <remarks>
/// <para>
/// The text is selectable and copyable across the whole document, and joins the selection area around it where there
/// is one (<c>.SelectionArea()</c>): a copy puts on the clipboard the text as shown, with the HTML and the Markdown
/// source of the blocks it touches as further formats.
/// </para>
/// <para>
/// When the text changes, it is parsed again only from the top-level block the change reaches; the blocks before it
/// keep their nodes, and a block that grows (a paragraph being streamed) keeps its node and its selection.
/// </para>
/// </remarks>
public sealed class MarkdownView : Component
{
    private readonly Func<string> _text;
    private readonly Func<bool>? _isStreaming;
    private Dictionary<Type, Func<MarkdownBlock, Node?>>? _renderers;

    internal MarkdownView(Func<string> text, Func<bool>? isStreaming)
    {
        _text = text;
        _isStreaming = isStreaming;
    }

    internal Action<string>? LinkClicked { get; private set; }

    internal TextEffect? TextReveal { get; private set; }

    internal MarkdownPacing CurrentPacing { get; private set; } = MarkdownPacing.Immediate;

    internal Func<string, string, Node?>? ImageFactory { get; private set; }

    internal Action<ListItem, bool>? TaskToggled { get; private set; }

    internal ICodeHighlighter? CodeHighlighter { get; private set; }

    internal string CopyText { get; private set; } = "Copy";

    /// <summary>
    /// What a click (or <c>Enter</c>) on a link does, given its destination, in place of opening it. Without it, a link
    /// opens in the system's program for its address (<see cref="UriLauncher.Open(string)"/>: http, https and mailto
    /// only; other addresses and relative ones open nothing).
    /// </summary>
    /// <param name="onClick">Called with the link's destination as written, escapes and entities resolved.</param>
    public MarkdownView OnLinkClick(Action<string> onClick)
    {
        ArgumentNullException.ThrowIfNull(onClick);
        LinkClicked = onClick;
        return this;
    }

    /// <summary>
    /// How text that arrives while streaming appears: each new stretch of a paragraph, heading, cell or code block plays
    /// <paramref name="effect"/> (see <see cref="TextEffects"/>), and other new blocks fade in. Without it, new text
    /// simply appears. Text shown when the view opens, or set while not streaming, is never revealed.
    /// </summary>
    /// <param name="effect">The text effect.</param>
    public MarkdownView Reveal(TextEffect effect)
    {
        ArgumentNullException.ThrowIfNull(effect);
        TextReveal = effect;
        return this;
    }

    /// <summary>How text streamed in is let out onto the screen; <see cref="MarkdownPacing.Immediate"/> by default.</summary>
    /// <param name="pacing">The pacing.</param>
    public MarkdownView Pacing(MarkdownPacing pacing)
    {
        ArgumentNullException.ThrowIfNull(pacing);
        CurrentPacing = pacing;
        return this;
    }

    /// <summary>
    /// Shows images: given an image's address and its description, returns the node that shows it (most often
    /// <c>Image(...)</c>, sized), or <see langword="null"/> to show the description as text. Without it, every image is
    /// shown as its description: the view loads nothing by itself.
    /// </summary>
    /// <param name="image">Makes the node for an image's address and description.</param>
    public MarkdownView Images(Func<string, string, Node?> image)
    {
        ArgumentNullException.ThrowIfNull(image);
        ImageFactory = image;
        return this;
    }

    /// <summary>
    /// Lets the user check and uncheck task list items (<c>- [ ]</c>): called with the item and its new state. Without
    /// it, task check boxes are shown but cannot be changed. The view does not change the text itself.
    /// </summary>
    /// <param name="onToggle">Called with the item and whether it is now checked.</param>
    public MarkdownView OnTaskToggle(Action<ListItem, bool> onToggle)
    {
        ArgumentNullException.ThrowIfNull(onToggle);
        TaskToggled = onToggle;
        return this;
    }

    /// <summary>
    /// Colours the code in code blocks by their language, in colours that follow the theme; code streamed in is coloured
    /// as it arrives. Without it, and for a language the highlighter does not know, code is shown in one colour.
    /// </summary>
    /// <param name="highlighter">The highlighter: <c>Fuju.Editor</c>'s <c>SyntaxHighlighter.Default</c>, or one of the application's own.</param>
    public MarkdownView HighlightCode(ICodeHighlighter highlighter)
    {
        ArgumentNullException.ThrowIfNull(highlighter);
        CodeHighlighter = highlighter;
        return this;
    }

    /// <summary>The label of a code block's copy button; "Copy" by default, for applications in other languages.</summary>
    /// <param name="label">The label.</param>
    public MarkdownView CopyLabel(string label)
    {
        ArgumentNullException.ThrowIfNull(label);
        CopyText = label;
        return this;
    }

    /// <summary>
    /// Shows blocks of one kind with a node of the application's own, such as a code block with its own highlighting:
    /// called each time such a block is shown or changes; returning <see langword="null"/> shows the block as the view
    /// would.
    /// </summary>
    /// <typeparam name="TBlock">The kind of block: <see cref="CodeBlock"/>, <see cref="Table"/>, <see cref="Paragraph"/>...</typeparam>
    /// <param name="render">Makes the node for a block.</param>
    public MarkdownView Render<TBlock>(Func<TBlock, Node?> render)
        where TBlock : MarkdownBlock
    {
        ArgumentNullException.ThrowIfNull(render);
        (_renderers ??= [])[typeof(TBlock)] = block => render((TBlock)block);
        return this;
    }

    internal Func<MarkdownBlock, Node?>? RendererFor(MarkdownBlock block) =>
        _renderers is not null && _renderers.TryGetValue(block.GetType(), out Func<MarkdownBlock, Node?>? render) ? render : null;

    /// <inheritdoc/>
    protected override Node Build() => new DocumentRenderer(this).Build(_text, _isStreaming);
}
