using System.Globalization;
using Fuju.Fluent;
using Fuju.Input;

namespace Fuju.Editor;

internal enum FindBarMode : byte
{
    Find,
    Replace,
    GoToLine,
}

/// <summary>
/// The bar at the top of the editor's end side that finds and replaces (with case, whole-word and regular-expression
/// toggles, the match count, previous and next) or, in its other mode, takes a line number to go to.
/// </summary>
internal sealed class FindBar
{
    private readonly CodeEditorNode _editor;
    private readonly Signal<int> _mode = new((int)FindBarMode.Find);
    private readonly Signal<string> _query = new("");
    private readonly Signal<string> _replacement = new("");
    private readonly Signal<string> _line = new("");
    private readonly Signal<bool> _matchCase = new(false);
    private readonly Signal<bool> _wholeWord = new(false);
    private readonly Signal<bool> _regex = new(false);
    private readonly Signal<string> _status = new("");
    private readonly Signal<bool> _readOnly = new(false);
    private readonly TextEditorNode _queryField;
    private readonly TextEditorNode _lineField;
    private int _searchFrom;

    public FindBar(CodeEditorNode editor)
    {
        _editor = editor;
        FindModel find = editor.Find;

        _queryField = UI.TextField(() => _query.Value, OnQueryChanged)
            .Placeholder(static () => EditorStrings.Current.Find)
            .AccessibleName(static () => EditorStrings.Current.Find)
            .Width(200)
            .OnControlKeyDown(OnQueryKey, true);
        TextEditorNode replaceField = UI.TextField(() => _replacement.Value, value =>
            {
                _replacement.Value = value;
                find.Replacement = value;
            })
            .Placeholder(static () => EditorStrings.Current.Replace)
            .AccessibleName(static () => EditorStrings.Current.ReplaceWith)
            .Width(200)
            .OnControlKeyDown(OnReplaceKey, true);
        _lineField = UI.TextField(() => _line.Value, value => _line.Value = value)
            .Placeholder(() => EditorStrings.Current.FormatGoToLineRange(editor.Document.LineCount, UiLocale.Current))
            .AccessibleName(static () => EditorStrings.Current.GoToLine)
            .Width(200)
            .OnControlKeyDown(OnLineKey, true);

        Node findRow = UI.Row(
                _queryField,
                Toggle(FluentIcons.TextCaseTitle16Regular, static () => EditorStrings.Current.MatchCase, _matchCase, value => find.MatchCase = value),
                Toggle(FluentIcons.TextWholeWord16Regular, static () => EditorStrings.Current.WholeWord, _wholeWord, value => find.WholeWord = value),
                Toggle(FluentIcons.CodeText16Regular, static () => EditorStrings.Current.UseRegularExpression, _regex, value => find.UseRegex = value),
                UI.Text(() => _status.Value).TextStyle(FluentTextStyles.Caption).MinWidth(72),
                IconButton(FluentIcons.ArrowUp16Regular, static () => EditorStrings.Current.PreviousMatch, () => Step(forward: false)),
                IconButton(FluentIcons.ArrowDown16Regular, static () => EditorStrings.Current.NextMatch, () => Step(forward: true)),
                IconButton(FluentIcons.Dismiss16Regular, static () => EditorStrings.Current.Close, editor.CloseFindBar))
            .Gap(4)
            .AlignItems(Align.Center);
        Node replaceRow = UI.Row(
                replaceField,
                UI.Show(() => !_readOnly.Value, () => UI.Row(
                    FluentUI.SubtleButton(static () => EditorStrings.Current.ReplaceOne, () => Replace(all: false)),
                    FluentUI.SubtleButton(static () => EditorStrings.Current.ReplaceAll, () => Replace(all: true))).Gap(4)))
            .Gap(4)
            .AlignItems(Align.Center);
        Node lineRow = UI.Row(
                _lineField,
                IconButton(FluentIcons.Dismiss16Regular, static () => EditorStrings.Current.Close, editor.CloseFindBar))
            .Gap(4)
            .AlignItems(Align.Center);

        _findRow = findRow;
        _replaceRow = replaceRow;
        _lineRow = lineRow;
        Root = UI.Column(findRow, replaceRow, lineRow)
            .Gap(4)
            .Padding(6)
            .Style(FlyoutStyles.Presenter)
            .AccessibleName(static () => EditorStrings.Current.FindAndReplace);
        Binding<Wording<EditorStrings>>.Start(Root, static () => new(EditorStrings.Current, UiLocale.Current), (_, _) => UpdateStatus());
    }

    private readonly Node _findRow, _replaceRow, _lineRow;

    public Node Root { get; }

    public FindBarMode Mode => (FindBarMode)_mode.Peek();

