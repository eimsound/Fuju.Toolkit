using Fuju.Fluent;
using Fuju.Input;

namespace Fuju.RichText;

/// <summary>
/// The rich text editor's factories and modifiers. A modifier that takes a function follows it: the editor changes when
/// state the function reads changes.
/// </summary>
public static class RichTextUI
{
    private static Style? s_style;

    /// <summary>
    /// An editor box of a document, drawn as Fluent's text box (<c>RichEditBox</c>): the box shows the document, edits it
    /// with its undo history and follows changes made to it elsewhere.
    /// </summary>
    /// <param name="document">The document; several editors may share one. A new empty one when null.</param>
    public static RichTextNode RichEditBox(RichTextDocument? document = null)
    {
        var editor = new RichTextNode(document);
        return editor
            .Style(s_style ??= Freeze(new Style()
                .Background(RichTextTokens.Background)
                .BorderColor(FluentStrokes.TextControlElevationBorder)
                .BorderWidth(1)
                .CornerRadius(FluentMetrics.ControlCornerRadius)
                .Focused(static s => s.BorderColor(FluentStrokes.TextControlElevationBorderFocused).BorderWidth(new Insets(1, 1, 1, 2)))))
            .Padding(RichTextTokens.TextPadding)
            .Clip()
            .Focusable();
    }

    /// <summary>The editor box with its formatting toolbar above it.</summary>
    /// <param name="document">The document; a new empty one when null.</param>
    /// <param name="editor">The box, to size or name it.</param>
    public static ColumnLayout RichTextEditor(RichTextDocument? document, out RichTextNode editor)
    {
        editor = RichEditBox(document);
        return UI.Column(Toolbar(editor), editor).Gap(4);
    }

    /// <summary>The editor box with its formatting toolbar above it.</summary>
    /// <param name="document">The document; a new empty one when null.</param>
    public static ColumnLayout RichTextEditor(RichTextDocument? document = null) => RichTextEditor(document, out _);

    /// <summary>
    /// A row, wrapping when it is narrow, of Fluent buttons for an editor: bold, italic, underline and strikethrough; bulleted and numbered lists and
    /// indentation; alignment; a link; undo and redo. Each shows the selection's state (a mixed selection shows none),
    /// and the editor keeps the focus when a button acts.
    /// </summary>
    /// <param name="editor">The editor the buttons format.</param>
    public static WrapLayout Toolbar(RichTextNode editor)
    {
        ArgumentNullException.ThrowIfNull(editor);
        return UI.Wrap(
                CharacterToggle(editor, FluentIcons.TextBold16Regular, static () => RichTextStrings.Current.Bold, CharacterProperties.Bold),
                CharacterToggle(editor, FluentIcons.TextItalic16Regular, static () => RichTextStrings.Current.Italic, CharacterProperties.Italic),
                CharacterToggle(editor, FluentIcons.TextUnderline16Regular, static () => RichTextStrings.Current.Underline, CharacterProperties.Underline),
                CharacterToggle(editor, FluentIcons.TextStrikethrough16Regular, static () => RichTextStrings.Current.Strikethrough, CharacterProperties.Strikethrough),
                Divider(),
                Toggle(editor, FluentIcons.TextBulletListLtr16Regular, static () => RichTextStrings.Current.BulletedList,
                    () => editor.SelectionParagraphFormat.Format.List == ListKind.Bullet && Unmixed(editor, ParagraphProperties.List),
                    _ => editor.ToggleList(ListKind.Bullet)),
                Toggle(editor, FluentIcons.TextNumberListLtr16Regular, static () => RichTextStrings.Current.NumberedList,
                    () => editor.SelectionParagraphFormat.Format.List == ListKind.Numbered && Unmixed(editor, ParagraphProperties.List),
                    _ => editor.ToggleList(ListKind.Numbered)),
                Command(editor, FluentIcons.TextIndentDecrease16Regular, static () => RichTextStrings.Current.DecreaseIndent, () => editor.Indent(outdent: true)),
                Command(editor, FluentIcons.TextIndentIncrease16Regular, static () => RichTextStrings.Current.IncreaseIndent, () => editor.Indent()),
                Divider(),
                AlignButton(editor, FluentIcons.TextAlignLeft16Regular, static () => RichTextStrings.Current.AlignStart, ParagraphAlignment.Start),
                AlignButton(editor, FluentIcons.TextAlignCenter16Regular, static () => RichTextStrings.Current.AlignCenter, ParagraphAlignment.Center),
                AlignButton(editor, FluentIcons.TextAlignRight16Regular, static () => RichTextStrings.Current.AlignEnd, ParagraphAlignment.End),
                Divider(),
                LinkButton(editor),
                Divider(),
                Command(editor, FluentIcons.ArrowUndo16Regular, static () => RichTextStrings.Current.Undo, () => editor.Undo()),
                Command(editor, FluentIcons.ArrowRedo16Regular, static () => RichTextStrings.Current.Redo, () => editor.Redo()))
            .Gap(2, 2)
            .AccessibleName(static () => RichTextStrings.Current.Toolbar);
    }

