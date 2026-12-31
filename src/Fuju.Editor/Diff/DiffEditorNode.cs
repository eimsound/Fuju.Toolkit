using Fuju.Fluent;

namespace Fuju.Editor;

/// <summary>Factories for the read-only comparison of two snapshots.</summary>
public static partial class EditorUI
{
    /// <summary>Compares two texts by line, showing both sides in one scrolling view. Long lines wrap.</summary>
    public static DiffEditorNode DiffEditor(string original, string modified, bool inline = false) =>
        new(new CodeDocument(original), new CodeDocument(modified), null, inline);

    /// <summary>Shows the given changes. Lines are zero-based after normalising line endings as in <see cref="CodeDocument"/>. An empty file has zero lines.</summary>
    /// <exception cref="ArgumentException">The ranges overlap, are unordered, empty on both sides or out of bounds, or the text outside them differs.</exception>
    public static DiffEditorNode DiffEditor(string original, string modified, ReadOnlySpan<DiffHunk> hunks, bool inline = false)
    {
        var a = new CodeDocument(original);
        var b = new CodeDocument(modified);
        return new(a, b, LineDiff.Validate(a, b, hunks), inline);
    }
}

/// <summary>
/// A read-only line comparison. The two sides share a viewport, but each keeps its own source offsets.
/// F7 and Shift+F7 step through changes. F6 switches the side used for navigation, selection and copying.
/// </summary>
public sealed partial class DiffEditorNode : Layout
{
    private enum RevealTarget { None, Caret, End }

    private static Style? s_style;
    private readonly DiffHunk[] _hunks;
    private readonly Side _original, _modified;
    private readonly Surface _surface;
    private readonly ScrollViewNode _scroll;
    private Side _active;
    private DiffRows _rows;
    private bool _inline;
    private bool _fontLigatures;
    private RevealTarget _reveal;
    private float _height = 20;
    private float _width;
    private TextStyle? _style;

    internal DiffEditorNode(CodeDocument original, CodeDocument modified, DiffHunk[]? hunks, bool inline)
    {
        _hunks = hunks ?? LineDiff.Compare(original, modified);
        _original = new Side(original, this);
        _modified = new Side(modified, this);
        _active = original.Length == 0 ? _modified : _original;
        _inline = inline;
        _rows = BuildRows();
        _surface = new Surface(this);
        _scroll = UI.ScrollView(_surface, ScrollAxes.Vertical).Focusable(false);
        AddChild(_scroll);
        this.Style(s_style ??= new Style().Background(EditorTokens.Background)
                .BorderColor(FluentStrokes.TextControlElevationBorder).BorderWidth(1)
                .CornerRadius(FluentMetrics.ControlCornerRadius)
                .Focused(static s => s.BorderColor(FluentStrokes.TextControlElevationBorderFocused)))
            .Padding(1).Clip().Focusable().OnControlKeyDown(OnKey)
            .OnFocusChanged(_ => _surface.InvalidatePaint());
        AttachPointer();
        Binding<EditorStrings>.Start(this, static () => EditorStrings.Current, static (node, _) => ((DiffEditorNode)node)._semanticText?.Invalidate());
        Binding<Point>.Start(this, () => _scroll.ScrollOffset, static (node, _) => ((DiffEditorNode)node).Refresh());
        Binding<Size>.Start(this, () => _scroll.ViewportSize, static (node, _) => ((DiffEditorNode)node).Refresh());
    }

    private DiffRows BuildRows() => new(LineDiff.Count(_original.Document), LineDiff.Count(_modified.Document), _hunks, _inline);

    /// <summary>The changes in document order.</summary>
    public ReadOnlySpan<DiffHunk> Hunks => _hunks;

