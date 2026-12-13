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
        Assert.ThrowsExactly<LottieFormatException>(() => LottieComposition.Parse("not json"));
        Assert.ThrowsExactly<LottieFormatException>(() => LottieComposition.Parse("[1,2]"));
        Assert.ThrowsExactly<LottieFormatException>(() => LottieComposition.Parse("""{"v":"5.7.4","fr":30,"op":60,"w":100,"h":100}"""));
        Assert.ThrowsExactly<LottieFormatException>(() => LottieComposition.Parse("""{"fr":0,"ip":0,"op":60,"w":100,"h":100,"layers":[]}"""));
        Assert.ThrowsExactly<LottieFormatException>(() => LottieComposition.Parse("""{"fr":30,"ip":0,"op":60,"w":100,"h":100,"layers":[{"ty":4,"""));
    }

    [TestMethod]
    public void ReadsLayersOfEveryKindWithTheirTiming()
    {
        string json = AnimationJson("""
            {"ty":3,"nm":"Null","ind":1,"ip":0,"op":60,"st":0,"ks":{}},
            {"ty":1,"nm":"Solid","ind":2,"parent":1,"ip":5,"op":50,"st":3,"sr":2,"ks":{},"sw":40,"sh":30,"sc":"#ff8000","bm":3,"ao":1,"hd":true},
            {"ty":2,"nm":"Image","ind":3,"refId":"image_0","ip":0,"op":60,"st":0,"ks":{}},
            {"ty":0,"nm":"Precomp","ind":4,"refId":"comp_0","w":100,"h":100,"ip":0,"op":60,"st":0,"ks":{},"tm":{"a":0,"k":0.5}},
            {"ty":4,"nm":"Shapes","ind":5,"ip":0,"op":60,"st":0,"ks":{},"shapes":[]},
            {"ty":5,"nm":"Text","ind":6,"ip":0,"op":60,"st":0,"ks":{},"t":{"d":{"k":[{"s":{"t":"Hi","f":"Font","s":24,"fc":[1,0,0],"j":2,"tr":10,"lh":30},"t":0}]}}}
            """, """
            ,"assets":[
              {"id":"image_0","w":10,"h":10,"u":"","p":"data:image/png;base64,iVBORw0KGgo=","e":1},
              {"id":"image_1","w":20,"h":20,"u":"images/","p":"img_1.png","e":0},
              {"id":"comp_0","layers":[{"ty":3,"ind":1,"ip":0,"op":60,"st":0,"ks":{}}]}
            ]
            """);
        CompositionModel model = Parse(json);
        LayerModel[] layers = model.Layers;

        Assert.AreEqual(LayerKind.Null, layers[0].Kind);
        Assert.AreEqual(LayerKind.Solid, layers[1].Kind);
        Assert.AreEqual(1, layers[1].Parent);
        Assert.AreEqual(5.0, layers[1].InPoint);
        Assert.AreEqual(50.0, layers[1].OutPoint);
        Assert.AreEqual(3.0, layers[1].StartTime);
        Assert.AreEqual(2.0, layers[1].TimeStretch);
        Assert.AreEqual(new Vector4(1, 128 / 255f, 0, 1), layers[1].SolidColor);
        Assert.AreEqual(40f, layers[1].Width);
        Assert.AreEqual(BlendMode.Overlay, layers[1].BlendMode);
        Assert.IsTrue(layers[1].AutoOrient);
        Assert.IsTrue(layers[1].Hidden);
        Assert.AreEqual(LayerKind.Image, layers[2].Kind);
        Assert.AreEqual("image_0", layers[2].ReferenceId);
        Assert.AreEqual(LayerKind.Precomposition, layers[3].Kind);
        Assert.AreEqual(0.5f, layers[3].TimeRemap!.EvaluateScalar(0));
        Assert.AreEqual(LayerKind.Shape, layers[4].Kind);
        Assert.AreEqual(LayerKind.Text, layers[5].Kind);
        TextDocumentModel document = layers[5].Text!.Documents[0];
        Assert.AreEqual("Hi", document.Text);
        Assert.AreEqual(24f, document.Size);
        Assert.AreEqual(TextJustify.Center, document.Justify);
        Assert.AreEqual(new Vector4(1, 0, 0, 1), document.FillColor);

        Assert.AreEqual(1, model.Precompositions.Length);
        Assert.AreEqual(2, model.Images.Length);
        CollectionAssert.AreEqual(new byte[] { 0x89, (byte)'P', (byte)'N', (byte)'G', 0x0D, 0x0A, 0x1A, 0x0A }, model.Images[0].Data);
        Assert.AreEqual("image/png", model.Images[0].MediaType);
        Assert.IsNull(model.Images[1].Data);
        Assert.AreEqual("images/", model.Images[1].Directory);
        Assert.AreEqual("img_1.png", model.Images[1].FileName);

        LottieComposition composition = LottieComposition.Parse(json);
        Assert.IsTrue(composition.Images[0].IsEmbedded);
        Assert.AreEqual("", composition.Images[0].FileName);
        Assert.AreEqual("img_1.png", composition.Images[1].FileName);
    }

    [TestMethod]
    public void ReadsMasksAndTrackMattes()
    {
        string json = AnimationJson(
            ShapeLayer(Rect(50, 50, 20, 20), extra: ""","td":1""", index: 1) + "," +
            ShapeLayer(Rect(50, 50, 40, 40), extra: """
            ,"tt":2,"tp":1,"hasMask":true,"masksProperties":[
              {"mode":"s","inv":true,"o":{"a":0,"k":50},"x":{"a":0,"k":3},"f":{"a":0,"k":[2,4]},"pt":{"a":0,"k":{"c":true,"v":[[0,0],[10,0],[10,10]],"i":[[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0]]}}},
              {"mode":"n","pt":{"a":0,"k":{"c":false,"v":[[0,0]],"i":[[0,0]],"o":[[0,0]]}}}
            ]
            """, index: 2));
        LayerModel[] layers = Parse(json).Layers;

        Assert.IsTrue(layers[0].IsMatte);
        Assert.AreEqual(MatteMode.InvertedAlpha, layers[1].MatteMode);
        Assert.AreEqual(1, layers[1].MatteParent);
        Assert.AreEqual(2, layers[1].Masks.Length);
        MaskModel mask = layers[1].Masks[0];
        Assert.AreEqual(MaskMode.Subtract, mask.Mode);
        Assert.IsTrue(mask.Inverted);
        Assert.AreEqual(50f, mask.Opacity!.EvaluateScalar(0));
        Assert.AreEqual(3f, mask.Expansion!.EvaluateScalar(0));
        Assert.AreEqual(new Vector2(2, 4), mask.Feather!.EvaluateVector(0));
        Assert.IsTrue(mask.Path.Closed);
        Assert.AreEqual(3, mask.Path.VertexCount);
        Assert.AreEqual(MaskMode.None, layers[1].Masks[1].Mode);
    }

    [TestMethod]
    public void ReadsEveryShapePaintAndModifier()
    {
        string shapes = """
            {"ty":"gr","nm":"Group","it":[
              {"ty":"rc","p":{"a":0,"k":[0,0]},"s":{"a":0,"k":[10,10]},"r":{"a":0,"k":2},"d":3},
              {"ty":"el","p":{"a":0,"k":[0,0]},"s":{"a":0,"k":[10,10]}},
              {"ty":"sr","sy":2,"p":{"a":0,"k":[0,0]},"pt":{"a":0,"k":5},"r":{"a":0,"k":0},"or":{"a":0,"k":10},"os":{"a":0,"k":0}},
              {"ty":"sh","ks":{"a":0,"k":{"c":true,"v":[[0,0],[1,0]],"i":[[0,0],[0,0]],"o":[[0,0],[0,0]]}}},
              {"ty":"fl","c":{"a":0,"k":[255,0,0,255]},"o":{"a":0,"k":80},"r":2},
              {"ty":"st","c":{"a":0,"k":[0,0,1,1]},"o":{"a":0,"k":100},"w":{"a":0,"k":3},"lc":2,"lj":1,"ml":5,"d":[{"n":"d","v":{"a":0,"k":4}},{"n":"g","v":{"a":0,"k":2}},{"n":"o","v":{"a":0,"k":1}}]},
              {"ty":"gf","t":2,"s":{"a":0,"k":[0,0]},"e":{"a":0,"k":[10,0]},"h":{"a":0,"k":20},"a":{"a":0,"k":30},"g":{"p":2,"k":{"a":0,"k":[0,1,0,0,1,0,0,1,0,1,1,0.5]}},"o":{"a":0,"k":100},"r":1},
              {"ty":"gs","t":1,"s":{"a":0,"k":[0,0]},"e":{"a":0,"k":[10,0]},"g":{"p":2,"k":{"a":0,"k":[0,1,1,1,1,0,0,0]}},"o":{"a":0,"k":100},"w":{"a":0,"k":2},"lc":1,"lj":2},
              {"ty":"tm","s":{"a":0,"k":10},"e":{"a":0,"k":90},"o":{"a":0,"k":45},"m":2},
              {"ty":"rd","r":{"a":0,"k":4}},
              {"ty":"mm","mm":4},
              {"ty":"op","a":{"a":0,"k":2},"lj":2,"ml":{"a":0,"k":3}},
              {"ty":"pb","a":{"a":0,"k":-20}},
              {"ty":"tw","a":{"a":0,"k":45},"c":{"a":0,"k":[1,2]}},
              {"ty":"zz","s":{"a":0,"k":5},"r":{"a":0,"k":3},"pt":{"a":0,"k":2}},
              {"ty":"rp","c":{"a":0,"k":3},"o":{"a":0,"k":1},"m":2,"tr":{"ty":"tr","p":{"a":0,"k":[5,0]},"so":{"a":0,"k":100},"eo":{"a":0,"k":20}}},
              {"ty":"tr","p":{"a":0,"k":[1,2]},"o":{"a":0,"k":50}}
            ]}
            """;
        CompositionModel model = Parse(AnimationJson(ShapeLayer(shapes)));
        var group = (GroupShape)model.Layers[0].Shapes[0];
        ShapeItem[] items = group.Items;

        Assert.AreEqual(new Vector2(1, 2), group.Transform!.Position!.EvaluateVector(0));
        Assert.IsTrue(((RectangleShape)items[0]).Reversed);
        Assert.IsInstanceOfType<EllipseShape>(items[1]);
        Assert.IsFalse(((PolystarShape)items[2]).IsStar);
        Assert.IsInstanceOfType<PathShape>(items[3]);
        var fill = (FillShape)items[4];
        Assert.AreEqual(new Vector4(1, 0, 0, 1), fill.Color.EvaluateVector4(0, default), "Colours above 1 are 0 to 255.");
        Assert.AreEqual(FillRule.EvenOdd, fill.FillRule);
        var stroke = (StrokeShape)items[5];
        Assert.AreEqual(LineCap.Round, stroke.Stroke.Cap);
        Assert.AreEqual(LineJoin.Miter, stroke.Stroke.Join);
        Assert.AreEqual(5f, stroke.Stroke.MiterLimit!.EvaluateScalar(0));
        Assert.AreEqual(3, stroke.Stroke.Dashes.Length);
        var radial = (GradientShape)items[6];
        Assert.AreEqual(GradientKind.Radial, radial.Kind);
        Assert.AreEqual(2, radial.Gradient.ColorCount);
        Assert.IsNull(radial.Stroke);
        var linear = (GradientShape)items[7];
        Assert.AreEqual(GradientKind.Linear, linear.Kind);
        Assert.AreEqual(2f, linear.Stroke!.Width.EvaluateScalar(0));
        Assert.AreEqual(TrimMode.Individual, ((TrimShape)items[8]).Mode);
        Assert.AreEqual(4f, ((RoundCornersShape)items[9]).Radius.EvaluateScalar(0));
        Assert.AreEqual(MergeMode.Intersect, ((MergeShape)items[10]).Mode);
        Assert.AreEqual(LineJoin.Round, ((OffsetPathShape)items[11]).Join);
        Assert.AreEqual(-20f, ((PuckerBloatShape)items[12]).Amount.EvaluateScalar(0));
        Assert.AreEqual(new Vector2(1, 2), ((TwistShape)items[13]).Center!.EvaluateVector(0));
        Assert.AreEqual(3f, ((ZigZagShape)items[14]).Frequency.EvaluateScalar(0));
        var repeater = (RepeaterShape)items[15];
        Assert.AreEqual(RepeaterComposite.Below, repeater.Composite);
        Assert.AreEqual(20f, repeater.Transform.EndOpacity!.EvaluateScalar(0));
        Assert.AreEqual(0, model.Unsupported.Length);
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
        IReadOnlyList<string> unsupported = composition.UnsupportedFeatures;

        foreach (string feature in new[]
                 {
                     "3D layers", "Layer effects", "Layer styles", "Motion blur", "Shapes of type 'xx'", "Conic gradients",
                     "Camera layers", "Video layers", "Text animators", "Text on a path", "Text box wrapping",
                     "Expressions (their static values play)",
                 })
        {
            CollectionAssert.Contains(unsupported.ToList(), feature);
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
        TransformModel transform = Parse(json).Layers[0].Transform;
        Assert.IsNull(transform.Position);
        Assert.AreEqual(50f, transform.PositionX!.EvaluateScalar(5));
        Assert.AreEqual(7f, transform.PositionY!.EvaluateScalar(5));
        Assert.AreEqual(new Vector2(50, 200), transform.Scale!.EvaluateVector(0));
    }

    [TestMethod]
    public void ReadsFontsAndGlyphs()
    {
        string json = AnimationJson(
            """{"ty":5,"ind":1,"ip":0,"op":60,"st":0,"ks":{},"t":{"d":{"k":[{"s":{"t":"A","f":"Sans-Bold","s":50},"t":0}]}}}""", """
            ,"fonts":{"list":[{"fName":"Sans-Bold","fFamily":"Sans","fStyle":"Bold","ascent":72}]},
             "chars":[{"ch":"A","size":100,"style":"Bold","w":60,"fFamily":"Sans","data":{"shapes":[{"ty":"gr","it":[{"ty":"rc","p":{"a":0,"k":[30,-35]},"s":{"a":0,"k":[60,70]}},{"ty":"tr"}]}]}}]
            """);
        CompositionModel model = Parse(json);
        Assert.AreEqual("Sans", model.Fonts[0].Family);
        Assert.AreEqual(72f, model.Fonts[0].Ascent);
        Assert.AreEqual("A", model.Glyphs[0].Character);
        Assert.AreEqual(60f, model.Glyphs[0].Width);
        Assert.AreEqual(1, model.Glyphs[0].Shapes.Length);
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
