using Fuju;
using Fuju.Fluent;
using Fuju.Swipe;
using static Fuju.UI;

namespace Gallery;

/// <summary>
/// The page of <c>Fuju.Swipe</c>: a list of messages to swipe (reveal towards the end, delete towards the start), an
/// Execute item that stays open, a vertical swipe and a right-to-left list.
/// </summary>
public static class SwipePage
{
    /// <summary>Builds the page.</summary>
    public static Node Content() => new SwipeDemo();
}

internal sealed record Message(int Id, string From, string Subject);

internal sealed partial class SwipeDemo : Component
{
    private readonly StateList<Message> _messages = new(Enumerable.Range(1, 30).Select(i =>
        new Message(i, $"Sender {i}", $"Subject of message {i}")));

    [State] public partial string LastAction { get; set; } = "Nothing yet";

    protected override Node Build() =>
        Column(
            Text("Swipe").TextStyle(FluentTextStyles.Title),
            Text("Swipe a message towards the end to reveal Reply and Flag, or towards the start past the threshold to delete it. A finger, a trackpad's two-finger pan, a pen or the mouse swipes; a press elsewhere or a key closes revealed items.")
                .Wrap()
                .TextStyle(FluentTextStyles.Body),
            Text(() => $"Last action: {LastAction}").TestId("last"),

            Text("A list").TextStyle(FluentTextStyles.Subtitle),
            List(() => _messages, m => m.Id, MessageRow).Height(360).TestId("messages"),

            Text("An Execute item that stays open").TextStyle(FluentTextStyles.Subtitle),
            ArchiveRow(),

            Text("Vertical").TextStyle(FluentTextStyles.Subtitle),
            SwipeUI.Swipe(Text("Swipe down to reveal, up to pin").Padding(12))
                .TopItems(SwipeItems.Reveal(new SwipeItem("Share", () => LastAction = "Share") { Icon = FluentIcons.Share16Regular }))
                .BottomItems(SwipeItems.Execute(new SwipeItem("Pin", () => LastAction = "Pin") { Icon = FluentIcons.Pin16Regular }))
                .Width(240).Height(120),

            Text("Right to left").TextStyle(FluentTextStyles.Subtitle),
            Column(
                MessageRow(new Message(-1, "מרים", "שלום")),
                MessageRow(new Message(-2, "علي", "مرحبا"))
            ).Direction(LayoutDirection.RightToLeft)
        ).Gap(12).Padding(24).AlignItems(Align.Stretch);

    private Node MessageRow(Message message) =>
        SwipeUI.Swipe(
                Column(
                    Text(message.From).TextStyle(FluentTextStyles.BodyStrong),
                    Text(message.Subject).TextStyle(FluentTextStyles.Caption)
                ).Padding(new Insets(12, 6, 12, 6)))
            .StartItems(SwipeItems.Reveal(
                new SwipeItem("Reply", () => LastAction = $"Reply to {message.From}") { Icon = FluentIcons.ArrowReply16Regular },
                new SwipeItem("Flag", () => LastAction = $"Flag {message.From}") { Icon = FluentIcons.Flag16Regular }))
            .EndItems(SwipeItems.Execute(
                new SwipeItem("Delete", () =>
                {
                    LastAction = $"Delete {message.From}";
                    _messages.Remove(message);
                })
                {
                    Icon = FluentIcons.Delete16Regular,
                    Background = FluentColors.SystemFillColorCritical,
                    Foreground = FluentColors.TextOnAccentFillColorPrimary,
                }))
            .Height(56)
            .AccessibleName($"{message.From}, {message.Subject}");

    /// <summary>Stays open once archived, until its button closes it: the swipe takes no swipe and no dismissal meanwhile.</summary>
    private Node ArchiveRow()
    {
        SwipeNode swipe = SwipeUI.Swipe(Text("Swipe towards the start to archive").Padding(new Insets(12, 6, 12, 6)))
            .EndItems(SwipeItems.Execute(new SwipeItem("Archived", () => LastAction = "Archive")
            {
                Icon = FluentIcons.Archive16Regular,
                BehaviorOnInvoked = SwipeBehaviorOnInvoked.RemainOpen,
            }))
            .Height(56);
        return Row(swipe.Grow(), Button("Close", swipe.Close)).AlignItems(Align.Center).Gap(8);
    }
}
