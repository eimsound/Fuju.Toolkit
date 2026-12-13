using Fuju.Lottie.Animation;
using static Fuju.Lottie.Tests.Fixtures;

namespace Fuju.Lottie.Tests;

[TestClass]
public sealed class KeyframeTests
{
    /// <summary>A layer's position property read from keyframes given as JSON.</summary>
    private static AnimatedProperty Position(string keyframes) =>
        Parse(AnimationJson(ShapeLayer("", """{"p":{"a":1,"k":[""" + keyframes + "]}}"))).Layers[0].Transform.Position!;

    private static AnimatedProperty Rotation(string keyframes) =>
        Parse(AnimationJson(ShapeLayer("", """{"r":{"a":1,"k":[""" + keyframes + "]}}"))).Layers[0].Transform.Rotation!;

    /// <summary>A cubic-bezier easing found by bisection on the curve's x, independently of the player's solver.</summary>
    private static double Reference(double x1, double y1, double x2, double y2, double x)
    {
        static double Bezier(double a, double b, double t) => (3 * a * t * (1 - t) * (1 - t)) + (3 * b * t * t * (1 - t)) + (t * t * t);
        double lo = 0, hi = 1;
        for (int i = 0; i < 200; i++)
        {
            double mid = (lo + hi) / 2;
            if (Bezier(x1, x2, mid) < x)
                lo = mid;
            else
                hi = mid;
        }

        return Bezier(y1, y2, (lo + hi) / 2);
    }

    [TestMethod]
    public void CubicEasingMatchesTheCurve()
    {
        foreach ((double x1, double y1, double x2, double y2) in new[] { (0.42, 0.0, 0.58, 1.0), (0.167, 0.167, 0.833, 0.833), (0.9, 0.0, 0.1, 1.0), (0.0, 1.5, 1.0, -0.5) })
        {
            for (double x = 0; x <= 1; x += 0.05)
                Assert.AreEqual(Reference(x1, y1, x2, y2, x), CubicEasing.Evaluate(x1, y1, x2, y2, x), 1e-5, $"({x1}, {y1}, {x2}, {y2}) at {x}");
        }

        Assert.AreEqual(0.0, CubicEasing.Evaluate(0.42, 0, 0.58, 1, 0));
        Assert.AreEqual(1.0, CubicEasing.Evaluate(0.42, 0, 0.58, 1, 1));
    }

    [TestMethod]
    public void LinearAndEasedKeyframes()
    {
        AnimatedProperty linear = Rotation("""{"t":0,"s":[0],"o":{"x":[0],"y":[0]},"i":{"x":[1],"y":[1]}},{"t":10,"s":[100]}""");
        Assert.AreEqual(0f, linear.EvaluateScalar(-5), "Before the first keyframe, its value.");
        Assert.AreEqual(25f, linear.EvaluateScalar(2.5), 1e-4f);
        Assert.AreEqual(100f, linear.EvaluateScalar(10));
        Assert.AreEqual(100f, linear.EvaluateScalar(50), "After the last, its value.");

        AnimatedProperty eased = Rotation("""{"t":0,"s":[0],"o":{"x":[0.42],"y":[0]},"i":{"x":[0.58],"y":[1]}},{"t":10,"s":[100]}""");
        for (int frame = 0; frame <= 10; frame++)
            Assert.AreEqual((float)(100 * Reference(0.42, 0, 0.58, 1, frame / 10.0)), eased.EvaluateScalar(frame), 1e-3f);
    }

    [TestMethod]
    public void EachDimensionHasItsOwnEasing()
    {
        // Position without spatial tangents, x linear and y eased in.
        AnimatedProperty position = Position("""{"t":0,"s":[0,0],"o":{"x":[0,0.9],"y":[0,0]},"i":{"x":[1,1],"y":[1,1]}},{"t":10,"s":[100,100]}""");
        Vector2 at = position.EvaluateVector(4);
        Assert.AreEqual(40f, at.X, 1e-3f);
        Assert.AreEqual((float)(100 * Reference(0.9, 0, 1, 1, 0.4)), at.Y, 1e-3f);
        Assert.IsTrue(at.Y < 20, "Eased in: slower at first.");
    }

    [TestMethod]
    public void HoldKeyframesKeepTheirValueUntilTheNext()
    {
        AnimatedProperty hold = Rotation("""{"t":0,"s":[10],"h":1},{"t":10,"s":[20],"h":1},{"t":20,"s":[30]}""");
        Assert.AreEqual(10f, hold.EvaluateScalar(0));
        Assert.AreEqual(10f, hold.EvaluateScalar(9.99));
        Assert.AreEqual(20f, hold.EvaluateScalar(10));
        Assert.AreEqual(20f, hold.EvaluateScalar(19.5));
        Assert.AreEqual(30f, hold.EvaluateScalar(20));
    }

    [TestMethod]
    public void SpatialKeyframesTravelTheCurveAtTheEasedSpeed()
    {
        // From (0, 0) to (100, 0) through the controls (0, 50) and (100, 50), linear in time: equal arc lengths in equal times.
        AnimatedProperty position = Position("""{"t":0,"s":[0,0],"o":{"x":0,"y":0},"i":{"x":1,"y":1},"to":[0,50],"ti":[0,50]},{"t":10,"s":[100,0]}""");
        AreNear(new Vector2(50, 37.5f), position.EvaluateVector(5), 1e-2f, "The middle of a symmetric curve.");

        var curve = new Geometry.Cubic(new Vector2(0, 0), new Vector2(0, 50), new Vector2(100, 50), new Vector2(100, 0));
        const int Samples = 20000;
        var lengths = new double[Samples + 1];
        for (int i = 1; i <= Samples; i++)
            lengths[i] = lengths[i - 1] + Vector2.Distance(curve.Point((i - 1) / (float)Samples), curve.Point(i / (float)Samples));
        foreach (double fraction in new[] { 0.1, 0.25, 0.7 })
        {
            int at = Array.FindIndex(lengths, l => l >= fraction * lengths[^1]);
            AreNear(curve.Point(at / (float)Samples), position.EvaluateVector(fraction * 10), 0.3f, $"At {fraction} of the time, {fraction} of the length.");
        }
    }

    [TestMethod]
    public void AShapeAnimatesBetweenPathsOfDifferentVertexCounts()
    {
        string shapes = """
            {"ty":"sh","ks":{"a":1,"k":[
              {"t":0,"s":[{"c":true,"v":[[0,0],[10,0],[10,10]],"i":[[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0]]}],"o":{"x":0,"y":0},"i":{"x":1,"y":1}},
              {"t":10,"s":[{"c":true,"v":[[0,0],[20,0],[20,20],[0,20]],"i":[[0,0],[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0],[0,0]]}]}]}},
            {"ty":"fl","c":{"a":0,"k":[1,1,1,1]},"o":{"a":0,"k":100}}
            """;
        DisplayList list = Evaluate(AnimationJson(ShapeLayer(shapes)), 5);
        DisplayCommand fill = Commands(list, DisplayOp.FillPath)[0];
        Vector2[] vertices = Vertices(list, fill.Path);
        Assert.AreEqual(5, vertices.Length, "Four vertices, the shorter path padded with its last, and back to the first.");
        AreNear(new Vector2(15, 0), vertices[1]);
        AreNear(new Vector2(15, 15), vertices[2]);
        AreNear(new Vector2(5, 15), vertices[3]);
    }
}
