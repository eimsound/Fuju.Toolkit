using Fuju.Graphics;
using Fuju.Testing;
using static Fuju.Lottie.Tests.Fixtures;
using static Fuju.UI;

namespace Fuju.Lottie.Tests;

/// <summary>
/// Animations drawn by the player and captured through the test renderer (the software renderer, and the test text
/// system's box glyphs), at one device pixel per unit of the animation: pixels where the file puts paint, and none where
/// it does not; and the blend modes and images it hands a paint sink.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class RenderingTests
{
    private static readonly Pixel Red = new(255, 0, 0, 255);

    private static (UITest Ui, LottieNode Node) Mount(string json)
    {
        UITest ui = UITest.Mount(() => Column(LottieUI.Lottie(LottieSource.FromString(json)).Playing(false).TestId("lottie")), new Size(100, 100));
        return (ui, ui.FindByTestId<LottieNode>("lottie"));
    }

    private static Image Draw(string json)
    {
        (UITest ui, LottieNode node) = Mount(json);
        using (ui)
        {
            Assert.AreEqual(1f, ui.Window.Scale);
            Image image = ui.Capture();
            return image;
        }
    }


    private static string Described(string json)
    {
        using UITest ui = UITest.Mount(() => Column(LottieUI.Lottie(LottieSource.FromString(json)).Playing(false).TestId("lottie")), new Size(100, 100),
            new TestOptions { PaintsIntoSink = true });
        return ui.Sink.Describe();
    }

    private static bool IsRed(Image image, float x, float y) => Pixel.Distance(image[(int)x, (int)y], Red) <= 24;

    private static void AssertRed(Image image, float x, float y) =>
        Assert.IsTrue(IsRed(image, x, y), $"({x}, {y}) is {image[(int)x, (int)y]}, not red.");

    private static void AssertNotRed(Image image, float x, float y) =>
        Assert.IsFalse(IsRed(image, x, y), $"({x}, {y}) is red.");

    private static string Gradient(int type, string start, string end, string extra = "") =>
        """{"ty":"gf","t":""" + type + ""","s":{"a":0,"k":""" + start + """},"e":{"a":0,"k":""" + end
        + """},"g":{"p":2,"k":{"a":0,"k":[0,1,0,0,1,0,0,1]}},"o":{"a":0,"k":100},"r":1""" + extra + "}";

    private static string Stroke(float width) =>
        """{"ty":"st","c":{"a":0,"k":[1,0,0,1]},"o":{"a":0,"k":100},"w":{"a":0,"k":""" + N(width) + """},"lc":1,"lj":1,"ml":4}""";

    [TestMethod]
    public void AFillIsDrawnWhereItsShapeIs()
    {
        Image image = Draw(AnimationJson(ShapeLayer(Rect(50, 50, 40, 40) + "," + Fill(1, 0, 0))));
        AssertRed(image, 50, 50);
        AssertRed(image, 32, 68);
        AssertNotRed(image, 28, 50);
        AssertNotRed(image, 50, 72);
    }

    [TestMethod]
    public void AFilledAnimationIsClippedToItsBox()
    {
        // 100 by 100 filled into 100 by 50: scaled to the width, centred, its top and bottom quarters outside the box.
        string json = AnimationJson(ShapeLayer(Rect(50, 50, 100, 100) + "," + Fill(1, 0, 0)));
        using UITest ui = UITest.Mount(
            () => Column(LottieUI.Lottie(LottieSource.FromString(json)).Playing(false).Stretch(Stretch.UniformToFill).Width(100).Height(50)),
            new Size(100, 100));
        Image image = ui.Capture();
        AssertRed(image, 50, 2);
        AssertRed(image, 50, 47);
        AssertNotRed(image, 50, 53);
        AssertNotRed(image, 50, 70);
    }

    [TestMethod]
    public void ALayerTurnedAQuarterTurnsItsShape()
    {
        string turned = """{"a":{"a":0,"k":[50,50]},"p":{"a":0,"k":[50,50]},"r":{"a":0,"k":90}}""";
        Image image = Draw(AnimationJson(ShapeLayer(Rect(50, 50, 60, 20) + "," + Fill(1, 0, 0), turned)));
        AssertRed(image, 50, 25);
        AssertRed(image, 50, 75);
        AssertNotRed(image, 25, 50);
        AssertNotRed(image, 75, 50);
    }

    [TestMethod]
    public void AConicFillAndStrokeSweepAFullTurnFromTheAnimatedAngle()
    {
        string fill = Gradient(3, "[30,40]", "[30,40]", ""","a":{"a":1,"k":[{"t":0,"s":[30]},{"t":10,"s":[120]}]}""");
        string stroke = fill.Replace("\"gf\"", "\"gs\",\"w\":{\"k\":2}", StringComparison.Ordinal);
        string json = AnimationJson(ShapeLayer(Rect(50, 50, 80, 80) + "," + fill + "," + stroke));
        Assert.IsEmpty(Parse(json).Unsupported);
        DisplayList list = Evaluate(json, 10);
        foreach (DisplayCommand command in Commands(list, DisplayOp.FillPath, DisplayOp.StrokePath))
        {
            DisplayPaint paint = list.Paints[command.Paint];
            Assert.AreEqual(PaintKind.ConicGradient, paint.Kind);
            AreNear(new Vector2(30, 40), paint.Start);
            Assert.AreEqual(120f, paint.Angle);
            Assert.AreEqual(2, paint.StopCount);
        }
        string drawn = Described(json);
        StringAssert.Contains(drawn, "brush=SweepGradient from=0 to=360 stroke=0");
        StringAssert.Contains(drawn, "brush=SweepGradient from=0 to=360 stroke=2");
    }

    [TestMethod]
    public void ASystemFontTurnsAndStrokesEachClusterOnTheMask()
    {
        string json = AnimationJson("""
            {"ty":5,"ind":1,"ip":0,"op":60,"ks":{},
             "masksProperties":[{"mode":"n","pt":{"k":{"c":false,"v":[[10,30],[50,30],[50,70]],
               "i":[[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0]]}}}],
             "t":{"d":{"k":[{"s":{"t":"HH","f":"Sans","s":20,"fc":[1,0,0],"sc":[0,0,1],"sw":2,"tr":100},"t":0}]},
                 "p":{"m":0,"p":1,"f":30}}}
            """);
        string drawn = Described(json);
        StringAssert.Contains(drawn, "PushTransform m=(1,0,0,1,45,30)");
        StringAssert.Contains(drawn, "PushTransform m=(0,1,-1,0,50,37)");
        Assert.AreEqual(2, drawn.Split("DrawGlyphs ").Length - 1, drawn);
        Assert.AreEqual(2, drawn.Split("stroke=rgba(0,0,1,1),2").Length - 1, drawn);
    }

    [TestMethod]
    public void ALinearGradientRunsFromItsStartToItsEnd()
    {
        Image image = Draw(AnimationJson(ShapeLayer(Rect(50, 50, 100, 100) + "," + Gradient(1, "[10,50]", "[90,50]"))));
        AssertRed(image, 5, 50);
        Assert.IsTrue(Pixel.Distance(image[95, 50], new Pixel(0, 0, 255, 255)) <= 24, $"{image[95, 50]}");
        Pixel middle = image[50, 50];
        Assert.IsTrue(Math.Abs(middle.R - middle.B) <= 16 && middle.R > 96, $"{middle}");
    }

    [TestMethod]
    public void AGradientIsSqueezedWithItsLayer()
    {
        // The layer is scaled to half its width: the gradient from x 10 to 90 then runs from 5 to 45.
        string half = """{"s":{"a":0,"k":[50,100]}}""";
        Image image = Draw(AnimationJson(ShapeLayer(Rect(50, 50, 100, 100) + "," + Gradient(1, "[10,50]", "[90,50]"), half)));
        AssertRed(image, 3, 50);
        Assert.IsTrue(Pixel.Distance(image[47, 50], new Pixel(0, 0, 255, 255)) <= 24, $"{image[47, 50]}");
        Pixel middle = image[25, 50];
        Assert.IsTrue(Math.Abs(middle.R - middle.B) <= 24 && middle.R > 96, $"{middle}");
    }

    [TestMethod]
    public void ALinearGradientThroughAnyMapKeepsEachPointsOffset()
    {
        // Through a skew, an uneven scale and a turn, the gradient's offset at a point's image is the offset at the point.
        Matrix3x2 m = Matrix3x2.CreateSkew(0.4f, -0.2f) * Matrix3x2.CreateScale(3, 0.5f) * Matrix3x2.CreateRotation(0.7f)
            * Matrix3x2.CreateTranslation(12, -7);
        Vector2 start = new(10, 20), end = new(40, -5);
        DisplayListPainter.MapLinear(start, end, m, out Vector2 s, out Vector2 e);
        foreach (Vector2 p in new Vector2[] { new(0, 0), new(10, 20), new(40, -5), new(-13, 7), new(25, 33) })
        {
            float expected = Vector2.Dot(p - start, end - start) / (end - start).LengthSquared();
            Vector2 q = Vector2.Transform(p, m);
            float actual = Vector2.Dot(q - s, e - s) / (e - s).LengthSquared();
            AreNear(expected, actual, 1e-4f, $"at {p}");
        }
    }

    [TestMethod]
    public void ARadialGradientRunsFromItsCentreToItsRadius()
    {
        Image image = Draw(AnimationJson(ShapeLayer(Rect(50, 50, 100, 100) + "," + Gradient(2, "[50,50]", "[90,50]"))));
        AssertRed(image, 50, 50);
        Assert.IsTrue(Pixel.Distance(image[50, 92], new Pixel(0, 0, 255, 255)) <= 24, $"{image[50, 92]}");
        Assert.IsTrue(Pixel.Distance(image[10, 50], new Pixel(0, 0, 255, 255)) <= 24, $"{image[10, 50]}");
    }

    [TestMethod]
    public void ATranslucentLayerIsCompositedAsOne()
    {
        // Two red squares overlap in a layer at half opacity: where they overlap looks as where they do not.
        string shapes = Group(Rect(35, 50, 30, 30) + "," + Fill(1, 0, 0)) + "," + Group(Rect(55, 50, 30, 30) + "," + Fill(1, 0, 0));
        Image image = Draw(AnimationJson(ShapeLayer(shapes, """{"o":{"a":0,"k":50}}""")));
        Pixel alone = image[27, 50], both = image[45, 50], nothing = image[90, 90];
        Assert.IsTrue(Pixel.Distance(alone, both) <= 4, $"{alone} {both}");
        Assert.IsTrue(Pixel.Distance(alone, nothing) > 40 && Pixel.Distance(alone, Red) > 40, $"{alone} {nothing}");
    }

    [TestMethod]
    public void APrecompositionIsClippedToItsSize()
    {
        string inner = ShapeLayer(Rect(50, 50, 100, 100) + "," + Fill(1, 0, 0));
        string json = """{"v":"5.7.4","fr":30,"ip":0,"op":60,"w":100,"h":100,"assets":[{"id":"p","layers":[""" + inner
            + """]}],"layers":[{"ty":0,"ind":1,"refId":"p","w":50,"h":50,"ip":0,"op":60,"st":0,"ks":{}}]}""";
        Image image = Draw(json);
        AssertRed(image, 25, 25);
        AssertRed(image, 48, 48);
        AssertNotRed(image, 52, 25);
        AssertNotRed(image, 75, 75);
    }

    private static string Masked(string mode, bool inverted = false) =>
        ShapeLayer(Rect(50, 50, 100, 100) + "," + Fill(1, 0, 0), extra: ""","hasMask":true,"masksProperties":[{"mode":""" + "\"" + mode
            + "\",\"inv\":" + (inverted ? "true" : "false")
            + ""","o":{"a":0,"k":100},"pt":{"a":0,"k":{"c":true,"v":[[0,0],[50,0],[50,50],[0,50]],"i":[[0,0],[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0],[0,0]]}}}]""");

    [TestMethod]
    public void AnAddMaskClipsItsLayer()
    {
        Image image = Draw(AnimationJson(Masked("a")));
        AssertRed(image, 25, 25);
        AssertNotRed(image, 75, 75);
        AssertNotRed(image, 25, 75);
    }

    private static string MaskJson(string mode, float x0, float y0, float x1, float y1, bool inverted = false, float opacity = 100, float feather = 0) =>
        "{\"mode\":\"" + mode + "\",\"inv\":" + (inverted ? "true" : "false") + ",\"o\":{\"a\":0,\"k\":" + N(opacity) + "},\"f\":{\"a\":0,\"k\":["
        + N(feather) + "," + N(feather) + "]},\"pt\":{\"a\":0,\"k\":{\"c\":true,\"v\":[[" + N(x0) + "," + N(y0) + "],[" + N(x1) + "," + N(y0) + "],["
        + N(x1) + "," + N(y1) + "],[" + N(x0) + "," + N(y1) + "]],\"i\":[[0,0],[0,0],[0,0],[0,0]],\"o\":[[0,0],[0,0],[0,0],[0,0]]}}}";

    private static Image MaskedBy(params string[] masks) =>
        Draw(AnimationJson(ShapeLayer(Rect(50, 50, 100, 100) + "," + Fill(1, 0, 0),
            extra: ""","hasMask":true,"masksProperties":[""" + string.Join(",", masks) + "]")));

    [TestMethod]
    public void ASubtractMaskCutsItsPathOutOfTheLayer()
    {
        Image image = MaskedBy(MaskJson("s", 0, 0, 50, 50));
        AssertNotRed(image, 25, 25);
        AssertRed(image, 75, 75);
        AssertRed(image, 25, 75);
    }

    [TestMethod]
    public void AnInvertedMaskShowsWhatIsOutsideItsPath()
    {
        Image image = MaskedBy(MaskJson("a", 0, 0, 50, 50, inverted: true));
        AssertNotRed(image, 25, 25);
        AssertRed(image, 75, 75);
        AssertRed(image, 75, 25);
    }

    [TestMethod]
    public void MasksCombineInOrderByTheirModes()
    {
        // An add of the left half (0 to 60), then a subtract of the top half: what is left is the bottom left.
        Image image = MaskedBy(MaskJson("a", 0, 0, 60, 100), MaskJson("s", 0, 0, 100, 50));
        AssertRed(image, 30, 75);
        AssertNotRed(image, 30, 25);
        AssertNotRed(image, 80, 75);

        // Add two overlapping squares (0 to 60 and 40 to 100), then the difference with a third: exclusive or.
        image = MaskedBy(MaskJson("a", 0, 0, 60, 50), MaskJson("f", 40, 0, 100, 50));
        AssertRed(image, 20, 25);
        AssertRed(image, 80, 25);
        AssertNotRed(image, 50, 25);

        // Lighten keeps the larger: an add at half opacity and a lighten at full show the full one; darken the half.
        Image lighter = MaskedBy(MaskJson("a", 0, 0, 100, 100, opacity: 50), MaskJson("l", 0, 0, 100, 100));
        Image darker = MaskedBy(MaskJson("a", 0, 0, 100, 100), MaskJson("d", 0, 0, 100, 100, opacity: 50));
        AssertRed(lighter, 50, 50);
        Assert.IsTrue(Pixel.Distance(darker[50, 50], Red) > 40, $"{darker[50, 50]}");
        Assert.IsTrue(Pixel.Distance(darker[50, 50], Draw(AnimationJson(ShapeLayer(Rect(50, 50, 100, 100) + "," + Fill(1, 0, 0), """{"o":{"a":0,"k":50}}"""))) [50, 50]) <= 12, $"{darker[50, 50]}");
    }

    [TestMethod]
    public void AMaskAtHalfOpacityShowsItsLayerAtHalf()
    {
        Image image = MaskedBy(MaskJson("a", 0, 0, 50, 50, opacity: 50));
        Image half = Draw(AnimationJson(ShapeLayer(Rect(50, 50, 100, 100) + "," + Fill(1, 0, 0), """{"o":{"a":0,"k":50}}""")));
        Assert.IsTrue(Pixel.Distance(image[25, 25], half[25, 25]) <= 12, $"{image[25, 25]} {half[25, 25]}");
        AssertNotRed(image, 25, 25);
        Assert.IsTrue(Pixel.Distance(image[75, 75], half[75, 75]) > 40);
    }

    [TestMethod]
    public void AFeatheredMaskFadesAcrossItsEdge()
    {
        // A mask to x 50 feathered by 40 (a blur of sigma 15): solid well inside it, clear well outside, half on the edge.
        // (Pixels within a sigma of the window's own edge fade too: Fuju's layers are not drawn beyond the window.)
        Image image = MaskedBy(MaskJson("a", -50, -50, 50, 150, feather: 40));
        Pixel inside = image[28, 50], edge = image[50, 50], outside = image[95, 50];
        Assert.IsTrue(inside.G < 60 && edge.G is > 90 and < 170 && outside.G > 230, $"{inside} {edge} {outside}");
        Assert.IsTrue(image[40, 50].G < image[60, 50].G, "The ramp falls towards the outside.");
    }

    [TestMethod]
    public void AStrokeScalesUnevenlyWithItsLayer()
    {
        // A rectangle from x 0 to 20 and y 20 to 80, stroked 4 wide, in a layer scaled four times in x: its sides are 16
        // wide (72 to 88 around x 80), its top and bottom 4 (18 to 22 around y 20).
        string wide = """{"s":{"a":0,"k":[400,100]}}""";
        Image image = Draw(AnimationJson(ShapeLayer(Rect(10, 50, 20, 60) + "," + Stroke(4), wide)));
        AssertRed(image, 86, 50);
        AssertRed(image, 74, 50);
        AssertNotRed(image, 40, 50);
        AssertRed(image, 40, 20);
        AssertNotRed(image, 40, 24);
        AssertNotRed(image, 90, 50);
    }

    [TestMethod]
    public void AStrokeTurnsWithItsLayer()
    {
        string turned = """{"a":{"a":0,"k":[50,50]},"p":{"a":0,"k":[50,50]},"r":{"a":0,"k":90},"s":{"a":0,"k":[200,200]}}""";
        // A horizontal line through the centre, 4 wide, turned upright and doubled: 8 wide.
        string line = """{"ty":"sh","ks":{"a":0,"k":{"c":false,"v":[[40,50],[60,50]],"i":[[0,0],[0,0]],"o":[[0,0],[0,0]]}}}""";
        Image image = Draw(AnimationJson(ShapeLayer(line + "," + Stroke(4), turned)));
        AssertRed(image, 47, 35);
        AssertRed(image, 53, 65);
        AssertNotRed(image, 56, 50);
        AssertNotRed(image, 35, 50);
    }

    [TestMethod]
    public void TextInASystemFontIsShapedAndTracked()
    {
        // The test text system's glyphs are boxes half the size wide and 0.8 of it tall above the baseline; the tracking
        // (500 thousandths of 40) follows each character.
        string text = """{"ty":5,"ind":1,"ip":0,"op":60,"st":0,"ks":{"p":{"a":0,"k":[10,60]}},"t":{"d":{"k":[{"s":{"t":"HH","f":"Sans","s":40,"fc":[1,0,0],"j":0,"tr":500,"lh":48},"t":0}]},"p":{},"m":{"a":{"a":0,"k":[0,0]}},"a":[]}}""";
        string json = AnimationJson(text, ""","fonts":{"list":[{"fName":"Sans","fFamily":"sans-serif","fStyle":"Regular","ascent":75}]}""");
        Image image = Draw(json);
        AssertRed(image, 20, 45);
        AssertNotRed(image, 40, 45);
        AssertRed(image, 60, 45);
        AssertNotRed(image, 20, 62);

        // A blue stroke 6 wide about each box's outline (the first box's left side is at x 10): outside the box it shows
        // beside the red fill, and the part inside it is under the fill unless the stroke is over it.
        string stroked = json.Replace("\"fc\":[1,0,0]", "\"fc\":[1,0,0],\"sc\":[0,0,1],\"sw\":6", StringComparison.Ordinal);
        image = Draw(stroked);
        AssertRed(image, 20, 45);
        AssertRed(image, 12, 45);
        Assert.IsTrue(Pixel.Distance(image[8, 45], new Pixel(0, 0, 255, 255)) <= 40, $"{image[8, 45]}");
        image = Draw(stroked.Replace("\"sw\":6", "\"sw\":6,\"of\":true", StringComparison.Ordinal));
        Assert.IsTrue(Pixel.Distance(image[12, 45], new Pixel(0, 0, 255, 255)) <= 40, $"{image[12, 45]}");
        AssertRed(image, 20, 45);
    }

    private static string Dashed(string intervals, float offset = 0) =>
        """{"ty":"st","c":{"a":0,"k":[1,0,0,1]},"o":{"a":0,"k":100},"w":{"a":0,"k":4},"lc":1,"lj":1,"d":[""" + intervals
        + """,{"n":"o","v":{"a":0,"k":""" + N(offset) + "}}]}";

    [TestMethod]
    public void ADashedStrokeAlternatesDashesAndGaps()
    {
        // A line from x 10 to 90 at y 50, dashes 10 long and gaps 10 long: red on 10 to 20, none on 20 to 30, and so on.
        string line = """{"ty":"sh","ks":{"a":0,"k":{"c":false,"v":[[10,50],[90,50]],"i":[[0,0],[0,0]],"o":[[0,0],[0,0]]}}}""";
        string dashes = """{"n":"d","v":{"a":0,"k":10}},{"n":"g","v":{"a":0,"k":10}}""";
        Image image = Draw(AnimationJson(ShapeLayer(line + "," + Dashed(dashes))));
        AssertRed(image, 15, 50);
        AssertNotRed(image, 25, 50);
        AssertRed(image, 35, 50);
        AssertNotRed(image, 45, 50);

        // The offset moves the pattern along by 10: the first gap is where the first dash was.
        image = Draw(AnimationJson(ShapeLayer(line + "," + Dashed(dashes, 10))));
        AssertNotRed(image, 15, 50);
        AssertRed(image, 25, 50);

        // Under a layer scaled evenly by two the dashes scale with it: 20 long on 20 to 40.
        image = Draw(AnimationJson(ShapeLayer(line + "," + Dashed(dashes), """{"s":{"a":0,"k":[200,200]},"p":{"a":0,"k":[0,-50]}}""")));
        AssertRed(image, 25, 50);
        AssertRed(image, 35, 50);
        AssertNotRed(image, 45, 50);
        AssertRed(image, 65, 50);
    }

    // Lottie's blend modes (bm) are Fuju's: multiply, screen, add as plus-lighter, normal as a plain layer, and hard mix.
    [TestMethod]
    public void ABlendModeIsTheLayersFujuBlendMode()
    {
        static string Blended(int bm) => Described(AnimationJson(
            ShapeLayer(Rect(65, 50, 60, 60) + "," + Fill(0, 1, 1), extra: ""","bm":""" + bm, index: 1) + ","
            + ShapeLayer(Rect(35, 50, 60, 60) + "," + Fill(1, 1, 0), index: 2)));
        StringAssert.Contains(Blended(1), $"blend={(int)BlendMode.Multiply}");
        StringAssert.Contains(Blended(2), $"blend={(int)BlendMode.Screen}");
        StringAssert.Contains(Blended(16), $"blend={(int)BlendMode.PlusLighter}");
        StringAssert.Contains(Blended(17), $"blend={(int)BlendMode.HardMix}");
        Assert.IsFalse(Blended(0).Contains("blend=", StringComparison.Ordinal), "normal needs no blend");
    }

    private static Image Matted(int tt, string matteFill)
    {
        // A matte square over the top left quarter (0 to 50) and red content over everything, as Lottie lays them out: the
        // matte layer (td) is the one before the content (tt).
        string matte = ShapeLayer(Rect(25, 25, 50, 50) + "," + matteFill, extra: ""","td":1""", index: 1);
        string content = ShapeLayer(Rect(50, 50, 100, 100) + "," + Fill(1, 0, 0), extra: ""","tt":""" + tt, index: 2);
        return Draw(AnimationJson(matte + "," + content));
    }

    [TestMethod]
    public void AnAlphaMatteShowsItsContentWhereTheMatteIsOpaque()
    {
        Image image = Matted(1, Fill(0, 0, 1));
        AssertRed(image, 25, 25);
        AssertNotRed(image, 75, 75);
        AssertNotRed(image, 75, 25); // And the matte itself is not drawn: no blue.
        Assert.IsTrue(image[25, 25].B < 40, $"{image[25, 25]}");

        image = Matted(2, Fill(0, 0, 1));
        AssertNotRed(image, 25, 25);
        AssertRed(image, 75, 75);
    }

    [TestMethod]
    public void ALumaMatteShowsItsContentWhereTheMatteIsLight()
    {
        // White over the top left quarter shows the content there; black does not; inverted, the other way round.
        AssertRed(Matted(3, Fill(1, 1, 1)), 25, 25);
        AssertNotRed(Matted(3, Fill(1, 1, 1)), 75, 75);
        AssertNotRed(Matted(3, Fill(0, 0, 0)), 25, 25);
        AssertNotRed(Matted(4, Fill(1, 1, 1)), 25, 25);
        AssertRed(Matted(4, Fill(1, 1, 1)), 75, 75);
        AssertRed(Matted(4, Fill(0, 0, 0)), 25, 25);
    }

    [TestMethod]
    public void AHighlightMovesTheFocalPointOfARadialGradient()
    {
        // Red at the centre to blue at 40 out; the highlight (50) puts the focal point 20 to the right of the centre, so the
        // pure red lies there, and on the left of the centre the gradient is spread over twice the distance it is on the right.
        string focal = Gradient(2, "[50,50]", "[90,50]", ""","h":{"a":0,"k":50},"a":{"a":0,"k":0}""");
        Image image = Draw(AnimationJson(ShapeLayer(Rect(50, 50, 100, 100) + "," + focal)));
        AssertRed(image, 70, 50);
        Assert.IsTrue(Pixel.Distance(image[50, 50], Red) > 60, $"{image[50, 50]}"); // The centre is no longer pure red.
        Pixel left = image[30, 50], right = image[86, 50];
        Assert.IsTrue(left.B < right.B - 40, $"{left} {right}");
    }

    // ---- Hard mix and images ----

    private const string RedPng = "iVBORw0KGgoAAAANSUhEUgAAAAQAAAAECAYAAACp8Z5+AAAAEklEQVR4nGP4z8DwHxkzkC4AADxAH+HggXe0AAAAAElFTkSuQmCC";

    private static string ImageLayer(string transform = "{}") =>
        """{"ty":2,"ind":1,"refId":"img","ip":0,"op":60,"st":0,"ks":""" + transform + "}";

    private static string DescribedWithImages(LottieSource source)
    {
        using UITest ui = UITest.Mount(() => Column(LottieUI.Lottie(source).Playing(false).TestId("lottie")), new Size(100, 100),
            new TestOptions { ImageDecoder = new Fuju.Imaging.PngDecoder(), PaintsIntoSink = true });
        LottieNode node = ui.FindByTestId<LottieNode>("lottie");
        ui.RunUntil(() => node.ImagesReady, TimeSpan.FromSeconds(10));
        ui.RunUntilIdle();
        return ui.Sink.Describe();
    }

    // An image layer draws its asset over the rectangle from the layer's origin to the asset's size, under the layer's map.
    [TestMethod]
    public void AnEmbeddedImageIsDrawnOverItsAssetsSizeWhereTheLayerPutsIt()
    {
        string json = AnimationJson(ImageLayer("""{"p":{"a":0,"k":[30,30]}}"""),
            ",\"assets\":[{\"id\":\"img\",\"w\":40,\"h\":40,\"u\":\"\",\"p\":\"data:image/png;base64," + RedPng + "\",\"e\":1}]");
        StringAssert.Contains(DescribedWithImages(LottieSource.FromString(json)), "PushTransform m=(1,0,0,1,30,30)\n    DrawImage 4x4 v0 src=[0,0,4,4] dst=[0,0,40,40]");
    }

    // An image in a file of its own is found where lottie-web looks: the animation's directory, then the asset's u and p.
    [TestMethod]
    public void AnImageInAFileOfItsOwnIsFoundBesideTheAnimation()
    {
        string directory = Path.Combine(Path.GetTempPath(), "fuju-lottie-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(Path.Combine(directory, "images"));
        try
        {
            File.WriteAllBytes(Path.Combine(directory, "images", "red.png"), Convert.FromBase64String(RedPng));
            string json = AnimationJson(ImageLayer(), ""","assets":[{"id":"img","w":100,"h":100,"u":"images/","p":"red.png","e":0}]""");
            File.WriteAllText(Path.Combine(directory, "anim.json"), json);
            StringAssert.Contains(DescribedWithImages(LottieSource.File(Path.Combine(directory, "anim.json"))), "DrawImage 4x4 v0 src=[0,0,4,4] dst=[0,0,100,100]");
        }
        finally
        {
            Directory.Delete(directory, recursive: true);
        }
    }
}
