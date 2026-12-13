using Fuju.Lottie.Geometry;
using static Fuju.Lottie.Tests.Fixtures;

namespace Fuju.Lottie.Tests;

/// <summary>
/// The shapes and modifiers vertex for vertex. The expected values are worked out by hand from the format's rendering
/// instructions and lottie-web's code, which these follow (each test says which).
/// </summary>
[TestClass]
public sealed class GeometryTests
{
    private const float E = ShapeGeometry.EllipseTangent;

    private static Vector2[] Points(PathBuffer path, int contour) => [.. VerticesOf(path, contour).Select(v => v.Point)];

    private static void AreNear(Vector2[] expected, Vector2[] actual, float tolerance = Tolerance)
    {
        Assert.AreEqual(expected.Length, actual.Length, $"Expected {string.Join(", ", expected)}, got {string.Join(", ", actual)}.");
        for (int i = 0; i < expected.Length; i++)
            Fixtures.AreNear(expected[i], actual[i], tolerance, $"Vertex {i}.");
    }

    // ---- Shapes ----

    [TestMethod]
    public void ARectangleStartsAtItsTopRightCornerAndGoesClockwise()
    {
        var path = new PathBuffer();
        ShapeGeometry.Rectangle(path, new Vector2(50, 50), new Vector2(40, 20), 0, false);
        ShapeGeometry.Rectangle(path, new Vector2(50, 50), new Vector2(40, 20), 0, true);
        AreNear([new(70, 40), new(70, 60), new(30, 60), new(30, 40)], Points(path, 0));
        AreNear([new(70, 40), new(30, 40), new(30, 60), new(70, 60)], Points(path, 1), Tolerance);
        Assert.IsTrue(path.Contour(0).Closed);
    }

    [TestMethod]
    public void ARoundedRectangleHasEightVerticesWithQuarterEllipseTangents()
    {
        var path = new PathBuffer();
        ShapeGeometry.Rectangle(path, new Vector2(50, 50), new Vector2(40, 20), 5, false);
        Vertex[] v = VerticesOf(path, 0);
        Assert.AreEqual(8, v.Length);
        Fixtures.AreNear(new Vector2(70, 45), v[0].Point);
        Fixtures.AreNear(new Vector2(70, 45 - (5 * E)), v[0].In);
        Fixtures.AreNear(new Vector2(70, 55), v[1].Point);
        Fixtures.AreNear(new Vector2(70, 55 + (5 * E)), v[1].Out);
        Fixtures.AreNear(new Vector2(65, 40), v[7].Point);

        var capped = new PathBuffer();
        ShapeGeometry.Rectangle(capped, Vector2.Zero, new Vector2(40, 20), 50, false);
        Fixtures.AreNear(new Vector2(20, 0), capped.Vertex(0).Point, Tolerance, "The roundness is at most half the shorter side.");
    }

    [TestMethod]
    public void AnEllipseStartsAtItsTop()
    {
        var path = new PathBuffer();
        ShapeGeometry.Ellipse(path, Vector2.Zero, new Vector2(20, 10), false);
        Vertex[] v = VerticesOf(path, 0);
        AreNear([new(0, -5), new(10, 0), new(0, 5), new(-10, 0)], [.. v.Select(x => x.Point)]);
        Fixtures.AreNear(new Vector2(-10 * E, -5), v[0].In);
        Fixtures.AreNear(new Vector2(10 * E, -5), v[0].Out);
        Fixtures.AreNear(new Vector2(10, 5 * E), v[1].Out);
    }

