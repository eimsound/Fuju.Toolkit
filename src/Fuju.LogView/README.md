# Fuju.LogView

A read-only, virtualized viewer for streaming logs in [Fuju](https://github.com/eimsound/Fuju). The application
owns the source and sets its capacity. The view keeps keys, search positions and the text of materialized rows.
It uses Fuju's list, text selection and clipboard on Linux, macOS, Windows and the web.

```sh
dotnet add package Fuju.LogView --prerelease
```

## A bounded source

Give each line a strictly increasing `long` key. Keys can have gaps. Keep a line and its key unchanged until it
expires. Supply one string per line without the line terminator. This example for a Fuju.Sdk application uses
a ring so both lookups are constant time.

```csharp
using Fuju;
using Fuju.LogView;
using static Fuju.UI;
using static Fuju.Fluent.FluentUI;

public sealed class LogBuffer(int capacity) : ILogSource
{
    private readonly string[] _lines = new string[capacity];
    private long _next;

    public int Count => (int)Math.Min(_next, capacity);
    public long KeyAt(int index) => _next - Count + index;
    public string GetText(long key) => _lines[key % capacity];

    public void Append(string line)
    {
        _lines[_next % capacity] = line;
        _next++;
    }
}

public sealed class Output : Component
{
    private readonly LogBuffer _buffer = new(50_000);
    private LogViewNode _log = null!;

    protected override Node Build()
    {
        _log = LogViewUI.LogView(_buffer);
        _log.AnsiColors = true;
        return Column(
            TextField(() => _log.Query, value => _log.Query = value).Header("Find"),
            _log.Height(320).AccessibleName("Build output"),
            Button("Latest", _log.GoToLatest),
            Text(() => _log.IsFollowing ? "Following" : $"{_log.UnreadCount} unread")
        );
    }

    // Called on the UI thread while mounted.
    public void Receive(IEnumerable<string> batch)
    {
        foreach (string line in batch)
            _buffer.Append(line);
        _log.Refresh();
    }
}
```

Append and remove prefixes on the UI thread. Call `Refresh()` once immediately after each batch, including
a trim with no new lines. The view infers the overlap from the keys. Fuju applies changes to the virtual list
on its next reactive update. Give the view a bounded height, for example with `.Height(320)` or `.Grow()`
in a column with a bounded height.

## Following and searching

Scrolling up or calling `Pause()` stops following. Keep calling `Refresh()` as data arrives. The first visible row
keeps its place while its key survives. If it expires, the view starts at the oldest remaining displayed row.
`UnreadCount` counts retained arrivals during the pause, including lines outside the filter. `GoToLatest()`
clears the count and follows the end again.

Set `Filter` to show matching lines and `Query` to highlight occurrences within those lines. Both use literal,
ordinal, case-insensitive matching on readable text. Set either to the empty string to turn it off. Changing the
filter clears the selection. Larger scans continue on the window clock while `IsSearching` is true, one slice per
frame however often `Refresh()` is called. `MatchCount` counts non-overlapping hits found so far. `FindNext()` and
`FindPrevious()` pause following and wrap around the results. `CurrentMatch` is zero-based, or null when none is
active. `ActiveMatch` gives the key and UTF-16 offset in the readable line, or null. A trim removes expired results
and preserves a surviving active occurrence.

With focus in the view, use the arrows, Page Up, Page Down and Home to scroll, End to resume following, and F3
or Shift+F3 to visit matches. Drag or Shift-click across rows, or use the system's selection and copy keys.
`Selection` exposes Fuju's `SelectionArea` including `Selection`, `SelectionChanged`, `SelectAll()`, `Clear()`,
`GetText()`, `Copy()` and `CopyAsync()`. Whole offscreen lines copy directly from the source. Copy joins readable
lines with a newline and preserves tabs.

Subscribe to `Selection.SelectionChanged` and check `change.Reason == SelectionChangeReason.Evicted` to warn when
selected lines expire; trimming lines before the selection leaves it intact and raises no event. Inspect
`Selection.Selection` for `Anchor`, `Focus`, `IsReversed` and `IsIncomplete` (or `null` when all selected lines
expired). Use `await Selection.CopyAsync()` from a user gesture to learn the platform's write result
(`SelectionCopyResult`).

## Text and colours

The view removes control characters except tabs, skips escape sequences and discards control strings such as
OSC through their terminator or the end of the line. It never opens a link, runs a command or performs I/O
from a sequence. Tabs and Unicode direction marks remain in the readable text. Search and copy use that text
whether colours are on or off.

`AnsiColors` is off by default. When enabled, the view uses theme tokens so colours follow the app's theme
and high-contrast settings. Bright codes share their basic colour's token. SGR 0 and 39 restore the default
foreground. Each line starts fresh. Search highlighting takes precedence over ANSI colours.

| SGR | Colour | `ThemeColors` token |
| --- | --- | --- |
| 30, 90, 37, 97 | Black or white | `ForegroundSecondary` |
| 31, 91 | Red | `Critical` |
| 32, 92 | Green | `Success` |
| 33, 93 | Yellow | `Caution` |
| 34, 94 | Blue | `Link` |
| 35, 95 | Magenta | `Accent` |
| 36, 96 | Cyan | `LinkPointerOver` |

For a complete page with controls for filtering, searching, pausing and appending, see the
[Gallery example](https://github.com/eimsound/Fuju.Toolkit/blob/main/samples/Gallery/Pages/LogViewPage.cs).
