using Fuju.Accessibility;
using Fuju.Graphics;
using Fuju.Input;
using Fuju.Platform;
using Fuju.Testing;
using static Fuju.Editor.EditorUI;

namespace Fuju.Editor.Tests;

/// <summary>What an input method composes shows in its own editor; the document holds accepted text alone.</summary>
[TestClass]
[DoNotParallelize]
public sealed class CompositionTests
{
    private static void Run(CodeDocument document, Action<UITest, CodeEditorNode> script, Func<CodeEditorNode, CodeEditorNode>? setup = null)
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
        });
    }

    private static string Shown(CodeEditorNode editor) => ((ITextInputTarget)editor).ReadText(0, int.MaxValue);

    [TestMethod]
    public void AnEditElsewhereMovesTheCompositionWithTheText()
    {
        var document = new CodeDocument("local");
        Run(document, (ui, editor) =>
        {
            editor.Select(5, 5);
            ui.Window.CompositionStart();
            ui.Window.CompositionUpdate("ni", 2, 0);
            document.Insert(0, "REMOTE ");
            Assert.AreEqual("REMOTE localni", Shown(editor));
            document.Insert(0, "1\n2\n");
            document.Insert(document.Length, "\nend");
            ui.Window.CompositionUpdate("ni hao", 6, 0);
            Assert.AreEqual("1\n2\nREMOTE localni hao\nend", Shown(editor));
            Assert.AreEqual("1\n2\nREMOTE local\nend", document.Text);
            document.Replace(0, 4, "");
            ui.RunUntilIdle();
            ui.Window.Type("你好");
            ui.Window.CompositionEnd();
            Assert.AreEqual("REMOTE local你好\nend", document.Text);
            Assert.AreEqual(EditorSelection.At(14), editor.Selection);
        });
    }

    [TestMethod]
    public void TheDocumentItsReadersAndOtherEditorsSeeAcceptedTextAlone()
    {
        var document = new CodeDocument("ab\ncd");
        CodeEditorNode? editor = null, other = null;
        TestApp.Run(() => UI.Column((editor = CodeEditor(document)).Height(200), (other = CodeEditor(document)).Height(200)), ui =>
        {
            int changes = 0;
            document.TextChanged += _ => changes++;
            ui.Focus(editor!);
            editor!.Select(1, 4); // Over the line break.
            ui.Window.CompositionStart();
            ui.Window.CompositionUpdate("ni", 2, 0);
            ui.RunUntilIdle();
            Assert.AreEqual("anid", Shown(editor));
            Assert.AreEqual("ab\ncd", Shown(other!));
            Assert.AreEqual("ab\ncd", document.Text);
            Assert.AreEqual(new EditorSelection(1, 4), editor.Selection, "The document's text to be replaced.");
            TextInputContent content = ((ITextInputTarget)editor).Content;
            Assert.AreEqual((4, 3, 3, 1, 2), (content.Length, content.Anchor, content.Caret, content.CompositionStart, content.CompositionLength));
            Assert.AreEqual(0, changes);
            ui.Window.Type("你");
            ui.Window.CompositionEnd();
            Assert.AreEqual(1, changes);
            Assert.AreEqual("a你d", document.Text);
            Assert.IsTrue(document.Undo());
            Assert.AreEqual("ab\ncd", document.Text);
            Assert.IsFalse(document.CanUndo);
        });
    }

    [TestMethod]
    public void AnUndoElsewhereGoesOnAndAChangeOfTheTextToReplaceEndsTheComposition()
    {
        var document = new CodeDocument("one two");
        document.Insert(0, "zero ");
        Run(document, (ui, editor) =>
        {
            editor.Select(9, 12); // "two"
            ui.Window.CompositionStart();
            ui.Window.CompositionUpdate("er", 2, 0);
            Assert.IsTrue(document.Undo());
            Assert.AreEqual("one two", document.Text);
            Assert.AreEqual("one er", Shown(editor));
            document.Insert(4, "x "); // Where the replaced text starts: before it.
            Assert.AreEqual("one x er", Shown(editor));
            document.Replace(7, 8, "W");
            Assert.AreEqual("one x tWo", Shown(editor));
            Assert.AreEqual(-1, ((ITextInputTarget)editor).Content.CompositionStart);
            ui.Window.CompositionEnd();
            Assert.AreEqual("one x tWo", document.Text);

            ui.Window.CompositionStart();
            ui.Window.CompositionUpdate("er", 2, 0);
            document.Text = "new";
            ui.Window.CompositionEnd();
            Assert.AreEqual("new", Shown(editor));
            Assert.AreEqual("new", document.Text);
        });
    }

    [TestMethod]
    public void AcceptedTextGoesToEveryCaretAndIsAStepOfItsOwn()
    {
        var document = new CodeDocument("a\nb\nc");
        Run(document, (ui, editor) =>
        {
            editor.Model.SetSelections([EditorSelection.At(1), EditorSelection.At(3), EditorSelection.At(5)], 1);
            for (int i = 0; i < 2; i++)
            {
                ui.Window.CompositionStart();
                ui.Window.CompositionUpdate("ni", 2, 0);
                ui.RunUntilIdle();
                Assert.AreEqual(i == 0 ? "a\nbni\nc" : "a你\nb你ni\nc你", Shown(editor));
                ui.Window.Type("你");
                ui.Window.CompositionEnd();
            }

            Assert.AreEqual("a你你\nb你你\nc你你", document.Text);
            Assert.HasCount(3, editor.Selections);
            ui.PressShortcut('z');
            Assert.AreEqual("a你\nb你\nc你", document.Text);
            ui.Window.CompositionStart();
            ui.Window.CompositionUpdate("ni", 2, 0);
            ui.Window.CompositionEnd();
            Assert.HasCount(3, editor.Selections);
            Assert.AreEqual("a你\nb你\nc你", document.Text);
        });
    }

    [TestMethod]
    public void AcceptedTextStaysInsideABracketPairThatIsTypedOver()
    {
        var document = new CodeDocument();
        Run(document, (ui, editor) =>
        {
            ui.Type("f(");
            ui.Window.CompositionStart();
            ui.Window.CompositionUpdate("ni", 2, 0);
            ui.Window.Type("你");
            ui.Window.CompositionEnd();
            ui.Type(")");
            Assert.AreEqual("f(你)", document.Text);
            Assert.AreEqual(EditorSelection.At(4), editor.Selection);
        }, e => e.Language(SyntaxLanguage.CSharp));
    }

    [TestMethod]
    public void WhatIsMarkedInTheTextKeepsItsPlaceAroundTheComposition()
    {
        var document = new CodeDocument("ab cd\nef");
        Run(document, (ui, editor) =>
        {
            document.TrySetDiagnostics("check", document.Version, [new(3, 5, TextAnnotationKind.Error, "cd"), new(6, 8, TextAnnotationKind.Warning, "ef")]);
            ui.RunUntilIdle();
            float[] before = Waves(ui);
            editor.Select(2, 2);
            ui.Window.CompositionStart();
            ui.Window.CompositionUpdate("ni", 2, 0);
            ui.RunUntilIdle();
            float[] composing = Waves(ui);
            Assert.HasCount(2, composing);
            Assert.AreEqual(before[0] + 14, composing[0], 0.01f, "Two characters are composed before it.");
            Assert.AreEqual(before[1], composing[1], 0.01f);
            Assert.AreEqual(3, document.Diagnostics[0].Start);
            Rect caret = ((ITextInputTarget)editor).CaretBounds;
            Rect at = ((ITextInputTarget)editor).TextBounds(4, 0);
            Assert.AreEqual(at.X, caret.X, 0.01f);
            Assert.AreEqual(4, ((ITextInputTarget)editor).HitTestText(new Point(caret.X + 1, caret.Y + 5)));
        });

        static float[] Waves(UITest ui)
        {
            var waves = new List<float>();
            foreach (var line in ui.Scene.Underlines)
            {
                if (line.Wavy != 0)
                    waves.Add(line.Bounds.X);
            }

            return [.. waves];
        }
    }

    [TestMethod]
    public void AnEditThatIsNotTheInputMethodsKeepsWhatWasComposed()
    {
        var document = new CodeDocument("ab");
        Run(document, (ui, editor) =>
        {
            editor.Select(1, 1);
            ui.Window.CompositionStart();
            ui.Window.CompositionUpdate("ni", 2, 0);
            ((ITextInputTarget)editor).ReplaceText(3, 1, "c"); // In the text shown: "b".
            Assert.AreEqual("anic", document.Text);
            editor.Select(1, 1);
            ui.Window.CompositionStart();
            ui.Window.CompositionUpdate("X", 1, 0);
            editor.Select(4, 4); // The document's end, which what was composed moves.
            Assert.AreEqual("aXnic", document.Text);
            Assert.AreEqual(EditorSelection.At(5), editor.Selection);
        });
    }
}
