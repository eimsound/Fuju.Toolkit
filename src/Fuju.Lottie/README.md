# Fuju.Lottie

Lottie (Bodymovin) animations for [Fuju](https://github.com/eimsound/Fuju): reads them and plays them on the window's
clock, with loops, segments, markers, speed, scrubbing and reduced motion. Part of
[Fuju.Toolkit](https://github.com/eimsound/Fuju.Toolkit).

**Status:** it draws with Fuju's renderer, which is ahead of the published 0.1.0-preview.16: the package needs the next
Fuju release. Paths are filled and stroked with colours and linear and radial gradients under any transform, layers
and groups composited at their opacity, precompositions clipped, and text whose glyphs the file does not carry drawn
with a system font. A few things wait for Fuju's renderer and are drawn the nearest way meanwhile (see
[What the renderer does not draw yet](#what-the-renderer-does-not-draw-yet)).

```sh
dotnet add package Fuju.Lottie --prerelease
```

```csharp
using Fuju;
using Fuju.Lottie;
using static Fuju.Lottie.LottieUI;

public sealed partial class Upload : Component
{
    private static readonly LottieSource Spinner = LottieSource.File("Assets/spinner.json");
    private static readonly LottieSource Done = LottieSource.FromResource(typeof(Upload).Assembly, "Upload.done.json");

    [State] public partial bool Uploading { get; set; } = true;
    [State] public partial double Position { get; set; }

    protected override Node Build() =>
        UI.Column(
            Lottie(Spinner)
                .Loop()
                .Playing(() => Uploading)
                .AccessibleName("Uploading"),
            Lottie(Done)
                .Segment("check")                        // a marker of the file
                .Speed(1.5)
                .OnCompleted(() => Uploading = false),
            Lottie(Spinner)
                .Playing(false)
                .Progress(() => Position, v => Position = v)   // a scrubber: 0 to 1
                .Stretch(Stretch.UniformToFill)
                .Width(120).Height(80)
        ).Gap(8);
}
```

- **Sources** (`LottieSource`): `File`, `FromBytes`, `FromString`, `FromStream`, `FromResource` and `FromComposition`.
  A source reads its animation once, the first time a player shows it, and keeps it; share a source to read a file
  once. Images embedded in the file need nothing; images in files of their own are found by `.WithImages(asset =>
  ...)`, or beside the animation for `File`.
- **Compositions** (`LottieComposition.Parse` and `Load`): the size, frame rate, frames, markers, images, and the
  features the file uses that are not played (`UnsupportedFeatures`), each named once. Reading is lenient, as the
  format's players are: what is not known is skipped and named, never an error. A file is rejected
  (`LottieFormatException`) only when it is not JSON or lacks layers, a frame rate, an out point, a width or a height.
- **Playback** follows the window's clock (`WindowHost.Clock`): by default the animation plays once from its first
  frame and stops on its last. `.Loop()` repeats it for ever, `.Loop(3)` three times; `.Speed(2)` doubles its pace and
  a negative speed plays it backwards; `.Playing(...)` pauses and resumes it, and playing again after the end starts
  over. A hidden player asks for no frames.
- **Segments**: `.Segment(fromFrame, toFrame)`, `.Segment("marker")` (its time and duration),
  `.Segment("from", "to")` (from one marker up to another), or `.Segment(() => state)` to play the marker a state
  names, starting it over when the state changes.
- **Progress**: `.Progress(() => p, v => p = v)` follows and sets the position, 0 at the segment's first frame and 1
  at its last; the player's own writes are not taken as moves. `.OnCompleted(...)` runs when a play that does not
  repeat for ever ends.
- **Reduced motion** (the system's setting or the app theme's): the player shows a still frame and does not start by
  itself: the last frame of an animation that plays once, the first of one that repeats, or `.StillFrame(p)`. Turning
  `.Playing(...)` on after it is shown is the user's choice, and plays it.
- **Layout**: the animation's size, fitted into the space given by `.Stretch(...)` (`Uniform` by default), centred;
  what a filled or unscaled animation has outside its box is not shown.
- **Accessibility**: an image named by `.AccessibleName(...)`; without a name it is decoration, which screen readers
  skip.
- **Errors**: `.OnFailed(e => ...)` receives a `LottieFormatException`, or the `IOException` of a file that cannot be
  read; the player then shows nothing.

## What it reads and works out

Lottie 1.0 ([lottie-spec](https://lottie.github.io/lottie-spec/)) and the Bodymovin exporter's extensions, including
the older files that carry end values in their keyframes:

- **Layers**: shape, solid, image, null, precomposition and text layers; parenting; in and out points, start time and
  time stretch; time remapping; auto-orient; the blend modes; hidden layers (still parents and mattes).
- **Masks**: add, subtract, intersect, lighten, darken and difference, inverted, with opacity, feather and expansion.
- **Track mattes**: alpha, inverted alpha, luma and inverted luma, by the layer above or by index (`tp`).
- **Shapes**: rectangles, ellipses, polygons and stars, paths; groups and their transforms; fills, strokes (width,
  caps, joins, miter limit, dashes), linear and radial gradients (with the highlight's focal point) for both.
- **Modifiers**, all worked out on the CPU: trim paths (simultaneous and individual), rounded corners, merge paths
  (all five modes), offset path, pucker and bloat, twist, zig zag and repeater.
- **Keyframes**: Bézier easing per dimension, hold keyframes, spatial tangents (motion along a curve at the eased
  speed), split positions, shapes of different vertex counts.
- **Text**: documents changing over time; glyphs given as shapes in the file are filled and stroked; other text is
  shaped with a system font (the file's family and style) and drawn with its size, colours, tracking, line height and
  justification.
- **Slots** (`sid`) and embedded images.

Each behaviour follows a reference, named in the code where it is implemented: lottie-web 5.12.2 first, then
lottie-spec, and Skottie where lottie-web has none or the two disagree. Where they differ, these choices were made:

- **Layer time**: a layer's own properties run on its composition's time, and a precomposition's layers on
  `(t − st) / sr`, as lottie-web and Skottie do (lottie-spec writes `t / sr − st`).
- **Transforms and polystars** follow lottie-web: the skew turns about its axis as lottie-web's `skewFromAxis` and is
  not limited to ±85° (Skottie turns the other way and limits it); a star has `floor(pt)` points, clockwise (Skottie
  and lottie-spec round `pt`, and lottie-spec's algorithm goes anticlockwise).
- **Spatial tangents** follow Skottie: an easing past either end carries on along the end's tangent (lottie-web holds
  the end point).
- **Repeater** copies are lottie-web's, except that each copy takes its step when a negative whole offset reaches zero
  (lottie-web places two copies together there).
- **Masks**: lighten and darken add, as in lottie-web; difference is an exclusive or, as in Skottie; a mask without a
  mode intersects (lottie-spec's default); expansion has miter corners, as lottie-web's stroke.
- **Twist** is defined by no reference: lottie-spec does not describe it, and neither lottie-web nor Skottie plays it.
  Here every point turns about the centre by the angle times `1 − d / R`, where `d` is its distance from the centre
  and `R` that of the farthest vertex: the full angle at the centre, none at the edge.
- **Merge paths** takes the shapes before it out of the paints before it, as Skottie does (`kSuppressDraws`; lottie-web
  does not play merge paths). Modes other than *merge* combine the shapes as polygons flattened within a quarter of a
  device pixel, as lottie-spec allows for shapes ("visually indistinguishable"), so the outline is straight segments.
- **Offset path** joins as Skottie's, which strokes the path: the miter limit is SVG's ratio and round joins are
  circular arcs (lottie-web compares the limit with a distance and draws wider round joins).
- **Playback** forwards is lottie-web's; backwards mirrors it from the last frame, and `Loop(n)` plays n times.

## What the renderer does not draw yet

Each waits for a capability of Fuju's renderer, and is drawn meanwhile as follows; the frame is otherwise complete.

- **Blend modes** (multiply, screen and the rest, and add): the layer is composited normally.
- **Track mattes**: the matted layer is drawn without its matte, and the matte layer is not drawn.
- **Masks** other than an add or intersect mask followed by intersect masks, none inverted, translucent or feathered
  (those are drawn exactly, as clips): subtract, difference, a second add, an inverted, translucent or feathered mask
  is left out.
- **Dashed strokes** are drawn undashed.
- **A radial gradient's focal point** (the highlight): the gradient is drawn from its centre.
- **Image layers** are not drawn.
- **The stroke of text in a system font** is not drawn; its fill is. (Text whose glyphs the file carries is filled
  and stroked as shapes.)

## What it does not play

Named in `UnsupportedFeatures` when a file uses it:

- **Expressions**: each property with one plays its static value (the value After Effects shows without the
  expression). Expressions are JavaScript; running them needs a JavaScript engine in the application, which a Native
  AOT package does not bring.
- **Layer effects and layer styles** (drop shadows, blurs, fills, tints and the rest): each is a renderer of its own.
- **3D layers, cameras and lights**: Fuju draws in 2D; the 2D part of a 3D layer's transform plays.
- **Text animators, text on a path and text box wrapping**: the text plays as its documents say, unanimated, on a
  straight baseline, its lines broken only where the text breaks them.
- **Conic gradients** (a Bodymovin extension), **motion blur**, **audio, video and image-sequence layers**,
  **adjustment and data layers**, and **glyphs drawn with precompositions**.
