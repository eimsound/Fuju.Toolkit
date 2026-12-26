using Fuju;
using Fuju.Accessibility;
using Fuju.Editor;
using Fuju.Fluent;
using static Fuju.UI;

namespace Gallery;

/// <summary>Diagnostics supplied by the application, independent of syntax highlighting.</summary>
internal sealed class EditorDiagnosticsDemo : Component
{
    private const string Source = "Draft check";
    private readonly CodeDocument _document = new("标题\t草稿 📝\n\nStart here.\nFinish later…\n");

    protected override Node Build()
    {
        CodeEditorNode editor = EditorUI.CodeEditor(_document).AccessibleName("Draft").TestId("draft").Height(200);
        Check();
        return Column(
            Text("Diagnostics").TextStyle(FluentTextStyles.Subtitle),
            Text("Press F8 or Shift+F8 to read each message. The marks move with your edits until you check the draft again.").Wrap(),
            UI.Wrap(
                Button("Check draft", Check),
                Button("Previous", () => Jump(backwards: true)).Enabled(() => !_document.Diagnostics.IsEmpty),
                Button("Next", () => Jump(backwards: false)).Enabled(() => !_document.Diagnostics.IsEmpty),
                Button("Clear", () => _document.TrySetDiagnostics(Source, _document.Version, [])).Enabled(() => !_document.Diagnostics.IsEmpty)
            ).Gap(8, 8),
            editor
        ).Gap(8);

        void Jump(bool backwards)
        {
            if (editor.GoToNextDiagnostic(backwards))
                editor.Focus();
        }
    }

    private void Check()
    {
        int version = _document.Version;
        string draft = _document.Text;
        List<TextAnnotation> items = [];
        int tab = draft.IndexOf('\t');
        if (tab >= 0)
            items.Add(new(tab, tab + 1, TextAnnotationKind.Warning, "Use a space between words."));
        int note = draft.IndexOf("📝", StringComparison.Ordinal);
        if (note >= 0)
            items.Add(new(note, note + 2, TextAnnotationKind.Information, "This symbol marks a draft."));
        if (!draft.AsSpan().TrimEnd().EndsWith("."))
            items.Add(new(draft.Length, draft.Length, TextAnnotationKind.Error, "End the draft with a full stop."));
        _document.TrySetDiagnostics(Source, version, items.ToArray());
    }
}
