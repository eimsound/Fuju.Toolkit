using Fuju;
using Fuju.FlipView;
using Fuju.Fluent;
using static Fuju.UI;

namespace Gallery;

/// <summary>
/// The page of <c>Fuju.FlipView</c>: a flip view paired with a pips pager, a vertical one, one in right-to-left layout and
/// one whose items change.
/// </summary>
public static class FlipViewPage
{
    /// <summary>Builds the page.</summary>
    public static Node Content() => new FlipViewDemo();
}

internal sealed partial class FlipViewDemo : Component
{
    private static readonly (string Title, uint Colour)[] s_slides =
    [
        ("Dawn", 0x8C4A2F),
        ("Forest", 0x2F6B3F),
        ("Harbour", 0x245D86),
        ("Dunes", 0x9A7B3C),
        ("Night", 0x2B2D52),
    ];

    [State] public partial int Index { get; set; }
    [State] public partial int VerticalIndex { get; set; }
    [State] public partial int MirroredIndex { get; set; }
    [State] public partial int ChangingIndex { get; set; }
    [State] public partial int Count { get; set; } = 3;

    private IReadOnlyList<int> Numbers() => Enumerable.Range(1, Count).ToArray();

    private static Node Slide((string Title, uint Colour) slide) =>
        Stack(Text(slide.Title).TextStyle(FluentTextStyles.Title).Color(Color.Hex(0xFFFFFF)))
            .AlignItems(Align.Center)
            .Background(Color.Hex(slide.Colour));

    protected override Node Build() =>
        Column(
            Text("FlipView").TextStyle(FluentTextStyles.Title),
            Text("One item at a time. Move the pointer over it for the previous and next buttons; flip with the arrow keys, Page Up and Page Down, Home and End once it has focus, with the wheel, or drag or swipe it.")
                .Wrap()
                .TextStyle(FluentTextStyles.Body),

            Text("With a pips pager").TextStyle(FluentTextStyles.Subtitle),
            Column(
                FlipViewUI.FlipView(s_slides, () => Index, i => Index = i, Slide)
                    .Height(240)
                    .AccessibleName("Photos")
                    .TestId("flipview"),
                FluentUI.PipsPager(s_slides.Length, () => Index, i => Index = i).AccessibleName("Photo")
            ).Gap(8).AlignItems(Align.Center).Width(400).AlignSelf(Align.Start),

            Text("Vertical").TextStyle(FluentTextStyles.Subtitle),
            FlipViewUI.FlipView(s_slides, () => VerticalIndex, i => VerticalIndex = i, Slide, Orientation.Vertical)
                .Width(400)
                .Height(240)
                .AccessibleName("Photos, vertical"),

            Text("Right to left").TextStyle(FluentTextStyles.Subtitle),
            FlipViewUI.FlipView(s_slides, () => MirroredIndex, i => MirroredIndex = i, Slide)
                .Width(400)
                .Height(240)
                .Direction(LayoutDirection.RightToLeft)
                .AccessibleName("Photos, right to left"),

            Text("Items that change").TextStyle(FluentTextStyles.Subtitle),
            FlipViewUI.FlipView(Numbers, () => ChangingIndex, i => ChangingIndex = i,
                    static n => Stack(Text($"Page {n}").TextStyle(FluentTextStyles.Subtitle)).AlignItems(Align.Center))
                .Width(400)
                .Height(160)
                .AccessibleName("Pages"),
            Row(
                Button("Add a page", () => Count++),
                Button("Remove a page", () => Count = Math.Max(0, Count - 1)),
                Text(() => $"Page {ChangingIndex + 1} of {Count}").TextStyle(FluentTextStyles.Body)
            ).Gap(8).AlignItems(Align.Baseline)
        ).Gap(12).Padding(24);
}
