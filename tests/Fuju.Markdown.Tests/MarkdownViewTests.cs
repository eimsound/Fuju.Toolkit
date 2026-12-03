using System.Text;
using Fuju.Accessibility;
using Fuju.Animation;
using Fuju.Platform;
using Fuju.Testing;
using static Fuju.UI;

namespace Fuju.Markdown.Tests;

[TestClass]
public sealed class MarkdownViewTests
{
    private const string Document = """
        # Title

        Some *em* **strong** `code` [link](https://example.test/a) end.

        - one
        - two

        3. three
        4. four

        > quoted

        | a | b |
        |---|---|
        | c | d |

        ```cs
        var x = 1;
        ```

        ---
        """;

    [TestMethod]
    public void ADocumentShowsEachKindOfBlock()
    {
        using var ui = UITest.Mount(() => MarkdownUI.Markdown(Document));

        Assert.AreEqual(1, ui.AccessibleElementOf(ui.FindByText("Title"))!.Level, "the heading is a heading of level 1");

        TextNode paragraph = ui.FindByText("Some em strong code link end.");
        TextSpan[] spans = paragraph.Spans.ToArray();
        Assert.AreEqual("Some |em| |strong| |code| |link| end.", string.Join("|", spans.Select(s => s.Text)));
        Assert.IsTrue(spans[1].IsItalic);
        Assert.IsGreaterThan(400, spans[3].Weight);
        Assert.IsGreaterThan(0f, spans[5].BackgroundCornerRadius, "inline code has its box");
        Assert.IsInstanceOfType<HyperlinkSpan>(spans[7]);
        Assert.IsNull(spans[0].IsItalic);
        Assert.AreEqual(0, spans[0].Weight);

        Assert.HasCount(2, ui.FindAll<TextNode>().Where(t => t.Content == "•").ToList());
        ui.FindByText("3."); // An ordered list numbers from its start.
        ui.FindByText("4.");
        ui.FindByText("quoted");
        foreach (string cell in new[] { "a", "b", "c", "d" })
            ui.FindByText(cell);
        ui.FindByText("var x = 1;");
        ui.FindByText("cs");
        ui.Find<SeparatorNode>();
    }

    [TestMethod]
    public void TextStreamedIntoAParagraphKeepsItsNodeAndItsSpans()
    {
        var text = new Signal<string>("# Head\n\nHello");
        using var ui = UITest.Mount(() => MarkdownUI.Markdown(() => text.Value, () => true));
        TextNode heading = ui.FindByText("Head");
        TextNode paragraph = ui.FindByText("Hello");
        TextSpan first = paragraph.Spans[0];

        Stream(ui, text, " **wor");
        Assert.AreSame(paragraph, ui.FindByText("Hello wor"));
        Assert.AreSame(first, paragraph.Spans[0], "the plain text before grows in its span");
        TextSpan bold = paragraph.Spans[1];
        Assert.AreEqual("wor", bold.Text);
        Assert.IsGreaterThan(400, bold.Weight, "unclosed strong emphasis shows as bold while streaming");

        Stream(ui, text, "ld** again");
        Assert.AreSame(paragraph, ui.FindByText("Hello world again"));
        Assert.AreSame(first, paragraph.Spans[0]);
        Assert.AreSame(bold, paragraph.Spans[1], "the bold text grows in its span");
        Assert.AreEqual("world", bold.Text);

        Stream(ui, text, "\n\nNext");
        Assert.AreSame(heading, ui.FindByText("Head"), "earlier blocks keep their nodes when a block starts");
        Assert.AreSame(paragraph, ui.FindByText("Hello world again"));
        ui.FindByText("Next");
    }

