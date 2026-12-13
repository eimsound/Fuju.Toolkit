using System.Text;

namespace Fuju.Editor;

/// <summary>Typing with its pairs and indentation, the clipboard's edits, and the line operations.</summary>
internal sealed partial class EditorModel
{
    /// <summary>Where closing characters typed by the editor (with their opening ones) stand, for typing over them and deleting them in pairs.</summary>
    private readonly List<int> _autoClosed = [];

    /// <summary>The last text copied as whole lines (a copy without a selection), which pastes as lines above the caret.</summary>
    private string? _lineCopy;

    private void MapAutoClosed(in DocumentChange change)
    {
        if (change.IsReset)
        {
            _autoClosed.Clear();
            return;
        }

        int end = change.Start + change.RemovedLength;
        int n = 0;
        for (int i = 0; i < _autoClosed.Count; i++)
        {
            int at = _autoClosed[i];
            if (at >= change.Start && at < end)
                continue;
            _autoClosed[n++] = at >= end ? at + change.InsertedLength - change.RemovedLength : at;
        }

        _autoClosed.RemoveRange(n, _autoClosed.Count - n);
    }

    /// <summary>Forgets the closing characters it typed (the caret went elsewhere).</summary>
    public void ForgetAutoClosed() => _autoClosed.Clear();

    private bool IsAutoClosedPair(int caret)
    {
        Rope rope = _document.Rope;
        if (caret <= 0 || caret >= rope.Length || !_autoClosed.Contains(caret))
            return false;
        char open = rope[caret - 1], close = rope[caret];
        int bracket = _language.Brackets.IndexOf(open);
        return bracket >= 0 && bracket % 2 == 0 ? _language.Brackets[bracket + 1] == close : open == close && _language.Quotes.Contains(open);
    }

    /// <summary>The closing character typed with an opening one, or <c>'\0'</c> if it opens nothing the editor pairs.</summary>
    private char ClosingOf(char c)
    {
        int bracket = _language.Brackets.IndexOf(c);
        if (bracket >= 0 && bracket % 2 == 0 && c != '<')
            return _language.Brackets[bracket + 1];
        return _language.Quotes.Contains(c) ? c : '\0';
    }

    private bool IsClosingBracket(char c)
    {
        int bracket = _language.Brackets.IndexOf(c);
        return bracket >= 0 && bracket % 2 == 1;
    }

    /// <summary>
    /// Types text at every selection: a closing character the editor typed is typed over, an opening one gets its
    /// closing one where code would want it (or wraps the selection), and a closing bracket alone on a line takes the
    /// indentation of the line that opened it.
    /// </summary>
    public bool Type(string text)
    {
        if (IsReadOnly || text.Length == 0)
            return false;
        if (_composing)
            EndCompositionQuietly();
        text = CodeDocument.Normalize(text);
        Rope rope = _document.Rope;
        int count = _selections.Count;
        Span<bool> closes = count <= 64 ? stackalloc bool[count] : new bool[count];
        closes.Clear();
        char c = text.Length == 1 ? text[0] : '\0';
        char closing = c == '\0' ? '\0' : ClosingOf(c);
        for (int i = 0; i < count; i++)
        {
            EditorSelection s = _selections[i];
            int caret = s.Caret;

            // Over a closing character the editor typed.
            if (c != '\0' && s.IsEmpty && caret < rope.Length && rope[caret] == c && _autoClosed.Contains(caret))
            {
                _autoClosed.Remove(caret);
                Queue(caret, caret, "", 1, 1);
                continue;
            }

            // Around the selection.
            if (closing != '\0' && !s.IsEmpty)
            {
                string inner = rope.GetText(s.Start, s.End - s.Start);
                bool forward = s.Caret >= s.Anchor;
                int innerEnd = 1 + inner.Length;
                Queue(s.Start, s.End, string.Concat(c.ToString(), inner, closing.ToString()), forward ? 1 : innerEnd, forward ? innerEnd : 1);
                continue;
            }

            // A pair.
            if (closing != '\0' && s.IsEmpty && ShouldClose(c, closing, caret))
            {
                closes[i] = true;
                Queue(caret, caret, string.Concat(c.ToString(), closing.ToString()), 1, 1);
                continue;
            }

            // A closing bracket alone on its line.
            if (c != '\0' && s.IsEmpty && IsClosingBracket(c))
            {
                int line = LineOf(caret);
                int start = LineStart(line);
                ReadOnlySpan<char> indent = IndentOf(line);
                if (caret - start == indent.Length && caret == LineEnd(line) && indent.Length > 0)
                {
                    string outdented = MakeIndent(OpenerIndent(c, start) ?? IndentWidth(indent) - TabSize);
                    Queue(start, caret, outdented + c, outdented.Length + 1, outdented.Length + 1);
                    continue;
                }
            }

            Queue(s.Start, s.End, text);
        }

        bool done = Commit(EditKind.Typing);
        if (_selections.Count == count)
        {
            for (int i = 0; i < count; i++)
            {
                if (closes[i])
                    _autoClosed.Add(_selections[i].Caret);
            }
        }

        return done;
    }

