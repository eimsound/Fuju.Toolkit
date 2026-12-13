using Fuju.Platform;

namespace Fuju.Editor;

/// <summary>The editing commands of the platform's text boxes (<see cref="TextCommand"/>), as a code editor carries them out.</summary>
internal sealed partial class EditorModel
{
    /// <summary>Carries out a command; whether it applied (one that did not leaves its key to go on).</summary>
    public bool Execute(TextCommand command, bool extend)
    {
        switch (command)
        {
            case TextCommand.MoveLeft or TextCommand.MoveRight or TextCommand.MoveBackward or TextCommand.MoveForward
                or TextCommand.MoveWordLeft or TextCommand.MoveWordRight or TextCommand.MoveWordEndRight or TextCommand.MoveWordStartLeft
                or TextCommand.MoveWordBackward or TextCommand.MoveWordForward or TextCommand.MoveLineStart or TextCommand.MoveLineEnd
                or TextCommand.MoveParagraphStart or TextCommand.MoveParagraphEnd or TextCommand.MoveUp or TextCommand.MoveDown
                or TextCommand.MovePageUp or TextCommand.MovePageDown or TextCommand.MoveDocumentStart or TextCommand.MoveDocumentEnd:
                Move(command, extend);
                return true;
            case TextCommand.DeleteBackward:
                return DeleteBackward();
            case TextCommand.DeleteForward:
                return Delete(command);
            case TextCommand.DeleteWordBackward or TextCommand.DeleteWordForward or TextCommand.DeleteToLineStart or TextCommand.DeleteToLineEnd
                or TextCommand.DeleteToParagraphStart or TextCommand.DeleteToParagraphEnd or TextCommand.DeleteSelection:
                return Delete(command);
            case TextCommand.SelectAll:
                SetSelection(0, _document.Rope.Length);
                return true;
            case TextCommand.SelectWord:
                SelectWords();
                return true;
            case TextCommand.SelectLine or TextCommand.SelectParagraph:
                SelectLines();
                return true;
            case TextCommand.InsertLineBreak:
                return NewLine();
            case TextCommand.Undo:
                return Undo();
            case TextCommand.Redo:
                return Redo();
            case TextCommand.Transpose:
                return Transpose();
            case TextCommand.UppercaseWord or TextCommand.LowercaseWord or TextCommand.CapitalizeWord:
                return ChangeCase(command);
            default:
                return false;
        }
    }

    private void Move(TextCommand command, bool extend)
    {
        CommitCompositionAsItStands();
        _autoClosed.Clear();
        for (int i = 0; i < _selections.Count; i++)
        {
            EditorSelection s = _selections[i];
            float goal = _goals[i];
            bool vertical = command is TextCommand.MoveUp or TextCommand.MoveDown or TextCommand.MovePageUp or TextCommand.MovePageDown;
            int caret;
            if (!extend && !s.IsEmpty && command is TextCommand.MoveLeft or TextCommand.MoveBackward)
                caret = s.Start;
            else if (!extend && !s.IsEmpty && command is TextCommand.MoveRight or TextCommand.MoveForward)
                caret = s.End;
            else
                caret = Target(command, s.Caret, ref goal);
            _selections[i] = extend ? new EditorSelection(s.Anchor, caret) : EditorSelection.At(caret);
            _goals[i] = vertical ? goal : float.NaN;
        }

        Normalize();
        _document.EndCoalescing();
        SelectionsChanged?.Invoke();
    }

