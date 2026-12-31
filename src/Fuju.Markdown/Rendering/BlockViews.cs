using Fuju.Fluent;
using static Fuju.Fluent.FluentUI;
using static Fuju.UI;

namespace Fuju.Markdown;

/// <summary>A paragraph or a heading: one wrapping text node of the block's inlines.</summary>
internal sealed class TextBlockView(RenderContext context, MarkdownBlock block, Scope? parent) : BlockView(context, block, parent)
{
    private TextNode? _text;
    private InlineText? _inlines;
    private int _level;

    protected override bool RevealsText => true;

    protected override Node Build()
    {
        _text = Text(Array.Empty<TextSpan>()).Wrap();
        _inlines = new InlineText(_text, Context);
        return _text;
    }

    protected override void Update()
    {
        if (Block is Heading heading && heading.Level != _level)
        {
            _level = heading.Level;
            _text!.TextStyle(MarkdownStyles.Heading(_level)).Heading(_level);
        }

        _inlines!.Update(((InlineBlock)Block).Inlines);
    }
}

/// <summary>A code block: a card with the language and a copy button above the code, which scrolls sideways rather than wrapping.</summary>
internal sealed class CodeBlockView(RenderContext context, MarkdownBlock block, Scope? parent) : BlockView(context, block, parent)
{
    private TextNode? _code;
    private CodeText? _text;
    private TextNode? _language;
    private string? _named;
    private ICodeLineHighlighter? _highlighter;

    protected override bool RevealsText => true;

    protected override Node Build()
    {
        _code = Text(Array.Empty<TextSpan>()).Font(MarkdownStyles.Mono).TextSpacingTrim(Typography.TextSpacingTrim.SpaceAll); // Code keeps its columns.
        _text = new CodeText(_code);
        _language = Text("").TextStyle(FluentTextStyles.Caption).Foreground(MarkdownStyles.SecondaryText);
        Node header = Row(_language, Spacer(), SubtleButton(() => Context.View.CopyText ?? ControlStrings.Current.Copy, CopyCode))
            .AlignItems(Align.Center)
            .Padding(new Insets(MarkdownStyles.CardPadding, 4, 4, 0));
        Node body = ScrollView(Column(_code).Padding(new Insets(MarkdownStyles.CardPadding, 4, MarkdownStyles.CardPadding, MarkdownStyles.CardPadding)), ScrollAxes.Horizontal);
        return Column(header, body)
            .Background(MarkdownStyles.CodeBlockBackground)
            .Border(1, MarkdownStyles.CardBorder)
            .CornerRadius(MarkdownStyles.CardRadius);
    }

    protected override void Update()
    {
        var block = (CodeBlock)Block;
        if (_named != block.Language)
        {
            _named = block.Language;
            _language!.Content = _named;
            _highlighter = Context.View.CodeHighlighter?.ForLanguage(_named);
        }

        string code = block.Code.EndsWith('\n') ? block.Code[..^1] : block.Code;
        int common = _text!.Update(code, _highlighter);
        if (Context.Reveal is { } effect && code.Length > common)
            _code!.Reveal(common, code.Length, effect, TimeSpan.Zero);
    }

    private void CopyCode()
    {
        if (Node.WindowHost?.Clipboard is { } clipboard)
            _ = clipboard.SetTextAsync(_text!.Text).AsTask();
    }
}

/// <summary>A list: its items one under another, closer together in a tight list.</summary>
internal sealed class ListView(RenderContext context, MarkdownBlock block, Scope? parent) : BlockView(context, block, parent)
{
    private ColumnLayout? _column;
    private BlockChildren? _items;
    private bool? _tight;

    protected override Node Build()
    {
        _column = Column();
        _items = new BlockChildren(_column, Context, Scope);
        return _column;
    }

    protected override void Update()
    {
        var list = (ListBlock)Block;
        if (_tight != list.IsTight)
        {
            _tight = list.IsTight;
            _column!.Gap(list.IsTight ? MarkdownStyles.TightItemGap : MarkdownStyles.BlockGap);
        }

        _items!.Sync(list.Children);
        int depth = 0;
        for (ContainerBlock? b = list.Parent; b is not null; b = b.Parent)
        {
            if (b is ListBlock)
                depth++;
        }

        for (int i = 0; i < _items.Views.Count; i++)
        {
            if (_items.Views[i] is ListItemView item)
                item.SetMarker(list.IsOrdered ? $"{list.Start + i}{list.Delimiter}" : Bullet(depth), list.IsTight);
        }
    }

    private static string Bullet(int depth) => (depth % 3) switch
    {
        0 => "•",
        1 => "◦",
        _ => "▪",
    };
}

/// <summary>A list item: its marker (or its task check box) beside its blocks.</summary>
internal sealed class ListItemView(RenderContext context, MarkdownBlock block, Scope? parent) : BlockView(context, block, parent)
{
    private RowLayout? _row;
    private TextNode? _marker;
    private Node? _check;
    private ColumnLayout? _content;
    private BlockChildren? _children;
    private readonly Signal<bool> _checked = new(false);
    private bool _isTask;

