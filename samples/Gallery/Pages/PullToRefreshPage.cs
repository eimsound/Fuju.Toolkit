using Fuju;
using Fuju.Fluent;
using Fuju.PullToRefresh;
using static Fuju.UI;

namespace Gallery;

/// <summary>
/// Fuju.PullToRefresh: a list pulled past its start to fetch new items, with a refresh button beside it, a choice of
/// the pull's direction, and a horizontal list.
/// </summary>
public static class PullToRefreshPage
{
    /// <summary>Builds the page.</summary>
    public static Node Content() => new PullToRefreshDemo();
}

internal sealed partial class PullToRefreshDemo : Component
{
    private static readonly (string Label, RefreshPullDirection Direction)[] Directions =
    [
        ("Top to bottom", RefreshPullDirection.TopToBottom),
        ("Bottom to top", RefreshPullDirection.BottomToTop),
        ("Left to right", RefreshPullDirection.LeftToRight),
        ("Right to left", RefreshPullDirection.RightToLeft),
    ];

    private PullToRefreshNode? _messages;
    private ListNode<int, int>? _messageList;
    private ListNode<int, int>? _photoList;
    private int _next = 1;

    [State] public partial IReadOnlyList<int> Messages { get; set; } = [];
    [State] public partial IReadOnlyList<int> Photos { get; set; } = [];
    [State] public partial RefreshPullDirection Direction { get; set; }
    [State] public partial bool Refreshing { get; set; }

    public PullToRefreshDemo()
    {
        Messages = Fetch(8);
        Photos = Fetch(8);
    }

    protected override Node Build() =>
        Column(
            Text("Pull to refresh").TextStyle(FluentTextStyles.Title),
            Text("Pull the list down past its top with a finger or two fingers on a trackpad, and let go past the threshold to fetch new items. The mouse and the wheel do not pull: use the button, or F5 and Ctrl+R (Command+R on macOS) once the list has focus.")
                .Wrap()
                .TextStyle(FluentTextStyles.Body),

            Row(
                Text("Messages").TextStyle(FluentTextStyles.Subtitle),
                Spacer(),
                Button("Refresh", () => _messages?.RequestRefresh()).Enabled(() => !Refreshing).TestId("refresh-button")
            ).AlignItems(Align.Center).Width(320),
            Dynamic(() => MessageList(Direction)),
            Row(Directions.Select(d => (Node)RadioButton(d.Label, () => Direction == d.Direction, () => Direction = d.Direction).Enabled(() => !Refreshing)).ToArray()).Gap(12),

            Text("Photos, pulled from the start edge").TextStyle(FluentTextStyles.Subtitle),
            PullToRefreshUI.PullToRefresh(
                    _photoList = List(() => Photos, static p => p, static p => Stack(Text($"Photo {p}")).Width(96).Height(96).AlignItems(Align.Center)
                        .Background(FluentColors.CardBackgroundFillColorDefault), Orientation.Horizontal),
                    e => Reload(e.GetDeferral(), photos: true))
                .PullDirection(RefreshPullDirection.LeftToRight)
                .Width(320)
                .Height(96)
                .AccessibleName("Photos")
        ).Gap(12).Padding(24);

    private Node MessageList(RefreshPullDirection direction)
    {
        bool vertical = direction is RefreshPullDirection.TopToBottom or RefreshPullDirection.BottomToTop;
        Orientation orientation = vertical ? Orientation.Vertical : Orientation.Horizontal;
        _messages = PullToRefreshUI.PullToRefresh(
                _messageList = List(() => Messages, static m => m, m => Column(
                        Text($"Message {m}").TextStyle(FluentTextStyles.BodyStrong),
                        Text("Pulled in by a refresh").TextStyle(FluentTextStyles.Caption))
                    .Padding(12)
                    .Width(vertical ? 320 : 160), orientation),
                e => Reload(e.GetDeferral(), photos: false))
            .PullDirection(direction)
            .OnRefreshStateChanged(e => Refreshing = e.NewState == RefreshVisualizerState.Refreshing)
            .Width(320)
            .Height(300)
            .AccessibleName("Messages")
            .TestId("messages");
        return _messages;
    }

    /// <summary>
    /// Fetches new items as an application would: they arrive a second later, at the end the list is pulled from, and
    /// the refresh ends then.
    /// </summary>
    private async void Reload(RefreshDeferral deferral, bool photos)
    {
        await Task.Delay(TimeSpan.FromSeconds(1));
        int[] fresh = Fetch(2);
        bool atEnd = !photos && Direction is RefreshPullDirection.BottomToTop or RefreshPullDirection.RightToLeft;
        if (photos)
            Photos = [.. fresh, .. Photos];
        else
            Messages = atEnd ? [.. Messages, .. fresh] : [.. fresh, .. Messages];
        // A list keeps the item in view where it was when items arrive before it; a refresh shows what it brought, so
        // the list takes the new items in now and scrolls to them.
        Reactive.Flush();
        ListNode<int, int>? list = photos ? _photoList : _messageList;
        if (atEnd)
            list?.ScrollToItem(fresh[^1], ScrollAlignment.End);
        else
            list?.ScrollToItem(fresh[0]);
        deferral.Complete();
    }

    private int[] Fetch(int count)
    {
        int[] items = new int[count];
        for (int i = 0; i < count; i++)
            items[i] = _next++;
        return items;
    }
}
