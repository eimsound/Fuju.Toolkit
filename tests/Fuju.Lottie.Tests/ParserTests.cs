using System.Numerics;
using System.Text;
using Fuju.Lottie.Model;
using static Fuju.Lottie.Tests.Fixtures;

namespace Fuju.Lottie.Tests;

[TestClass]
public sealed class ParserTests
{
    [TestMethod]
    public void ReadsTheCompositionAndItsMarkers()
    {
        string json = AnimationJson(ShapeLayer(Rect(50, 50, 20, 20) + "," + Fill(1, 0, 0)), """
            ,"markers":[{"cm":"intro","tm":0,"dr":10},{"cm":"{\r\n\"name\":\"loop\"\r\n}","tm":10,"dr":40}]
            """);
        LottieComposition composition = LottieComposition.Parse(json);

        Assert.AreEqual("5.7.4", composition.Version);
        Assert.AreEqual("Test", composition.Name);
        Assert.AreEqual(100f, composition.Width);
        Assert.AreEqual(100f, composition.Height);
        Assert.AreEqual(30.0, composition.FrameRate);
        Assert.AreEqual(0.0, composition.InPoint);
        Assert.AreEqual(60.0, composition.OutPoint);
        Assert.AreEqual(TimeSpan.FromSeconds(2), composition.Duration);
        Assert.AreEqual(2, composition.Markers.Count);
        Assert.AreEqual("intro", composition.Markers[0].Name);
        Assert.AreEqual(10.0, composition.Markers[0].DurationFrames);
        Assert.AreEqual("loop", composition.Markers[1].Name, "A comment holding JSON names the marker by its name.");
        Assert.AreEqual(10.0, composition.FindMarker("loop")!.Frame);
        Assert.IsNull(composition.FindMarker("outro"));
        Assert.AreEqual(0, composition.UnsupportedFeatures.Count);
    }

    [TestMethod]
    public void ReadsFromBytesStreamsAndWithAByteOrderMark()
    {
        string json = AnimationJson(ShapeLayer(Rect(50, 50, 20, 20)));
        byte[] bytes = [0xEF, 0xBB, 0xBF, .. Encoding.UTF8.GetBytes(json)];
        Assert.AreEqual(100f, LottieComposition.Parse(bytes.AsSpan()).Width);
        using var stream = new MemoryStream(bytes);
        Assert.AreEqual(60.0, LottieComposition.Load(stream).OutPoint);
    }

    [TestMethod]
    public void RejectsWhatIsNotAnAnimation()
    {
        Assert.ThrowsExactly<LottieFormatException>(() => LottieComposition.Parse("[1,2]"));
        Assert.ThrowsExactly<LottieFormatException>(() => LottieComposition.Parse("""{"v":"5.7.4","fr":30,"op":60,"w":100,"h":100}"""));
        Assert.ThrowsExactly<LottieFormatException>(() => LottieComposition.Parse("""{"fr":0,"ip":0,"op":60,"w":100,"h":100,"layers":[]}"""));
        Assert.ThrowsExactly<LottieFormatException>(() => LottieComposition.Parse("""{"fr":30,"ip":0,"op":60,"w":100,"h":100,"layers":[{"ty":4,"""));
    }

