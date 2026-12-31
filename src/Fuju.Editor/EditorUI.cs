namespace Fuju.Editor;

/// <summary>
/// The code editor's factory and its modifiers. A modifier that takes a function follows it: the editor changes when
/// state the function reads changes.
/// </summary>
public static partial class EditorUI
{
    /// <summary>
    /// A code editor of a document: the editor shows it, edits it (with its undo history) and follows changes made to it
    /// elsewhere. The way to edit a large file: nothing is copied as it is typed.
    /// </summary>
    /// <param name="document">The document; several editors may share one.</param>
    public static CodeEditorNode CodeEditor(CodeDocument document)
    {
        ArgumentNullException.ThrowIfNull(document);
        return new CodeEditorNode(document);
    }

    /// <summary>
    /// A code editor of text held elsewhere: it shows <paramref name="text"/>, following it as it changes, and passes the
    /// whole text to <paramref name="setText"/> after each edit. For a large document, give a <see cref="CodeDocument"/>
    /// instead, which is not copied as it is edited.
    /// </summary>
    /// <param name="text">The text to show.</param>
    /// <param name="setText">Takes the text after each edit.</param>
    public static CodeEditorNode CodeEditor(Func<string> text, Action<string> setText)
    {
        ArgumentNullException.ThrowIfNull(text);
        ArgumentNullException.ThrowIfNull(setText);
        var editor = new CodeEditorNode(new CodeDocument(Reactive.Untracked(text) ?? ""));
        editor.BindText(text, setText);
        return editor;
    }

    /// <summary>Shows and edits the document a function gives, following it (to switch between open files).</summary>
    public static CodeEditorNode Document(this CodeEditorNode editor, Func<CodeDocument> document)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(document);
        Binding<CodeDocument>.Start(editor, document, static (node, value) => ((CodeEditorNode)node).Document = value);
        return editor;
    }

    /// <summary>Colours and edits the text as a language (<see cref="SyntaxLanguage.CSharp"/>, <see cref="SyntaxLanguage.Json"/>...).</summary>
    public static CodeEditorNode Language(this CodeEditorNode editor, SyntaxLanguage language)
    {
        ArgumentNullException.ThrowIfNull(editor);
        editor.Language = language;
        return editor;
    }

    /// <summary>Colours and edits the text as the language a function gives, following it.</summary>
    public static CodeEditorNode Language(this CodeEditorNode editor, Func<SyntaxLanguage> language)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(language);
        Binding<SyntaxLanguage>.Start(editor, language, static (node, value) => ((CodeEditorNode)node).Language = value);
        return editor;
    }

    /// <summary>Sets how many columns a tab advances to (4 by default).</summary>
    public static CodeEditorNode TabSize(this CodeEditorNode editor, int columns)
    {
        ArgumentNullException.ThrowIfNull(editor);
        editor.TabSize = columns;
        return editor;
    }

    /// <summary>Sets the tab size from a function, following it.</summary>
    public static CodeEditorNode TabSize(this CodeEditorNode editor, Func<int> columns)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(columns);
        Binding<int>.Start(editor, columns, static (node, value) => ((CodeEditorNode)node).TabSize = value);
        return editor;
    }

    /// <summary>Sets whether indentation is made of spaces (the default) or tabs.</summary>
    public static CodeEditorNode InsertSpaces(this CodeEditorNode editor, bool spaces = true)
    {
        ArgumentNullException.ThrowIfNull(editor);
        editor.InsertSpaces = spaces;
        return editor;
    }

    /// <summary>Sets whether indentation is made of spaces from a function, following it.</summary>
    public static CodeEditorNode InsertSpaces(this CodeEditorNode editor, Func<bool> spaces)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(spaces);
        Binding<bool>.Start(editor, spaces, static (node, value) => ((CodeEditorNode)node).InsertSpaces = value);
        return editor;
    }

    /// <summary>Sets whether long lines wrap at the editor's width (off by default).</summary>
    public static CodeEditorNode WordWrap(this CodeEditorNode editor, bool wrap = true)
    {
        ArgumentNullException.ThrowIfNull(editor);
        editor.WordWrap = wrap;
        return editor;
    }

    /// <summary>Sets whether long lines wrap from a function, following it.</summary>
    public static CodeEditorNode WordWrap(this CodeEditorNode editor, Func<bool> wrap)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(wrap);
        Binding<bool>.Start(editor, wrap, static (node, value) => ((CodeEditorNode)node).WordWrap = value);
        return editor;
    }

    /// <summary>
    /// Sets whether the font's ligatures and contextual alternates show (off by default). Single OpenType features, a
    /// stylistic set or a slashed zero, are set with the core's <c>.FontFeatures(...)</c> on the editor or around it.
    /// </summary>
    public static CodeEditorNode FontLigatures(this CodeEditorNode editor, bool show = true)
    {
        ArgumentNullException.ThrowIfNull(editor);
        editor.FontLigatures = show;
        return editor;
    }

    /// <summary>Sets whether the font's ligatures and contextual alternates show from a function, following it.</summary>
    public static CodeEditorNode FontLigatures(this CodeEditorNode editor, Func<bool> show)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(show);
        Binding<bool>.Start(editor, show, static (node, value) => ((CodeEditorNode)node).FontLigatures = value);
        return editor;
    }

    /// <summary>Sets whether the gutter shows line numbers (on by default).</summary>
    public static CodeEditorNode LineNumbers(this CodeEditorNode editor, bool show = true)
    {
        ArgumentNullException.ThrowIfNull(editor);
        editor.ShowLineNumbers = show;
        return editor;
    }

    /// <summary>Sets whether the gutter shows line numbers from a function, following it.</summary>
    public static CodeEditorNode LineNumbers(this CodeEditorNode editor, Func<bool> show)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(show);
        Binding<bool>.Start(editor, show, static (node, value) => ((CodeEditorNode)node).ShowLineNumbers = value);
        return editor;
    }

    /// <summary>Sets whether the lines holding a caret are highlighted (on by default).</summary>
    public static CodeEditorNode HighlightCurrentLine(this CodeEditorNode editor, bool highlight = true)
    {
        ArgumentNullException.ThrowIfNull(editor);
        editor.HighlightCurrentLine = highlight;
        return editor;
    }

    /// <summary>Makes the text read-only: it can be read, selected, searched and copied, not changed.</summary>
    public static CodeEditorNode ReadOnly(this CodeEditorNode editor, bool readOnly = true)
    {
        ArgumentNullException.ThrowIfNull(editor);
        editor.IsReadOnly = readOnly;
        return editor;
    }

    /// <summary>Makes the text read-only while a function says so, following it.</summary>
    public static CodeEditorNode ReadOnly(this CodeEditorNode editor, Func<bool> readOnly)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(readOnly);
        Binding<bool>.Start(editor, readOnly, static (node, value) => ((CodeEditorNode)node).IsReadOnly = value);
        return editor;
    }
}
