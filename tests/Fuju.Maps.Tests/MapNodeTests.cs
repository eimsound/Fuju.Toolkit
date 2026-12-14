using Fuju.Accessibility;
using Fuju.Testing;

namespace Fuju.Maps.Tests;

/// <summary>Camera maths, and the map driven as a user drives it: pan, pinch with rotation, wheel and keyboard.</summary>
[TestClass]
public sealed class MapNodeTests
{
    private static readonly Size s_size = new(400, 300);

    private static UITest Mount(MapCamera camera, out MapNode map)
    {
        MapNode node = MapsUI.Map(TestWorld.Style(), TestWorld.Loader(TestWorld.Tile(("Rome", 1, 2048, 2048)))).AccessibleName("Test map").TestId("map");
        node.Renderer.DecodesInBackground = false;
        node.Camera = camera;
        UITest ui = UITest.Mount(() => node, s_size);
        map = node;
        return ui;
    }

    // ---- Camera maths ----

    [TestMethod]
    public void ScreenAndGeographicPositionsConvertBothWaysAtAnyBearing()
    {
        foreach (double bearing in new[] { 0, 30, 90, -135, 200 })
        {
            MapTransform t = new();
            t.Resize(400, 300);
            t.Jump(new MapCamera(new LngLat(12.5, 41.9), 6.3, bearing));
            (double cx, double cy) = t.LngLatToScreen(new LngLat(12.5, 41.9));
            Assert.AreEqual(200, cx, 1e-6);
            Assert.AreEqual(150, cy, 1e-6);
            foreach ((double x, double y) in new[] { (10.0, 20.0), (390.0, 20.0), (300.0, 280.0) })
            {
                LngLat p = t.ScreenToLngLat(x, y);
                (double rx, double ry) = t.LngLatToScreen(p);
                Assert.AreEqual(x, rx, 1e-4, "bearing " + bearing);
                Assert.AreEqual(y, ry, 1e-4, "bearing " + bearing);
            }
        }
    }

    [TestMethod]
    public void WithABearingOf90EastIsUpAndSouthIsToTheRight()
    {
        MapTransform t = new();
        t.Resize(400, 300);
        t.Jump(new MapCamera(new LngLat(0, 0), 4, 90));
        (double ex, double ey) = t.LngLatToScreen(new LngLat(10, 0));
        Assert.AreEqual(200, ex, 1e-6);
        Assert.IsTrue(ey < 150, "East is above the centre.");
        (double sx, double sy) = t.LngLatToScreen(new LngLat(0, -10));
        Assert.IsTrue(sx > 200, "South is to the right.");
        Assert.AreEqual(150, sy, 1e-6);
    }

    [TestMethod]
    public void TheCameraIsClampedToTheZoomRange()
    {
        using UITest ui = Mount(new MapCamera(new LngLat(0, 0), 3), out MapNode map);
        map.ZoomRange = (2, 5);
        map.Camera = new MapCamera(new LngLat(0, 0), 9);
        Assert.AreEqual(5, map.Camera.Zoom);
        map.Camera = new MapCamera(new LngLat(0, 0), -1);
        Assert.AreEqual(2, map.Camera.Zoom);
    }

    [TestMethod]
    public void FitBoundsShowsTheBoundsInsideThePadding()
    {
        using UITest ui = Mount(new MapCamera(new LngLat(0, 0), 1), out MapNode map);
        GeoBounds bounds = new(6.6, 36.6, 18.5, 47.1);
        map.FitBounds(bounds, new Edges(20), animate: false);
        Point sw = map.LngLatToScreen(new LngLat(bounds.West, bounds.South));
        Point ne = map.LngLatToScreen(new LngLat(bounds.East, bounds.North));
        Assert.IsTrue(sw.X >= 19.5f && ne.X <= 380.5f && ne.Y >= 19.5f && sw.Y <= 280.5f, $"{sw} {ne}");
        Assert.IsTrue(sw.X < 21 || ne.Y < 21 || ne.X > 379 || sw.Y > 279, "It is as large as the padding lets it be.");
    }

    // ---- Gestures ----

    [TestMethod]
    public void DraggingPansTheMapSoThatTheGroundFollowsThePointer()
    {
        using UITest ui = Mount(new MapCamera(new LngLat(10, 20), 4, 20), out MapNode map);
        LngLat grabbed = map.ScreenToLngLat(new Point(200, 150));
        ui.Drag(map, new Point(300, 190));
        LngLat now = map.ScreenToLngLat(new Point(300, 190));
        Assert.AreEqual(grabbed.Longitude, now.Longitude, 0.02);
        Assert.AreEqual(grabbed.Latitude, now.Latitude, 0.02);
        Assert.IsTrue(map.Camera.Center.Longitude < 10, "The ground moved east, so the centre is west of where it was.");
    }