    /// <summary>Whether an opening character typed at a caret gets its closing one: before white space, a closing bracket or the end, and a quote not inside a word.</summary>
    private bool ShouldClose(char open, char closing, int caret)
    {
        Rope rope = _document.Rope;
        if (caret < rope.Length)
        {
            char next = rope[caret];
            if (!char.IsWhiteSpace(next) && next is not (';' or ':' or '.' or ',' or '=' or '}' or ']' or ')' or '>'))
                return false;
        }

        if (open == closing)
        {
            // A quote: not after a word character (an apostrophe in "don't") nor after the same quote.
            char before = caret > 0 ? rope[caret - 1] : ' ';
            if (TextUnits.IsWordChar(before) || before == open)
                return false;
            if (caret < rope.Length && rope[caret] == open)
                return false;
        }

        return true;
    }

    /// <summary>The indentation width of the line holding the bracket a closing one would close, searching back from a line's start.</summary>
    private int? OpenerIndent(char closing, int before)
    {
        int open = FindOpening(closing, before);
        return open < 0 ? null : IndentWidth(IndentOf(LineOf(open)));
    }

    /// <summary>
    /// <c>Enter</c>: a line break at every selection, the new line indented as the one it leaves, one level more after
    /// an opening bracket, and between a pair of brackets the closing one on a line of its own.
    /// </summary>
    public bool NewLine()
    {
        if (IsReadOnly)
            return false;
        if (_composing)
            EndCompositionQuietly();
        Rope rope = _document.Rope;
        for (int i = 0; i < _selections.Count; i++)
        {
            EditorSelection s = _selections[i];
            int line = LineOf(s.Start);
            int lineStart = LineStart(line);
            ReadOnlySpan<char> indentSpan = IndentOf(line);
            int indentLength = Math.Min(indentSpan.Length, s.Start - lineStart);
            string indent = indentSpan[..indentLength].ToString();

            // White space before the caret goes from the line it leaves.
            int start = s.Start;
            while (start > lineStart + indentLength && rope[start - 1] is ' ' or '\t')
                start--;
            int end = s.End;
            int lineEnd = LineEnd(LineOf(end));
            while (end < lineEnd && rope[end] is ' ' or '\t')
                end++;

            char before = start > lineStart ? rope[start - 1] : '\0';
            char after = end < rope.Length ? rope[end] : '\0';
            int bracket = before == '\0' ? -1 : _language.Brackets.IndexOf(before);
            bool opens = bracket >= 0 && bracket % 2 == 0 && before != '<';
            if (opens && after == _language.Brackets[bracket + 1])
            {
                string inner = indent + IndentUnit;
                string text = string.Concat("\n", inner, "\n", indent);
                Queue(start, end, text, 1 + inner.Length, 1 + inner.Length);
            }
            else if (opens)
            {
                string text = "\n" + indent + IndentUnit;
                Queue(start, end, text);
            }
            else
            {
                Queue(start, end, "\n" + indent);
            }
        }

        return Commit(EditKind.Other);
    }

