using System.Text;
using Fuju;
using Fuju.Editor;
using Fuju.Fluent;
using static Fuju.UI;

namespace Gallery;

/// <summary>
/// The page of <c>Fuju.Editor</c>: a code editor with a sample in each language it colours, a generated document of a
/// hundred thousand lines, and its options.
/// </summary>
public static class EditorPage
{
    /// <summary>Builds the page.</summary>
    public static Node Content() => new EditorDemo();
}

internal sealed partial class EditorDemo : Component
{
    private const string Large = "Large document (100,000 lines)";

    private static readonly SyntaxLanguage[] s_languages =
    [
        SyntaxLanguage.CSharp, SyntaxLanguage.Json, SyntaxLanguage.Yaml, SyntaxLanguage.JavaScript, SyntaxLanguage.TypeScript, SyntaxLanguage.Xml,
        SyntaxLanguage.Html, SyntaxLanguage.Css, SyntaxLanguage.Markdown, SyntaxLanguage.PlainText,
    ];

    private static readonly string[] s_choices = [.. s_languages.Select(l => l.Name), Large];
    private static readonly string[] s_tabSizes = ["2", "4", "8"];

    private readonly Dictionary<string, CodeDocument> _documents = [];

    [State] public partial string Choice { get; set; } = "C#";
    [State] public partial string TabSize { get; set; } = "4";
    [State] public partial bool WrapLines { get; set; }
    [State] public partial bool LineNumbers { get; set; } = true;
    [State] public partial bool Spaces { get; set; } = true;
    [State] public partial bool Ligatures { get; set; }
    [State] public partial bool ReadOnly { get; set; }

    private CodeDocument DocumentFor(string choice)
    {
        if (!_documents.TryGetValue(choice, out CodeDocument? document))
        {
            document = new CodeDocument(choice == Large ? Generated() : Sample(choice));
            _documents[choice] = document;
        }

        return document;
    }

    private static SyntaxLanguage LanguageFor(string choice) =>
        s_languages.FirstOrDefault(l => l.Name == choice) ?? SyntaxLanguage.CSharp;

    protected override Node Build() =>
        Column(
            Text("Code editor").TextStyle(FluentTextStyles.Title),
            Text("Syntax highlighting, line numbers, brackets and quotes in pairs, Alt+click for another caret, Ctrl+D (Cmd+D) for the next occurrence, Ctrl+F and Ctrl+H (Cmd+F, Cmd+Alt+F) to find and replace, Ctrl+G to go to a line.")
                .Wrap()
                .TextStyle(FluentTextStyles.Body),
            Row(
                ComboBox(() => Choice, v => Choice = v, s_choices).Width(260).AccessibleName("Document"),
                ComboBox(() => TabSize, v => TabSize = v, s_tabSizes).Width(80).AccessibleName("Tab size")
            ).Gap(12),
            UI.Wrap(
                ToggleSwitch("Word wrap", () => WrapLines, v => WrapLines = v),
                ToggleSwitch("Line numbers", () => LineNumbers, v => LineNumbers = v),
                ToggleSwitch("Indent with spaces", () => Spaces, v => Spaces = v),
                ToggleSwitch("Font ligatures", () => Ligatures, v => Ligatures = v),
                ToggleSwitch("Read-only", () => ReadOnly, v => ReadOnly = v)
            ).Gap(24, 12),
            EditorUI.CodeEditor(DocumentFor("C#"))
                .Document(() => DocumentFor(Choice))
                .Language(() => LanguageFor(Choice))
                .TabSize(() => int.Parse(TabSize, System.Globalization.CultureInfo.InvariantCulture))
                .InsertSpaces(() => Spaces)
                .WordWrap(() => WrapLines)
                .LineNumbers(() => LineNumbers)
                .FontLigatures(() => Ligatures)
                .ReadOnly(() => ReadOnly)
                .AccessibleName("Code")
                .TestId("editor")
                .Height(480),
            new EditorDiagnosticsDemo()
        ).Gap(12).Padding(24);

