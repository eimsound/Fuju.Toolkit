using static Fuju.Lottie.Tests.Fixtures;

namespace Fuju.Lottie.Tests;

[TestClass]
public sealed class EvaluatorTests
{
    private static readonly string Square = Rect(0, 0, 10, 10) + "," + Fill(1, 0, 0);

    /// <summary>The transforms of the layers drawn, in drawing order (the root's first).</summary>
    private static List<Matrix3x2> LayerTransforms(DisplayList list) => [.. Commands(list, DisplayOp.PushLayer).Select(c => c.Transform)];

    // ---- Transforms ----

    [TestMethod]
    public void ATransformMovesTheAnchorScalesRotatesAndPlaces()
    {
        // lottie-spec: translate by −anchor, scale, rotate clockwise, translate by the position.
        string json = AnimationJson(ShapeLayer(Square, """{"a":{"a":0,"k":[10,10]},"p":{"a":0,"k":[50,50]},"s":{"a":0,"k":[200,100]},"r":{"a":0,"k":90}}"""));
        Matrix3x2 m = LayerTransforms(Evaluate(json, 0))[1];
        AreNear(new Vector2(50, 50), Vector2.Transform(new Vector2(10, 10), m), Tolerance, "The anchor lands on the position.");
        AreNear(new Vector2(50, 70), Vector2.Transform(new Vector2(20, 10), m), Tolerance, "+x scaled by 2, then turned to +y (down).");
        AreNear(new Vector2(40, 50), Vector2.Transform(new Vector2(10, 20), m));
    }

    [TestMethod]
    public void SkewSlantsAlongItsAxis()
    {
        // lottie-web's skewFromAxis(−sk, sa): with the axis at 0°, x' = x − y·tan(sk).
        string json = AnimationJson(ShapeLayer(Square, """{"sk":{"a":0,"k":45},"sa":{"a":0,"k":0}}"""));
        Matrix3x2 m = LayerTransforms(Evaluate(json, 0))[1];
        AreNear(new Vector2(-10, 10), Vector2.Transform(new Vector2(0, 10), m));
        AreNear(new Vector2(10, 0), Vector2.Transform(new Vector2(10, 0), m));

        // With the axis at 45°: turned 45° clockwise, slanted, turned back (worked through lottie-web's matrices by hand).
        json = AnimationJson(ShapeLayer(Square, """{"sk":{"a":0,"k":45},"sa":{"a":0,"k":45}}"""));
        m = LayerTransforms(Evaluate(json, 0))[1];
        AreNear(new Vector2(5, 5), Vector2.Transform(new Vector2(10, 0), m));
        AreNear(new Vector2(-5, 15), Vector2.Transform(new Vector2(0, 10), m));
    }

    [TestMethod]
    public void AChildIsPlacedInItsParentsSpace()
    {
        string json = AnimationJson("""
            {"ty":3,"ind":1,"ip":0,"op":60,"st":0,"ks":{"p":{"a":0,"k":[100,100]},"r":{"a":0,"k":90}}},
            {"ty":3,"ind":2,"parent":1,"ip":0,"op":60,"st":0,"ks":{"p":{"a":0,"k":[0,20]},"s":{"a":0,"k":[50,50]}}},
            """ + ShapeLayer(Square, """{"p":{"a":0,"k":[10,0]}}""", ""","parent":2""", index: 3));
        List<Matrix3x2> transforms = LayerTransforms(Evaluate(json, 0));
        Assert.AreEqual(2, transforms.Count, "Null layers draw nothing.");

        // (0, 0) in the shape layer: (10, 0) in layer 2, halved to (5, 0) and moved to (5, 20) in layer 1, turned to (−20, 5), placed at (80, 105).
        AreNear(new Vector2(80, 105), Vector2.Transform(Vector2.Zero, transforms[1]));
    }

