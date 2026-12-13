namespace Fuju.Maps;

/// <summary>
/// Something in a style this map does not read: an unsupported property, layer type, expression or value, or an invalid
/// one. The rest of the style is used; what is recorded keeps its default or is left out.
/// </summary>
/// <param name="path">Where it is in the style, as <c>layers[3].paint.fill-color</c>.</param>
/// <param name="message">What is not read, and why.</param>
public readonly struct StyleDiagnostic(string path, string message) : IEquatable<StyleDiagnostic>
{
    /// <summary>Where it is in the style, as <c>layers[3].paint.fill-color</c>.</summary>
    public string Path { get; } = path;

    /// <summary>What is not read, and why.</summary>
    public string Message { get; } = message;

    /// <inheritdoc/>
    public bool Equals(StyleDiagnostic other) => Path == other.Path && Message == other.Message;

    /// <inheritdoc/>
    public override bool Equals(object? obj) => obj is StyleDiagnostic other && Equals(other);

    /// <inheritdoc/>
    public override int GetHashCode() => HashCode.Combine(Path, Message);

    /// <summary>The path and the message.</summary>
    public override string ToString() => Path + ": " + Message;

    /// <summary>Whether two diagnostics are equal.</summary>
    public static bool operator ==(StyleDiagnostic left, StyleDiagnostic right) => left.Equals(right);

    /// <summary>Whether two diagnostics differ.</summary>
    public static bool operator !=(StyleDiagnostic left, StyleDiagnostic right) => !left.Equals(right);
}
