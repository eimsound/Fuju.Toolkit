# Fuju.Swipe

Swipe commands for [Fuju](https://github.com/eimsound/Fuju): commands uncovered or run by swiping an item sideways, as
WinUI's `SwipeControl`, in Fluent's style. Part of [Fuju.Toolkit](https://github.com/eimsound/Fuju.Toolkit).

```sh
dotnet add package Fuju.Swipe --prerelease
```

```csharp
using Fuju;
using Fuju.Fluent;
using Fuju.Swipe;
using static Fuju.Swipe.SwipeUI;
using static Fuju.UI;

Node MessageRow(Message m) =>
    Swipe(Text(m.Subject).Padding(12))
        .StartItems(SwipeItems.Reveal(
            new SwipeItem("Reply", () => Reply(m)) { Icon = FluentIcons.ArrowReply16Regular },
            new SwipeItem("Flag", () => Flag(m)) { Icon = FluentIcons.Flag16Regular }))
        .EndItems(SwipeItems.Execute(
            new SwipeItem("Delete", () => Delete(m))
            {
                Icon = FluentIcons.Delete16Regular,
                Background = FluentColors.SystemFillColorCritical,
                Foreground = FluentColors.TextOnAccentFillColorPrimary,
            }))
        .Height(56)
        .AccessibleName(m.Subject);
```

- **Sides**: `.StartItems(...)` and `.EndItems(...)` (WinUI's left and right items, mirrored in right-to-left layout),
  or `.TopItems(...)` and `.BottomItems(...)`; a swipe has horizontal or vertical items, not both.
- **Reveal** items (`SwipeItems.Reveal(...)`) stay uncovered once the swipe opens, until one is tapped. An **Execute**
  item (`SwipeItems.Execute(item)`, one item) fills the side, turns the accent colour once dragged past its threshold, and
  runs when released there.
- **Opening**: released past the smaller of the items' length and 100 pixels, or flicked, the swipe opens; otherwise it
  closes. Once open, any movement back closes it, and the other side stays shut.
- **Input**: a finger, a pen, the mouse or a precision touchpad's pan swipes. A finger across the axis pans the scroll
  view around the swipe instead, so swipes work in a `List` or `ScrollView`. The content stays interactive: a press on it
  that does not move still clicks it.
- **Closing**: a tap on a Reveal item runs it and closes the swipe (`BehaviorOnInvoked = RemainOpen` keeps it open); a
  press elsewhere in the window, a key, another swipe being swiped, the window resizing, or `swipe.Close()` closes it.
  A swipe added to the tree again (a list's recycled row) starts closed.
- **Accessibility**: every item is an action assistive technology offers on the swipe, under its text. The swipe is not
  a keyboard stop, as WinUI's is not: offer the commands another way too, such as a context menu.
- **Colours** follow Fluent's tokens (`SwipeTokens`), in light, dark and high contrast; an item may set its own
  `Background` and `Foreground`.
