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
        MapNode map = MapsUI.Map(TestWorld.Style(), TestWorld.Loader());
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
    public void PinchingZoomsAndRotatesAboutTheCenter()
    {
        using UITest ui = Mount(new MapCamera(new LngLat(10, 20), 4), out MapNode map);
        ui.Pinch(map, 2, rotation: MathF.PI / 6);
        Assert.AreEqual(5, map.Camera.Zoom, 0.05, "Twice as far apart is one level in.");
        Assert.AreEqual(-30, map.Camera.Bearing, 0.5, "A clockwise turn of the ground reduces the bearing.");
        Assert.AreEqual(10, map.Camera.Center.Longitude, 0.01);
        Assert.AreEqual(20, map.Camera.Center.Latitude, 0.01);

        ui.Pinch(map, 1.5f, rotation: -MathF.PI / 4);
        Assert.AreEqual(15, map.Camera.Bearing, 0.5, "A counterclockwise turn adds to the previous bearing.");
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
        TimeSpan step = TimeSpan.FromMilliseconds(350); // A 300 ms keyboard ease plus its first and last ticks.
        ui.Press(Key.ArrowRight);
        ui.AdvanceTime(step);
        Assert.IsTrue(map.Camera.Center.Longitude > 10, "Right pans east.");
        Assert.AreEqual(20, map.Camera.Center.Latitude, 0.01);
        ui.Press(Key.ArrowUp);
        ui.AdvanceTime(step);
        Assert.IsTrue(map.Camera.Center.Latitude > 20, "Up pans north.");
        ui.Press(Key.FromCodePoint('+'));
        ui.AdvanceTime(step);
        Assert.AreEqual(5, map.Camera.Zoom, 1e-6);
        ui.Press(Key.ArrowRight, KeyModifiers.Shift);
        ui.AdvanceTime(step);
        Assert.AreEqual(15, map.Camera.Bearing, 1e-6, "Shift with right turns by 15 degrees.");
        ui.Press(Key.FromCodePoint('-'));
        ui.AdvanceTime(step);
        Assert.AreEqual(4, map.Camera.Zoom, 1e-6);
    }

    [TestMethod]
    public void AUserMoveIsAnnouncedPolitelyOnceItSettlesAndACodeMoveIsNot()
    {
        using UITest ui = Mount(new MapCamera(new LngLat(10, 20), 4), out MapNode map);
        map.Camera = new MapCamera(new LngLat(11, 21), 5);
        ui.RunAnimations();
        Assert.AreEqual(0, ui.Announcements.Count);
        ui.Scroll(map, 0, -120);
        Assert.AreEqual(0, ui.Announcements.Count, "Not before the camera has settled.");
        ui.RunAnimations();
        Assert.AreEqual(1, ui.Announcements.Count);
        Assert.AreEqual(new Announcement(MapStrings.Current.FormatCamera(map.Camera), LiveRegion.Polite), ui.Announcements[0]);
    }

    // ---- Frames ----

    [TestMethod]
    public void PanningFramesOverLoadedTilesAllocateNothing()
    {
        using UITest ui = Mount(new MapCamera(new LngLat(10, 20), 4), out MapNode map);
        ui.RunAnimations();
        MapCamera start = map.Camera;
        Allocations.AssertNone(20, i =>
        {
            map.Camera = new MapCamera(new LngLat(start.Center.Longitude + (i * 0.01), start.Center.Latitude), start.Zoom);
            ui.RunUntilIdle();
        }, "pan frames");
    }

    [TestMethod]
    public void WhatTheMapSaysFollowsTheLanguageAndTheRegion()
    {
        var locale = new Signal<UiLocale>(new UiLocale("en-US"));
        MapNode map = null!;
        using UITest ui = UITest.Mount(() => Fuju.UI.Column(
            map = MapsUI.Map(TestWorld.Style(), TestWorld.Loader()).AccessibleName("Test map")
                .Markers(MapsUI.Marker(new LngLat(0, 0), Fuju.UI.Text("A")))).Provide(UiLocale.Key, locale));
        map.Camera = new MapCamera(new LngLat(0, 0), 4);
        ui.RunAnimations();
        ui.FindAccessible(SemanticRole.Group, "Map marker");

        locale.Value = new UiLocale("de", "de-DE");
        ui.RunUntilIdle();
        ui.FindAccessible(SemanticRole.Group, "Kartenmarkierung");
        Assert.IsTrue(ui.PerformAccessibilityAction(ui.FindAccessible(SemanticRole.Region, "Test map"), "Vergrößern"));
        ui.RunAnimations();
        Assert.AreEqual(5, map.Camera.Zoom, 1e-6);
        Assert.AreEqual("Zoom 5,5, 1,25° S, 2,5° O", MapStrings.At(map).FormatCamera(new MapCamera(new LngLat(2.5, -1.25), 5.5), UiLocale.At(map)));
    }
}
