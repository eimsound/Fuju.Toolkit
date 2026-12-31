using Fuju.Accessibility;
using Fuju.Fluent;
using Fuju.Graphics;
using Fuju.Platform;
using Fuju.Testing;
using Fuju.Theming;
using static Fuju.Editor.EditorUI;

namespace Fuju.Editor.Tests;

[TestClass]
[DoNotParallelize]
public sealed class DiffEditorTests
{
    private static readonly Key Switch = Key.FromNamed(NamedKey.F6);
    private static readonly Key Change = Key.FromNamed(NamedKey.F7);

    private static Rect Line(UITest ui, DiffEditorNode view, string value) =>
        ui.AccessibleElementOf(view)!.Children.Single(c => c.Role == SemanticRole.TextRun && c.Value == value).Bounds;

    [TestMethod]
    public void EmptyFilesAndTrailingBreaksHaveDistinctRanges()
    {
        Assert.IsFalse(DiffEditor("", "").NextChange());
        Assert.IsFalse(DiffEditor("a\r\nb", "a\nb").PreviousChange());
        Assert.AreEqual(new DiffHunk(1, 0, 1, 1), DiffEditor("a", "a\n").Hunks[0]);
        TestApp.Run(() => DiffEditor("", "a\nb").AccessibleName("Changes"), ui =>
        {
            var view = ui.Find<DiffEditorNode>();
            Assert.AreEqual(new DiffHunk(0, 0, 0, 2), view.Hunks[0]);
            ui.Focus(view);
            ui.Press(Switch);
            Assert.IsTrue(view.IsOriginal);
            ui.Press(Change);
            Assert.IsFalse(view.IsOriginal);
            ui.Expect(view).HasAnnotation(TextAnnotationKind.Information, "a", "Added line");
            ui.Audit();
        });
    }

    [TestMethod]
    public void ShiftedRepeatedLinesStayUnchanged()
    {
        string body = string.Concat(Enumerable.Range(0, 20).Select(i => $"u{i}\n\n"));
        CollectionAssert.AreEqual(
            new[] { new DiffHunk(0, 0, 0, 1), new DiffHunk(40, 1, 41, 1) },
            DiffEditor(body + "end", "\n" + body + "END").Hunks.ToArray());
    }

    [TestMethod]
    public void MatchingRevisionsKeepTheChangeKeysAndSelection()
    {
        var view = DiffEditor("same", "same").AccessibleName("Changes");
        using var ui = UITest.Mount(() => view);
        ui.Focus(view);
        view.Select(true, 3, 1);
        Assert.IsTrue(ui.Press(Change));
        Assert.IsTrue(ui.Press(Change, KeyModifiers.Shift));
        Assert.AreEqual(new EditorSelection(3, 1), view.Selection);
        ui.Audit();
    }

    [TestMethod]
    public void AContainerThatTriesAnotherSizeFirstKeepsTheChangeGoneToInView()
    {
        string body = string.Concat(Enumerable.Range(0, 100).Select(i => $"line {i}\n"));
        var view = DiffEditor(body + "old", body + "new").AccessibleName("Changes");
        var hug = new Hug(view);
        using var ui = UITest.Mount(() => hug);
        view.NextChange();
        hug.Relayout();
        ui.RunUntilIdle();
        Rect line = Line(ui, view, "old"), bounds = UITest.BoundsOf(view);
        Assert.IsTrue(line.Y >= bounds.Y && line.Y + line.Height <= bounds.Y + bounds.Height, $"{line} in {bounds}");
    }

