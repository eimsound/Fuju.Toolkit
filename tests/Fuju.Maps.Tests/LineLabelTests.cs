using Fuju.Graphics;
using Fuju.Testing;
using Fuju.Typography;

namespace Fuju.Maps.Tests;

/// <summary>Labels along lines: laid glyph by glyph along a bend, the right way up, and boxed letter by letter.</summary>
[TestClass]
public sealed class LineLabelTests
{
    /// <summary>Every glyph is 0.6 em wide, so labels are laid the same on every machine; its outline is a square on the baseline.</summary>
    private sealed class FixedShaper : ISymbolShaper
    {
        public float ShapeLine(ReadOnlySpan<char> text, string[] fonts, float size, List<ShapedGlyph> output)
        {
            for (int i = 0; i < text.Length; i++)
                output.Add(new ShapedGlyph { Glyph = text[i], X = i * 0.6f * size, Cluster = i });
            return text.Length * 0.6f * size;
        }

        public (float Ascent, float Descent) Metrics(string[] fonts, float size) => (0.8f * size, 0.2f * size);
    }

    // At zoom 0 the world is one tile of 512 px: 8 units of these tiles (extent 4096) to a pixel.
    private static byte[] Roads(params (int X, int Y)[] points)
    {
        List<uint> geometry = [Proto.Command(1, 1), Proto.ZigZag(points[0].X), Proto.ZigZag(points[0].Y), Proto.Command(2, points.Length - 1)];
        for (int i = 1; i < points.Length; i++)
        {
            geometry.Add(Proto.ZigZag(points[i].X - points[i - 1].X));
            geometry.Add(Proto.ZigZag(points[i].Y - points[i - 1].Y));
        }

        return Proto.Layer("roads", 2, [.. geometry]);
    }

    /// <summary>Half a circle about the world's middle, 100 px in radius, from its left over its top to its right.</summary>
    private static (int X, int Y)[] Arch(bool reversed = false)
    {
        (int, int)[] points = new (int, int)[61];
        for (int i = 0; i < points.Length; i++)
        {
            double angle = Math.PI + (i * Math.PI / 60);
            points[i] = ((int)Math.Round(2048 + (800 * Math.Cos(angle))), (int)Math.Round(2048 + (800 * Math.Sin(angle))));
        }

        if (reversed)
            Array.Reverse(points);
        return points;
    }

    private static MapStyle Style(string layout = "", string paint = "", string more = "") => MapStyle.Parse($$"""
        { "version": 8, "sources": { "w": { "type": "vector", "tiles": ["t://{z}/{x}/{y}"] } },
          "layers": [ {{more}}
            { "id": "names", "type": "symbol", "source": "w", "source-layer": "roads",
              "layout": { "symbol-placement": "line-center", "text-field": "Harbour Way", "text-size": 20 {{layout}} },
              "paint": { "text-color": "#000000" {{paint}} } } ] }
        """);

    private static MapRenderer Show(MapStyle style, byte[] tile, double bearing = 0)
    {
        MapTransform transform = new();
        transform.Resize(512, 512);
        transform.Jump(new MapCamera(new LngLat(0, 0), 0, bearing));
        MapRenderer renderer = new(transform) { DecodesInBackground = false, Shaper = new FixedShaper() };
        renderer.SetStyle(style, TestWorld.Loader(tile));
        renderer.Update();
        renderer.Update();
        return renderer;
    }

    private static LabelState? Road(MapRenderer renderer) =>
        renderer.Placement.Labels.SingleOrDefault(l => l.Placed && l.Instance.Text == "Harbour Way" && l.WorldX is >= 0 and < 1); // Not a copy of the world beside it.

    [TestMethod]
    [DataRow(false, 0.0)]
    [DataRow(true, 0.0)]
    [DataRow(false, 30.0)]
    public void EachGlyphLiesOnTheBendTurnedWithIt(bool reversed, double bearing)
    {
        MapRenderer renderer = Show(Style(""" , "text-max-angle": 90 """), Proto.Tile(Roads(Arch(reversed))), bearing);
        LabelState road = Road(renderer) ?? throw new AssertFailedException("The label is placed.");
        LineLabel along = road.Along!;
        Assert.IsFalse(along.IsStraight);
        Assert.AreEqual(11, along.GlyphCount);
        ShapedLabel label = road.Instance.Label!;
        (double ax, double ay) = renderer.Transform.WorldToScreen(road.WorldX * 512, road.WorldY * 512);
        double before = double.NegativeInfinity;
        for (int i = 0; i < along.GlyphCount; i++)
        {
            // The middle of the glyph's advance on the line the label is centred on.
            AffineTransform t = along.Transforms[i];
            float half = 0.3f * label.Size, up = -label.Lines[0].Baseline;
            double x = (t.M11 * half) + (t.M21 * up) + t.OffsetX + ax - 256, y = (t.M12 * half) + (t.M22 * up) + t.OffsetY + ay - 256;
            Assert.AreEqual(100, Math.Sqrt((x * x) + (y * y)), 0.5, $"Glyph {i} is on the circle.");
            double around = Math.Atan2(y, x) * 180 / Math.PI;
            double turn = Math.Atan2(t.M12, t.M11) * 180 / Math.PI;
            Assert.AreEqual(0, Math.IEEERemainder(turn - around - 90, 360), 3.1, $"Glyph {i} stands on the line, its top away from the middle.");
            Assert.IsGreaterThan(before, x, "The text reads from left to right.");
            before = x;
        }
    }

