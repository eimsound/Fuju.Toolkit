using static Fuju.UI;

namespace Fuju.Markdown;

/// <summary>
/// A <see cref="MarkdownView"/>'s working part: follows the text, lets it out at the view's pace, parses what is let
/// out incrementally, keeps a view per top-level block, and supplies the HTML and Markdown of what is copied.
/// </summary>
internal sealed class DocumentRenderer : IAnimator
{
    private readonly MarkdownView _view;
    private readonly RenderContext _context;
    private readonly IncrementalParser _parser = new(MarkdownExtensions.Gfm);
    private ColumnLayout? _root;
    private BlockChildren? _children;

    private string _arrived = "";
    private bool _streaming;
    private bool _shown;
    private int _released;
    private double _releasedExactly;
    private TimeSpan _lastTick;
    private bool _ticked;
    private bool _pacing;
    private readonly Queue<Arrival> _arrivals = new();
    private int _stamped;

    public DocumentRenderer(MarkdownView view)
    {
        _view = view;
        _context = new RenderContext(view);
    }

    public Node Build(Func<string> text, Func<bool>? isStreaming)
    {
        _root = Column().Gap(MarkdownStyles.BlockGap);
        _children = new BlockChildren(_root, _context, Scope.Current);
        _root.SelectionArea(SelectionAreaMode.Joined).SelectionContent(ProvideContent);
        Effect.Start(() =>
        {
            string value = text();
            bool streaming = isStreaming?.Invoke() ?? false;
            Reactive.Untracked(() =>
            {
                OnText(value, streaming);
                return 0;
            });
        });
        return _root;
    }

    private void OnText(string text, bool streaming)
    {
        ArgumentNullException.ThrowIfNull(text);
        bool wasStreaming = _streaming;
        _arrived = text;
        _streaming = streaming;

        // What was let out and no longer matches the text is taken back.
        int common = _parser.Text.AsSpan().CommonPrefixLength(text);
        if (_released > common)
        {
            _released = common;
            _releasedExactly = common;
        }

        if (_stamped > common)
        {
            _stamped = common;
            _arrivals.Clear();
        }

        MarkdownPacing pacing = _view.CurrentPacing;
        bool paced = _shown && !pacing.IsImmediate && (streaming || wasStreaming || _pacing);
        if (!paced || _root?.WindowHost is null)
        {
            Release(text.Length);
            return;
        }

        if (!_pacing)
        {
            _pacing = true;
            _ticked = false;
            _stamped = _released;
            _arrivals.Clear();
            _root.WindowHost.Clock.Add(this);
        }

        Show(); // Completion and text taken back show at once; what is new waits for the next frame.
    }

    /// <summary>Lets the text out to <paramref name="length"/> and shows it.</summary>
    private void Release(int length)
    {
        _released = length;
        _releasedExactly = length;
        Show();
    }

    bool IAnimator.Tick(TimeSpan now, bool reduceMotion)
    {
        TimeSpan last = _ticked ? _lastTick : now;
        double seconds = (now - last).TotalSeconds;
        _ticked = true;
        _lastTick = now;
        MarkdownPacing pacing = _view.CurrentPacing;
        int length = _arrived.Length;
        if (length > _stamped)
        {
            _arrivals.Enqueue(new Arrival(now, length)); // Arrived by this frame.
            _stamped = length;
        }

        if (reduceMotion || pacing.IsImmediate)
        {
            _releasedExactly = length;
        }
        else
        {
            // At the pace, or faster where a stretch of text would otherwise be out later than the lag after it arrived:
            // fast enough, from the last frame, to have it out by then.
            double target = _releasedExactly + pacing.CharactersPerSecond * seconds;
            foreach (Arrival arrival in _arrivals)
            {
                double behind = Math.Min(arrival.Length, length) - _releasedExactly;
                double left = (arrival.Time + pacing.MaximumLag - last).TotalSeconds;
                if (behind > 0)
                    target = Math.Max(target, _releasedExactly + (left <= seconds ? behind : behind * seconds / left));
            }

            _releasedExactly = Math.Min(length, target);
        }

        while (_arrivals.Count > 0 && _arrivals.Peek().Length <= _releasedExactly)
            _arrivals.Dequeue();

        int released = (int)_releasedExactly;
        if (released < length && released > 0 && char.IsHighSurrogate(_arrived[released - 1]))
            released--; // Never half a character.
        if (released != _released)
        {
            _released = released;
            Show();
        }

        if (_released < length)
            return true;

        // Caught up: no frames while waiting for more text, which starts pacing again.
        _pacing = false;
        if (!_streaming)
            Show(); // Complete now, if streaming ended while text was still being let out.
        return false;
    }

    private void Show()
    {
        string visible = _released == _arrived.Length ? _arrived : _arrived[.._released];
        bool complete = !_streaming && _released == _arrived.Length;
        _context.Animating = _shown && (_streaming || _pacing);
        _parser.Update(visible, complete);
        _children!.Sync(_parser.Blocks);
        _shown = true;
    }

    /// <summary>
    /// Adds the HTML and the Markdown source of the top-level blocks a selection touches to what is copied; the plain
    /// text stays the text as shown, which the participants give.
    /// </summary>
    private bool ProvideContent(SelectionPart part, SelectionContent content)
    {
        IReadOnlyList<MarkdownBlock> blocks = _parser.Blocks;
        if (blocks.Count == 0)
            return false;

        int first = part.IsWhole ? 0 : TopLevelIndex(part.StartNode);
        int last = part.IsWhole ? blocks.Count - 1 : TopLevelIndex(part.EndNode);
        if (first < 0 || last < first || last >= blocks.Count)
            return false;

        var selected = new List<MarkdownBlock>(last - first + 1);
        for (int i = first; i <= last; i++)
            selected.Add(blocks[i]);
        content.Set("text/html", HtmlRenderer.Render(selected, _parser.Context));
        string text = _parser.Text;
        int start = Math.Clamp(blocks[first].SourceStart, 0, text.Length);
        int end = Math.Clamp(blocks[last].SourceEnd, start, text.Length);
        content.Set("text/markdown", text[start..end].TrimEnd('\n'));
        return false;
    }

    /// <summary>The length the text had reached by a frame: what must be out by that frame's time plus the lag.</summary>
    private readonly struct Arrival(TimeSpan time, int length)
    {
        public TimeSpan Time { get; } = time;

        public int Length { get; } = length;
    }

    /// <summary>The index of the top-level block whose view holds <paramref name="node"/>, or -1.</summary>
    private int TopLevelIndex(Node? node)
    {
        while (node is not null && !ReferenceEquals(node.Parent, _root))
            node = node.Parent;
        return node is null ? -1 : _root!.IndexOfChild(node);
    }
}
