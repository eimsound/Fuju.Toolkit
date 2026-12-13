using System.Text.RegularExpressions;

namespace Fuju.Editor;

/// <summary>
/// Find and replace over an editor's document: plain text or a regular expression, matching case or not, whole words
/// or not, one line at a time (a match does not span lines). The matches are found again lazily after the text or the
/// query changes, up to <see cref="MaxMatches"/>.
/// </summary>
internal sealed class FindModel
{
    /// <summary>The most matches found; more are not counted.</summary>
    public const int MaxMatches = 50_000;

    private readonly EditorModel _model;
    private readonly List<int> _starts = [];
    private readonly List<int> _lengths = [];
    private string _query = "";
    private bool _matchCase, _wholeWord, _useRegex;
    private bool _dirty = true;
    private Regex? _regex;

    public FindModel(EditorModel model)
    {
        _model = model;
    }

    /// <summary>Called when the matches may have changed (the query, its options, or the text).</summary>
    public Action? Changed { get; set; }

    public string Query
    {
        get => _query;
        set
        {
            if (_query == value)
                return;
            _query = value;
            Invalidate();
        }
    }

    public bool MatchCase
    {
        get => _matchCase;
        set
        {
            if (_matchCase == value)
                return;
            _matchCase = value;
            Invalidate();
        }
    }

    public bool WholeWord
    {
        get => _wholeWord;
        set
        {
            if (_wholeWord == value)
                return;
            _wholeWord = value;
            Invalidate();
        }
    }

    public bool UseRegex
    {
        get => _useRegex;
        set
        {
            if (_useRegex == value)
                return;
            _useRegex = value;
            Invalidate();
        }
    }

    /// <summary>What a replacement puts in place of a match; with a regular expression, <c>$1</c> and the like stand for its groups.</summary>
    public string Replacement { get; set; } = "";

    /// <summary>Whether the query is a regular expression that does not parse.</summary>
    public bool IsInvalid
    {
        get
        {
            Refresh();
            return _useRegex && _query.Length > 0 && _regex is null;
        }
    }

    /// <summary>How many matches there are (at most <see cref="MaxMatches"/>).</summary>
    public int Count
    {
        get
        {
            Refresh();
            return _starts.Count;
        }
    }

    /// <summary>Whether there are more matches than were counted.</summary>
    public bool IsCapped => Count >= MaxMatches;

    public int StartOf(int index) => _starts[index];

    public int LengthOf(int index) => _lengths[index];

    /// <summary>The text changed or the query did: the matches are found again when next asked for.</summary>
    public void Invalidate()
    {
        _dirty = true;
        Changed?.Invoke();
    }

    /// <summary>The first match that ends after an offset (for painting the matches from there).</summary>
    public int FirstEndingAfter(int offset)
    {
        Refresh();
        int low = 0, high = _starts.Count;
        while (low < high)
        {
            int mid = (low + high) >>> 1;
            if (_starts[mid] + _lengths[mid] <= offset)
                low = mid + 1;
            else
                high = mid;
        }

        return low;
    }

    /// <summary>The match the primary selection is, or -1.</summary>
    public int Current
    {
        get
        {
            Refresh();
            EditorSelection s = _model.Primary;
            int index = FirstEndingAfter(s.Start);
            return index < _starts.Count && _starts[index] == s.Start && _starts[index] + _lengths[index] == s.End ? index : -1;
        }
    }

    /// <summary>Selects the next match after the primary selection (from the start again after the end); false if there is none.</summary>
    public bool Next()
    {
        if (Count == 0)
            return false;
        EditorSelection s = _model.Primary;
        int index = FirstStartingAt(s.IsEmpty ? s.Start : s.Start + 1);
        if (index >= _starts.Count)
            index = 0;
        Select(index);
        return true;
    }

    /// <summary>Selects the match before the primary selection (from the end again before the start).</summary>
    public bool Previous()
    {
        if (Count == 0)
            return false;
        int index = FirstStartingAt(_model.Primary.Start) - 1;
        if (index < 0)
            index = _starts.Count - 1;
        Select(index);
        return true;
    }

    /// <summary>Selects the first match at or after an offset (or the first of all), for finding as the query is typed.</summary>
    public bool SelectFrom(int offset)
    {
        if (Count == 0)
            return false;
        int index = FirstStartingAt(offset);
        Select(index < _starts.Count ? index : 0);
        return true;
    }