    [TestMethod]
    public void LeavingTheComparisonRepaintsTheSelectionWithoutClearingIt()
    {
        var view = DiffEditor("old", "new").AccessibleName("Changes").Height(120);
        var button = FluentUI.Button("Next", () => view.NextChange());
        using var ui = UITest.Mount(() => UI.Column(view, button));
        ui.Focus(view);
        ui.PressShortcut('a');
        Rect line = Line(ui, view, "old");
        CheckSelection(EditorTokens.Selection);
        ui.Focus(button);
        CheckSelection(EditorTokens.InactiveSelection);
        ui.Focus(view);
        ui.PressShortcut('c');
        Assert.AreEqual("old", ui.Platform.TestClipboard.Text);
        ui.Audit();

        void CheckSelection(ColorToken token)
        {
            Color expected = view.EffectiveTheme.Get(token);
            foreach (Quad quad in ui.Scene.Quads)
                if (quad.Background == expected && quad.Bounds.Contains(new Point(line.X + 1, line.Y + 1)))
                    return;
            Assert.Fail("The selected text did not have the expected background.");
        }
    }

    [TestMethod]
    public void BothEditorsUseTheSameRowHeightWhenTheStyleOmitsIt()
    {
        var editor = CodeEditor(new CodeDocument("a\nb")).AccessibleName("Source").Height(120);
        var view = DiffEditor("a\nb", "a\nc").AccessibleName("Changes").Height(120);
        var style = new TextStyle(FontFamily.Monospace, 24);
        using var ui = UITest.Mount(() => UI.Column(editor, view).Theme(t => t.With(b => b.Set(EditorTokens.Text, style))));
        Rect first = Line(ui, view, "a\n"), second = Line(ui, view, "b");
        Assert.AreEqual(style.Size, editor.FontSize);
        Assert.IsTrue(float.IsFinite(first.Height) && first.Height > 0);
        Assert.AreEqual(editor.LineHeight, first.Height);
        Assert.AreEqual(first.Height, second.Y - first.Y, 0.001f);
        ui.Audit();
    }

    [TestMethod]
    public void HighContrastKeepsAMinusAndACrossingPlusInTheInlineGutter()
    {
        var view = DiffEditor("old", "new", inline: true).AccessibleName("Changes");
        using var ui = UITest.Mount(() => view);
        ui.SetThemeMode(ThemeMode.HighContrast);
        ui.RunAnimations();
        Rect removed = Line(ui, view, "old");
        ui.Focus(view);
        ui.Press(Switch);
        Rect added = Line(ui, view, "new");
        Theme theme = view.EffectiveTheme;
        Color ink = theme.Get(EditorTokens.Foreground);
        Assert.AreNotEqual(theme.Get(EditorTokens.Background), ink);
        int minus = 0;
        Rect horizontal = default, vertical = default;
        foreach (Quad quad in ui.Scene.Quads)
        {
            Rect stroke = quad.Bounds;
            if (stroke.Right > removed.X || quad.Background != ink)
                continue;
            if (stroke.Y >= removed.Y && stroke.Bottom <= removed.Bottom)
            {
                Assert.IsTrue(stroke.Width > stroke.Height);
                minus++;
            }
            else if (stroke.Y >= added.Y && stroke.Bottom <= added.Bottom)
            {
                if (stroke.Width > stroke.Height)
                    horizontal = stroke;
                else
                    vertical = stroke;
            }
        }
        Assert.AreEqual(1, minus);
        Assert.IsTrue(horizontal.X < vertical.X && horizontal.Right > vertical.Right
            && vertical.Y < horizontal.Y && vertical.Bottom > horizontal.Bottom);
        ui.Audit();
    }

    [TestMethod]
    public void SuppliedRangesMustAccountForAllDifferencesAndKeepTheirGrouping()
    {
        Assert.Throws<ArgumentException>(() => DiffEditor("a", "b", []));
        Assert.Throws<ArgumentException>(() => DiffEditor("a", "b", [new(0, 1, 0, 1), new(0, 1, 0, 1)]));
        Assert.Throws<ArgumentException>(() => DiffEditor("", "", [new(0, 0, 0, 0)]));
        Assert.Throws<ArgumentException>(() => DiffEditor("a", "b", [new(1, int.MaxValue, 0, 1)]));
        DiffHunk[] changes = [new(0, 1, 0, 1), new(1, 1, 1, 1)];
        TestApp.Run(() => DiffEditor("a\nb", "x\ny", changes).AccessibleName("Changes"), ui =>
        {
            changes[1] = default;
            var view = ui.Find<DiffEditorNode>();
            ui.Focus(view);
            ui.Press(Change);
            Assert.AreEqual(2, view.Selection.Caret);
            ui.Press(Change, KeyModifiers.Shift);
            Assert.AreEqual(0, view.Selection.Caret);
            ui.Expect(view).HasAnnotation(TextAnnotationKind.Information, "b", "Removed line");
            ui.Audit();
        });
    }

