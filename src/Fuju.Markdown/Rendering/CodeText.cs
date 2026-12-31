using System.Runtime.InteropServices;
using static Fuju.UI;

namespace Fuju.Markdown;

/// <summary>
/// Shows a code block's code as the spans of a text node, one for each stretch of a colour on a line, or one for all of
/// it without a highlighter. When the code changes, it is coloured again from the first line that changed, and the
/// spans that stay are kept: code streamed in touches its last line alone.
/// </summary>
internal sealed class CodeText(TextNode node)
{
    private readonly List<Line> _lines = [];
    private readonly List<Run> _runs = [];
    private readonly List<Run> _next = [];
    private readonly List<CodeToken> _tokens = [];
    private readonly List<TextSpan> _spans = [];
    private ICodeLineHighlighter? _highlighter;

    /// <summary>The code shown.</summary>
    public string Text { get; private set; } = "";

    /// <summary>Shows code coloured by a highlighter, or in one colour for none.</summary>
    /// <returns>Where the code starts to differ from what was shown before.</returns>
    public int Update(string code, ICodeLineHighlighter? highlighter)
    {
        string old = Text;
        int common = old.AsSpan().CommonPrefixLength(code);
        bool recolor = !ReferenceEquals(highlighter, _highlighter);
        if (common == old.Length && common == code.Length && !recolor)
            return common;

        _highlighter = highlighter;
        Text = code;
        int line = 0;
        if (recolor || highlighter is null)
            _lines.Clear();
        else
            line = Math.Max(0, LineAt(common)); // The line the change starts on; those before it stay.
        int kept = line < _lines.Count ? _lines[line].Run : 0;
        Collect(line);

        // The runs that are as they were at either end keep their spans.
        ReadOnlySpan<Run> before = CollectionsMarshal.AsSpan(_runs)[kept..], after = CollectionsMarshal.AsSpan(_next);
        int prefix = 0, suffix = 0;
        while (prefix < before.Length && prefix < after.Length && Same(before[prefix], after[prefix]))
            prefix++;
        while (suffix < before.Length - prefix && suffix < after.Length - prefix && Same(before[^(suffix + 1)], after[^(suffix + 1)]))
            suffix++;

        // Next to them, one that keeps its colour keeps its span too, with its new text: the last word, as it grows.
        while (prefix < before.Length - suffix && prefix < after.Length - suffix && before[prefix].Color == after[prefix].Color)
        {
            TextSpan span = node.Spans[kept + prefix];
            ReadOnlySpan<char> was = before[prefix].In(old), now = after[prefix].In(code);
            if (now.StartsWith(was))
                span.Append(now[was.Length..]);
            else
                span.Text = now.ToString();
            prefix++;
        }

        _spans.Clear();
        foreach (Run run in after[prefix..^suffix])
        {
            TextSpan span = Span(run.In(code).ToString());
            _spans.Add(run.Color is { } color ? span.Color(color) : span);
        }

        int replaced = before.Length - prefix - suffix;
        if (replaced > 0 || _spans.Count > 0)
        {
            if (node.Spans.Length == 0)
                node.SetSpans(CollectionsMarshal.AsSpan(_spans));
            else
                node.ReplaceSpans(kept + prefix, replaced, CollectionsMarshal.AsSpan(_spans));
        }

        _spans.Clear();
        CollectionsMarshal.SetCount(_runs, kept);
        _runs.AddRange(_next);
        return common;

        bool Same(in Run a, in Run b) => a.Color == b.Color && a.In(old).SequenceEqual(b.In(code));
    }

    /// <summary>The last line that starts at or before an index, or -1 when there are none.</summary>
    private int LineAt(int index)
    {
        int low = 0, high = _lines.Count;
        while (low < high)
        {
            int middle = (low + high) / 2;
            if (_lines[middle].Start <= index)
                low = middle + 1;
            else
                high = middle;
        }

        return low - 1;
    }

    /// <summary>Colours the lines from one on, into the runs to show next.</summary>
    private void Collect(int line)
    {
        _next.Clear();
        if (_highlighter is null)
        {
            if (Text.Length > 0)
                _next.Add(new Run(0, Text.Length, null));
            return;
        }

        (int start, int state, int kept) = line < _lines.Count
            ? (_lines[line].Start, _lines[line].State, _lines[line].Run)
            : (0, _highlighter.InitialState, 0);
        CollectionsMarshal.SetCount(_lines, Math.Min(line, _lines.Count));
        while (start < Text.Length)
        {
            _lines.Add(new Line(start, state, kept + _next.Count));
            int length = Text.AsSpan(start).IndexOf('\n');
            int end = length < 0 ? Text.Length : start + length;
            _tokens.Clear();
            state = _highlighter.HighlightLine(Text.AsSpan(start, end - start), state, _tokens);
            int first = _next.Count, at = start;
            foreach (CodeToken token in _tokens)
            {
                int from = Math.Max(at, start + token.Start), to = Math.Min(end, start + token.Start + token.Length);
                if (from >= to)
                    continue;
                Add(first, at, from, null);
                Add(first, from, to, token.Color);
                at = to;
            }

            Add(first, at, end, null);
            if (length >= 0)
            {
                // The line break goes with the line's last run: it has no colour to show.
                if (_next.Count > first)
                    _next[^1] = new Run(_next[^1].Start, _next[^1].Length + 1, _next[^1].Color);
                else
                    _next.Add(new Run(end, 1, null));
                end++;
            }

            start = end;
        }
    }

    private void Add(int first, int start, int end, ColorToken? color)
    {
        if (start >= end)
            return;
        if (_next.Count > first && _next[^1].Color == color)
            _next[^1] = new Run(_next[^1].Start, end - _next[^1].Start, color);
        else
            _next.Add(new Run(start, end - start, color));
    }

    /// <summary>A line: where it starts, the state it starts in and its first run.</summary>
    private readonly struct Line(int start, int state, int run)
    {
        public int Start { get; } = start;

        public int State { get; } = state;

        public int Run { get; } = run;
    }

    /// <summary>A stretch of one colour; null is the text's own.</summary>
    private readonly struct Run(int start, int length, ColorToken? color)
    {
        public int Start { get; } = start;

        public int Length { get; } = length;

        public ColorToken? Color { get; } = color;

        public ReadOnlySpan<char> In(string code) => code.AsSpan(Start, Length);
    }
}
