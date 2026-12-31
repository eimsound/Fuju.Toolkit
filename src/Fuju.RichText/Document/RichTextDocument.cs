using Fuju.Editor;
using System.Text;

namespace Fuju.RichText;

/// <summary>
/// The rich text an editor (<c>RichTextNode</c>) edits: paragraphs with their formats, and the text's runs of character
/// formats, kept as edits shift them. The text is a rope indexed by paragraph, so that typing, reading a paragraph and
/// finding the paragraph of an offset take time in proportion to the edit, not the document. It is tracked state: a
/// lambda that reads <see cref="Text"/>, <see cref="Length"/>, <see cref="ParagraphCount"/>, <see cref="Version"/>,
/// <see cref="CanUndo"/> or <see cref="CanRedo"/> runs again after each change.
/// </summary>
/// <remarks>
/// <para>
/// Paragraphs are separated by <c>\n</c>; a line break inside a paragraph (Shift+Enter, HTML's <c>&lt;br&gt;</c>) is
/// U+2028 (<see cref="LineBreak"/>); an inline object is U+FFFC with the object in its format. Text given to the
/// document has its other line and paragraph separators made one of these two.
/// </para>
/// <para>
/// Each paragraph ends in a mark, its separator, whose character format is the one typing takes while the paragraph
/// is empty. Joining two paragraphs keeps the first one's paragraph format.
/// </para>
/// <para>
/// Undo belongs to the document: every editor showing it shares one history. Typing is grouped into one step per word,
/// as Fuju's text box groups it: a step ends where a space follows a word, when the caret moves, or when another kind
/// of edit happens; consecutive backspaces are one step, and so are consecutive forward deletions.
/// <see cref="BeginUndoGroup"/> and <see cref="EndUndoGroup"/> make several edits one step, as WinUI's
/// <c>ITextDocument</c> does.
/// </para>
/// <para>
/// The document holds accepted text alone. What an input method composes shows in its own editor until it is entered,
/// as one change and one undo step.
/// </para>
/// </remarks>
public sealed partial class RichTextDocument : Observable
{
    /// <summary>The character of a line break inside a paragraph: U+2028 LINE SEPARATOR.</summary>
    public const char LineBreak = '\u2028';

    private readonly Rope _rope = new();
    private readonly List<ParagraphData> _paragraphs = [];
    private readonly List<FormatRun> _tail = [];
    private readonly List<FormatRun> _scratch = [];
    private int _version;
    private int _lineBreaks;
    private char[] _buffer = new char[256];

    /// <summary>Creates a document of plain text: each line a paragraph in the default formats.</summary>
    public RichTextDocument(string text = "")
        : this(RichTextFragment.FromText(text ?? throw new ArgumentNullException(nameof(text))))
    {
    }

    /// <summary>Creates a document holding a fragment (an import, a copy of another document).</summary>
    public RichTextDocument(RichTextFragment content)
    {
        ArgumentNullException.ThrowIfNull(content);
        LoadCore(content);
    }

    /// <summary>Raised after each change, whoever made it (an editor, an undo, or code).</summary>
    public event Action<RichTextChange>? DocumentChanged;

    /// <summary>
    /// The whole text: paragraphs separated by <c>\n</c>, line breaks U+2028, objects U+FFFC. Reading it builds the
    /// string. <see cref="Load"/> replaces the content.
    /// </summary>
    public string Text
    {
        get
        {
            Track(ref _version);
            return _rope.ToString();
        }
    }

    /// <summary>The length of the text, in UTF-16 code units.</summary>
    public int Length
    {
        get
        {
            Track(ref _version);
            return _rope.Length;
        }
    }

    /// <summary>The number of paragraphs: one more than the paragraph breaks.</summary>
    public int ParagraphCount
    {
        get
        {
            Track(ref _version);
            return _paragraphs.Count;
        }
    }

    /// <summary>A number that increases with every change.</summary>
    public int Version
    {
        get
        {
            Track(ref _version);
            return _version;
        }
    }