    [TestMethod]
    public void BothColumnsScrollTogetherAfterAnAsymmetricWrapInANarrowWindow()
    {
        string tail = "\nanchor\n" + string.Join('\n', Enumerable.Range(1, 40));
        TestApp.Run(() => DiffEditor("head\nshort" + tail, "head\n" + new string('x', 44) + tail).AccessibleName("Changes"), ui =>
        {
            var view = ui.Find<DiffEditorNode>();
            ui.Focus(view);
            ui.SetThemeMode(ThemeMode.HighContrast);
            Rect left = Line(ui, view, "anchor\n");
            Assert.IsTrue(left.Y > Line(ui, view, "head\n").Y + 3 * left.Height);
            ui.Press(Switch);
            Rect right = Line(ui, view, "anchor\n");
            Assert.AreEqual(left.Y, right.Y);
            Assert.IsTrue(right.X > left.X);
            ui.Window.Scroll(new Point(right.X, right.Y), 0, 35);
            ui.RunUntilIdle();
            Assert.AreEqual(right.Y - 35, Line(ui, view, "anchor\n").Y);
            ui.Window.Click(new Point(left.X, left.Y - 30));
            ui.RunUntilIdle();
            Assert.IsTrue(view.IsOriginal);
            Assert.AreEqual("head\nshort\n".Length, view.Selection.Caret);
            Assert.AreEqual(left.Y - 35, Line(ui, view, "anchor\n").Y);
            ui.Window.Scroll(new Point(left.X, left.Y), 0, 20);
            ui.Window.Click(new Point(right.X, right.Y - 50));
            ui.RunUntilIdle();
            Assert.IsFalse(view.IsOriginal);
            Assert.AreEqual("head\n".Length + 45, view.Selection.Caret);
            Assert.AreEqual(right.Y - 55, Line(ui, view, "anchor\n").Y);
            ui.Direction = LayoutDirection.RightToLeft;
            ui.RunUntilIdle();
            Rect mirrored = Line(ui, view, "anchor\n");
            Assert.AreEqual(ui.Find<ScrollViewNode>().BoundsInWindow.X + CodeEditorNode.TextPadding, mirrored.X);
            Assert.AreEqual(right.Y - 55, mirrored.Y);
            ui.Audit();
        }, new Size(240, 220));
    }

    [TestMethod]
    public void InlineSelectionAndCopyStayOnOneSourceAcrossTheOtherSidesLines()
    {
        const string original = "one\nold\nend", modified = "one\n新🌏\ttext\nmore\nend";
        TestApp.Run(() => DiffEditor(original, modified, inline: true).AccessibleName("Changes"), ui =>
        {
            var view = ui.Find<DiffEditorNode>();
            ui.Focus(view);
            Assert.IsTrue(ui.AccessibleElementOf(view)!.IsReadOnly);
            Rect start = Line(ui, view, "one\n"), end = Line(ui, view, "end");
            ui.Window.Down(new Point(start.X, start.Y + 5));
            ui.Window.Move(new Point(end.X + 14, end.Y + 5));
            ui.Window.Up(new Point(end.X + 14, end.Y + 5));
            ui.PressShortcut('c');
            Assert.AreEqual("one\nold\nen", ui.Platform.TestClipboard.Text);
            ui.Window.Click(new Point(start.X, start.Y + 2 * start.Height + 5));
            ui.RunUntilIdle();
            Assert.IsFalse(view.IsOriginal);
            ui.Press(Key.ArrowRight, KeyModifiers.Shift);
            ui.Press(Key.ArrowRight, KeyModifiers.Shift);
            ui.PressShortcut('c');
            Assert.AreEqual("新🌏", ui.Platform.TestClipboard.Text);
            ui.Type("ignored");
            ui.Press(Key.Backspace);
            ui.PressShortcut('a');
            ui.PressShortcut('c');
            Assert.AreEqual(modified, ui.Platform.TestClipboard.Text);
            view.Inline = false;
            ui.RunUntilIdle();
            Assert.AreEqual(new EditorSelection(0, modified.Length), view.Selection);
            Assert.AreEqual(end.Y - end.Height, Line(ui, view, "end").Y);
            ui.Audit();
        }, options: new TestOptions { PrimaryModifier = KeyModifiers.Meta, InterpretsKeys = true });
    }

