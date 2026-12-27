using Fuju.Accessibility;
using Fuju.Platform;
using Fuju.Testing;
using Fuju.Theming;

namespace Fuju.LogView.Tests;

[TestClass]
[DoNotParallelize]
public sealed class LogViewTests
{
    private sealed class Source : ILogSource
    {
        public List<string> Lines { get; } = [];
        private long _first = 10;
        public int Count => Lines.Count;
        public long KeyAt(int index) => _first + (2 * index);
        public string GetText(long key) => Lines[checked((int)((key - _first) / 2))];

        public void Trim(int count)
        {
            Lines.RemoveRange(0, count);
            _first += count * 2;
        }
    }

    private static UITest Mount(Source source) =>
        UITest.Mount(() => LogViewUI.LogView(source).AccessibleName("Events").TestId("log"), new Size(520, 140));

    [TestMethod]
    public void FollowingKeepsTheEndInViewAcrossUnequalWrappedAppends()
    {
        var source = new Source();
        source.Lines.AddRange(Enumerable.Repeat("short", 100));
        using var ui = Mount(source);
        var view = ui.Find<LogViewNode>();
        var list = ui.Find<ListNode<long, long>>();
        string wrapped = string.Concat(Enumerable.Repeat("long log message ", 80));
        foreach (string last in new[] { wrapped, "short again", wrapped + "end" })
        {
            source.Trim(1);
            source.Lines.Add(last);
            view.Refresh();
            ui.RunUntilIdle();
            Assert.IsTrue(view.IsFollowing);
            Assert.AreEqual(source.Count - 1, list.LastVisibleIndex);
            Assert.AreEqual(UITest.BoundsOf(list).Bottom, UITest.BoundsOf(ui.FindByText(last)).Bottom, 1f);
        }
    }

    [TestMethod]
    public void SteadyFramesWithAnActiveMatchAndAnsiColoursAllocateNothing()
    {
        var source = new Source();
        source.Lines.AddRange(Enumerable.Range(0, 100).Select(i => $"\u001b[32mINFO\u001b[0m message {i}"));
        using var ui = Mount(source);
        var view = ui.Find<LogViewNode>();
        var list = ui.Find<ListNode<long, long>>();
        view.AnsiColors = true;
        view.Filter = "info";
        view.Query = "message 50";
        ui.RunAnimations();
        Assert.IsTrue(view.FindNext());
        ui.RunUntilIdle();
        var row = ui.FindByText("INFO message 50");

        Allocations.AssertNone(16, _ =>
        {
            view.Refresh();
            ui.Window.RequestFrame();
            ui.Window.Frame();
        }, "idle frames with an unchanged source");
        Allocations.AssertNone(16, _ =>
        {
            row.InvalidatePaint();
            ui.Window.Frame();
        }, "repainting a highlighted line");
        // At the centred position the overscan ends exactly on a row boundary. Move inside it.
        list.ScrollBy(0, 1);
        ui.RunUntilIdle();
        Allocations.AssertNone(16, i =>
        {
            list.ScrollBy(0, i % 2 == 0 ? 1 : -1);
            ui.Window.Frame();
        }, "scrolling within materialised rows");
    }

    [TestMethod]
    public void ScrollingPausesWhileTheWindowMovesAndEndCatchesUp()
    {
        var source = new Source();
        using var ui = Mount(source);
        var view = ui.Find<LogViewNode>();
        var list = ui.Find<ListNode<long, long>>();
        ui.Expect(ui.FindByRole(SemanticRole.Group, "Events")).HasName("Events");
        ui.Audit();
        source.Lines.AddRange(Enumerable.Range(0, 200).Select(i => $"Line {i}"));
        view.Refresh();
        ui.ExpectText("Line 199").IsVisible();
        ui.ExpectText("Line 0").IsAbsent();
        ui.Tab();
        ui.Expect("log").IsFocused();
        ui.Scroll(list, 0, -360);
        ui.RunAnimations();
        Assert.IsFalse(view.IsFollowing);
        long first = list[list.FirstVisibleIndex];
        source.Trim(80);
        source.Lines.AddRange(["Next", "Last"]);
        view.Refresh();
        ui.RunUntilIdle();
        Assert.AreEqual(first, list[list.FirstVisibleIndex]);
        Assert.AreEqual(2, view.UnreadCount);
        ui.Press(Key.End);
        ui.ExpectText("Last").IsVisible();
        Assert.IsTrue(view.IsFollowing);
        Assert.AreEqual(0, view.UnreadCount);
        ui.Press(Key.PageUp);
        Assert.IsFalse(view.IsFollowing);
        source.Trim(source.Count);
        source.Lines.Add("New window");
        view.Refresh();
        ui.ExpectText("New window").IsVisible();
        Assert.AreEqual(1, view.UnreadCount);
        ui.Audit();
    }

