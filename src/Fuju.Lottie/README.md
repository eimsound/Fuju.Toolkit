# Fuju.Lottie

Lottie (Bodymovin) animations for [Fuju](https://github.com/eimsound/Fuju): reads them and plays them on the window's
clock, with loops, segments, markers, speed, scrubbing and reduced motion. Part of
[Fuju.Toolkit](https://github.com/eimsound/Fuju.Toolkit).

**Status: it does not draw yet.** The player reads the animation, plays its timing, measures, describes itself to
screen readers and works out every frame (each layer, mask, matte and shape with its modifiers) into a display list,
but nothing is drawn: drawing a Lottie frame needs what Fuju's renderer does not offer yet (blend modes, track mattes
and masks combined by their modes, dashed strokes, radial gradients with a focal point, and, in the published
0.1.0-preview.16, transforms that turn, skew or scale unevenly and gradients on paths), and the package waits for them
rather than drawing part of a frame.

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
- **Layout**: the animation's size, fitted into the space given by `.Stretch(...)` (`Uniform` by default), centred.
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
  left to the renderer with its font, size, colours, tracking, line height and justification.
- **Slots** (`sid`) and embedded images.

Where the format leaves room, these choices were made:

- **Twist** has no published definition (After Effects' own is closed, and lottie-web, Skottie, ThorVG and
  python-lottie do not play it). Here every point turns about the centre by the angle times `1 − d / R`, where `d` is
  its distance from the centre and `R` that of the farthest vertex: the full angle at the centre, none at the edge.
- **Merge paths** other than *merge* combine the shapes as polygons flattened within a quarter of a device pixel, as
  the format allows ("visually indistinguishable"), so the merged outline is made of straight segments.
- **Offset path**'s miter limit is a ratio of the offset, as a stroke's is in After Effects, and its round joins are
  circular arcs about the corner they go round (lottie-web's are wider than the arc).
- **Paints and merges**: merge paths takes the shapes before it out of the paints before it, as After Effects and
  lottie-android do; a modifier changes each shape in the shape's own coordinates, as lottie-web does.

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