    [TestMethod]
    public void PlatformSelectionFollowsTheActiveRevisionWithoutAcceptingEdits()
    {
        TestApp.Run(() => DiffEditor("old", "new").AccessibleName("Changes"), ui =>
        {
            var view = ui.Find<DiffEditorNode>();
            ui.Focus(view);
            TextInputContent before = ui.Window.TextInput.Content;
            ui.Press(Switch);
            ui.Window.Events.OnTextSelect(3, 1);
            ui.Window.Events.OnTextReplace(0, 3, "replacement");
            ui.Window.CompositionStart();
            ui.Window.CompositionUpdate("input", 5, 0);
            ui.Window.CompositionEnd();
            ui.RunUntilIdle();
            Assert.AreNotEqual(before.Version, ui.Window.TextInput.Content.Version);
            Assert.AreEqual("new", ui.Window.Events.ReadText(0, 3));
            Assert.AreEqual(new EditorSelection(3, 1), view.Selection);
            ui.PressShortcut('c');
            Assert.AreEqual("ew", ui.Platform.TestClipboard.Text);
            ui.Audit();
        });
    }

    [TestMethod]
    public void TheInputMethodIsToldWhereEachRowOfTheActiveRevisionIs()
    {
        // Two removed lines lie between lines of the modified text, and a removed line wraps beside an added one.
        TestApp.Run(() => DiffEditor("one\ngone\ngone too\ntwo\nlast", "one\ntwo\n" + new string('x', 44) + "\nlast", inline: true).AccessibleName("Changes"), ui =>
        {
            var view = ui.Find<DiffEditorNode>();
            view.Select(false, 0, 0);
            ui.RunUntilIdle();
            Fuju.Input.ITextInputTarget target = view;
            Rect one = target.TextBounds(0, 3);
            Assert.AreEqual(21, one.Width, 0.01f);
            Span<Rect> rows = stackalloc Rect[8];
            int count = target.TextBounds(1, 3 + 4 + 44 + 3, rows); // From "ne" to the "l" of "last".
            Assert.IsGreaterThanOrEqualTo(5, count);
            Assert.AreEqual(one.X + 7, rows[0].X, 0.01f);
            Assert.AreEqual(one.Y, rows[0].Y, 0.01f);
            Assert.AreEqual(one.Y + (3 * one.Height), rows[1].Y, 0.01f);
            for (int i = 2; i < count - 1; i++)
                Assert.AreEqual(rows[i - 1].Y + one.Height, rows[i].Y, 0.01f, $"row {i}");
            Assert.AreEqual(3, target.TextBounds(1, 54, rows[..3]));

            // Where each says it is, the text is found, and the caret there is the one drawn.
            Rect two = target.TextBounds(5, 1);
            Assert.AreEqual(5, target.HitTestText(new Point(two.X + 1, two.Y + 5)));
            Assert.AreEqual(-1, target.HitTestText(new Point(two.X + 1, two.Y - 5)), "a line only the original has");
            view.Select(false, 5, 5);
            ui.RunUntilIdle();
            Assert.AreEqual(target.TextBounds(5, 0), target.CaretBounds);
            Assert.AreEqual(two.X, target.CaretBounds.X, 0.01f);
        }, new Size(240, 300));
    }

