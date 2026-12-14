namespace Fuju.RichText;

/// <summary>What a change of a <see cref="RichTextDocument"/> changed.</summary>
public enum RichTextChangeKind : byte
{
    /// <summary>Text was replaced (with the formats of what was inserted).</summary>
    Text,

    /// <summary>The format of characters changed; the text did not.</summary>
    Characters,

    /// <summary>The format of paragraphs changed.</summary>
    Paragraphs,

    /// <summary>The whole content was replaced (<see cref="RichTextDocument.Load"/>).</summary>
    Reset,
}

/// <summary>One change of a <see cref="RichTextDocument"/>, in the coordinates of the text before it.</summary>
public readonly struct RichTextChange : IEquatable<RichTextChange>
{
    /// <summary>Creates a change.</summary>
    public RichTextChange(RichTextChangeKind kind, int start, int removedLength, int insertedLength, int firstParagraph,
        int removedBreaks, int insertedBreaks, bool changesLayout = true)
    {
        Kind = kind;
        Start = start;
        RemovedLength = removedLength;
        InsertedLength = insertedLength;
        FirstParagraph = firstParagraph;
        RemovedBreaks = removedBreaks;
        InsertedBreaks = insertedBreaks;
        ChangesLayout = changesLayout;
    }

    /// <summary>What changed.</summary>
    public RichTextChangeKind Kind { get; }

    /// <summary>Where the change starts.</summary>
    public int Start { get; }

    /// <summary>How many characters it removed (for a format change, how many it reformatted).</summary>
    public int RemovedLength { get; }

    /// <summary>How many characters it inserted (for a format change, as many as it reformatted).</summary>
    public int InsertedLength { get; }

    /// <summary>The paragraph the change starts in.</summary>
    public int FirstParagraph { get; }

    /// <summary>How many paragraph breaks it removed: the paragraphs after <see cref="FirstParagraph"/> it replaced (for a format change, the paragraphs after the first it reached).</summary>
    public int RemovedBreaks { get; }

    /// <summary>How many paragraph breaks it inserted.</summary>
    public int InsertedBreaks { get; }

    /// <summary>Whether the text must be laid out again: false for a change of colour, highlight or underline alone.</summary>
    public bool ChangesLayout { get; }

    /// <inheritdoc/>
    public bool Equals(RichTextChange other) =>
        Kind == other.Kind && Start == other.Start && RemovedLength == other.RemovedLength && InsertedLength == other.InsertedLength &&
        FirstParagraph == other.FirstParagraph && RemovedBreaks == other.RemovedBreaks && InsertedBreaks == other.InsertedBreaks &&
        ChangesLayout == other.ChangesLayout;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is RichTextChange other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine((int)Kind, Start, RemovedLength, InsertedLength, FirstParagraph, RemovedBreaks, InsertedBreaks);

    /// <summary>Whether two changes are the same.</summary>
    public static bool operator ==(RichTextChange left, RichTextChange right) => left.Equals(right);

    /// <summary>Whether two changes differ.</summary>
    public static bool operator !=(RichTextChange left, RichTextChange right) => !left.Equals(right);
}
