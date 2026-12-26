using Fuju.Accessibility;

namespace Fuju.Editor;

public sealed partial class CodeDocument
{
    private TextAnnotation[] _diagnostics = [];
    private int[] _lastOffsets = [];

    internal event Action? DiagnosticsChanged;

    /// <summary>The current version's diagnostics in document order. A binding reading them follows replacements and edits.</summary>
    public ReadOnlySpan<TextAnnotation> Diagnostics => Get(ref _diagnostics);

    /// <summary>
    /// Replaces the diagnostics for <paramref name="version"/> in every editor of this document. Returns false and
    /// leaves them alone if the version is no longer current. An empty batch clears them, as does every text change.
    /// </summary>
    /// <param name="version">The document's <see cref="Version"/> when the text was read.</param>
    /// <param name="diagnostics">
    /// Errors, warnings and information with a message in <see cref="TextAnnotation.Note"/>. Ranges use UTF-16
    /// offsets in the document, start inclusive and end exclusive. An empty range marks a position, including at
    /// the end of the text. The document copies the batch.
    /// </param>
    /// <exception cref="ArgumentException">A diagnostic lacks a message, has another kind or an invalid range, or splits a surrogate pair.</exception>
    public bool TrySetDiagnostics(int version, ReadOnlySpan<TextAnnotation> diagnostics)
    {
        VerifyAccess();
        if (version != _version)
            return false;
        if (diagnostics.IsEmpty)
        {
            ClearDiagnostics();
            return true;
        }

        foreach (TextAnnotation item in diagnostics)
        {
            if (item.Kind is not (TextAnnotationKind.Error or TextAnnotationKind.Warning or TextAnnotationKind.Information)
                || string.IsNullOrWhiteSpace(item.Note) || item.Start < 0 || item.End < item.Start || item.End > _rope.Length
                || SplitsPair(item.Start) || SplitsPair(item.End))
                throw new ArgumentException("Expected a diagnostic with a message and a valid UTF-16 range.", nameof(diagnostics));
        }

        TextAnnotation[] items = diagnostics.ToArray();
        items.AsSpan().Sort(static (a, b) =>
        {
            int order = a.Start.CompareTo(b.Start);
            return order != 0 ? order : a.End.CompareTo(b.End);
        });

        // Ranges can nest. The furthest offset reached so far lets a row skip all earlier ranges that miss it.
        int[] lastOffsets = new int[items.Length];
        int last = 0;
        for (int i = 0; i < items.Length; i++)
            lastOffsets[i] = last = Math.Max(last, LastOffset(items[i]));

        _lastOffsets = lastOffsets;
        Set(ref _diagnostics, items);
        DiagnosticsChanged?.Invoke();
        return true;
    }

    private bool SplitsPair(int offset) => offset > 0 && offset < _rope.Length
        && char.IsHighSurrogate(_rope[offset - 1]) && char.IsLowSurrogate(_rope[offset]);

    private void AdvanceVersion()
    {
        _version++;
        ClearDiagnostics();
    }

    private void ClearDiagnostics()
    {
        if (_diagnostics.Length == 0)
            return;
        _lastOffsets = [];
        Set(ref _diagnostics, []);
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