    public void Open(FindBarMode mode, FocusOrigin origin)
    {
        _mode.Value = (int)mode;
        _readOnly.Value = _editor.IsReadOnly;
        _findRow.IsVisible = mode != FindBarMode.GoToLine;
        _replaceRow.IsVisible = mode == FindBarMode.Replace;
        _lineRow.IsVisible = mode == FindBarMode.GoToLine;
        Root.IsVisible = true;
        if (mode == FindBarMode.GoToLine)
        {
            _line.Value = "";
            _lineField.Focus(origin);
            return;
        }

        // Seeded with the selection when it is on one line.
        EditorSelection s = _editor.Model.Primary;
        _searchFrom = s.Start;
        if (!s.IsEmpty && _editor.Model.LineOf(s.Start) == _editor.Model.LineOf(s.End))
        {
            string text = _editor.Document.GetText(s.Start, s.End);
            _query.Value = text;
            _editor.Find.Query = text;
        }

        _editor.Find.Query = _query.Peek();
        UpdateStatus();
        _queryField.Focus(origin);
        _queryField.SelectAll();
    }

    public void OnReadOnlyChanged() => _readOnly.Value = _editor.IsReadOnly;

    public void OnSelectionChanged() => UpdateStatus();

    public void OnMatchesChanged() => UpdateStatus();

    private void UpdateStatus()
    {
        if (!Root.IsVisible)
            return; // Closed, the bar counts nothing: the matches are not looked for.
        FindModel find = _editor.Find;
        EditorStrings strings = EditorStrings.At(_editor);
        string status;
        if (find.Query.Length == 0)
            status = "";
        else if (find.IsInvalid)
            status = strings.InvalidExpression;
        else if (find.Count == 0)
            status = strings.NoResults;
        else
        {
            int current = find.Current;
            UiLocale locale = _editor.CurrentLocale;
            status = current >= 0
                ? strings.FormatMatchOf(current + 1, find.Count, find.IsCapped, locale)
                : strings.FormatMatchCount(find.Count, find.IsCapped, locale);
        }

        if (_status.Peek() != status)
            _status.Value = status;
    }

    private void OnQueryChanged(string value)
    {
        _query.Value = value;
        _editor.Find.Query = value;
        if (_editor.Find.SelectFrom(_searchFrom))
            _editor.RevealCaret();
        UpdateStatus();
    }

    private void Step(bool forward)
    {
        FindModel find = _editor.Find;
        if (forward ? find.Next() : find.Previous())
        {
            _searchFrom = _editor.Model.Primary.Start;
            _editor.RevealCaret();
        }
    }

    private void Replace(bool all)
    {
        FindModel find = _editor.Find;
        find.Replacement = _replacement.Peek();
        if (all)
            find.ReplaceAll();
        else
            find.ReplaceCurrent();
        _editor.RevealCaret();
        UpdateStatus();
    }

    private void OnQueryKey(KeyEventArgs e)
    {
        if (e.Key.Named == NamedKey.Enter)
        {
            Step(forward: (e.Modifiers & KeyModifiers.Shift) == 0);
            e.Handled = true;
        }
        else if (e.Key.Named == NamedKey.Escape)
        {
            _editor.CloseFindBar();
            e.Handled = true;
        }
    }

    private void OnReplaceKey(KeyEventArgs e)
    {
        if (e.Key.Named == NamedKey.Enter)
        {
            Replace(all: (e.Modifiers & (KeyModifiers.Control | KeyModifiers.Meta)) != 0);
            e.Handled = true;
        }
        else if (e.Key.Named == NamedKey.Escape)
        {
            _editor.CloseFindBar();
            e.Handled = true;
        }
    }

    private void OnLineKey(KeyEventArgs e)
    {
        if (e.Key.Named == NamedKey.Enter)
        {
            if (int.TryParse(AsciiDigits(_line.Peek().Trim()), NumberStyles.Integer, CultureInfo.InvariantCulture, out int number))
            {
                _editor.CloseFindBar();
                _editor.GoToLine(number);
            }

            e.Handled = true;
        }
        else if (e.Key.Named == NamedKey.Escape)
        {
            _editor.CloseFindBar();
            e.Handled = true;
        }
    }

    /// <summary>The digits of any script as ASCII ones: the placeholder shows the region's, and a keyboard types its own.</summary>
    private static string AsciiDigits(string text) => string.Create(text.Length, text, static (digits, source) =>
    {
        for (int i = 0; i < digits.Length; i++)
            digits[i] = char.IsDigit(source[i]) ? (char)('0' + CharUnicodeInfo.GetDecimalDigitValue(source[i])) : source[i];
    });

    private static Node Toggle(VectorPath icon, Func<string> name, Signal<bool> state, Action<bool> apply) =>
        UI.Row(UI.Icon(icon))
            .Style(() => state.Value ? ToggleButtonStyles.Checked : ButtonStyles.Subtle)
            .Padding(6)
            .Checkable(() => state.Value, value =>
            {
                state.Value = value;
                apply(value);
            })
            .AccessibleName(name)
            .ToolTip(name);

    private static Node IconButton(VectorPath icon, Func<string> name, Action onClick) =>
        UI.Row(UI.Icon(icon))
            .Style(ButtonStyles.Subtle)
            .Padding(6)
            .Clickable(onClick)
            .AccessibleName(name)
            .ToolTip(name);
}
