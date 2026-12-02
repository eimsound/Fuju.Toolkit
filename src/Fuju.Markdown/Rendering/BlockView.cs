using Fuju.Fluent;

namespace Fuju.Markdown;

/// <summary>What the views of one document share: the view's settings, and whether new content is revealed now.</summary>
internal sealed class RenderContext(MarkdownView view)
{
    public MarkdownView View { get; } = view;

    /// <summary>Whether content that changes now arrived by streaming after the view first showed, and so is revealed.</summary>
    public bool Animating { get; set; }

    /// <summary>The effect new text plays now, or <see langword="null"/>.</summary>
    public TextEffect? Reveal => Animating ? View.TextReveal : null;
}

/// <summary>
/// The node that shows one block, kept for as long as the parser keeps the block object, and brought up to date when
/// the block's <see cref="MarkdownNode.Version"/> changes. Its nodes and their bindings live in a scope of its own,
/// disposed with it.
/// </summary>
internal abstract class BlockView
{
    private int _version = -1;
    private Node? _node;

    protected BlockView(RenderContext context, MarkdownBlock block, Scope? parent)
    {
        Context = context;
        Block = block;
        Scope = new Scope(parent);
    }

    public RenderContext Context { get; }

    public MarkdownBlock Block { get; }

    public Scope Scope { get; }

    public Node Node => _node ?? throw new InvalidOperationException("The view is not built.");

    /// <summary>Whether the view reveals its new text itself; others fade in as a whole when they appear while streaming.</summary>
    protected virtual bool RevealsText => false;

    /// <summary>Makes the view's node and shows the block's content.</summary>
    public void Initialize()
    {
        _node = Scope.Run(Build);
        Refresh();
        if (Context.Animating && Context.View.TextReveal is not null && !RevealsText)
            _node.Enter(static s => s.Opacity(0), FluentMotion.ControlNormal);
    }

    /// <summary>Shows the block's content again if it changed since the view last showed it.</summary>
    public void Refresh()
    {
        if (_version == Block.Version)
            return;
        _version = Block.Version;
        Scope.Run(Update);
    }

    public void Dispose() => Scope.Dispose();

    protected abstract Node Build();

    protected abstract void Update();

    /// <summary>The view for a block: the application's own renderer's, or the built-in one for its kind.</summary>
    public static BlockView Create(RenderContext context, MarkdownBlock block, Scope? parent)
    {
        BlockView view = context.View.RendererFor(block) is { } render
            ? new CustomBlockView(context, block, parent, render)
            : CreateBuiltIn(context, block, parent);
        view.Initialize();
        return view;
    }

    internal static BlockView CreateBuiltIn(RenderContext context, MarkdownBlock block, Scope? parent) => block switch
    {
        Paragraph or Heading => new TextBlockView(context, block, parent),
        CodeBlock => new CodeBlockView(context, block, parent),
        ListBlock => new ListView(context, block, parent),
        ListItem => new ListItemView(context, block, parent),
        BlockQuote => new QuoteView(context, block, parent),
        Table => new TableView(context, block, parent),
        ThematicBreak => new BreakView(context, block, parent),
        HtmlBlock => new HtmlBlockView(context, block, parent),
        _ => throw new InvalidOperationException($"No view for {block.GetType().Name}."),
    };
}

/// <summary>
/// Keeps a container's children in step with a list of blocks: a block it already shows keeps its view (brought up to
/// date), a new block gets a new view, and the views of blocks gone are removed and disposed.
/// </summary>
internal sealed class BlockChildren(Node container, RenderContext context, Scope? scope)
{
    private readonly List<BlockView> _views = [];
    private readonly List<Node> _nodes = [];
    private readonly Dictionary<MarkdownBlock, BlockView> _byBlock = new(ReferenceEqualityComparer.Instance);

    public IReadOnlyList<BlockView> Views => _views;

    public void Sync(IReadOnlyList<MarkdownBlock> blocks)
    {
        bool same = blocks.Count == _views.Count;
        for (int i = 0; same && i < blocks.Count; i++)
            same = ReferenceEquals(blocks[i], _views[i].Block);
        if (same)
        {
            foreach (BlockView view in _views)
                view.Refresh();
            return;
        }

        _byBlock.Clear();
        foreach (BlockView view in _views)
            _byBlock[view.Block] = view;
        _views.Clear();
        _nodes.Clear();
        foreach (MarkdownBlock block in blocks)
        {
            if (_byBlock.Remove(block, out BlockView? view))
                view.Refresh();
            else
                view = BlockView.Create(context, block, scope);
            _views.Add(view);
            _nodes.Add(view.Node);
        }

        foreach (BlockView gone in _byBlock.Values)
        {
            container.Detach(gone.Node);
            gone.Dispose();
        }

        _byBlock.Clear();
        container.ReplaceChildren(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_nodes));
    }

    public void Dispose()
    {
        foreach (BlockView view in _views)
            view.Dispose();
    }
}