    /// <summary>
    /// <c>Tab</c>: indents the lines of a selection that spans lines; otherwise replaces each selection with white space
    /// to the next tab stop.
    /// </summary>
    public bool Indent()
    {
        if (IsReadOnly)
            return false;
        if (_composing)
            EndCompositionQuietly();
        bool lines = false;
        foreach (EditorSelection s in _selections)
        {
            if (!s.IsEmpty && LineOf(s.Start) != LineOf(s.End))
                lines = true;
        }

        if (lines)
            return IndentLines();
        for (int i = 0; i < _selections.Count; i++)
        {
            EditorSelection s = _selections[i];
            if (!InsertSpaces)
            {
                Queue(s.Start, s.End, "\t");
                continue;
            }

            int line = LineOf(s.Start);
            int column = TextUnits.ColumnOf(_document.LineSpan(line), s.Start - LineStart(line), TabSize);
            Queue(s.Start, s.End, new string(' ', TabSize - (column % TabSize)));
        }

        return Commit(EditKind.Other);
    }

    private bool IndentLines()
    {
        string unit = IndentUnit;
        Span<LineRange> ranges = LineRanges(stackalloc LineRange[Math.Min(_selections.Count, 64)], merge: false);
        foreach (LineRange range in ranges)
        {
            for (int line = range.First; line <= range.Last; line++)
            {
                if (LineEnd(line) > LineStart(line))
                    _edits.Add(new TextEdit(LineStart(line), LineStart(line), unit));
            }
        }

        return CommitMapped(EditKind.Other);
    }

    /// <summary><c>Shift+Tab</c>: takes a level of indentation off each line the selections touch.</summary>
    public bool Outdent()
    {
        if (IsReadOnly)
            return false;
        if (_composing)
            EndCompositionQuietly();
        Span<LineRange> ranges = LineRanges(stackalloc LineRange[Math.Min(_selections.Count, 64)], merge: false);
        foreach (LineRange range in ranges)
        {
            for (int line = range.First; line <= range.Last; line++)
            {
                ReadOnlySpan<char> indent = IndentOf(line);
                int remove = 0;
                if (indent.Length > 0 && indent[0] == '\t')
                    remove = 1;
                else
                {
                    while (remove < indent.Length && remove < TabSize && indent[remove] == ' ')
                        remove++;
                    if (remove < indent.Length && remove < TabSize && indent[remove] == '\t')
                        remove++;
                }

                if (remove > 0)
                    _edits.Add(new TextEdit(LineStart(line), LineStart(line) + remove, ""));
            }
        }

        return CommitMapped(EditKind.Other);
    }