    /// <summary>The text of a range.</summary>
    public string GetText(int start, int end)
    {
        CheckRange(start, end);
        return _rope.GetText(start, end - start);
    }

    /// <summary>Where a paragraph starts.</summary>
    public int GetParagraphStart(int paragraph) => _rope.LineStart(paragraph);

    /// <summary>A paragraph's length, without its separator.</summary>
    public int GetParagraphLength(int paragraph) => _rope.LineLength(paragraph);

    /// <summary>The paragraph an offset is in; an offset at a separator is in the paragraph it ends.</summary>
    public int GetParagraphOf(int offset) => _rope.LineOf(Math.Clamp(offset, 0, _rope.Length));

    /// <summary>A paragraph's format.</summary>
    public ParagraphFormat GetParagraphFormat(int paragraph) => _paragraphs[paragraph].Format;

    /// <summary>A paragraph's runs, sorted and covering its text (none for an empty paragraph); valid until the next change.</summary>
    public ReadOnlySpan<FormatRun> GetRuns(int paragraph) => _paragraphs[paragraph].RunSpan;

    /// <summary>The format of a paragraph's mark: what typing takes in it while it is empty.</summary>
    public CharacterFormat GetParagraphMark(int paragraph) => _paragraphs[paragraph].Mark;

    /// <summary>The format of the character at an offset (the paragraph mark's at a separator or the end).</summary>
    public CharacterFormat GetFormatAt(int offset)
    {
        int p = GetParagraphOf(offset);
        return _paragraphs[p].FormatAt(offset - _rope.LineStart(p));
    }

    /// <summary>
    /// The format typing at an offset takes: the character's before it, or at a paragraph's start the first
    /// character's, or in an empty paragraph its mark's; never an object, and never a link the offset ends.
    /// </summary>
    public CharacterFormat TypingFormatAt(int offset)
    {
        int p = GetParagraphOf(offset);
        ParagraphData data = _paragraphs[p];
        int local = offset - _rope.LineStart(p);
        CharacterFormat format = data.RunCount == 0 ? data.Mark : data.FormatAt(local > 0 ? local - 1 : 0);
        if (format.Object is not null)
            format = format with { Object = null };
        if (format.Link is { } link && local > 0 && (local >= data.Length || data.FormatAt(local).Link != link))
            format = format with { Link = null }; // Ours: text typed after a link is not part of it.
        return format;
    }

    /// <summary>
    /// The character format of a range: its first character's, and the properties that differ across it (paragraph
    /// marks not counted). For an empty range, the format typing there takes.
    /// </summary>
    public CharacterFormatState GetCharacterFormatState(int start, int end)
    {
        CheckRange(start, end);
        if (start == end)
            return new CharacterFormatState(TypingFormatAt(start), CharacterProperties.None);
        int p = GetParagraphOf(start), q = GetParagraphOf(end);
        CharacterFormat? first = null;
        CharacterProperties mixed = CharacterProperties.None;
        for (int i = p; i <= q; i++)
        {
            int ps = _rope.LineStart(i);
            int s = Math.Max(0, start - ps), e = Math.Min(_rope.LineLength(i), end - ps);
            int at = 0;
            foreach (FormatRun run in _paragraphs[i].RunSpan)
            {
                int runEnd = at + run.Length;
                if (runEnd > s && at < e)
                {
                    if (first is null)
                        first = run.Format;
                    else
                        mixed |= CharacterFormatState.Differences(first, run.Format);
                }

                at = runEnd;
            }
        }

        return new CharacterFormatState(first ?? _paragraphs[p].Mark, mixed);
    }

    /// <summary>The paragraph format of the paragraphs a range touches: the first one's, and the properties that differ.</summary>
    public ParagraphFormatState GetParagraphFormatState(int start, int end)
    {
        CheckRange(start, end);
        int p = GetParagraphOf(start), q = GetParagraphOf(end);
        ParagraphFormat first = _paragraphs[p].Format;
        ParagraphProperties mixed = ParagraphProperties.None;
        for (int i = p + 1; i <= q; i++)
            mixed |= ParagraphFormatState.Differences(first, _paragraphs[i].Format);
        return new ParagraphFormatState(first, mixed);
    }

