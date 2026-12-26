using System.Diagnostics;
using Fuju.Animation;

namespace Fuju.LogView;

public sealed partial class LogViewNode
{
    private const StringComparison Comparison = StringComparison.OrdinalIgnoreCase;
    private readonly List<long> _batch = [];
    private readonly List<(long Key, int Offset)> _matches = [];
    private int _count;
    private long _lastKey;
    private int _filtered;
    private int _searched;
    private ScanAnimator? _animator;

    /// <summary>Literal case-insensitive filter on readable text. Changing the filter clears the selection.</summary>
    public string Filter
    {
        get => Get(ref field);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (!Set(ref field, value))
                return;
            Selection.Clear();
            _rows.Clear();
            _filtered = 0;
            _resetTop = true;
            RestartSearch();
        }
    } = "";

    /// <summary>Literal case-insensitive text to find and highlight within the filtered lines.</summary>
    public string Query
    {
        get => Get(ref field);
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (Set(ref field, value))
                RestartSearch();
        }
    } = "";

    /// <summary>Whether the filter or search still has more lines to examine on subsequent frames.</summary>
    public bool IsSearching { get => Get(ref field); private set => Set(ref field, value); }

    /// <summary>The number of non-overlapping occurrences found so far.</summary>
    public int MatchCount { get => Get(ref field); private set => Set(ref field, value); }

    /// <summary>Zero-based index of the active occurrence, or null before navigation or after its line expires.</summary>
    public int? CurrentMatch { get => Get(ref field); private set => Set(ref field, value); }

    /// <summary>The active line key and UTF-16 offset in the readable text, or null when no match is active.</summary>
    public (long Key, int Offset)? ActiveMatch => CurrentMatch is int current ? _matches[current] : null;

    /// <summary>Pauses and reveals the next occurrence, wrapping at the end. Returns false if none were found.</summary>
    public bool FindNext() => MoveMatch(false);

    /// <summary>Pauses and reveals the previous occurrence, wrapping at the start. Returns false if none were found.</summary>
    public bool FindPrevious() => MoveMatch(true);

    private bool MoveMatch(bool previous)
    {
        if (MatchCount == 0)
            return false;
        Pause();
        int? current = CurrentMatch;
        CurrentMatch = previous ? (current is > 0 ? current.Value - 1 : MatchCount - 1)
            : (current is int next ? (next + 1) % MatchCount : 0);
        _revealMatch = true;
        InvalidateLayout();
        return true;
    }

    /// <summary>Applies one batch of appends and prefix removals. Call on the UI thread immediately after changing the source.</summary>
    public void Refresh()
    {
        // A scan already spread over frames keeps its one slice per frame, however often the source refreshes.
        bool behind = _filtered < _count || _searched < _rows.Count;
        int count = _source.Count;
        int kept = 0;
        if (_count > 0)
        {
            // The retained prefix of the new window ends at the old last key.
            int end = count;
            while (kept < end)
            {
                int mid = kept + ((end - kept) / 2);
                if (_source.KeyAt(mid) <= _lastKey)
                    kept = mid + 1;
                else
                    end = mid;
            }
        }
        int removed = _count - kept;
        if (removed < 0 || (kept > 0 && _source.KeyAt(kept - 1) != _lastKey))
            throw new InvalidOperationException("Only append new keys and remove a prefix of the log.");
        _count = count;
        if (count > 0)
            _lastKey = _source.KeyAt(count - 1);
        if (!IsFollowing)
            UnreadCount = Math.Min(kept, UnreadCount) + (count - kept);
        if (removed > 0)
            Trim(removed);
        if (!behind)
        {
            Scan();
            return;
        }
        PublishUnfiltered();
        WindowHost?.Clock.Add(_animator ??= new ScanAnimator(this));
    }

    private void Trim(int removed)
    {
        _filtered = Math.Max(0, _filtered - removed);
        long first = _count > 0 ? _source.KeyAt(0) : 0;
        int rows = 0;
        while (rows < _rows.Count && (_count == 0 || _rows[rows] < first))
            rows++;
        if (rows == 0)
            return;

        if (Selection.HasSelection)
            Set(ref _notifyTrim, true);
        if (_list is { } list && rows > list.FirstVisibleIndex)
            _resetTop = true;
        _rows.RemoveRange(0, rows);
        _searched = Math.Max(0, _searched - rows);
        int hits = 0;
        while (hits < _matches.Count && (_count == 0 || _matches[hits].Key < first))
            hits++;
        _matches.RemoveRange(0, hits);
        if (CurrentMatch is int current)
            CurrentMatch = current >= hits ? current - hits : null;
        MatchCount = _matches.Count;
        if (_resetTop)
            InvalidateLayout();
    }

    private void RestartSearch()
    {
        _matches.Clear();
        CurrentMatch = null;
        MatchCount = 0;
        _searched = 0;
        _revealMatch = false;
        Scan();
    }

    private sealed class ScanAnimator(LogViewNode view) : IAnimator
    {
        public bool Tick(TimeSpan now, bool reduceMotion)
        {
            view.Scan();
            return view.IsSearching;
        }
    }

    private void Scan()
    {
        // Ours: leave most of a frame free for input, layout and drawing, even on single-threaded Web.
        long start = Stopwatch.GetTimestamp();
        string filter = Filter;
        string query = Query;
        PublishUnfiltered();

        // A changed query must catch up with displayed rows before we add more filtered hits.
        if (query.Length == 0)
            _searched = _rows.Count;
        while (_searched < _rows.Count)
        {
            long key = _rows[_searched++];
            FindMatches(key, PlainText(key), query);
            if (Yield(start, _searched))
                break;
        }
        if (_searched == _rows.Count && _filtered < _count)
        {
            while (_filtered < _count)
            {
                long key = _source.KeyAt(_filtered++);
                string line = PlainText(key);
                if (line.Contains(filter, Comparison))
                {
                    _batch.Add(key);
                    if (query.Length != 0)
                        FindMatches(key, line, query);
                }
                if (Yield(start, _filtered))
                    break;
            }
            if (_batch.Count > 0)
                AppendBatch();
            _searched = _rows.Count;
        }
        MatchCount = _matches.Count;
        IsSearching = _filtered < _count || _searched < _rows.Count;
        if (IsSearching)
            WindowHost?.Clock.Add(_animator ??= new ScanAnimator(this));
    }

    /// <summary>Without a filter, shows new lines at once, even if the query needs several frames.</summary>
    private void PublishUnfiltered()
    {
        if (Filter.Length != 0 || _filtered >= _count)
            return;
        while (_filtered < _count)
            _batch.Add(_source.KeyAt(_filtered++));
        AppendBatch();
    }

    private void AppendBatch()
    {
        _rows.AddRange(_batch);
        _batch.Clear();
        _tailPending = true;
        InvalidateLayout();
    }

    private void FindMatches(long key, string line, string query)
    {
        for (int index = 0; (index = line.IndexOf(query, index, Comparison)) >= 0; index += query.Length)
            _matches.Add((key, index));
    }

    private static bool Yield(long start, int index) =>
        (index & 31) == 0 && ((index & 4095) == 0 || Stopwatch.GetElapsedTime(start).TotalMilliseconds >= 2);
}