    [TestMethod]
    public void AutoOrientTurnsTheLayerAlongItsPath()
    {
        string json = AnimationJson(ShapeLayer(Square, """{"p":{"a":1,"k":[{"t":0,"s":[0,0],"o":{"x":0,"y":0},"i":{"x":1,"y":1}},{"t":10,"s":[0,100]}]}}""", ""","ao":1"""));
        Matrix3x2 m = LayerTransforms(Evaluate(json, 5))[1];
        AreNear(new Vector2(0, 60), Vector2.Transform(new Vector2(10, 0), m), Tolerance, "Moving down, +x points down.");
    }

    // ---- Time ----

    [TestMethod]
    public void ALayerShowsFromItsInPointToBeforeItsOutPoint()
    {
        string json = AnimationJson("""{"ty":4,"ind":1,"ip":10,"op":20,"st":0,"ks":{},"shapes":[""" + Square + "]}");
        Assert.AreEqual(0, Commands(Evaluate(json, 9.9), DisplayOp.FillPath).Count);
        Assert.AreEqual(1, Commands(Evaluate(json, 10), DisplayOp.FillPath).Count);
        Assert.AreEqual(1, Commands(Evaluate(json, 19.9), DisplayOp.FillPath).Count);
        Assert.AreEqual(0, Commands(Evaluate(json, 20), DisplayOp.FillPath).Count);
    }

    [TestMethod]
    public void ALayersOwnPropertiesRunOnItsCompositionsTime()
    {
        // lottie-web's getValueAtCurrentTime takes st from the time and from the keyframes alike, and sr only slows what
        // is inside a precomposition: at frame 10 the position is its value at frame 10 whatever st and sr.
        string json = AnimationJson("""
            {"ty":4,"ind":1,"ip":0,"op":60,"st":10,"sr":2,"ks":{"p":{"a":1,"k":[{"t":0,"s":[0,0],"o":{"x":0,"y":0},"i":{"x":1,"y":1}},{"t":20,"s":[100,0]}]}},"shapes":[
            """ + Square + "]}");
        AreNear(new Vector2(50, 0), LayerTransforms(Evaluate(json, 10))[1].Translation);
        AreNear(new Vector2(100, 0), LayerTransforms(Evaluate(json, 30))[1].Translation);
    }

    [TestMethod]
    public void APrecompositionPlaysAtItsTimeRemap()
    {
        string inner = ShapeLayer(Square, """{"p":{"a":1,"k":[{"t":0,"s":[0,0],"o":{"x":0,"y":0},"i":{"x":1,"y":1}},{"t":30,"s":[30,0]}]}}""");
        string assets = $$""","assets":[{"id":"inner","layers":[{{inner}}]}]""";

        // Without a remap the precomposition's time is the layer's: frame 12 shows its frame 12 (st 0).
        string plain = AnimationJson("""{"ty":0,"ind":1,"refId":"inner","w":100,"h":100,"ip":0,"op":60,"st":0,"ks":{}}""", assets);
        List<Matrix3x2> transforms = LayerTransforms(Evaluate(plain, 12));
        Assert.AreEqual(3, transforms.Count, "The root, the precomposition layer and its layer.");
        AreNear(new Vector2(12, 0), transforms[2].Translation);

        // A start time delays it.
        string delayed = AnimationJson("""{"ty":0,"ind":1,"refId":"inner","w":100,"h":100,"ip":0,"op":60,"st":5,"ks":{}}""", assets);
        AreNear(new Vector2(7, 0), LayerTransforms(Evaluate(delayed, 12))[2].Translation);

        // A time remap of half a second shows frame 15 whatever the time.
        string remapped = AnimationJson("""{"ty":0,"ind":1,"refId":"inner","w":100,"h":100,"ip":0,"op":60,"st":0,"ks":{},"tm":{"a":0,"k":0.5}}""", assets);
        AreNear(new Vector2(15, 0), LayerTransforms(Evaluate(remapped, 40))[2].Translation);

        DisplayCommand layer = Commands(Evaluate(remapped, 40), DisplayOp.PushLayer)[1];
        Assert.IsTrue(layer.Clips, "A precomposition clips to its size.");
        Assert.AreEqual(new Vector2(100, 100), layer.Size);
    }

