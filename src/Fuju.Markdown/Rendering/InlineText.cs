using System.Text;
using Fuju.Fluent;
using static Fuju.UI;

namespace Fuju.Markdown;

/// <summary>
/// Shows a block's inlines as the spans of a text node, and brings them up to date when the inlines change by changing
/// as few spans as it can: a span whose look and text stay is kept, one whose text grows has the new text appended,
/// so that a paragraph streamed in keeps its spans, its links' focus and its selection. New text is revealed.
/// </summary>
internal sealed class InlineText(TextNode node, RenderContext context)
{
    private readonly List<Run> _runs = [];
    private readonly List<Run> _next = [];
    private readonly List<TextSpan> _spans = [];
    private readonly Stack<Frame> _stack = new();
    private readonly StringBuilder _alt = new();

    public void Update(IReadOnlyList<MarkdownInline> inlines)
    {
        _next.Clear();
        Collect(inlines);

        string before = node.Content;
        int kept = 0;
        int count = Math.Min(_runs.Count, _next.Count);
        for (; kept < count; kept++)
        {
            Run old = _runs[kept];
            Run run = _next[kept];
            if (!old.SameLook(run))
                break;
            if (old.Text == run.Text)
                continue;
            if (Has(run.Style, RunStyle.Image))
                break;

            TextSpan span = node.Spans[kept];
            if (run.Text.StartsWith(old.Text, StringComparison.Ordinal))
                span.Append(run.Text.AsSpan(old.Text.Length));
            else
                span.Text = run.Text;
            _runs[kept] = run;
        }

        if (kept < _runs.Count || kept < _next.Count)
        {
            _spans.Clear();
            for (int i = kept; i < _next.Count; i++)
                _spans.Add(CreateSpan(_next[i]));
            ReadOnlySpan<TextSpan> spans = System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_spans);
            if (node.Spans.Length == 0)
                node.SetSpans(spans);
            else
                node.ReplaceSpans(kept, _runs.Count - kept, spans);
            _runs.RemoveRange(kept, _runs.Count - kept);
            for (int i = kept; i < _next.Count; i++)
                _runs.Add(_next[i]);
            _spans.Clear();
        }

