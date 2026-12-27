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
    public void ResultsFollowEditsSinceTheirVersionAndEachSourceReplacesItsOwn()
    {
        var document = new CodeDocument("字🙂 end");
        int old = document.Version;
        Assert.Throws<ArgumentException>(() => document.TrySetDiagnostics("lint", old, [new(2, 3, TextAnnotationKind.Error, "Half")]));
        Assert.IsTrue(document.TrySetDiagnostics("lint", old, [new(1, 3, TextAnnotationKind.Warning, "Emoji")]));
        document.Insert(0, "a");
        CollectionAssert.AreEqual(new TextAnnotation[] { new(2, 4, TextAnnotationKind.Warning, "Emoji") }, document.Diagnostics.ToArray());

        // Checked before the insert: placed where the text now is, beside the other source's.
        Assert.IsTrue(document.TrySetDiagnostics("compiler", old,
        [
            new(0, 1, TextAnnotationKind.Error, "Late"),
            new(4, 7, TextAnnotationKind.Information, "Word"),
            new(7, 7, TextAnnotationKind.Error, "End"),
        ]));
        Assert.IsTrue(document.TrySetDiagnostics("lint", document.Version, [new(2, 4, TextAnnotationKind.Warning, "Emoji")]));
        Assert.IsFalse(document.TrySetDiagnostics("lint", old, []), "A source's older batch never replaces a newer one.");
        CollectionAssert.AreEqual(new TextAnnotation[]
        {
            new(1, 2, TextAnnotationKind.Error, "Late"),
            new(2, 4, TextAnnotationKind.Warning, "Emoji"),
            new(5, 8, TextAnnotationKind.Information, "Word"),
            new(8, 8, TextAnnotationKind.Error, "End"),
        }, document.Diagnostics.ToArray());

        // Removing a range's text removes it. Typing at a range's edges does not grow it.
        document.Replace(2, 4, "");
        document.Insert(3, "X");
        document.Insert(7, "Y");
        Assert.AreEqual("a字 XendY", document.Text);
        CollectionAssert.AreEqual(new TextAnnotation[]
        {
            new(1, 2, TextAnnotationKind.Error, "Late"),
            new(4, 7, TextAnnotationKind.Information, "Word"),
            new(7, 7, TextAnnotationKind.Error, "End"),
        }, document.Diagnostics.ToArray());

        int before = document.Version;
        for (int i = 0; i < 256; i++)
            document.Insert(0, " ");
        Assert.IsTrue(document.TrySetDiagnostics("slow", before, [new(1, 2, TextAnnotationKind.Warning, "Far")]));
        CollectionAssert.Contains(document.Diagnostics.ToArray(), new TextAnnotation(257, 258, TextAnnotationKind.Warning, "Far"));
        document.Insert(0, " ");
        Assert.IsFalse(document.TrySetDiagnostics("slower", before, []), "Too many edits since to follow them.");

        before = document.Version;
        document.Text = "new";
        Assert.IsTrue(document.Diagnostics.IsEmpty);
        Assert.IsFalse(document.TrySetDiagnostics("slow", before, []), "The text was replaced since.");
    }

    [TestMethod]
    public void AnEmptyBatchKeepsOlderDiagnosticsFromReturning()
    {
        var document = new CodeDocument("abc");
        int old = document.Version;
        var issue = new TextAnnotation(0, 1, TextAnnotationKind.Warning, "Issue");
        Assert.IsTrue(document.TrySetDiagnostics("lint", old, [issue]));
        document.Insert(3, "d");
        Assert.IsTrue(document.TrySetDiagnostics("lint", document.Version, []));
        Assert.IsTrue(document.Diagnostics.IsEmpty);
        Assert.IsFalse(document.TrySetDiagnostics("lint", old, [issue]));

        old = document.Version;
        document.Insert(4, "e");
        int changes = 0;
        document.DiagnosticsChanged += () => changes++;
        Assert.IsTrue(document.TrySetDiagnostics("lint", document.Version, []));
        Assert.IsFalse(document.TrySetDiagnostics("lint", old, [issue]));
        Assert.AreEqual(0, changes);
    }

    [TestMethod]
    public void DeletingTheLastDiagnosticKeepsTheSourceVersion()
    {
        var document = new CodeDocument("abc");
        int old = document.Version;
        document.Insert(3, "d");
        int checkedVersion = document.Version;
        Assert.IsTrue(document.TrySetDiagnostics("lint", checkedVersion, [new(3, 4, TextAnnotationKind.Error, "Extra")]));
        document.Replace(3, 4, "");
        Assert.IsTrue(document.Diagnostics.IsEmpty);

        var issue = new TextAnnotation(0, 1, TextAnnotationKind.Warning, "Issue");
        Assert.IsFalse(document.TrySetDiagnostics("lint", old, [issue]));
        Assert.IsTrue(document.TrySetDiagnostics("lint", checkedVersion, [issue]));
        Assert.AreEqual(issue, document.Diagnostics[0]);
    }

    [TestMethod]
    public void NavigationAndMountDismissADiagnosticRemovedWhileUnmounted()
    {
        var document = new CodeDocument("abc");
        var first = new TextAnnotation(0, 1, TextAnnotationKind.Warning, "First");
        document.TrySetDiagnostics("check", document.Version,
            [first, new(1, 2, TextAnnotationKind.Warning, "Middle"), new(2, 3, TextAnnotationKind.Error, "Last")]);
        CodeEditorNode forward = CodeEditor(document);
        CodeEditorNode backward = CodeEditor(document);
        CodeEditorNode mounted = CodeEditor(document).AccessibleName("Draft");
        Assert.IsTrue(forward.GoToDiagnostic(2));
        Assert.IsTrue(backward.GoToDiagnostic(2));
        Assert.IsTrue(mounted.GoToDiagnostic(2));
        document.TrySetDiagnostics("check", document.Version, [first]);

        Assert.IsTrue(forward.GoToNextDiagnostic());
        Assert.IsTrue(backward.GoToNextDiagnostic(backwards: true));
        Assert.AreEqual(new EditorSelection(1, 0), forward.Selection);
        Assert.AreEqual(new EditorSelection(1, 0), backward.Selection);

        using var ui = UITest.Mount(() => mounted);
        ui.ExpectText($"{ControlStrings.Current.AnnotationError} — Last").IsAbsent();
        Assert.IsTrue(mounted.GoToNextDiagnostic());
        ui.ExpectText($"{ControlStrings.Current.AnnotationWarning} — First").IsVisible();
    }

    [TestMethod]
    public void NavigationVisitsEachIdenticalDiagnosticInBothDirections()
    {
        var document = new CodeDocument("abc");
        CodeEditorNode editor = CodeEditor(document).AccessibleName("Draft");
        using var ui = UITest.Mount(() => editor);
        ui.Focus(editor);
        var issue = new TextAnnotation(1, 2, TextAnnotationKind.Warning, "Issue");
        document.TrySetDiagnostics("lint", document.Version, [issue]);
        document.TrySetDiagnostics("compiler", document.Version, [issue, new(2, 3, TextAnnotationKind.Error, "Last")]);
        Assert.AreEqual(3, document.Diagnostics.Length);

        ui.Press(s_next);
        Assert.AreEqual(new EditorSelection(2, 1), editor.Selection);
        ui.Press(s_next);
        Assert.AreEqual(new EditorSelection(2, 1), editor.Selection);
        ui.Press(s_next);
        Assert.AreEqual(new EditorSelection(3, 2), editor.Selection);
        ui.Press(s_next, KeyModifiers.Shift);
        Assert.AreEqual(new EditorSelection(2, 1), editor.Selection);
        ui.Press(s_next, KeyModifiers.Shift);
        Assert.AreEqual(new EditorSelection(2, 1), editor.Selection);
        ui.Press(s_next, KeyModifiers.Shift);
        Assert.AreEqual(new EditorSelection(3, 2), editor.Selection);

        Assert.IsTrue(editor.GoToDiagnostic(1));
        document.TrySetDiagnostics("spelling", document.Version, [new(0, 1, TextAnnotationKind.Information, "First")]);
        Assert.IsTrue(editor.GoToNextDiagnostic());
        Assert.AreEqual(new EditorSelection(3, 2), editor.Selection);

        Assert.IsTrue(editor.GoToDiagnostic(2));
        document.TrySetDiagnostics("lint", document.Version, []);
        ui.ExpectText($"{ControlStrings.Current.AnnotationWarning} — Issue").IsVisible();
        Assert.IsTrue(editor.GoToNextDiagnostic());
        Assert.AreEqual(new EditorSelection(3, 2), editor.Selection);

        Assert.IsTrue(editor.GoToDiagnostic(1));
        document.Replace(1, 2, "");
        ui.ExpectText($"{ControlStrings.Current.AnnotationWarning} — Issue").IsAbsent();
        Assert.IsTrue(editor.GoToNextDiagnostic());
        Assert.AreEqual(new EditorSelection(2, 1), editor.Selection);
    }

    [TestMethod]
    public void NavigationVisitsOverlapsAndTheFinalEmptyLineInDocumentOrder()
    {
        var document = new CodeDocument("中\t🙂\r\n词\r\n");
        CodeEditorNode editor = CodeEditor(document).ReadOnly().AccessibleName("Draft");
        using var ui = UITest.Mount(() => editor);
        ui.Focus(editor);
        document.TrySetDiagnostics("check", document.Version,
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
        string across = $"{ControlStrings.Current.AnnotationWarning} — Across lines";
        document.TrySetDiagnostics("spelling", document.Version, [new(0, 1, TextAnnotationKind.Information, "Spelling")]);
        ui.ExpectText(across).IsVisible();
        document.TrySetDiagnostics("spelling", document.Version, []);
        document.TrySetDiagnostics("check", document.Version, []);
        ui.ExpectText(across).IsAbsent();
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
        document.TrySetDiagnostics("check", document.Version, [new(0, 3, TextAnnotationKind.Error, "Issue")]);
        ui.Press(s_next);
        ui.PressShortcut('c');
        Assert.AreEqual("abc", ui.Platform.TestClipboard.Text);
        ui.Expect(second).HasAnnotation(TextAnnotationKind.Error, "abc", "Issue");
        Assert.AreEqual(EditorSelection.At(0), second.Selection);

        other.TrySetDiagnostics("check", other.Version, [new(0, 3, TextAnnotationKind.Warning, "New file")]);
        first.Document = other;
        document.TrySetDiagnostics("check", document.Version, [new(1, 2, TextAnnotationKind.Information, "Old file")]);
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
        document.TrySetDiagnostics("check", document.Version,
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
        document.TrySetDiagnostics("check", document.Version, [new(1000, 1100, TextAnnotationKind.Error, "Long line")]);
        ui.Window.CompositionStart();
        ui.Press(s_next);
        Assert.AreEqual(EditorSelection.At(0), editor.Selection);
        ui.Window.CompositionUpdate("汉", 1, 0);
        Assert.AreEqual(1001, document.Diagnostics[0].Start, "Composed text moves the marks like other edits.");
        ui.Window.CompositionEnd();
        document.TrySetDiagnostics("check", document.Version, [new(1000, 1100, TextAnnotationKind.Error, "Long line")]);
        ui.Press(s_next);
        float y = editor.RowTop(editor.RowAndX(1000, out _)) - editor.ScrollView.ScrollOffset.Y;
        Assert.IsTrue(y >= 0 && y + editor.LineHeight <= editor.ScrollView.ViewportSize.Height, $"Row at {y}");
        editor.ScrollView.ScrollTo(0, editor.ScrollView.MaxScrollOffset.Y);
        ui.RunUntilIdle();
        Assert.IsGreaterThan(1, ui.Scene.Underlines.Length, "Scrolling reaches the wrapped rows below the target.");
        editor.Document = new CodeDocument("other");
        document.TrySetDiagnostics("check", document.Version, [new(0, 1, TextAnnotationKind.Warning, "Other file")]);
        ui.RunUntilIdle();
        Assert.AreEqual(0, ui.Scene.Underlines.Length);
        Assert.IsFalse(editor.GoToNextDiagnostic());
    }
}
