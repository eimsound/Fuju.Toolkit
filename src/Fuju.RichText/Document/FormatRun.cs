namespace Fuju.RichText;

/// <summary>A stretch of characters in one format: its length in UTF-16 code units and the format.</summary>
public readonly struct FormatRun : IEquatable<FormatRun>
{
    /// <summary>Creates a run.</summary>
    /// <param name="length">The number of characters.</param>
    /// <param name="format">Their format.</param>
    public FormatRun(int length, CharacterFormat format)
    {
        Length = length;
        Format = format;
    }

    /// <summary>The number of characters.</summary>
    public int Length { get; }

    /// <summary>Their format.</summary>
    public CharacterFormat Format { get; }

    /// <inheritdoc/>
    public bool Equals(FormatRun other) => Length == other.Length && Equals(Format, other.Format);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is FormatRun other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Length, Format);

    /// <summary>Whether two runs are the same.</summary>
    public static bool operator ==(FormatRun left, FormatRun right) => left.Equals(right);

    /// <summary>Whether two runs differ.</summary>
    public static bool operator !=(FormatRun left, FormatRun right) => !left.Equals(right);
}

/// <summary>Which character properties a <see cref="CharacterFormatState"/> found mixed, or which a change sets.</summary>
[Flags]
public enum CharacterProperties
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary><see cref="CharacterFormat.Bold"/>.</summary>
    Bold = 1 << 0,

    /// <summary><see cref="CharacterFormat.Italic"/>.</summary>
    Italic = 1 << 1,

    /// <summary><see cref="CharacterFormat.Underline"/>.</summary>
    Underline = 1 << 2,

    /// <summary><see cref="CharacterFormat.Strikethrough"/>.</summary>
    Strikethrough = 1 << 3,

    /// <summary><see cref="CharacterFormat.FontFamily"/>.</summary>
    FontFamily = 1 << 4,

    /// <summary><see cref="CharacterFormat.FontSize"/>.</summary>
    FontSize = 1 << 5,

    /// <summary><see cref="CharacterFormat.Foreground"/>.</summary>
    Foreground = 1 << 6,

    /// <summary><see cref="CharacterFormat.Background"/>.</summary>
    Background = 1 << 7,

    /// <summary><see cref="CharacterFormat.Link"/>.</summary>
    Link = 1 << 8,
}

/// <summary>
/// The character format of a range, as a toolbar shows it: the format of its first character, and which properties
/// differ across it. A mixed on-off property reads <see cref="FormatEffect.Undefined"/>, as WinUI's
/// <c>ITextCharacterFormat</c> reports a range of "at least two text runs with different values" of a property
/// (https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.ui.text.textconstants).
/// </summary>
public readonly struct CharacterFormatState : IEquatable<CharacterFormatState>
{
    /// <summary>Creates a state.</summary>
    /// <param name="format">The format of the range's first character (for an empty range, the format typing takes).</param>
    /// <param name="mixed">The properties that differ across the range.</param>
    public CharacterFormatState(CharacterFormat format, CharacterProperties mixed)
    {
        ArgumentNullException.ThrowIfNull(format);
        Format = format;
        Mixed = mixed;
    }

    /// <summary>The format of the range's first character.</summary>
    public CharacterFormat Format { get; }

    /// <summary>The properties that differ across the range.</summary>
    public CharacterProperties Mixed { get; }

    /// <summary>Whether the range is bold: <see cref="FormatEffect.Undefined"/> when only part of it is.</summary>
    public FormatEffect Bold => Effect(CharacterProperties.Bold, Format.Bold);

    /// <summary>Whether the range is italic: <see cref="FormatEffect.Undefined"/> when only part of it is.</summary>
    public FormatEffect Italic => Effect(CharacterProperties.Italic, Format.Italic);

    /// <summary>Whether the range is underlined: <see cref="FormatEffect.Undefined"/> when only part of it is.</summary>
    public FormatEffect Underline => Effect(CharacterProperties.Underline, Format.Underline);

    /// <summary>Whether the range is struck through: <see cref="FormatEffect.Undefined"/> when only part of it is.</summary>
    public FormatEffect Strikethrough => Effect(CharacterProperties.Strikethrough, Format.Strikethrough);

    /// <summary>The range's font size, or <see cref="float.NaN"/> when it has several (WinUI's <c>UndefinedFloatValue</c>); 0 for the editor's.</summary>
    public float FontSize => (Mixed & CharacterProperties.FontSize) != 0 ? float.NaN : Format.FontSize;

    /// <summary>The address the whole range links to, or <see langword="null"/> when it does not all link to one.</summary>
    public string? Link => (Mixed & CharacterProperties.Link) != 0 ? null : Format.Link;

    /// <summary>Whether a property differs across the range.</summary>
    public bool IsMixed(CharacterProperties property) => (Mixed & property) != 0;

    /// <summary>The state of an on-off property.</summary>
    public FormatEffect Get(CharacterProperties property) => property switch
    {
        CharacterProperties.Bold => Bold,
        CharacterProperties.Italic => Italic,
        CharacterProperties.Underline => Underline,
        CharacterProperties.Strikethrough => Strikethrough,
        _ => throw new ArgumentOutOfRangeException(nameof(property)),
    };

    private FormatEffect Effect(CharacterProperties property, bool on) =>
        (Mixed & property) != 0 ? FormatEffect.Undefined : on ? FormatEffect.On : FormatEffect.Off;

    /// <inheritdoc/>
    public bool Equals(CharacterFormatState other) => Mixed == other.Mixed && Equals(Format, other.Format);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is CharacterFormatState other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Format, (int)Mixed);

    /// <summary>Whether two states are the same.</summary>
    public static bool operator ==(CharacterFormatState left, CharacterFormatState right) => left.Equals(right);

    /// <summary>Whether two states differ.</summary>
    public static bool operator !=(CharacterFormatState left, CharacterFormatState right) => !left.Equals(right);

    /// <summary>The properties that differ between two formats.</summary>
    internal static CharacterProperties Differences(CharacterFormat a, CharacterFormat b)
    {
        if (ReferenceEquals(a, b))
            return CharacterProperties.None;
        CharacterProperties d = CharacterProperties.None;
        if (a.Bold != b.Bold) d |= CharacterProperties.Bold;
        if (a.Italic != b.Italic) d |= CharacterProperties.Italic;
        if (a.Underline != b.Underline) d |= CharacterProperties.Underline;
        if (a.Strikethrough != b.Strikethrough) d |= CharacterProperties.Strikethrough;
        if (a.FontFamily != b.FontFamily) d |= CharacterProperties.FontFamily;
        if (a.FontSize != b.FontSize) d |= CharacterProperties.FontSize;
        if (a.Foreground != b.Foreground) d |= CharacterProperties.Foreground;
        if (a.Background != b.Background) d |= CharacterProperties.Background;
        if (a.Link != b.Link) d |= CharacterProperties.Link;
        return d;
    }
}

