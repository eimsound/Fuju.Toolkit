using Fuju.Accessibility;

namespace Fuju.Editor;

public sealed partial class CodeDocument
{
    // Ours: enough recent edits to place a check's results after a burst of typing, or one keystroke at many carets
    // (each caret's edit is a version), while a check runs. The log is three integers per edit.
    private const int MappedEdits = 256;

    private sealed class SourceBatch(int version, TextAnnotation[] items)
    {
        public int Version = version;
        public TextAnnotation[] Items = items;
    }

    private readonly Dictionary<string, SourceBatch> _sources = new(StringComparer.Ordinal);
    private readonly (int Start, int Removed, int Inserted)[] _edits = new (int, int, int)[MappedEdits];
    private int _mappedFrom;
    private TextAnnotation[] _diagnostics = [];
    private int[] _lastOffsets = [];

    internal event Action? DiagnosticsChanged;

    /// <summary>
    /// The diagnostics of every source in document order, where the edits since each was checked have moved them. A
    /// binding reading them follows replacements and edits.
    /// </summary>
    public ReadOnlySpan<TextAnnotation> Diagnostics => Get(ref _diagnostics);

    /// <summary>
    /// Replaces one source's diagnostics in every editor of this document with a batch checked against the text at
    /// <paramref name="version"/>. Edits made since then move the ranges as they move the text; ranges whose text was
    /// all removed are left out. Other sources keep theirs. Returns false and leaves the source's diagnostics alone if
    /// the batch is older than the last one accepted for the source, if the text has been replaced since, or if too
    /// many edits have been made since to follow them. An empty batch removes the source's diagnostics.
    /// </summary>
    /// <param name="source">Names the checker, as a language server or a linter; compared ordinally.</param>
    /// <param name="version">The document's <see cref="Version"/> when the text was read.</param>
    /// <param name="diagnostics">
    /// Errors, warnings and information with a message in <see cref="TextAnnotation.Note"/>. Ranges use UTF-16
    /// offsets in the text that was read, start inclusive and end exclusive. An empty range marks a position, including
    /// at the end of the text. The document copies the batch.
    /// </param>
    /// <exception cref="ArgumentException">A diagnostic lacks a message, has another kind or an invalid range, or splits a surrogate pair.</exception>
    public bool TrySetDiagnostics(string source, int version, ReadOnlySpan<TextAnnotation> diagnostics)
    {
        ArgumentNullException.ThrowIfNull(source);
        VerifyAccess();
        if (version > _version || version < _mappedFrom || _version - version > MappedEdits
            || (_sources.TryGetValue(source, out SourceBatch? batch) && version < batch.Version))
            return false;

        int length = _rope.Length;
        for (int v = version + 1; v <= _version; v++)
        {
            (_, int removed, int inserted) = _edits[v % MappedEdits];
            length += removed - inserted;
        }

        TextAnnotation[] items = diagnostics.IsEmpty ? [] : new TextAnnotation[diagnostics.Length];
        int count = 0;
        foreach (TextAnnotation item in diagnostics)
        {
            if (item.Kind is not (TextAnnotationKind.Error or TextAnnotationKind.Warning or TextAnnotationKind.Information)
                || string.IsNullOrWhiteSpace(item.Note) || item.Start < 0 || item.End < item.Start || item.End > length)
                throw new ArgumentException("Expected a diagnostic with a message and a valid UTF-16 range.", nameof(diagnostics));

            TextAnnotation mapped = item;
            bool kept = true;
            for (int v = version + 1; kept && v <= _version; v++)
                kept = Map(ref mapped, _edits[v % MappedEdits]);
            if (!kept)
                continue;
            if (SplitsPair(mapped.Start) || SplitsPair(mapped.End))
                throw new ArgumentException("Expected a diagnostic with a message and a valid UTF-16 range.", nameof(diagnostics));
            items[count++] = mapped;
        }

        // Even an empty batch supersedes older results from this source.
        items = TrimBatch(items, count);
        bool changed = !items.AsSpan().SequenceEqual(batch?.Items);
        if (batch is null)
            _sources.Add(source, new SourceBatch(version, items));
        else
        {
            batch.Version = version;
            batch.Items = items;
        }
        if (changed)
            Merge();
        return true;
    }

    private static TextAnnotation[] TrimBatch(TextAnnotation[] items, int count)
    {
        if (count == 0)
            return [];
        Array.Resize(ref items, count);
        return items;
    }