    [TestMethod]
    public void PolygonsAndStarsStartStraightUpAndTurnClockwise()
    {
        var path = new PathBuffer();
        ShapeGeometry.Polystar(path, false, Vector2.Zero, 4, 0, 10, 0, 0, 0, false);
        ShapeGeometry.Polystar(path, false, Vector2.Zero, 4.9f, 45, 10, 0, 0, 0, false);
        ShapeGeometry.Polystar(path, false, Vector2.Zero, 4, 0, 10, 0, 0, 0, true);
        ShapeGeometry.Polystar(path, true, Vector2.Zero, 5, 0, 10, 0, 5, 0, false);
        AreNear([new(0, -10), new(10, 0), new(0, 10), new(-10, 0)], Points(path, 0));
        float d = 10 / MathF.Sqrt(2);
        AreNear([new(d, -d), new(d, d), new(-d, d), new(-d, -d)], Points(path, 1)); // The point count is floored.
        AreNear([new(0, -10), new(-10, 0), new(0, 10), new(10, 0)], Points(path, 2));
        Vector2[] star = Points(path, 3);
        Assert.AreEqual(10, star.Length);
        float a = -54 * MathF.PI / 180;
        Fixtures.AreNear(new Vector2(5 * MathF.Cos(a), 5 * MathF.Sin(a)), star[1]);
        Fixtures.AreNear(new Vector2(10 * MathF.Cos(a + (36 * MathF.PI / 180)), 10 * MathF.Sin(a + (36 * MathF.PI / 180))), star[2]);
    }

    [TestMethod]
    public void RoundedPolygonTangentsFollowTheCircumference()
    {
        // lottie-web: a polygon's roundness gives tangents of 2πr / (4 × points) × roundness, perpendicular to the radius.
        var path = new PathBuffer();
        ShapeGeometry.Polystar(path, false, Vector2.Zero, 4, 0, 10, 100, 0, 0, false);
        Vertex top = path.Vertex(0);
        float tangent = 2 * MathF.PI * 10 / 16;
        Fixtures.AreNear(new Vector2(-tangent, -10), top.In);
        Fixtures.AreNear(new Vector2(tangent, -10), top.Out);
    }

    // ---- Trim paths (lottie-web's TrimModifier) ----

    private static string Stroke => """{"ty":"st","c":{"a":0,"k":[0,0,0,1]},"o":{"a":0,"k":100},"w":{"a":0,"k":1}}""";

    private static string Line(float y) => """{"ty":"sh","ks":{"a":0,"k":{"c":false,"v":[[0,""" + N(y) + "],[100," + N(y) + """]],"i":[[0,0],[0,0]],"o":[[0,0],[0,0]]}}}""";

    private static string TrimShape(float s, float e, float o = 0, int mode = 1) =>
        """{"ty":"tm","s":{"a":0,"k":""" + N(s) + """},"e":{"a":0,"k":""" + N(e) + """},"o":{"a":0,"k":""" + N(o) + """},"m":""" + mode + "}";

    private static List<Vector2[]> Stroked(string shapes)
    {
        DisplayList list = Evaluate(AnimationJson(ShapeLayer(shapes)), 0);
        List<DisplayCommand> strokes = Commands(list, DisplayOp.StrokePath);
        if (strokes.Count == 0)
            return [];
        List<Vector2[]> result = [];
        for (int c = 0; c < list.Paths[strokes[0].Path].ContourCount; c++)
            result.Add(Vertices(list, strokes[0].Path, c));
        return result;
    }

    [TestMethod]
    public void TrimKeepsTheRangeBetweenStartAndEnd()
    {
        AreNear([new(25, 0), new(75, 0)], Stroked($"{Line(0)},{TrimShape(25, 75)},{Stroke}")[0]);
        AreNear([new(25, 0), new(75, 0)], Stroked($"{Line(0)},{TrimShape(75, 25)},{Stroke}")[0], Tolerance);
        AreNear([new(25, 0), new(75, 0)], Stroked($"{Line(0)},{TrimShape(0, 50, 90)},{Stroke}")[0], Tolerance);
        AreNear([new(0, 0), new(100, 0)], Stroked($"{Line(0)},{TrimShape(0, 100)},{Stroke}")[0]);
        Assert.AreEqual(0, Stroked($"{Line(0)},{TrimShape(40, 40)},{Stroke}").Count, "An empty range draws nothing.");
    }

    [TestMethod]
    public void TrimAcrossTheStartOfAClosedShapeIsOnePiece()
    {
        // Perimeter 400 from (0, 0) clockwise; offset 270° keeps 75% to 125%: from (0, 100) round the corner at (0, 0) to (100, 0).
        List<Vector2[]> pieces = Stroked($"{Polygon(0, 0, 100, 0, 100, 100, 0, 100)},{TrimShape(0, 50, 270)},{Stroke}");
        Assert.AreEqual(1, pieces.Count);
        AreNear([new(0, 100), new(0, 0), new(100, 0)], pieces[0]);
    }