    /// <summary>Where a movement takes a caret.</summary>
    private int Target(TextCommand command, int caret, ref float goal)
    {
        int length = _document.Rope.Length;
        switch (command)
        {
            case TextCommand.MoveLeft or TextCommand.MoveBackward:
                return TextUnits.PreviousGrapheme(_document, caret);
            case TextCommand.MoveRight or TextCommand.MoveForward:
                return TextUnits.NextGrapheme(_document, caret);
            case TextCommand.MoveWordLeft or TextCommand.MoveWordStartLeft or TextCommand.MoveWordBackward:
                return TextUnits.PreviousWordStart(_document, caret);
            case TextCommand.MoveWordRight:
                return TextUnits.NextWordStart(_document, caret);
            case TextCommand.MoveWordEndRight or TextCommand.MoveWordForward:
                return TextUnits.NextWordEnd(_document, caret);
            case TextCommand.MoveLineStart:
                return SmartHome(caret);
            case TextCommand.MoveLineEnd:
                return Layout.RowEnd(caret);
            case TextCommand.MoveParagraphStart:
                return LineStart(LineOf(caret));
            case TextCommand.MoveParagraphEnd:
                return LineEnd(LineOf(caret));
            case TextCommand.MoveUp:
                return Layout.MoveRows(caret, -1, ref goal);
            case TextCommand.MoveDown:
                return Layout.MoveRows(caret, 1, ref goal);
            case TextCommand.MovePageUp:
                return Layout.MoveRows(caret, -Layout.PageRows, ref goal);
            case TextCommand.MovePageDown:
                return Layout.MoveRows(caret, Layout.PageRows, ref goal);
            case TextCommand.MoveDocumentStart:
                return 0;
            case TextCommand.MoveDocumentEnd:
                return length;
            default:
                return caret;
        }
    }

    /// <summary>
    /// <c>Home</c> as code editors have it: to the first character that is not white space, or, from there, to the start
    /// of the line; on a wrapped line's later row, to the row's start first.
    /// </summary>
    public int SmartHome(int caret)
    {
        int line = LineOf(caret);
        int start = LineStart(line);
        int rowStart = Layout.RowStart(caret);
        if (rowStart > start && caret != rowStart)
            return rowStart;
        int first = start + IndentOf(line).Length;
        return caret == first ? start : first;
    }

    /// <summary>
    /// <c>Backspace</c>: deletes each selection, or the character before each caret; in the indentation, back to the
    /// previous tab stop; between a bracket or quote and the closing one typed with it, both.
    /// </summary>
    private bool DeleteBackward()
    {
        if (IsReadOnly)
            return false;
        CommitCompositionAsItStands();
        bool allCarets = true;
        for (int i = 0; i < _selections.Count; i++)
        {
            EditorSelection s = _selections[i];
            if (!s.IsEmpty)
            {
                allCarets = false;
                Queue(s.Start, s.End, "");
                continue;
            }

            int caret = s.Caret;
            int start = TextUnits.PreviousGrapheme(_document, caret);
            int end = caret;
            int line = LineOf(caret);
            int lineStart = LineStart(line);
            ReadOnlySpan<char> before = _document.Span(lineStart, caret - lineStart);
            if (InsertSpaces && before.Length > 0 && before.IndexOfAnyExcept(' ') < 0)
            {
                int column = before.Length;
                start = caret - (((column - 1) % TabSize) + 1);
            }
            else if (IsAutoClosedPair(caret))
            {
                end = caret + 1;
            }

            Queue(start, end, "");
        }

        return Commit(allCarets ? EditKind.DeleteBackward : EditKind.Other);
    }