    [TestMethod]
    public void APrecompositionThatContainsItselfStops()
    {
        string json = AnimationJson("""{"ty":0,"ind":1,"refId":"loop","w":100,"h":100,"ip":0,"op":60,"st":0,"ks":{}}""",
            ""","assets":[{"id":"loop","layers":[{"ty":0,"ind":1,"refId":"loop","w":100,"h":100,"ip":0,"op":60,"st":0,"ks":{}}]}]""");
        DisplayList list = Evaluate(json, 0);
        Assert.IsTrue(list.CommandCount < 10);
    }

    // ---- Layers ----

    [TestMethod]
    public void LayersDrawFromTheLastToTheFirst()
    {
        string json = AnimationJson(ShapeLayer(Rect(0, 0, 10, 10) + "," + Fill(1, 0, 0), index: 1) + "," +
            ShapeLayer(Rect(0, 0, 10, 10) + "," + Fill(0, 0, 1), index: 2));
        DisplayList list = Evaluate(json, 0);
        List<DisplayCommand> fills = Commands(list, DisplayOp.FillPath);
        Assert.AreEqual(new Vector4(0, 0, 1, 1), list.Paints[fills[0].Paint].Color, "The last layer is at the bottom.");
        Assert.AreEqual(new Vector4(1, 0, 0, 1), list.Paints[fills[1].Paint].Color);
        Assert.AreEqual("PushLayer PushLayer FillPath PopLayer PushLayer FillPath PopLayer PopLayer", Ops(list));
        DisplayCommand root = list.Commands[0];
        Assert.IsTrue(root.Clips);
        Assert.AreEqual(new Vector2(100, 100), root.Size);
    }

    [TestMethod]
    public void HiddenLayersAreNotDrawnButStillParent()
    {
        string json = AnimationJson(
            ShapeLayer(Square, """{"p":{"a":0,"k":[30,0]}}""", ""","hd":true""", index: 1) + "," +
            ShapeLayer(Square, "{}", ""","parent":1""", index: 2));
        List<Matrix3x2> transforms = LayerTransforms(Evaluate(json, 0));
        Assert.AreEqual(2, transforms.Count);
        AreNear(new Vector2(30, 0), transforms[1].Translation);
    }

    [TestMethod]
    public void LayerOpacityAndBlendModeAreTheLayers()
    {
        string json = AnimationJson(ShapeLayer(Square, """{"o":{"a":0,"k":40}}""", ""","bm":15"""));
        DisplayCommand layer = Commands(Evaluate(json, 0), DisplayOp.PushLayer)[1];
        AreNear(0.4f, layer.Opacity);
        Assert.AreEqual(BlendKind.Luminosity, layer.Blend);
    }

    [TestMethod]
    public void ASolidIsARectangleOfItsSizeAndColour()
    {
        string json = AnimationJson("""{"ty":1,"ind":1,"ip":0,"op":60,"st":0,"ks":{},"sw":40,"sh":30,"sc":"#00ff00"}""");
        DisplayList list = Evaluate(json, 0);
        DisplayCommand fill = Commands(list, DisplayOp.FillPath)[0];
        Assert.AreEqual(new Vector4(0, 1, 0, 1), list.Paints[fill.Paint].Color);
        Vector2[] vertices = Vertices(list, fill.Path);
        CollectionAssert.AreEqual(new Vector2[] { new(0, 0), new(40, 0), new(40, 30), new(0, 30), new(0, 0) }, vertices);
    }

    [TestMethod]
    public void AnImageLayerDrawsItsAsset()
    {
        string json = AnimationJson("""{"ty":2,"ind":1,"refId":"img","ip":0,"op":60,"st":0,"ks":{}}""",
            ""","assets":[{"id":"img","w":64,"h":32,"u":"images/","p":"a.png","e":0}]""");
        DisplayCommand image = Commands(Evaluate(json, 0), DisplayOp.DrawImage)[0];
        Assert.AreEqual(0, image.Image);
        Assert.AreEqual(new Vector2(64, 32), image.Size);
    }