    /// <summary>Whether to show removals followed by additions in one column instead of two aligned columns.</summary>
    public bool Inline
    {
        get => _inline;
        set
        {
            if (_inline == value)
                return;
            _inline = value;
            _rows = BuildRows();
            Reveal();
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

    /// <summary>Whether the selection and the text exposed to assistive technology are in the original.</summary>
    public bool IsOriginal => _active == _original;

    /// <summary>The selection on the active side, in UTF-16 offsets of that side's text.</summary>
    public EditorSelection Selection => _active.Model.Primary;

    /// <summary>Selects a range on one side and brings its caret into view.</summary>
    public void Select(bool original, int anchor, int caret)
    {
        _active = original ? _original : _modified;
        _active.Model.SetSelection(anchor, caret);
        Reveal();
    }

    /// <summary>Moves to the first line of a change by zero-based index, staying on the active side where possible.</summary>
    public void GoToChange(int index)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(index);
        ArgumentOutOfRangeException.ThrowIfGreaterThanOrEqual(index, _hunks.Length);
        DiffHunk h = _hunks[index];
        bool original = h.ModifiedCount == 0 || (IsOriginal && h.OriginalCount > 0);
        int offset = original ? _original.Document.GetLineStart(h.OriginalStart) : _modified.Document.GetLineStart(h.ModifiedStart);
        Select(original, offset, offset);
    }

    /// <summary>Moves to the next change, wrapping at the end. False if the texts are identical.</summary>
    public bool NextChange() => Step(true);

    /// <summary>Moves to the previous change, wrapping at the start. False if the texts are identical.</summary>
    public bool PreviousChange() => Step(false);

    private bool Step(bool forward)
    {
        if (_hunks.Length == 0)
            return false;
        int slot = CaretSlot;
        int current = _rows[slot].Change;
        if (current >= 0)
            GoToChange((current + (forward ? 1 : _hunks.Length - 1)) % _hunks.Length);
        else
        {
            int i = 0;
            while (i < _hunks.Length && ChangeSlot(_hunks[i]) < slot)
                i++;
            GoToChange((forward ? i : i + _hunks.Length - 1) % _hunks.Length);
        }
        return true;
    }

    private int ChangeSlot(DiffHunk h) => h.OriginalCount > 0 ? _rows.Original[h.OriginalStart] : _rows.Modified[h.ModifiedStart];

    private int[] Slots(Side side) => side == _original ? _rows.Original : _rows.Modified;
    private int CaretSlot => SlotOf(_active.Model.LineOf(Selection.Caret));
    private int SlotOf(int line) => _active.Document.Length == 0 ? 0 : Slots(_active)[line];

    private void Refresh()
    {
        _surface.Relayout();
        _surface.InvalidatePaint();
        _semanticText?.Invalidate();
        InvalidateSemantics();
    }

    private void Reveal(RevealTarget target = RevealTarget.Caret)
    {
        _reveal = target;
        InvalidateLayout();
        Refresh();
    }

    /// <inheritdoc/>
    protected override void OnMount()
    {
        base.OnMount();
        _style = null;
    }

    /// <inheritdoc/>
    protected override void OnInheritedTextChanged()
    {
        base.OnInheritedTextChanged();
        _style = null; // The features it was resolved with may have changed.
        _surface.Relayout();
        _surface.InvalidatePaint();
    }

    /// <inheritdoc/>
    protected override Size Arrange(LayoutChildren children, Constraints constraints)
    {
        Size size = constraints.Constrain(new Size(
            float.IsFinite(constraints.MaxWidth) ? constraints.MaxWidth : 480,
            float.IsFinite(constraints.MaxHeight) ? constraints.MaxHeight : 320));
        children[0].Measure(Constraints.Tight(size));
        children[0].Place(0, 0);
        if (_reveal != RevealTarget.None && _active.Text.IsReady && size.Height > 0)
        {
            // The request stands until it is painted: a container may try another size first (LayoutChild.MeasureTrial).
            if (_reveal == RevealTarget.End)
                _scroll.ScrollTo(0, _scroll.MaxScrollOffset.Y);
            else
            {
                float top = CaretTop;
                float y = _scroll.ScrollOffset.Y;
                if (top < y || top + _height > y + size.Height)
                    _scroll.ScrollTo(0, Math.Max(0, top - (size.Height - _height) / 2));
            }
        }
        return size;
    }

    private float CaretTop => TopOf(Selection.Caret);

    /// <summary>The top of the row an offset of the active side is on.</summary>
    private float TopOf(int offset)
    {
        int line = _active.Model.LineOf(offset);
        int row = _active.Text.Line(line).LineOf(offset - _active.Document.GetLineStart(line));
        return (_rows.Top(SlotOf(line)) + row) * _height;
    }

    private int SlotAt(float y) => _rows.At((int)(y / _height));

    private float ColumnWidth => Inline ? _width : _width / 2;
    private float Left(Side side) => Inline || (side == _original) != IsRightToLeft ? 0 : ColumnWidth;

    // Ours: one square per sign, leaving at least half a narrow column for the text.
    private float Gutter => MathF.Min(_height, ColumnWidth / 2);
    private float EndPadding => MathF.Min(CodeEditorNode.TextPadding, (ColumnWidth - Gutter) / 2);
    private float TextLeft(Side side) => Left(side) + (IsRightToLeft ? EndPadding : Gutter);

    private void MeasureText(float width)
    {
        if (WindowHost?.TextSystem is not { } system)
            return;
        TextStyle style = EffectiveTheme.Get(EditorTokens.Text);
        if (_style != style || _width != width)
        {
            _width = width;
            _rows.Reset();
            if (_style != style)
            {
                _style = style;
                EditorMetrics.Apply(system, style, EditorMetrics.Features(this, system, style, _fontLigatures), _original.Text, _modified.Text);
                _height = _original.Text.LineHeight;
                _original.Text.Clear();
                _modified.Text.Clear();
            }
        }

        float wrap = MathF.Max(1, ColumnWidth - Gutter - EndPadding);
        _original.Prepare(wrap);
        _modified.Prepare(wrap);
        float top = _scroll.ScrollOffset.Y;
        float bottom = top + _scroll.ViewportSize.Height + _height;
        for (int i = SlotAt(top); i < _rows.Count && _rows.Top(i) * _height < bottom; i++)
            _rows.Measure(i, _original.Text, _modified.Text);
        if (_reveal != RevealTarget.None)
        {
            // Resolve a screen backwards from the target before scrolling. Otherwise a newly
            // wrapped line can push the caret or the end of the comparison out of view.
            int target = _reveal == RevealTarget.End ? _rows.Count : CaretSlot;
            int margin = (int)MathF.Ceiling(_scroll.ViewportSize.Height / _height);
            for (int i = Math.Min(target, _rows.Count - 1); i >= 0 && _rows.Top(target) - _rows.Top(i) <= margin; i--)
                _rows.Measure(i, _original.Text, _modified.Text);
        }
    }

    private sealed class Surface(DiffEditorNode owner) : Node
    {
        public void Relayout() => InvalidateLayout();

        protected override Size MeasureContent(LayoutPass pass, in Constraints constraints, in Edges padding)
        {
            owner.MeasureText(constraints.MaxWidth);
            return constraints.Constrain(new Size(constraints.MaxWidth, owner._rows.Top(owner._rows.Count) * owner._height));
        }

        protected override void PaintContent(PaintContext context)
        {
            if (owner._style != context.Theme.Get(EditorTokens.Text))
                InvalidateLayout();
            if (owner._original.Text.IsReady)
            {
                owner._reveal = RevealTarget.None;
                owner.PaintRows(context);
            }
        }
    }
}
