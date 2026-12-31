using Fuju.Input;
using Fuju.Editing;
using Fuju.Typography;

namespace Fuju.RichText;

/// <summary>
/// A rich text editor, as WinUI's <c>RichEditBox</c>: paragraphs with their alignment, indents, lists and spacing, runs
/// of bold, italic, underlined, struck, coloured and linked text in any font and size, and inline images, edited with
/// the platform's keys, the pointer and input methods, laid out by the core's text layout in either direction.
/// </summary>
/// <remarks>
/// <para>
/// Build one with <see cref="RichTextUI.RichEditBox"/>, which styles it as Fluent's text box, or
/// <see cref="RichTextUI.RichTextEditor(RichTextDocument)"/> for the box with its toolbar. The text is a <see cref="RichTextDocument"/>,
/// which may be shared by several editors and changed by code; each change is laid out again where it happened.
/// </para>
/// <para>
/// The formatting keys are WinUI's: <c>Ctrl</c>+<c>B</c>, <c>I</c> and <c>U</c> (<c>Cmd</c> on a Mac) toggle bold,
/// italic and underline over the selection, or for what is typed next at a caret. <c>Enter</c> starts a paragraph and
/// <c>Shift</c>+<c>Enter</c> breaks the line within it.
/// </para>
/// </remarks>
public sealed partial class RichTextNode : Scroller, ITextInputTarget
{
    private readonly RichTextDocument _document;
    private readonly DocumentTextSource _source;
    private readonly TextLayout _layout;
    private readonly CaretLayer _caretLayer;
    private readonly CaretBlinker _blinker;
    private readonly EdgeScroller _edge;
    private readonly Action<RichTextChange> _onDocumentChanged;
    private readonly Action<InlineObject> _onObjectChanged;
    private TextPosition _caret;
    private int _anchor;
    private float _goalX = float.NaN;
    private double _top;
    private Size _viewport;
    private Edges _padding;
    private CharacterFormat? _typingFormat;
    private int _selectionVersion;
    private bool _readOnly;
    private bool _editing;
    private bool _continuesEdit; // The caret moves because of an edit, which the next edit may continue in the same undo step.
    private bool _following;
    private bool _rtl;
    private bool _layoutRtl;
    private readonly Rect[] _rects = new Rect[32];

    /// <summary>Creates an editor of a document.</summary>
    /// <param name="document">The document; a new empty one when null.</param>
    public RichTextNode(RichTextDocument? document = null)
        : base(ScrollAxes.Vertical)
    {
        _document = document ?? new RichTextDocument();
        _source = new DocumentTextSource(_document);
        _layout = new TextLayout(_source);
        _layout.UseJustification();
        _caretLayer = new CaretLayer(this);
        AddChild(_caretLayer);
        AddBars();
        _blinker = new CaretBlinker(_caretLayer, () => IsFocused && !ShowsSelection);
        _edge = new EdgeScroller(this, SelectTo);
        _onDocumentChanged = OnDocumentChanged;
        _onObjectChanged = OnObjectChanged;
        this.OnKeyDown(OnKeyDown);
        this.OnPointerPressed(OnPointerPressed);
        this.Draggable(OnDrag, pointers: DragPointers.Mouse | DragPointers.Pen);
        this.OnFocusChanged(OnFocusChanged);
    }

    /// <summary>The document edited.</summary>
    public RichTextDocument Document => _document;

    /// <summary>
    /// The caret: where typing goes, and the selection's moving end. It is an offset of the document: what an input method
    /// is composing, shown in the selection's place, does not move it.
    /// </summary>
    public TextPosition Caret
    {
        get
        {
            Get(ref _selectionVersion);
            return _caret;
        }
    }

    /// <summary>The selection's fixed end: where it was started.</summary>
    public int Anchor
    {
        get
        {
            Get(ref _selectionVersion);
            return _anchor;
        }
    }

    /// <summary>The selection's start (the smaller of the anchor and the caret).</summary>
    public int SelectionStart => Math.Min(Anchor, Caret.Index);

    /// <summary>The selection's end (the larger of the anchor and the caret).</summary>
    public int SelectionEnd => Math.Max(Anchor, Caret.Index);

    /// <summary>Whether text is selected.</summary>
    public bool HasSelection => _anchor != _caret.Index;