    /// <summary>
    /// Comments out the lines the selections touch, or, when every one of them is commented already, uncomments them:
    /// with the language's line comment, or else its block comment around each selection's lines.
    /// </summary>
    public bool ToggleComment()
    {
        if (IsReadOnly)
            return false;
        if (_composing)
            EndCompositionQuietly();
        Span<LineRange> ranges = LineRanges(stackalloc LineRange[Math.Min(_selections.Count, 64)], merge: false);
        string? token = _language.LineComment;
        if (token is not null)
        {
            bool all = true;
            bool any = false;
            foreach (LineRange range in ranges)
            {
                for (int line = range.First; line <= range.Last; line++)
                {
                    ReadOnlySpan<char> text = _document.LineSpan(line).TrimStart(" \t");
                    if (text.IsEmpty)
                        continue;
                    any = true;
                    if (!text.StartsWith(token, StringComparison.Ordinal))
                        all = false;
                }
            }

            if (!any)
                all = false;
            foreach (LineRange range in ranges)
            {
                int column = int.MaxValue;
                for (int line = range.First; line <= range.Last; line++)
                {
                    ReadOnlySpan<char> indent = IndentOf(line);
                    if (indent.Length < LineEnd(line) - LineStart(line) || range.First == range.Last)
                        column = Math.Min(column, indent.Length);
                }

                for (int line = range.First; line <= range.Last; line++)
                {
                    int start = LineStart(line);
                    int length = LineEnd(line) - start;
                    ReadOnlySpan<char> indent = IndentOf(line);
                    if (all)
                    {
                        if (indent.Length == length)
                            continue;
                        int at = start + indent.Length;
                        int remove = token.Length;
                        if (at + remove < start + length && _document.Rope[at + remove] == ' ')
                            remove++;
                        _edits.Add(new TextEdit(at, at + remove, ""));
                    }
                    else if (indent.Length < length || range.First == range.Last)
                    {
                        int at = start + Math.Min(column, indent.Length);
                        _edits.Add(new TextEdit(at, at, token + " "));
                    }
                }
            }

            return CommitMapped(EditKind.Other);
        }

        if (_language.BlockComment is not { } block)
            return false;
        foreach (LineRange range in ranges)
        {
            int start = LineStart(range.First) + IndentOf(range.First).Length;
            int end = LineEnd(range.Last);
            while (end > start && _document.Rope[end - 1] is ' ' or '\t')
                end--;
            ReadOnlySpan<char> text = _document.Span(start, end - start);
            if (text.Length >= block.Start.Length + block.End.Length && text.StartsWith(block.Start, StringComparison.Ordinal)
                && text.EndsWith(block.End, StringComparison.Ordinal))
            {
                int open = block.Start.Length + (text.Length > block.Start.Length && text[block.Start.Length] == ' ' ? 1 : 0);
                int close = block.End.Length + (text.Length - block.End.Length - 1 >= open && text[^(block.End.Length + 1)] == ' ' ? 1 : 0);
                _edits.Add(new TextEdit(start, start + open, ""));
                _edits.Add(new TextEdit(end - close, end, ""));
            }
            else
            {
                _edits.Add(new TextEdit(start, start, block.Start + " "));
                _edits.Add(new TextEdit(end, end, " " + block.End));
            }
        }

        return CommitMapped(EditKind.Other);
    }

    /// <summary>Copies the lines the selections touch below them (<paramref name="down"/>), the selections going with the copies, or above them.</summary>
    public bool DuplicateLines(bool down)
    {
        if (IsReadOnly)
            return false;
        if (_composing)
            EndCompositionQuietly();
        Span<LineRange> ranges = LineRanges(stackalloc LineRange[Math.Min(_selections.Count, 64)], merge: true);
        Span<int> shifts = stackalloc int[ranges.Length];
        int shift = 0;
        for (int r = 0; r < ranges.Length; r++)
        {
            int start = LineStart(ranges[r].First);
            int end = LineEnd(ranges[r].Last);
            string block = _document.Rope.GetText(start, end - start);
            _edits.Add(new TextEdit(end, end, "\n" + block));
            shifts[r] = shift + (down ? block.Length + 1 : 0);
            shift += block.Length + 1;
        }

        Span<EditorSelection> after = _selections.Count <= 64 ? stackalloc EditorSelection[_selections.Count] : new EditorSelection[_selections.Count];
        for (int i = 0; i < _selections.Count; i++)
        {
            EditorSelection s = _selections[i];
            int r = RangeOf(ranges, LineOf(s.Start));
            after[i] = new EditorSelection(s.Anchor + shifts[r], s.Caret + shifts[r]);
        }

        return CommitWith(EditKind.Other, after);
    }

