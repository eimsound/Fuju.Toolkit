using Fuju.Accessibility;
using Fuju.Animation;
using Fuju.Input;
using Fuju.Styling;
using Fuju.Theming;
using Fuju.Typography;
using static Fuju.UI;

namespace Fuju.LogView;

/// <summary>A window of immutable log lines, owned and bounded by the application.</summary>
/// <remarks>Append at the end and remove from the start on the UI thread, then call <see cref="LogView.Refresh"/>.</remarks>
public interface ILogSource
{
    /// <summary>The number of retained lines.</summary>
    int Count { get; }

    /// <summary>The key at a zero-based position, oldest first. Keys increase strictly and are never reused.</summary>
    long KeyAt(int index);

    /// <summary>The line with this key, without its line terminator. It may contain ANSI escapes.</summary>
    string GetText(long key);
}

/// <summary>A read-only virtual log with tail following, filtering, search and cross-line text selection.</summary>
public sealed partial class LogView : Component, IAnimator
{
    private static Style? s_style;
    private readonly ILogSource _source;
    private readonly StateList<long> _rows = [];
    private ListNode<long, long>? _list;
    private bool _tailPending = true;
    private bool _revealMatch;
    private bool _resetTop;
    private bool _notifyTrim;
    private Size _available;

    /// <summary>Creates a view of the source. The application gives the view a bounded height and an accessible name.</summary>
    public LogView(ILogSource source)
    {
        ArgumentNullException.ThrowIfNull(source);
        _source = source;
        this.SelectionArea().TabStop(true).Role(SemanticRole.Group)
            .Style(s_style ??= new Style().TextStyle(ThemeTextStyles.Code).FontFeatures(FontFeatures.NoLigatures)
                .FocusVisible(static s => s.FocusVisual()))
            .OnControlKeyDown(OnKey);
    }

    /// <summary>The view's text selection. Use GetText, SelectAll, Clear or Copy on it.</summary>
    public SelectionArea Selection => SelectionArea.Of(this)!;

    /// <summary>Raised after the list applies one or more trims while text is selected. The selection may have lost text.</summary>
    public event Action? SelectionMayBeIncomplete;

    /// <summary>Whether new lines scroll into view. Initially true.</summary>
    public bool IsFollowing { get => Get(ref field); private set => Set(ref field, value); } = true;

    /// <summary>Retained source lines received while paused, including those hidden by the filter.</summary>
    public int UnreadCount { get => Get(ref field); private set => Set(ref field, value); }

    /// <summary>Stops following without stopping updates.</summary>
    public void Pause() => IsFollowing = false;

    /// <summary>Resumes following, clears the unread count and scrolls to the last displayed line.</summary>
    public void GoToLatest()
    {
        IsFollowing = true;
        UnreadCount = 0;
        _tailPending = true;
        _revealMatch = false;
        InvalidateLayout();
    }

    /// <inheritdoc/>
    protected override Node Build()
    {
        _list = List(() => _rows, static key => key, BuildLine)
            .SelectionText(PlainText)
            .OnScroll(OnWheel, first: true);
        // Run after the list's source binding so a handler can read the surviving selection.
        Effect.Start(() =>
        {
            if (Get(ref _notifyTrim))
            {
                _notifyTrim = false;
                SelectionMayBeIncomplete?.Invoke();
            }
        });
        Binding<bool>.Start(this, () => _list.MaxScrollOffset.Y - _list.ScrollOffset.Y >= 1,
            static (view, away) =>
            {
                if (away)
                    ((LogView)view).Pause();
            });
        _tailPending = true;
        Refresh();
        return _list;
    }

    /// <inheritdoc/>
    protected override void OnUnmount()
    {
        WindowHost?.Clock.Remove(this);
        Selection.Clear();
        base.OnUnmount();
        _list = null;
    }

    /// <inheritdoc/>
    protected override Size MeasureContent(LayoutPass pass, in Constraints constraints, in Edges padding)
    {
        // At layout the keyed list has reconciled the whole batch, including a simultaneous trim and append.
        Size available = new(constraints.MaxWidth, constraints.MaxHeight);
        if (_list is { Count: > 0 } list)
        {
            if (IsFollowing && (_tailPending || available != _available))
                list.ScrollToIndex(list.Count - 1, ScrollAlignment.End);
            else if (_revealMatch && CurrentMatch >= 0)
                list.ScrollToItem(_matches[CurrentMatch].Key, ScrollAlignment.Center);
            else if (_resetTop)
                list.ScrollToIndex(0);
        }
        _available = available;
        _tailPending = _resetTop = _revealMatch = false;
        return base.MeasureContent(pass, constraints, padding);
    }

    private void OnWheel(ScrollEventArgs e)
    {
        if (e.DeltaY < 0 && _list!.ScrollOffset.Y > 0)
            Pause();
    }

    private void OnKey(KeyEventArgs e)
    {
        if (e.Handled || _list is not { } list)
            return;
        if (e.Key.Named == NamedKey.F3 && e.Modifiers is KeyModifiers.None or KeyModifiers.Shift)
        {
            MoveMatch(e.Modifiers == KeyModifiers.Shift);
            e.Handled = true;
            return;
        }

        if (e.Modifiers != KeyModifiers.None)
            return; // SelectionArea handles the platform's selection and clipboard shortcuts.
        switch (e.Key.Named)
        {
            case NamedKey.End:
                GoToLatest();
                break;
            case NamedKey.Home:
                Pause();
                list.ScrollTo(0, 0);
                break;
            case NamedKey.ArrowUp or NamedKey.ArrowDown or NamedKey.PageUp or NamedKey.PageDown:
                bool up = e.Key.Named is NamedKey.ArrowUp or NamedKey.PageUp;
                if (up)
                    Pause();
                TextStyle style = EffectiveTheme.Get(ThemeTextStyles.Code);
                float step = e.Key.Named is NamedKey.PageUp or NamedKey.PageDown
                    ? list.ViewportSize.Height : float.IsNaN(style.LineHeight) ? style.Size : style.LineHeight;
                list.ScrollBy(0, up ? -step : step);
                break;
            default:
                return;
        }
        e.Handled = true;
    }
}
