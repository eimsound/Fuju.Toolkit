using Fuju.Accessibility;
using Fuju.Graphics;
using Fuju.Testing;
using Fuju.Theming;
using static Fuju.Editor.EditorUI;

namespace Fuju.Editor.Tests;

[TestClass]
[DoNotParallelize]
public sealed class DiagnosticTests
{
    private static readonly Key s_next = Key.FromNamed(NamedKey.F8);

    [TestMethod]
    public void OnlyTheCheckedVersionAcceptsResultsAndClears()
    {
        var document = new CodeDocument("字🙂");
        int old = document.Version;
        document.TrySetDiagnostics(old, [new(1, 3, TextAnnotationKind.Error, "Old")]);
        document.Insert(0, "a");
        Assert.IsTrue(document.Diagnostics.IsEmpty);
        TextAnnotation[] items = [new(2, 4, TextAnnotationKind.Warning, "Current")];
        Assert.IsTrue(document.TrySetDiagnostics(document.Version, items));
        items[0] = new(0, 1, TextAnnotationKind.Error, "Late");
        Assert.IsFalse(document.TrySetDiagnostics(old, items));
        Assert.IsFalse(document.TrySetDiagnostics(old, []));
        Assert.Throws<ArgumentException>(() => document.TrySetDiagnostics(document.Version, [new(2, 3, TextAnnotationKind.Error, "Half")]));
        Assert.AreEqual("Current", document.Diagnostics[0].Note);
        document.Undo();
        Assert.IsTrue(document.Diagnostics.IsEmpty);
        Assert.IsFalse(document.TrySetDiagnostics(old, items), "Undo restores the text with a new version.");
    }

    [TestMethod]
    public void NavigationVisitsOverlapsAndTheFinalEmptyLineInDocumentOrder()
    {
        var document = new CodeDocument("中\t🙂\r\n词\r\n");
        CodeEditorNode editor = CodeEditor(document).ReadOnly().AccessibleName("Draft");
        using var ui = UITest.Mount(() => editor);
        ui.Focus(editor);
        document.TrySetDiagnostics(document.Version,
        [
            new(7, 7, TextAnnotationKind.Error, "Missing ending"),
            new(2, 6, TextAnnotationKind.Warning, "Across lines"),
            new(2, 4, TextAnnotationKind.Information, "Emoji"),
        ]);
        ui.Expect(editor).HasAnnotation(TextAnnotationKind.Warning, "🙂\n词", "Across lines")
            .HasAnnotation(TextAnnotationKind.Information, "🙂", "Emoji");
        ui.Press(s_next);
        Assert.AreEqual(new EditorSelection(4, 2), editor.Selection);
        ui.PressShortcut('c');
        Assert.AreEqual("🙂", ui.Platform.TestClipboard.Text);
        ui.Press(s_next);
        Assert.AreEqual(new EditorSelection(6, 2), editor.Selection);
        ui.Press(s_next);
        Assert.AreEqual(EditorSelection.At(document.Length), editor.Selection);
        string message = $"{ControlStrings.Current.AnnotationError} — Missing ending";
        ui.ExpectText(message).IsVisible();
        Assert.AreEqual(message, ui.Announcements[^1].Message);
        Assert.AreEqual(message, ui.AccessibleElementOf(editor)!.Description);
        ui.Audit();
        ui.Press(s_next);
        Assert.AreEqual(new EditorSelection(4, 2), editor.Selection);
        ui.Press(s_next, KeyModifiers.Shift);
        Assert.AreEqual(EditorSelection.At(document.Length), editor.Selection);
        ui.Press(Key.Escape);
        ui.ExpectText(message).IsAbsent();
        Assert.IsTrue(editor.GoToDiagnostic(1));
        document.TrySetDiagnostics(document.Version, []);
        ui.Expect(editor).HasNoAnnotation(TextAnnotationKind.Warning);
        Assert.IsFalse(editor.GoToNextDiagnostic());
        Assert.AreEqual(0, ui.Scene.Underlines.Length);
    }

    [TestMethod]
    public void ViewsShareDiagnosticsUntilOneSwitchesToAnotherDocumentOfTheSameVersion()
    {
        var document = new CodeDocument("abc");
        var other = new CodeDocument("def");
        CodeEditorNode first = CodeEditor(document).AccessibleName("First").Height(120);
        CodeEditorNode second = CodeEditor(document).AccessibleName("Second").Height(120);
        var mac = new TestOptions { PrimaryModifier = KeyModifiers.Meta, InterpretsKeys = true };
        using var ui = UITest.Mount(() => UI.Column(first, second), mac);
        ui.Focus(first);
        document.TrySetDiagnostics(document.Version, [new(0, 3, TextAnnotationKind.Error, "Issue")]);
        ui.Press(s_next);
        ui.PressShortcut('c');
        Assert.AreEqual("abc", ui.Platform.TestClipboard.Text);
        ui.Expect(second).HasAnnotation(TextAnnotationKind.Error, "abc", "Issue");
        Assert.AreEqual(EditorSelection.At(0), second.Selection);

        other.TrySetDiagnostics(other.Version, [new(0, 3, TextAnnotationKind.Warning, "New file")]);
        first.Document = other;
        document.TrySetDiagnostics(document.Version, [new(1, 2, TextAnnotationKind.Information, "Old file")]);
        ui.Expect(first).HasNoAnnotation(TextAnnotationKind.Information).HasAnnotation(TextAnnotationKind.Warning, "def");
        ui.Expect(second).HasAnnotation(TextAnnotationKind.Information, "b");
        document.Text = "reset";
        ui.Expect(second).HasNoAnnotation(TextAnnotationKind.Information);
        ui.Audit();
    }