    /// <summary>Moves the lines the selections touch up or down past the line beside them; nothing moves if one of them is at the document's edge.</summary>
    public bool MoveLines(bool down)
    {
        if (IsReadOnly)
            return false;
        if (_composing)
            EndCompositionQuietly();
        Span<LineRange> ranges = LineRanges(stackalloc LineRange[Math.Min(_selections.Count, 64)], merge: true);
        int lastLine = _document.Rope.LineCount - 1;
        foreach (LineRange range in ranges)
        {
            if (down ? range.Last >= lastLine : range.First <= 0)
                return false;
        }

        Span<int> shifts = stackalloc int[ranges.Length];
        for (int r = 0; r < ranges.Length; r++)
        {
            LineRange range = ranges[r];
            int start = LineStart(range.First);
            int end = LineEnd(range.Last);
            string block = _document.Rope.GetText(start, end - start);
            if (down)
            {
                int otherEnd = LineEnd(range.Last + 1);
                string other = _document.Rope.GetText(end + 1, otherEnd - end - 1);
                _edits.Add(new TextEdit(start, otherEnd, string.Concat(other, "\n", block)));
                shifts[r] = other.Length + 1;
            }
            else
            {
                int otherStart = LineStart(range.First - 1);
                string other = _document.Rope.GetText(otherStart, start - 1 - otherStart);
                _edits.Add(new TextEdit(otherStart, end, string.Concat(block, "\n", other)));
                shifts[r] = -(other.Length + 1);
            }
        }

        Span<EditorSelection> after = _selections.Count <= 64 ? stackalloc EditorSelection[_selections.Count] : new EditorSelection[_selections.Count];
        for (int i = 0; i < _selections.Count; i++)
        {
            EditorSelection s = _selections[i];
            int r = RangeOf(ranges, LineOf(s.Start));
            after[i] = new EditorSelection(s.Anchor + shifts[r], s.Caret + shifts[r]);
        }

        return CommitWith(EditKind.Other, after);
    }

    /// <summary>
    /// Adds the next occurrence of the primary selection's text as a selection (<c>Ctrl+D</c>, <c>Cmd+D</c>), from
    /// the document's start again after its end; with only carets, selects the word at each first.
    /// </summary>
    public bool AddNextOccurrence()
    {
        bool allEmpty = true;
        foreach (EditorSelection s in _selections)
        {
            if (!s.IsEmpty)
                allEmpty = false;
        }

        if (allEmpty)
        {
            SelectWords();
            return true;
        }

        EditorSelection primary = Primary;
        if (primary.IsEmpty)
            return false;
        string needle = _document.Rope.GetText(primary.Start, primary.End - primary.Start);
        int from = primary.End;
        for (int attempt = 0; attempt < _selections.Count + 1; attempt++)
        {
            int found = FindOrdinal(needle, from);
            if (found < 0)
                return false;
            bool taken = false;
            foreach (EditorSelection s in _selections)
            {
                if (s.Start == found && s.End == found + needle.Length)
                    taken = true;
            }

            if (!taken)
            {
                AddSelection(found, found + needle.Length);
                return true;
            }

            from = found + needle.Length;
        }

        return false;
    }

    /// <summary>The next place a text stands from an offset, from the start again after the end, or -1.</summary>
    private int FindOrdinal(string needle, int from)
    {
        int length = _document.Rope.Length;
        int at = IndexOfOrdinal(needle, from, length);
        if (at < 0)
            at = IndexOfOrdinal(needle, 0, Math.Min(length, from + needle.Length - 1));
        return at;
    }

    /// <summary>Where a text first stands within a range, line by line for one without breaks, or -1.</summary>
    private int IndexOfOrdinal(string needle, int start, int end)
    {
        if (needle.Contains('\n'))
        {
            int found = _document.Rope.GetText(start, end - start).IndexOf(needle, StringComparison.Ordinal);
            return found < 0 ? -1 : start + found;
        }

        int line = LineOf(start);
        int lastLine = LineOf(end);
        for (; line <= lastLine; line++)
        {
            int lineStart = LineStart(line);
            int from = Math.Max(start, lineStart);
            int to = Math.Min(end, LineEnd(line));
            if (to - from < needle.Length)
                continue;
            int found = _document.Span(from, to - from).IndexOf(needle, StringComparison.Ordinal);
            if (found >= 0)
                return from + found;
        }

        return -1;
    }

    // ---- The clipboard ----

