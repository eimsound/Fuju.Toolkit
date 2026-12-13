using System.Text;

namespace Fuju.RichText;

/// <summary>Rich text to and from plain text: what is copied as text, and what plain text pastes as.</summary>
public static class RichTextPlainText
{
    /// <summary>Writes a document as plain text: paragraphs and line breaks each a line, objects their alternate text.</summary>
    public static string Write(RichTextDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return Write(document.ToFragment());
    }

    /// <summary>Writes a fragment as plain text, as <see cref="Write(RichTextDocument)"/>.</summary>
    /// <param name="fragment">The fragment.</param>
    /// <param name="newLine">The line separator; <c>\n</c> by default.</param>
    public static string Write(RichTextFragment fragment, string newLine = "\n")
    {
        ArgumentNullException.ThrowIfNull(fragment);
        ArgumentNullException.ThrowIfNull(newLine);
        var output = new StringBuilder(fragment.Text.Length);
        int at = 0;
        foreach (FormatRun run in fragment.Runs)
        {
            for (int i = at; i < at + run.Length; i++)
            {
                char c = fragment.Text[i];
                if (c is '\n' or RichTextDocument.LineBreak)
                    output.Append(newLine);
                else if (c == InlineObject.Character && run.Format.Object is { } value)
                    output.Append(value.AlternateText);
                else
                    output.Append(c);
            }

            at += run.Length;
        }

        return output.ToString();
    }

    /// <summary>Reads plain text: each line a paragraph, in the default formats.</summary>
    public static RichTextFragment Read(string text) => RichTextFragment.FromText(text);
}
