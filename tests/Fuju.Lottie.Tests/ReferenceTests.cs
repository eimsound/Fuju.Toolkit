using Fuju.Lottie.Geometry;
using Fuju.Lottie.Parsing;
using static Fuju.Lottie.Tests.Fixtures;

namespace Fuju.Lottie.Tests;

/// <summary>
/// Behaviour checked against the reference implementations, each expected value worked out from the reference's own
/// formula: lottie-web 5.12.2 (its files and functions named in each test) and lottie-spec.
/// </summary>
[TestClass]
public sealed class ReferenceTests
{
    private static readonly string Square = Rect(0, 0, 10, 10) + "," + Fill(1, 0, 0);

    private static Matrix3x2 LayerMatrix(string json, double frame) =>
        Commands(Evaluate(json, frame), DisplayOp.PushLayer).Select(c => c.Transform).ToList()[1];

    private static string Keyframes(string first, string second, double t0 = 0, double t1 = 10) =>
        "{\"a\":1,\"k\":[{\"t\":" + N((float)t0) + ",\"s\":" + first + ",\"o\":{\"x\":0,\"y\":0},\"i\":{\"x\":1,\"y\":1}},{\"t\":" + N((float)t1) + ",\"s\":" + second + "}]}";

    // ---- Transforms: TransformProperty.processKeys on transformation-matrix.js ----

    [TestMethod]
    [DataRow(10f, 20f, 60f, 40f, 150f, 80f, 30f, 0f, 0f)]
    [DataRow(0f, 0f, 50f, 50f, 100f, 100f, -37f, 60f, 30f)]
    [DataRow(5f, -5f, 20f, 70f, 120f, 50f, 200f, 25f, 110f)]
    [DataRow(0f, 0f, 0f, 0f, 100f, 100f, 0f, 88f, 0f)]
    public void ATransformIsLottieWebsMatrix(float ax, float ay, float px, float py, float sx, float sy, float r, float sk, float sa)
    {
        string ks = "{\"a\":{\"a\":0,\"k\":[" + N(ax) + "," + N(ay) + "]},\"p\":{\"a\":0,\"k\":[" + N(px) + "," + N(py) + "]},\"s\":{\"a\":0,\"k\":["
            + N(sx) + "," + N(sy) + "]},\"r\":{\"a\":0,\"k\":" + N(r) + "},\"sk\":{\"a\":0,\"k\":" + N(sk) + "},\"sa\":{\"a\":0,\"k\":" + N(sa) + "}}";
        Matrix3x2 m = LayerMatrix(AnimationJson(ShapeLayer(Square, ks)), 0);
        LottieWebMatrix reference = LottieWebMatrix.Of(new(ax, ay), new(px, py), new(sx, sy), r, sk, sa);
        foreach (Vector2 p in new Vector2[] { new(0, 0), new(10, 0), new(0, 10), new(-7, 3) })
            AreNear(reference.Apply(p), Vector2.Transform(p, m), 2e-3f, $"{p}");
    }

    [TestMethod]
    public void AutoOrientLooksBackAHundredthOfAFrame()
    {
        // TransformProperty.processKeys: between keyframes, from p(t − 0.01) to p(t); at the first, to p(k0 + 0.01); at the
        // last, from p(kn − 0.05). Right along x from frame 0 to 10, then down y to frame 20.
        string position = "{\"a\":1,\"k\":[{\"t\":0,\"s\":[0,0],\"o\":{\"x\":0,\"y\":0},\"i\":{\"x\":1,\"y\":1}},"
            + "{\"t\":10,\"s\":[100,0],\"o\":{\"x\":0,\"y\":0},\"i\":{\"x\":1,\"y\":1}},{\"t\":20,\"s\":[100,100]}]}";
        string json = AnimationJson(ShapeLayer(Square, "{\"p\":" + position + "}", ",\"ao\":1"));
        AreNear(new Vector2(110, 0), Vector2.Transform(new Vector2(10, 0), LayerMatrix(json, 10)), 1e-2f, "At the corner it still faces the way it came.");
        AreNear(new Vector2(10, 0), Vector2.Transform(new Vector2(10, 0), LayerMatrix(json, 0)), 1e-2f);
        AreNear(new Vector2(100, 60), Vector2.Transform(new Vector2(10, 0), LayerMatrix(json, 15)), 1e-2f, "On the second leg it faces down.");
        AreNear(new Vector2(100, 110), Vector2.Transform(new Vector2(10, 0), LayerMatrix(json, 25)), 1e-2f, "After the last, the way into it.");
    }

