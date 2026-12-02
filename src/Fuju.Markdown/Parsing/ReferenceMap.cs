namespace Fuju.Markdown;

/// <summary>A link reference definition's destination and title.</summary>
internal readonly struct LinkReference(string url, string title, int sourceStart)
{
    /// <summary>The destination, with escapes and entities resolved.</summary>
    public string Url { get; } = url;

    /// <summary>The title, or empty.</summary>
    public string Title { get; } = title;

    /// <summary>Where the definition starts in the document's text.</summary>
    public int SourceStart { get; } = sourceStart;
}

/// <summary>The link reference definitions of a document, by normalized label.</summary>
internal sealed class ReferenceMap
{
    /// <summary>The number of definitions.</summary>
    public int Count => throw new NotImplementedException();

    /// <summary>Adds a definition unless one with the same normalized label exists; returns whether it was added.</summary>
    public bool TryAdd(ReadOnlySpan<char> label, LinkReference reference) => throw new NotImplementedException();

    /// <summary>Finds the definition of a label, matched as CommonMark normalizes labels.</summary>
    public bool TryGet(ReadOnlySpan<char> label, out LinkReference reference) => throw new NotImplementedException();

    /// <summary>Removes the definitions that start at or after <paramref name="sourceStart"/>: those of text that is parsed again.</summary>
    public void RemoveFrom(int sourceStart) => throw new NotImplementedException();
}