    private static Source NumberedLines()
    {
        var source = new Source();
        for (int i = 0; i < 300; i++)
            source.Lines.Add($"Line {i}");
        return source;
    }

    [TestMethod]
    public void TrimmingAboveTheViewportKeepsTheExactPositionOfPartlyVisibleRows()
    {
        var source = NumberedLines();
        using var ui = Mount(source);
        var view = ui.Find<LogViewNode>();
        var list = ui.Find<ListNode<long, long>>();
        view.Pause();
        list.ScrollToIndex(100);
        ui.RunUntilIdle();
        list.ScrollBy(0, 5);
        ui.RunUntilIdle();

        string first = source.Lines[list.FirstVisibleIndex];
        string last = source.Lines[list.LastVisibleIndex];
        float firstY = UITest.BoundsOf(ui.FindByText(first)).Y;
        float lastY = UITest.BoundsOf(ui.FindByText(last)).Y;
        Assert.IsLessThan(UITest.BoundsOf(list).Y, firstY);

        // The second trim leaves the partially visible first line at index zero.
        foreach (int removed in new[] { 60, 40 })
        {
            source.Trim(removed);
            view.Refresh();
            ui.RunUntilIdle();
            Assert.AreEqual(firstY, UITest.BoundsOf(ui.FindByText(first)).Y);
            Assert.AreEqual(lastY, UITest.BoundsOf(ui.FindByText(last)).Y);
        }
    }

    [TestMethod]
    [DataRow(102, 0, false)]
    [DataRow(200, 0, false)]
    [DataRow(60, 42, true)]
    [DataRow(60, 60, false)]
    [DataRow(60, 60, true)]
    public void LosingTheFirstVisibleLinePlacesTheOldestSurvivorAtTheTop(int firstTrim, int secondTrim, bool flush)
    {
        var source = NumberedLines();
        using var ui = Mount(source);
        var view = ui.Find<LogViewNode>();
        var list = ui.Find<ListNode<long, long>>();
        view.Pause();
        list.ScrollToIndex(100);
        ui.RunUntilIdle();
        Assert.AreEqual(100, list.FirstVisibleIndex);

        source.Trim(firstTrim);
        view.Refresh();
        if (flush)
            Reactive.Flush();
        if (secondTrim > 0)
        {
            source.Trim(secondTrim);
            view.Refresh();
        }
        ui.RunUntilIdle();
        Assert.AreEqual(0, list.FirstVisibleIndex);
        Assert.AreEqual(UITest.BoundsOf(list).Y, UITest.BoundsOf(ui.FindByText(source.Lines[0])).Y);
        Assert.IsFalse(view.IsFollowing);
    }

    [TestMethod]
    public void FilterAndNavigationFollowSurvivingOccurrencesAcrossSgrAndPrefixRemoval()
    {
        var source = new Source();
        source.Lines.AddRange(["A: one ONE", "B: one", "A: o\u001b[31mne", "A: zero"]);
        using var ui = Mount(source);
        var view = ui.Find<LogViewNode>();
        view.AnsiColors = true;
        view.Filter = "a:";
        view.Query = "one";
        ui.Focus("log");
        ui.ExpectText("B: one").IsAbsent();
        ui.ExpectText("A: one").IsVisible();
        Assert.AreEqual(3, view.MatchCount);
        ui.Press(NamedKey.F3, KeyModifiers.Shift);
        Assert.AreEqual((14L, 3), view.ActiveMatch);
        ui.Press(NamedKey.F3);
        ui.Press(NamedKey.F3);
        Assert.AreEqual((10L, 7), view.ActiveMatch);
        Assert.IsFalse(view.IsFollowing);
        source.Trim(1);
        source.Lines.Add("A: one");
        view.Refresh();
        Assert.IsNull(view.ActiveMatch);
        Assert.AreEqual(2, view.MatchCount);
        Assert.IsTrue(view.FindPrevious());
        source.Trim(2);
        view.Refresh();
        Assert.AreEqual(0, view.CurrentMatch);
        Assert.AreEqual((18L, 3), view.ActiveMatch);
        view.Query = "zero";
        Assert.IsNull(view.ActiveMatch);
        view.Filter = "missing";
        Assert.IsFalse(view.FindNext());
        ui.ExpectText("A: zero").IsAbsent();
    }

