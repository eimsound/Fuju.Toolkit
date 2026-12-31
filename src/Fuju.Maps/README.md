# Fuju.Maps

An interactive vector map for [Fuju](https://github.com/eimsound/Fuju) applications: Mapbox Vector Tiles drawn from a
MapLibre style. The application supplies both, the style as JSON and the tiles through a loader, so the map has no built-in
provider, no key and no network code of its own. It is Native AOT and trim safe.

- **Style.** Background, fill, line, circle and symbol layers with MapLibre expressions, legacy filters,
  zoom functions and layer properties. Lines can use dashes in units of line width. The application can supply
  sprite sheets for icons and repeating background, fill and line patterns. `MapStyle.Diagnostics` lists the
  properties and layers the map cannot draw.
- **Tiles.** Vector tiles at any zoom: a loaded ancestor or its children stand in for a tile while it loads, loads that
  leave the view are cancelled, and the least recently used tiles are dropped beyond a capacity. A tile's shapes are built
  once and a pan only moves them. Lines are drawn with Fuju's non-scaling stroke, their width in screen pixels, so a zoom
  moves their outlines to the new scale and width instead of stroking them again (until a width doubles); fills are
  triangulated again at each new scale, and dashed lines, whose dashes are in pixels, and lines with a gap width, whose
  two sides lie a number of pixels from the path, are made again at each step of a zoom.
- **Labels.** Placed across tiles in a fixed order with collision detection, so which labels show does not depend on the
  order tiles arrive in; they fade in and out on the window's clock, with halos, sharp or blurred. Labels along lines
  bend with them, each letter turned with the line under it and tested for collisions on its own, with
  `text-max-angle` and `text-keep-upright` as in MapLibre.
- **Camera.** Centre, zoom and bearing (no pitch), two-way bindable. Drag to pan with inertia, scroll, trackpad or pinch to
  zoom about the pointer, two fingers to turn, double-click to zoom in, arrows, `+` and `-` from the keyboard (Shift with
  left and right turns). Moves ease on the window's clock and happen at once under reduced motion.
- **Markers** are Fuju nodes at geographic positions, in the Tab order. `QueryFeatures` returns the features under a
  point.
- **Accessible.** The map is a region with zoom and reset-bearing actions, and announces where it settled, politely, after
  the user moves it. What it says follows the interface language and its numbers the region; a message such as
  `Fuju.Maps.ZoomIn` in the application's string table changes one of its texts and `MapStrings.Current` all of them
  ([localisation](https://github.com/eimsound/Fuju/blob/main/docs/guide/localisation.md)).

## Installing

```sh
dotnet add package Fuju.Maps --prerelease
```

## Using it

```csharp
using Fuju.Maps;
using static Fuju.Maps.MapsUI;
using static Fuju.UI;

MapStyle style = MapStyle.Parse(styleJson); // a MapLibre style, from a file or your server

// Called for each tile the map needs: return its bytes (gzip or not), or null where there is none.
ValueTask<ReadOnlyMemory<byte>?> LoadTile(MapTileRequest request, CancellationToken cancel) => /* request.Url, or request.Tile */;

Node Content() => Map(style, LoadTile)
    .Camera(() => camera, c => camera = c)
    .Markers(Marker(new LngLat(12.5, 41.9), Text("Rome")).AccessibleName("Rome"))
    .AccessibleName("Map of Italy");
```

`MapNode.EaseTo`, `FitBounds`, `ScreenToLngLat` and `LngLatToScreen` move and read the camera from code.


### Icons and patterns

`style.SpriteUrls` gives each sprite ID and base URL. For a single sheet the ID is `default`. Read the
matching JSON and PNG at the same resolution, for example `places@2x.json` and `places@2x.png`. A local
sheet can also be supplied to a style without a URL. For example, given the bytes of each file,

```csharp
using Fuju.Graphics;
using Fuju.Imaging;

DecodedImage decoded = new PngDecoder().Decode(pngBytes, default, CancellationToken.None);
Bitmap sheet = new(decoded.Width, decoded.Height, decoded.Frames[0].Pixels);
if (!style.ApplySprite(indexBytes, sheet))
    throw new InvalidDataException("The sprite index does not match the image.");
```

Apply the sheet on the UI thread and keep the bitmap alive while the style uses it. The map can already
be on screen. Replacing the sheet updates the symbols and patterns without fetching the tiles again.
An invalid index leaves the current sheet intact. For additional sheets, pass the ID as the third argument
and prefix each name with the ID, as in `rail:station`.

A symbol layer can give `icon-image` a name, a template such as `"{category}-pin"` or an expression
such as `["coalesce", ["image", ["get", "category"]], ["image", "pin"]]`. Icons respect the index's
`pixelRatio`. A regular icon keeps its colours and a signed distance field icon uses `icon-color`.
Set `icon-anchor`, `icon-offset`, `icon-size` and `icon-rotate` for placement. Text and icon test
for collisions independently. With `text-optional`, an icon can remain when its text does not fit.

`background-pattern` and `fill-pattern` tile a named image from the map origin. `line-pattern` scales
the image to the width of the line and repeats it along the path.
