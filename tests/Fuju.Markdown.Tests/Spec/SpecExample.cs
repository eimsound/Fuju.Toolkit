using System.Text.Json;

namespace Fuju.Markdown.Tests.Spec;

/// <summary>An example of the CommonMark spec or of GitHub Flavored Markdown's: Markdown and the HTML it renders as.</summary>
public sealed record SpecExample(int Number, string Section, string Markdown, string Html)
{
    public override string ToString() => $"Example {Number} ({Section})";

    /// <summary>The examples of an embedded file of the spec's JSON form.</summary>
    public static IEnumerable<SpecExample> Load(string name)
    {
        using Stream stream = typeof(SpecExample).Assembly.GetManifestResourceStream($"Spec.{name}.json")
            ?? throw new InvalidOperationException($"No embedded spec named {name}.");
        using JsonDocument document = JsonDocument.Parse(stream);
        var examples = new List<SpecExample>();
        foreach (JsonElement e in document.RootElement.EnumerateArray())
        {
            examples.Add(new SpecExample(
                e.GetProperty("example").GetInt32(),
                e.GetProperty("section").GetString()!,
                e.GetProperty("markdown").GetString()!,
                e.GetProperty("html").GetString()!));
        }

        return examples;
    }
}