    [TestMethod]
    public async Task SelectionCopiesOnlyReadableTextThroughOffscreenRowsAndSurvivesAppend()
    {
        var source = new Source();
        source.Lines.Add("\u001b[31m中文\t\u001b🎉\u001b[0m\u001b]52;c;hidden\a\u200fשלום");
        source.Lines.AddRange(Enumerable.Repeat("\u009d8;;hidden\u009clink\u001b]8;;\u001b\\\u001b[2K", 120));
        source.Lines.Add("end\u001bPhidden\u001b\\\u001b]unterminated");
        using var ui = Mount(source);
        var view = ui.Find<LogViewNode>();
        int evictions = 0;
        view.Selection.SelectionChanged += change =>
        {
            if (change.Reason == SelectionChangeReason.Evicted)
                evictions++;
        };
        view.AnsiColors = true;
        view.Query = "hidden";
        Assert.AreEqual(0, view.MatchCount);
        ui.Focus("log");
        ui.PressShortcut('a');
        source.Lines.Add("later");
        view.Refresh();
        Assert.AreEqual(SelectionCopyResult.Copied, await view.Selection.CopyAsync());
        const string first = "中文\t🎉\u200fשלום\n";
        string expected = first + string.Concat(Enumerable.Repeat("link\n", 120)) + "end";
        Assert.AreEqual(expected, ui.Platform.TestClipboard.Text);
        Assert.AreEqual(0, evictions);
        source.Trim(1);
        view.Refresh();
        ui.RunUntilIdle();
        Assert.AreEqual(1, evictions);
        Assert.IsTrue(view.Selection.Selection?.IsIncomplete);
        Assert.AreEqual(expected[first.Length..], view.Selection.GetText());
        source.Trim(121);
        view.Refresh();
        ui.RunUntilIdle();
        Assert.AreEqual(2, evictions);
        Assert.IsFalse(view.Selection.HasSelection);
        Assert.IsNull(view.Selection.Selection);
        ui.ExpectText("later").IsVisible();
    }

    [TestMethod]
    public void ReverseSelectionKeepsPartialEndsWhenThePrefixExpires()
    {
        var source = new Source();
        source.Lines.AddRange(Enumerable.Range(0, 180).Select(i => $"message {i} 中文\t🎉"));
        using var ui = Mount(source);
        var view = ui.Find<LogViewNode>();
        var list = ui.Find<ListNode<long, long>>();
        int evictions = 0;
        string? atEviction = null;
        view.Selection.SelectionChanged += change =>
        {
            if (change.Reason == SelectionChangeReason.Evicted)
            {
                evictions++;
                atEviction = view.Selection.GetText();
            }
        };

        void PressInside(int line, KeyModifiers modifiers)
        {
            Rect bounds = UITest.BoundsOf(ui.FindByText(source.Lines[line]));
            Point point = new(bounds.X + 24, bounds.Y + (bounds.Height / 2));
            ui.Window.Move(point);
            ui.Window.Down(point, modifiers: modifiers);
            ui.Window.Up(point, modifiers: modifiers);
        }

        PressInside(177, KeyModifiers.None);
        list.ScrollToIndex(30);
        ui.RunUntilIdle();
        PressInside(31, KeyModifiers.Shift);
        Assert.IsTrue(view.Selection.Selection?.IsReversed);
        Assert.IsFalse(view.Selection.Selection?.IsIncomplete);
        ui.PressShortcut('c');
        string selected = ui.Platform.TestClipboard.Text!;
        Assert.IsTrue(selected.Contains("message 100 中文\t🎉", StringComparison.Ordinal));
        Assert.IsFalse(selected.StartsWith("message", StringComparison.Ordinal));
        Assert.IsFalse(selected.EndsWith("🎉", StringComparison.Ordinal));
        source.Trim(20);
        view.Refresh();
        ui.RunUntilIdle();
        Assert.AreEqual(0, evictions);
        Assert.IsFalse(view.Selection.Selection?.IsIncomplete);
        Assert.AreEqual(selected, view.Selection.GetText());
        Assert.AreEqual(source.KeyAt(10), list[list.FirstVisibleIndex]);
        source.Trim(30);
        view.Refresh();
        ui.RunUntilIdle();
        Assert.AreEqual(1, evictions);
        Assert.IsTrue(view.Selection.Selection?.IsIncomplete);
        Assert.AreEqual(selected[selected.IndexOf("message 50 ", StringComparison.Ordinal)..], atEviction);
    }