    [TestMethod]
    public void NavigationReachesBothEndsOfLargeOneSidedChanges()
    {
        string block = string.Concat(Enumerable.Repeat("bulk\n", 20_000));
        TestApp.Run(() => DiffEditor("head\n" + block + "between\nend", "head\nbetween\n" + block.Replace("bulk", "added") + "end")
            .AccessibleName("Changes"), ui =>
        {
            var view = ui.Find<DiffEditorNode>();
            ui.Focus(view);
            Assert.AreEqual(2, view.Hunks.Length);
            ui.Press(Change);
            Assert.IsTrue(view.IsOriginal);
            Assert.AreEqual(5, view.Selection.Caret);
            ui.Press(Change);
            Assert.IsFalse(view.IsOriginal);
            Assert.AreEqual("head\nbetween\n".Length, view.Selection.Caret);
            Assert.IsTrue(Line(ui, view, "between\n").Y > 0);
            ui.Press(Change, KeyModifiers.Shift);
            Assert.IsTrue(Line(ui, view, "head\n").Y > 0);
            ui.Audit();
        });
    }

    [TestMethod]
    public void MacEndShowsTheLastRowAfterUnseenWrapsWithoutMovingTheSelection()
    {
        string prefix = string.Concat(Enumerable.Repeat("same\n", 100));
        string wrapped = string.Concat(Enumerable.Repeat(new string('w', 80) + "\n", 4));
        var mac = new TestOptions { PrimaryModifier = KeyModifiers.Meta, InterpretsKeys = true };
        TestApp.Run(() => DiffEditor(prefix + "end", prefix + wrapped + "end").AccessibleName("Changes"), ui =>
        {
            var view = ui.Find<DiffEditorNode>();
            ui.Focus(view);
            view.Select(true, 3, 1);
            ui.RunUntilIdle();
            ui.Press(Key.End);
            Assert.IsTrue(view.IsOriginal);
            Assert.AreEqual(new EditorSelection(3, 1), view.Selection);
            var scroll = ui.Find<ScrollViewNode>();
            Assert.AreEqual(scroll.MaxScrollOffset.Y, scroll.ScrollOffset.Y);
            Assert.AreEqual(scroll.BoundsInWindow.Bottom, Line(ui, view, "end").Bottom);
            ui.Audit();
        }, new Size(220, 140), mac);
    }

    [TestMethod]
    public void AJumpAccountsForAnUnseenWrapAndSwitchesWithinAnInlineReplacement()
    {
        string prefix = string.Concat(Enumerable.Repeat("same\n", 200)) + new string('w', 800) + "\n";
        TestApp.Run(() => DiffEditor(prefix + "old", prefix + "new", inline: true).AccessibleName("Changes"), ui =>
        {
            var view = ui.Find<DiffEditorNode>();
            ui.Focus(view);
            ui.Press(Change);
            ui.Press(Switch);
            ui.PressShortcut('c');
            Assert.AreEqual("new", ui.Platform.TestClipboard.Text);
            Rect target = Line(ui, view, "new");
            Assert.IsTrue(target.Y >= 0 && target.Bottom <= view.Bounds.Height);
            ui.Press(Switch);
            ui.PressShortcut('c');
            Assert.AreEqual("old", ui.Platform.TestClipboard.Text);
            ui.Audit();
        }, new Size(220, 140));
    }

    [TestMethod]
    public void ScrollingOverWrappedChangesAllocatesNothing()
    {
        string text = string.Concat(Enumerable.Repeat("before\n", 100));
        TestApp.Run(() => DiffEditor(text, text.Replace("before", new string('x', 80))).AccessibleName("Changes"), ui =>
        {
            ui.Focus(ui.Find<DiffEditorNode>());
            ui.SetThemeMode(ThemeMode.Dark);
            Allocations.AssertNone(8, i =>
            {
                ui.Window.Scroll(new Point(40, 50), 0, i % 2 == 0 ? 20 : -20);
                ui.RunUntilIdle();
            }, "scrolling aligned lines");
        });
    }
}
