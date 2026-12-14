# Fuju.Maps

An interactive vector map for [Fuju](https://github.com/eimsound/Fuju) applications: Mapbox Vector Tiles drawn from a
MapLibre style. The application supplies both, the style as JSON and the tiles through a loader, so the map has no built-in
provider, no key and no network code of its own. It is Native AOT and trim safe.

- **Style.** Background, fill, line, circle and symbol layers (text only), with MapLibre's expressions, legacy filters,
  zoom functions and layer properties, read after maplibre-style-spec v8. Lines are dashed by `line-dasharray`, its
  lengths in line widths. What a style sets that the map does not draw is listed in `MapStyle.Diagnostics` (fill and
  line patterns, icons and sprites, raster, hillshade, heatmap and fill-extrusion layers).
- **Tiles.** Vector tiles at any zoom: a loaded ancestor or its children stand in for a tile while it loads, loads that
  leave the view are cancelled, and the least recently used tiles are dropped beyond a capacity. A tile's shapes are built
  once and a pan only moves them. Lines are drawn with Fuju's non-scaling stroke, their width in screen pixels, so a zoom
  moves their outlines to the new scale and width instead of stroking them again (until a width doubles); fills are
  triangulated again at each new scale, and dashed lines, whose dashes are in pixels, and lines with a gap width, whose
  two sides lie a number of pixels from the path, are made again at each step of a zoom.
- **Labels.** Placed across tiles in a fixed order with collision detection, so which labels show does not depend on the
  order tiles arrive in; they fade in and out on the window's clock, with halos, sharp or blurred. Labels along lines
  turn with the line as a whole.
- **Camera.** Centre, zoom and bearing (no pitch), two-way bindable. Drag to pan with inertia, scroll, trackpad or pinch to
  zoom about the pointer, two fingers to turn, double-click to zoom in, arrows, `+` and `-` from the keyboard (Shift with
  left and right turns). Moves ease on the window's clock and happen at once under reduced motion.
- **Markers** are Fuju nodes at geographic positions, in the Tab order. `QueryFeatures` returns the features under a
  point.
- **Accessible.** The map is a region with zoom and reset-bearing actions, and announces where it settled, politely, after
  the user moves it.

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