/// <summary>Which paragraph properties a <see cref="ParagraphFormatState"/> found mixed.</summary>
[Flags]
public enum ParagraphProperties
{
    /// <summary>None.</summary>
    None = 0,

    /// <summary><see cref="ParagraphFormat.Alignment"/>.</summary>
    Alignment = 1 << 0,

    /// <summary><see cref="ParagraphFormat.List"/> or <see cref="ParagraphFormat.ListLevel"/>.</summary>
    List = 1 << 1,

    /// <summary><see cref="ParagraphFormat.HeadingLevel"/>.</summary>
    Heading = 1 << 2,

    /// <summary><see cref="ParagraphFormat.StartIndent"/> or <see cref="ParagraphFormat.EndIndent"/>.</summary>
    Indent = 1 << 3,

    /// <summary><see cref="ParagraphFormat.SpaceBefore"/>, <see cref="ParagraphFormat.SpaceAfter"/> or <see cref="ParagraphFormat.LineSpacing"/>.</summary>
    Spacing = 1 << 4,

    /// <summary><see cref="ParagraphFormat.Direction"/>.</summary>
    Direction = 1 << 5,
}

/// <summary>The paragraph format of a range: its first paragraph's, and which properties differ across the paragraphs it touches.</summary>
public readonly struct ParagraphFormatState : IEquatable<ParagraphFormatState>
{
    /// <summary>Creates a state.</summary>
    /// <param name="format">The first paragraph's format.</param>
    /// <param name="mixed">The properties that differ.</param>
    public ParagraphFormatState(ParagraphFormat format, ParagraphProperties mixed)
    {
        ArgumentNullException.ThrowIfNull(format);
        Format = format;
        Mixed = mixed;
    }

    /// <summary>The first paragraph's format.</summary>
    public ParagraphFormat Format { get; }

    /// <summary>The properties that differ.</summary>
    public ParagraphProperties Mixed { get; }

    /// <inheritdoc/>
    public bool Equals(ParagraphFormatState other) => Mixed == other.Mixed && Equals(Format, other.Format);

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is ParagraphFormatState other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Format, (int)Mixed);

    /// <summary>Whether two states are the same.</summary>
    public static bool operator ==(ParagraphFormatState left, ParagraphFormatState right) => left.Equals(right);

    /// <summary>Whether two states differ.</summary>
    public static bool operator !=(ParagraphFormatState left, ParagraphFormatState right) => !left.Equals(right);

    /// <summary>The alignment, or <see langword="null"/> when the paragraphs differ.</summary>
    public ParagraphAlignment? Alignment => (Mixed & ParagraphProperties.Alignment) != 0 ? null : Format.Alignment;

    /// <summary>The list kind, or <see langword="null"/> when the paragraphs differ.</summary>
    public ListKind? List => (Mixed & ParagraphProperties.List) != 0 ? null : Format.List;

    /// <summary>The properties that differ between two formats.</summary>
    internal static ParagraphProperties Differences(ParagraphFormat a, ParagraphFormat b)
    {
        if (ReferenceEquals(a, b))
            return ParagraphProperties.None;
        ParagraphProperties d = ParagraphProperties.None;
        if (a.Alignment != b.Alignment) d |= ParagraphProperties.Alignment;
        if (a.List != b.List || a.ListLevel != b.ListLevel) d |= ParagraphProperties.List;
        if (a.HeadingLevel != b.HeadingLevel) d |= ParagraphProperties.Heading;
        if (a.StartIndent != b.StartIndent || a.EndIndent != b.EndIndent) d |= ParagraphProperties.Indent;
        if (a.SpaceBefore != b.SpaceBefore || a.SpaceAfter != b.SpaceAfter || a.LineSpacing != b.LineSpacing) d |= ParagraphProperties.Spacing;
        if (a.Direction != b.Direction) d |= ParagraphProperties.Direction;
        return d;
    }
}