    [TestMethod]
    public void PinchingZoomsAndTwoFingersTurningTheMapClockwiseTurnsItsBearingDown()
    {
        using UITest ui = Mount(new MapCamera(new LngLat(10, 20), 4), out MapNode map);
        ui.Pinch(map, 2, rotation: MathF.PI / 6);
        ui.AdvanceTime(TimeSpan.FromSeconds(1));
        Assert.AreEqual(5, map.Camera.Zoom, 0.05, "Twice as far apart is one level in.");
        // PinchEventArgs.Rotation is clockwise on the screen; the ground turns with the fingers, so north, which is bearing
        // degrees anticlockwise of up, ends up 30 degrees more clockwise: the bearing is 30 degrees less.
        double bearing = map.Camera.Bearing;
        Assert.AreEqual(-30, bearing > 180 ? bearing - 360 : bearing, 0.5);
        Assert.AreEqual(10, map.Camera.Center.Longitude, 0.01, "The fingers turn about the centre of the map, which stays put.");
    }

    [TestMethod]
    public void AFingerPansAgainAfterAPinchHasEnded()
    {
        using UITest ui = Mount(new MapCamera(new LngLat(10, 20), 4), out MapNode map);
        ui.Pinch(map, 1.5f);
        MapCamera pinched = map.Camera;
        ui.Swipe(map, 60, 0);
        Assert.IsTrue(map.Camera.Center.Longitude < pinched.Center.Longitude, "The touch of the pinch's fingers is forgotten.");
    }

    [TestMethod]
    public void PinchingTheOtherWayTurnsTheBearingUp()
    {
        using UITest ui = Mount(new MapCamera(new LngLat(10, 20), 4), out MapNode map);
        ui.Pinch(map, 1.5f, rotation: -MathF.PI / 4);
        ui.AdvanceTime(TimeSpan.FromSeconds(1));
        Assert.AreEqual(45, map.Camera.Bearing, 0.5);
    }

    [TestMethod]
    public void ScrollingZoomsAboutThePointerAndDownZoomsOut()
    {
        using UITest ui = Mount(new MapCamera(new LngLat(10, 20), 4), out MapNode map);
        ui.Scroll(map, 0, -120);
        Assert.IsTrue(map.Camera.Zoom > 4);
        Assert.AreEqual(10, map.Camera.Center.Longitude, 1e-6, "About the pointer, which is over the centre.");
        double up = map.Camera.Zoom;
        ui.Scroll(map, 0, 240);
        Assert.IsTrue(map.Camera.Zoom < up);
    }

    [TestMethod]
    public void TheKeyboardPansZoomsAndTurns()
    {
        using UITest ui = Mount(new MapCamera(new LngLat(10, 20), 4), out MapNode map);
        ui.Focus(map);
        ui.Press(Key.ArrowRight);
        ui.AdvanceTime(TimeSpan.FromSeconds(1));
        Assert.IsTrue(map.Camera.Center.Longitude > 10, "Right pans east.");
        Assert.AreEqual(20, map.Camera.Center.Latitude, 0.01);
        ui.Press(Key.ArrowUp);
        ui.AdvanceTime(TimeSpan.FromSeconds(1));
        Assert.IsTrue(map.Camera.Center.Latitude > 20, "Up pans north.");
        ui.Press(Key.FromCodePoint('+'));
        ui.AdvanceTime(TimeSpan.FromSeconds(1));
        Assert.AreEqual(5, map.Camera.Zoom, 1e-6);
        ui.Press(Key.ArrowRight, KeyModifiers.Shift);
        ui.AdvanceTime(TimeSpan.FromSeconds(1));
        Assert.AreEqual(15, map.Camera.Bearing, 1e-6, "Shift with right turns by 15 degrees.");
        ui.Press(Key.FromCodePoint('-'));
        ui.AdvanceTime(TimeSpan.FromSeconds(1));
        Assert.AreEqual(4, map.Camera.Zoom, 1e-6);
    }

    [TestMethod]
    public void AUserMoveIsAnnouncedPolitelyOnceItSettlesAndACodeMoveIsNot()
    {
        using UITest ui = Mount(new MapCamera(new LngLat(10, 20), 4), out MapNode map);
        map.Camera = new MapCamera(new LngLat(11, 21), 5);
        ui.AdvanceTime(TimeSpan.FromSeconds(2));
        Assert.AreEqual(0, ui.Announcements.Count);
        ui.Scroll(map, 0, -120);
        Assert.AreEqual(0, ui.Announcements.Count, "Not before the camera has settled.");
        ui.AdvanceTime(TimeSpan.FromSeconds(2));
        Assert.AreEqual(1, ui.Announcements.Count);
        Assert.AreEqual(new Announcement(MapStrings.Current.FormatCamera(map.Camera), LiveRegion.Polite), ui.Announcements[0]);
    }

    // ---- Frames ----

    [TestMethod]
    public void PanningFramesOverLoadedTilesAllocateNothing()
    {
        using UITest ui = Mount(new MapCamera(new LngLat(10, 20), 4), out MapNode map);
        ui.AdvanceTime(TimeSpan.FromSeconds(2));
        MapCamera start = map.Camera;
        Allocations.AssertNone(20, i =>
        {
            map.Camera = new MapCamera(new LngLat(start.Center.Longitude + (i * 0.01), start.Center.Latitude), start.Zoom);
            ui.RunUntilIdle();
        }, "pan frames");
    }
}