    [TestMethod]
    public void WhenStreamingEndsTheTextShowsAsItWouldHaveWhole()
    {
        const string Text = "Some **bold\n\n--\n\n| a |";
        var text = new Signal<string>("Some **bold");
        var streaming = new Signal<bool>(true);
        string streamed;
        using (var ui = UITest.Mount(() => MarkdownUI.Markdown(() => text.Value, () => streaming.Value)))
        {
            Assert.IsGreaterThan(400, ui.FindByText("Some bold").Spans[1].Weight, "the last paragraph's open emphasis shows as it will most likely end");

            Stream(ui, text, "\n\n--");
            Assert.IsEmpty(ui.FindAllContainingText("--"), "a line of block markers waits for its line break");

            Stream(ui, text, "\n\n| a |");
            ui.FindByText("--");
            ui.FindByText("Some **bold");
            Assert.IsEmpty(ui.FindAllContainingText("|"), "a line that may be a table's header waits");

            streaming.Value = false;
            ui.RunUntilIdle();
            ui.FindByText("| a |");
            streamed = Describe(ui);
        }

        Assert.AreEqual(DescribeWhole(Text), streamed);
    }

    [TestMethod]
    public void TextStreamedInIsRevealedButTheFirstTextAndChangesNotStreamedAreNot()
    {
        var text = new Signal<string>("Hello");
        var streaming = new Signal<bool>(true);
        TextEffect fade = TextEffects.Fade(Motion.Milliseconds(200), TimeSpan.Zero, TextEffectUnit.Cluster);
        using var ui = UITest.Mount(() => MarkdownUI.Markdown(() => text.Value, () => streaming.Value).Reveal(fade));
        TextNode paragraph = ui.FindByText("Hello");
        Assert.IsFalse(paragraph.HasActiveEffects, "the text shown first is not revealed");

        Stream(ui, text, " world");
        Assert.IsTrue(paragraph.HasActiveEffects, "text streamed in is revealed");
        ui.RunAnimations();
        Assert.IsFalse(paragraph.HasActiveEffects);

        Stream(ui, text, "\n\n```\nlet a;\n");
        TextNode code = ui.FindByText("let a;");
        Assert.IsTrue(code.HasActiveEffects, "so is code");
        ui.RunAnimations();
        Stream(ui, text, "let b;\n```\n");
        Assert.AreSame(code, ui.FindByText("let a;\nlet b;"));
        Assert.IsTrue(code.HasActiveEffects);
        ui.RunAnimations();

        streaming.Value = false;
        text.Value = text.Value.Replace("Hello world", "Hello world, edited", StringComparison.Ordinal);
        ui.RunUntilIdle();
        Assert.AreSame(paragraph, ui.FindByText("Hello world, edited"));
        Assert.IsFalse(paragraph.HasActiveEffects, "text changed while not streaming is not revealed");
    }

    [TestMethod]
    public void SmoothPacingLetsStreamedTextOutAsTimePasses()
    {
        string burst = " " + new string('x', 99);
        var text = new Signal<string>("Start");
        var streaming = new Signal<bool>(true);
        using var ui = UITest.Mount(() =>
            MarkdownUI.Markdown(() => text.Value, () => streaming.Value).Pacing(MarkdownPacing.Smooth(100, TimeSpan.FromSeconds(10))));
        TextNode paragraph = ui.FindByText("Start");

        Stream(ui, text, burst);
        Assert.AreEqual("Start", paragraph.Content, "the burst waits for time to pass");
        ui.AdvanceTime(TimeSpan.FromMilliseconds(500));
        int shown = paragraph.Content.Length - "Start".Length;
        Assert.IsTrue(shown is >= 40 and <= 55, $"half a second at 100 a second lets out about 50 characters, not {shown}");

        streaming.Value = false;
        ui.RunUntilIdle();
        Assert.AreNotEqual("Start" + burst, paragraph.Content, "what is left still flows out when streaming ends");
        ui.AdvanceTime(TimeSpan.FromSeconds(1));
        Assert.AreEqual("Start" + burst, paragraph.Content);
    }

    [TestMethod]
    public void SmoothPacingFallsNoFurtherBehindThanItsLag()
    {
        string burst = " " + new string('x', 99);
        var text = new Signal<string>("Start");
        using var ui = UITest.Mount(() =>
            MarkdownUI.Markdown(() => text.Value, () => true).Pacing(MarkdownPacing.Smooth(10, TimeSpan.FromMilliseconds(500))));
        TextNode paragraph = ui.FindByText("Start");

        Stream(ui, text, burst);
        ui.AdvanceTime(TimeSpan.FromMilliseconds(600));
        Assert.AreEqual("Start" + burst, paragraph.Content, "at 10 a second the burst would take 10 s; the lag allows half of one");
    }