    // ---- Mattes and masks ----

    [TestMethod]
    public void ATrackMatteWrapsItsSourceAndTheLayerItMattes()
    {
        string json = AnimationJson(
            ShapeLayer(Rect(0, 0, 10, 10) + "," + Fill(1, 1, 1), extra: ""","td":1""", index: 1) + "," +
            ShapeLayer(Rect(0, 0, 50, 50) + "," + Fill(1, 0, 0), extra: ""","tt":3""", index: 2));
        DisplayList list = Evaluate(json, 0);
        Assert.AreEqual("PushLayer PushMatte PushLayer FillPath PopLayer MatteContent PushLayer FillPath PopLayer PopMatte PopLayer", Ops(list));
        Assert.AreEqual(MatteMode.Luma, list.Commands[1].Matte);
        List<DisplayCommand> fills = Commands(list, DisplayOp.FillPath);
        Assert.AreEqual(new Vector4(1, 1, 1, 1), list.Paints[fills[0].Paint].Color, "The source first.");
    }

    [TestMethod]
    public void ATrackMatteNamedByIndexMayBeAnywhereAndHidden()
    {
        string json = AnimationJson(
            ShapeLayer(Rect(0, 0, 10, 10) + "," + Fill(1, 1, 1), extra: ""","td":1,"hd":true""", index: 7) + "," +
            ShapeLayer(Rect(0, 0, 50, 50) + "," + Fill(1, 0, 0), index: 2) + "," +
            ShapeLayer(Rect(0, 0, 50, 50) + "," + Fill(0, 0, 1), extra: ""","tt":1,"tp":7""", index: 3));
        DisplayList list = Evaluate(json, 0);
        Assert.AreEqual("PushLayer PushMatte PushLayer FillPath PopLayer MatteContent PushLayer FillPath PopLayer PopMatte PushLayer FillPath PopLayer PopLayer", Ops(list));
    }

    [TestMethod]
    public void MasksGoWithTheirLayer()
    {
        string mask = """{"mode":"%M","inv":%I,"o":{"a":0,"k":50},"f":{"a":0,"k":[3,3]},"pt":{"a":0,"k":{"c":true,"v":[[0,0],[20,0],[20,20],[0,20]],"i":[[0,0],[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0],[0,0]]}}}""";
        string masks = mask.Replace("%M", "a").Replace("%I", "false") + "," + mask.Replace("%M", "s").Replace("%I", "true") + "," + mask.Replace("%M", "n").Replace("%I", "false");
        string json = AnimationJson(ShapeLayer(Square, extra: $$""","hasMask":true,"masksProperties":[{{masks}}]"""));
        DisplayList list = Evaluate(json, 0);
        DisplayCommand layer = Commands(list, DisplayOp.PushLayer)[1];
        Assert.AreEqual(2, layer.MaskCount, "A mask of mode none is not drawn.");
        DisplayMask first = list.Masks[layer.MaskStart];
        DisplayMask second = list.Masks[layer.MaskStart + 1];
        Assert.AreEqual(MaskMode.Add, first.Mode);
        Assert.IsFalse(first.Inverted);
        AreNear(0.5f, first.Opacity);
        Assert.AreEqual(new Vector2(3, 3), first.Feather);
        Assert.AreEqual(MaskMode.Subtract, second.Mode);
        Assert.IsTrue(second.Inverted);
        CollectionAssert.AreEqual(new Vector2[] { new(0, 0), new(20, 0), new(20, 20), new(0, 20), new(0, 0) }, Vertices(list, first.Path));
    }

    [TestMethod]
    public void MaskExpansionGrowsTheMask()
    {
        string json = AnimationJson(ShapeLayer(Square, extra: """
            ,"hasMask":true,"masksProperties":[{"mode":"a","x":{"a":0,"k":5},"pt":{"a":0,"k":{"c":true,"v":[[20,0],[20,20],[0,20],[0,0]],"i":[[0,0],[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0],[0,0]]}}}]
            """));
        DisplayList list = Evaluate(json, 0);
        DisplayMask mask = list.Masks[0];
        Vector2[] points = Contours(list, mask.Path)[0];
        Assert.AreEqual(-5f, points.Min(p => p.X), 1e-3f);
        Assert.AreEqual(25f, points.Max(p => p.Y), 1e-3f);
    }