    // ---- Time: PropertyFactory.getValueAtCurrentTime, CompElement.prepareFrame ----

    [TestMethod]
    public void APrecompositionsLayersSeeItsStretchedTimeAndItsRemapRunsOnTheOuterTime()
    {
        string inner = ShapeLayer(Square, "{\"p\":" + Keyframes("[0,0]", "[30,0]", 0, 30) + "}");
        string assets = ",\"assets\":[{\"id\":\"inner\",\"layers\":[" + inner + "]}]";

        // renderedFrame = (t − st) / sr: at 14 with st 10 and sr 2, frame 2.
        string stretched = AnimationJson("{\"ty\":0,\"ind\":1,\"refId\":\"inner\",\"w\":100,\"h\":100,\"ip\":0,\"op\":60,\"st\":10,\"sr\":2,\"ks\":{}}", assets);
        AreNear(new Vector2(2, 0), Commands(Evaluate(stretched, 14), DisplayOp.PushLayer)[2].Transform.Translation);

        // tm is the layer's own property: at outer frame 30 it is 0.5 s, or frame 15 at 30 fps, whatever st.
        string remapped = AnimationJson("{\"ty\":0,\"ind\":1,\"refId\":\"inner\",\"w\":100,\"h\":100,\"ip\":0,\"op\":60,\"st\":10,\"ks\":{},\"tm\":"
            + Keyframes("[0]", "[1]", 0, 60) + "}", assets);
        AreNear(new Vector2(15, 0), Commands(Evaluate(remapped, 30), DisplayOp.PushLayer)[2].Transform.Translation);
    }

    // ---- Keyframes: PropertyFactory.interpolateValue ----

    [TestMethod]
    public void AKeyframeRunsToTheNextOnesStartBeforeItsOwnEnd()
    {
        // nextKeyData.s || keyData.e: halfway from 0 to the next start, 100, not to the legacy end, 50.
        string json = AnimationJson(ShapeLayer(Square, "{\"r\":{\"a\":1,\"k\":[{\"t\":0,\"s\":[0],\"e\":[50],\"o\":{\"x\":0,\"y\":0},\"i\":{\"x\":1,\"y\":1}},{\"t\":10,\"s\":[100]}]}}"));
        LottieWebMatrix reference = LottieWebMatrix.Of(Vector2.Zero, Vector2.Zero, new(100, 100), 50);
        AreNear(reference.Apply(new Vector2(10, 0)), Vector2.Transform(new Vector2(10, 0), LayerMatrix(json, 5)));
    }

    // ---- Repeater: RepeaterModifier.processShapes and applyTransforms ----

