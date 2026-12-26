using System.Text;
using Fuju.Accessibility;
using Fuju.Graphics;
using Fuju.Platform;
using Fuju.Testing;
using Fuju.Theming;
using static Fuju.Editor.EditorUI;

namespace Fuju.Editor.Tests;

/// <summary>
/// The editor in a window. The test text system gives every character half the font size (7 px at 14 px) on 20 px
/// lines; the text starts 47 px from the window's left (frame, gutter of two digits, padding) and 5 px from its top.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class EditorTests
{
    private const float Left = 47, Top = 5, Advance = 7, LineHeight = 20;

    private static Point At(int line, int column) => new(Left + (column * Advance) + 1, Top + (line * LineHeight) + (LineHeight / 2));

    private static void Run(CodeDocument document, Action<UITest, CodeEditorNode> script, Func<CodeEditorNode, CodeEditorNode>? setup = null,
        TestOptions? options = null)
    {
        CodeEditorNode? editor = null;
        TestApp.Run(() =>
        {
            editor = CodeEditor(document);
            return setup is null ? editor : setup(editor);
        }, ui =>
        {
            ui.Focus(editor!);
            script(ui, editor!);
        }, options: options);
    }

    [TestMethod]
    public void TypingEnterAndBackspaceEditTheText()
    {
        var document = new CodeDocument();
        Run(document, (ui, editor) =>
        {
            ui.Type("class A {");
            Assert.AreEqual("class A {}", document.Text);
            ui.Press(Key.Enter);
            Assert.AreEqual("class A {\n    \n}", document.Text);
            ui.Type("int x;");
            ui.Press(Key.Backspace);
            Assert.AreEqual("class A {\n    int x\n}", document.Text);
            Assert.AreEqual(EditorSelection.At(19), editor.Selection);
            ui.PressShortcut(Key.FromCodePoint('z'));
            Assert.AreEqual("class A {\n    int x;\n}", document.Text);
        }, e => e.Language(SyntaxLanguage.CSharp));
    }

    [TestMethod]
    public void ThePlatformsCommandsMoveAndSelect()
    {
        var document = new CodeDocument("first line\nsecond");
        Run(document, (ui, editor) =>
        {
            ui.Host.OnTextCommand(TextCommand.MoveDown, false);
            ui.Host.OnTextCommand(TextCommand.MoveLineEnd, true);
            Assert.AreEqual(new EditorSelection(11, 17), editor.Selection);
            ui.Host.OnTextCommand(TextCommand.MoveWordLeft, false);
            Assert.AreEqual(EditorSelection.At(11), editor.Selection);
            ui.Host.OnTextCommand(TextCommand.MoveDocumentEnd, true);
            ui.Host.OnTextCommand(TextCommand.DeleteBackward, false);
            Assert.AreEqual("first line\n", document.Text);
        });
    }

    [TestMethod]
    public void AnEditorMountedWithoutAnApplicationShapesWithItsWindowsTextSystem()
    {
        // No running application: the text system is the window's, so the lines and their numbers are drawn.
        CodeEditorNode editor = CodeEditor(new CodeDocument("one\ntwo\nthree")).AccessibleName("Code");
        using var ui = UITest.Mount(() => editor, new TestOptions { PaintsIntoSink = true });
        ui.RunUntilIdle();
        GutterNode gutter = ui.Find<GutterNode>();
        Assert.AreEqual(3, ui.Sink.TextOf(gutter).Count, "a run of digits for each line");
        Assert.AreEqual(Advance, editor.Text.SpaceAdvance, "a space's advance shaped by the window's text system");
    }

    [TestMethod]
    public void TheTextIsPaintedThroughTheLayoutARunForEachTokensColour()
    {
        CodeEditorNode editor = CodeEditor(new CodeDocument("var x = 1;")).Language(SyntaxLanguage.CSharp).AccessibleName("Code");
        using var ui = UITest.Mount(() => editor, new TestOptions { PaintsIntoSink = true });
        ui.RunUntilIdle();
        var runs = new List<string>();
        foreach (Node chunk in editor.Surface.Children)
        {
            if (ui.Sink.Holds(chunk))
                runs.AddRange(ui.Sink.TextOf(chunk));
        }

        Assert.AreEqual("var x = 1;", string.Concat(runs));
        CollectionAssert.Contains(runs, "var", string.Join(" | ", runs));
        CollectionAssert.Contains(runs, "1", string.Join(" | ", runs));
    }

    [TestMethod]
    public void TheCaretBlinksAtTheSystemsRateAndStaysSolidWhereTheUserTurnedBlinkingOff()
    {
        static int Toggles(int? halfPeriod)
        {
            int toggles = 0;
            Run(new CodeDocument("text"), (ui, editor) =>
            {
                bool on = editor.CaretVisible;
                for (int i = 0; i < 60; i++)
                {
                    ui.AdvanceTime(TimeSpan.FromMilliseconds(50));
                    if (editor.CaretVisible != on)
                    {
                        toggles++;
                        on = editor.CaretVisible;
                    }
                }
            }, options: new TestOptions { Appearance = new SystemAppearance { CaretBlinkMilliseconds = halfPeriod } });
            return toggles;
        }

        int system = Toggles(250), unset = Toggles(null), off = Toggles(0);
        Assert.IsTrue(system >= 10 && system <= 12, $"{system} toggles in 3 s at a 250 ms half period");
        Assert.IsTrue(unset >= 5 && unset <= 6, $"{unset} toggles in 3 s at WinUI's 500 ms");
        Assert.AreEqual(0, off, "a steady caret");
    }

    [TestMethod]
    public void ClosingTheFindBarGivesFocusBackWithoutScrollingThePage()
    {
        // The editor in a page, scrolled so that its top (and the bar there) is above the view.
        CodeEditorNode editor = CodeEditor(new CodeDocument("alpha\nbeta\ngamma")).AccessibleName("Code").Height(150);
        ScrollViewNode page = UI.ScrollView(UI.Column(UI.Column().Height(200), editor, UI.Column().Height(400)));
        using var ui = UITest.Mount(() => page, new Size(400, 300));
        ui.Focus(editor);
        ui.PressShortcut(Key.FromCodePoint('f'));
        Assert.IsFalse(editor.IsFocused, "the find field has focus");
        page.ScrollTo(0, 250);
        ui.RunUntilIdle();

        ui.Press(Key.Escape);
        ui.RunUntilIdle();
        Assert.IsTrue(editor.IsFocused);
        Assert.AreEqual(250f, page.ScrollOffset.Y, "the page stays where the user left it");
    }

    [TestMethod]
    public void WindowsKeysMoveSelectAndEdit()
    {
        // Windows' text box keys, which Linux shares: from the convention's table.
        var document = new CodeDocument("first line\nsecond");
        Run(document, (ui, editor) =>
        {
            ui.Press(Key.ArrowDown);
            ui.Press(Key.End, KeyModifiers.Shift);
            Assert.AreEqual(new EditorSelection(11, 17), editor.Selection);
            ui.Press(Key.Home);
            ui.Press(Key.ArrowUp);
            ui.Press(Key.ArrowRight, KeyModifiers.Control);
            Assert.AreEqual(EditorSelection.At(6), editor.Selection);
            ui.Press(Key.ArrowRight, KeyModifiers.Control | KeyModifiers.Shift);
            Assert.AreEqual(new EditorSelection(6, 10), editor.Selection);
            ui.Press(Key.End, KeyModifiers.Control);
            Assert.AreEqual(EditorSelection.At(17), editor.Selection);
            ui.Press(Key.Backspace, KeyModifiers.Control);
            Assert.AreEqual("first line\n", document.Text);
            ui.Press(Key.FromCodePoint('z'), KeyModifiers.Control);
            Assert.AreEqual("first line\nsecond", document.Text);
            ui.Press(Key.FromCodePoint('a'), KeyModifiers.Control);
            Assert.AreEqual(new EditorSelection(0, 17), editor.Selection);
        });
    }

    [TestMethod]
    public void AMacsKeysMoveAsTheSystemsKeyBindingsSay()
    {
        // A Mac's: the system's key bindings decide; Option+Right goes to a word's end, Command+Left to the line's start.
        var mac = new TestOptions { PrimaryModifier = KeyModifiers.Meta, InterpretsKeys = true };
        var document = new CodeDocument("first line\nsecond");
        Run(document, (ui, editor) =>
        {
            ui.Press(Key.ArrowRight, KeyModifiers.Alt);
            Assert.AreEqual(EditorSelection.At(5), editor.Selection);
            ui.Press(Key.ArrowRight, KeyModifiers.Meta | KeyModifiers.Shift);
            Assert.AreEqual(new EditorSelection(5, 10), editor.Selection);
            ui.Press(Key.ArrowDown, KeyModifiers.Meta);
            Assert.AreEqual(EditorSelection.At(17), editor.Selection);
            ui.Press(Key.ArrowLeft, KeyModifiers.Meta);
            Assert.AreEqual(EditorSelection.At(11), editor.Selection);
            ui.Press(Key.End, KeyModifiers.None);
            Assert.AreEqual(EditorSelection.At(11), editor.Selection, "End scrolls on a Mac; the caret stays");
            ui.Press(Key.ArrowRight, KeyModifiers.Meta);
            ui.Press(Key.Backspace, KeyModifiers.Alt);
            Assert.AreEqual("first line\n", document.Text);
            ui.Press(Key.FromCodePoint('z'), KeyModifiers.Meta);
            Assert.AreEqual("first line\nsecond", document.Text);
        }, options: mac);
    }

    [TestMethod]
    public void ClicksPlaceTheCaretAndSelectWordsAndLines()
    {
        var document = new CodeDocument("alpha beta\ngamma");
        Run(document, (ui, editor) =>
        {
            ui.Window.Click(At(0, 7));
            Assert.AreEqual(EditorSelection.At(7), editor.Selection);
            ui.Window.Down(At(0, 7), PointerButton.Primary, 2, KeyModifiers.None);
            ui.Window.Up(At(0, 7), PointerButton.Primary, 2, KeyModifiers.None);
            ui.RunUntilIdle();
            Assert.AreEqual(new EditorSelection(6, 10), editor.Selection);
            ui.Window.Click(At(1, 2));
            ui.Window.Down(At(0, 1), PointerButton.Primary, 1, KeyModifiers.Alt);
            ui.Window.Up(At(0, 1), PointerButton.Primary, 1, KeyModifiers.Alt);
            ui.RunUntilIdle();
            Assert.AreEqual(2, editor.Selections.Count);
            ui.Commit("X");
            Assert.AreEqual("aXlpha beta\ngaXmma", document.Text);
            ui.Press(Key.Escape);
            Assert.AreEqual(1, editor.Selections.Count);
        });
    }

    private static CodeDocument Lines(int count)
    {
        var builder = new StringBuilder();
        for (int i = 0; i < count; i++)
            builder.Append("line ").Append(i).Append('\n');
        return new CodeDocument(builder.ToString());
    }

    [TestMethod]
    public void ADragHeldBelowTheViewScrollsOnAndSelectsWhatComesIntoView()
    {
        CodeDocument document = Lines(200);
        Run(document, (ui, editor) =>
        {
            Rect view = editor.ScrollView.BoundsInWindow;
            ui.Window.Down(At(1, 0));
            ui.Window.Move(new Point(At(1, 0).X, view.Bottom + 40));
            ui.RunUntilIdle();
            float first = editor.ScrollView.ScrollOffset.Y;

            // Held still beyond the edge: the view goes on scrolling, frame by frame, and the selection follows it.
            for (int i = 0; i < 30; i++)
                ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            float later = editor.ScrollView.ScrollOffset.Y;
            Assert.IsTrue(later > first + 100, $"scrolled from {first} to {later} while held");
            int lastVisibleLine = (int)((later + view.Height - Top) / LineHeight);
            Assert.AreEqual(document.Text.IndexOf("line 1\n", StringComparison.Ordinal), editor.Selection.Anchor);
            Assert.IsTrue(document.Rope.LineOf(editor.Selection.Caret) >= lastVisibleLine - 1, $"selected to line {document.Rope.LineOf(editor.Selection.Caret)}, {lastVisibleLine} at the bottom");

            // Released: it stops.
            ui.Window.Up(new Point(At(1, 0).X, view.Bottom + 40));
            ui.RunUntilIdle();
            float released = editor.ScrollView.ScrollOffset.Y;
            for (int i = 0; i < 10; i++)
                ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            Assert.AreEqual(released, editor.ScrollView.ScrollOffset.Y);
        });
    }

    [TestMethod]
    public void ADragOnTheLineNumbersHeldBelowTheViewSelectsLinesAsItScrolls()
    {
        CodeDocument document = Lines(200);
        Run(document, (ui, editor) =>
        {
            Rect view = editor.ScrollView.BoundsInWindow;
            Point number = new(20, At(1, 0).Y);
            ui.Window.Down(number);
            ui.Window.Move(new Point(20, view.Bottom + 60));
            for (int i = 0; i < 30; i++)
                ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            ui.Window.Up(new Point(20, view.Bottom + 60));
            ui.RunUntilIdle();
            Assert.IsTrue(editor.ScrollView.ScrollOffset.Y > 100, $"scrolled to {editor.ScrollView.ScrollOffset.Y}");
            Assert.AreEqual(document.GetLineStart(1), editor.Selection.Anchor);
            Assert.IsTrue(document.Rope.LineOf(editor.Selection.Caret) > 25, $"lines selected to {document.Rope.LineOf(editor.Selection.Caret)}");
        });
    }

    [TestMethod]
    public void AFingersDragPansTheTextInsteadOfSelecting()
    {
        CodeDocument document = Lines(200);
        Run(document, (ui, editor) =>
        {
            Point start = At(15, 3);
            ui.Window.TouchDown(start);
            for (int i = 1; i <= 10; i++)
            {
                ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
                ui.Window.TouchMove(new Point(start.X, start.Y - (20 * i)));
            }

            ui.Window.TouchUp(new Point(start.X, start.Y - 200));
            ui.RunAnimations();
            Assert.IsTrue(editor.ScrollView.ScrollOffset.Y >= 150, $"panned to {editor.ScrollView.ScrollOffset.Y}");
            Assert.IsTrue(editor.Selection.IsEmpty, $"{editor.Selection}");
        });
    }

    [TestMethod]
    public void APressInAPartlyVisibleEditorScrollsNothing()
    {
        var builder = new StringBuilder();
        for (int i = 0; i < 40; i++)
            builder.Append("line ").Append(i).Append('\n');
        var document = new CodeDocument(builder.ToString());
        CodeEditorNode? editor = null;
        ScrollViewNode? page = null;
        TestApp.Run(() => page = UI.ScrollView(UI.Column(
                UI.Text("Above").Height(300),
                editor = CodeEditor(document).AccessibleName("Code").Height(480),
                UI.Text("Below").Height(300)), ScrollAxes.Vertical), ui =>
        {
            // The page scrolled so that the editor's top shows and its bottom does not.
            page!.ScrollTo(0, 200);
            ui.RunUntilIdle();
            Rect bounds = UITest.BoundsOf(editor!);
            Assert.IsTrue(bounds.Y > 0 && bounds.Y + bounds.Height > ui.Size.Height, $"editor at {bounds.Y}");

            Point line2 = new(bounds.X + Left + (3 * Advance) + 1, bounds.Y + Top + LineHeight + (LineHeight / 2));
            ui.Window.Down(line2, PointerButton.Primary, 1, KeyModifiers.None);
            ui.RunUntilIdle();
            ui.Window.Up(line2, PointerButton.Primary, 1, KeyModifiers.None);
            ui.RunUntilIdle();
            Assert.AreEqual(200, page.ScrollOffset.Y, "the page scrolled");
            Assert.AreSame(editor, ui.FocusedNode);
            Assert.AreEqual(EditorSelection.At(document.GetLineStart(1) + 3), editor!.Selection);

            // The gutter too.
            ui.Window.Click(new Point(bounds.X + 10, line2.Y + LineHeight));
            Assert.AreEqual(200, page.ScrollOffset.Y, "the page scrolled at a press in the gutter");

            // Closing the find bar with its button gives the text focus back, where it is.
            ui.PressShortcut(Key.FromCodePoint('f'));
            ui.Click(ui.FindByRole(SemanticRole.Button, "Close"));
            Assert.AreEqual(200, page.ScrollOffset.Y, "the page scrolled as the find bar closed");
            Assert.AreSame(editor, ui.FocusedNode);
        });
    }

    [TestMethod]
    public void DraggingSelectsAcrossLines()
    {
        var document = new CodeDocument("alpha beta\ngamma delta\nepsilon");
        Run(document, (ui, editor) =>
        {
            ui.Window.Down(At(0, 2), PointerButton.Primary, 1, KeyModifiers.None);
            ui.Window.Move(At(1, 3), KeyModifiers.None);
            ui.Window.Move(At(2, 4), KeyModifiers.None);
            ui.Window.Up(At(2, 4), PointerButton.Primary, 1, KeyModifiers.None);
            ui.RunUntilIdle();
            Assert.AreEqual(new EditorSelection(2, 27), editor.Selection);
        });
    }

    [TestMethod]
    public void TheClipboardCopiesCutsAndPastes()
    {
        var document = new CodeDocument("one\ntwo");
        Run(document, (ui, editor) =>
        {
            ui.PressShortcut(Key.FromCodePoint('c'));
            ui.RunUntilIdle();
            Assert.AreEqual("one\n", ui.Platform.TestClipboard.Text);
            editor.Select(4, 7);
            ui.PressShortcut(Key.FromCodePoint('x'));
            ui.RunUntilIdle();
            Assert.AreEqual("two", ui.Platform.TestClipboard.Text);
            Assert.AreEqual("one\n", document.Text);
            ui.Platform.TestClipboard.Text = "pasted\r\ntext";
            ui.PressShortcut(Key.FromCodePoint('v'));
            ui.RunUntilIdle();
            Assert.AreEqual("one\npasted\ntext", document.Text);
        });
    }

    [TestMethod]
    public void AnInputMethodComposesInPlace()
    {
        var document = new CodeDocument("ab");
        Run(document, (ui, editor) =>
        {
            editor.Select(2, 2);
            ui.Window.CompositionStart();
            ui.Window.CompositionUpdate("ni", 2, 0);
            ui.RunUntilIdle();
            Assert.AreEqual("abni", document.Text);
            ui.Window.Type("你");
            ui.Window.CompositionEnd();
            ui.RunUntilIdle();
            Assert.AreEqual("ab你", document.Text);
            Assert.AreEqual(EditorSelection.At(3), editor.Selection);
            ui.PressShortcut(Key.FromCodePoint('z'));
            Assert.AreEqual("ab", document.Text);
        });
    }

    [TestMethod]
    public void TheFindBarFindsReplacesAndGoesToLines()
    {
        var document = new CodeDocument("let a = 1;\nlet b = a + a;\n");
        Run(document, (ui, editor) =>
        {
            ui.PressShortcut(Key.FromCodePoint('h'));
            Assert.IsTrue(editor.IsFindBarOpen);
            ui.Type("a");
            Assert.AreEqual(new EditorSelection(4, 5), editor.Selection);
            ui.Press(Key.Enter);
            Assert.AreEqual(new EditorSelection(19, 20), editor.Selection);
            ui.ExpectText("2 of 3").IsVisible();
            ui.Fill(ui.FindByLabel("Replace with"), "z");
            ui.Click(ui.FindByRole(SemanticRole.Button, "Replace all"));
            Assert.AreEqual("let z = 1;\nlet b = z + z;\n", document.Text);
            ui.Audit();
            ui.Press(Key.Escape);
            Assert.IsFalse(editor.IsFindBarOpen);
            Assert.AreSame(editor, ui.FocusedNode);

            ui.Press(Key.FromCodePoint('g'), KeyModifiers.Control);
            ui.Type("2");
            ui.Press(Key.Enter);
            Assert.AreEqual(EditorSelection.At(11), editor.Selection);
        }, e => e.AccessibleName("Script"));
    }

    [TestMethod]
    public void BoundTextIsShownAndWrittenBack()
    {
        string text = "x";
        int writes = 0;
        var source = new Signal<string>("hello");
        CodeEditorNode? editor = null;
        TestApp.Run(() => editor = CodeEditor(() => source.Value, value =>
        {
            text = value;
            writes++;
            source.Value = value;
        }), ui =>
        {
            Assert.AreEqual("hello", editor!.Document.Text);
            ui.Focus(editor);
            editor.Select(5, 5);
            ui.Type("!");
            Assert.AreEqual("hello!", text);
            Assert.AreEqual(1, writes);
            source.Value = "changed";
            ui.RunUntilIdle();
            Assert.AreEqual("changed", editor.Document.Text);
            Assert.AreEqual(1, writes);
        });
    }

    [TestMethod]
    public void ReadOnlyKeepsTheTextButSelectsAndCopies()
    {
        var document = new CodeDocument("fixed");
        Run(document, (ui, editor) =>
        {
            ui.Type("x");
            ui.Press(Key.Backspace);
            Assert.AreEqual("fixed", document.Text);
            ui.PressShortcut(Key.FromCodePoint('a'));
            ui.PressShortcut(Key.FromCodePoint('c'));
            ui.RunUntilIdle();
            Assert.AreEqual("fixed", ui.Platform.TestClipboard.Text);
            AccessibleElement element = ui.AccessibleElementOf(editor)!;
            Assert.IsTrue(element.IsReadOnly);
        }, e => e.ReadOnly());
    }

    [TestMethod]
    public void AssistiveTechnologySeesAMultilineInput()
    {
        var document = new CodeDocument("abc\ndef");
        Run(document, (ui, editor) =>
        {
            editor.Select(1, 3);
            ui.RunUntilIdle();
            AccessibleElement element = ui.AccessibleElementOf(editor)!;
            Assert.AreEqual(SemanticRole.MultilineTextInput, element.Role);
            string[] lines = TextRuns(element).Select(r => r.Value!).ToArray();
            CollectionAssert.AreEqual(new[] { "abc\n", "def" }, lines, string.Join(" | ", lines));
            Rect first = TextRuns(element)[0].Bounds;
            Assert.AreEqual(editor.ScrollView.BoundsInWindow.X + 8, first.X, 0.5f, "the first line where the text starts");
            var select = new SemanticActionRequest(SemanticAction.SetTextSelection) { SelectionAnchor = 5, SelectionFocus = 7 };
            Assert.IsTrue(ui.PerformAccessibilityAction(element, select));
            Assert.AreEqual(new EditorSelection(5, 7), editor.Selection);
            var request = new SemanticActionRequest(SemanticAction.SetValue) { Text = "new" };
            Assert.IsTrue(ui.PerformAccessibilityAction(element, request));
            Assert.AreEqual("new", document.Text);
            ui.Audit();
        }, e => e.AccessibleName("Script"));
    }

    private static AccessibleElement[] TextRuns(AccessibleElement element) =>
        element.Children.Where(c => c.Role == SemanticRole.TextRun).ToArray();

    [TestMethod]
    public void SwitchingDocumentsAtTheSameVersionUpdatesAccessibleLinesAndPlatformText()
    {
        var first = new CodeDocument("old\nabc");
        var second = new CodeDocument("new\ndef");
        first.TrySetDiagnostics("check", first.Version, [new(4, 7, TextAnnotationKind.Error, "Old error")]);
        second.TrySetDiagnostics("check", second.Version, [new(4, 7, TextAnnotationKind.Warning, "New warning")]);
        CodeEditorNode editor = CodeEditor(first).AccessibleName("Code").Height(120);
        using var ui = UITest.Mount(() => editor);
        ui.Focus(editor);
        int version = ui.Window.TextInput.Content.Version;
        ui.Expect(editor).HasAnnotation(TextAnnotationKind.Error, "abc", "Old error");

        editor.Document = second;
        ui.Expect(editor).HasNoAnnotation(TextAnnotationKind.Error)
            .HasAnnotation(TextAnnotationKind.Warning, "def", "New warning");
        Assert.AreEqual(second.Text, string.Concat(TextRuns(ui.AccessibleElementOf(editor)!).Select(r => r.Value)));
        Assert.AreNotEqual(version, ui.Window.TextInput.Content.Version);
        Assert.AreEqual(second.Text, ui.Window.Events.ReadText(0, second.Length));
        ui.Audit();
    }

    [TestMethod]
    public void ALongDocumentGivesAssistiveTechnologyTheLinesNearTheViewAndTheCaretsLine()
    {
        CodeDocument document = Lines(100_000);
        Run(document, (ui, editor) =>
        {
            editor.GoToLine(50_001);
            ui.RunUntilIdle();
            AccessibleElement element = ui.AccessibleElementOf(editor)!;
            Assert.IsNull(element.Value, "the text is read by its lines, never copied whole");
            AccessibleElement[] runs = TextRuns(element);
            Assert.IsTrue(runs.Length is > 20 and < 200, $"{runs.Length} lines exposed");
            Assert.IsTrue(runs.Any(r => r.Value == "line 50000\n"), "the caret's line");
            Assert.IsFalse(runs.Any(r => r.Value == "line 0\n"), "the first line is far from the view");

            // Scrolled back to the top, the lines exposed follow the view.
            editor.GoToLine(1);
            ui.RunUntilIdle();
            runs = TextRuns(ui.AccessibleElementOf(editor)!);
            Assert.IsTrue(runs.Any(r => r.Value == "line 0\n"));
        }, e => e.AccessibleName("Log"));
    }

    [TestMethod]
    public void TheGutterIsAtTheStartEdge()
    {
        var document = new CodeDocument("abc");
        Run(document, (ui, editor) =>
        {
            GutterNode gutter = ui.Find<GutterNode>();
            Assert.IsTrue(UITest.BoundsOf(gutter).X < UITest.BoundsOf(editor.ScrollView).X);
            ui.Direction = LayoutDirection.RightToLeft;
            ui.RunUntilIdle();
            Assert.IsTrue(UITest.BoundsOf(gutter).X > UITest.BoundsOf(editor.ScrollView).X);
        });
    }

    [TestMethod]
    public void ThemesColourTheSurfaceAndTheSelection()
    {
        var document = new CodeDocument("abc\n\n\nint f(x);");
        Run(document, (ui, editor) =>
        {
            editor.Model.SetSelections([new EditorSelection(0, 5), EditorSelection.At(13)], 1);
            foreach (ThemeMode mode in new[] { ThemeMode.Light, ThemeMode.Dark, ThemeMode.HighContrast })
            {
                ui.SetThemeMode(mode);
                ui.RunAnimations();
                Image image = ui.Capture();
                Theme theme = editor.WindowHost!.Theme;
                Pixel background = image[600, 300];
                if (mode == ThemeMode.Dark)
                    Assert.IsTrue(background.R < 64 && background.G < 64 && background.B < 64, $"{mode} background {background}"); // Fluent's input fill is translucent there.
                else
                    Assert.IsTrue(Pixel.Distance(background, Pixel.Of(theme.Get(EditorTokens.Background))) < 8, $"{mode} background {background}");
                Point selected = At(1, 0);
                Assert.IsTrue(Pixel.Distance(image[(int)selected.X + 2, (int)selected.Y], Pixel.Of(theme.Get(EditorTokens.Selection))) < 8, $"{mode} selection");
                Point keyword = At(3, 1);
                Pixel shown = image[(int)keyword.X, (int)keyword.Y];
                Assert.IsTrue(Pixel.Distance(shown, Pixel.Of(theme.Get(EditorTokens.Keyword))) < 24, $"{mode} keyword {shown}");
                Point bracket = At(3, 5);
                Pixel bracketShown = image[(int)bracket.X, (int)bracket.Y - 9];
                Assert.IsTrue(Pixel.Distance(bracketShown, Pixel.Of(theme.Get(EditorTokens.BracketMatch))) < 24, $"{mode} matching bracket {bracketShown} {Pixel.Of(theme.Get(EditorTokens.BracketMatch))}");
            }
        }, e => e.Language(SyntaxLanguage.CSharp));
    }

    [TestMethod]
    public void SteadyFramesAllocateNothing()
    {
        var builder = new StringBuilder();
        for (int i = 0; i < 200; i++)
            builder.Append("static void Main").Append(i).Append("() { Run(\"text\", 42); } // done\n");
        var document = new CodeDocument(builder.ToString());
        Run(document, (ui, editor) =>
        {
            document.TrySetDiagnostics("check", document.Version, [new(7, 11, TextAnnotationKind.Warning, "Unused")]);
            editor.Select(30, 30);
            GutterNode gutter = ui.Find<GutterNode>();
            void Frame(int i)
            {
                // The caret blinks; the pointer hovers; the text, the gutter and the carets repaint unchanged; the view scrolls by a line.
                ui.AdvanceTime(TimeSpan.FromMilliseconds(250));
                ui.Window.Move(At(i % 3, 4 + i), KeyModifiers.None);
                editor.Surface.InvalidateChunks();
                gutter.InvalidatePaint();
                editor.ScrollView.ScrollBy(0, i % 2 == 0 ? LineHeight : -LineHeight);
                ui.RunUntilIdle();
            }

            int toggles = 0;
            bool visible = editor.CaretVisible;
            Allocations.AssertNone(8, i =>
            {
                Frame(i);
                if (editor.CaretVisible != visible)
                {
                    toggles++;
                    visible = editor.CaretVisible;
                }
            }, "steady frames");
            Assert.IsTrue(toggles >= 6, $"{toggles} toggles in the warm-up's and the measured frames");
        }, e => e.Language(SyntaxLanguage.CSharp).AccessibleName("Code"));
    }

    [TestMethod]
    public void AHundredThousandLinesOpenTypeAndUndoWithBoundedWork()
    {
        var builder = new StringBuilder();
        for (int i = 0; i < 100_000; i++)
            builder.Append("    public int Field").Append(i).Append(" = ").Append(i).Append("; // line\n");
        var document = new CodeDocument(builder.ToString());
        Run(document, (ui, editor) =>
        {
            ui.RunUntilIdle();
            Assert.IsTrue(editor.Model.States.LinesTokenized < 1000, $"{editor.Model.States.LinesTokenized} lines tokenized to open");
            Assert.IsTrue(editor.Text.ShapedCount < 1000, $"{editor.Text.ShapedCount} lines shaped to open");
            Assert.IsTrue(document.Rope.Height <= 6);

            editor.GoToLine(50_000);
            ui.RunUntilIdle();
            int tokenized = editor.Model.States.LinesTokenized, shaped = editor.Text.ShapedCount;
            ui.Type("x");
            AllocationMeasurement typing = Allocations.Measure(1, _ =>
            {
                ui.Type("y");
                ui.Host.OnTextCommand(TextCommand.MoveLeft, false);
                ui.Host.OnTextCommand(TextCommand.MoveRight, false);
            });
            Assert.IsTrue(typing.Bytes < 64 * 1024, $"{typing} to type a character and move in a document of {document.Length} characters");
            Assert.AreEqual("xyy    public int Field49999 = 49999; // line", document.GetLine(49_999));
            Assert.IsTrue(editor.Model.States.LinesTokenized - tokenized < 200, $"{editor.Model.States.LinesTokenized - tokenized} lines tokenized to type");
            Assert.IsTrue(editor.Text.ShapedCount - shaped < 50, $"{editor.Text.ShapedCount - shaped} lines shaped to type");
            // The caret's moves end a group of typing: the "y" typed after them is undone on its own, then "xy".
            ui.PressShortcut(Key.FromCodePoint('z'));
            Assert.AreEqual("xy    public int Field49999 = 49999; // line", document.GetLine(49_999));
            ui.PressShortcut(Key.FromCodePoint('z'));
            Assert.AreEqual("    public int Field49999 = 49999; // line", document.GetLine(49_999));
            Assert.AreEqual(100_001, document.LineCount);

            // A click far down lands on the row under it.
            ui.RunUntilIdle();
            float scrolledTo = editor.ScrollView.ScrollOffset.Y;
            ui.Window.Click(At(3, 12)); // Past the gutter, which is wider for six digits.
            Assert.AreEqual(scrolledTo, editor.ScrollView.ScrollOffset.Y, "the click scrolled");
            int clickedLine = editor.Model.LineOf(editor.Selection.Caret);
            float contentY = At(3, 12).Y - 1 + editor.ScrollView.ScrollOffset.Y; // Below the frame, in the scrolled text.
            Assert.AreEqual((int)MathF.Floor((contentY - (Top - 1)) / LineHeight), clickedLine, $"scrolled to {editor.ScrollView.ScrollOffset.Y}");
            Assert.IsTrue(clickedLine > 49_000);

            editor.GoToLine(100_000);
            ui.RunUntilIdle();
            Assert.IsTrue(editor.ScrollView.ScrollOffset.Y > 1_900_000);
            Assert.AreEqual(editor.ScrollView.MaxScrollOffset.Y, editor.ScrollView.ScrollOffset.Y, 2 * LineHeight);
        }, e => e.Language(SyntaxLanguage.CSharp));
    }

    [TestMethod]
    public void WrappedLinesTakeSeveralRows()
    {
        var document = new CodeDocument(string.Join(' ', Enumerable.Repeat("word", 60)) + "\nnext");
        Run(document, (ui, editor) =>
        {
            ui.RunUntilIdle();
            Assert.IsTrue(editor.Text.RowsOf(0) > 1);
            Assert.AreEqual(0, editor.ScrollView.MaxScrollOffset.X);
            editor.Select(0, 0);
            ui.Host.OnTextCommand(TextCommand.MoveDown, false);
            Assert.AreEqual(0, editor.Model.LineOf(editor.Selection.Caret));
            ui.Host.OnTextCommand(TextCommand.MoveLineEnd, false);
            Assert.IsTrue(editor.Selection.Caret < document.GetLineLength(0));
        }, e => e.WordWrap());
    }
}
