using Fuju.Editing;
using Fuju.Fluent;
using Fuju.Input;
using Fuju.Typography;

namespace Fuju.Editor;

/// <summary>
/// The code editor made by <see cref="EditorUI.CodeEditor(CodeDocument)"/>: a line-number gutter beside a scrolling
/// view of the document, which shapes and paints only the lines in sight; a caret for each selection; and a find and
/// replace bar above the text when it is open. It edits a <see cref="CodeDocument"/>, its own or one it is given.
/// </summary>
public sealed partial class CodeEditorNode : Layout
{
    /// <summary>Space between the frame and the text, and between the gutter's numbers and its edges.</summary>
    internal const float TextPadding = 8;
    internal const float TopPadding = 4;
    internal const float GutterPadding = 12;

    private static Style? s_style;

    private readonly EditorModel _model;
    private readonly FindModel _find;
    private readonly EditorText _text;
    private readonly TokenWriter _tokens = new();
    private readonly EditorSurface _surface;
    private readonly ScrollViewNode _scroll;
    private readonly GutterNode _gutter;
    private readonly CaretBlinker _blinker;
    private FindBar? _findBar;
    private Func<string>? _boundText;
    private Action<string>? _setBoundText;
    private string? _pushedText;
    private bool _wordWrap;
    private bool _fontLigatures;
    private bool _lineNumbers = true;
    private bool _highlightCurrentLine = true;
    private TextStyle? _style;
    private float _lineHeight = 20;
    private float _ascent = 14 * 0.8f;
    private float _descent = 14 * 0.2f;
    private bool _revealPending;

    // Where a layout scrolled to show the caret, and the view it did so in, until that is painted.
    private (Size Viewport, Point Offset)? _revealed;
    private int _bracket = -1, _bracketMatch = -1;

    internal CodeEditorNode(CodeDocument document)
    {
        _model = new EditorModel(document);
        _text = new EditorText(document);
        _model.Layout = new ViewLayout(this);
        _model.SelectionsChanged = OnSelectionsChanged;
        _model.CompositionChanged = OnCompositionChanged;
        _model.DocumentChanged = OnDocumentChanged;
        _model.EditCompleted = OnEditCompleted;
        _find = new FindModel(_model) { Changed = OnFindChanged };
        _surface = new EditorSurface(this);
        // The core's blink, as its text boxes': the system's period and setting, on the window's clock, the caret layer
        // repainted alone at each toggle.
        _blinker = new CaretBlinker(_surface.CaretNode, () => CaretShown);
        _scroll = UI.ScrollView(_surface, ScrollAxes.Both);
        _scroll.FlowDirection = LayoutDirection.LeftToRight; // Code reads left to right in any interface.
        _scroll.Focusable(false); // The editor takes focus, and the keys.
        _gutter = new GutterNode(this);
        AddChild(_gutter);
        AddChild(_scroll);
        this.Style(s_style ??= Freeze(new Style()
                .Background(EditorTokens.Background)
                .BorderColor(FluentStrokes.TextControlElevationBorder)
                .BorderWidth(1)
                .CornerRadius(FluentMetrics.ControlCornerRadius)
                .Focused(static s => s.BorderColor(FluentStrokes.TextControlElevationBorderFocused).BorderWidth(new Insets(1, 1, 1, 2)))))
            .Padding(1, 1, 1, 2)
            .Clip()
            .Focusable()
            .OnControlKeyDown(OnKey)
            .OnFocusChanged(OnFocusChanged)
            .ContextMenu(ContextMenuEntries());
        Binding<Point>.Start(this, () => _scroll.ScrollOffset, static (node, _) => ((CodeEditorNode)node).OnScrolled());
        Binding<Size>.Start(this, () => _scroll.ViewportSize, static (node, _) => ((CodeEditorNode)node).OnViewportResized());
    }

    // ---- Options ----