    [TestMethod]
    [DataRow(0f)]
    [DataRow(0.5f)]
    [DataRow(1.25f)]
    [DataRow(-0.5f)]
    public void RepeaterCopiesAreLottieWebsMatrices(float offset)
    {
        Vector2 a = new(5, 5), p = new(10, 0), s = new(150, 80);
        const float R = 30;
        var transform = new TransformModel
        {
            Anchor = new Animation.AnimatedProperty([a.X, a.Y]),
            Position = new Animation.AnimatedProperty([p.X, p.Y]),
            Scale = new Animation.AnimatedProperty([s.X, s.Y]),
            Rotation = new Animation.AnimatedProperty([R]),
        };

        // lottie-web: the offset's whole steps, then its fraction, accumulate into pMatrix, rMatrix and sMatrix; each
        // copy after the first adds a whole step; a copy's matrix is r × s × p.
        var pm = new LottieWebMatrix();
        var rm = new LottieWebMatrix();
        var sm = new LottieWebMatrix();
        void Step(double perc, bool inv)
        {
            int dir = inv ? -1 : 1;
            double scaleX = (s.X / 100) + ((1 - (s.X / 100)) * (1 - perc));
            double scaleY = (s.Y / 100) + ((1 - (s.Y / 100)) * (1 - perc));
            pm.Translate(p.X * dir * perc, p.Y * dir * perc);
            rm.Translate(-a.X, -a.Y).Rotate(-R * Math.PI / 180 * dir * perc).Translate(a.X, a.Y);
            sm.Translate(-a.X, -a.Y).Scale(inv ? 1 / scaleX : scaleX, inv ? 1 / scaleY : scaleY).Translate(a.X, a.Y);
        }

        double modulo = offset % 1;
        int round = offset > 0 ? (int)Math.Floor(offset) : (int)Math.Ceiling(offset);
        if (offset > 0)
        {
            for (int k = 0; k < round; k++)
                Step(1, false);
            if (modulo != 0)
                Step(modulo, false);
        }
        else if (offset < 0)
        {
            for (int k = 0; k > round; k--)
                Step(1, true);
            if (modulo != 0)
                Step(-modulo, true);
        }

        for (int copy = 0; copy < 3; copy++)
        {
            if (copy != 0)
                Step(1, false);
            LottieWebMatrix reference = new LottieWebMatrix().Multiply(rm).Multiply(sm).Multiply(pm);
            Matrix3x2 m = LottieEvaluator.RepeaterMatrix(transform, 0, copy, offset);
            foreach (Vector2 q in new Vector2[] { new(0, 0), new(20, 0), new(3, 9) })
                AreNear(reference.Apply(q), Vector2.Transform(q, m), 2e-3f, $"copy {copy}, {q}");
        }
    }

    // ---- Gradients: SVGElementsRenderer.renderGradient ----

    [TestMethod]
    [DataRow(50f, 0.5f)]
    [DataRow(99.5f, 0.995f)]
    [DataRow(150f, 0.99f)]
    [DataRow(-100f, -0.99f)]
    public void TheFocalPointIsTheHighlightAlongTheTurnedRadius(float h, float percent)
    {
        string fill = "{\"ty\":\"gf\",\"t\":2,\"s\":{\"a\":0,\"k\":[0,0]},\"e\":{\"a\":0,\"k\":[0,20]},\"h\":{\"a\":0,\"k\":" + N(h)
            + "},\"a\":{\"a\":0,\"k\":-30},\"o\":{\"a\":0,\"k\":100},\"g\":{\"p\":2,\"k\":{\"a\":0,\"k\":[0,1,0,0,1,0,0,1]}}}";
        DisplayList list = Evaluate(AnimationJson(ShapeLayer(Rect(0, 0, 40, 40) + "," + fill)), 0);
        DisplayPaint paint = list.Paints[Commands(list, DisplayOp.FillPath)[0].Paint];

        // Turning the vertical radius by −30° leaves it at 60° to the x axis.
        Assert.AreEqual(PaintKind.RadialGradient, paint.Kind);
        Assert.AreEqual(20f, paint.Radius);
        AreNear(new Vector2(10, 10 * MathF.Sqrt(3)) * percent, paint.Focal, 1e-3f);
    }

    // ---- Offset path and mask expansion ----