    // ---- Shapes ----

    [TestMethod]
    public void APaintPaintsTheShapesBeforeItAndLaterItemsAreBeneath()
    {
        string shapes = $"{Rect(0, 0, 10, 10)},{Fill(1, 0, 0)},{Rect(50, 50, 10, 10)},{Fill(0, 0, 1, 50)}";
        DisplayList list = Evaluate(AnimationJson(ShapeLayer(shapes)), 0);
        List<DisplayCommand> fills = Commands(list, DisplayOp.FillPath);
        Assert.AreEqual(2, fills.Count);
        DisplayPaint blue = list.Paints[fills[0].Paint];
        Assert.AreEqual(new Vector4(0, 0, 1, 1), blue.Color, "The last paint is drawn first, beneath.");
        AreNear(0.5f, blue.Opacity);
        Assert.AreEqual(2, list.Paths[fills[0].Path].ContourCount, "It paints both shapes before it.");
        Assert.AreEqual(1, list.Paths[fills[1].Path].ContourCount);
    }

    [TestMethod]
    public void AGroupsTransformIsBakedIntoTheShapesAPaintOutsideItPaints()
    {
        string transform = """{"ty":"tr","p":{"a":0,"k":[100,0]},"s":{"a":0,"k":[200,200]},"o":{"a":0,"k":50}}""";
        string shapes = $"{Group(Rect(0, 0, 10, 10), transform)},{Fill(1, 0, 0)}";
        DisplayList list = Evaluate(AnimationJson(ShapeLayer(shapes)), 0);
        Assert.AreEqual("PushLayer PushLayer FillPath PopLayer PopLayer", Ops(list), "A group with no paint of its own is no node.");
        Vector2[] vertices = Vertices(list, Commands(list, DisplayOp.FillPath)[0].Path);
        AreNear(new Vector2(110, -10), vertices[0]);
        AreNear(new Vector2(110, 10), vertices[1]);
    }

    [TestMethod]
    public void AGroupWithItsOwnPaintIsAGroupNode()
    {
        string transform = """{"ty":"tr","p":{"a":0,"k":[100,0]},"o":{"a":0,"k":50}}""";
        string shapes = Group($"{Rect(0, 0, 10, 10)},{Fill(1, 0, 0)}", transform);
        DisplayList list = Evaluate(AnimationJson(ShapeLayer(shapes)), 0);
        Assert.AreEqual("PushLayer PushLayer PushGroup FillPath PopGroup PopLayer PopLayer", Ops(list));
        DisplayCommand group = Commands(list, DisplayOp.PushGroup)[0];
        AreNear(0.5f, group.Opacity);
        AreNear(new Vector2(100, 0), group.Transform.Translation);
        AreNear(new Vector2(5, -5), Vertices(list, Commands(list, DisplayOp.FillPath)[0].Path)[0], Tolerance, "In the group's own coordinates.");
    }

    [TestMethod]
    public void HiddenShapesAreLeftOut()
    {
        string shapes = """{"ty":"rc","hd":true,"p":{"a":0,"k":[0,0]},"s":{"a":0,"k":[10,10]}},""" + Rect(50, 50, 10, 10) + "," + Fill(1, 0, 0);
        DisplayList list = Evaluate(AnimationJson(ShapeLayer(shapes)), 0);
        Assert.AreEqual(1, list.Paths[Commands(list, DisplayOp.FillPath)[0].Path].ContourCount);
    }