    /// <summary>A copy of a range with its formats: what is cut or copied.</summary>
    public RichTextFragment GetFragment(int start, int end)
    {
        CheckRange(start, end);
        Capture(start, end, out string text, out FormatRun[] runs, out ParagraphFormat[] formats);
        return new RichTextFragment(text, runs, formats);
    }

    /// <summary>The whole document as a fragment.</summary>
    public RichTextFragment ToFragment() => GetFragment(0, _rope.Length);

    // ---- For the editor and the view ----

    /// <summary>The number of line breaks (U+2028) in the text.</summary>
    internal int LineBreakCount => _lineBreaks;

    internal int VersionUntracked => _version;

    internal int LengthUntracked => _rope.Length;

    internal int ParagraphCountUntracked => _paragraphs.Count;

    internal char CharAt(int offset) => _rope[offset];

    internal ParagraphData Paragraph(int index) => _paragraphs[index];

    /// <summary>A range's characters without allocating: a span into the rope, or a copy in a buffer reused by the next call.</summary>
    internal ReadOnlySpan<char> Span(int start, int length)
    {
        if (_rope.TryGetSpan(start, length, out ReadOnlySpan<char> span))
            return span;
        if (_buffer.Length < length)
            _buffer = new char[Math.Max(length, _buffer.Length * 2)];
        _rope.CopyTo(start, _buffer.AsSpan(0, length));
        return _buffer.AsSpan(0, length);
    }

    /// <summary>A paragraph's characters without allocating, as <see cref="Span"/>.</summary>
    internal ReadOnlySpan<char> ParagraphSpan(int paragraph)
    {
        int start = _rope.LineStart(paragraph);
        return Span(start, _rope.LineLength(paragraph));
    }

    // ---- Changing the content, without the undo history ----

    private void LoadCore(RichTextFragment content)
    {
        _rope.Load("");
        _paragraphs.Clear();
        _paragraphs.Add(new ParagraphData(content.Paragraphs[0], CharacterFormat.Default));
        _lineBreaks = 0;
        ReplaceCore(0, 0, content.Text, AsSpan(content.Runs), AsSpan(content.Paragraphs), notify: false);
        _paragraphs[0].Format = content.Paragraphs[0];
        if (_paragraphs.Count == 1 && content.Runs.Count > 0 && content.Text.Length == 0)
            _paragraphs[0].Mark = content.Runs[0].Format;
    }

    private static ReadOnlySpan<T> AsSpan<T>(IReadOnlyList<T> list) => list switch
    {
        T[] array => array,
        List<T> l => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(l),
        _ => list.ToArray(),
    };

    /// <summary>The text, runs (marks included) and paragraph formats of a range.</summary>
    private void Capture(int start, int end, out string text, out FormatRun[] runs, out ParagraphFormat[] formats)
    {
        int p = _rope.LineOf(start), q = _rope.LineOf(end);
        text = _rope.GetText(start, end - start);
        formats = new ParagraphFormat[q - p + 1];
        for (int i = p; i <= q; i++)
            formats[i - p] = _paragraphs[i].Format;
        if (end == start)
        {
            runs = [];
            return;
        }

        _scratch.Clear();
        CaptureRuns(start, end, p, q, _scratch);
        runs = _scratch.ToArray();
    }

    private void CaptureRuns(int start, int end, int p, int q, List<FormatRun> into)
    {
        for (int i = p; i <= q; i++)
        {
            int ps = _rope.LineStart(i);
            int length = _rope.LineLength(i);
            _paragraphs[i].CopyRuns(Math.Max(0, start - ps), Math.Min(length, end - ps), into);
            if (i < q)
                ParagraphData.AddMerged(into, new FormatRun(1, _paragraphs[i].Mark));
        }
    }

