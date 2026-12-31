# Fuju.RichText

A rich text editor for [Fuju](https://github.com/eimsound/Fuju), as WinUI's `RichEditBox`, in Fluent's style: paragraphs
with alignment, indents, lists and spacing; bold, italic, underline, strikethrough, fonts, sizes, colours and links;
inline images; undo and redo; and a toolbar of Fluent buttons. Part of
[Fuju.Toolkit](https://github.com/eimsound/Fuju.Toolkit).

```sh
dotnet add package Fuju.RichText --prerelease
```

```csharp
using Fuju;
using Fuju.RichText;
using static Fuju.RichText.RichTextUI;

public sealed class Notes
{
    private readonly RichTextDocument _document = new("Hello, world");

    public Node Build()
    {
        ColumnLayout editor = RichTextEditor(_document, out RichTextNode box);   // the box with its toolbar above it
        box.AccessibleName("Notes");                                              // name the box for screen readers
        return editor;
    }

    // The box alone, or the toolbar separately:
    //   RichEditBox(_document)     Toolbar(box)
    public string Markdown => RichTextMarkdown.Write(_document);
}
```

- **The document** is a `RichTextDocument`: text with the formats of its characters and paragraphs. Several editors may
  share one; code may change it (`Replace`, `ApplyCharacterFormat`, `FormatParagraphs`...) and every editor follows.
  Its undo history groups typing into words.
- **Formats** follow WinUI: `CharacterFormat` (bold, italic, underline, strikethrough, font, size, colours, link, inline
  object) and `ParagraphFormat` (alignment, indents, list, spacing, heading level, direction). `SelectionFormat` gives
  a selection's format with the properties that differ marked mixed (`FormatEffect.Undefined`), as `ITextCharacterFormat`
  does; at a caret, a format set applies to what is typed next.
- **Keys**: `Ctrl`+`B`, `I`, `U` (`Cmd` on a Mac) toggle bold, italic and underline; `Enter` starts a paragraph and
  `Shift`+`Enter` breaks the line within it; on Windows and Linux `Ctrl`+`L`, `E`, `R`, `J` align and `Ctrl`+`Shift`+`L`
  makes a bulleted list. `Ctrl`+click follows a link (`LinkInvoked`).
- **Reading and writing**: `RichTextPlainText`, `RichTextMarkdown` (a subset that round-trips, parsed by
  `Fuju.Markdown`) and `RichTextHtml`, which writes HTML and reads only a safe subset: no scripts, styles, event
  attributes or `javascript:` links. Copy puts plain text and HTML on the clipboard. Paste reads HTML through the same
  parser and falls back to plain text when the HTML is missing or yields no text. RTF is not supported.
  Copied files and images are the application's to paste: its `.OnKeyDown` on the editor comes before the editor's own
  keys, reads them from the window's clipboard and calls `InsertObject`.
- **Inline objects**: `InlineImage`, or your own `InlineObject`, drawn by the object, are one character that is
  selected and deleted as such, whatever combining mark or joiner is beside it, and that a screen reader reads as its
  alternate text. The clipboard carries an object's
  own HTML, Markdown and alternate text. Document fragments keep the object itself.
- **Input methods**: what is being composed shows in its own editor alone, in the place of the selection and in the
  format typing takes. The document, its undo history, its other editors and whatever follows its changes get the
  accepted text, as one step. An edit made elsewhere moves the composition with the text; one that changes the text it
  is to replace ends it.
- **Accessibility**: a multiline text input with its text, lines and selection; the toolbar's buttons are named and show
  their state. What they say follows the interface language; a message such as `Fuju.RichText.Bold` in the
  application's string table changes one of the texts and `RichTextStrings.Current` all of them
  ([localisation](https://github.com/eimsound/Fuju/blob/main/docs/guide/localisation.md)).
- **Colours and sizes** follow Fluent's tokens (`RichTextTokens`), in light, dark and high contrast; text and layout
  mirror in right-to-left interfaces and each paragraph takes the direction of its text.
