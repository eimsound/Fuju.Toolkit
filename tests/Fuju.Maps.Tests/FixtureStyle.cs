namespace Fuju.Maps.Tests;

/// <summary>A synthetic style for <see cref="FixtureTiles.World"/>, written for these tests (no third-party content).</summary>
internal static class FixtureStyle
{
    public const string Json = """
        {
          "version": 8,
          "name": "Fixture",
          "center": [0, 0],
          "zoom": 1,
          "sources": {
            "world": { "type": "vector", "tiles": ["fixture://{z}/{x}/{y}"], "maxzoom": 0 },
            "photo": { "type": "raster", "tiles": ["fixture://raster/{z}/{x}/{y}"], "tileSize": 256 }
          },
          "layers": [
            { "id": "background", "type": "background", "paint": { "background-color": "#f0ede5" } },
            { "id": "water", "type": "fill", "source": "world", "source-layer": "water",
              "filter": ["==", "class", "ocean"],
              "paint": { "fill-color": "#a0c8f0", "fill-outline-color": "#6090c0" } },
            { "id": "roads", "type": "line", "source": "world", "source-layer": "roads",
              "layout": { "line-cap": "round", "line-join": "round" },
              "paint": {
                "line-color": ["match", ["get", "class"], "motorway", "#e07040", "#ffffff"],
                "line-width": ["interpolate", ["exponential", 1.5], ["zoom"], 0, ["*", 0.5, ["get", "lanes"]], 10, ["*", 2, ["get", "lanes"]]]
              } },
            { "id": "dashed", "type": "line", "source": "world", "source-layer": "roads",
              "paint": { "line-dasharray": [2, 1] } },
            { "id": "places-dots", "type": "circle", "source": "world", "source-layer": "places",
              "paint": { "circle-radius": ["step", ["get", "rank"], 6, 2, 4], "circle-color": "#303030" } },
            { "id": "places", "type": "symbol", "source": "world", "source-layer": "places",
              "layout": { "text-field": "{name}", "text-size": 14, "text-anchor": "top", "text-offset": [0, 0.6],
                          "symbol-sort-key": ["get", "rank"] },
              "paint": { "text-color": "#202020" } },
            { "id": "extruded", "type": "fill-extrusion", "source": "world", "source-layer": "water" },
            { "id": "water", "type": "fill", "source": "world", "source-layer": "water" },
            { "id": "nowhere", "type": "fill", "source": "missing", "source-layer": "water" },
            { "id": "photo", "type": "raster", "source": "photo" }
          ]
        }
        """;

    public static MapStyle Load() => MapStyle.Parse(Json);
}
