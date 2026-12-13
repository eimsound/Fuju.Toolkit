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
- **Highlighting** is incremental: each line is coloured from the state the line before it ends in, and after an edit
  only the lines whose state changed are coloured again. Built in: C#, JSON (with comments), JavaScript, TypeScript,
  XML, HTML (with its scripts and styles), CSS, Markdown (with fenced code in those languages) and plain text. Another
  language is a `SyntaxLanguage` with a `SyntaxGrammar` of its own.
- **Editing**: brackets and quotes typed in pairs (and typed over, and deleted together), the indentation kept on
  `Enter` and opened after a bracket, `Tab` and `Shift+Tab` to indent and outdent, `Ctrl+/` (`Cmd+/`) to toggle
  comments, `Alt+Up` and `Alt+Down` to move lines, `Shift+Alt+Up` and `Down` to copy them, the matching bracket
  highlighted, cut, copy and paste (a whole line without a selection), undo and redo, and input-method composition.
- **Carets**: `Alt+click` adds a caret, `Ctrl+D` (`Cmd+D`) adds the next occurrence of the selection, `Escape` keeps
  only the last one added; typing, deleting and pasting (a line for each caret) work at all of them.
- **Find and replace**: `Ctrl+F` (`Cmd+F`) finds, `Ctrl+H` (`Cmd+Alt+F`) replaces, matching case, whole words or a
  regular expression (`$1` in the replacement), within a line; `F3` and `Shift+F3` (`Cmd+G`, `Cmd+Shift+G`) step
  through the matches. `Ctrl+G` goes to a line.
- **Movement keys**: on macOS the system's key bindings move and select (by character, word, line, page, document).
  On Windows and Linux the arrows, `Home`, `End`, `Page Up`, `Page Down` and their word and selection forms do not yet
  reach the editor: Fuju 0.1.0-preview.16 keeps its table from keys to editing commands internal. The pointer selects
  everywhere (a click, a double click for a word, a triple click for a line, `Shift+click` to extend, a drag).
- **Options**: `.Language(...)`, `.TabSize(...)`, `.InsertSpaces(...)`, `.WordWrap()`, `.LineNumbers(...)`,
  `.HighlightCurrentLine(...)`, `.ReadOnly()`, each also taking a function to follow.
- **Accessibility**: a multi-line text input with its text and selection, read-only when it is; give it a name with
  `.AccessibleName(...)`. `EditorStrings.Current` translates what it says.
- **Look**: the text is in the first monospace family the system has (`EditorTokens.Text`), and every colour is a
  token (`EditorTokens`): Fluent's text box for the surface and Visual Studio Code's light and dark themes for the
  syntax; in high contrast all of them are the system's colours. The gutter mirrors in right-to-left layout; the code
  stays left to right. The caret blinks, and stays solid when the system reduces motion.
