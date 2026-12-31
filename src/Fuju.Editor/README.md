# Fuju.Editor

A code editor for [Fuju](https://github.com/eimsound/Fuju), in Fluent's style: syntax highlighting, line numbers,
multiple carets, find and replace, and documents of a hundred thousand lines that open and edit without lag. Part of
[Fuju.Toolkit](https://github.com/eimsound/Fuju.Toolkit).

```sh
dotnet add package Fuju.Editor --prerelease
```

```csharp
using Fuju;
using Fuju.Editor;
using static Fuju.Editor.EditorUI;

public sealed partial class Scratch : Component
{
    [State] public partial string Source { get; set; } = "{ \"name\": \"Fuju\" }";

    private readonly CodeDocument _file = new(File.ReadAllText("Program.cs"));

    protected override Node Build() =>
        UI.Column(
            CodeEditor(() => Source, v => Source = v)      // text held elsewhere, written back after each edit
                .Language(SyntaxLanguage.Json)
                .AccessibleName("Settings")
                .Height(160),
            CodeEditor(_file)                              // a document: nothing is copied as it is edited
                .Language(SyntaxLanguage.FromFileName("Program.cs"))
                .TabSize(4)
                .WordWrap()
                .AccessibleName("Program.cs")
                .Grow(1)
        ).Gap(8);
}
```

- **The document** (`CodeDocument`) is a rope indexed by line: opening, typing and undoing cost in proportion to the
  edit, not to the file. It reports each change (`TextChanged`), keeps the undo history (typing grouped by word, as
  Fuju's text box does) and can be shared by several editors. Line breaks are kept as `\n`.
- **Highlighting** is incremental. Each line starts in the state the previous line ended in. After an edit the
  grammar scans from the changed line until the states agree again. Built-in languages include C#, JSON (with
  comments), JavaScript, TypeScript, XML, HTML (with its scripts and styles), CSS, YAML, Markdown (with fenced code
  in those languages) and plain text. Use `.Language(SyntaxLanguage.Yaml)` or `SyntaxLanguage.FromFileName` for
  `.yaml` and `.yml` files. YAML highlighting follows document boundaries, multiline scalars and the indentation of
  literal and folded blocks, and recognises comments, anchors, aliases and tags. Another language is a
  `SyntaxLanguage` with a `SyntaxGrammar` of its own.
- **Code in Markdown**: `SyntaxHighlighter.Default` colours the code blocks of
  [Fuju.Markdown](https://www.nuget.org/packages/Fuju.Markdown)'s view in the same languages and colours, by the name
  after the fence (`cs`, `json`, `ts`, `yml`...): `Markdown(text).HighlightCode(SyntaxHighlighter.Default)`. Give
  `new SyntaxHighlighter(name => ...)` a function for languages of your own.
- **Editing**: brackets and quotes typed in pairs (and typed over, and deleted together), the indentation kept on
  `Enter` and opened after a bracket, `Tab` and `Shift+Tab` to indent and outdent, `Ctrl+/` (`Cmd+/`) to toggle
  comments, `Alt+Up` and `Alt+Down` to move lines, `Shift+Alt+Up` and `Down` to copy them, the matching bracket
  highlighted, cut, copy and paste (a whole line without a selection), and undo and redo. An
  application's `.OnPaste(...)` on the editor comes before the editor's own paste, from the keys and the menu alike.
- **Input methods**: what is being composed shows in its own editor, at the primary caret, and is not in the document:
  `Text`, `TextChanged`, the bound string and other editors of the document do not see it. Accepted text reaches the
  document at every caret, as one change and one undo step. Edits made elsewhere, undo included, go on meanwhile and
  move the composition with the text; one that changes the text it is to replace ends it.
- **Diagnostics** supplied by the application appear as wavy underlines. The line-number gutter marks the most
  severe diagnostic on each line with three strokes for an error, two for a warning and one for information.
  Press `F8` or `Shift+F8` to select the next or previous range and read its message. Navigation wraps and also
  works in a read-only editor. `Escape` dismisses the message. Screen readers receive text annotations on the
  exposed lines and hear the message on each jump, including at an empty range.

  ```csharp
  var document = new CodeDocument("标题\t🙂\n");
  var editor = CodeEditor(document).AccessibleName("Draft");
  int version = document.Version;
  document.TrySetDiagnostics("Draft check", version,
  [
      new(2, 3, Fuju.Accessibility.TextAnnotationKind.Warning, "Replace the tab with a space."),
      new(6, 6, Fuju.Accessibility.TextAnnotationKind.Error, "Add a body after the heading."),
  ]);
  ```

  Use UTF-16 offsets in the text that was checked, with an exclusive end. Each tab and normalized `\n` counts
  once, and `🙂` takes two units. A range may cross lines or overlap another. Its ends must fall between Unicode
  scalars. For an asynchronous check, capture the document, version and text together on the UI thread, and return
  to that thread to call `TrySetDiagnostics` on the same document.

  Each source (a language server, a linter) names its batch, and a batch replaces only that source's diagnostics;
  `document.Diagnostics` holds every source's in document order. Diagnostics move with edits: a range does not grow
  when text is typed at its edges, and one whose text is all removed goes. A batch checked against an earlier
  version is moved across the edits made since, so results stay visible while the user types. `TrySetDiagnostics`
  returns `false` and changes nothing for a batch older than the one shown for its source, from before the text
  was replaced with `document.Text`, or more than 256 edits old. An empty batch removes the source's diagnostics.
  To drive navigation from buttons, use `editor.GoToNextDiagnostic()`, `editor.GoToNextDiagnostic(backwards: true)`
  or `editor.GoToDiagnostic(index)` with a zero-based index into `document.Diagnostics`.
- **Carets**: `Alt+click` adds a caret, `Ctrl+D` (`Cmd+D`) adds the next occurrence of the selection, `Escape` keeps
  only the last one added; typing, deleting and pasting (a line for each caret) work at all of them.
- **Find and replace**: `Ctrl+F` (`Cmd+F`) finds, `Ctrl+H` (`Cmd+Alt+F`) replaces, matching case, whole words or a
  regular expression (`$1` in the replacement), within a line; `F3` and `Shift+F3` (`Cmd+G`, `Cmd+Shift+G`) step
  through the matches. `Ctrl+G` goes to a line.
- **Movement keys**: each system's own: on macOS the system's key bindings (the user's own included) move, select
  and delete by character, word, line, page and document; on Windows and Linux the arrows, `Home`, `End`, `Page Up`,
  `Page Down` and their word and selection forms do as in Windows' text boxes. The pointer selects (a click, a double
  click for a word, a triple click for a line, `Shift+click` to extend, a drag).
- **Options**: `.Language(...)`, `.TabSize(...)`, `.InsertSpaces(...)`, `.WordWrap()`, `.LineNumbers(...)`,
  `.FontLigatures()`, `.ReadOnly()`, each also taking a function to follow, and `.HighlightCurrentLine(...)`.
- **Font features**: a font's ligatures and contextual alternates (an arrow for `=>`) are off, as in Visual Studio Code,
  until `.FontLigatures()` shows them. Any other OpenType feature is set with Fuju's own modifier on the editor or
  around it, and wins over the switch: `.FontFeatures(FontFeatures.SlashedZero + FontFeatures.StylisticSet(2))`. The
  comparison below takes both, its switch as the property `FontLigatures`.
- **Accessibility**: a multi-line text input with its selection, read-only when it is, and its text line by line as
  it is shown (the lines near the view and the caret's, in a document of any length), which screen readers read by
  character, word and line; give it a name with `.AccessibleName(...)`. See
  [Localisation](#localisation) for the words it uses.
- **Look**: the text is laid out as Fuju's text boxes lay theirs out (font fallback, grapheme clusters, right-to-left
  runs kept in order inside a line), in the system's monospaced family (`EditorTokens.Text`, the core's code style),
  with full-width punctuation at its full width so that columns line up, and every colour is a token (`EditorTokens`): Fluent's text box for the surface and Visual Studio Code's light and
  dark themes for the syntax; in high contrast all of them are the system's colours. The gutter mirrors in
  right-to-left layout; the code stays left to right. The caret blinks at the system's rate, and stays solid where the
  user turned blinking off or the system reduces motion. A drag that selects scrolls on past the view's edge; a finger
  scrolls the text.

## Read-only comparisons

`DiffEditor` compares two text snapshots by line. Both columns share a scroll position. Long lines wrap to the
column width, and the next pair starts below the taller line. In a narrow view, set `Inline` to show each removal
before its additions in one column. Minus and plus signs distinguish changes even in high contrast.
To style them, set `EditorTokens.RemovedLineMarker` and `EditorTokens.AddedLineMarker`. The corresponding fills
are `EditorTokens.RemovedLineBackground` and `EditorTokens.AddedLineBackground`.

```csharp
using Fuju;
using Fuju.Editor;
using static Fuju.Editor.EditorUI;

var comparison = DiffEditor("one\ntwo\nthree", "one\nsecond\nthird\nthree")
    .AccessibleName("Revisions")
    .Height(360);

comparison.Inline = true;
comparison.GoToChange(0);
```

- Press **F7** or **Shift+F7** to move between changes, wrapping at either end. In code use `NextChange()`,
  `PreviousChange()` or `GoToChange(index)` with a zero-based index into `Hunks`.
- **F6** switches sides. Click a column or a changed line to choose that side. In inline mode an unchanged line
  belongs to the active side. Drag or use the usual movement and selection keys. **Ctrl+C** (**Cmd+C** on macOS)
  copies the selection or the current line from that revision alone. The signs, alignment gaps and lines from the
  other revision stay out of the clipboard. **Ctrl+A** (**Cmd+A**) selects the active revision.
- `IsOriginal` identifies the active side. `Selection` and `Select(original, anchor, caret)` use UTF-16 offsets in
  that side's text with line endings normalised to `\n`. Assistive technology reads the active revision and its
  change annotations.

To use a comparison computed elsewhere, supply the complete list of changes in order. Each `DiffHunk` gives the
original start and count, then the modified start and count. The example below groups the replacement and addition
in one change.

```csharp
var comparison = DiffEditor("one\ntwo\nthree", "one\nsecond\nthird\nthree",
    [new DiffHunk(1, 1, 1, 2)], inline: true).AccessibleName("Revisions");
```

Lines start at zero. An empty file has zero lines. A trailing line break adds an empty final line. A count of zero
on one side marks the position between lines there. Ranges must be in bounds, disjoint and nonempty on at least
one side. Lines outside the ranges must match, or the factory throws `ArgumentException`. Without supplied changes,
the comparison is a patience diff: lines that occur once in both texts anchor it, and repeated lines such as blank
lines and braces are matched only between neighbouring anchors. The resulting edits may differ from a shortest edit
script.

## Localisation

The find bar, the menus, the messages and what a screen reader says come in 40 languages and follow the interface
language, in an editor already on screen too; the counts are in the region's digits. To change one text, name it
`Fuju.Editor.` and its `EditorStrings` property in the application's string table, for example
`{ "Fuju.Editor.RoleDescription": "Query editor" }`. To replace all of them, in every language, set
`EditorStrings.Current`; `EditorStrings.UseLocale()` goes back to the translations. The menus' usual commands and the
severity of a diagnostic are Fuju's own words (`Controls.Copy`). See
[Fuju's localisation guide](https://github.com/eimsound/Fuju/blob/main/docs/guide/localisation.md).