    [TestMethod]
    public void ALabelThatNeedNotStayUprightFollowsItsLinesDirection()
    {
        LineLabel along = Road(Show(Style(""" , "text-max-angle": 90, "text-keep-upright": false """), Proto.Tile(Roads(Arch(reversed: true)))))!.Along!;
        Assert.IsGreaterThan(along.Transforms[10].OffsetX, along.Transforms[0].OffsetX, "The line runs right to left, and the text with it, upside down.");
        Assert.IsLessThan(0f, along.Transforms[5].M11);
    }

    [TestMethod]
    public void ABendSharperThanTheStylesMaximumTakesNoLabel()
    {
        // Two straight pieces that meet at a corner in the middle, where the label goes.
        static (int, int)[] Corner(double degrees) =>
        [
            (848, 2048), (2048, 2048), (2048 + (int)(1200 * Math.Cos(degrees * Math.PI / 180)), 2048 + (int)(1200 * Math.Sin(degrees * Math.PI / 180))),
        ];

        Assert.IsNotNull(Road(Show(Style(), Proto.Tile(Roads(Corner(40))))), "text-max-angle is 45 degrees by default.");
        Assert.IsNull(Road(Show(Style(), Proto.Tile(Roads(Corner(50))))));
        Assert.IsNull(Road(Show(Style(""" , "text-max-angle": 30 """), Proto.Tile(Roads(Corner(40))))));
    }

    [TestMethod]
    public void AStraightLineTurnsTheLabelAsAWhole()
    {
        LabelState road = Road(Show(Style(), Proto.Tile(Roads((1000, 1000), (3000, 3000)))))!;
        Assert.IsTrue(road.Along!.IsStraight);
        Assert.AreEqual(MathF.PI / 4, road.TextAngle, 1e-3f);
    }

    // Under the arch, inside the upright bounds of the whole label but clear of every letter; and on a letter.
    [TestMethod]
    public void ALabelIsBoxedLetterByLetter()
    {
        const string places = """
            { "id": "dots", "type": "symbol", "source": "w", "source-layer": "dots", "layout": { "text-field": "o", "text-size": 10 } },
            """;
        static byte[] Dot(int x, int y) => Proto.Layer("dots", 1, [Proto.Command(1, 1), Proto.ZigZag(x), Proto.ZigZag(y)]);
        bool ShownAt(int x, int y) => Show(Style(""" , "text-max-angle": 90 """, more: places), Proto.Tile(Roads(Arch()), Dot(x, y)))
            .Placement.Labels.Any(l => l.Placed && l.Instance.Text == "o");

        Assert.IsTrue(ShownAt(2048, 2048 - (8 * 72)), "Between the ends of the label, under its middle.");
        Assert.IsFalse(ShownAt(2048, 2048 - 800), "On the label.");
    }

    [TestMethod]
    [DataRow(0)]
    [DataRow(3)]
    public void TheHaloOfABentLabelIsOneStrokeAlongTheBendAndPanningAllocatesNothing(int blur)
    {
        MapStyle style = Style(""" , "text-max-angle": 90 """, $$""" , "text-halo-color": "#ffffff", "text-halo-width": 2, "text-halo-blur": {{blur}} """);
        MapNode Map()
        {
            MapNode map = MapsUI.Map(style, TestWorld.Loader(Proto.Tile(Roads(Arch()))));
            map.Renderer.DecodesInBackground = false;
            map.Camera = new MapCamera(new LngLat(0, 0), 0);
            return map;
        }

        MapNode map = Map();
        using (UITest ui = UITest.Mount(() => map, new Size(400, 300), new TestOptions { PaintsIntoSink = true }))
        {
            ui.RunAnimations();
            string drawn = ui.Sink.Describe();
            StringAssert.Contains(drawn, "stroke=4");
            Assert.AreEqual(blur > 0, drawn.Contains("blur=1.5", StringComparison.Ordinal), drawn);
        }

        map = Map();
        using UITest shown = UITest.Mount(() => map, new Size(400, 300));
        shown.RunAnimations();
        Allocations.AssertNone(20, i =>
        {
            map.Camera = new MapCamera(new LngLat(i * 0.5, 0), 0);
            shown.RunUntilIdle();
        }, "pan frames with a bent label");
    }
}
