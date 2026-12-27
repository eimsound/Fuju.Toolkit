using Fuju;
using Fuju.Fluent;
using Fuju.LogView;
using Fuju.Theming;
using static Fuju.UI;

namespace Gallery;

/// <summary>Search and follow a bounded stream while its oldest lines expire.</summary>
public static class LogViewPage
{
    /// <summary>Builds the log and its controls.</summary>
    public static Node Content()
    {
        var source = new Lines();
        source.Append();
        LogViewNode log = LogViewUI.LogView(source);
        log.AnsiColors = true;
        log.Selection.SelectionChanged += change =>
        {
            if (change.Reason == SelectionChangeReason.Evicted)
            {
                Toast.Show(log, log.Selection.Selection is null
                    ? "All selected lines expired."
                    : "Some selected lines expired.", InfoBarSeverity.Warning);
            }
        };

        return Column(
            Text("Log view").TextStyle(FluentTextStyles.Title),
            Text("Each batch adds 100 lines. The source keeps the latest 500. Scroll up to pause, press End to resume, or use F3 and Shift+F3 to visit matches.").Wrap(),
            Row(
                TextField(() => log.Filter, value => log.Filter = value).Header("Filter lines").Grow(),
                TextField(() => log.Query, value => log.Query = value).Header("Find text").Grow()
            ).Gap(12),
            Wrap(
                Button("Previous", () => log.FindPrevious()).Enabled(() => log.MatchCount > 0),
                Button("Next", () => log.FindNext()).Enabled(() => log.MatchCount > 0),
                Text(() => log.IsSearching ? "Searching…" : log.CurrentMatch is int current
                    ? $"{current + 1} of {log.MatchCount}" : $"{log.MatchCount} matches")
                    .FontFeatures(Fuju.Typography.FontFeatures.TabularFigures),
                CheckBox("ANSI colours", () => log.AnsiColors, value => log.AnsiColors = value)
            ).Gap(8),
            log.Height(320).Background(ThemeColors.Surface).AccessibleName("Build log").TestId("log"),
            Wrap(
                Button("Append 100", () =>
                {
                    source.Append();
                    log.Refresh();
                }),
                Button("Pause", log.Pause).Enabled(() => log.IsFollowing),
                AccentButton("Latest", log.GoToLatest),
                Text(() => log.IsFollowing ? "Following" : $"Paused · {log.UnreadCount} unread")
                    .FontFeatures(Fuju.Typography.FontFeatures.TabularFigures)
            ).Gap(8)
        ).Gap(12).Padding(24);
    }

    private sealed class Lines : ILogSource
    {
        private readonly List<string> _lines = [];
        private long _first;

        public int Count => _lines.Count;
        public long KeyAt(int index) => _first + index;
        public string GetText(long key) => _lines[(int)(key - _first)];

        public void Append()
        {
            for (int i = 0; i < 100; i++)
            {
                long id = _first + Count;
                string message = (id % 9) switch
                {
                    0 => "\u001b[33mWARN\u001b[0m\tRetrying download",
                    1 => "\u001b[32mOK\u001b[0m\t下载完成 🎉",
                    _ => "INFO\tBuilding module",
                };
                _lines.Add($"{id}  {message}");
            }
            if (Count > 500)
            {
                _lines.RemoveRange(0, 100);
                _first += 100;
            }
        }
    }
}
