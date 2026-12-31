# Fuju.Markdown

Markdown for [Fuju](https://github.com/eimsound/Fuju): a view that renders GitHub Flavored Markdown in Fluent's style.
The text is parsed incrementally, so a document that changes (an editor's preview, an AI's answer arriving piece by
piece) is parsed again only from the block a change reaches, and the blocks before it keep their nodes. The whole
document is selectable and copyable.

It follows CommonMark 0.31.2 and GitHub's extensions: tables, task lists, strikethrough and autolinks.

## Install

```sh
dotnet add package Fuju.Markdown --prerelease
```

The package needs `Fuju` and `Fuju.Fluent`, which an application built with `Fuju.Sdk` already references.

## Showing Markdown

```csharp
using static Fuju.Markdown.MarkdownUI;

Node readme = Markdown("# Hello\n\nSome **bold** text and a [link](https://example.com).");
```

`Markdown(Func<string>)` follows a tracked function instead, for text that changes, such as the preview beside an
editor:

```csharp
[State] public partial string Source { get; set; } = "";

protected override Node Build() =>
    Row(
        TextArea(() => Source, v => Source = v).Grow(),
        ScrollView(Markdown(() => Source)).Grow());
```

## Streaming an answer

`Markdown(text, isStreaming)` shows text that is still arriving. While `isStreaming` returns true, constructs open at
the end of the text (an unclosed `**`, a link whose destination is still arriving) are shown as they will most likely
end, and a last line that could still become something else (a lone `-` or `#`, a fence, a table's header row) waits
for its line break; when it returns false, the text is shown exactly as GitHub Flavored Markdown says.

```csharp
[State] public partial string Answer { get; set; } = "";
[State] public partial bool Answering { get; set; }

protected override Node Build() =>
    Markdown(() => Answer, () => Answering)
        .Reveal(TextEffects.FadeAndRise(Motion.Milliseconds(350, Easing.FastOutSlowIn), 8, TimeSpan.FromMilliseconds(40), TextEffectUnit.Word))
        .Pacing(MarkdownPacing.Smooth(200));

private async Task Ask(string question, CancellationToken cancellationToken)
{
    Answer = "";
    Answering = true;
    await foreach (string piece in client.StreamAsync(question, cancellationToken))
        Answer += piece;
    Answering = false;
}
```

- **`Reveal(TextEffect)`**: how new text appears while streaming. Each new stretch of a paragraph, heading, table cell
  or code block plays the effect (`TextEffects.Fade`, `TextEffects.FadeAndRise` or one of your own, per grapheme
  cluster, word or line); other new blocks fade in. Text that is there when the view opens, or that changes while not
  streaming, is never revealed. With reduced motion the text appears at once.
- **`Pacing(MarkdownPacing)`**: how streamed text is let out onto the screen. `MarkdownPacing.Immediate` (the default)
  shows it as it arrives; `MarkdownPacing.Smooth(charactersPerSecond, maximumLag)` lets it out at a steady pace, so
  that bursts do not jump, but never more than `maximumLag` (half a second by default) behind what has arrived.

## Setting up the view

Each method returns the view, and is called before the view is shown:

| Method | What it does |
|---|---|
| `OnLinkClick(Action<string>)` | Called with a link's destination when the user clicks it or presses `Enter` on it, in place of opening it. Without it, a link opens in the system's program for its address (`UriLauncher.Open`: http, https and mailto only). |
| `OnTaskToggle(Action<ListItem, bool>)` | Lets the user check and uncheck task list items (`- [ ]`). It is called with the item and its new state; the view does not change the text, so change it yourself. `ListItem.TaskMarkerStart` is the index of the item's `[` in the text. Without it, the check boxes are shown but cannot be changed. |
| `Images(Func<string, string, Node?>)` | Makes the node for an image, given its address and description, for example `Image(ImageSource.FromUri(new Uri(url))).Width(320)`. Returning `null` shows the description. Without it, every image is shown as its description. |
| `Render<TBlock>(Func<TBlock, Node?>)` | Shows blocks of one kind (`CodeBlock`, `Table`, `Paragraph`...) with a node of your own, such as a chart for a code block that describes one; returning `null` shows the block as the view would. |
| `HighlightCode(ICodeHighlighter)` | Colours the code in code blocks. See [Highlighting code](#highlighting-code). |
| `CopyLabel(string)` | The label of a code block's copy button. By default it is Fuju's own "Copy", in the interface language. |
| `Reveal(TextEffect)`, `Pacing(MarkdownPacing)` | See [Streaming an answer](#streaming-an-answer). |

Toggling a task in the text:

```csharp
Markdown(() => Source).OnTaskToggle((item, isChecked) =>
{
    int at = item.TaskMarkerStart + 1;
    Source = string.Concat(Source.AsSpan(0, at), isChecked ? "x" : " ", Source.AsSpan(at + 1));
});
```

## Highlighting code

Code blocks are shown in one colour until the view is given a highlighter. The package has none of its own, so that a
view of plain documents carries no grammars; [Fuju.Editor](https://www.nuget.org/packages/Fuju.Editor) brings one, with
the code editor's languages (C#, JSON, JavaScript, TypeScript, XML, HTML, CSS, YAML and Markdown) and colours:

```csharp
using Fuju.Editor;

Markdown(() => Answer, () => Answering).HighlightCode(SyntaxHighlighter.Default)
```

The language is the first word after the fence. A block without one, or in a language the highlighter does not know,
keeps the one colour. Code streamed in is coloured as it arrives, from the line the new text reaches, and the colours
follow the theme.

Another tokenizer takes part by implementing two small interfaces: `ICodeHighlighter` gives what colours a language,
and `ICodeLineHighlighter` colours one line, given the state the line before ended in:

```csharp
sealed class IniHighlighter : ICodeHighlighter, ICodeLineHighlighter
{
    public ICodeLineHighlighter? ForLanguage(string language) => language == "ini" ? this : null;

    public int InitialState => 0;

    public int HighlightLine(ReadOnlySpan<char> line, int state, List<CodeToken> tokens)
    {
        if (line.StartsWith(";"))
            tokens.Add(new CodeToken(0, line.Length, FluentColors.TextFillColorSecondary));
        return state;
    }
}
```

## Selecting and copying

The text can be selected across the whole document, from one block into the next, and the view joins a selection area
around it where there is one (`.SelectionArea()`). A copy puts three formats on the clipboard: the text as shown
(`text/plain`), the HTML of the blocks the selection touches (`text/html`, as cmark-gfm renders it), and their Markdown
source (`text/markdown`). A code block's copy button copies its code.

## Reading the syntax tree

`MarkdownSyntax.Parse(text)` parses a document as GitHub Flavored Markdown and returns its blocks (headings,
paragraphs, lists, quotes, code, tables), each with its inlines (text, emphasis, links, images, code, breaks): the tree
the view shows, for a program that reads a document instead of showing it, such as an importer or an outline.

## What is not supported

- **Math**: LaTeX (`$...$`, `$$...$$`) is shown as written.
- **Raw HTML**: HTML blocks and inline HTML are shown as text, as written; only `<br>` breaks a line.
- **Images** load only through `Images(...)`; the view makes no network or file access of its own.

Licensed under the [Apache License 2.0](https://github.com/eimsound/Fuju.Toolkit/blob/main/LICENSE).
