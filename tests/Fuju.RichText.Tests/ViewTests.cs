using Fuju.Accessibility;
using Fuju.Editing;
using Fuju.Graphics;
using Fuju.Platform;
using Fuju.Typography;
using Fuju.Testing;
using Fuju.Theming;
using static Fuju.RichText.RichTextUI;

namespace Fuju.RichText.Tests;

/// <summary>
/// The editor in a window. The test text system gives every character half the font size (7 px at 14 px) on 20 px
/// lines; positions are found with the editor's own caret rectangles.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class ViewTests
{
    private static void Run(RichTextDocument document, Action<UITest, RichTextNode> script, Func<RichTextNode, RichTextNode>? setup = null)
    {
        RichTextNode? editor = null;
        TestApp.Run(() =>
        {
            editor = RichEditBox(document).AccessibleName("Text");
            return setup is null ? editor : setup(editor);
        }, ui =>
        {
            ui.Focus(editor!);
            script(ui, editor!);
        });
    }

    /// <summary>The window point at the middle of the caret stop of an offset.</summary>
    private static Point At(RichTextNode editor, int offset)
    {
        Rect bounds = UITest.BoundsOf(editor);
        Rect box = editor.CaretBox(new TextPosition(offset));
        return new Point(bounds.X + box.X + 1, bounds.Y + box.Y + (box.Height / 2));
    }

    private static void Click(UITest ui, Point point, int count = 1)
    {
        for (int i = 1; i <= count; i++)
        {
            ui.Window.Down(point, PointerButton.Primary, i, KeyModifiers.None);
            ui.Window.Up(point, PointerButton.Primary, i, KeyModifiers.None);
        }

        ui.RunUntilIdle();
    }

    [TestMethod]
    public void TypingEnterAndBackspaceEditAndUndoGroupsTyping()
    {
        var document = new RichTextDocument();
        Run(document, (ui, editor) =>
        {
            ui.Type("hello");
            ui.Press(Key.Enter);
            ui.Type("world");
            Assert.AreEqual("hello\nworld", document.Text);
            Assert.AreEqual(2, document.ParagraphCount);
            ui.Press(Key.Backspace);
            Assert.AreEqual("hello\nworl", document.Text);
            ui.PressShortcut(Key.FromCodePoint('z'));
            Assert.AreEqual("hello\nworld", document.Text, "undo restores the backspace");
            ui.PressShortcut(Key.FromCodePoint('z'));
            Assert.AreEqual("hello\n", document.Text, $"typing a word is one step ({document.Text})");
            ui.PressShortcut(Key.FromCodePoint('z'));
            ui.PressShortcut(Key.FromCodePoint('z'));
            Assert.AreEqual("", document.Text);
            Assert.IsTrue(editor.Redo());
            Assert.AreEqual("hello", document.Text);
        });
    }

    [TestMethod]
    public void ShiftEnterBreaksTheLineWithinTheParagraph()
    {
        var document = new RichTextDocument();
        Run(document, (ui, _) =>
        {
            ui.Type("a");
            ui.Press(Key.Enter, KeyModifiers.Shift);
            ui.Type("b");
            Assert.AreEqual("a\u2028b", document.Text);
            Assert.AreEqual(1, document.ParagraphCount);
        });
    }

    [TestMethod]
    public void FormattingShortcutsToggleTheSelectionAndWhatIsTypedAtACaret()
    {
        var document = new RichTextDocument("abc");
        Run(document, (ui, editor) =>
        {
            editor.SelectAll();
            ui.PressShortcut(Key.FromCodePoint('b'));
            Assert.AreEqual(FormatEffect.On, editor.SelectionFormat.Bold);
            ui.PressShortcut(Key.FromCodePoint('u'));
            Assert.IsTrue(document.GetFormatAt(1).Underline);
            ui.PressShortcut(Key.FromCodePoint('b'));
            Assert.IsFalse(document.GetFormatAt(1).Bold);
            ui.PressShortcut(Key.FromCodePoint('u'));
            Assert.IsFalse(document.GetFormatAt(1).Underline);

            editor.Select(3, 3);
            ui.PressShortcut(Key.FromCodePoint('i'));
            Assert.AreEqual(FormatEffect.On, editor.SelectionFormat.Italic);
            ui.Type("d");
            Assert.IsTrue(document.GetFormatAt(3).Italic);
            Assert.IsFalse(document.GetFormatAt(2).Italic);
            editor.Select(0, 4);
            Assert.AreEqual(FormatEffect.Undefined, editor.SelectionFormat.Italic, "a mixed selection shows no state");
        });
    }

    [TestMethod]
    public void PointerPlacesTheCaretSelectsWordsAndParagraphsAndDrags()
    {
        var document = new RichTextDocument("alpha beta\ngamma delta");
        Run(document, (ui, editor) =>
        {
            Click(ui, At(editor, 2));
            Assert.AreEqual(2, editor.Caret.Index);
            Assert.IsFalse(editor.HasSelection);
            Click(ui, At(editor, 7), 2);
            Assert.AreEqual((6, 10), (editor.SelectionStart, editor.SelectionEnd));
            Click(ui, At(editor, 13), 3);
            Assert.AreEqual((11, 22), (editor.SelectionStart, editor.SelectionEnd));

            Point from = At(editor, 1), to = At(editor, 14);
            ui.Window.Down(from, PointerButton.Primary, 1, KeyModifiers.None);
            ui.Window.Move(to, KeyModifiers.None);
            ui.Window.Up(to, PointerButton.Primary, 1, KeyModifiers.None);
            ui.RunUntilIdle();
            Assert.AreEqual((1, 14), (editor.SelectionStart, editor.SelectionEnd));
        });
    }

    [TestMethod]
    public void UpAndDownKeepTheColumnAcrossSpacedParagraphsAndLineBreaks()
    {
        var document = new RichTextDocument("abcdef\nxy\nabcdef\u2028ghijkl");
        document.FormatParagraphs(0, document.Length, f => f with { SpaceBefore = 12, SpaceAfter = 8 });
        Run(document, (ui, editor) =>
        {
            editor.Select(4, 4);
            ui.Press(Key.ArrowDown);
            Assert.AreEqual(9, editor.Caret.Index, "the short paragraph ends at its end");
            ui.Press(Key.ArrowDown);
            Assert.AreEqual(14, editor.Caret.Index, "the column returns: the goal x is kept");
            ui.Press(Key.ArrowDown);
            Assert.AreEqual(21, editor.Caret.Index, "down moves past the line break to the next line of the paragraph");
            ui.Press(Key.ArrowUp);
            Assert.AreEqual(14, editor.Caret.Index);
            ui.Press(Key.ArrowUp);
            ui.Press(Key.ArrowUp);
            Assert.AreEqual(4, editor.Caret.Index);

            // The line break is a zero-width character at its line's end: the caret after it is on the next line.
            editor.Select(10, 10);
            ui.Press(Key.End);
            Assert.AreEqual(16, editor.Caret.Index, "End stops before the line break");
            ui.Press(Key.ArrowRight);
            Assert.AreEqual(17, editor.Caret.Index);
            Assert.IsTrue(editor.CaretBox(editor.Caret).Y > editor.CaretBox(new TextPosition(16)).Y, "after the break the caret is on the next line");
        });
    }

    [TestMethod]
    public void AnInlineObjectHasABoxAStopAndASelection()
    {
        var document = new RichTextDocument("ab");
        var image = new InlineImage("pic.png", "pic", new Size(40, 30));
        Run(document, (ui, editor) =>
        {
            editor.Select(1, 1);
            editor.InsertObject(image);
            Assert.AreEqual("a￼b", document.Text);
            ui.RunUntilIdle();
            Assert.IsTrue(editor.Layout.TryGetObjectRect(1, out Rect rect));
            Assert.AreEqual((40f, 30f), (rect.Width, rect.Height));
            Assert.AreEqual(2, editor.Caret.Index);

            ui.Press(Key.ArrowLeft);
            Assert.AreEqual(1, editor.Caret.Index, "the object is one stop");
            ui.Press(Key.ArrowRight, KeyModifiers.Shift);
            Assert.AreEqual((1, 2), (editor.SelectionStart, editor.SelectionEnd));
            Click(ui, At(editor, 3));
            Assert.AreEqual(3, editor.Caret.Index);
            editor.Select(2, 2);
            ui.Press(Key.Backspace);
            Assert.AreEqual("ab", document.Text);
            Assert.IsTrue(editor.CaretBox(editor.Caret).Height > 0);
        });
    }

    /// <summary>A document of <paramref name="before"/>, the object and <paramref name="after"/>, with nothing to undo.</summary>
    private static RichTextDocument Around(string before, InlineObject value, string after)
    {
        var document = new RichTextDocument();
        document.Load(new RichTextBuilder()
            .AppendText(before, CharacterFormat.Default)
            .AppendObject(value, CharacterFormat.Default)
            .AppendText(after, CharacterFormat.Default)
            .ToFragment());
        return document;
    }

    [TestMethod]
    public void AnObjectIsKnownBeforeLayoutAndALiteralReplacementCharacterIsText()
    {
        var image = new InlineImage("pic.png", "pic", new Size(40, 30));
        foreach (string beside in new[] { "\u0301", "\uFE0F", "\u200D" })
        {
            var source = new DocumentTextSource(Around("a", image, beside + "b"));
            Assert.AreEqual(2, TextBoundaries.NextGrapheme(source, 1), "the object alone");
            Assert.AreEqual(2, TextBoundaries.PreviousGrapheme(source, 3), "the mark alone");
            Assert.AreEqual((1, 2), TextBoundaries.WordAt(source, 1));
            var literal = new DocumentTextSource(new RichTextDocument("a\uFFFC" + beside + "b"));
            Assert.AreEqual(3, TextBoundaries.NextGrapheme(literal, 1), "a character keeps its mark");
        }
    }

    [TestMethod]
    public void DeletingBesideAnObjectTakesTheObjectOrTheMarkNotBoth()
    {
        var image = new InlineImage("pic.png", "pic", new Size(40, 30));
        RichTextDocument document = Around("a", image, "\u0301b");
        Run(document, (ui, editor) =>
        {
            ui.RunUntilIdle();
            editor.Select(3, 3);
            ui.Press(Key.Backspace);
            Assert.AreEqual("a\uFFFCb", document.Text);
            Assert.AreSame(image, document.GetFormatAt(1).Object);
            Assert.IsTrue(editor.Undo());
            ui.RunUntilIdle();
            editor.Select(1, 1);
            ui.Press(Key.Delete);
            Assert.AreEqual("a\u0301b", document.Text);
        });
    }

    [TestMethod]
    public void AScreenReaderReadsAnObjectAsItsAlternateTextInOnePlace()
    {
        var image = new InlineImage("pic.png", "a picture", new Size(40, 30));
        RichTextDocument document = Around("x\uFFFC", image, "\u0301y");
        Run(document, (ui, editor) =>
        {
            editor.Select(2, 3);
            ui.RunUntilIdle();
            AccessibleElement element = ui.AccessibleElementOf(editor)!;
            string read = string.Concat(element.Children.Where(e => e.Role == SemanticRole.TextRun).Select(e => e.Value));
            Assert.AreEqual("x\uFFFCa picture\u0301y", read, "the literal character stays as it is");
            Assert.AreEqual((2, 3), (element.SelectionAnchor, element.SelectionFocus));
        });
    }

    [TestMethod]
    public void ACancelledCompositionPutsBackTheObjectsItCoveredAndTheSelection()
    {
        var image = new InlineImage("pic.png", "pic", new Size(40, 30));
        RichTextDocument document = Around("a", image, "b");
        document.Insert(3, "c");
        Assert.IsTrue(document.Undo());
        Run(document, (ui, editor) =>
        {
            editor.Select(3, 1); // Backwards.
            ui.Window.CompositionStart();
            ui.Window.CompositionUpdate("ni", 2, 0);
            Assert.AreEqual("ani", document.Text);
            ui.Window.CompositionEnd();
            Assert.AreEqual("a\uFFFCb", document.Text);
            Assert.AreSame(image, document.GetFormatAt(1).Object);
            Assert.AreEqual((3, 1), (editor.Anchor, editor.Caret.Index));
            Assert.IsFalse(document.CanUndo, "nothing was edited");
            Assert.IsTrue(document.Redo(), "what was undone before can still be redone");
            Assert.AreEqual("a\uFFFCbc", document.Text);
            document.Verify();
        });
    }

    [TestMethod]
    public void AnAcceptedCompositionReplacesAnObjectInOneStep()
    {
        var image = new InlineImage("pic.png", "pic", new Size(40, 30));
        RichTextDocument document = Around("a", image, "b");
        Run(document, (ui, editor) =>
        {
            editor.Select(1, 2);
            ui.Window.CompositionStart();
            ui.Window.CompositionUpdate("ni", 2, 0);
            ui.Window.Type("你");
            ui.Window.CompositionEnd();
            Assert.AreEqual("a你b", document.Text);
            Assert.AreEqual(2, editor.Caret.Index);
            Assert.IsTrue(editor.Undo());
            Assert.AreEqual("a\uFFFCb", document.Text);
            Assert.AreSame(image, document.GetFormatAt(1).Object);
            Assert.IsFalse(document.CanUndo);
        });
    }

    [TestMethod]
    public void AcceptingTheCoveredTextUnchangedKeepsItsObject()
    {
        var image = new InlineImage("pic.png", "pic", new Size(40, 30));
        RichTextDocument document = Around("a", image, "b");
        Run(document, (ui, editor) =>
        {
            editor.Select(1, 3);
            ui.Window.CompositionStart();
            ui.Window.CompositionUpdate("\uFFFCb", 2, 0);
            ui.Window.Type("\uFFFCb");
            ui.Window.CompositionEnd();
            Assert.AreEqual("a\uFFFCb", document.Text);
            Assert.AreSame(image, document.GetFormatAt(1).Object);
            Assert.AreEqual((3, 3), (editor.Anchor, editor.Caret.Index));
            Assert.IsFalse(document.CanUndo);
        });
    }

    [TestMethod]
    public void AChangeFromElsewhereDuringACompositionLeavesTheCoveredObjectToUndo()
    {
        var image = new InlineImage("pic.png", "pic", new Size(40, 30));
        RichTextDocument document = Around("ab", image, "c");
        Run(document, (ui, editor) =>
        {
            // A format changed elsewhere keeps the composition; cancelling still brings the object back.
            editor.Select(2, 3);
            ui.Window.CompositionStart();
            ui.Window.CompositionUpdate("ni", 2, 0);
            document.ApplyCharacterFormat(0, 1, CharacterProperties.Bold, FormatEffect.On);
            ui.Window.CompositionEnd();
            Assert.AreEqual("ab\uFFFCc", document.Text);
            Assert.AreSame(image, document.GetFormatAt(2).Object);
            Assert.IsTrue(document.GetFormatAt(0).Bold);
            while (document.CanUndo)
                document.Undo();
            Assert.AreEqual("ab\uFFFCc", document.Text);
            Assert.AreSame(image, document.GetFormatAt(2).Object);
            Assert.IsFalse(document.GetFormatAt(0).Bold);

            // Text changed elsewhere ends it: what it showed is a step of its own, over the object, before the change.
            editor.Select(2, 3);
            ui.Window.CompositionStart();
            ui.Window.CompositionUpdate("ni", 2, 0);
            document.Insert(5, "y");
            document.Insert(0, "x");
            ui.Window.CompositionEnd();
            Assert.AreEqual("xabnicy", document.Text);
            Assert.IsTrue(document.Undo() && document.Undo());
            Assert.AreEqual("abnic", document.Text);
            Assert.IsTrue(document.Undo());
            Assert.AreEqual("ab\uFFFCc", document.Text);
            Assert.AreSame(image, document.GetFormatAt(2).Object);
            Assert.IsFalse(document.CanUndo);
            while (document.CanRedo)
                document.Redo();
            Assert.AreEqual("xabnicy", document.Text);
            document.Verify();
        });
    }

    [TestMethod]
    public void ResettingTheDocumentDuringACompositionEndsIt()
    {
        var image = new InlineImage("pic.png", "pic", new Size(40, 30));
        RichTextDocument document = Around("a", image, "b");
        Run(document, (ui, editor) =>
        {
            editor.Select(1, 2);
            ui.Window.CompositionStart();
            ui.Window.CompositionUpdate("ni", 2, 0);
            document.Load(RichTextFragment.FromText("new"));
            Assert.IsNull(document.Composition);
            ui.Window.CompositionEnd();
            Assert.AreEqual("new", document.Text, "nothing covered before comes back");
            Assert.IsFalse(document.CanUndo);
        });
    }

    [TestMethod]
    public void RightToLeftTextPutsTheStartOnTheRightAndArrowsFollowTheVisualOrder()
    {
        var document = new RichTextDocument("שלוםאבג");
        Run(document, (ui, editor) =>
        {
            ui.RunUntilIdle();
            Assert.IsTrue(editor.CaretBox(new TextPosition(0)).X > editor.CaretBox(new TextPosition(document.Length)).X, "a right-to-left paragraph starts at the right");
            editor.Select(0, 0);
            ui.Press(Key.ArrowLeft);
            Assert.AreEqual(1, editor.Caret.Index, "left moves on in right-to-left text");
            ui.Press(Key.ArrowRight);
            Assert.AreEqual(0, editor.Caret.Index);
        });
    }

    [TestMethod]
    public void AnInterfaceInRightToLeftMirrorsTheLayout()
    {
        var document = new RichTextDocument("...");
        RichTextNode? editor = null;
        TestApp.Run(() => editor = RichEditBox(document).AccessibleName("Text"), ui =>
        {
            ui.Direction = LayoutDirection.RightToLeft;
            ui.RunUntilIdle();
            Assert.IsTrue(editor!.CaretBox(new TextPosition(0)).X > editor.CaretBox(new TextPosition(3)).X);
        });
    }

    [TestMethod]
    public void TheToolbarFormatsTheSelectionAndShowsItsState()
    {
        var document = new RichTextDocument("one two");
        RichTextNode? editor = null;
        TestApp.Run(() =>
        {
            ColumnLayout column = RichTextEditor(document, out editor);
            editor.AccessibleName("Text");
            return column;
        }, ui =>
        {
            editor!.Select(0, 3);
            ui.Click(ui.FindByRole(SemanticRole.Button, "Bold"));
            Assert.IsTrue(document.GetFormatAt(1).Bold);
            Assert.IsFalse(document.GetFormatAt(5).Bold);
            Assert.AreSame(editor, ui.FocusedNode, "the editor keeps the keyboard");
            Assert.AreEqual(true, ui.FindAccessible(SemanticRole.Button, "Bold").Toggled);

            ui.Click(ui.FindByRole(SemanticRole.Button, "Bulleted list"));
            Assert.AreEqual(ListKind.Bullet, document.GetParagraphFormat(0).List);
            ui.Click(ui.FindByRole(SemanticRole.Button, "Center"));
            Assert.AreEqual(ParagraphAlignment.Center, document.GetParagraphFormat(0).Alignment);
            ui.Click(ui.FindByRole(SemanticRole.Button, "Undo"));
            Assert.AreEqual(ParagraphAlignment.Start, document.GetParagraphFormat(0).Alignment);
            ui.Audit();
        });
    }

    [TestMethod]
    public void PastingTakesTheClipboardsHtmlAndFallsBackToItsText()
    {
        var document = new RichTextDocument("");
        Run(document, (ui, editor) =>
        {
            var content = new ClipboardContent("plain fallback");
            content.Set("text/html", "<html><head><meta charset=\"utf-8\"><style>b{color:red}</style></head><body><!--StartFragment--><b>bold</b> text<!--EndFragment--></body></html>");
            ui.Platform.TestClipboard.SetContentAsync(content).AsTask().Wait();
            ui.PressShortcut(Key.FromCodePoint('v'));
            ui.RunUntilIdle();
            Assert.AreEqual("bold text", document.Text);
            Assert.IsTrue(document.GetFormatAt(0).Bold);

            ui.Platform.TestClipboard.Text = "just text";
            ui.PressShortcut(Key.FromCodePoint('v'));
            ui.RunUntilIdle();
            StringAssert.EndsWith(document.Text, "just text");
        });
    }

    [TestMethod]
    public void CopyThenPasteKeepsTheFormatsThroughTheClipboard()
    {
        var document = new RichTextDocument("ab");
        document.ApplyCharacterFormat(0, 1, CharacterProperties.Italic, FormatEffect.On);
        Run(document, (ui, editor) =>
        {
            editor.Select(0, 2);
            ui.PressShortcut(Key.FromCodePoint('c'));
            ui.RunUntilIdle();
            editor.Select(2, 2);
            ui.PressShortcut(Key.FromCodePoint('v'));
            ui.RunUntilIdle();
            Assert.AreEqual("abab", document.Text);
            Assert.IsTrue(document.GetFormatAt(2).Italic);
            Assert.IsFalse(document.GetFormatAt(3).Italic);
        });
    }

    [TestMethod]
    public void TheStartAndEndAlignmentIconsTradePlacesInRightToLeftLayout()
    {
        var document = new RichTextDocument("...");
        RichTextNode? editor = null;
        TestApp.Run(() =>
        {
            ColumnLayout column = RichTextEditor(document, out editor);
            editor.AccessibleName("Text");
            return column;
        }, ui =>
        {
            VectorPath? IconOf(string name) => (ui.FindByRole(SemanticRole.Button, name).Children[0] as IconNode)?.IconPath;
            ui.RunUntilIdle();
            Assert.AreSame(FluentIcons.TextAlignLeft16Regular, IconOf("Align to start"));
            ui.Direction = LayoutDirection.RightToLeft;
            ui.RunUntilIdle();
            ui.RunUntilIdle();
            Assert.AreSame(FluentIcons.TextAlignRight16Regular, IconOf("Align to start"));
            Assert.AreSame(FluentIcons.TextAlignLeft16Regular, IconOf("Align to end"));
        });
    }

    [TestMethod]
    public void ThemesColourTheBoxAndTheSelection()
    {
        var document = new RichTextDocument("abc");
        Run(document, (ui, editor) =>
        {
            editor.Select(0, 3);
            foreach (ThemeMode mode in new[] { ThemeMode.Light, ThemeMode.Dark, ThemeMode.HighContrast })
            {
                ui.SetThemeMode(mode);
                ui.RunAnimations();
                Image image = ui.Capture();
                Theme theme = editor.WindowHost!.Theme;
                Pixel background = image[600, 300];
                if (mode == ThemeMode.Dark)
                    Assert.IsTrue(background.R < 64 && background.G < 64 && background.B < 64, $"{mode} background {background}");
                else
                    Assert.IsTrue(Pixel.Distance(background, Pixel.Of(theme.Get(RichTextTokens.Background))) < 8, $"{mode} background {background}");
                Point selected = At(editor, 1);
                Assert.IsTrue(Pixel.Distance(image[(int)selected.X + 2, (int)selected.Y + 8], Pixel.Of(theme.Get(RichTextTokens.Selection))) < 24, $"{mode} selection");
            }

            ui.Audit();
        });
    }

    [TestMethod]
    public void SteadyFramesAllocateNothing()
    {
        var document = new RichTextDocument("one two three\nfour five six\nseven");
        document.ApplyCharacterFormat(4, 7, CharacterProperties.Bold, FormatEffect.On);
        Run(document, (ui, editor) =>
        {
            editor.Select(5, 5);
            ui.RunUntilIdle();
            void Frame(int i)
            {
                // The caret blinks; the pointer hovers; the text repaints unchanged.
                ui.AdvanceTime(TimeSpan.FromMilliseconds(250));
                ui.Window.Move(At(editor, i % 10), KeyModifiers.None);
                editor.InvalidatePaint();
                ui.RunUntilIdle();
            }

            for (int i = 0; i < 8; i++)
                Frame(i);
            Allocations.AssertNone(8, Frame);
        });
    }
}