    [TestMethod]
    public void HighlightingCrossesStylesAndClearsWithoutChangingTheText()
    {
        var source = new Source();
        source.Lines.Add("ab\u001b[32mcd\u001b[0me");
        using var ui = Mount(source);
        var view = ui.Find<LogViewNode>();
        view.AnsiColors = true;
        view.Query = "bc";
        ui.Direction = LayoutDirection.RightToLeft;
        ui.Appearance = new SystemAppearance(IsDark: true, IsHighContrast: true);
        ui.Capture();
        var text = ui.FindByText("abcde");
        Assert.HasCount(5, text.Spans.ToArray());
        Assert.AreEqual(TextDecorations.Underline, text.Spans[1].Decorations);
        Assert.AreEqual(TextDecorations.Underline, text.Spans[2].Decorations);
        view.Query = "";
        view.AnsiColors = false;
        ui.Expect(text).HasText("abcde");
        Assert.IsTrue(text.Spans.IsEmpty);
    }

    [TestMethod]
    public void ChangingQueriesDuringABatchedScanDiscardsOldResults()
    {
        var source = new Source();
        source.Lines.AddRange(Enumerable.Repeat("old new", 10000));
        using var ui = Mount(source);
        var view = ui.Find<LogViewNode>();
        view.Query = "old";
        Assert.IsTrue(view.IsSearching);
        view.Filter = "old";
        view.Query = "new";
        source.Trim(10);
        source.Lines.Add("new");
        source.Lines.Add("old \u001b[32mNEW\u001b[0m");
        view.Refresh();
        ui.RunAnimations();
        Assert.IsFalse(view.IsSearching);
        Assert.AreEqual(9991, view.MatchCount);
        Assert.IsTrue(view.FindNext());
        Assert.AreEqual((source.KeyAt(0), 4), view.ActiveMatch);
        Assert.IsTrue(view.FindPrevious());
        Assert.AreEqual((source.KeyAt(source.Count - 1), 4), view.ActiveMatch);
        ui.ExpectText("old NEW").IsVisible();
        view.AnsiColors = true;
        view.Query = "";
        ui.SetThemeMode(ThemeMode.Dark);
        ui.Capture();
        view.AnsiColors = false;
        ui.ExpectText("old NEW").IsVisible();
    }

    [TestMethod]
    public void ClearingTheSourceEndsABatchedSearchImmediately()
    {
        var source = new Source();
        for (int i = 0; i < 10000; i++)
            source.Lines.Add("hit");
        using var ui = Mount(source);
        var view = ui.Find<LogViewNode>();
        int running = view.WindowHost!.Clock.RunningCount;
        view.Query = "hit";
        Assert.IsTrue(view.IsSearching);
        Assert.AreEqual(running + 1, view.WindowHost.Clock.RunningCount);
        Assert.IsTrue(view.FindNext());

        source.Trim(source.Count);
        view.Refresh();
        Assert.IsFalse(view.IsSearching);
        Assert.AreEqual(0, view.MatchCount);
        Assert.IsNull(view.ActiveMatch);
        Assert.AreEqual(running, view.WindowHost!.Clock.RunningCount);
    }

    [TestMethod]
    public void TrimmingAllDisplayedLinesEndsABatchedSearchEvenWhenHiddenLinesRemain()
    {
        var source = new Source();
        for (int i = 0; i < 10000; i++)
            source.Lines.Add("visible hit");
        source.Lines.Add("hidden hit");
        using var ui = Mount(source);
        var view = ui.Find<LogViewNode>();
        view.Filter = "visible";
        ui.RunAnimations();
        int running = view.WindowHost!.Clock.RunningCount;
        view.Query = "hit";
        Assert.IsTrue(view.IsSearching);
        Assert.AreEqual(running + 1, view.WindowHost.Clock.RunningCount);
        Assert.IsTrue(view.FindNext());

        source.Trim(source.Count - 1);
        view.Refresh();
        Assert.IsFalse(view.IsSearching);
        Assert.AreEqual(0, view.MatchCount);
        Assert.IsNull(view.ActiveMatch);
        Assert.AreEqual(running, view.WindowHost.Clock.RunningCount);
    }

    [TestMethod]
    public void FrequentRefreshesLeaveABatchedScanToTheClock()
    {
        var source = new Source();
        source.Lines.AddRange(Enumerable.Repeat("hit", 10000));
        using var ui = Mount(source);
        var view = ui.Find<LogViewNode>();
        view.Query = "hit";
        Assert.IsTrue(view.IsSearching);
        int found = view.MatchCount;
        for (int i = 0; i < 3; i++)
        {
            source.Lines.Add("hit");
            view.Refresh();
        }
        Assert.AreEqual(found, view.MatchCount);
        ui.RunAnimations();
        Assert.IsFalse(view.IsSearching);
        Assert.AreEqual(10003, view.MatchCount);
    }
}