    [TestMethod]
    public void OffsetMiterLimitIsSvgsRatio()
    {
        // A square's corner is 90°: the miter tip lies √2 · a from the corner, so a limit of 1.5 keeps the miter and 1.4 bevels it.
        var path = new PathBuffer();
        ShapeGeometry.Rectangle(path, new Vector2(50, 50), new Vector2(100, 100), 0, false);
        var offset = new OffsetPath();
        offset.Apply(path, 0, 10, LineJoin.Miter, 1.5f);
        offset.Apply(path, 0, 10, LineJoin.Miter, 1.4f);
        AreNear(14400, MathF.Abs(Area(path, 1, 1)), 0.5f);
        AreNear(14400 - 200, MathF.Abs(Area(path, 2, 1)), 0.5f);
    }

    [TestMethod]
    public void MaskExpansionHasMiterCorners()
    {
        // mask.js grows a mask by a stroke 2x wide with SVG's default miter joins (limit 4): a 20-square grown by 5 is a 30-square.
        string json = AnimationJson(ShapeLayer(Square, extra: """
            ,"hasMask":true,"masksProperties":[{"mode":"a","x":{"a":0,"k":5},"pt":{"a":0,"k":{"c":true,"v":[[20,0],[20,20],[0,20],[0,0]],"i":[[0,0],[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0],[0,0]]}}}]
            """));
        DisplayList list = Evaluate(json, 0);
        Vector2[] points = Contours(list, list.Masks[0].Path)[0];
        AreNear(-5, points.Min(p => p.X));
        AreNear(25, points.Max(p => p.Y));
        float area = 0;
        for (int i = 0; i < points.Length; i++)
        {
            Vector2 u = points[i], v = points[(i + 1) % points.Length];
            area += (u.X * v.Y) - (v.X * u.Y);
        }

        AreNear(900, MathF.Abs(area / 2), 0.5f);
    }

    // ---- Zig zag: ZigZagModifier ----

    [TestMethod]
    public void ZigZagIsSmoothOnlyForPointTypeTwo()
    {
        foreach ((float type, float tangent) in new[] { (1f, 0f), (1.7f, 0f), (2f, 25f) })
        {
            string zigzag = """{"ty":"zz","s":{"k":10},"r":{"k":1},"pt":{"k":""" + N(type) + "}}";
            string shapes = $"{Polygon(0, 0, 100, 0, 100, 100, 0, 100)},{zigzag},{Fill(1, 0, 0)}";
            DisplayList list = Evaluate(AnimationJson(ShapeLayer(shapes)), 0);
            Vector2[] points = Contours(list, Commands(list, DisplayOp.FillPath).Single().Path)[0];
            AreNear(tangent, Vector2.Distance(points[3], points[4]), Tolerance, $"First ridge's outgoing tangent for pt {type}.");
        }
    }

    // ---- Masks and mattes ----

    [TestMethod]
    public void AMaskWithoutAModeIntersects()
    {
        // lottie-spec helpers/mask.json: "mode" defaults to "i".
        string json = AnimationJson(ShapeLayer(Square, extra: """
            ,"hasMask":true,"masksProperties":[{"pt":{"a":0,"k":{"c":true,"v":[[0,0],[5,0],[5,5]],"i":[[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0]]}}}]
            """));
        Assert.AreEqual(MaskMode.Intersect, Evaluate(json, 0).Masks[0].Mode);
    }

    [TestMethod]
    public void AMatteWithoutItsSourceIsIgnored()
    {
        // SVGRendererBase.buildItem: findIndexByInd(tp) of −1 returns before setMatte; the layer draws unmatted.
        string json = AnimationJson(ShapeLayer(Square, extra: ",\"tt\":1,\"tp\":42"));
        Assert.AreEqual("PushLayer PushLayer FillPath PopLayer PopLayer", Ops(Evaluate(json, 0)));
    }

    // ---- Markers: markerParser.js ----

    [TestMethod]
    public void MarkerNamesAreReadAsLottieWebReadsThem()
    {
        Assert.AreEqual("Intro", LottieParser.ReadMarkerName("{\"name\":\"Intro\",\"loop\":true}"));
        Assert.AreEqual("Hover", LottieParser.ReadMarkerName("loop:true\r\nname: Hover "));
        Assert.AreEqual("plain", LottieParser.ReadMarkerName("plain"));
        Assert.AreEqual("a:b:c", LottieParser.ReadMarkerName("a:b:c"));
    }

