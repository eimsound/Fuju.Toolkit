namespace Fuju.RichText;

/// <summary>A fragment read paragraph by paragraph, each with its format and its stretches of one format: what the writers walk.</summary>
internal static class FragmentParagraphs
{
    /// <summary>One stretch of a paragraph in one format.</summary>
    public readonly struct Piece(string text, CharacterFormat format)
    {
        public string Text { get; } = text;

        public CharacterFormat Format { get; } = format;
    }

    /// <summary>One paragraph: its format and its pieces (its mark not included).</summary>
    public sealed record Item(ParagraphFormat Format, List<Piece> Pieces)
    {
        public bool IsEmpty => Pieces.Count == 0;
    }

    public static List<Item> Read(RichTextFragment fragment)
    {
        var items = new List<Item> { new(fragment.Paragraphs[0], []) };
        string text = fragment.Text;
        int at = 0;
        foreach (FormatRun run in fragment.Runs)
        {
            int end = at + run.Length;
            int from = at;
            for (int i = at; i < end; i++)
            {
                if (text[i] != '\n')
                    continue;
                if (i > from)
                    items[^1].Pieces.Add(new Piece(text[from..i], run.Format));
                items.Add(new Item(fragment.Paragraphs[items.Count], []));
                from = i + 1;
            }

            if (end > from)
                items[^1].Pieces.Add(new Piece(text[from..end], run.Format));
            at = end;
        }

        return items;
    }

    /// <summary>The number each numbered paragraph shows: one more than the numbered items of its level since the list began.</summary>
    public static int[] Numbers(List<Item> items)
    {
        var numbers = new int[items.Count];
        Span<int> counters = stackalloc int[16];
        for (int i = 0; i < items.Count; i++)
        {
            ParagraphFormat f = items[i].Format;
            if (f.List == ListKind.None)
            {
                counters.Clear();
                continue;
            }

            int level = Math.Clamp(f.ListLevel, 0, 15);
            for (int l = level + 1; l < counters.Length; l++)
                counters[l] = 0;
            if (f.List == ListKind.Numbered)
                numbers[i] = ++counters[level];
            else
                counters[level] = 0;
        }

        return numbers;
    }
}
