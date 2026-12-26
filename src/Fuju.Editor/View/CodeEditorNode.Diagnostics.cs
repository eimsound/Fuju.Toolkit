using Fuju.Accessibility;
using Fuju.Fluent;

namespace Fuju.Editor;

public sealed partial class CodeEditorNode
{
    private TextAnnotation? _shownDiagnostic;
    private ScrollViewNode? _diagnosticBar;
    private TextNode? _diagnosticMessage;

    /// <summary>
    /// Shows the next diagnostic (the previous one when <paramref name="backwards"/> is true), wrapping at the ends.
    /// Starts at the caret. Returns false if there are none or an input method is composing.
    /// </summary>
    public bool GoToNextDiagnostic(bool backwards = false)
    {
        ReadOnlySpan<TextAnnotation> items = Document.Diagnostics;
        if (items.IsEmpty || _model.IsComposing)
            return false;

        int index;
        if (_shownDiagnostic is { } shown)
            index = items.IndexOf(shown) + (backwards ? -1 : 1);
        else
        {
            int caret = Selection.Caret;
            int low = 0, high = items.Length;
            while (low < high)
            {
                int mid = (low + high) >>> 1;
                if (items[mid].Start < caret || (backwards && items[mid].Start == caret))
                    low = mid + 1;
                else
                    high = mid;
            }

            index = backwards ? low - 1 : low;
        }

        return GoToDiagnostic(index < 0 ? items.Length - 1 : index == items.Length ? 0 : index);
    }

    /// <summary>
    /// Selects a diagnostic by its zero-based index in <see cref="CodeDocument.Diagnostics"/>, brings its start into
    /// view and shows its message. Returns false for a missing index or while an input method is composing.
    /// </summary>
    public bool GoToDiagnostic(int index)
    {
        ReadOnlySpan<TextAnnotation> items = Document.Diagnostics;
        if ((uint)index >= (uint)items.Length || _model.IsComposing)
            return false;

        TextAnnotation item = items[index];
        CloseFindBar();
        _model.SetSelection(item.End, item.Start);
        _shownDiagnostic = item;
        ControlStrings strings = ControlStrings.Current;
        string severity = item.Kind switch
        {
            TextAnnotationKind.Error => strings.AnnotationError,
            TextAnnotationKind.Warning => strings.AnnotationWarning,
            _ => strings.AnnotationInformation,
        };
        string message = $"{severity} — {item.Note}";
        if (_diagnosticBar is null)
        {
            _diagnosticMessage = UI.Text("").Wrap().TextStyle(FluentTextStyles.Body).Padding(TextPadding, TopPadding);
            _diagnosticBar = UI.ScrollView(_diagnosticMessage, ScrollAxes.Vertical).Focusable(false);
            InsertChild(0, _diagnosticBar); // Measure the message before giving the remaining height to the text.
        }

        _diagnosticMessage!.Content = message;
        _diagnosticBar.IsVisible = true;
        _diagnosticBar.ScrollTo(0, 0);
        RevealCaretLater();
        InvalidateSemantics();
        WindowHost?.Announce(message);
        return true;
    }

    private void DismissDiagnostic()
    {
        if (_shownDiagnostic is null)
            return;
        _shownDiagnostic = null;
        _diagnosticBar!.IsVisible = false;
        _diagnosticMessage!.Content = "";
        InvalidateSemantics();
    }

    private void OnDiagnosticsChanged()
    {
        // A source publishing again, or another source, leaves the message open while its diagnostic is unchanged.
        if (_shownDiagnostic is { } shown && Document.Diagnostics.IndexOf(shown) < 0)
            DismissDiagnostic();
        _surface.InvalidateChunks();
        _gutter.InvalidatePaint();
        InvalidateSemanticText();
    }
}