    private int FirstStartingAt(int offset)
    {
        int low = 0, high = _starts.Count;
        while (low < high)
        {
            int mid = (low + high) >>> 1;
            if (_starts[mid] < offset)
                low = mid + 1;
            else
                high = mid;
        }

        return low;
    }

    private void Select(int index) => _model.SetSelection(_starts[index], _starts[index] + _lengths[index]);

    /// <summary>Replaces the selected match and selects the next; selects the next match first if no match is selected.</summary>
    public bool ReplaceCurrent()
    {
        if (_model.IsReadOnly)
            return false;
        int current = Current;
        if (current < 0)
            return Next();
        int start = _starts[current];
        string replacement = ReplacementFor(start, _lengths[current]);
        _model.Replace(start, start + _lengths[current], replacement, selectAfter: true);
        SelectFrom(start + replacement.Length);
        return true;
    }

    /// <summary>Replaces every match, as one step that undoes at once; how many it replaced.</summary>
    public int ReplaceAll()
    {
        if (_model.IsReadOnly || Count == 0)
            return 0;
        int count = _starts.Count;
        var edits = new List<TextEdit>(count);
        for (int i = 0; i < count; i++)
            edits.Add(new TextEdit(_starts[i], _starts[i] + _lengths[i], ReplacementFor(_starts[i], _lengths[i])));
        _model.ReplaceAll(edits);
        return count;
    }

    private string ReplacementFor(int start, int length)
    {
        if (_regex is null)
            return Replacement;
        CodeDocument document = _model.Document;
        int line = document.Rope.LineOf(start);
        int lineStart = document.Rope.LineStart(line);
        string text = document.LineEnd(line, lineStart) is int end ? document.Rope.GetText(lineStart, end - lineStart) : "";
        Match match = _regex.Match(text, start - lineStart);
        return match.Success && match.Index == start - lineStart && match.Length == length ? match.Result(Replacement) : Replacement;
    }

    private void Refresh()
    {
        if (!_dirty)
            return;
        _dirty = false;
        _starts.Clear();
        _lengths.Clear();
        _regex = null;
        if (_query.Length == 0)
            return;
        if (_useRegex)
        {
            try
            {
                RegexOptions options = RegexOptions.CultureInvariant | (_matchCase ? RegexOptions.None : RegexOptions.IgnoreCase);
                // Ours: a bound on a pathological expression's time per line, not a duration anyone sees.
                _regex = new Regex(_query, options, TimeSpan.FromSeconds(1));
            }
            catch (ArgumentException)
            {
                return;
            }
        }

        CodeDocument document = _model.Document;
        int lines = document.Rope.LineCount;
        StringComparison comparison = _matchCase ? StringComparison.Ordinal : StringComparison.OrdinalIgnoreCase;
        try
        {
            for (int line = 0; line < lines && _starts.Count < MaxMatches; line++)
            {
                int lineStart = document.Rope.LineStart(line);
                ReadOnlySpan<char> text = document.LineSpan(line);
                if (_regex is not null)
                {
                    foreach (ValueMatch match in _regex.EnumerateMatches(text))
                    {
                        if (match.Length == 0 || _wholeWord && !IsWholeWord(text, match.Index, match.Length))
                            continue;
                        Add(lineStart + match.Index, match.Length);
                    }

                    continue;
                }

                int from = 0;
                while (from <= text.Length - _query.Length)
                {
                    int found = text[from..].IndexOf(_query, comparison);
                    if (found < 0)
                        break;
                    int at = from + found;
                    if (!_wholeWord || IsWholeWord(text, at, _query.Length))
                    {
                        Add(lineStart + at, _query.Length);
                        from = at + _query.Length;
                    }
                    else
                    {
                        from = at + 1;
                    }
                }
            }
        }
        catch (RegexMatchTimeoutException)
        {
            // A pathological expression: what was found so far stands.
        }
    }

    private void Add(int start, int length)
    {
        if (_starts.Count >= MaxMatches)
            return;
        _starts.Add(start);
        _lengths.Add(length);
    }

    private static bool IsWholeWord(ReadOnlySpan<char> text, int start, int length) =>
        (start == 0 || !TextUnits.IsWordChar(text[start - 1]) || !TextUnits.IsWordChar(text[start]))
        && (start + length >= text.Length || !TextUnits.IsWordChar(text[start + length]) || !TextUnits.IsWordChar(text[start + length - 1]));
}