    [TestMethod]
    public void SmoothPacingStopsAskingForFramesOnceTheTextIsOut()
    {
        var text = new Signal<string>("Start");
        using var ui = UITest.Mount(() =>
            MarkdownUI.Markdown(() => text.Value, () => true).Pacing(MarkdownPacing.Smooth(100)));
        TextNode paragraph = ui.FindByText("Start");

        Stream(ui, text, " and more");
        ui.RunAnimations(TimeSpan.FromSeconds(5));
        Assert.AreEqual("Start and more", paragraph.Content);
        Assert.IsFalse(ui.Host.Clock.IsRunning, "waiting for more text runs no frames");

        Stream(ui, text, " still");
        Assert.IsTrue(ui.Host.Clock.IsRunning);
        ui.RunAnimations(TimeSpan.FromSeconds(5));
        Assert.AreEqual("Start and more still", paragraph.Content);
    }

    [TestMethod]
    public void CopyingTheWholeDocumentGivesItsTextHtmlAndMarkdown()
    {
        const string Text = "# Title\n\nSome **bold** text.";
        using var ui = UITest.Mount(() => MarkdownUI.Markdown(Text));

        ui.Click(ui.FindByText("Some bold text."));
        ui.PressShortcut('a');
        ui.PressShortcut('c');

        TestClipboard clipboard = ui.Platform.TestClipboard;
        Assert.AreEqual("Title\nSome bold text.", clipboard.Text, "the text as shown");
        Assert.AreEqual("<h1>Title</h1>\n<p>Some <strong>bold</strong> text.</p>\n", clipboard.GetFormat("text/html"));
        Assert.AreEqual(Text, clipboard.GetFormat("text/markdown"));
    }

    [TestMethod]
    public void ACodeBlocksButtonCopiesItsCode()
    {
        using var ui = UITest.Mount(() => MarkdownUI.Markdown("Before\n\n```\nfirst\nsecond\n```"));

        ui.Click(ui.FindByText("Copy"));
        Assert.AreEqual("first\nsecond", ui.Platform.TestClipboard.Text);
    }

    [TestMethod]
    public void ClickingALinkGivesItsDestination()
    {
        var clicked = new List<string>();
        using var ui = UITest.Mount(() => MarkdownUI.Markdown("See [the docs](https://example.test/a&amp;b) now.").OnLinkClick(clicked.Add));

        ui.Click(ui.FindAccessible(SemanticRole.Link, "the docs").Node!);
        CollectionAssert.AreEqual(new[] { "https://example.test/a&b" }, clicked);
    }

    [TestMethod]
    public void WithoutAHandlerALinkOpensInTheSystemsProgram()
    {
        using var ui = UITest.Mount(() => MarkdownUI.Markdown("See [the docs](https://example.test/docs) and [this](javascript:alert(1))."));

        ui.Click(ui.FindAccessible(SemanticRole.Link, "the docs").Node!);
        ui.Click(ui.FindAccessible(SemanticRole.Link, "this").Node!);
        CollectionAssert.AreEqual(new[] { new Uri("https://example.test/docs") }, ui.Platform.OpenedUris);
    }

    [TestMethod]
    public void ALinkStillArrivingIsNoLinkUntilItsDestinationEnds()
    {
        var text = new Signal<string>("See [the docs](https://exam");
        using var ui = UITest.Mount(() => MarkdownUI.Markdown(() => text.Value, () => true));
        Assert.IsEmpty(Links(ui));
        ui.FindByText("See the docs");

        Stream(ui, text, "ple.test) now");
        Assert.HasCount(1, Links(ui));
        ui.FindByText("See the docs now");
    }

