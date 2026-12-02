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
/// <remarks>Labels are the text between a label's brackets, matched as <see cref="LinkSyntax.NormalizeLabel"/> normalizes them.</remarks>
internal sealed class ReferenceMap
{
    private readonly Dictionary<string, LinkReference> _references = new(StringComparer.Ordinal);

    /// <summary>The number of definitions.</summary>
    public int Count => _references.Count;

    /// <summary>Adds a definition unless one with the same normalized label exists; returns whether it was added.</summary>
    public bool TryAdd(ReadOnlySpan<char> label, LinkReference reference)
    {
        string key = LinkSyntax.NormalizeLabel(label);
        return key.Length > 0 && _references.TryAdd(key, reference);
    }

    /// <summary>Finds the definition of a label, matched as CommonMark normalizes labels.</summary>
    public bool TryGet(ReadOnlySpan<char> label, out LinkReference reference)
    {
        if (_references.Count == 0 || label.Length > LinkSyntax.MaxLabelLength)
        {
            reference = default;
            return false;
        }

        return _references.TryGetValue(LinkSyntax.NormalizeLabel(label), out reference);
    }

    /// <summary>The start of the first definition at or after <paramref name="sourceStart"/>, or <see cref="int.MaxValue"/> when there is none.</summary>
    public int FirstStartFrom(int sourceStart)
    {
        int first = int.MaxValue;
        foreach (LinkReference reference in _references.Values)
        {
            if (reference.SourceStart >= sourceStart && reference.SourceStart < first)
                first = reference.SourceStart;
        }

        return first;
    }

    /// <summary>Removes the definitions that start at or after <paramref name="sourceStart"/>: those of text that is parsed again.</summary>
    public void RemoveFrom(int sourceStart)
    {
        List<string>? removed = null;
        foreach (KeyValuePair<string, LinkReference> pair in _references)
        {
            if (pair.Value.SourceStart >= sourceStart)
                (removed ??= []).Add(pair.Key);
        }

        if (removed is null)
            return;
        foreach (string key in removed)
            _references.Remove(key);
    }
}
