# Fuju.Toolkit

Extension components for [Fuju](https://github.com/eimsound/Fuju), the C# UI framework. Each component is a package of
its own, built on Fuju's public API from the packages published on nuget.org, so an application takes only the
components it uses. The components are:

- **`Fuju.Editor`**: a code editor: a rope document that opens and edits a hundred thousand lines without lag,
  incremental syntax highlighting (C#, JSON, JavaScript, TypeScript, XML, HTML, CSS, YAML, Markdown, and grammars of
  an application's own), multiple carets, find and replace, brackets in pairs and input methods.
  It shows versioned diagnostics and compares revisions in a read-only diff view, side by side or inline.
- **`Fuju.RichText`**: a rich text editor as WinUI's `RichEditBox`: paragraphs with alignment, lists and spacing; bold,
  italic, underline, strikethrough and links; inline images; undo and redo; plain text, Markdown and HTML in and out; a
  Fluent formatting toolbar.
- **`Fuju.Charts`**: line, column, bar and scatter charts, segmented bars and sparklines that follow a
  data-visualisation method by construction: a colour-vision-safe palette whose colours follow the series, quiet axes,
  thin marks, a legend, a crosshair and tooltips, reading with the keyboard and assistive technology, a table view of
  every chart, and high contrast.
- **`Fuju.Glass`**: optical glass surfaces (`Frosted`, `Acrylic`, `Liquid`, `Clear`, `Prismatic`) and SDF smooth-min
  liquid-merging containers built on Fuju's layer effect shaders (`WGSL`, `MSL`, `HLSL`).
- **`Fuju.Markdown`**: renders GitHub Flavored Markdown (tables, task lists, strikethrough, autolinks, fenced code) in
  Fluent's style, parsed incrementally so that text streamed in (an AI's answer) is shown as it arrives, with a reveal
  effect and pacing of the application's choosing; its code blocks take `Fuju.Editor`'s highlighting or another; its text is selectable across the whole document and copied as
  text, HTML and Markdown.
- **`Fuju.Rating`**: a row of stars to read or set a rating, as WinUI's `RatingControl`: set with the pointer or the
  keyboard, cleared by choosing the rating again, with a placeholder (such as others' average) while none is set, a
  caption, fractional stars shown, and a read-only form.
- **`Fuju.Swipe`**: commands revealed or run by swiping an item sideways, as WinUI's `SwipeControl`: items uncovered at
  either side (or top and bottom) that stay open until chosen, or one item run when released past its threshold, with a
  finger, a pen, the mouse or a touchpad, inside a scrolling list, and offered to assistive technology as actions.
- **`Fuju.FlipView`**: one item of a collection at a time, flipped through with buttons, the keyboard, the wheel or a
  swipe, as WinUI's `FlipView`.
- **`Fuju.PullToRefresh`**: pulling a scrolled list past its start to refresh it, as WinUI's `RefreshContainer`: a
  finger, a pen or a trackpad pulls in any of four directions, an arrow turns, pulses past the threshold and spins while
  the application refreshes, ended by a deferral; a refresh action for the keyboard and assistive technology.
- **`Fuju.Lottie`**: reads Lottie (Bodymovin) animations and plays them on the window's clock, with loops, segments,
  markers, speed, scrubbing and reduced motion, working out every frame (layers, masks, mattes, shapes and all their
  modifiers) and drawing it with Fuju's renderer, including conic gradients, every blend mode, track mattes, masks,
  dashes, images and text on a path.
- **`Fuju.Maps`**: an interactive vector map: Mapbox Vector Tiles and a MapLibre style, both supplied by the
  application, with pan, zoom and rotation by pointer, touch and keyboard, lines in screen pixels (dashed ones
  included) that a zoom does not stroke again, sprite patterns and icons, labels with halos, markers and feature queries.
- **`Fuju.Camera`**: a live camera preview: the system's cameras, their formats and hot-plug, the camera permission,
  and a preview that opens the camera while its window is shown, drawn from the capture's own GPU surfaces where the
  system allows (AVFoundation, Media Foundation, PipeWire or V4L2, Camera2, `getUserMedia`); its package carries the
  Android assembly beside the one for every other system.

**Status:** All listed components are in the Gallery.

## Languages

The components that have words of their own, shown or read by a screen reader, come with them in the 40 languages of
Fuju's controls. They follow the language and region of the application, the window or the part of it they are in, and
change with it. An application rewords one with a message named after the component, such as `Fuju.Charts.Table`,
in its own string table, and keeps only the languages it needs with `FujuControlLanguages`, as for Fuju's controls: see
[Fuju's localisation guide](https://github.com/eimsound/Fuju/blob/main/docs/guide/localisation.md). The Gallery has a choice of
language and region above its list of pages.

## Building and testing

With the .NET SDK of `global.json`, on macOS, Windows or Linux:

```sh
dotnet build Fuju.Toolkit.slnx                       # every component, its tests and the gallery
dotnet test --solution Fuju.Toolkit.slnx             # all tests
dotnet test --project tests/Fuju.Charts.Tests        # one component's tests
dotnet run --project samples/Gallery                 # the gallery: a page for each component
dotnet pack src/Fuju.Charts                          # one package, in artifacts/package/release/
dotnet publish samples/Gallery -c Release -p:FujuPackage=true   # the packaged gallery (a .app on macOS)
```

The Camera page can ask for the camera on macOS only from the packaged gallery: a program started with `dotnet run` has
no `Info.plist` to say why it wants the camera, so Fuju.Camera does not ask there, and shows the camera only where the
system already lets the terminal or the IDE that started it use the camera.

The repository builds against Fuju's packages on nuget.org, at the version of `Fuju.Sdk` in `global.json`. Adding a
component and releasing one are described in [AGENTS.md](AGENTS.md).

Licensed under the [Apache License 2.0](LICENSE).