    /// <summary>
    /// Replaces a range with text whose runs cover it (a <c>\n</c>'s run is the mark of the paragraph it ends) and
    /// whose paragraphs after each <c>\n</c> take <paramref name="formats"/>[1..]. The paragraph the range starts in
    /// keeps its format; the paragraph the range ends in gives the last paragraph its mark. Exactly reverses itself:
    /// replacing the result with what <see cref="Capture"/> gave before restores text, runs and formats.
    /// </summary>
    internal void ReplaceCore(int start, int end, ReadOnlySpan<char> text, ReadOnlySpan<FormatRun> runs, ReadOnlySpan<ParagraphFormat> formats,
        bool notify = true)
    {
        int p = _rope.LineOf(start), q = _rope.LineOf(end);
        int ps = _rope.LineStart(p), qs = _rope.LineStart(q);
        int s = start - ps, e = end - qs;
        ParagraphData first = _paragraphs[p], last = _paragraphs[q];
        int lastLength = _rope.LineLength(q);
        CharacterFormat lastMark = last.Mark;
        for (int i = start; i < end; i++)
        {
            if (_rope[i] == LineBreak)
                _lineBreaks--;
        }

        _tail.Clear();
        last.CopyRuns(e, lastLength, _tail);
        first.Remove(s, first.Length);
        if (q > p)
            _paragraphs.RemoveRange(p + 1, q - p);
        if (end > start)
            _rope.Delete(start, end - start);
        _rope.Insert(start, text);

        // The inserted text's runs, paragraph by paragraph.
        ParagraphData current = first;
        int added = 0;
        int offset = 0;
        foreach (FormatRun run in runs)
        {
            int runEnd = offset + run.Length;
            int from = offset;
            for (int i = offset; i < runEnd; i++)
            {
                char c = text[i];
                if (c == LineBreak)
                    _lineBreaks++;
                if (c != '\n')
                    continue;
                current.Insert(current.Length, i - from, run.Format);
                current.Mark = run.Format;
                added++;
                var next = new ParagraphData(added < formats.Length ? formats[added] : current.Format, run.Format);
                _paragraphs.Insert(p + added, next);
                current = next;
                from = i + 1;
            }

            current.Insert(current.Length, runEnd - from, run.Format);
            offset = runEnd;
        }

        current.Insert(current.Length, CollectionsSpan(_tail));
        current.Mark = lastMark;
        _version++;
        if (notify)
        {
            Changed(ref _version);
            DocumentChanged?.Invoke(new RichTextChange(RichTextChangeKind.Text, start, end - start, text.Length, p, q - p, added, true));
        }
    }

    private static ReadOnlySpan<FormatRun> CollectionsSpan(List<FormatRun> list) => System.Runtime.InteropServices.CollectionsMarshal.AsSpan(list);

    /// <summary>Sets the runs of a range (marks included for its <c>\n</c>s), which cover it exactly.</summary>
    internal void SetRunsCore(int start, ReadOnlySpan<FormatRun> runs, bool changesLayout)
    {
        int length = 0;
        foreach (FormatRun run in runs)
            length += run.Length;
        int end = start + length;
        int p = _rope.LineOf(start), q = _rope.LineOf(end);
        int r = 0, used = 0; // The run being consumed, and how much of it is used.
        for (int i = p; i <= q; i++)
        {
            ParagraphData data = _paragraphs[i];
            int ps = _rope.LineStart(i);
            int len = _rope.LineLength(i);
            int s = Math.Max(0, start - ps), e = Math.Min(len, end - ps);
            _scratch.Clear();
            data.CopyRuns(0, s, _scratch);
            int need = e - s;
            while (need > 0)
            {
                int take = Math.Min(need, runs[r].Length - used);
                ParagraphData.AddMerged(_scratch, new FormatRun(take, runs[r].Format));
                need -= take;
                used += take;
                if (used == runs[r].Length)
                {
                    r++;
                    used = 0;
                }
            }

            data.CopyRuns(e, len, _scratch);
            data.SetRuns(_scratch);
            if (i < q)
            {
                // The paragraph's mark, inside the range.
                data.Mark = runs[r].Format;
                used++;
                if (used == runs[r].Length)
                {
                    r++;
                    used = 0;
                }
            }
        }

        _version++;
        Changed(ref _version);
        DocumentChanged?.Invoke(new RichTextChange(RichTextChangeKind.Characters, start, length, length, p, q - p, q - p, changesLayout));
    }