    [TestMethod]
    public void ATaskItemsCheckBoxShowsTheTextAndTogglingAsksTheApplication()
    {
        var text = new Signal<string>("- [x] done\n- [ ] todo");
        var toggles = new List<bool>();
        using var ui = UITest.Mount(() => MarkdownUI.Markdown(() => text.Value).OnTaskToggle((item, value) =>
        {
            toggles.Add(value);
            string current = text.Value;
            int marker = item.TaskMarkerStart;
            text.Value = current[..(marker + 1)] + (value ? 'x' : ' ') + current[(marker + 2)..];
        }));
        List<AccessibleElement> boxes = CheckBoxes(ui);
        Assert.HasCount(2, boxes);
        Assert.IsTrue(boxes[0].Toggled);
        Assert.IsFalse(boxes[1].Toggled);
        Assert.IsFalse(boxes[1].IsDisabled);
        Assert.IsEmpty(ui.FindAllContainingText("•"), "a task item shows its check box in place of a bullet");

        ui.Click(boxes[1].Node!);
        Assert.HasCount(1, toggles);
        Assert.IsTrue(toggles[0]);
        Assert.AreEqual("- [x] done\n- [x] todo", text.Value);
        Assert.IsTrue(CheckBoxes(ui)[1].Toggled, "the box follows the text the application changed");

        ui.Click(CheckBoxes(ui)[0].Node!);
        Assert.IsFalse(toggles[1]);
        Assert.IsFalse(CheckBoxes(ui)[0].Toggled);
    }

    [TestMethod]
    public void AnImageIsTheFactorysNodeOrItsDescription()
    {
        var asked = new List<string>();
        using (var ui = UITest.Mount(() => MarkdownUI.Markdown("Look: ![a *cat*](cat.png) here").Images((url, alt) =>
               {
                   asked.Add(url + " " + alt);
                   return Stack().Width(20).Height(20).TestId("image");
               })))
        {
            Node image = ui.FindByTestId("image");
            TextNode paragraph = ui.Find<TextNode>(t => t.Content.StartsWith("Look", StringComparison.Ordinal));
            Assert.AreSame(image, paragraph.Spans.ToArray().OfType<InlineObjectSpan>().Single().ObjectNode);
            CollectionAssert.AreEqual(new[] { "cat.png a cat" }, asked);
        }

        using (var ui = UITest.Mount(() => MarkdownUI.Markdown("Look: ![a *cat*](cat.png) here").Images((_, _) => null)))
            ui.FindByText("Look: a cat here");

        using (var ui = UITest.Mount(() => MarkdownUI.Markdown("Look: ![a *cat*](cat.png) here")))
            ui.FindByText("Look: a cat here");
    }

    [TestMethod]
    public void ARendererThatTakesOverWhenTheBlockIsDoneReplacesTheBuiltInView()
    {
        var text = new Signal<string>("```\ncode");
        using var ui = UITest.Mount(() => MarkdownUI.Markdown(() => text.Value, () => true)
            .Render<CodeBlock>(block => block.IsClosed ? Text("done: " + block.Code.TrimEnd()) : null));
        ui.FindByText("code");
        ui.FindByText("Copy");

        Stream(ui, text, "\n```\n");
        ui.FindByText("done: code");
        Assert.IsNull(ui.TryFind(n => n is TextNode { Content: "Copy" or "code" }));
    }

    [TestMethod]
    public void TextReplacedByUnrelatedTextShowsOnlyTheNewText()
    {
        const string Other = "- x\n- y\n\nAfter";
        var text = new Signal<string>(Document);
        var streaming = new Signal<bool>(false);
        string replaced, streamed;
        using (var ui = UITest.Mount(() => MarkdownUI.Markdown(() => text.Value, () => streaming.Value)))
        {
            text.Value = Other;
            ui.RunUntilIdle();
            replaced = Describe(ui);
            Assert.IsNull(ui.TryFind(n => n is SeparatorNode));
            Assert.IsEmpty(Links(ui));

            // As when a chat shows its next answer in the same view.
            streaming.Value = true;
            text.Value = Document[..^5];
            ui.RunUntilIdle();
            text.Value = Other;
            ui.RunUntilIdle();
            streaming.Value = false;
            ui.RunUntilIdle();
            streamed = Describe(ui);
        }

        string whole = DescribeWhole(Other);
        Assert.AreEqual(whole, replaced);
        Assert.AreEqual(whole, streamed);
    }