    /// <summary>What a copy puts on the clipboard: the selected text, or with only carets, their whole lines.</summary>
    public string CopyText()
    {
        if (HasSelectedText)
        {
            _lineCopy = null;
            return SelectedText();
        }

        var builder = new StringBuilder();
        Span<LineRange> ranges = LineRanges(stackalloc LineRange[Math.Min(_selections.Count, 64)], merge: true);
        foreach (LineRange range in ranges)
        {
            int start = LineStart(range.First);
            builder.Append(_document.Span(start, LineEnd(range.Last) - start)).Append('\n');
        }

        _lineCopy = builder.ToString();
        return _lineCopy;
    }

    /// <summary>A cut: what <see cref="CopyText"/> gives, then removed (whole lines when there was no selection).</summary>
    public string? Cut()
    {
        if (IsReadOnly)
            return null;
        if (_composing)
            EndCompositionQuietly();
        string text = CopyText();
        if (_lineCopy is null)
        {
            for (int i = 0; i < _selections.Count; i++)
                Queue(_selections[i].Start, _selections[i].End, "");
            Commit(EditKind.Other);
            return text;
        }

        Span<LineRange> ranges = LineRanges(stackalloc LineRange[Math.Min(_selections.Count, 64)], merge: true);
        int length = _document.Rope.Length;
        foreach (LineRange range in ranges)
        {
            int start = LineStart(range.First);
            int end = LineEnd(range.Last);
            if (end < length)
                end++;
            else if (start > 0)
                start--;
            _edits.Add(new TextEdit(start, end, ""));
        }

        CommitMapped(EditKind.Other);
        return text;
    }

    /// <summary>
    /// A paste: a line for each selection when the text has as many lines as there are selections, whole lines copied
    /// without a selection above each caret's line, else the text at every selection.
    /// </summary>
    public bool Paste(string text)
    {
        if (IsReadOnly || text.Length == 0)
            return false;
        if (_composing)
            EndCompositionQuietly();
        text = CodeDocument.Normalize(text);
        if (_lineCopy is not null && text == _lineCopy && !HasSelectedText)
        {
            for (int i = 0; i < _selections.Count; i++)
            {
                int start = LineStart(LineOf(_selections[i].Caret));
                int caret = _selections[i].Caret - start;
                Queue(start, start, text, text.Length + caret, text.Length + caret);
            }

            return Commit(EditKind.Other);
        }

        if (_selections.Count > 1)
        {
            string[] parts = text.TrimEnd('\n').Split('\n');
            if (parts.Length == _selections.Count)
            {
                for (int i = 0; i < _selections.Count; i++)
                    Queue(_selections[i].Start, _selections[i].End, parts[i]);
                return Commit(EditKind.Other);
            }
        }

        for (int i = 0; i < _selections.Count; i++)
            Queue(_selections[i].Start, _selections[i].End, text);
        return Commit(EditKind.Other);
    }

    /// <summary>Replaces a range with text as one step, the selections following it (the accessibility and input-method way in).</summary>
    public void Replace(int start, int end, string text, bool selectAfter)
    {
        if (_composing)
            EndCompositionQuietly();
        text = CodeDocument.Normalize(text);
        int length = _document.Rope.Length;
        start = Math.Clamp(start, 0, length);
        end = Math.Clamp(end, start, length);
        _edits.Add(new TextEdit(start, end, text));
        if (selectAfter)
        {
            CommitWith(EditKind.Other, [EditorSelection.At(start + text.Length)]);
            return;
        }

        CommitMapped(EditKind.Other);
    }

    /// <summary>Applies edits (ascending, not overlapping) as one step, the selections following the text.</summary>
    public void ReplaceAll(List<TextEdit> edits)
    {
        if (IsReadOnly || edits.Count == 0)
            return;
        if (_composing)
            EndCompositionQuietly();
        _edits.AddRange(edits);
        CommitMapped(EditKind.Other);
    }

    // ---- Committing edits that are not one for each selection ----