    [TestMethod]
    public void StrokesCarryTheirStyleAndDashes()
    {
        string stroke = """
            {"ty":"st","c":{"a":0,"k":[0,1,0,1]},"o":{"a":0,"k":100},"w":{"a":0,"k":4},"lc":3,"lj":3,"ml":7,
             "d":[{"n":"d","v":{"a":0,"k":10}},{"n":"g","v":{"a":0,"k":5}},{"n":"o","v":{"a":0,"k":3}}]}
            """;
        DisplayList list = Evaluate(AnimationJson(ShapeLayer($"{Rect(0, 0, 10, 10)},{stroke}")), 0);
        DisplayCommand command = Commands(list, DisplayOp.StrokePath)[0];
        DisplayStroke style = list.Strokes[command.Stroke];
        Assert.AreEqual(4f, style.Width);
        Assert.AreEqual(LineCap.Square, style.Cap);
        Assert.AreEqual(LineJoin.Bevel, style.Join);
        Assert.AreEqual(7f, style.MiterLimit);
        CollectionAssert.AreEqual(new float[] { 10, 5 }, list.Dashes.Slice(style.DashStart, style.DashCount).ToArray());
        Assert.AreEqual(3f, style.DashOffset);

        string odd = """{"ty":"st","c":{"a":0,"k":[0,1,0,1]},"o":{"a":0,"k":100},"w":{"a":0,"k":4},"d":[{"n":"d","v":{"a":0,"k":10}}]}""";
        list = Evaluate(AnimationJson(ShapeLayer($"{Rect(0, 0, 10, 10)},{odd}")), 0);
        style = list.Strokes[Commands(list, DisplayOp.StrokePath)[0].Stroke];
        CollectionAssert.AreEqual(new float[] { 10, 10 }, list.Dashes.Slice(style.DashStart, style.DashCount).ToArray(), "An odd count repeats.");

        string zero = """{"ty":"st","c":{"a":0,"k":[0,1,0,1]},"o":{"a":0,"k":100},"w":{"a":0,"k":4},"d":[{"n":"d","v":{"a":0,"k":0}},{"n":"g","v":{"a":0,"k":0}}]}""";
        list = Evaluate(AnimationJson(ShapeLayer($"{Rect(0, 0, 10, 10)},{zero}")), 0);
        Assert.AreEqual(0, list.Strokes[Commands(list, DisplayOp.StrokePath)[0].Stroke].DashCount, "All zero: solid.");
    }

    [TestMethod]
    public void GradientsMergeColourAndOpacityStops()
    {
        // Colour stops red at 0 and blue at 1; opacity 1 at 0 and 0.5 at 0.5.
        string gradient = """
            {"ty":"gf","t":1,"s":{"a":0,"k":[0,0]},"e":{"a":0,"k":[100,0]},"g":{"p":2,"k":{"a":0,"k":[0,1,0,0,1,0,0,1,0,1,0.5,0.5]}},"o":{"a":0,"k":100},"r":1}
            """;
        DisplayList list = Evaluate(AnimationJson(ShapeLayer($"{Rect(0, 0, 10, 10)},{gradient}")), 0);
        DisplayPaint paint = list.Paints[Commands(list, DisplayOp.FillPath)[0].Paint];
        Assert.AreEqual(PaintKind.LinearGradient, paint.Kind);
        Assert.AreEqual(new Vector2(100, 0), paint.End);
        DisplayStop[] stops = list.Stops.Slice(paint.StopStart, paint.StopCount).ToArray();
        Assert.AreEqual(3, stops.Length);
        Assert.AreEqual(0f, stops[0].Offset);
        Assert.AreEqual(new Vector4(1, 0, 0, 1), stops[0].Color);
        Assert.AreEqual(0.5f, stops[1].Offset);
        AreNear(new Vector2(0.5f, 0), new Vector2(stops[1].Color.X, stops[1].Color.Y));
        AreNear(0.5f, stops[1].Color.Z);
        AreNear(0.5f, stops[1].Color.W);
        Assert.AreEqual(new Vector4(0, 0, 1, 0.5f), stops[2].Color, "Past the last opacity stop, its opacity.");
    }