    [TestMethod]
    public void TextReplacedWhilePacedShowsOnlyTheNewText()
    {
        var text = new Signal<string>("First paragraph");
        using var ui = UITest.Mount(() =>
            MarkdownUI.Markdown(() => text.Value, () => true).Pacing(MarkdownPacing.Smooth(1000, TimeSpan.FromSeconds(1))));

        text.Value = "Other";
        ui.RunUntilIdle();
        Assert.IsEmpty(ui.FindAllContainingText("First"), "text taken back goes at once");
        ui.AdvanceTime(TimeSpan.FromMilliseconds(100));
        ui.FindByText("Other");
    }

    [TestMethod]
    public void StreamingADocumentACharacterAtATimeEndsAsShowingItWhole()
    {
        const string Whole = Document + """


            - [ ] task
            - [x] done
              - nested

            | h1 | h2 |
            |:---|---:|
            | 1 | 2 |
            | 3 | 4 |

            The *end*, with ![an image](i.png), <b>html</b> and ~~struck~~ text.

            A setext heading
            ----------------

            <div>
            block
            </div>
            """;
        var text = new Signal<string>("");
        var streaming = new Signal<bool>(true);
        string streamed;
        using (var ui = UITest.Mount(() => MarkdownUI.Markdown(() => text.Value, () => streaming.Value)))
        {
            for (int i = 1; i <= Whole.Length; i++)
            {
                text.Value = Whole[..i];
                ui.RunUntilIdle();
            }

            streaming.Value = false;
            ui.RunUntilIdle();
            streamed = Describe(ui);
        }

        Assert.AreEqual(DescribeWhole(Whole), streamed);
    }

    [TestMethod]
    public void ATableStreamedRowByRowKeepsTheCellsItHas()
    {
        var text = new Signal<string>("| a | b |\n|---|---|\n| c | d |\n");
        using var ui = UITest.Mount(() => MarkdownUI.Markdown(() => text.Value, () => true));
        TextNode a = ui.FindByText("a");
        TextNode d = ui.FindByText("d");

        Stream(ui, text, "| e | f");
        Assert.AreSame(a, ui.FindByText("a"));
        Assert.AreSame(d, ui.FindByText("d"));
        TextNode f = ui.FindByText("f");

        Stream(ui, text, "ff |\n");
        Assert.AreSame(f, ui.FindByText("fff"), "a cell being streamed keeps its node");
    }

    [TestMethod]
    public void CopyingPartOfTheDocumentGivesTheMarkdownOfTheBlocksItTouches()
    {
        const string Text = "First paragraph.\n\n- second\n- third\n\nFourth paragraph.";
        using var ui = UITest.Mount(() => MarkdownUI.Markdown(Text));

        ui.Drag(ui.FindByText("second"), ui.FindByText("third"));
        ui.PressShortcut('c');

        TestClipboard clipboard = ui.Platform.TestClipboard;
        Assert.IsFalse(string.IsNullOrEmpty(clipboard.Text));
        Assert.DoesNotContain("First", clipboard.Text);
        Assert.AreEqual("- second\n- third", clipboard.GetFormat("text/markdown"));
        Assert.AreEqual("<ul>\n<li>second</li>\n<li>third</li>\n</ul>\n", clipboard.GetFormat("text/html"));
    }

    [TestMethod]
    public void AnImageStillArrivingIsNotAskedFor()
    {
        var asked = new List<string>();
        var text = new Signal<string>("![a cat](https://example.test/ca");
        using var ui = UITest.Mount(() => MarkdownUI.Markdown(() => text.Value, () => true).Images((url, _) =>
        {
            asked.Add(url);
            return Stack().Width(20).Height(20).TestId("image");
        }));
        ui.FindByText("a cat");

        Stream(ui, text, "t.png) and more");
        ui.FindByTestId("image");
        CollectionAssert.AreEqual(new[] { "https://example.test/cat.png" }, asked);
    }

