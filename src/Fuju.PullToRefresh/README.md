# Fuju.PullToRefresh

Pull to refresh for [Fuju](https://github.com/eimsound/Fuju): pulling a scrolled list past its start refreshes it, as
WinUI's `RefreshContainer` and `RefreshVisualizer`, in Fluent's style. Part of
[Fuju.Toolkit](https://github.com/eimsound/Fuju.Toolkit).

```sh
dotnet add package Fuju.PullToRefresh --prerelease
```

```csharp
using Fuju;
using Fuju.PullToRefresh;
using static Fuju.UI;

public sealed partial class Inbox : Component
{
    private PullToRefreshNode? _list;

    [State] public partial IReadOnlyList<Message> Messages { get; set; } = [];

    protected override Node Build() =>
        Column(
            Button("Refresh", () => _list?.RequestRefresh()),    // for users without touch, as WinUI recommends
            _list = PullToRefreshUI.PullToRefresh(
                    List(() => Messages, static m => m.Id, static m => Text(m.Subject)),
                    e => Reload(e.GetDeferral()))
                .AccessibleName("Messages")
                .Height(400));

    private async void Reload(RefreshDeferral deferral)
    {
        Messages = await Mail.FetchAsync();
        deferral.Complete();                                     // the indicator stops spinning and goes
    }
}
```

- **The pull**: a finger or a pen's tip, or two fingers on a trackpad, pull the list past its start, and an arrow comes
  in with it, turning as the pull nears the threshold (80 of the indicator's 100 pixels). Past it the arrow pulses, and
  letting go refreshes: the list stays 80 pixels in while the arrow spins, until the refresh completes. Letting go
  short of it, or pulling with a gesture that began away from the list's start, refreshes nothing. The mouse and the
  wheel do not pull, as in WinUI.
- **The trackpad** pulls where the system reports the gesture's start and end: on macOS and iOS, on Windows with a
  precision touchpad, and on Linux under Wayland and X11. On Android and the web, and with a Windows touchpad that is
  not a precision one, its scrolling arrives as a wheel's, which does not pull.
- **The refresh**: the handler runs; it ends when the handler returns, or when the deferrals it took
  (`e.GetDeferral()`) are completed. `RequestRefresh()` refreshes from code; F5 and `Ctrl`+`R` (`Command`+`R` on macOS)
  refresh while focus is inside. A list keeps the item in view where it is when items arrive before it, so to show
  what a refresh brought, scroll to it: `Reactive.Flush()`, then the list's `ScrollToItem(...)`, as the Gallery does.
- **The direction**: `.PullDirection(RefreshPullDirection.BottomToTop)` and the others pull past the list's end or
  sideways; the sideways directions follow right-to-left layout.
- **The state**: `State` (tracked) and `.OnRefreshStateChanged(...)`: `Idle`, `Peeking`, `Interacting`, `Pending`,
  `Refreshing`, as WinUI's.
- **Accessibility**: a group that offers a "Refresh" action and is busy while it refreshes. The
  action's name follows the interface language; `Fuju.PullToRefresh.Refresh` in the application's string table, or
  `PullToRefreshStrings.Current`, changes it ([localisation](https://github.com/eimsound/Fuju/blob/main/docs/guide/localisation.md)).
- **Colours** follow `PullToRefreshTokens`, in light, dark and high contrast.