    [TestMethod]
    public void ARadialGradientsFocalPointIsItsHighlight()
    {
        // lottie-web: the focal point is the highlight length (percent of the radius) along the angle from the centre to the end, plus the highlight angle.
        string gradient = """
            {"ty":"gf","t":2,"s":{"a":0,"k":[0,0]},"e":{"a":0,"k":[100,0]},"h":{"a":0,"k":50},"a":{"a":0,"k":90},"g":{"p":2,"k":{"a":0,"k":[0,1,1,1,1,0,0,0]}},"o":{"a":0,"k":100},"r":1}
            """;
        DisplayList list = Evaluate(AnimationJson(ShapeLayer($"{Rect(0, 0, 10, 10)},{gradient}")), 0);
        DisplayPaint paint = list.Paints[Commands(list, DisplayOp.FillPath)[0].Paint];
        Assert.AreEqual(PaintKind.RadialGradient, paint.Kind);
        Assert.AreEqual(100f, paint.Radius);
        AreNear(new Vector2(0, 50), paint.Focal);
    }

    [TestMethod]
    public void ARepeaterCopiesWhatComesBeforeItWithItsTransformAndOpacity()
    {
        string repeater = """{"ty":"rp","c":{"a":0,"k":3},"o":{"a":0,"k":0},"m":1,"tr":{"ty":"tr","p":{"a":0,"k":[10,0]},"so":{"a":0,"k":100},"eo":{"a":0,"k":50}}}""";
        DisplayList list = Evaluate(AnimationJson(ShapeLayer($"{Rect(0, 0, 4, 4)},{Fill(1, 0, 0)},{repeater}")), 0);
        List<DisplayCommand> copies = Commands(list, DisplayOp.PushGroup);
        Assert.AreEqual(3, copies.Count);

        // Composite above: the first copy on top, so drawn last; opacity from 100% on the first to 50% on the last.
        AreNear(new Vector2(20, 0), copies[0].Transform.Translation);
        AreNear(0.5f, copies[0].Opacity);
        AreNear(new Vector2(10, 0), copies[1].Transform.Translation);
        AreNear(0.75f, copies[1].Opacity);
        AreNear(Vector2.Zero, copies[2].Transform.Translation);
        AreNear(1f, copies[2].Opacity);

        string below = repeater.Replace("\"m\":1", "\"m\":2");
        copies = Commands(Evaluate(AnimationJson(ShapeLayer($"{Rect(0, 0, 4, 4)},{Fill(1, 0, 0)},{below}")), 0), DisplayOp.PushGroup);
        AreNear(Vector2.Zero, copies[0].Transform.Translation, Tolerance, "Composite below: the last copy on top.");
        AreNear(new Vector2(20, 0), copies[2].Transform.Translation);
    }

    [TestMethod]
    public void RepeaterCopiesTurnAndScaleAboutTheAnchorWithTheOffset()
    {
        // lottie-web's RepeaterModifier: copy i is turned by r·(i + offset) and scaled by s^(i + offset) about the anchor, then moved by p·(i + offset).
        var transform = new TransformModel
        {
            Anchor = new Animation.AnimatedProperty([10, 0]),
            Position = new Animation.AnimatedProperty([5, 0]),
            Scale = new Animation.AnimatedProperty([200, 200]),
            Rotation = new Animation.AnimatedProperty([90]),
        };
        Matrix3x2 m = LottieEvaluator.RepeaterMatrix(transform, 0, 1, 1);

        // (20, 0) is 10 right of the anchor: turned 180°, 10 left; scaled 4×, 40 left: (−30, 0); moved by 10: (−20, 0).
        AreNear(new Vector2(-20, 0), Vector2.Transform(new Vector2(20, 0), m));
        // Half a copy of offset: turned 45°, scaled by 1 + (2 − 1) × 0.5 = 1.5 about the anchor, moved by half the position.
        Matrix3x2 half = LottieEvaluator.RepeaterMatrix(transform, 0, 0, 0.5f);
        float d = 15 / MathF.Sqrt(2);
        AreNear(new Vector2(10 + d + 2.5f, d), Vector2.Transform(new Vector2(20, 0), half));
    }