    [TestMethod]
    public void TrimSimultaneouslyTrimsEachShapeAndIndividuallyTrimsThemInSequence()
    {
        List<Vector2[]> together = Stroked($"{Line(0)},{Line(10)},{TrimShape(25, 75)},{Stroke}");
        Assert.AreEqual(2, together.Count);
        AreNear([new(25, 0), new(75, 0)], together[0]);
        AreNear([new(25, 10), new(75, 10)], together[1]);

        // Individually: one path of length 200, of which 50 to 150 is kept: the second half of the first, the first of the second.
        List<Vector2[]> sequence = Stroked($"{Line(0)},{Line(10)},{TrimShape(25, 75, 0, 2)},{Stroke}");
        Assert.AreEqual(2, sequence.Count);
        AreNear([new(50, 0), new(100, 0)], sequence[0]);
        AreNear([new(0, 10), new(50, 10)], sequence[1]);
    }

    [TestMethod]
    public void TrimRangeNormalisesAsLottieWeb()
    {
        Assert.AreEqual((0.25, 0.75), Trim.Range(25, 75, 0));
        Assert.AreEqual((0.25, 0.75), Trim.Range(75, 25, 0));
        Assert.AreEqual((0.75, 1.25), Trim.Range(0, 50, -90));
        Assert.AreEqual((0.0, 1.0), Trim.Range(-10, 150, 0));
        Assert.IsTrue(Trim.IsWhole(0, 1));
    }

    // ---- The modifiers of each contour ----

    [TestMethod]
    public void RoundCornersReplacesEachCornerWithTwoVerticesAndKeepsSmoothOnes()
    {
        // lottie-web's RoundCornersModifier: a corner of a 100-wide square, radius 10, becomes points 10 along each side
        // with tangents 0.5519 of the way back to the corner.
        PathBuffer path = Buffer(true, 0, 0, 100, 0, 100, 100, 0, 100);
        PathModifiers.RoundCorners(path, 0, 10);
        Vertex[] v = VerticesOf(path, 1);
        Assert.AreEqual(8, v.Length);
        Fixtures.AreNear(new Vector2(0, 10), v[0].Point);
        Fixtures.AreNear(new Vector2(0, 10 - (10 * ShapeGeometry.RoundCorner)), v[0].Out);
        Fixtures.AreNear(new Vector2(10, 0), v[1].Point);
        Fixtures.AreNear(new Vector2(10 - (10 * ShapeGeometry.RoundCorner), 0), v[1].In);
        Fixtures.AreNear(new Vector2(90, 0), v[2].Point);

        PathBuffer large = Buffer(true, 0, 0, 10, 0, 10, 10);
        PathModifiers.RoundCorners(large, 0, 100);
        Fixtures.AreNear(new Vector2(5, 0), large.Vertex(large.Contour(1).Start + 1).Point, Tolerance, "At most half a side.");

        var ellipse = new PathBuffer();
        ShapeGeometry.Ellipse(ellipse, Vector2.Zero, new Vector2(10, 10), false);
        PathModifiers.RoundCorners(ellipse, 0, 5);
        Assert.AreEqual(4, ellipse.Contour(1).Count, "Smooth vertices are not corners.");

        PathBuffer open = Buffer(false, 0, 0, 50, 0, 50, 50);
        PathModifiers.RoundCorners(open, 0, 10);
        Vertex[] o = VerticesOf(open, 1);
        Assert.AreEqual(4, o.Length, "The ends of an open contour stay.");
        Fixtures.AreNear(new Vector2(0, 0), o[0].Point);
        Fixtures.AreNear(new Vector2(40, 0), o[1].Point);
    }

