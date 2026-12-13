using Fuju;
using static Fuju.UI;

namespace Gallery;

/// <summary>The list of pages beside the page chosen.</summary>
public sealed partial class Shell : Component
{
    [State] public partial int Selected { get; set; }

    protected override Node Build()
    {
        if (Pages.All.Length == 0)
            return Text("No component has a page yet.").Padding(24);

        return SplitPanel(
            Column(RadioButtons(() => Selected, i => Selected = i, Pages.All.Select(p => p.Name).ToArray())).Padding(12),
            ScrollView(Column(Dynamic(() => Pages.All[Selected] is { } page ? page.Content().TestId("page:" + page.Name) : null))
                .Padding(24).AlignItems(Align.Stretch)),
            startMinimum: 160, endMinimum: 320);
    }
}