    [TestMethod]
    public void MergePathsTakesTheShapesOutOfThePaintsBeforeIt()
    {
        // As After Effects and lottie-android: the fill before the merge has nothing left to paint; the one after paints the union.
        string shapes = $"{Rect(5, 5, 10, 10)},{Fill(1, 0, 0)},{Rect(10, 10, 10, 10)},{{\"ty\":\"mm\",\"mm\":2}},{Fill(0, 0, 1)}";
        DisplayList list = Evaluate(AnimationJson(ShapeLayer(shapes)), 0);
        List<DisplayCommand> fills = Commands(list, DisplayOp.FillPath);
        Assert.AreEqual(1, fills.Count);
        Assert.AreEqual(new Vector4(0, 0, 1, 1), list.Paints[fills[0].Paint].Color);
        Vector2[] vertices = Vertices(list, fills[0].Path);
        Assert.AreEqual(9, vertices.Length, "An L-shaped octagon, closed.");
    }

    [TestMethod]
    public void ModifiersApplyToTheShapesOfTheirScopeBeforeAnyPaints()
    {
        string trim = """{"ty":"tm","s":{"a":0,"k":0},"e":{"a":0,"k":50},"o":{"a":0,"k":0},"m":1}""";
        string stroke = """{"ty":"st","c":{"a":0,"k":[0,0,0,1]},"o":{"a":0,"k":100},"w":{"a":0,"k":1}}""";
        string shapes = $"{Group($"{Polygon(0, 0, 100, 0)},{stroke}")},{trim}";
        DisplayList list = Evaluate(AnimationJson(ShapeLayer(shapes)), 0);
        Vector2[] vertices = Vertices(list, Commands(list, DisplayOp.StrokePath)[0].Path);
        AreNear(new Vector2(0, 0), vertices[0]);
        AreNear(new Vector2(100, 0), vertices[^1], Tolerance, "Half of the closed line there and back is the way there.");
        Assert.IsFalse(list.Contours[list.Paths[Commands(list, DisplayOp.StrokePath)[0].Path].ContourStart].Closed);
    }

    // ---- Text ----

    [TestMethod]
    public void TextWithGlyphsIsFilledOutlinesAndWithoutIsLeftToTheRenderer()
    {
        string fonts = """
            ,"fonts":{"list":[{"fName":"Sans-Bold","fFamily":"Sans","fStyle":"Bold","ascent":72}]},
             "chars":[{"ch":"A","size":100,"style":"Bold","w":60,"fFamily":"Sans","data":{"shapes":[{"ty":"gr","it":[{"ty":"rc","p":{"a":0,"k":[30,-35]},"s":{"a":0,"k":[60,70]}},{"ty":"tr"}]}]}}]
            """;
        string layer = """{"ty":5,"ind":1,"ip":0,"op":60,"st":0,"ks":{},"t":{"d":{"k":[{"s":{"t":"AA","f":"Sans-Bold","s":50,"fc":[1,0,0],"tr":0,"lh":60},"t":0}]}}}""";
        DisplayList list = Evaluate(AnimationJson(layer, fonts), 0);
        DisplayCommand fill = Commands(list, DisplayOp.FillPath)[0];
        Assert.AreEqual(new Vector4(1, 0, 0, 1), list.Paints[fill.Paint].Color);
        List<Vector2[]> glyphs = Contours(list, fill.Path);
        Assert.AreEqual(2, glyphs.Count);
        AreNear(new Vector2(30, -35), glyphs[0][0], Tolerance, "Size 50 is half the glyphs' 100: (60, −70) to (30, −35).");
        AreNear(new Vector2(60, -35), glyphs[1][0], Tolerance, "The second glyph after the first's width.");

        string system = layer.Replace("Sans-Bold", "Serif");
        list = Evaluate(AnimationJson(system, fonts), 0);
        DisplayCommand text = Commands(list, DisplayOp.DrawText)[0];
        Assert.AreEqual("AA", list.Texts[text.Text].Document.Text);
    }
}