    private bool SplitsPair(int offset) => offset > 0 && offset < _rope.Length
        && char.IsHighSurrogate(_rope[offset - 1]) && char.IsLowSurrogate(_rope[offset]);

    private void AdvanceVersion(in DocumentChange change)
    {
        _version++;
        if (change.IsReset)
        {
            // Nothing checked before can be placed in a new text.
            _mappedFrom = _version;
            _sources.Clear();
            if (_diagnostics.Length > 0)
                Merge();
            return;
        }

        var edit = (change.Start, change.RemovedLength, change.InsertedLength);
        _edits[_version % MappedEdits] = edit;
        if (_diagnostics.Length == 0)
            return;

        bool changed = false;
        foreach (SourceBatch batch in _sources.Values)
        {
            // Only the merged array is exposed, so each source can be compacted in place.
            TextAnnotation[] items = batch.Items;
            int count = 0;
            foreach (TextAnnotation item in items)
            {
                TextAnnotation mapped = item;
                if (Map(ref mapped, edit))
                {
                    changed |= mapped != item;
                    items[count++] = mapped;
                }
            }
            if (count != items.Length)
            {
                batch.Items = TrimBatch(items, count);
                changed = true;
            }
        }
        if (changed)
            Merge();
    }

    /// <summary>
    /// Moves a range across an edit as the text moves. A range does not grow when text is typed at either edge; a
    /// position stays before text inserted at it. Returns false, leaving the range alone, if its text was all removed.
    /// </summary>
    private static bool Map(ref TextAnnotation item, (int Start, int Removed, int Inserted) edit)
    {
        (int at, int removed, int inserted) = edit;
        int after = at + removed, shift = inserted - removed;
        int end = item.End <= at ? item.End : item.End >= after ? item.End + shift : at;
        int start = item.Start == item.End ? end
            : item.Start < at ? item.Start : item.Start >= after ? item.Start + shift : at + inserted;
        if (start == item.Start && end == item.End)
            return true;
        if (start >= end && item.Start != item.End)
            return false;
        item = new TextAnnotation(start, end, item.Kind, item.Note);
        return true;
    }

    private void Merge()
    {
        int count = 0;
        foreach (SourceBatch batch in _sources.Values)
            count += batch.Items.Length;
        TextAnnotation[] items = count == 0 ? [] : new TextAnnotation[count];
        count = 0;
        foreach (SourceBatch batch in _sources.Values)
        {
            batch.Items.CopyTo(items, count);
            count += batch.Items.Length;
        }

        items.AsSpan().Sort(static (a, b) =>
        {
            int order = a.Start.CompareTo(b.Start);
            if (order == 0)
                order = a.End.CompareTo(b.End);
            if (order == 0)
                order = ((int)a.Kind).CompareTo((int)b.Kind);
            return order != 0 ? order : string.CompareOrdinal(a.Note, b.Note);
        });

        // Ranges can nest. The furthest offset reached so far lets a row skip all earlier ranges that miss it.
        int[] lastOffsets = items.Length == 0 ? [] : new int[items.Length];
        int last = 0;
        for (int i = 0; i < items.Length; i++)
            lastOffsets[i] = last = Math.Max(last, LastOffset(items[i]));

        _lastOffsets = lastOffsets;
        Set(ref _diagnostics, items);
        DiagnosticsChanged?.Invoke();
    }

    private static int LastOffset(TextAnnotation item) => Math.Max(item.Start, item.End - 1);

    internal DiagnosticRange DiagnosticsIn(int start, int end)
    {
        int low = 0, high = _lastOffsets.Length;
        while (low < high)
        {
            int mid = (low + high) >>> 1;
            if (_lastOffsets[mid] < start)
                low = mid + 1;
            else
                high = mid;
        }

        return new DiagnosticRange(_diagnostics, low, start, end);
    }

    /// <summary>The diagnostics touching a row or paragraph, including points at its start.</summary>
    internal ref struct DiagnosticRange(TextAnnotation[] items, int index, int start, int end)
    {
        public readonly DiagnosticRange GetEnumerator() => this;

        public readonly TextAnnotation Current => items[index - 1];

        public bool MoveNext()
        {
            while (index < items.Length && items[index].Start < end)
            {
                if (LastOffset(items[index++]) >= start)
                    return true;
            }

            return false;
        }
    }
}