    /// <summary>Makes the text read-only: it can be read, selected and copied, not changed.</summary>
    public static RichTextNode ReadOnly(this RichTextNode editor, bool readOnly = true)
    {
        ArgumentNullException.ThrowIfNull(editor);
        editor.IsReadOnly = readOnly;
        return editor;
    }

    /// <summary>Makes the text read-only while a function says so, following it.</summary>
    public static RichTextNode ReadOnly(this RichTextNode editor, Func<bool> readOnly)
    {
        ArgumentNullException.ThrowIfNull(editor);
        ArgumentNullException.ThrowIfNull(readOnly);
        Binding<bool>.Start(editor, readOnly, static (node, value) => ((RichTextNode)node).IsReadOnly = value);
        return editor;
    }

    private static Style Freeze(Style style)
    {
        style.Freeze();
        return style;
    }

    private static bool Unmixed(RichTextNode editor, ParagraphProperties property) =>
        (editor.SelectionParagraphFormat.Mixed & property) == 0;

    // Ours: within the buttons, as an AppBarSeparator is within its bar. A line of a wrap gives it no height to fill.
    private static Node Divider() => FluentUI.Separator(Orientation.Vertical).Height(20).AlignSelf(Align.Center);

    // A button acts on the editor and the editor keeps the keyboard, so that what is typed next has the format.
    private static void Act(RichTextNode editor, Action action)
    {
        action();
        editor.Focus(FocusOrigin.Program, preventScroll: true);
    }

    private static StackLayout Toggle(RichTextNode editor, VectorPath icon, Func<string> name, Func<bool> isChecked, Action<bool> set) =>
        FluentUI.ToggleIconButton(icon, name, isChecked, value => Act(editor, () => set(value)))
            .Style(() => isChecked() ? ToggleButtonStyles.Checked : ButtonStyles.Subtle);

    private static StackLayout Command(RichTextNode editor, VectorPath icon, Func<string> name, Action action) =>
        FluentUI.SubtleIconButton(icon, name, () => Act(editor, action));

    private static StackLayout CharacterToggle(RichTextNode editor, VectorPath icon, Func<string> name, CharacterProperties property) =>
        Toggle(editor, icon, name,
            () => editor.SelectionFormat.Get(property) == FormatEffect.On,
            value => editor.ApplyCharacterFormat(property, value ? FormatEffect.On : FormatEffect.Off));

    // Start and end are edges: the left and right icons trade places where the editor lays out right to left.
    private static StackLayout AlignButton(RichTextNode editor, VectorPath icon, Func<string> name, ParagraphAlignment alignment)
    {
        StackLayout button = Toggle(editor, icon, name,
            () => editor.SelectionParagraphFormat.Format.Alignment == alignment && Unmixed(editor, ParagraphProperties.Alignment),
            _ => editor.SetAlignment(alignment));
        if (alignment == ParagraphAlignment.Center)
            return button;
        VectorPath left = FluentIcons.TextAlignLeft16Regular, right = FluentIcons.TextAlignRight16Regular;
        bool start = alignment == ParagraphAlignment.Start;
        IconNode image = (IconNode)button.Children[0];
        Binding<VectorPath>.Start(image, () => start != editor.IsRightToLeftLayout ? left : right,
            static (node, value) => ((IconNode)node).IconPath = value);
        return button;
    }

    private static StackLayout LinkButton(RichTextNode editor)
    {
        StackLayout button = Toggle(editor, FluentIcons.Link16Regular, static () => RichTextStrings.Current.Link,
            () => editor.SelectionFormat.Link is not null, _ => { });
        var address = new Signal<string>("");
        return button.Flyout(() =>
        {
            address.Value = editor.SelectionFormat.Link ?? "";
            return UI.Column(
                UI.TextField(() => address.Value, value => address.Value = value).AccessibleName(static () => RichTextStrings.Current.LinkAddress).Width(260),
                UI.Row(
                    FluentUI.Button(static () => RichTextStrings.Current.ApplyLink, () => CloseLinkFlyout(editor, button, address.Peek())),
                    FluentUI.SubtleButton(static () => RichTextStrings.Current.RemoveLink, () => CloseLinkFlyout(editor, button, null))).Gap(8)).Gap(8).Padding(12);
        }, FlyoutPlacement.BottomStart);
    }

    private static void CloseLinkFlyout(RichTextNode editor, Node button, string? url)
    {
        FlyoutBehaviour.Of(button)?.Close();
        Act(editor, () => editor.SetLink(string.IsNullOrWhiteSpace(url) ? null : url.Trim()));
    }
}
