using Fuju.Accessibility;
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
            Assert.IsTrue(Line(ui, view, "anchor\n").X < right.X);
            ui.Capture();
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
