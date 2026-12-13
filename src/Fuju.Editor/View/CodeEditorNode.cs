using Fuju.Animation;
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
    private const float GutterPadding = 12;

    /// <summary>The caret's half-period. Source: 500 ms, WinUI's <c>DEFAULT_TEXTBOX_BLINK_TIME</c> (<c>TextBoxHelpers.cpp</c>), as Fuju's text box.</summary>
    private static readonly TimeSpan BlinkInterval = TimeSpan.FromMilliseconds(500);

    private static Style? s_style;

    private readonly EditorModel _model;
    private readonly FindModel _find;
    private readonly LineLayouts _layouts = new();
    private readonly RowMap _rows = new();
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
    private bool _lineNumbers = true;
    private bool _highlightCurrentLine = true;
    private TextStyle? _style;
    private float _lineHeight = 20;
    private float _ascent = 14 * 0.8f;
    private float _descent = 14 * 0.2f;
    private bool _revealPending;
    private int _bracket = -1, _bracketMatch = -1;

    internal CodeEditorNode(CodeDocument document)
    {
        _model = new EditorModel(document);
        _model.Layout = new ViewLayout(this);
        _model.SelectionsChanged = OnSelectionsChanged;
        _model.DocumentChanged = OnDocumentChanged;
        _model.EditCompleted = OnEditCompleted;
        _find = new FindModel(_model) { Changed = OnFindChanged };
        _blinker = new CaretBlinker(this);
        _surface = new EditorSurface(this);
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
            _model.SetDocument(value);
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
                _model.CancelComposition();
            _model.IsReadOnly = value;
            _findBar?.OnReadOnlyChanged();
            InvalidateSemantics();
        }
    }

    /// <summary>The selections, ascending; the editor has at least one, which is a caret when it is empty.</summary>
    public IReadOnlyList<EditorSelection> Selections => _model.Selections;

    /// <summary>The primary selection: the one the find bar, the input method and the view follow.</summary>
    public EditorSelection Selection => _model.Primary;

    /// <summary>Selects a range (one selection, the others dropped) and scrolls it into view.</summary>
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
    public void OpenFind(bool replace = false) => ShowFindBar(replace ? FindBarMode.Replace : FindBarMode.Find);

    /// <summary>Opens the bar that moves the caret to a line by its number.</summary>
    public void OpenGoToLine() => ShowFindBar(FindBarMode.GoToLine);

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

    private void ShowFindBar(FindBarMode mode)
    {
        if (_findBar is null)
        {
            _findBar = new FindBar(this);
            AddChild(_findBar.Root);
        }

        _findBar.Open(mode);
        _surface.InvalidateChunks();
    }

    /// <summary>Closes the find bar, and gives focus back to the text.</summary>
    internal void CloseFindBar()
    {
        if (_findBar is not { } bar || !bar.Root.IsVisible)
            return;
        bar.Root.IsVisible = false;
        _surface.InvalidateChunks();

        // Focus was in the bar: back to the text. Focus() brings the editor into view, which leaves a page alone while
        // the bar (at the editor's top) shows; the core has no public focus that never scrolls.
        if (WindowHost?.FocusedNode is { } focused && !ReferenceEquals(focused, this) && bar.Root.IsAncestorOrSelf(focused))
            Focus();
    }

    internal EditorModel Model => _model;

    internal FindModel Find => _find;

    internal LineLayouts Layouts => _layouts;

    internal RowMap Rows => _rows;

    internal TokenWriter Tokens => _tokens;

    internal ScrollViewNode ScrollView => _scroll;

    internal EditorSurface Surface => _surface;

    internal float LineHeight => _lineHeight;

    internal float Ascent => _ascent;

    internal float Descent => _descent;

    internal float FontSize => _layouts.Size;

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
        _model.CancelComposition();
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
        _layouts.TextSystem = TextSystemOrNull();
        _style = null;
        UpdateMetrics();
        OnDocumentReplaced();
    }

    /// <inheritdoc/>
    protected override void OnUnmount()
    {
        _model.CancelComposition();
        _model.Detach();
        _blinker.Stop();
        base.OnUnmount();
    }

    /// <summary>
    /// The text system that shapes the editor's lines. The core keeps a window's own text system internal
    /// (<c>WindowHost.TextSystem</c>), so the editor takes the running application's; without one (a test that mounts
    /// the editor alone) lines are laid out in monospace cells and their glyphs are not drawn.
    /// </summary>
    private static ITextSystem? TextSystemOrNull()
    {
        try
        {
            return App.Current.TextSystem;
        }
        catch (InvalidOperationException)
        {
            return null;
        }
    }

    /// <summary>Resolves the editor's font, its size and its line height from the theme; whether they changed.</summary>
    private bool UpdateMetrics()
    {
        if (WindowHost is not { } host)
            return false;
        TextStyle style = host.Theme.Get(EditorTokens.Text);
        if (_style is { } current && current == style)
            return false;
        _style = style;
        ITextSystem? system = _layouts.TextSystem;
        float size = style.Size > 0 ? style.Size : 14;
        _layouts.Size = size;
        if (system is null)
        {
            _layouts.SpaceAdvance = size * 0.6f;
            _ascent = size * 0.8f;
            _descent = size * 0.2f;
        }
        else
        {
            var fallback = system.ResolveFont(new FontDescriptor(null, style.Weight, style.Italic));
            FontId font = fallback;
            foreach (string name in style.Family?.Names ?? [])
            {
                FontId id = system.ResolveFont(new FontDescriptor(name, style.Weight, style.Italic));
                if (id != fallback)
                {
                    font = id;
                    break;
                }
            }

            _layouts.Font = font;
            FontMetrics metrics = system.GetFontMetrics(font, size);
            _ascent = metrics.Ascent;
            _descent = metrics.Descent;
            var buffer = new GlyphBuffer(4);
            system.ShapeRun(" ", new ShapingRun(0, 1, font, size, 0, null), buffer);
            _layouts.SpaceAdvance = buffer.RunCount > 0 && buffer.RunWidths[0] > 0 ? buffer.RunWidths[0] : size * 0.6f;
            _gutter.ShapeDigits(system, font, size);
        }

        _lineHeight = style.LineHeight > 0 ? MathF.Max(style.LineHeight, _ascent + _descent) : MathF.Ceiling((_ascent + _descent) * 1.35f);
        InvalidateText();
        return true;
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
        _layouts.TabSize = _model.TabSize;
        _layouts.Clear();
        UpdateWrapWidth();
        _gutter.InvalidateLayoutFromEditor();
        _surface.InvalidateAll();
        RevealCaretLater();
    }

    private void UpdateWrapWidth()
    {
        float width = _wordWrap ? MathF.Max(_layouts.SpaceAdvance * 8, _scroll.ViewportSize.Width - (2 * TextPadding)) : float.PositiveInfinity;
        if (_wordWrap && _scroll.ViewportSize.Width <= 0)
            width = float.PositiveInfinity;
        if (width != _layouts.WrapWidth || _wordWrap != _rows.IsActive)
        {
            _layouts.WrapWidth = width;
            _layouts.Clear();
            if (_wordWrap)
                _rows.Reset(_model.Document, width, _layouts.SpaceAdvance);
            else
                _rows.Deactivate();
        }
    }

    private void OnViewportResized()
    {
        if (!IsMounted)
            return;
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
    }

    private void OnScrolled()
    {
        if (!IsMounted)
            return;
        _surface.OnScrolled();
        _gutter.InvalidatePaint();
    }

    // ---- The model's events ----

    private void OnDocumentReplaced()
    {
        _layouts.Clear();
        UpdateWrapWidth();
        if (_rows.IsActive)
            _rows.Reset(_model.Document, _layouts.WrapWidth, _layouts.SpaceAdvance);
        _find.Invalidate();
        _surface.InvalidateAll();
        _gutter.InvalidateLayoutFromEditor();
        UpdateBrackets();
        InvalidateSemantics();
    }

    private void OnDocumentChanged(DocumentChange change)
    {
        _layouts.OnChanged(change);
        if (_rows.IsActive)
        {
            _rows.OnChanged(_model.Document, change, _layouts.WrapWidth, _layouts.SpaceAdvance);
            int last = Math.Min(change.FirstLine + change.InsertedLines, _model.Document.Rope.LineCount - 1);
            for (int line = change.FirstLine; line <= last && line < change.FirstLine + 64; line++)
                _rows.Set(line, _layouts.Get(_model.Document, line).RowCount);
        }

        _find.Invalidate();
        if (change.IsReset)
            OnDocumentReplaced();
        else
        {
            _surface.OnTextChanged(change);
            if (change.InsertedLines != change.RemovedLines)
                _gutter.InvalidateLayoutFromEditor();
            _gutter.InvalidatePaint();
        }

        if (!change.IsComposition)
        {
            InvalidateSemantics();
            if (_model.IsApplying)
                _pushPending = true;
            else
                PushBoundText();
        }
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
        UpdateBrackets();
        _surface.OnSelectionsChanged();
        _gutter.InvalidatePaint();
        _blinker.Restart();
        _findBar?.OnSelectionChanged();
        InvalidateSemantics();
        RevealCaretLater();
    }

    private void OnFindChanged()
    {
        _surface.InvalidateChunks();
        _findBar?.OnMatchesChanged();
    }

    private void UpdateBrackets()
    {
        int bracket = -1, match = -1;
        EditorSelection primary = _model.Primary;
        if (primary.IsEmpty)
            _model.FindMatchingBracket(primary.Caret, out bracket, out match);
        if (bracket == _bracket && match == _bracketMatch)
            return;
        _bracket = bracket;
        _bracketMatch = match;
        _surface.InvalidateChunks();
    }

    // ---- Geometry ----

    /// <summary>The row a document offset is shown on, and its x within the text (from the text's left edge).</summary>
    internal int RowAndX(int offset, out float x)
    {
        CodeDocument document = _model.Document;
        offset = Math.Clamp(offset, 0, document.Rope.Length);
        int line = document.Rope.LineOf(offset);
        int column = offset - document.Rope.LineStart(line);
        LineLayout layout = _layouts.Get(document, line);
        SyncRows(line, layout);
        int rowInLine = layout.RowOf(column);
        x = layout.XIn(rowInLine, column);
        return _rows.RowOf(line) + rowInLine;
    }

    /// <summary>The document offset nearest a point of the surface.</summary>
    internal int OffsetAt(Point point)
    {
        CodeDocument document = _model.Document;
        int totalRows = _rows.TotalRows(document.Rope.LineCount);
        int row = (int)MathF.Floor((point.Y - TopPadding) / _lineHeight);
        if (row < 0)
            return 0;
        if (row >= totalRows)
            return document.Rope.Length;
        int line = _rows.LineAt(row, out int rowInLine);
        LineLayout layout = _layouts.Get(document, line);
        SyncRows(line, layout);
        rowInLine = Math.Min(rowInLine, layout.RowCount - 1);
        int column = layout.IndexAt(rowInLine, point.X - TextPadding);
        if (rowInLine < layout.RowCount - 1 && column == layout.RowEnd(rowInLine) && column > layout.RowStart(rowInLine))
            column--;
        return document.Rope.LineStart(line) + column;
    }

    /// <summary>Records a shaped line's rows; a change lays the surface out again.</summary>
    internal void SyncRows(int line, LineLayout layout)
    {
        if (_rows.Set(line, layout.RowCount))
            _surface.OnRowsChanged();
    }

    internal float RowTop(int row) => TopPadding + (row * _lineHeight);

    /// <summary>The surface's size: every row's height, and the widest line's width (or the viewport's, wrapping).</summary>
    internal Size ContentSize()
    {
        CodeDocument document = _model.Document;
        float height = (_rows.TotalRows(document.Rope.LineCount) * _lineHeight) + (2 * TopPadding);
        float width = _wordWrap ? 0 : _layouts.Widest + (2 * TextPadding) + _layouts.SpaceAdvance;
        return new Size(width, height);
    }

    /// <summary>Scrolls the primary caret into view after the next layout.</summary>
    internal void RevealCaretLater()
    {
        _revealPending = true;
        _surface.Relayout();
    }

    /// <summary>Scrolls the primary caret into view now.</summary>
    internal void RevealCaret()
    {
        _revealPending = true;
        RevealIfPending();
    }

    internal void RevealIfPending()
    {
        if (!_revealPending || !IsMounted)
            return;
        Size viewport = _scroll.ViewportSize;
        if (viewport.Height <= 0)
            return;
        _revealPending = false;
        int row = RowAndX(_model.Primary.Caret, out float x);
        Point offset = _scroll.ScrollOffset;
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
            float margin = _layouts.SpaceAdvance * 4;
            if (left - margin < sx)
                sx = MathF.Max(0, left - margin);
            else if (left + margin > sx + viewport.Width)
                sx = left + margin - viewport.Width;
        }

        if (y != offset.Y || sx != offset.X)
            _scroll.ScrollTo(MathF.Max(0, sx), MathF.Max(0, y));
    }

    // ---- Layout ----

    /// <inheritdoc/>
    protected override Size Arrange(LayoutChildren children, Constraints constraints)
    {
        UpdateMetrics();
        Size size = constraints.Constrain(new Size(
            float.IsPositiveInfinity(constraints.MaxWidth) ? 480 : constraints.MaxWidth,
            float.IsPositiveInfinity(constraints.MaxHeight) ? 320 : constraints.MaxHeight));
        float gutterWidth = _lineNumbers ? _gutter.PreferredWidth(GutterPadding) : 0;
        for (int i = 0; i < children.Count; i++)
        {
            LayoutChild child = children[i];
            if (ReferenceEquals(child.Node, _gutter))
            {
                if (!_lineNumbers)
                    continue;
                child.Measure(Constraints.Tight(new Size(gutterWidth, size.Height)));
                child.Place(0, 0);
            }
            else if (ReferenceEquals(child.Node, _scroll))
            {
                float width = MathF.Max(0, size.Width - gutterWidth);
                child.Measure(Constraints.Tight(new Size(width, size.Height)));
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

        return size;
    }

    // ---- The caret's blinking ----

    private void OnFocusChanged(bool focused)
    {
        if (focused)
            _blinker.Restart();
        else
        {
            _model.CommitCompositionAsItStands();
            _blinker.Stop();
        }

        _surface.OnSelectionsChanged();
    }

    /// <summary>Blinks the carets: on and off every half-period, asleep between (no frames), solid with reduced motion.</summary>
    private sealed class CaretBlinker(CodeEditorNode owner) : IAnimator
    {
        private TimeSpan _start;
        private bool _restart = true;
        private bool _running;

        public bool IsOn { get; private set; } = true;

        public void Restart()
        {
            _restart = true;
            if (!IsOn)
            {
                IsOn = true;
                owner._surface.InvalidateCarets();
            }

            if (owner.WindowHost is { } host && owner.CaretShown)
            {
                host.CancelWake(this);
                if (!_running)
                {
                    _running = true;
                    host.Clock.Add(this);
                }
            }
        }

        public void Stop()
        {
            if (owner.WindowHost is { } host)
            {
                host.CancelWake(this);
                host.Clock.Remove(this);
            }

            _running = false;
            if (!IsOn)
            {
                IsOn = true;
                owner._surface.InvalidateCarets();
            }
        }

        public bool Tick(TimeSpan now, bool reduceMotion)
        {
            _running = false;
            if (_restart)
            {
                _start = now;
                _restart = false;
            }

            if (!owner.CaretShown || owner.WindowHost is not { } host)
            {
                IsOn = true;
                return false;
            }

            long period = BlinkInterval.Ticks;
            long elapsed = (now - _start).Ticks;
            bool on = reduceMotion || (elapsed / period) % 2 == 0;
            if (on != IsOn)
            {
                IsOn = on;
                owner._surface.InvalidateCarets();
            }

            host.WakeAt(this, TimeSpan.FromTicks(_start.Ticks + (((elapsed / period) + 1) * period)));
            return false;
        }
    }

    /// <summary>Vertical movement and rows for the model, as the view lays lines out.</summary>
    private sealed class ViewLayout(CodeEditorNode owner) : IEditorLayout
    {
        public int PageRows => Math.Max(1, (int)(owner._scroll.ViewportSize.Height / owner._lineHeight) - 1);

        public int MoveRows(int offset, int rows, ref float goal)
        {
            int row = owner.RowAndX(offset, out float x);
            if (float.IsNaN(goal))
                goal = x;
            CodeDocument document = owner._model.Document;
            int target = row + rows;
            if (target < 0)
                return 0;
            if (target >= owner._rows.TotalRows(document.Rope.LineCount))
                return document.Rope.Length;
            float y = owner.RowTop(target) + (owner._lineHeight / 2);
            return owner.OffsetAt(new Point(goal + TextPadding, y));
        }

        public int RowStart(int offset)
        {
            (int lineStart, LineLayout layout, int row) = Locate(offset);
            return lineStart + layout.RowStart(row);
        }

        public int RowEnd(int offset)
        {
            (int lineStart, LineLayout layout, int row) = Locate(offset);
            int end = layout.RowEnd(row);
            if (row < layout.RowCount - 1 && end > layout.RowStart(row))
                end--;
            return lineStart + end;
        }

        private (int LineStart, LineLayout Layout, int Row) Locate(int offset)
        {
            CodeDocument document = owner._model.Document;
            int line = document.Rope.LineOf(offset);
            int start = document.Rope.LineStart(line);
            LineLayout layout = owner._layouts.Get(document, line);
            return (start, layout, layout.RowOf(offset - start));
        }
    }
}
