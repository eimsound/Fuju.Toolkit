namespace Fuju.Editor;

/// <summary>
/// The state each line of a document starts in, for its language's grammar, kept as the document changes. States are
/// computed on demand, from the last line known to be right down to the line asked for. A change makes the states from
/// the changed line on uncertain; tokenizing again stops as soon as a line after the change ends in the state the next
/// line was known to start in, since every state after it is then still right: an edit re-tokenizes from its line until
/// the states converge, not to the end of the document.
/// </summary>
internal sealed class LineStates
{
    private readonly CodeDocument _document;
    private readonly TokenWriter _scratch = new();
    private SyntaxGrammar _grammar;
    private int[] _states = new int[64];
    private int _count;      // One per line.
    private int _computed;   // Lines [0, _computed) have a state computed at some time.
    private int _valid;      // Lines [0, _valid) have a state known to be right.
    private int _editedEnd;  // Lines before it were changed since; the states cannot converge before it.

    public LineStates(CodeDocument document, SyntaxGrammar grammar)
    {
        _document = document;
        _grammar = grammar;
        Reset();
    }

    /// <summary>The grammar the states are for; setting another computes them again.</summary>
    public SyntaxGrammar Grammar
    {
        get => _grammar;
        set
        {
            if (ReferenceEquals(value, _grammar))
                return;
            _grammar = value;
            Reset();
        }
    }

    /// <summary>The lines tokenized to compute states since the counter was last cleared, for tests of how far an edit reaches.</summary>
    internal int LinesTokenized { get; set; }

    /// <summary>How many lines have a state known to be right, for tests.</summary>
    internal int ValidCount => _valid;

    /// <summary>Forgets every state.</summary>
    public void Reset()
    {
        _count = _document.Rope.LineCount;
        EnsureCapacity(_count);
        _states[0] = _grammar.InitialState;
        _computed = _valid = 1;
        _editedEnd = 0;
    }

    /// <summary>Follows a change of the document.</summary>
    public void OnChanged(in DocumentChange change)
    {
        if (change.IsReset)
        {
            Reset();
            return;
        }

        int first = change.FirstLine;
        int delta = change.InsertedLines - change.RemovedLines;
        if (delta != 0)
        {
            // The lines after the change keep their states, moved.
            int from = first + 1 + change.RemovedLines;
            EnsureCapacity(_count + delta);
            if (from < _count)
                Array.Copy(_states, from, _states, from + delta, _count - from);
            _count += delta;
            _computed = _computed > from ? _computed + delta : Math.Min(_computed, first + 1);
            _editedEnd = _editedEnd > from ? _editedEnd + delta : _editedEnd;
        }

        // The changed line's start state holds; what it ends in, and so every later line's, is uncertain.
        _valid = Math.Min(_valid, first + 1);
        _computed = Math.Max(_computed, _valid);
        _editedEnd = Math.Max(_editedEnd, first + change.InsertedLines + 1);
    }

    /// <summary>The state a line starts in, computing the states before it as needed.</summary>
    public int StateOf(int line)
    {
        Ensure(line);
        return _states[line];
    }

    /// <summary>Writes a line's tokens.</summary>
    public void Tokenize(int line, TokenWriter tokens)
    {
        int state = StateOf(line);
        tokens.Clear();
        _grammar.Tokenize(_document.LineSpan(line), state, tokens);
    }

    /// <summary>Writes the tokens of text shown in the place of a line's own, from the state the line starts in.</summary>
    public void Tokenize(int line, ReadOnlySpan<char> text, TokenWriter tokens)
    {
        int state = StateOf(line);
        tokens.Clear();
        _grammar.Tokenize(text, state, tokens);
    }

    private void Ensure(int line)
    {
        if ((uint)line >= (uint)_count)
            throw new ArgumentOutOfRangeException(nameof(line));
        while (_valid <= line)
        {
            int previous = _valid - 1;
            _scratch.Clear();
            int end = _grammar.Tokenize(_document.LineSpan(previous), _states[previous], _scratch);
            LinesTokenized++;
            int next = _valid;
            if (next < _computed && next >= _editedEnd && _states[next] == end)
            {
                // Converged: every state computed before the change still holds.
                _valid = _computed;
                _editedEnd = 0;
                continue;
            }

            _states[next] = end;
            _valid = next + 1;
            if (_valid > _computed)
                _computed = _valid;
        }

        if (_valid >= _computed)
            _editedEnd = 0;
    }

    private void EnsureCapacity(int count)
    {
        if (_states.Length < count)
            Array.Resize(ref _states, Math.Max(count, _states.Length * 2));
    }
}