    /// <summary>A hundred thousand lines of C#, to show that opening, scrolling and typing do not depend on the size.</summary>
    private static string Generated()
    {
        var builder = new StringBuilder("// A generated file of 100,000 lines.\nnamespace Generated;\n\npublic static class Values\n{\n");
        for (int i = 0; i < 99_993; i++)
            builder.Append("    public const int Value").Append(i).Append(" = ").Append(i * 7).Append("; // \"").Append(i % 3 == 0 ? "fizz" : "buzz").Append("\"\n");
        return builder.Append("}\n").ToString();
    }

    private static string Sample(string language) => language switch
    {
        "C#" => """
            using System;

            namespace Demo;

            /// <summary>Greets people.</summary>
            public sealed class Greeter(string greeting)
            {
                private int _count;

                public string Greet(string name)
                {
                    _count++;
                    return $"{greeting}, {name}! (#{_count})"; // An interpolated string
                }
            }

            #if DEBUG
            static void Main() => Console.WriteLine(new Greeter("Hello").Greet("world"));
            #endif

            """,
        "JSON" => """
            {
              "name": "fuju-editor",
              "version": "0.1.0",
              "private": true,
              "keywords": ["editor", "code"],
              "settings": { "tabSize": 4, "wrap": false, "ratio": 1.5e-3 },
              // JSON with comments
              "nothing": null
            }

            """,
        "YAML" => """
            ---
            defaults: &layout
              columns: 2
              wrap: true
            pages:
              - title: 'Editor''s notes'
                layout: *layout
                text: |-  # Keep the line breaks
                  # Heading
                  See also: "Shortcuts"
              - title: "Chapter #2"
                layout: { columns: 1, wrap: false }
            ...
            ---
            edition: !!str 2026
            summary: >
              A guide to editing
              and publishing a page.

            """,
        "JavaScript" => """
            // Counts words in a text.
            export function countWords(text) {
              const words = text.split(/\s+/).filter(Boolean);
              const counts = new Map();
              for (const word of words) {
                counts.set(word, (counts.get(word) ?? 0) + 1);
              }
              return `${words.length} words, ${counts.size} distinct`;
            }

            """,
        "TypeScript" => """
            interface Shape {
              readonly kind: "circle" | "square";
              size: number;
            }

            export function area(shape: Shape): number {
              switch (shape.kind) {
                case "circle": return Math.PI * shape.size ** 2;
                default: return shape.size * shape.size;
              }
            }

            """,
        "XML" => """
            <?xml version="1.0" encoding="utf-8"?>
            <Project Sdk="Microsoft.NET.Sdk">
              <!-- A project file -->
              <PropertyGroup>
                <TargetFramework>net11.0</TargetFramework>
                <Description><![CDATA[Fish & chips]]></Description>
              </PropertyGroup>
            </Project>

            """,
        "HTML" => """
            <!DOCTYPE html>
            <html lang="en">
            <head>
              <style>
                body { font-family: system-ui; margin: 2rem; }
              </style>
            </head>
            <body>
              <h1 class="title">Hello &amp; welcome</h1>
              <script>
                document.querySelector(".title").textContent += "!";
              </script>
            </body>
            </html>

            """,
        "CSS" => """
            /* A card */
            .card {
              display: grid;
              gap: 8px;
              color: #1b1b1b;
              background: rgb(255 255 255 / 0.7) !important;
            }

            @media (prefers-color-scheme: dark) {
              .card:hover { color: white; }
            }

            """,
        "Markdown" => """
            # Fuju.Editor

            A *code editor* with **syntax highlighting** and `inline code`.

            - Opens [large files](https://github.com/eimsound/Fuju.Toolkit) quickly
            - Colours fenced code:

            ```csharp
            var editor = EditorUI.CodeEditor(document);
            ```

            > A quotation.

            """,
        _ => "Plain text, without colours.\n\tA tab, and a line long enough to wrap when word wrap is on and the window is narrow enough for it to need to.\n",
    };
}
