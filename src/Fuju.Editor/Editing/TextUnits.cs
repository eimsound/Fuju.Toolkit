using System.Globalization;

namespace Fuju.Editor;

/// <summary>
/// Character and word steps through a document. A character step takes a whole grapheme cluster (an accented letter, an
/// emoji with its modifiers) and a line break. A word, as code editors count it, is a run of letters, digits and
/// underscores, a run of other punctuation, or a run of white space.
/// </summary>
internal static class TextUnits
{
    /// <summary>The class of a character for word steps: 0 white space, 1 a word's, 2 punctuation.</summary>
    public static int ClassOf(char c) => char.IsWhiteSpace(c) ? 0 : char.IsLetterOrDigit(c) || c == '_' || char.IsSurrogate(c) || char.GetUnicodeCategory(c) is UnicodeCategory.NonSpacingMark or UnicodeCategory.SpacingCombiningMark ? 1 : 2;

    public static bool IsWordChar(char c) => ClassOf(c) == 1;

    /// <summary>The offset after the grapheme at <paramref name="offset"/> (a line break counts as one).</summary>
    public static int NextGrapheme(CodeDocument document, int offset)
    {
        Rope rope = document.Rope;
        if (offset >= rope.Length)
            return rope.Length;
        if (rope[offset] == '\n')
            return offset + 1;
        int line = rope.LineOf(offset);
        int start = rope.LineStart(line);
        ReadOnlySpan<char> text = document.Span(start, document.LineEnd(line, start) - start);
        int local = offset - start;
        return offset + Math.Max(1, StringInfo.GetNextTextElementLength(text[local..]));
    }

    /// <summary>The offset of the grapheme before <paramref name="offset"/>.</summary>
    public static int PreviousGrapheme(CodeDocument document, int offset)
    {
        Rope rope = document.Rope;
        if (offset <= 0)
            return 0;
        if (rope[offset - 1] == '\n')
            return offset - 1;
        int line = rope.LineOf(offset);
        int start = rope.LineStart(line);
        ReadOnlySpan<char> text = document.Span(start, offset - start);
        int i = 0, previous = 0;
        while (i < text.Length)
        {
            previous = i;
            i += Math.Max(1, StringInfo.GetNextTextElementLength(text[i..]));
        }

        return start + previous;
    }

    /// <summary>
    /// Windows' and Visual Studio Code's word step to the right: past the rest of the run the caret is in, then past white
    /// space, to the start of the next word.
    /// </summary>
    public static int NextWordStart(CodeDocument document, int offset)
    {
        Rope rope = document.Rope;
        int length = rope.Length;
        if (offset >= length)
            return length;
        if (rope[offset] == '\n')
            return offset + 1;
        int kind = ClassOf(rope[offset]);
        while (offset < length && rope[offset] != '\n' && ClassOf(rope[offset]) == kind && kind != 0)
            offset++;
        while (offset < length && rope[offset] != '\n' && ClassOf(rope[offset]) == 0)
            offset++;
        return offset;
    }

    /// <summary>macOS's word step to the right: past white space, then to the end of the word.</summary>
    public static int NextWordEnd(CodeDocument document, int offset)
    {
        Rope rope = document.Rope;
        int length = rope.Length;
        if (offset >= length)
            return length;
        if (rope[offset] == '\n')
            return offset + 1;
        while (offset < length && rope[offset] != '\n' && ClassOf(rope[offset]) == 0)
            offset++;
        if (offset >= length || rope[offset] == '\n')
            return offset;
        int kind = ClassOf(rope[offset]);
        while (offset < length && rope[offset] != '\n' && ClassOf(rope[offset]) == kind)
            offset++;
        return offset;
    }

    /// <summary>The word step to the left on every system: back past white space, then to the start of the word.</summary>
    public static int PreviousWordStart(CodeDocument document, int offset)
    {
        Rope rope = document.Rope;
        if (offset <= 0)
            return 0;
        if (rope[offset - 1] == '\n')
            return offset - 1;
        while (offset > 0 && rope[offset - 1] != '\n' && ClassOf(rope[offset - 1]) == 0)
            offset--;
        if (offset == 0 || rope[offset - 1] == '\n')
            return offset;
        int kind = ClassOf(rope[offset - 1]);
        while (offset > 0 && rope[offset - 1] != '\n' && ClassOf(rope[offset - 1]) == kind)
            offset--;
        return offset;
    }

    /// <summary>The word around an offset: the run of one class it touches, a word's run preferred.</summary>
    public static (int Start, int End) WordAt(CodeDocument document, int offset)
    {
        Rope rope = document.Rope;
        int length = rope.Length;
        bool after = offset < length && rope[offset] != '\n';
        bool before = offset > 0 && rope[offset - 1] != '\n';
        int kind;
        if (after && (!before || ClassOf(rope[offset]) == 1))
            kind = ClassOf(rope[offset]);
        else if (before)
            kind = ClassOf(rope[offset - 1]);
        else
            return (offset, offset);
        int start = offset, end = offset;
        while (start > 0 && rope[start - 1] != '\n' && ClassOf(rope[start - 1]) == kind)
            start--;
        while (end < length && rope[end] != '\n' && ClassOf(rope[end]) == kind)
            end++;
        return (start, end);
    }

    /// <summary>The visual column of an offset on its line, tabs advancing to the next stop.</summary>
    public static int ColumnOf(ReadOnlySpan<char> line, int index, int tabSize)
    {
        int column = 0;
        for (int i = 0; i < index && i < line.Length; i++)
            column = line[i] == '\t' ? ((column / tabSize) + 1) * tabSize : column + 1;
        return column;
    }

    /// <summary>The index on a line nearest a visual column.</summary>
    public static int IndexOfColumn(ReadOnlySpan<char> line, int column, int tabSize)
    {
        int current = 0;
        for (int i = 0; i < line.Length; i++)
        {
            int next = line[i] == '\t' ? ((current / tabSize) + 1) * tabSize : current + 1;
            if (next > column)
                return column - current <= next - column ? i : i + 1;
            current = next;
        }

        return line.Length;
    }
}