    /// <summary>The document the editor shows and edits.</summary>
    public CodeDocument Document
    {
        get => _model.Document;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (ReferenceEquals(value, _model.Document))
                return;
            if (IsMounted)
                Document.DiagnosticsChanged -= OnDiagnosticsChanged;
            _model.SetDocument(value);
            if (IsMounted)
                Document.DiagnosticsChanged += OnDiagnosticsChanged;
            _text.SetDocument(value);
            OnDocumentReplaced();
        }
    }

    /// <summary>The language the text is coloured and edited as; <see cref="SyntaxLanguage.PlainText"/> by default.</summary>
    public SyntaxLanguage Language
    {
        get => _model.Language;
        set
        {
            ArgumentNullException.ThrowIfNull(value);
            if (ReferenceEquals(value, _model.Language))
                return;
            _model.Language = value;
            UpdateBrackets();
            _surface.InvalidateChunks();
        }
    }

    /// <summary>How many columns a tab advances to; 4 by default.</summary>
    public int TabSize
    {
        get => _model.TabSize;
        set
        {
            value = Math.Clamp(value, 1, 16);
            if (value == _model.TabSize)
                return;
            _model.TabSize = value;
            InvalidateText();
        }
    }

    /// <summary>Whether <c>Tab</c> and indentation insert spaces (on by default) or tabs.</summary>
    public bool InsertSpaces
    {
        get => _model.InsertSpaces;
        set => _model.InsertSpaces = value;
    }

    /// <summary>Whether long lines wrap at the editor's width instead of scrolling sideways; off by default.</summary>
    public bool WordWrap
    {
        get => _wordWrap;
        set
        {
            if (_wordWrap == value)
                return;
            _wordWrap = value;
            if (value)
                _scroll.ScrollTo(0, _scroll.ScrollOffset.Y);
            InvalidateText();
        }
    }

    /// <summary>
    /// Whether the font's ligatures and contextual alternates show, such as an arrow for <c>=></c> in a font made for code;
    /// off by default, so that every character keeps its own shape. The core's <c>.FontFeatures(...)</c> on the editor sets
    /// single features, these among them, and wins over this.
    /// </summary>
    public bool FontLigatures
    {
        get => _fontLigatures;
        set
        {
            if (_fontLigatures == value)
                return;
            _fontLigatures = value;
            OnInheritedTextChanged();
        }
    }

    /// <summary>Whether the gutter shows line numbers; on by default.</summary>
    public bool ShowLineNumbers
    {
        get => _lineNumbers;
        set
        {
            if (_lineNumbers == value)
                return;
            _lineNumbers = value;
            _gutter.IsVisible = value;
            InvalidateLayout();
        }
    }

    /// <summary>Whether the lines holding a caret are highlighted; on by default.</summary>
    public bool HighlightCurrentLine
    {
        get => _highlightCurrentLine;
        set
        {
            if (_highlightCurrentLine == value)
                return;
            _highlightCurrentLine = value;
            _surface.InvalidateChunks();
        }
    }

    /// <summary>Whether the text can be read, selected and copied but not changed.</summary>
    public bool IsReadOnly
    {
        get => _model.IsReadOnly;
        set
        {
            if (_model.IsReadOnly == value)
                return;
            if (value)
                _model.EndComposition();
            _model.IsReadOnly = value;
            _findBar?.OnReadOnlyChanged();
            InvalidateSemantics();
        }
    }

    /// <summary>
    /// The selections, ascending; the editor has at least one, which is a caret when it is empty. They are ranges of the
    /// document: while an input method composes, the primary one is the text the composition is to replace.
    /// </summary>
    public IReadOnlyList<EditorSelection> Selections => _model.Selections;

    /// <summary>The primary selection: the one the find bar, the input method and the view follow.</summary>
    public EditorSelection Selection => _model.Primary;

    /// <summary>
    /// Selects a range (one selection, the others dropped) and scrolls it into view. What an input method is composing is
    /// entered as it stands first, and the offsets move with the text.
    /// </summary>
    public void Select(int anchor, int caret)
    {
        _model.SetSelection(anchor, caret);
        RevealCaret();
    }

    /// <summary>Moves the caret to the start of a line (counted from 1, as the gutter shows it) and scrolls it into view.</summary>
    public void GoToLine(int lineNumber)
    {
        int line = Math.Clamp(lineNumber - 1, 0, Document.LineCount - 1);
        int offset = Document.GetLineStart(line);
        Select(offset, offset);
    }

    /// <summary>Opens the find bar (with <paramref name="replace"/>, its replace row), seeded with the selected text.</summary>
    public void OpenFind(bool replace = false) => ShowFindBar(replace ? FindBarMode.Replace : FindBarMode.Find, FocusOrigin.Program);

    /// <summary>Opens the bar that moves the caret to a line by its number.</summary>
    public void OpenGoToLine() => ShowFindBar(FindBarMode.GoToLine, FocusOrigin.Program);

    internal bool IsFindBarOpen => _findBar is { } bar && bar.Root.IsVisible && bar.Mode != FindBarMode.GoToLine;

    private int _gutterDigits;

    /// <summary>The gutter is as wide as the largest line number: the editor lays out again when that gains or loses a digit.</summary>
    internal void UpdateGutterWidth()
    {
        int digits = GutterNode.Digits(_model.Document.Rope.LineCount);
        if (digits == _gutterDigits)
            return;
        _gutterDigits = digits;
        InvalidateLayout();
    }

    /// <summary>Opens the bar in a mode, its field focused as a shortcut (the keyboard) or the program gives focus.</summary>
    private void ShowFindBar(FindBarMode mode, FocusOrigin origin)
    {
        DismissDiagnostic();
        if (_findBar is null)
        {
            _findBar = new FindBar(this);
            AddChild(_findBar.Root);
        }

        _findBar.Open(mode, origin);
        _surface.InvalidateChunks();
    }

    /// <summary>Closes the find bar, and gives focus back to the text.</summary>
    internal void CloseFindBar()
    {
        if (_findBar is not { } bar || !bar.Root.IsVisible)
            return;

        // Focus was in the bar: back to the text before the bar goes, without scrolling, so that the page and the user's
        // place stay where they are.
        if (WindowHost?.FocusedNode is { } focused && !ReferenceEquals(focused, this) && bar.Root.IsAncestorOrSelf(focused))
            Focus(FocusOrigin.Program, preventScroll: true);
        bar.Root.IsVisible = false;
        _surface.InvalidateChunks();
    }

    internal EditorModel Model => _model;

    internal FindModel Find => _find;

    /// <summary>The text laid out.</summary>
    internal EditorText Text => _text;

    internal TokenWriter Tokens => _tokens;

    internal ScrollViewNode ScrollView => _scroll;

    internal EditorSurface Surface => _surface;

    internal float LineHeight => _lineHeight;

    internal float Ascent => _ascent;

    internal float Descent => _descent;

    internal float FontSize => _text.Size;

    internal int BracketOffset => _bracket;

    internal int BracketMatchOffset => _bracketMatch;

    internal bool CaretVisible => _blinker.IsOn;

    internal bool CaretShown => IsFocused && IsEffectivelyEnabled;

    private static Style Freeze(Style style)
    {
        style.Freeze();
        return style;
    }

    // ---- Binding ----

    /// <summary>Binds the editor to text held elsewhere: shown as it changes, written back after each edit (whole, so a large document is better given as a <see cref="CodeDocument"/>).</summary>
    internal void BindText(Func<string> text, Action<string> setText)
    {
        _boundText = text;
        _setBoundText = setText;
        Binding<string>.Start(this, text, static (node, value) => ((CodeEditorNode)node).OnBoundTextChanged(value));
    }

    private void OnBoundTextChanged(string value)
    {
        if (ReferenceEquals(value, _pushedText) || value == _pushedText)
            return;
        _pushedText = value;
        _model.EndComposition();
        _receiving = true;
        try
        {
            _model.Document.Text = value ?? "";
        }
        finally
        {
            _receiving = false;
        }
    }

    private bool _receiving;

    private void PushBoundText()
    {
        if (_setBoundText is null || _receiving)
            return;
        _pushedText = _model.Document.Text;
        _setBoundText(_pushedText);
    }

    // ---- Lifetime ----

    /// <inheritdoc/>
    protected override void OnMount()
    {
        base.OnMount();
        _model.Reattach();
        Document.DiagnosticsChanged += OnDiagnosticsChanged;
        SyncShownDiagnostic();
        _style = null;
        UpdateMetrics();
        OnDocumentReplaced();
    }

    /// <inheritdoc/>
    protected override void OnUnmount()
    {
        _model.EndComposition();
        Document.DiagnosticsChanged -= OnDiagnosticsChanged;
        DismissDiagnostic();
        _model.Detach();
        _blinker.Stop();
        base.OnUnmount();
    }

    /// <summary>Resolves the editor's font, its size and its line height from the theme; whether they changed.</summary>
    private bool UpdateMetrics()
    {
        if (WindowHost is not { } host)
            return false;
        TextStyle style = EffectiveTheme.Get(EditorTokens.Text);
        if (_style is { } current && current == style)
            return false;
        _style = style;
        FontFeatures? features = host.TextSystem is { } shaping ? EditorMetrics.Features(this, shaping, style, _fontLigatures) : null;
        (_ascent, _descent) = EditorMetrics.Apply(host.TextSystem, style, features, _text);
        _lineHeight = _text.LineHeight;
        if (_text.TextSystem is { } system)
            _gutter.ShapeDigits(system, _text.Font, _text.Size);
        InvalidateText();
        return true;
    }

    /// <inheritdoc/>
    protected override void OnInheritedTextChanged()
    {
        base.OnInheritedTextChanged();
        if (!IsMounted)
            return;
        _style = null; // The features it was resolved with may have changed.
        UpdateMetrics();
        InvalidateLayout();
    }

    /// <summary>Called by the surface as it paints in a theme: a new text style (the theme changed) lays the text out again.</summary>
    internal void CheckStyle()
    {
        if (UpdateMetrics())
            InvalidateLayout();
    }

    /// <summary>Everything about the text's layout changed: the font, the tab size, the wrap width.</summary>
    private void InvalidateText()
    {
        _text.TabSize = _model.TabSize;
        _text.Clear();
        UpdateWrapWidth();
        _gutter.InvalidateLayoutFromEditor();
        _surface.InvalidateAll();
        RevealCaretLater();
    }

    private void UpdateWrapWidth()
    {
        float width = _wordWrap ? MathF.Max(_text.SpaceAdvance * 8, _scroll.ViewportSize.Width - (2 * TextPadding)) : float.PositiveInfinity;
        if (_wordWrap && _scroll.ViewportSize.Width <= 0)
            width = float.PositiveInfinity;
        _text.WrapWidth = width; // The layout breaks its lines again where the width changed.
    }

    private void OnViewportResized()
    {
        if (!IsMounted)
            return;
        // The surface is measured before the scroller reports the height left by a diagnostic message.
        if (_shownDiagnostic is not null)
            _revealPending = true;
        if (_wordWrap)
        {
            UpdateWrapWidth();
            _surface.InvalidateAll();
        }
        else
        {
            _surface.Relayout();
        }

        _gutter.InvalidatePaint();
        InvalidateSemanticText();
    }

    private void OnScrolled()
    {
        if (!IsMounted)
            return;
        _surface.OnScrolled();
        _gutter.InvalidatePaint();
        InvalidateSemanticText();
    }

    // ---- The model's events ----

    // Input methods follow this editor across documents, each with its own version sequence.
    private int _textInputVersion;

    private void OnDocumentReplaced()
    {
        _text.Clear();
        UpdateWrapWidth();
        _find.Invalidate();
        _surface.InvalidateAll();
        _gutter.InvalidateLayoutFromEditor();
        UpdateBrackets();
        _textInputVersion++;
        InvalidateSemantics();
        InvalidateSemanticText();
    }

    private void OnDocumentChanged(DocumentChange change)
    {
        _text.OnChanged(change, _model.Composition);

        _find.Invalidate();
        if (change.IsReset)
            OnDocumentReplaced();
        else
        {
            _surface.OnTextChanged();
            if (change.InsertedLines != change.RemovedLines)
                _gutter.InvalidateLayoutFromEditor();
            _gutter.InvalidatePaint();
            _textInputVersion++;
            InvalidateSemantics();
            InvalidateSemanticText();
        }

        if (_model.IsApplying)
            _pushPending = true;
        else
            PushBoundText();
    }

    /// <summary>What the input method composes changed: it shows here alone, the document unchanged.</summary>
    private void OnCompositionChanged()
    {
        _text.OnComposed(_model.Composition);
        _surface.OnTextChanged();
        _gutter.InvalidatePaint();
        _textInputVersion++;
        InvalidateSemantics();
        InvalidateSemanticText();
    }

    private bool _pushPending;

    /// <summary>An edit of the model's is complete (it may have reported several changes): the bound text is written back once.</summary>
    private void OnEditCompleted()
    {
        if (!_pushPending)
            return;
        _pushPending = false;
        PushBoundText();
    }

    private void OnSelectionsChanged()
    {
        DismissDiagnostic();
        UpdateBrackets();
        _surface.OnSelectionsChanged();
        _gutter.InvalidatePaint();
        if (CaretShown)
            _blinker.Start();
        _blinker.Restart();
        _findBar?.OnSelectionChanged();
        InvalidateSemantics();
        if (!IsSelectingWithPointer)
            RevealCaretLater(); // A drag that selects scrolls at the view's edge only (EdgeScroller).
    }

    /// <summary>Whether a drag on the text or the gutter is selecting.</summary>
    internal bool IsSelectingWithPointer => _pointerSelecting || _gutter.IsSelecting;

    private void OnFindChanged()
    {
        _surface.InvalidateChunks();
        _findBar?.OnMatchesChanged();
    }

    private void UpdateBrackets()
    {
        int bracket = -1, match = -1;
        EditorSelection primary = _model.Primary;
        if (primary.IsEmpty && !_model.IsComposing)
            _model.FindMatchingBracket(primary.Caret, out bracket, out match);
        if (bracket == _bracket && match == _bracketMatch)
            return;
        _bracket = bracket;
        _bracketMatch = match;
        _surface.InvalidateChunks();
    }

    // ---- Geometry ----

    /// <summary>The row an offset of the text shown is on, and its x within the text (from the text's left edge).</summary>
    internal int RowAndX(int offset, out float x) => _text.RowAndX(Math.Clamp(offset, 0, _text.Source.Length), out x);

    /// <summary>The offset of the text shown nearest a point of the surface.</summary>
    private int ShownOffsetAt(Point point) => _text.OffsetAt(new Point(point.X - TextPadding, point.Y - TopPadding));

    /// <summary>The document offset nearest a point of the surface.</summary>
    internal int OffsetAt(Point point) => _model.ToDocument(ShownOffsetAt(point));

    internal float RowTop(int row) => TopPadding + (row * _lineHeight);

    /// <summary>The surface's size: every row's height, and the widest line's width (or the viewport's, wrapping).</summary>
    internal Size ContentSize()
    {
        // A jump can shape a distant line for the first time. Include its wrapped rows and width in the scroll range.
        if (_revealPending && _text.IsReady)
            RowAndX(_model.ShownPrimary.Caret, out _);
        float height = (_text.TotalRows * _lineHeight) + (2 * TopPadding);
        float width = _wordWrap ? 0 : _text.Widest + (2 * TextPadding) + _text.SpaceAdvance;
        return new Size(width, height);
    }

    /// <summary>Scrolls the primary caret into view after the next layout.</summary>
    internal void RevealCaretLater()
    {
        _revealPending = true;
        _revealed = null;
        _surface.Relayout();
    }

    /// <summary>Scrolls the primary caret into view now.</summary>
    internal void RevealCaret()
    {
        _revealPending = true;
        _revealed = null;
        RevealIfPending();
        OnPainting();
    }

    /// <summary>The caret has been brought into view for good: a layout after this leaves the view where it is.</summary>
    internal void OnPainting()
    {
        if (_revealed is null)
            return;
        _revealed = null;
        _revealPending = false;
    }

    /// <summary>
    /// Scrolls the caret into view in a layout, if that was asked for. The request stands until the frame is painted: a
    /// container may try the editor at another size first, and the view then goes back to where it was
    /// (<see cref="LayoutChild.MeasureTrial"/>).
    /// </summary>
    internal void RevealIfPending()
    {
        if (!_revealPending || !IsMounted)
            return;
        Size viewport = _scroll.ViewportSize;
        if (viewport.Height <= 0)
            return;
        Point offset = _scroll.ScrollOffset;
        if (_revealed == (viewport, offset))
            return;
        int row = RowAndX(_model.ShownPrimary.Caret, out float x);
        float top = RowTop(row);
        float y = offset.Y;
        if (top < y)
            y = top - TopPadding;
        else if (top + _lineHeight > y + viewport.Height)
            y = top + _lineHeight + TopPadding - viewport.Height;
        float left = x + TextPadding;
        float sx = offset.X;
        if (!_wordWrap)
        {
            float margin = _text.SpaceAdvance * 4;
            if (left - margin < sx)
                sx = MathF.Max(0, left - margin);
            else if (left + margin > sx + viewport.Width)
                sx = left + margin - viewport.Width;
        }

        if (y != offset.Y || sx != offset.X)
            _scroll.ScrollTo(MathF.Max(0, sx), MathF.Max(0, y));
        _revealed = (viewport, _scroll.ScrollOffset);
        _surface.InvalidateCarets();
    }

    // ---- Layout ----

    /// <inheritdoc/>
    protected override Size Arrange(LayoutChildren children, Constraints constraints)
    {
        UpdateMetrics();
        Size size = constraints.Constrain(new Size(
            float.IsPositiveInfinity(constraints.MaxWidth) ? 480 : constraints.MaxWidth,
            float.IsPositiveInfinity(constraints.MaxHeight) ? 320 : constraints.MaxHeight));
        float height = size.Height;
        float gutterWidth = _lineNumbers ? _gutter.PreferredWidth(GutterPadding) : 0;
        for (int i = 0; i < children.Count; i++)
        {
            LayoutChild child = children[i];
            if (ReferenceEquals(child.Node, _diagnosticBar))
            {
                // Ours: a long message scrolls within a third of the editor so the code stays in sight.
                Size bar = child.Measure(new Constraints(size.Width, size.Width, 0, size.Height / 3));
                height = MathF.Max(0, size.Height - bar.Height);
                child.Place(0, height);
            }
            else if (ReferenceEquals(child.Node, _gutter))
            {
                if (!_lineNumbers)
                    continue;
                child.Measure(Constraints.Tight(new Size(gutterWidth, height)));
                child.Place(0, 0);
            }
            else if (ReferenceEquals(child.Node, _scroll))
            {
                float width = MathF.Max(0, size.Width - gutterWidth);
                child.Measure(Constraints.Tight(new Size(width, height)));
                child.Place(gutterWidth, 0);
            }
            else
            {
                // The find bar, at the top of the text's end side.
                Size bar = child.Measure(Constraints.Loose(new Size(MathF.Min(size.Width, 560), size.Height)));
                float margin = 16;
                child.Place(size.Width - bar.Width - margin, 0); // At the end side: the layout mirrors it.
            }
        }

        if (_revealed is not null)
            RevealIfPending(); // The surface asks as it is laid out, which it is not again when only its place was put back.
        return size;
    }

    // ---- The caret's blinking ----

    private void OnFocusChanged(bool focused)
    {
        if (focused)
            _blinker.Start();
        else
        {
            _model.CommitCompositionAsItStands();
            _blinker.Stop();
        }

        _surface.OnSelectionsChanged();
    }

    /// <summary>Vertical movement and rows for the model, as the view lays lines out.</summary>
    private sealed class ViewLayout(CodeEditorNode owner) : IEditorLayout
    {
        public int PageRows => Math.Max(1, (int)(owner._scroll.ViewportSize.Height / owner._lineHeight) - 1);

        public int MoveRows(int offset, int rows, ref float goal)
        {
            EditorText text = owner._text;
            CodeDocument document = owner._model.Document;
            if (!text.IsReady)
                return offset;
            TextPosition from = new(Math.Clamp(offset, 0, document.Rope.Length));
            if (float.IsNaN(goal))
                goal = text.Layout.CaretRect(from).X;

            // The layout moves to the row a distance away nearest the goal, and says when there is none: then to the
            // text's start or end, as text boxes do.
            if (text.Layout.TryMoveByDistance(from, goal, (double)rows * owner._lineHeight, out TextPosition to))
                return EditorText.OnRow(to);
            return rows < 0 ? 0 : document.Rope.Length;
        }

        public int RowStart(int offset) => owner._text.IsReady ? owner._text.Layout.LineStart(new TextPosition(offset)).Index : LineBound(offset, end: false);

        public int RowEnd(int offset)
        {
            if (!owner._text.IsReady)
                return LineBound(offset, end: true);

            // Before a wrapped row's break (the space it broke at stays on the row), at a line's end otherwise.
            return EditorText.OnRow(owner._text.Layout.LineEnd(new TextPosition(offset)));
        }

        private int LineBound(int offset, bool end)
        {
            int line = owner._model.LineOf(offset);
            return end ? owner._model.LineEnd(line) : owner._model.LineStart(line);
        }
    }
}
