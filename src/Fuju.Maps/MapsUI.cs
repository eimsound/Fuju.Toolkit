namespace Fuju.Maps;

/// <summary>The map and its modifiers: <c>using static Fuju.Maps.MapsUI;</c>.</summary>
/// <remarks>
/// The application supplies the style (<see cref="MapStyle.Parse(string)"/>) and the tiles (a <see cref="MapTileLoader"/>):
/// the map has no built-in provider and needs no key.
/// </remarks>
public static class MapsUI
{
    /// <summary>A map that draws <paramref name="style"/> from the tiles <paramref name="tileLoader"/> gives.</summary>
    /// <param name="style">The style: sources, layers and their paint.</param>
    /// <param name="tileLoader">Gets each tile's bytes; see <see cref="MapTileLoader"/>.</param>
    public static MapNode Map(MapStyle style, MapTileLoader tileLoader)
    {
        ArgumentNullException.ThrowIfNull(style);
        ArgumentNullException.ThrowIfNull(tileLoader);
        return new MapNode(style, tileLoader);
    }

    /// <summary>A marker: <paramref name="content"/> centred on <paramref name="position"/>.</summary>
    public static MapMarker Marker(LngLat position, Node content)
    {
        ArgumentNullException.ThrowIfNull(content);
        return new MapMarker(content) { Position = position };
    }

    /// <summary>A marker that follows a position: <paramref name="position"/> is tracked.</summary>
    public static MapMarker Marker(Func<LngLat> position, Node content)
    {
        ArgumentNullException.ThrowIfNull(position);
        MapMarker marker = Marker(position(), content);
        Binding<LngLat>.Start(marker, position, static (node, p) => ((MapMarker)node).Position = p);
        return marker;
    }

    // ---- Modifiers ----

    /// <summary>Adds markers to the map, in Tab order.</summary>
    public static MapNode Markers(this MapNode map, params MapMarker[] markers)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(markers);
        foreach (MapMarker marker in markers)
            map.AddMarker(marker);
        return map;
    }

    /// <summary>
    /// Binds the camera both ways: <paramref name="camera"/> is tracked and jumped to when it changes; the map calls
    /// <paramref name="setCamera"/> as the user moves it.
    /// </summary>
    public static MapNode Camera(this MapNode map, Func<MapCamera> camera, Action<MapCamera> setCamera)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(camera);
        ArgumentNullException.ThrowIfNull(setCamera);
        Binding<MapCamera>.Start(map, camera, static (node, c) => ((MapNode)node).Camera = c);
        map.AddCameraListener(setCamera);
        return map;
    }

    /// <summary>Binds the centre both ways: <paramref name="center"/> is tracked; <paramref name="setCenter"/> is called as it moves.</summary>
    public static MapNode Center(this MapNode map, Func<LngLat> center, Action<LngLat> setCenter)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(center);
        ArgumentNullException.ThrowIfNull(setCenter);
        Binding<LngLat>.Start(map, center, static (node, c) =>
        {
            var m = (MapNode)node;
            if (m.Camera.Center != c)
                m.Camera = new MapCamera(c, m.Camera.Zoom, m.Camera.Bearing);
        });
        LngLat last = map.Camera.Center;
        map.AddCameraListener(c =>
        {
            if (c.Center != last)
            {
                last = c.Center;
                setCenter(last);
            }
        });
        return map;
    }

    /// <summary>Binds the zoom level both ways: <paramref name="zoom"/> is tracked; <paramref name="setZoom"/> is called as it changes.</summary>
    public static MapNode Zoom(this MapNode map, Func<double> zoom, Action<double> setZoom)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(zoom);
        ArgumentNullException.ThrowIfNull(setZoom);
        Binding<double>.Start(map, zoom, static (node, z) =>
        {
            var m = (MapNode)node;
            if (m.Camera.Zoom != z)
                m.Camera = new MapCamera(m.Camera.Center, z, m.Camera.Bearing);
        });
        double last = map.Camera.Zoom;
        map.AddCameraListener(c =>
        {
            if (c.Zoom != last)
            {
                last = c.Zoom;
                setZoom(last);
            }
        });
        return map;
    }

    /// <summary>Binds the bearing both ways: <paramref name="bearing"/> is tracked; <paramref name="setBearing"/> is called as it changes.</summary>
    public static MapNode Bearing(this MapNode map, Func<double> bearing, Action<double> setBearing)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(bearing);
        ArgumentNullException.ThrowIfNull(setBearing);
        Binding<double>.Start(map, bearing, static (node, b) =>
        {
            var m = (MapNode)node;
            if (m.Camera.Bearing != b)
                m.Camera = new MapCamera(m.Camera.Center, m.Camera.Zoom, b);
        });
        double last = map.Camera.Bearing;
        map.AddCameraListener(c =>
        {
            if (c.Bearing != last)
            {
                last = c.Bearing;
                setBearing(last);
            }
        });
        return map;
    }

    /// <summary>Keeps the camera within a zoom range (-2 to 22 by default).</summary>
    public static MapNode ZoomRange(this MapNode map, double min, double max)
    {
        ArgumentNullException.ThrowIfNull(map);
        map.ZoomRange = (min, max);
        return map;
    }

    /// <summary>Keeps <paramref name="bounds"/> around the view: the camera does not leave them.</summary>
    public static MapNode MaxBounds(this MapNode map, GeoBounds? bounds)
    {
        ArgumentNullException.ThrowIfNull(map);
        map.MaxBounds = bounds;
        return map;
    }

    /// <summary>Turns the user's ways of moving the map on or off: dragging, zooming (scroll, pinch, double-click, keys), turning (keys) and the keyboard as a whole.</summary>
    public static MapNode Interactions(this MapNode map, bool pan = true, bool zoom = true, bool rotate = true, bool keyboard = true)
    {
        ArgumentNullException.ThrowIfNull(map);
        map.PanEnabled = pan;
        map.ZoomEnabled = zoom;
        map.RotateEnabled = rotate;
        map.KeyboardEnabled = keyboard;
        return map;
    }

    /// <summary>Calls <paramref name="handler"/> whenever the camera changes, by the user or by code.</summary>
    public static MapNode OnCameraChanged(this MapNode map, Action<MapCamera> handler)
    {
        ArgumentNullException.ThrowIfNull(map);
        ArgumentNullException.ThrowIfNull(handler);
        map.AddCameraListener(handler);
        return map;
    }
}