    /// <summary>The other deletions: each selection, or from each caret to where the command reaches.</summary>
    private bool Delete(TextCommand command)
    {
        if (IsReadOnly)
            return false;
        CommitCompositionAsItStands();
        bool allCarets = true;
        for (int i = 0; i < _selections.Count; i++)
        {
            EditorSelection s = _selections[i];
            if (!s.IsEmpty)
            {
                allCarets = false;
                Queue(s.Start, s.End, "");
                continue;
            }

            int caret = s.Caret;
            int line = LineOf(caret);
            (int start, int end) = command switch
            {
                TextCommand.DeleteForward => (caret, TextUnits.NextGrapheme(_document, caret)),
                TextCommand.DeleteWordBackward => (TextUnits.PreviousWordStart(_document, caret), caret),
                TextCommand.DeleteWordForward => (caret, TextUnits.NextWordEnd(_document, caret)),
                TextCommand.DeleteToLineStart => (Layout.RowStart(caret) is int rowStart && rowStart < caret ? rowStart : LineStart(line), caret),
                TextCommand.DeleteToLineEnd => (caret, Layout.RowEnd(caret)),
                TextCommand.DeleteToParagraphStart => (LineStart(line), caret),
                TextCommand.DeleteToParagraphEnd => (caret, caret == LineEnd(line) ? Math.Min(caret + 1, _document.Rope.Length) : LineEnd(line)),
                _ => (caret, caret),
            };
            Queue(start, end, "", 0, 0);
        }

        EditKind kind = !allCarets ? EditKind.Other : command switch
        {
            TextCommand.DeleteForward => EditKind.DeleteForward,
            TextCommand.DeleteWordBackward => EditKind.DeleteBackward,
            _ => EditKind.Other,
        };
        return Commit(kind);
    }

    private void SelectWords()
    {
        Span<EditorSelection> words = _selections.Count <= 32 ? stackalloc EditorSelection[_selections.Count] : new EditorSelection[_selections.Count];
        for (int i = 0; i < _selections.Count; i++)
        {
            (int start, int end) = TextUnits.WordAt(_document, _selections[i].Caret);
            words[i] = new EditorSelection(start, end);
        }

        SetSelections(words, _primary);
    }

    private void SelectLines()
    {
        Span<EditorSelection> lines = _selections.Count <= 32 ? stackalloc EditorSelection[_selections.Count] : new EditorSelection[_selections.Count];
        for (int i = 0; i < _selections.Count; i++)
        {
            (int first, int last) = LinesOf(_selections[i]);
            int end = last + 1 < _document.Rope.LineCount ? LineStart(last + 1) : _document.Rope.Length;
            lines[i] = new EditorSelection(LineStart(first), end);
        }

        SetSelections(lines, _primary);
    }

    /// <summary>Swaps the characters around each caret (the two before it at a line's end).</summary>
    private bool Transpose()
    {
        if (IsReadOnly)
            return false;
        for (int i = 0; i < _selections.Count; i++)
        {
            int caret = _selections[i].Caret;
            int line = LineOf(caret);
            int start = LineStart(line), end = LineEnd(line);
            if (end - start < 2)
            {
                Queue(caret, caret, "", 0, 0);
                continue;
            }

            int at = Math.Clamp(caret == end ? caret - 1 : caret, start + 1, end - 1);
            string swapped = string.Concat(_document.Rope[at].ToString(), _document.Rope[at - 1].ToString());
            Queue(at - 1, at + 1, swapped, 2, 2);
        }

        return Commit(EditKind.Other);
    }

    /// <summary>Changes the case of each selection, or of the word at each caret.</summary>
    private bool ChangeCase(TextCommand command)
    {
        if (IsReadOnly)
            return false;
        for (int i = 0; i < _selections.Count; i++)
        {
            EditorSelection s = _selections[i];
            (int start, int end) = s.IsEmpty ? TextUnits.WordAt(_document, s.Caret) : (s.Start, s.End);
            string text = _document.Rope.GetText(start, end - start);
            string changed = command switch
            {
                TextCommand.UppercaseWord => text.ToUpperInvariant(),
                TextCommand.LowercaseWord => text.ToLowerInvariant(),
                _ => Capitalize(text),
            };
            Queue(start, end, changed, s.Anchor - start, s.Caret - start);
        }

        return Commit(EditKind.Other);

        static string Capitalize(string text)
        {
            char[] chars = text.ToCharArray();
            bool startOfWord = true;
            for (int i = 0; i < chars.Length; i++)
            {
                chars[i] = startOfWord ? char.ToUpperInvariant(chars[i]) : char.ToLowerInvariant(chars[i]);
                startOfWord = !TextUnits.IsWordChar(chars[i]);
            }

            return new string(chars);
        }
    }
}