    /// <summary>Lines touched by the selections, ascending; with <paramref name="merge"/>, adjacent ranges joined too.</summary>
    private Span<LineRange> LineRanges(Span<LineRange> buffer, bool merge)
    {
        if (buffer.Length < _selections.Count)
            buffer = new LineRange[_selections.Count];
        int n = 0;
        foreach (EditorSelection s in _selections)
        {
            (int first, int last) = LinesOf(s);
            if (n > 0 && first <= buffer[n - 1].Last + (merge ? 1 : 0))
            {
                buffer[n - 1] = new LineRange(buffer[n - 1].First, Math.Max(last, buffer[n - 1].Last));
                continue;
            }

            buffer[n++] = new LineRange(first, last);
        }

        return buffer[..n];
    }

    private static int RangeOf(ReadOnlySpan<LineRange> ranges, int line)
    {
        for (int r = 0; r < ranges.Length; r++)
        {
            if (line >= ranges[r].First && line <= ranges[r].Last)
                return r;
        }

        return ranges.Length - 1;
    }

    /// <summary>
    /// Applies the queued edits (ascending, not overlapping, any number) as one step; each selection moves with the text
    /// around it, the start of a selection staying before text inserted where it starts.
    /// </summary>
    private bool CommitMapped(EditKind kind)
    {
        _after.Clear();
        if (_edits.Count == 0)
            return false;
        Span<EditorSelection> after = _selections.Count <= 64 ? stackalloc EditorSelection[_selections.Count] : new EditorSelection[_selections.Count];
        for (int i = 0; i < _selections.Count; i++)
        {
            EditorSelection s = _selections[i];
            bool forward = s.Caret >= s.Anchor;
            int start = MapThroughEdits(s.Start, stickBefore: !s.IsEmpty);
            int end = MapThroughEdits(s.End, stickBefore: false);
            after[i] = forward ? new EditorSelection(start, end) : new EditorSelection(end, start);
        }

        return CommitWith(kind, after);
    }

    private int MapThroughEdits(int offset, bool stickBefore)
    {
        int shift = 0;
        foreach (TextEdit edit in _edits)
        {
            if (edit.Start > offset || (edit.Start == offset && edit.End == offset && stickBefore))
                break;
            if (offset < edit.End)
                return edit.Start + shift + Math.Min(offset - edit.Start, edit.Text.Length);
            shift += edit.Text.Length - (edit.End - edit.Start);
        }

        return offset + shift;
    }

    /// <summary>Applies the queued edits as one step and selects the given selections (in the text after them).</summary>
    private bool CommitWith(EditKind kind, ReadOnlySpan<EditorSelection> after)
    {
        _after.Clear();
        if (_edits.Count == 0)
            return false;
        Span<EditorSelection> before = _selections.Count <= 64 ? stackalloc EditorSelection[_selections.Count] : new EditorSelection[_selections.Count];
        for (int i = 0; i < _selections.Count; i++)
            before[i] = _selections[i];
        EditorSelection primary = after[Math.Min(_primary, after.Length - 1)];
        _editing = true;
        try
        {
            _document.Apply(System.Runtime.InteropServices.CollectionsMarshal.AsSpan(_edits), kind, this, before, after);
        }
        finally
        {
            _editing = false;
            _edits.Clear();
        }

        SetAfter(after, primary);
        return true;
    }

    private void SetAfter(ReadOnlySpan<EditorSelection> after, EditorSelection primary)
    {
        int length = _document.Rope.Length;
        _selections.Clear();
        _goals.Clear();
        _primary = 0;
        foreach (EditorSelection s in after)
        {
            if (s == primary)
                _primary = _selections.Count;
            _selections.Add(new EditorSelection(Math.Clamp(s.Anchor, 0, length), Math.Clamp(s.Caret, 0, length)));
            _goals.Add(float.NaN);
        }

        Normalize();
        SelectionsChanged?.Invoke();
        EditCompleted?.Invoke();
    }

    private readonly struct LineRange(int first, int last)
    {
        public int First { get; } = first;

        public int Last { get; } = last;
    }
}