    // ---- The older forms: DataManager.js ----

    [TestMethod]
    public void OldFillColoursAreBytesByVersionOnly()
    {
        string layer = ShapeLayer(Rect(0, 0, 10, 10) + ",{\"ty\":\"fl\",\"c\":{\"a\":0,\"k\":[255,0,0,255]},\"o\":{\"a\":0,\"k\":100}}");
        string old = """{"v":"4.1.0","fr":30,"ip":0,"op":60,"w":100,"h":100,"layers":[""" + layer + "]}";
        DisplayList list = Evaluate(old, 0);
        Assert.AreEqual(new Vector4(1, 0, 0, 1), list.Paints[Commands(list, DisplayOp.FillPath)[0].Paint].Color, "checkColors before 4.1.9.");

        // By the version, not by the numbers: an old file's [1, 0, 0, 1] is almost black and clear; a current file's, red.
        string unit = layer.Replace("[255,0,0,255]", "[1,0,0,1]");
        list = Evaluate("""{"v":"4.1.0","fr":30,"ip":0,"op":60,"w":100,"h":100,"layers":[""" + unit + "]}", 0);
        AreNear(1 / 255f, list.Paints[Commands(list, DisplayOp.FillPath)[0].Paint].Color.X, 1e-6f);
        list = Evaluate("""{"v":"4.1.9","fr":30,"ip":0,"op":60,"w":100,"h":100,"layers":[""" + unit + "]}", 0);
        Assert.AreEqual(new Vector4(1, 0, 0, 1), list.Paints[Commands(list, DisplayOp.FillPath)[0].Paint].Color, "From 4.1.9 the numbers are taken as they are.");
    }

    [TestMethod]
    public void OldPathsCloseByTheirShapeAndMasksByCl()
    {
        string path = """{"ty":"sh","closed":true,"ks":{"a":0,"k":{"v":[[0,0],[10,0],[10,10]],"i":[[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0]]}}}""";
        string mask = """{"mode":"a","cl":true,"pt":{"a":0,"k":{"v":[[0,0],[10,0],[10,10]],"i":[[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0]]}}}""";
        string layer = ShapeLayer(path + "," + Fill(1, 0, 0), extra: ",\"hasMask\":true,\"masksProperties\":[" + mask + "]");
        DisplayList list = Evaluate("""{"v":"4.4.0","fr":30,"ip":0,"op":60,"w":100,"h":100,"layers":[""" + layer + "]}", 0);
        Assert.IsTrue(list.Contours[list.Paths[Commands(list, DisplayOp.FillPath)[0].Path].ContourStart].Closed, "checkShapes: closed.");
        Assert.IsTrue(list.Contours[list.Paths[list.Masks[0].Path].ContourStart].Closed, "checkShapes: cl.");

        list = Evaluate("""{"v":"5.0.0","fr":30,"ip":0,"op":60,"w":100,"h":100,"layers":[""" + layer + "]}", 0);
        Assert.IsFalse(list.Contours[list.Paths[Commands(list, DisplayOp.FillPath)[0].Path].ContourStart].Closed, "From 4.4.18 the path's own c.");
    }

    [TestMethod]
    public void OldTextDocumentsAreBare()
    {
        string layer = """{"ty":5,"ind":1,"ip":0,"op":60,"st":0,"ks":{},"t":{"d":{"t":"Hi","f":"Serif","s":20,"fc":[1,0,0]}}}""";
        DisplayList list = Evaluate("""{"v":"4.4.0","fr":30,"ip":0,"op":60,"w":100,"h":100,"layers":[""" + layer + "]}", 0);
        Assert.AreEqual("Hi", list.Texts[Commands(list, DisplayOp.DrawText)[0].Text].Document.Text, "checkText before 4.4.14.");
    }
}
