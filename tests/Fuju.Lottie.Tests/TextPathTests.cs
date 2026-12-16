using static Fuju.Lottie.Tests.Fixtures;

namespace Fuju.Lottie.Tests;

[TestClass]
public sealed class TextPathTests
{
    private const string Corner = """{"c":false,"v":[[10,30],[50,30],[50,70]],"i":[[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0]]}""";

    private static string Layer(string options, string shape = Corner) => """
        {"ty":5,"ind":1,"ip":0,"op":60,"st":0,"ks":{},
         "masksProperties":[{"mode":"n","pt":{"k":
        """ + shape + """
         }}],"t":{"d":{"k":[{"s":{"t":"AA","f":"Sans","s":20,"fc":[1,0,0]},"t":0}]},"p":
        """ + options + "}}";

    private static TextPath PathAt(string options, double frame = 0, string shape = Corner)
    {
        DisplayList list = Evaluate(AnimationJson(Layer(options, shape)), frame);
        Assert.AreEqual(0, list.Masks.Length);
        TextPath? path = list.Texts[0].Path;
        Assert.IsNotNull(path);
        return path;
    }

    [TestMethod]
    public void TheFirstMarginAnimatesAroundACornerAndThePerpendicularSwitchTurnsTheGlyph()
    {
        const string options = """
            {"m":0,"f":{"a":1,"k":[{"t":0,"s":[10],"o":{"x":0,"y":0},"i":{"x":1,"y":1}},{"t":10,"s":[70]}]},
             "p":{"k":1},"r":false}
            """;
        Matrix3x2 At(double frame) => PathAt(options, frame).Layout(TextJustify.Left, 20, 2, 10, 10).At(0, 5);
        AreNear(new Vector2(25, 30), At(0).Translation);
        AreNear(new Vector2(50, 35), At(5).Translation);
        AreNear(Vector2.UnitY, Vector2.TransformNormal(Vector2.UnitX, At(5)));
        Matrix3x2 upright = PathAt("""{"m":0,"r":true,"p":0}""").Layout(TextJustify.Left, 20, 2, 10, 10).At(0, 5);
        AreNear(new Vector2(50, 65), upright.Translation);
        AreNear(Vector2.UnitX, Vector2.TransformNormal(Vector2.UnitX, upright));
    }

    [TestMethod]
    public void AClosedPathWrapsAndAnOpenPathContinuesAlongItsEndTangents()
    {
        TextPath.Line line = PathAt("""{"m":0}""").Layout(TextJustify.Left, 20, 2, 10, 10);
        AreNear(new Vector2(0, 30), line.At(0, -10).Translation);
        AreNear(new Vector2(50, 80), line.At(1, 90).Translation);
        const string square = """{"c":true,"v":[[0,0],[10,0],[10,10],[0,10]],"i":[[0,0],[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0],[0,0]]}""";
        TextPath.Line wrapped = PathAt("""{"m":0}""", shape: square).Layout(TextJustify.Left, 20, 2, 10, 10);
        AreNear(new Vector2(0, 3), wrapped.At(0, -43).Translation);
        AreNear(new Vector2(4, 0), wrapped.At(1, 84).Translation);
    }

    [TestMethod]
    public void MarginsRespectJustificationAndForcedAlignmentSpacesTheCentres()
    {
        TextPath path = PathAt("""{"m":0,"f":4,"l":{"k":-6}}""");
        AreNear(new Vector2(50, 49), path.Layout(TextJustify.Right, 20, 2, 10, 10).At(0, 5).Translation);
        AreNear(new Vector2(43, 30), path.Layout(TextJustify.Center, 20, 2, 10, 10).At(0, 5).Translation);
        TextPath forced = PathAt("""{"m":0,"a":{"k":1},"f":4}""");
        TextPath.Line line = forced.Layout(TextJustify.Left, 30, 3, 10, 10);
        AreNear(new Vector2(19, 30), line.At(0, 5).Translation);
        AreNear(new Vector2(50, 32), line.At(1, 15).Translation);
        AreNear(new Vector2(50, 65), line.At(2, 25).Translation);
        AreNear(new Vector2(19, 30), forced.Layout(TextJustify.Left, 10, 1, 10, 10).At(0, 5).Translation);
    }

    [TestMethod]
    public void ABezierIsMeasuredByArcLength()
    {
        const string arch = """{"c":false,"v":[[0,0],[80,0]],"i":[[0,0],[0,80]],"o":[[0,80],[0,0]]}""";
        TextPath path = PathAt("""{"m":0,"p":1}""", shape: arch);
        Assert.AreEqual(160f, path.Length, Tolerance);
        Matrix3x2 halfway = path.Layout(TextJustify.Center, 10, 1, 10, 10).At(0, 5);
        AreNear(new Vector2(40, 60), halfway.Translation);
        AreNear(Vector2.UnitX, Vector2.TransformNormal(Vector2.UnitX, halfway));
    }

    [TestMethod]
    public void EmbeddedGlyphOutlinesTurnAtTheirCentres()
    {
        const string fonts = """
            ,"fonts":{"list":[{"fName":"Sans","fFamily":"Sans","fStyle":"Bold"}]},
             "chars":[{"ch":"A","size":100,"style":"Bold","w":50,"fFamily":"Sans","data":{"shapes":[
               {"ty":"gr","it":[{"ty":"rc","p":{"k":[25,-25]},"s":{"k":[50,50]}},{"ty":"tr"}]}]}}]
            """;
        DisplayList list = Evaluate(AnimationJson(Layer("""{"m":0,"p":1,"f":30}"""), fonts), 0);
        List<Vector2[]> glyphs = Contours(list, Commands(list, DisplayOp.FillPath).Single().Path);
        Assert.HasCount(2, glyphs);
        AreNear(new Vector2(50, 20), glyphs[0][0]);
        AreNear(new Vector2(60, 40), glyphs[1][0]);
    }

    [TestMethod]
    public void MissingOrEmptyMasksKeepTheOrdinaryBaseline()
    {
        Assert.IsNull(Evaluate(AnimationJson(Layer("""{"m":7}""")), 0).Texts[0].Path);
        Assert.IsNull(Evaluate(AnimationJson(Layer("""{"m":0}""", """{"v":[[2,2],[2,2]],"i":[[0,0],[0,0]],"o":[[0,0],[0,0]]}""")), 0).Texts[0].Path);
    }
}