    protected override Node Build()
    {
        _marker = Text("").Foreground(MarkdownStyles.SecondaryText).TextAlign(TextAlignment.End).Width(MarkdownStyles.MarkerWidth);
        _content = Column();
        _children = new BlockChildren(_content, Context, Scope);
        _row = Row(_marker, _content.Grow()).Gap(6);
        return _row;
    }

    public void SetMarker(string marker, bool tight)
    {
        _marker!.Content = marker;
        _content!.Gap(tight ? MarkdownStyles.TightItemGap : MarkdownStyles.BlockGap);
    }

    protected override void Update()
    {
        var item = (ListItem)Block;
        bool isTask = item.TaskChecked.HasValue;
        _checked.Value = item.TaskChecked == true;
        if (isTask != _isTask)
        {
            _isTask = isTask;
            if (isTask)
            {
                MarkdownView view = Context.View;
                // In the marker's column, and no taller than a line of body text (the box's side), so that it sits
                // on the item's first line as a marker does and a task list is as tight as any other.
                _check ??= CheckBox(() => _checked.Value, value =>
                {
                    if (view.TaskToggled is { } toggled)
                        toggled(item, value);
                })
                    .MinHeight(CheckBoxStyles.BoxSize)
                    .Width(MarkdownStyles.MarkerWidth)
                    .Justify(Justify.End)
                    .Enabled(view.TaskToggled is not null);
                _row!.Detach(_marker!);
                _row.ReplaceChildren([_check, _content!]);
            }
            else
            {
                _row!.Detach(_check!);
                _row.ReplaceChildren([_marker!, _content!]);
            }
        }

        _children!.Sync(item.Children);
    }
}

/// <summary>A block quote: a bar at its start, its blocks in the secondary text colour.</summary>
internal sealed class QuoteView(RenderContext context, MarkdownBlock block, Scope? parent) : BlockView(context, block, parent)
{
    private BlockChildren? _children;

    protected override Node Build()
    {
        ColumnLayout content = Column().Gap(MarkdownStyles.BlockGap);
        _children = new BlockChildren(content, Context, Scope);
        // The bar is the content's start border: a node beside the content would not stretch to its height, which a
        // row does not know before measuring its children.
        return content
            .Border(new Insets(MarkdownStyles.QuoteBarWidth, 0, 0, 0), MarkdownStyles.QuoteBar)
            .Padding(start: MarkdownStyles.QuoteBarWidth + MarkdownStyles.CardPadding, top: 0, end: 0, bottom: 0)
            .Foreground(MarkdownStyles.SecondaryText);
    }

    protected override void Update() => _children!.Sync(((BlockQuote)Block).Children);
}

/// <summary>A thematic break: a divider.</summary>
internal sealed class BreakView(RenderContext context, MarkdownBlock block, Scope? parent) : BlockView(context, block, parent)
{
    protected override Node Build() => Column(Separator(Orientation.Horizontal)).Padding(new Insets(0, 4));

    protected override void Update()
    {
    }
}

/// <summary>An HTML block, shown as written: the view renders no HTML.</summary>
internal sealed class HtmlBlockView(RenderContext context, MarkdownBlock block, Scope? parent) : BlockView(context, block, parent)
{
    private TextNode? _text;

    protected override Node Build() => _text = Text("").Font(MarkdownStyles.Mono).TextSpacingTrim(Typography.TextSpacingTrim.SpaceAll)
        .Foreground(MarkdownStyles.SecondaryText).Wrap();

    protected override void Update() => _text!.Content = ((HtmlBlock)Block).Html.TrimEnd('\n');
}

/// <summary>A block the application shows with its own renderer, or as the view would where the renderer returns nothing.</summary>
internal sealed class CustomBlockView(RenderContext context, MarkdownBlock block, Scope? parent, Func<MarkdownBlock, Node?> render)
    : BlockView(context, block, parent)
{
    private StackLayout? _host;
    private Node? _content;
    private BlockView? _builtIn;
    private Scope? _customScope;

    protected override Node Build() => _host = Stack();

    protected override void Update()
    {
        // Each call's node and its bindings live in a scope of their own, disposed when the next call replaces them.
        Scope? scope = new Scope(Scope);
        Node? next = scope.Run(() => render(Block));
        if (next is null)
        {
            scope.Dispose();
            scope = null;
            _builtIn ??= CreateBuiltInView();
            _builtIn.Refresh();
            next = _builtIn.Node;
        }

        if (!ReferenceEquals(next, _content))
        {
            if (_content is not null)
                _host!.Detach(_content);
            _host!.ReplaceChildren([next]);
            _content = next;
        }

        _customScope?.Dispose();
        _customScope = scope;
        if (scope is not null && _builtIn is not null)
        {
            _builtIn.Dispose();
            _builtIn = null;
        }
    }

    private BlockView CreateBuiltInView()
    {
        BlockView view = CreateBuiltIn(Context, Block, Scope);
        view.Initialize();
        return view;
    }
}