        if (context.Reveal is { } effect)
        {
            string after = node.Content;
            int common = before.AsSpan().CommonPrefixLength(after);
            if (after.Length > common)
                node.Reveal(common, after.Length, effect, TimeSpan.Zero);
        }
    }

    /// <summary>Flattens the inlines into runs of one look, without recursion (emphasis may nest thousands deep).</summary>
    private void Collect(IReadOnlyList<MarkdownInline> inlines)
    {
        _stack.Clear();
        _stack.Push(new Frame(inlines, 0, default, null));
        while (_stack.Count > 0)
        {
            Frame frame = _stack.Pop();
            if (frame.Index >= frame.Inlines.Count)
                continue;
            _stack.Push(frame with { Index = frame.Index + 1 });
            MarkdownInline inline = frame.Inlines[frame.Index];
            RunStyle style = frame.Style;
            switch (inline)
            {
                case TextInline text:
                    AddText(text.Text, style, frame.Url);
                    break;
                case LineBreakInline lineBreak:
                    AddText(lineBreak.IsHard ? "\n" : " ", style, frame.Url);
                    break;
                case HtmlInline html:
                    AddText(IsBreakTag(html.Html) ? "\n" : html.Html, style, frame.Url);
                    break;
                case CodeInline code:
                    _next.Add(new Run(code.Code, style | RunStyle.Code, frame.Url));
                    break;
                case ImageInline image:
                    _next.Add(new Run(AltText(image), style | RunStyle.Image, image.IsIncomplete ? null : image.Url));
                    break;
                case EmphasisInline emphasis:
                    _stack.Push(new Frame(emphasis.Children, 0, style | RunStyle.Italic, frame.Url));
                    break;
                case StrongInline strong:
                    _stack.Push(new Frame(strong.Children, 0, style | RunStyle.Bold, frame.Url));
                    break;
                case StrikethroughInline strike:
                    _stack.Push(new Frame(strike.Children, 0, style | RunStyle.Strikethrough, frame.Url));
                    break;
                case LinkInline link:
                    RunStyle linkStyle = (style & ~(RunStyle.Link | RunStyle.PendingLink)) | (link.IsIncomplete ? RunStyle.PendingLink : RunStyle.Link);
                    _stack.Push(new Frame(link.Children, 0, linkStyle, link.IsIncomplete ? null : link.Url));
                    break;
                case ContainerInline other:
                    _stack.Push(new Frame(other.Children, 0, style, frame.Url));
                    break;
            }
        }
    }

    private void AddText(string text, RunStyle style, string? url)
    {
        if (text.Length == 0)
            return;
        if (_next.Count > 0)
        {
            Run last = _next[^1];
            if (last.Style == style && (style & (RunStyle.Code | RunStyle.Image)) == 0 && last.Url == url)
            {
                _next[^1] = last with { Text = string.Concat(last.Text, text) };
                return;
            }
        }

        _next.Add(new Run(text, style, url));
    }

    private string AltText(ImageInline image)
    {
        _alt.Clear();
        var pending = new Stack<IReadOnlyList<MarkdownInline>>();
        var indices = new Stack<int>();
        pending.Push(image.Children);
        indices.Push(0);
        while (pending.Count > 0)
        {
            IReadOnlyList<MarkdownInline> list = pending.Peek();
            int i = indices.Pop();
            if (i >= list.Count)
            {
                pending.Pop();
                continue;
            }

            indices.Push(i + 1);
            switch (list[i])
            {
                case TextInline text:
                    _alt.Append(text.Text);
                    break;
                case CodeInline code:
                    _alt.Append(code.Code);
                    break;
                case LineBreakInline:
                    _alt.Append(' ');
                    break;
                case ContainerInline container:
                    pending.Push(container.Children);
                    indices.Push(0);
                    break;
            }
        }

        return _alt.ToString();
    }

    private static bool IsBreakTag(string html) =>
        html.Equals("<br>", StringComparison.OrdinalIgnoreCase)
        || html.Equals("<br/>", StringComparison.OrdinalIgnoreCase)
        || html.Equals("<br />", StringComparison.OrdinalIgnoreCase);

    private TextSpan CreateSpan(Run run)
    {
        TextSpan span;
        if (Has(run.Style, RunStyle.Image))
        {
            Node? image = run.Url is { } url ? context.View.ImageFactory?.Invoke(url, run.Text) : null;
            if (image is not null)
                return InlineObject(image, run.Text);
            span = Span(run.Text);
        }
        else if (Has(run.Style, RunStyle.Code))
        {
            span = Span(run.Text)
                .Font(MarkdownStyles.Mono)
                .Background(FluentColors.InlineCodeBackground)
                .Color(FluentColors.InlineCodeForeground)
                .CornerRadius(MarkdownStyles.InlineCodeRadius)
                .Padding(MarkdownStyles.InlineCodePadding);
        }
        else if (Has(run.Style, RunStyle.Link) && run.Url is { } url)
        {
            MarkdownView view = context.View;
            span = Hyperlink(run.Text, () => OpenLink(view, url));
        }
        else
        {
            span = Span(run.Text);
            if (Has(run.Style, RunStyle.PendingLink))
                span.Color(MarkdownStyles.PendingLink);
        }

        if (Has(run.Style, RunStyle.Bold))
            span.SemiBold();
        if (Has(run.Style, RunStyle.Italic))
            span.Italic(true);
        if (Has(run.Style, RunStyle.Strikethrough))
            span.Strikethrough(true);
        return span;
    }

    /// <summary>Follows a link: the application's handler, or else the system's program for its address.</summary>
    private static void OpenLink(MarkdownView view, string url)
    {
        if (view.LinkClicked is { } clicked)
            clicked(url);
        else
            _ = UriLauncher.Open(url);
    }

    private static bool Has(RunStyle style, RunStyle flag) => (style & flag) != 0;

    [Flags]
    private enum RunStyle
    {
        None = 0,
        Bold = 1,
        Italic = 2,
        Strikethrough = 4,
        Code = 8,
        Link = 16,
        PendingLink = 32,
        Image = 64,
    }

    /// <summary>A stretch of text of one look: a span. An image's text is its description; a link's url is its destination.</summary>
    private readonly struct Run(string text, RunStyle style, string? url)
    {
        public string Text { get; init; } = text;

        public RunStyle Style { get; } = style;

        public string? Url { get; } = url;

        public bool SameLook(Run other) => Style == other.Style && Url == other.Url;
    }

    private readonly struct Frame(IReadOnlyList<MarkdownInline> inlines, int index, RunStyle style, string? url)
    {
        public IReadOnlyList<MarkdownInline> Inlines { get; } = inlines;

        public int Index { get; init; } = index;

        public RunStyle Style { get; } = style;

        public string? Url { get; } = url;
    }
}