    /// <summary>Whether the user may not change the text (code still may). Selecting and copying still work.</summary>
    public bool IsReadOnly
    {
        get => Get(ref _readOnly);
        set
        {
            if (value)
                EndComposition();
            Set(ref _readOnly, value);
            InvalidateSemantics();
        }
    }

    /// <summary>
    /// The character format of the selection, with the properties that differ across it marked mixed
    /// (<see cref="FormatEffect.Undefined"/>); at a caret, the format typing there takes, with a toggle made at the
    /// caret applied. Tracked: a toolbar that reads it follows the selection and the text.
    /// </summary>
    public CharacterFormatState SelectionFormat
    {
        get
        {
            Get(ref _selectionVersion);
            _ = _document.Version;
            int start = SelectionStart, end = SelectionEnd;
            if ((start == end || _composing) && _typingFormat is { } typing)
                return new CharacterFormatState(typing, CharacterProperties.None);
            return _document.GetCharacterFormatState(start, end);
        }
    }

    /// <summary>The paragraph format of the paragraphs the selection touches, with those that differ marked mixed. Tracked.</summary>
    public ParagraphFormatState SelectionParagraphFormat
    {
        get
        {
            Get(ref _selectionVersion);
            _ = _document.Version;
            return _document.GetParagraphFormatState(SelectionStart, SelectionEnd);
        }
    }

    /// <summary>Whether the editor lays out right to left, as of its last layout. Tracked: a toolbar's alignment icons follow it.</summary>
    public bool IsRightToLeftLayout => Get(ref _layoutRtl);

    /// <summary>The text layout, for tests and for code that measures where text is.</summary>
    public TextLayout Layout => _layout;

    /// <summary>How far the text is scrolled down, in logical pixels, in double precision.</summary>
    public double ScrollTop => _top;

    /// <summary>Raised when a link is followed: clicked with <c>Ctrl</c> (<c>Cmd</c> on a Mac), as word processors follow links.</summary>
    public event Action<string>? LinkInvoked;

    // ---- Selection ----

    /// <summary>
    /// Selects a range: from the anchor to the caret, which may be before it. What an input method is composing is
    /// entered as it stands first, and the offsets move with the text.
    /// </summary>
    /// <param name="anchor">The fixed end.</param>
    /// <param name="caret">The moving end, where the caret is drawn.</param>
    public void Select(int anchor, int caret)
    {
        if (_composing)
        {
            anchor = AfterCommit(anchor, shown: false);
            caret = AfterCommit(caret, shown: false);
            CommitComposition();
        }

        int length = _document.LengthUntracked;
        SetSelection(Math.Clamp(anchor, 0, length), new TextPosition(Math.Clamp(caret, 0, length)));
    }

    /// <summary>Selects the whole text.</summary>
    public void SelectAll() => Select(0, _document.LengthUntracked);

    private void SetSelection(int anchor, TextPosition caret, bool keepGoal = false)
    {
        if (!keepGoal)
            _goalX = float.NaN;
        if (anchor == _anchor && caret == _caret)
            return;
        _anchor = anchor;
        _caret = caret;
        _typingFormat = null; // Win32 EM_SETCHARFORMAT: a format set at the insertion point lasts "until the insertion point changes".
        if (!_continuesEdit)
            _document.EndCoalescing();
        Changed(ref _selectionVersion);
        _blinker.Restart();
        _caretLayer.InvalidatePaint();
        InvalidatePaint();
        InvalidateSemantics();
        RevealCaret();
    }

    private void MoveTo(TextPosition position, bool extend, bool keepGoal = false) =>
        SetSelection(extend ? _anchor : position.Index, position, keepGoal);

    private (int Anchor, int Caret) SelectionTuple => (_anchor, _caret.Index);

    // ---- Formatting ----

    /// <summary>
    /// Sets or toggles bold, italic, underline or strikethrough over the selection, as WinUI's
    /// <c>ITextCharacterFormat</c> properties take a <see cref="FormatEffect"/>. At a caret it applies to what is typed
    /// there next, until the caret moves (Win32's <c>EM_SETCHARFORMAT</c>: "If the selection is empty, the character
    /// formatting is applied to the insertion point, and the new character format is in effect only until the
    /// insertion point changes", https://learn.microsoft.com/windows/win32/controls/em-setcharformat).
    /// </summary>
    /// <param name="property">One of <see cref="CharacterProperties.Bold"/>, <see cref="CharacterProperties.Italic"/>,
    /// <see cref="CharacterProperties.Underline"/> or <see cref="CharacterProperties.Strikethrough"/>.</param>
    /// <param name="effect">On, off or toggle.</param>
    public void ApplyCharacterFormat(CharacterProperties property, FormatEffect effect)
    {
        if (IsReadOnly || effect == FormatEffect.Undefined)
            return;
        if (!HasSelection || _composing)
        {
            CharacterFormatState state = SelectionFormatUntracked();
            bool on = RichTextDocument.ResolveEffect(state, property, effect);
            SetTypingFormat(RichTextDocument.WithProperty(state.Format, property, on));
            return;
        }

        WithStep(() => _document.ApplyCharacterFormat(SelectionStart, SelectionEnd, property, effect));
    }