    [TestMethod]
    public void ReadsShapeModesAndModifierParameters()
    {
        const string shapes = """
            {"ty":"rc","p":{"k":[0,0]},"s":{"k":[10,10]},"d":3},
            {"ty":"sr","sy":2,"p":{"k":[0,0]},"pt":{"k":5},"or":{"k":10}},
            {"ty":"fl","c":{"k":[1,0,0,1]},"r":2},
            {"ty":"st","c":{"k":[0,0,1,1]},"w":{"k":3},"lc":2,"lj":1,"ml":5},
            {"ty":"gs","t":1,"s":{"k":[0,0]},"e":{"k":[10,0]},"g":{"p":2,"k":{"k":[0,1,1,1,1,0,0,0]}},"w":{"k":2}},
            {"ty":"rd","r":{"k":4}},
            {"ty":"mm","mm":4},
            {"ty":"op","a":{"k":2},"lj":2},
            {"ty":"pb","a":{"k":-20}},
            {"ty":"tw","a":{"k":45},"c":{"k":[1,2]}},
            {"ty":"zz","s":{"k":5},"r":{"k":3},"pt":{"k":2}}
            """;
        ShapeItem[] items = Parse(AnimationJson(ShapeLayer(shapes))).Layers[0].Shapes;
        Assert.IsTrue(((RectangleShape)items[0]).Reversed);
        Assert.IsFalse(((PolystarShape)items[1]).IsStar);
        Assert.AreEqual(FillRule.EvenOdd, ((FillShape)items[2]).FillRule);
        var stroke = (StrokeShape)items[3];
        Assert.AreEqual(LineCap.Round, stroke.Stroke.Cap);
        Assert.AreEqual(LineJoin.Miter, stroke.Stroke.Join);
        Assert.AreEqual(5f, stroke.Stroke.MiterLimit!.EvaluateScalar(0));
        var linear = (GradientShape)items[4];
        Assert.AreEqual(GradientKind.Linear, linear.Kind);
        Assert.AreEqual(2f, linear.Stroke!.Width.EvaluateScalar(0));
        Assert.AreEqual(4f, ((RoundCornersShape)items[5]).Radius.EvaluateScalar(0));
        Assert.AreEqual(MergeMode.Intersect, ((MergeShape)items[6]).Mode);
        Assert.AreEqual(LineJoin.Round, ((OffsetPathShape)items[7]).Join);
        Assert.AreEqual(-20f, ((PuckerBloatShape)items[8]).Amount.EvaluateScalar(0));
        Assert.AreEqual(new Vector2(1, 2), ((TwistShape)items[9]).Center!.EvaluateVector(0));
        Assert.AreEqual(3f, ((ZigZagShape)items[10]).Frequency.EvaluateScalar(0));
    }

    [TestMethod]
    public void NamesWhatItDoesNotPlayAndPlaysTheRest()
    {
        string json = AnimationJson("""
            {"ty":4,"ind":1,"ddd":1,"ip":0,"op":60,"st":0,"ks":{"rx":{"a":0,"k":10}},"ef":[{"ty":5}],"sy":[{"ty":1}],"mb":true,
             "shapes":[{"ty":"xx"},{"ty":"gf","t":3,"s":{"a":0,"k":[0,0]},"e":{"a":0,"k":[1,0]},"g":{"p":1,"k":{"a":0,"k":[0,1,1,1]}}},
                       {"ty":"rc","p":{"a":0,"k":[0,0],"x":"wiggle(1,2)"},"s":{"a":0,"k":[4,4]}}]},
            {"ty":13,"ind":2,"ip":0,"op":60,"st":0,"ks":{}},
            {"ty":9,"ind":3,"ip":0,"op":60,"st":0,"ks":{}},
            {"ty":5,"ind":4,"ip":0,"op":60,"st":0,"ks":{},"t":{"d":{"k":[{"s":{"t":"x","f":"F","s":10,"sz":[50,20]},"t":0}]},"a":[{"s":{}}],"p":{"m":1}}}
            """);
        LottieComposition composition = LottieComposition.Parse(json);
        List<string> unsupported = [.. composition.UnsupportedFeatures];

        foreach (string feature in new[]
                 {
                     "3D layers", "Layer effects", "Layer styles", "Motion blur", "Shapes of type 'xx'",
                     "Camera layers", "Video layers", "Text animators", "Text box wrapping",
                     "Expressions (their static values play)",
                 })
        {
            CollectionAssert.Contains(unsupported, feature);
        }

        Assert.AreEqual(unsupported.Count, unsupported.Distinct().Count(), "Each is named once.");
        Assert.AreEqual(1, composition.ExpressionCount);
        var rect = (RectangleShape)composition.Model.Layers[0].Shapes[1]; // The shape of unknown type is left out.
        Assert.IsTrue(rect.Position.HasExpression);
        Assert.AreEqual(Vector2.Zero, rect.Position.EvaluateVector(10), "An expression plays its static value.");
    }