    [TestMethod]
    public void PuckerAndBloatMoveVerticesAndTangentsAboutTheCentre()
    {
        // lottie-web's PuckerAndBloatModifier: vertices move amount% towards the mean of the vertices, tangents the other way.
        PathBuffer path = Buffer(true, 0, 0, 100, 0, 100, 100, 0, 100);
        PathModifiers.PuckerBloat(path, 0, 50);
        Vertex v = path.Vertex(path.Contour(1).Start);
        Fixtures.AreNear(new Vector2(25, 25), v.Point);
        Fixtures.AreNear(new Vector2(-25, -25), v.In);
        PathModifiers.PuckerBloat(path, 0, -50);
        Fixtures.AreNear(new Vector2(-25, -25), path.Vertex(path.Contour(2).Start).Point);
    }

    [TestMethod]
    public void TwistTurnsMostAtTheCentreAndNotAtTheEdge()
    {
        // Our own definition (no renderer publishes After Effects' Twist): the angle times 1 − distance / reach.
        PathBuffer path = Buffer(false, 0, 0, 10, 0, 20, 0);
        PathModifiers.Twist(path, 0, 1, 90, Vector2.Zero);
        Vector2[] p = Points(path, 1);
        Fixtures.AreNear(Vector2.Zero, p[0]);
        float half = 10 / MathF.Sqrt(2);
        Fixtures.AreNear(new Vector2(half, half), p[1], Tolerance, "Halfway out, half the angle, clockwise on screen.");
        Fixtures.AreNear(new Vector2(20, 0), p[2]);
    }

    [TestMethod]
    public void ZigZagPutsRidgesAlongEachSideAndAtEachCorner()
    {
        // lottie-web's ZigZagModifier on a clockwise square, one ridge a side, amplitude 10, corners: the ridges stand out
        // from the sides and the corners go in, along the bisector.
        PathBuffer path = Buffer(true, 0, 0, 100, 0, 100, 100, 0, 100);
        PathModifiers.ZigZag(path, 0, 10, 1, false);
        Vector2[] p = Points(path, 1);
        Assert.AreEqual(9, p.Length, "Four corners, four ridges, and the first corner again.");
        float d = 10 / MathF.Sqrt(2);
        Fixtures.AreNear(new Vector2(d, d), p[0]);
        Fixtures.AreNear(new Vector2(50, -10), p[1]);
        Fixtures.AreNear(new Vector2(100 - d, d), p[2]);
        Fixtures.AreNear(new Vector2(110, 50), p[3]);
        Fixtures.AreNear(p[0], p[8]);
        Vertex corner = path.Vertex(path.Contour(1).Start);
        Assert.AreEqual(corner.Point, corner.Out, "Corners have no tangents.");

        PathModifiers.ZigZag(path, 0, 10, 1, true);
        Vertex smooth = path.Vertex(path.Contour(2).Start + 1);
        Fixtures.AreNear(25, Vector2.Distance(smooth.Point, smooth.Out), Tolerance, "Smooth: tangents of a quarter of the side.");
    }

    [TestMethod]
    public void OffsetPathGrowsAndShrinksAClockwiseRectangle()
    {
        var path = new PathBuffer();
        ShapeGeometry.Rectangle(path, new Vector2(50, 50), new Vector2(100, 100), 0, false);
        var offset = new OffsetPath();
        offset.Apply(path, 0, 10, LineJoin.Miter, 4);
        (Vector2 min, Vector2 max) = Bounds(path, 1, 1);
        Fixtures.AreNear(new Vector2(-10, -10), min);
        Fixtures.AreNear(new Vector2(110, 110), max);
        Fixtures.AreNear(14400, MathF.Abs(Area(path, 1, 1)), 0.5f);

        offset.Apply(path, 0, -10, LineJoin.Miter, 4);
        (min, max) = Bounds(path, 2, 1);
        Fixtures.AreNear(new Vector2(10, 10), min);
        Fixtures.AreNear(new Vector2(90, 90), max);

        // A bevel cuts the corners: the square grown by 10 less four triangles of legs 10.
        offset.Apply(path, 0, 10, LineJoin.Bevel, 4);
        Fixtures.AreNear(14400 - 200, MathF.Abs(Area(path, 3, 1)), 0.5f);

        // A miter reaching further than the limit (a ratio of the amount, as After Effects') from the end it joins is cut to a bevel.
        offset.Apply(path, 0, 10, LineJoin.Miter, 0.9f);
        Fixtures.AreNear(14400 - 200, MathF.Abs(Area(path, 4, 1)), 0.5f);
    }