    /// <summary>Changes the character format of the selection, or at a caret of what is typed there next.</summary>
    /// <param name="change">The change, applied to each run's format.</param>
    public void FormatCharacters(Func<CharacterFormat, CharacterFormat> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (IsReadOnly)
            return;
        if (!HasSelection || _composing)
        {
            SetTypingFormat(change(SelectionFormatUntracked().Format));
            return;
        }

        WithStep(() => _document.FormatCharacters(SelectionStart, SelectionEnd, change));
    }

    /// <summary>Changes the format of the paragraphs the selection touches.</summary>
    /// <param name="change">The change, applied to each paragraph's format.</param>
    public void FormatParagraphs(Func<ParagraphFormat, ParagraphFormat> change)
    {
        ArgumentNullException.ThrowIfNull(change);
        if (IsReadOnly)
            return;
        CommitComposition();
        int start = _anchor, end = _caret.Index;
        WithStep(() => _document.FormatParagraphs(Math.Min(start, end), Math.Max(start, end), change));
    }

    /// <summary>Aligns the paragraphs the selection touches.</summary>
    /// <param name="alignment">The alignment.</param>
    public void SetAlignment(ParagraphAlignment alignment) => FormatParagraphs(f => f with { Alignment = alignment });

    /// <summary>
    /// Makes the paragraphs the selection touches items of a list of a kind, or, when they all are already, plain
    /// paragraphs again, as a word processor's list button toggles.
    /// </summary>
    /// <param name="kind">The kind of list.</param>
    public void ToggleList(ListKind kind)
    {
        ParagraphFormatState state = SelectionParagraphFormatUntracked();
        bool all = state.List == kind;
        FormatParagraphs(f => f with { List = all ? ListKind.None : kind, HeadingLevel = all ? f.HeadingLevel : 0 });
    }