    [TestMethod]
    public void MarksFollowTabStopsLineBreaksAndTheMirroredGutter()
    {
        var document = new CodeDocument("字\t🙂\n\n");
        CodeEditorNode editor = CodeEditor(document).AccessibleName("Draft");
        using var ui = UITest.Mount(() => editor);
        document.TrySetDiagnostics(document.Version,
        [
            new(1, 2, TextAnnotationKind.Warning, "Tab"),
            new(4, 6, TextAnnotationKind.Information, "Breaks"),
            new(6, 6, TextAnnotationKind.Error, "End"),
        ]);
        ui.Direction = LayoutDirection.RightToLeft;
        foreach (ThemeMode mode in new[] { ThemeMode.Light, ThemeMode.Dark, ThemeMode.HighContrast })
        {
            ui.SetThemeMode(mode);
            ui.RunAnimations();
            ui.RunUntilIdle();
            ReadOnlySpan<Underline> marks = ui.Scene.Underlines;
            Assert.AreEqual(4, marks.Length);
            float left = editor.ScrollView.BoundsInWindow.X + CodeEditorNode.TextPadding;
            editor.RowAndX(1, out float tabStart);
            Assert.AreEqual(left + tabStart, marks[0].Bounds.X, 0.5f);
            Assert.AreEqual(left + (4 * editor.Text.SpaceAdvance), marks[0].Bounds.Right, 0.5f);
            Assert.AreEqual(left, marks[2].Bounds.X, 0.5f);
            Assert.AreEqual(left, marks[3].Bounds.X, 0.5f);
            Assert.AreEqual(editor.LineHeight, marks[3].Bounds.Y - marks[2].Bounds.Y, 0.5f);
            Assert.IsTrue(marks[3].Wavy != 0);
            Assert.AreEqual(editor.WindowHost!.Theme.Get(EditorTokens.Error), marks[3].Color);
            Rect gutter = ui.Find<GutterNode>().BoundsInWindow;
            int strokes = 0;
            foreach (Quad quad in ui.Scene.Quads)
                if (quad.Bounds.X > gutter.Right - CodeEditorNode.GutterPadding && quad.Bounds.Right <= gutter.Right)
                    strokes++;
            Assert.AreEqual(6, strokes, "Two strokes for the warning, one for information on the blank line and three for the error.");
        }
    }

    [TestMethod]
    public void AJumpRevealsAWrappedLineAndCompositionKeepsItsKeys()
    {
        var document = new CodeDocument(new string('\n', 1000) + new string('x', 100));
        CodeEditorNode editor = CodeEditor(document).WordWrap().AccessibleName("Draft");
        using var ui = UITest.Mount(() => editor, new Size(220, 160));
        ui.Focus(editor);
        document.TrySetDiagnostics(document.Version, [new(1000, 1100, TextAnnotationKind.Error, "Long line")]);
        ui.Window.CompositionStart();
        ui.Press(s_next);
        Assert.AreEqual(EditorSelection.At(0), editor.Selection);
        ui.Window.CompositionUpdate("汉", 1, 0);
        Assert.IsTrue(document.Diagnostics.IsEmpty);
        ui.Window.CompositionEnd();
        document.TrySetDiagnostics(document.Version, [new(1000, 1100, TextAnnotationKind.Error, "Long line")]);
        ui.Press(s_next);
        float y = editor.RowTop(editor.RowAndX(1000, out _)) - editor.ScrollView.ScrollOffset.Y;
        Assert.IsTrue(y >= 0 && y + editor.LineHeight <= editor.ScrollView.ViewportSize.Height, $"Row at {y}");
        editor.ScrollView.ScrollTo(0, editor.ScrollView.MaxScrollOffset.Y);
        ui.RunUntilIdle();
        Assert.IsGreaterThan(1, ui.Scene.Underlines.Length, "Scrolling reaches the wrapped rows below the target.");
        editor.Document = new CodeDocument("other");
        document.TrySetDiagnostics(document.Version, [new(0, 1, TextAnnotationKind.Warning, "Other file")]);
        ui.RunUntilIdle();
        Assert.AreEqual(0, ui.Scene.Underlines.Length);
        Assert.IsFalse(editor.GoToNextDiagnostic());
    }
}