    [TestMethod]
    public void ReduceMotionReleasesSmoothPacedStreamImmediately()
    {
        string burst = " " + new string('z', 200);
        var text = new Signal<string>("Start");
        var options = new TestOptions
        {
            Appearance = new SystemAppearance(IsDark: false, ReducesMotion: true),
        };
        using var ui = UITest.Mount(() =>
            MarkdownUI.Markdown(() => text.Value, () => true)
                .Pacing(MarkdownPacing.Smooth(5, TimeSpan.FromSeconds(30))), options);

        TextNode paragraph = ui.FindByText("Start");
        text.Value += burst;
        ui.RunUntilIdle();
        ui.AdvanceTime(TimeSpan.FromMilliseconds(16));

        Assert.AreEqual("Start" + burst, paragraph.Content, "ReduceMotion releases full stream without throttling");
        Assert.IsFalse(ui.Host.Clock.IsRunning);
    }

    [TestMethod]
    public void SmoothPacingNeverSplitsSurrogatePairsMidStream()
    {
        const string Payload = "X😀😁😂Y";
        var text = new Signal<string>("P");
        using var ui = UITest.Mount(() =>
            MarkdownUI.Markdown(() => text.Value, () => true)
                .Pacing(MarkdownPacing.Smooth(45, TimeSpan.FromSeconds(5))));

        TextNode paragraph = ui.FindByText("P");
        text.Value += Payload;
        ui.RunUntilIdle();

        for (int step = 0; step < 20 && paragraph.Content != "P" + Payload; step++)
        {
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            string shown = paragraph.Content;
            if (shown.Length > 0)
            {
                char last = shown[^1];
                Assert.IsFalse(char.IsHighSurrogate(last), $"step {step} ended with an unpaired high surrogate");
            }
        }

        Assert.AreEqual("P" + Payload, paragraph.Content);
    }

    [TestMethod]
    public void TableResizesAcrossColumnAndRowChangesWithoutOrphanedCells()
    {
        var markdown = new Signal<string>("""
            | c1 | c2 |
            |---|---|
            | a1 | a2 |
            | b1 | b2 |
            """);

        using var ui = UITest.Mount(() => MarkdownUI.Markdown(() => markdown.Value));
        ui.FindByText("b2");

        // Shrink rows first, keeping column count.
        markdown.Value = """
            | c1 | c2 |
            |---|---|
            | a1 | a2 |
            """;
        ui.RunUntilIdle();
        ui.FindByText("a1");
        Assert.IsNull(ui.TryFind(n => n is TextNode { Content: "b1" }), "shrinking table detaches removed rows");
        Assert.IsNull(ui.TryFind(n => n is TextNode { Content: "b2" }));

        // Change column count from 2 to 3.
        markdown.Value = """
            | c1 | c2 | c3 |
            |---|---|---|
            | x1 | x2 | x3 |
            """;
        ui.RunUntilIdle();
        ui.FindByText("c3");
        ui.FindByText("x3");
        Assert.IsNull(ui.TryFind(n => n is TextNode { Content: "a1" }), "rebuilding columns detaches old cells");
    }