    /// <summary>Makes the paragraphs the selection touches headings of a level, or body paragraphs for 0.</summary>
    /// <param name="level">0 to 6.</param>
    public void SetHeading(int level)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(level);
        ArgumentOutOfRangeException.ThrowIfGreaterThan(level, 6);
        FormatParagraphs(f => f with { HeadingLevel = level, List = level > 0 ? ListKind.None : f.List });
    }

    /// <summary>
    /// Indents the paragraphs the selection touches one step further, or back with <paramref name="outdent"/>: a list
    /// item by a level, another paragraph by <see cref="RichTextTokens.ListIndent"/>.
    /// </summary>
    /// <param name="outdent">Whether to indent less.</param>
    public void Indent(bool outdent = false) => FormatParagraphs(f => f.List != ListKind.None
        ? f with { ListLevel = Math.Clamp(f.ListLevel + (outdent ? -1 : 1), 0, 8) }
        : f with { StartIndent = Math.Max(0, f.StartIndent + (outdent ? -RichTextTokens.ListIndent : RichTextTokens.ListIndent)) });

    /// <summary>
    /// Links the selection to an address, or removes its link for null. At a caret, inserts the address as linked text:
    /// WinUI's <c>ITextRange.Link</c> needs a nondegenerate range
    /// (https://learn.microsoft.com/windows/windows-app-sdk/api/winrt/microsoft.ui.text.itextrange.link).
    /// </summary>
    /// <param name="url">The address, or null to unlink.</param>
    public void SetLink(string? url)
    {
        if (IsReadOnly)
            return;
        CommitComposition();
        if (HasSelection)
        {
            FormatCharacters(f => f with { Link = url });
            return;
        }

        if (string.IsNullOrEmpty(url))
            return;
        CharacterFormat format = SelectionFormatUntracked().Format with { Link = url };
        InsertFragment(RichTextFragment.FromText(url, format, _document.GetParagraphFormat(_document.GetParagraphOf(_caret.Index))));
    }

    /// <summary>Replaces the selection with an inline object, such as an <see cref="InlineImage"/>.</summary>
    /// <param name="obj">The object.</param>
    public void InsertObject(InlineObject obj)
    {
        ArgumentNullException.ThrowIfNull(obj);
        if (IsReadOnly)
            return;
        var builder = new RichTextBuilder();
        builder.AppendObject(obj, SelectionFormatUntracked().Format);
        InsertFragment(builder.ToFragment());
    }

    /// <summary>Replaces the selection with formatted text, as a paste does.</summary>
    /// <param name="fragment">The text with its formats.</param>
    public void InsertFragment(RichTextFragment fragment)
    {
        ArgumentNullException.ThrowIfNull(fragment);
        if (IsReadOnly)
            return;
        CommitComposition();
        int start = SelectionStart, end = SelectionEnd;
        (int, int) before = SelectionTuple;
        _editing = true;
        try
        {
            _document.Replace(start, end, fragment);
        }
        finally
        {
            _editing = false;
        }

        int caret = start + fragment.Text.Length;
        _document.SetStepSelections(before, (caret, caret));
        SetSelection(caret, new TextPosition(caret));
    }

    /// <summary>Undoes the last edit and selects what it changed back.</summary>
    /// <returns>Whether there was one.</returns>
    public bool Undo()
    {
        if (IsReadOnly)
            return false;
        CommitComposition();
        if (!Step(undo: true))
            return false;
        return true;
    }

    /// <summary>Redoes the last edit undone.</summary>
    /// <returns>Whether there was one.</returns>
    public bool Redo()
    {
        if (IsReadOnly)
            return false;
        EndComposition(); // Entering it would leave nothing to redo.
        return Step(undo: false);
    }

    private bool Step(bool undo)
    {
        _editing = true;
        UndoStep? step;
        bool done;
        try
        {
            done = undo ? _document.UndoStep(out step) : _document.RedoStep(out step);
        }
        finally
        {
            _editing = false;
        }

        if (!done || step is null)
            return false;
        if (step.HasSelections)
        {
            (int anchor, int caret) = undo ? step.Before : step.After;
            Select(anchor, caret);
        }
        else
        {
            Select(_anchor, _caret.Index);
        }

        return true;
    }

    private void SetTypingFormat(CharacterFormat format)
    {
        _typingFormat = format;
        Changed(ref _selectionVersion);
        if (_composing)
            OnCompositionChanged(); // It shows in the format typing takes.
    }

    private CharacterFormatState SelectionFormatUntracked()
    {
        int start = Math.Min(_anchor, _caret.Index), end = Math.Max(_anchor, _caret.Index);
        if ((start == end || _composing) && _typingFormat is { } typing)
            return new CharacterFormatState(typing, CharacterProperties.None);
        return _document.GetCharacterFormatState(start, end);
    }

    private ParagraphFormatState SelectionParagraphFormatUntracked() =>
        _document.GetParagraphFormatState(Math.Min(_anchor, _caret.Index), Math.Max(_anchor, _caret.Index));

    /// <summary>Runs a formatting change as one undo step that puts the selection back.</summary>
    private void WithStep(Action change)
    {
        CommitComposition();
        (int, int) selection = SelectionTuple;
        _editing = true;
        try
        {
            change();
        }
        finally
        {
            _editing = false;
        }

        _document.SetStepSelections(selection, selection);
        Changed(ref _selectionVersion);
    }

    // ---- Following the document ----

    /// <inheritdoc/>
    protected override void OnMount()
    {
        base.OnMount();
        Follow(true);
        if (IsFocused)
            _blinker.Start();
    }

    /// <inheritdoc/>
    protected override void OnUnmount()
    {
        EndComposition();
        _blinker.Stop();
        _edge.Stop();
        Follow(false);
        base.OnUnmount();
    }

    private void Follow(bool follow)
    {
        if (follow == _following)
            return;
        _following = follow;
        if (follow)
        {
            _document.DocumentChanged += _onDocumentChanged;
            _source.ObjectChanged += _onObjectChanged;
            _layout.InvalidateAll(); // The document may have changed while the editor was not shown.
            _source.Clear();
            ClampSelection();
        }
        else
        {
            _document.DocumentChanged -= _onDocumentChanged;
            _source.ObjectChanged -= _onObjectChanged;
            _source.Clear();
        }
    }

    private void OnDocumentChanged(RichTextChange change)
    {
        int composed = _source.ComposedParagraph, covered = _source.CoveredParagraphs, added = _source.AddedParagraphs;
        switch (change.Kind)
        {
            case RichTextChangeKind.Text:
                if (!_editing && !(_composing && TryMoveReplaced(change)))
                {
                    // Someone else's edit: the selection keeps to the text it was on.
                    ClearComposition();
                    _anchor = MapThrough(change, _anchor);
                    _caret = new TextPosition(MapThrough(change, _caret.Index), _caret.Affinity);
                }

                _source.Show(CurrentComposition);
                int first = change.FirstParagraph, last = first + change.RemovedBreaks;
                if (composed >= 0 && last >= composed && first < composed + covered)
                {
                    // In the paragraphs the composition is in: they are read from the document again.
                    first = Math.Min(first, composed);
                    int count = Math.Max(last, composed + covered - 1) - first + 1;
                    _layout.EditParagraphs(first, count + added, count + change.InsertedBreaks - change.RemovedBreaks + _source.AddedParagraphs, 0);
                    break;
                }

                int local = change.Start - _document.GetParagraphStart(first);
                _layout.EditParagraphs(composed >= 0 && first > composed ? first + added : first, change.RemovedBreaks + 1, change.InsertedBreaks + 1, Math.Max(0, local));
                break;
            case RichTextChangeKind.Characters or RichTextChangeKind.Paragraphs:
                _source.Show(CurrentComposition);
                for (int p = change.FirstParagraph; p <= change.FirstParagraph + change.RemovedBreaks; p++)
                    _layout.InvalidateParagraph(_source.ParagraphOfDocument(p));
                break;
            default:
                ClearComposition();
                _source.Show(null);
                _source.Clear();
                _layout.InvalidateAll();
                ClampSelection();
                break;
        }

        _textInputVersion++;
        Changed(ref _selectionVersion);
        InvalidateLayout();
        InvalidatePaint();
        _caretLayer.InvalidatePaint();
        InvalidateSemantics();
    }

    private static int MapThrough(in RichTextChange change, int offset)
    {
        if (offset <= change.Start)
            return offset;
        if (offset >= change.Start + change.RemovedLength)
            return offset + change.InsertedLength - change.RemovedLength;
        return change.Start + change.InsertedLength;
    }

    private void ClampSelection()
    {
        int length = _document.LengthUntracked;
        _anchor = Math.Clamp(_anchor, 0, length);
        _caret = new TextPosition(Math.Clamp(_caret.Index, 0, length), _caret.Affinity);
    }

    private void OnObjectChanged(InlineObject obj)
    {
        // An object's size or look changed: lay its paragraphs out again, which is cheap for the paragraphs that kept
        // their text (the layout keeps their shaping).
        _layout.InvalidateAll();
        InvalidateLayout();
        InvalidatePaint();
    }

    private void OnFocusChanged(bool focused)
    {
        if (focused)
        {
            _blinker.Start();
        }
        else
        {
            CommitComposition();
            _blinker.Stop();
            _edge.Stop();
        }

        InvalidatePaint();
        _caretLayer.InvalidatePaint();
    }

    // ---- Layout ----

    /// <inheritdoc/>
    protected override Size MeasureContent(LayoutPass pass, in Constraints constraints, in Edges padding)
    {
        _padding = padding;
        Theme theme = WindowHost?.Theme ?? AppTheme.Light;
        if (_source.Prepare(pass.TextSystem, theme))
        {
            _layout.InvalidateAll();
            _markers.Clear();
        }

        _paintTextSystem = pass.TextSystem;
        _rtl = pass.IsRightToLeft;
        if (_layoutRtl != _rtl)
            Set(ref _layoutRtl, _rtl);
        float width = float.IsFinite(constraints.MaxWidth) ? constraints.MaxWidth : 400; // Ours: a width for an unbounded row.
        float textWidth = MathF.Max(0, width - padding.Left - padding.Right);
        _layout.Layout(pass.TextSystem, new TextLayoutOptions(_source.BodyFont, _source.BodySize)
        {
            IsRightToLeft = pass.IsRightToLeft,
            Direction = TextDirection.Auto,
            MaxWidth = textWidth,
            Wrapping = TextWrapping.Wrap,
        });
        _layout.AlignWidth = textWidth;
        float contentHeight = (float)_layout.TotalHeight;
        float height = float.IsFinite(constraints.MaxHeight)
            ? constraints.MaxHeight
            : contentHeight + padding.Top + padding.Bottom;
        Size box = constraints.Constrain(new Size(width, height));
        _viewport = new Size(MathF.Max(0, box.Width - padding.Left - padding.Right), MathF.Max(0, box.Height - padding.Top - padding.Bottom));
        _top = Math.Clamp(_top, 0, MaxTop);
        Record();
        _caretLayer.Measure(pass, Constraints.Tight(box));
        _caretLayer.SetPosition(default);
        LayoutBars(pass, box);
        if (_revealPending)
        {
            _revealPending = false;
            RevealCaretNow();
        }

        return new Size(_viewport.Width, _viewport.Height);
    }

    private double MaxTop => Math.Max(0, _layout.TotalHeight - _viewport.Height);

    private void Record() =>
        SetMetrics(new Point(0, (float)_top), _viewport, new Size(_viewport.Width, (float)_layout.TotalHeight));

    /// <inheritdoc/>
    protected override Action HoldPlace()
    {
        (double top, bool reveal) = (_top, _revealPending);
        return () =>
        {
            if (top == _top && reveal == _revealPending)
                return;
            (_top, _revealPending) = (top, reveal);
            InvalidateLayout();
        };
    }

    /// <inheritdoc/>
    protected override void ScrollByCore(float dx, float dy) => ScrollToTop(_top + dy);

    /// <inheritdoc/>
    protected override void ScrollToCore(Point offset) => ScrollToTop(offset.Y);

    /// <inheritdoc/>
    protected override bool CanScroll(bool vertical, bool forward) =>
        vertical && (forward ? _top < MaxTop - 0.01 : _top > 0.01);

    /// <inheritdoc/>
    protected override void RevealCore(Node descendant, ScrollAlignment alignment)
    {
        // The editor draws its text; it has no nodes inside to reveal.
    }

    private void ScrollToTop(double top)
    {
        top = Math.Clamp(top, 0, MaxTop);
        if (top == _top)
            return;
        _top = top;
        Record();
        InvalidatePaint();
        _caretLayer.InvalidatePaint();
        InvalidateSemantics();
    }

    private bool _revealPending;

    /// <summary>Scrolls the caret into view after the next layout, which places it.</summary>
    private void RevealCaret()
    {
        _revealPending = true;
        InvalidateLayout();
    }

    private void RevealCaretNow()
    {
        if (_layout.ParagraphCount == 0)
            return;
        Rect caret = _layout.CaretRect(ShownCaret);
        double top = _top;
        if (caret.Y < top)
            top = caret.Y;
        else if (caret.Y + caret.Height > top + _viewport.Height)
            top = caret.Y + caret.Height - _viewport.Height;
        ScrollToTop(top);
    }

    // ---- Coordinates ----

    /// <summary>Where layout coordinates start, in the editor's own: its padding's corner.</summary>
    private Point Origin => new(_padding.Left, _padding.Top);

    /// <summary>The caret stop of the text shown nearest a point in the editor's coordinates.</summary>
    private TextPosition HitTest(Point point) =>
        _layout.HitTest(new Point(point.X - _padding.Left, point.Y - _padding.Top), _top);

    /// <summary>The caret's rectangle at a position of the text shown, in the editor's coordinates.</summary>
    internal Rect CaretBox(TextPosition position)
    {
        Rect r = _layout.CaretRect(position, _top);
        return new Rect(r.X + _padding.Left, r.Y + _padding.Top, RichTextTokens.CaretWidth, r.Height);
    }

    /// <summary>Draws the caret above the text, so that its blink repaints only itself.</summary>
    private sealed class CaretLayer(RichTextNode editor) : Node
    {
        protected override void PaintContent(PaintContext context)
        {
            if (!editor.IsFocused || editor.ShowsSelection || !editor._blinker.IsOn || editor._layout.ParagraphCount == 0)
                return;
            Rect caret = editor.CaretBox(editor.ShownCaret);
            float x = editor.IsRightToLeftAt(editor.ShownCaret) ? caret.X - RichTextTokens.CaretWidth + 1 : caret.X;
            context.FillRect(new Rect(x, caret.Y, RichTextTokens.CaretWidth, caret.Height), context.Theme.Get(RichTextTokens.Caret));
        }
    }

    private bool IsRightToLeftAt(TextPosition position) =>
        _layout.Paragraph(_layout.ParagraphOf(position.Index)).IsRightToLeft;
}