    /// <summary>Sets a paragraph's format.</summary>
    internal void SetParagraphCore(int paragraph, ParagraphFormat format)
    {
        _paragraphs[paragraph].Format = format;
        _version++;
        Changed(ref _version);
        int start = _rope.LineStart(paragraph);
        int length = _rope.LineLength(paragraph);
        DocumentChanged?.Invoke(new RichTextChange(RichTextChangeKind.Paragraphs, start, length, length, paragraph, 0, 0, true));
    }

    private void CheckRange(int start, int end)
    {
        if (start < 0 || end < start || end > _rope.Length)
            throw new ArgumentOutOfRangeException(nameof(end));
    }

    // ---- Normalizing text given to the document ----

    /// <summary>Whether a character is a line or paragraph separator, or a control character the document does not keep.</summary>
    internal static bool IsSpecial(char c) => c < ' ' ? c != '\t' : c is '\u0085' or '\u2028' or '\u2029';

    /// <summary>What a special character becomes: 1 a paragraph break, 2 a line break, 0 nothing.</summary>
    internal static int Classify(char c) => c switch
    {
        '\n' or '\r' or '\u000C' or '\u0085' or '\u2029' => 1,
        '\u000B' or '\u2028' => 2,
        _ => 0,
    };

    /// <summary>Text with its separators normalized (see <see cref="RichTextBuilder.AppendText"/>); the same string when it has none.</summary>
    internal static string Normalize(ReadOnlySpan<char> text, bool allowParagraphs = true)
    {
        int i = 0;
        while (i < text.Length && (!IsSpecial(text[i]) || (text[i] == '\n' && allowParagraphs) || text[i] == LineBreak))
            i++;
        if (i == text.Length)
            return text.ToString();
        var builder = new StringBuilder(text.Length);
        builder.Append(text[..i]);
        for (; i < text.Length; i++)
        {
            char c = text[i];
            if (!IsSpecial(c))
            {
                builder.Append(c);
                continue;
            }

            if (c == '\r' && i + 1 < text.Length && text[i + 1] == '\n')
                i++;
            switch (Classify(c))
            {
                case 1:
                    builder.Append(allowParagraphs ? '\n' : LineBreak);
                    break;
                case 2:
                    builder.Append(LineBreak);
                    break;
            }
        }

        return builder.ToString();
    }

    /// <summary>Checks the document's invariants, for tests: a paragraph for each line of the rope, runs that cover each paragraph, sorted, merged and never empty.</summary>
    internal void Verify()
    {
        if (_paragraphs.Count != _rope.LineCount)
            throw new InvalidOperationException($"{_paragraphs.Count} paragraphs for {_rope.LineCount} lines.");
        int breaks = 0;
        for (int i = 0; i < _rope.Length; i++)
        {
            if (_rope[i] == LineBreak)
                breaks++;
        }

        if (breaks != _lineBreaks)
            throw new InvalidOperationException($"{_lineBreaks} line breaks counted, {breaks} in the text.");
        for (int i = 0; i < _paragraphs.Count; i++)
        {
            ParagraphData data = _paragraphs[i];
            ReadOnlySpan<FormatRun> runs = data.RunSpan;
            for (int r = 0; r < runs.Length; r++)
            {
                if (runs[r].Length <= 0)
                    throw new InvalidOperationException($"Paragraph {i} has an empty run.");
                if (r > 0 && runs[r].Format.Equals(runs[r - 1].Format))
                    throw new InvalidOperationException($"Paragraph {i} has two neighbouring runs of one format.");
            }

            if (data.Length != _rope.LineLength(i))
                throw new InvalidOperationException($"Paragraph {i}'s runs cover {data.Length} characters of {_rope.LineLength(i)}.");
        }
    }
}