    [TestMethod]
    public void ReadsSplitPositionsAndSlots()
    {
        string json = AnimationJson(ShapeLayer(Rect(0, 0, 10, 10), """
            {"p":{"s":true,"x":{"a":1,"k":[{"t":0,"s":[0],"o":{"x":0,"y":0},"i":{"x":1,"y":1}},{"t":10,"s":[100]}]},"y":{"a":0,"k":7}},
             "s":{"sid":"size"}}
            """), """
            ,"slots":{"size":{"p":{"a":0,"k":[50,200]}}}
            """);
        Matrix3x2 transform = Commands(Evaluate(json, 5), DisplayOp.PushLayer)[1].Transform;
        AreNear(new Vector2(55, 27), Vector2.Transform(new Vector2(10, 10), transform));
    }

    /// <summary>
    /// A file in the form older Bodymovin exporters (4.x) wrote: keyframes that carry their end value (<c>e</c>) and
    /// easing names (<c>n</c>), a last keyframe with only its time, easing handles as arrays, string versions of numbers
    /// in places, and properties the format no longer has.
    /// </summary>
    [TestMethod]
    public void ReadsALegacyBodymovinFile()
    {
        const string json = """
            {"v":"4.8.0","fr":24,"ip":0,"op":48,"w":200,"h":200,"nm":"loader","ddd":0,"assets":[],
             "layers":[{"ddd":0,"ind":1,"ty":4,"nm":"Dot","sr":1,"ao":0,"ip":0,"op":48,"st":0,"bm":0,
               "ks":{"o":{"a":0,"k":100,"ix":11},"r":{"a":1,"k":[{"i":{"x":[0.833],"y":[0.833]},"o":{"x":[0.167],"y":[0.167]},"n":["0p833_0p833_0p167_0p167"],"t":0,"s":[0],"e":[360]},{"t":48}],"ix":10},
                     "p":{"a":1,"k":[{"i":{"x":0.833,"y":0.833},"o":{"x":0.167,"y":0.167},"n":"0p833_0p833_0p167_0p167","t":0,"s":[100,50,0],"e":[100,150,0],"to":[0,16.667,0],"ti":[0,-16.667,0]},{"t":24}],"ix":2},
                     "a":{"a":0,"k":[0,0,0],"ix":1},"s":{"a":0,"k":[100,100,100],"ix":6}},
               "shapes":[{"ty":"gr","it":[{"d":1,"ty":"el","s":{"a":0,"k":[20,20],"ix":2},"p":{"a":0,"k":[0,0],"ix":3},"nm":"Ellipse Path 1","mn":"ADBE Vector Shape - Ellipse","hd":false},
                                          {"ty":"fl","c":{"a":0,"k":[0.2,0.4,0.8,1],"ix":4},"o":{"a":0,"k":100,"ix":5},"r":1,"nm":"Fill 1","mn":"ADBE Vector Graphic - Fill","hd":false},
                                          {"ty":"tr","p":{"a":0,"k":[0,0],"ix":2},"a":{"a":0,"k":[0,0],"ix":1},"s":{"a":0,"k":[100,100],"ix":3},"r":{"a":0,"k":0,"ix":6},"o":{"a":0,"k":100,"ix":7},"sk":{"a":0,"k":0,"ix":4},"sa":{"a":0,"k":0,"ix":5},"nm":"Transform"}],
                          "nm":"Ellipse 1","np":2,"cix":2,"ix":1,"mn":"ADBE Vector Group","hd":false}],
               "ip":0,"op":48,"st":0,"bm":0}]}
            """;
        CompositionModel model = Parse(json);
        TransformModel transform = model.Layers[0].Transform;

        Assert.AreEqual("4.8.0", model.Version);
        Assert.AreEqual(0f, transform.Rotation!.EvaluateScalar(0));
        Assert.AreEqual(360f, transform.Rotation.EvaluateScalar(48), 1e-3f);
        Assert.AreEqual(180f, transform.Rotation.EvaluateScalar(24), 1e-3f, "A symmetric ease is halfway at half the time.");
        Assert.AreEqual(new Vector2(100, 50), transform.Position!.EvaluateVector(0));
        Assert.AreEqual(new Vector2(100, 150), transform.Position.EvaluateVector(24), "The last keyframe takes the previous one's end.");
        Assert.AreEqual(new Vector2(100, 150), transform.Position.EvaluateVector(40));
        Assert.AreEqual(0, model.Unsupported.Length);

        DisplayList list = Evaluate(json, 12);
        Assert.AreEqual(1, Commands(list, DisplayOp.FillPath).Count);
    }
}
