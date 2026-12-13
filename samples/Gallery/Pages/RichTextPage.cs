using Fuju;
using Fuju.Fluent;
using Fuju.RichText;
using Fuju.Theming;
using static Fuju.UI;

namespace Gallery;

/// <summary>
/// The page of <c>Fuju.RichText</c>: an editor with its toolbar over a formatted sample, the same document as Markdown
/// and as HTML as it is edited, a read-only editor and one in right-to-left layout.
/// </summary>
public static class RichTextPage
{
    /// <summary>Builds the page.</summary>
    public static Node Content() => new RichTextDemo();
}

internal sealed partial class RichTextDemo : Component
{
    private readonly RichTextDocument _document = Sample();

    [State] public partial bool ReadOnly { get; set; }
    [State] public partial bool AsHtml { get; set; }
    [State] public partial string Link { get; set; } = "";

    private static RichTextDocument Sample()
    {
        CharacterFormat plain = CharacterFormat.Default;
        var b = new RichTextBuilder(ParagraphFormat.Default with { HeadingLevel = 1 });
        b.AppendText("Rich text", plain);
        b.AppendParagraph(ParagraphFormat.Default);
        b.AppendText("Select text and use the toolbar or ", plain);
        b.AppendText("Ctrl+B", plain with { Bold = true });
        b.AppendText(", ", plain);
        b.AppendText("Ctrl+I", plain with { Italic = true });
        b.AppendText(" and ", plain);
        b.AppendText("Ctrl+U", plain with { Underline = true });
        b.AppendText(". Text can be ", plain);
        b.AppendText("struck through", plain with { Strikethrough = true });
        b.AppendText(" or ", plain);
        b.AppendText("linked", plain with { Link = "https://github.com/eimsound/Fuju" });
        b.AppendText(" (Ctrl+click follows a link).", plain);
        b.AppendParagraph(ParagraphFormat.Default with { List = ListKind.Bullet });
        b.AppendText("Lists, with levels", plain);
        b.AppendParagraph(ParagraphFormat.Default with { List = ListKind.Bullet, ListLevel = 1 });
        b.AppendText("a nested item", plain);
        b.AppendParagraph(ParagraphFormat.Default with { List = ListKind.Numbered });
        b.AppendText("and numbered ones", plain);
        b.AppendParagraph(ParagraphFormat.Default with { Alignment = ParagraphAlignment.Center, SpaceBefore = 8 });
        b.AppendText("Centred, with space before", plain);
        return new RichTextDocument(b.ToFragment());
    }

    protected override Node Build()
    {
        ColumnLayout editor = RichTextUI.RichTextEditor(_document, out RichTextNode box);
        box.AccessibleName("Document").TestId("richtext").ReadOnly(() => ReadOnly).Height(260);
        box.LinkInvoked += url => Link = url;
        return Column(
            Text("Rich text").TextStyle(FluentTextStyles.Title),
            Text("A rich text editor as WinUI's RichEditBox: paragraphs with alignment, lists and spacing; bold, italic, underline, strikethrough and links; undo and redo; plain text, Markdown and HTML in and out.")
                .Wrap()
                .TextStyle(FluentTextStyles.Body),
            UI.Wrap(
                ToggleSwitch("Read-only", () => ReadOnly, v => ReadOnly = v),
                ToggleSwitch("Show HTML (Markdown otherwise)", () => AsHtml, v => AsHtml = v)).Gap(24, 12),
            editor,
            Text(() => Link.Length == 0 ? "" : "Followed: " + Link).TextStyle(FluentTextStyles.Caption),

            Text("The same document").TextStyle(FluentTextStyles.Subtitle),
            Text(() => AsHtml ? RichTextHtml.Write(_document) : RichTextMarkdown.Write(_document))
                .Wrap()
                .TextStyle(ThemeTextStyles.Code)
                .Selectable(),

            Text("Right to left").TextStyle(FluentTextStyles.Subtitle),
            RichTextUI.RichEditBox(new RichTextDocument("שלום עולם, hello"))
                .AccessibleName("Right to left")
                .Direction(LayoutDirection.RightToLeft)
                .Height(80)
        ).Gap(12).Padding(24);
    }
}