    [TestMethod]
    public void TableColumnAlignmentsMirrorStartAndEndBetweenDirections()
    {
        const string AlignedTable = """
            | LeftColHeader | CenterColHeader | RightColHeader |
            |:---|:---:|---:|
            | S | C | E |
            """;

        using var ui = UITest.Mount(() => Column(MarkdownUI.Markdown(AlignedTable)).Width(500));

        Rect hStartLtr = ui.FindByText("LeftColHeader").BoundsInWindow;
        Rect cStartLtr = ui.FindByText("S").BoundsInWindow;
        Rect hCenterLtr = ui.FindByText("CenterColHeader").BoundsInWindow;
        Rect cCenterLtr = ui.FindByText("C").BoundsInWindow;
        Rect hEndLtr = ui.FindByText("RightColHeader").BoundsInWindow;
        Rect cEndLtr = ui.FindByText("E").BoundsInWindow;

        Assert.AreEqual(hStartLtr.X, cStartLtr.X, 1f, "LTR start-aligned cell sits at column start (left)");
        Assert.AreEqual(hEndLtr.Right, cEndLtr.Right, 1f, "LTR end-aligned cell sits at column end (right)");
        float ltrCenterDelta = MathF.Abs((cCenterLtr.X + (cCenterLtr.Width / 2)) - (hCenterLtr.X + (hCenterLtr.Width / 2)));
        Assert.IsLessThan(1.5f, ltrCenterDelta, "LTR center-aligned cell stays centered");

        ui.Host.Direction = LayoutDirection.RightToLeft;
        ui.RunUntilIdle();

        Rect hStartRtl = ui.FindByText("LeftColHeader").BoundsInWindow;
        Rect cStartRtl = ui.FindByText("S").BoundsInWindow;
        Rect hCenterRtl = ui.FindByText("CenterColHeader").BoundsInWindow;
        Rect cCenterRtl = ui.FindByText("C").BoundsInWindow;
        Rect hEndRtl = ui.FindByText("RightColHeader").BoundsInWindow;
        Rect cEndRtl = ui.FindByText("E").BoundsInWindow;

        Assert.IsGreaterThan(hCenterRtl.X, hStartRtl.X);
        Assert.IsGreaterThan(hEndRtl.X, hCenterRtl.X);
        Assert.AreEqual(hStartRtl.Right, cStartRtl.Right, 1f, "RTL start-aligned cell sits at column start (right)");
        Assert.AreEqual(hEndRtl.X, cEndRtl.X, 1f, "RTL end-aligned cell sits at column end (left)");
        float rtlCenterDelta = MathF.Abs((cCenterRtl.X + (cCenterRtl.Width / 2)) - (hCenterRtl.X + (hCenterRtl.Width / 2)));
        Assert.IsLessThan(1.5f, rtlCenterDelta, "RTL center-aligned cell stays centered");
    }

    private static void Stream(UITest ui, Signal<string> text, string more)
    {
        text.Value += more;
        ui.RunUntilIdle();
    }

    private static List<AccessibleElement> CheckBoxes(UITest ui) => Elements(ui, SemanticRole.CheckBox);

    private static List<AccessibleElement> Links(UITest ui) => Elements(ui, SemanticRole.Link);

    private static List<AccessibleElement> Elements(UITest ui, SemanticRole role)
    {
        var found = new List<AccessibleElement>();
        var pending = new Stack<AccessibleElement>();
        pending.Push(ui.Accessibility);
        while (pending.Count > 0)
        {
            AccessibleElement element = pending.Pop();
            if (element.Role == role)
                found.Add(element);
            for (int i = element.Children.Count - 1; i >= 0; i--)
                pending.Push(element.Children[i]);
        }

        return found;
    }

    /// <summary>How a view shows a text given to it whole.</summary>
    private static string DescribeWhole(string text)
    {
        using var ui = UITest.Mount(() => MarkdownUI.Markdown(text));
        return Describe(ui);
    }

    /// <summary>
    /// The view's tree: each node's kind, with a text's spans (their text and look) and a check box's state, indented by
    /// depth. Two views that show the same thing describe alike.
    /// </summary>
    private static string Describe(UITest ui)
    {
        var description = new StringBuilder();
        var pending = new Stack<(Node Node, int Depth)>();
        pending.Push((ui.Find<MarkdownView>(), 0));
        while (pending.Count > 0)
        {
            (Node node, int depth) = pending.Pop();
            description.Append(' ', depth * 2).Append(node.GetType().Name);
            if (!node.IsEnabled)
                description.Append(" disabled");
            if (ui.AccessibleElementOf(node) is { Role: SemanticRole.CheckBox } box)
                description.Append(" checked=").Append(box.Toggled);
            if (node is TextNode text)
            {
                description.Append(" \"").Append(text.Content).Append('"');
                foreach (TextSpan span in text.Spans)
                    description.Append($" [{span.GetType().Name} \"{span.Text}\" {span.Weight} {span.IsItalic} {span.Decorations} {span.BackgroundCornerRadius}]");
            }

            description.AppendLine();
            ReadOnlySpan<Node> children = node.Children;
            for (int i = children.Length - 1; i >= 0; i--)
                pending.Push((children[i], depth + 1));
        }

        return description.ToString();
    }
}