    [TestMethod]
    public void OffsetPathRoundsJoinsWithArcs()
    {
        var path = new PathBuffer();
        ShapeGeometry.Rectangle(path, new Vector2(50, 50), new Vector2(100, 100), 0, false);
        new OffsetPath().Apply(path, 0, 10, LineJoin.Round, 4);
        Contour c = path.Contour(1);
        Vector2 corner = new(100, 0);
        for (int i = 0; i < c.SegmentCount; i++)
        {
            Cubic segment = path.Segment(c, i);
            for (float t = 0; t <= 1; t += 0.25f)
            {
                Vector2 p = segment.Point(t);
                if (p.X > 100 && p.Y < 0)
                    Fixtures.AreNear(10, Vector2.Distance(p, corner), 0.05f, "The corner is a quarter circle about the old corner.");
            }
        }
    }

    // ---- Merge paths ----

    private static float Merged(MergeMode mode)
    {
        PathBuffer a = Buffer(true, 0, 0, 100, 0, 100, 100, 0, 100);
        PathBuffer b = Buffer(true, 50, 50, 150, 50, 150, 150, 50, 150);
        var boolean = new PolygonBoolean();
        var output = new PathBuffer();
        boolean.Begin(0.1f);
        boolean.BeginOperand();
        boolean.AddContour(a, 0, Matrix3x2.Identity);
        boolean.BeginOperand();
        boolean.AddContour(b, 0, Matrix3x2.Identity);
        boolean.Compute(mode, output);
        return Area(output, 0, output.ContourCount);
    }

    [TestMethod]
    public void MergePathsCombinesShapesByEveryMode()
    {
        Fixtures.AreNear(17500, MathF.Abs(Merged(MergeMode.Add)), 0.5f);
        Fixtures.AreNear(7500, MathF.Abs(Merged(MergeMode.Subtract)), 0.5f);
        Fixtures.AreNear(2500, MathF.Abs(Merged(MergeMode.Intersect)), 0.5f);
        Fixtures.AreNear(15000, MathF.Abs(Merged(MergeMode.Exclude)), 0.5f);
    }

    [TestMethod]
    public void MergePathsFlattensCurvesWithinTheTolerance()
    {
        var circle = new PathBuffer();
        ShapeGeometry.Ellipse(circle, Vector2.Zero, new Vector2(100, 100), false);
        var boolean = new PolygonBoolean();
        var output = new PathBuffer();
        boolean.Begin(0.05f);
        boolean.BeginOperand();
        boolean.AddContour(circle, 0, Matrix3x2.Identity);
        boolean.Compute(MergeMode.Add, output);
        Assert.AreEqual(1, output.ContourCount);
        foreach (Vertex v in VerticesOf(output, 0))
            Fixtures.AreNear(50, v.Point.Length(), 0.1f);
        Fixtures.AreNear(MathF.PI * 2500, MathF.Abs(Area(output, 0, 1)), 25f);
    }

    [TestMethod]
    public void MergePathsOfAShapeWithAHoleKeepsTheHole()
    {
        // A ring: an outer square and an inner one the other way round, in one operand, minus nothing.
        PathBuffer ring = Buffer(true, 0, 0, 100, 0, 100, 100, 0, 100);
        ring.BeginContour();
        foreach (Vector2 p in new Vector2[] { new(25, 25), new(25, 75), new(75, 75), new(75, 25) })
            ring.Add(p);
        ring.EndContour(true);
        var boolean = new PolygonBoolean();
        var output = new PathBuffer();
        boolean.Begin(0.1f);
        boolean.BeginOperand();
        boolean.AddContour(ring, 0, Matrix3x2.Identity);
        boolean.AddContour(ring, 1, Matrix3x2.Identity);
        boolean.Compute(MergeMode.Add, output);
        Assert.AreEqual(2, output.ContourCount);
        Fixtures.AreNear(7500, MathF.Abs(Area(output, 0, 2)), 0.5f);
    }
}
