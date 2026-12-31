# Fuju.FlipView

A flip view for [Fuju](https://github.com/eimsound/Fuju): one item of a collection at a time, flipped through with
buttons, the keyboard, the wheel or a swipe, as WinUI's `FlipView`, in Fluent's style. Part of
[Fuju.Toolkit](https://github.com/eimsound/Fuju.Toolkit).

```sh
dotnet add package Fuju.FlipView --prerelease
```

```csharp
using Fuju;
using Fuju.Fluent;
using static Fuju.FlipView.FlipViewUI;
using static Fuju.UI;

public sealed partial class Album : Component
{
    private static readonly string[] Photos = ["dawn.jpg", "forest.jpg", "harbour.jpg"];

    [State] public partial int Index { get; set; }

    protected override Node Build() =>
        Column(
            FlipView(Photos, () => Index, i => Index = i, photo => Image(photo))
                .Height(300)
                .AccessibleName("Photos"),
            FluentUI.PipsPager(Photos.Length, () => Index, i => Index = i)  // optional: a pip for each photo
        ).Gap(8).AlignItems(Align.Center);
}
```

- **The items** come from a list, or a tracked function returning one (`FlipView(() => Items, ...)`, a `StateList<T>`
  changed in place included), and a template builds each item's node. Only the item shown and its neighbours have
  nodes; an item that stays at its index keeps its node when the list changes.
- **The index** of the item shown is bound both ways and kept within the items. The flip view shows whatever the index
  reads after the user flips, so an application can refuse a flip by keeping its index.
- **The buttons**: while a mouse or pen moves over it, previous and next buttons show at its edges, where there is an item
  to flip to, and hide three seconds after the pointer last moved, or at once when a finger touches it.
- **The keyboard**: the arrow keys and `Page Up` and `Page Down` flip to the previous or next item, `Home` and `End` to
  the first and last.
- **The pointer, a finger and a trackpad** drag the items along, as far as the neighbours, and settle on the nearest
  one, or on the next along a flick. The wheel flips once a notch.
- **Motion**: a flip to a neighbour slides over Fluent's point-to-point motion; a jump further shows the item at once;
  reduced motion shows every item at once.
- **Orientation and direction**: `FlipView(..., Orientation.Vertical)` stacks the items; in right-to-left layout the
  horizontal one mirrors, its left and right arrows included.
- **Accessibility**: a list box described as "flip view" whose one option is the item shown, with its position among
  the items; the buttons are "Previous" and "Next". Give it a name with `.AccessibleName(...)`; What
  it reads follows the interface language; `Fuju.FlipView.RoleDescription` in the application's string table, or
  `FlipViewStrings.Current`, changes it ([localisation](https://github.com/eimsound/Fuju/blob/main/docs/guide/localisation.md)).
- **Colours** follow Fluent's tokens (`FlipViewTokens`), in light, dark and high contrast.
