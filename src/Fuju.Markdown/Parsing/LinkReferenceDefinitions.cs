namespace Fuju.Markdown;

/// <summary>Link reference definitions (<c>[label]: destination "title"</c>), which the block parser takes from the start of paragraphs.</summary>
internal static class LinkReferenceDefinitions
{
    /// <summary>
    /// Takes the link reference definitions at the start of a paragraph's content, adds them to the context's
    /// references (the first definition of a label wins), and returns the index in <see cref="InlineSource.Text"/>
    /// after the last one: 0 when the content does not start with one, its length when it is nothing else.
    /// </summary>
    /// <remarks>The index after a definition is the start of the line after it, or the end of the content.</remarks>
    public static int Parse(InlineSource source, ParseContext context)
    {
        string text = source.Text;
        int position = 0;
        while (position < text.Length && text[position] == '[')
        {
            int end = ParseOne(text, position, out int labelEnd, out string url, out string title);
            if (end < 0)
                break;
            context.References.TryAdd(text.AsSpan(position + 1, labelEnd - position - 2), new LinkReference(url, title, source.ToSource(position)));
            position = end;
        }

        return position;
    }

    /// <summary>Parses one definition at <paramref name="start"/>; returns the index after it, or -1 when there is none.</summary>
    private static int ParseOne(string text, int start, out int labelEnd, out string url, out string title)
    {
        int end = text.Length;
        url = "";
        title = "";
        labelEnd = LinkSyntax.ScanLabel(text, start, end);
        if (labelEnd < 0 || labelEnd >= end || text[labelEnd] != ':' ||
            LinkSyntax.NormalizeLabel(text.AsSpan(start + 1, labelEnd - start - 2)).Length == 0)
        {
            return -1;
        }

        int i = LinkSyntax.SkipSpacesAndOneLineEnding(text, labelEnd + 1, end);
        if (i >= end)
            return -1;
        bool pointy = text[i] == '<';
        int destinationEnd = LinkSyntax.ScanDestination(text, i, end, endIsLineEnd: true, out int valueStart, out int valueEnd);
        if (destinationEnd < 0 || (!pointy && destinationEnd == i))
            return -1;

        int titleStart = LinkSyntax.SkipSpacesAndOneLineEnding(text, destinationEnd, end);
        if (titleStart > destinationEnd)
        {
            int titleEnd = LinkSyntax.ScanTitle(text, titleStart, end);
            if (titleEnd > 0 && AtLineEnd(text, titleEnd, out int afterTitle))
            {
                url = Escapes.Unescape(text.AsSpan(valueStart, valueEnd - valueStart));
                title = Escapes.Unescape(text.AsSpan(titleStart + 1, titleEnd - titleStart - 2));
                return afterTitle;
            }
        }

        if (!AtLineEnd(text, destinationEnd, out int afterDestination))
            return -1;
        url = Escapes.Unescape(text.AsSpan(valueStart, valueEnd - valueStart));
        return afterDestination;
    }

    /// <summary>Whether only spaces and tabs follow <paramref name="i"/> on its line; gives the start of the next line.</summary>
    private static bool AtLineEnd(string text, int i, out int next)
    {
        i = LinkSyntax.SkipSpacesAndTabs(text, i, text.Length);
        next = i < text.Length ? i + 1 : i;
        return i >= text.Length || text[i] == '\n';
    }
}
