using Fuju.Testing;
using static Fuju.Lottie.Tests.Fixtures;

namespace Fuju.Lottie.Tests;

[TestClass]
public sealed class AllocationTests
{
    /// <summary>Every kind of layer, shape, paint and modifier the evaluator plays, most of them animated.</summary>
    private static string Everything()
    {
        string moving = """{"a":1,"k":[{"t":0,"s":[20,20],"o":{"x":0.4,"y":0},"i":{"x":0.6,"y":1},"to":[10,0],"ti":[-10,0]},{"t":30,"s":[80,60],"h":1},{"t":40,"s":[50,50]}]}""";
        string shapes = """
            {"ty":"gr","it":[
              {"ty":"rc","p":{"a":0,"k":[0,0]},"s":{"a":1,"k":[{"t":0,"s":[20,20],"o":{"x":[0.2,0.3],"y":[0,0]},"i":{"x":[0.8,0.7],"y":[1,1]}},{"t":59,"s":[40,10]}]},"r":{"a":0,"k":3}},
              {"ty":"el","p":{"a":0,"k":[10,10]},"s":{"a":0,"k":[20,20]},"d":3},
              {"ty":"sr","sy":1,"p":{"a":0,"k":[30,0]},"pt":{"a":0,"k":5},"r":{"a":1,"k":[{"t":0,"s":[0]},{"t":59,"s":[360]}]},"ir":{"a":0,"k":4},"is":{"a":0,"k":20},"or":{"a":0,"k":10},"os":{"a":0,"k":30}},
              {"ty":"sh","ks":{"a":1,"k":[{"t":0,"s":[{"c":true,"v":[[0,0],[10,0],[10,10]],"i":[[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0]]}],"o":{"x":0,"y":0},"i":{"x":1,"y":1}},{"t":59,"s":[{"c":true,"v":[[0,0],[20,0],[20,20],[0,20]],"i":[[0,0],[-3,0],[0,0],[0,0]],"o":[[0,0],[3,0],[0,0],[0,0]]}]}]}},
              {"ty":"tm","s":{"a":1,"k":[{"t":0,"s":[0]},{"t":59,"s":[60]}]},"e":{"a":0,"k":90},"o":{"a":1,"k":[{"t":0,"s":[0]},{"t":59,"s":[300]}]},"m":1},
              {"ty":"rd","r":{"a":0,"k":2}},
              {"ty":"pb","a":{"a":1,"k":[{"t":0,"s":[-20]},{"t":59,"s":[20]}]}},
              {"ty":"zz","s":{"a":0,"k":2},"r":{"a":0,"k":2},"pt":{"a":0,"k":2}},
              {"ty":"tw","a":{"a":0,"k":30},"c":{"a":0,"k":[5,5]}},
              {"ty":"op","a":{"a":1,"k":[{"t":0,"s":[1]},{"t":59,"s":[-1]}]},"lj":1,"ml":{"a":0,"k":4}},
              {"ty":"fl","c":{"a":1,"k":[{"t":0,"s":[1,0,0,1]},{"t":59,"s":[0,0,1,1]}]},"o":{"a":0,"k":80},"r":2},
              {"ty":"st","c":{"a":0,"k":[0,0,0,1]},"o":{"a":0,"k":100},"w":{"a":0,"k":2},"lc":2,"lj":2,"d":[{"n":"d","v":{"a":0,"k":3}},{"n":"g","v":{"a":0,"k":2}},{"n":"o","v":{"a":1,"k":[{"t":0,"s":[0]},{"t":59,"s":[10]}]}}]},
              {"ty":"tr","p":{"a":0,"k":[10,10]},"r":{"a":1,"k":[{"t":0,"s":[0]},{"t":59,"s":[90]}]},"o":{"a":0,"k":90}}
            ]},
            {"ty":"gr","it":[
              {"ty":"rc","p":{"a":0,"k":[0,0]},"s":{"a":0,"k":[30,30]}},
              {"ty":"el","p":{"a":1,"k":[{"t":0,"s":[10,10]},{"t":59,"s":[-10,20]}]},"s":{"a":0,"k":[30,30]}},
              {"ty":"mm","mm":3},
              {"ty":"fl","c":{"a":0,"k":[0,1,0,1]},"o":{"a":0,"k":100}},
              {"ty":"tr"}
            ]},
            {"ty":"rc","p":{"a":0,"k":[40,0]},"s":{"a":0,"k":[30,30]}},
            {"ty":"rc","p":{"a":0,"k":[50,10]},"s":{"a":0,"k":[30,30]}},
            {"ty":"tm","s":{"a":0,"k":10},"e":{"a":0,"k":80},"o":{"a":0,"k":0},"m":2},
            {"ty":"gf","t":2,"s":{"a":0,"k":[0,0]},"e":{"a":0,"k":[30,0]},"h":{"a":0,"k":40},"a":{"a":0,"k":20},"g":{"p":3,"k":{"a":1,"k":[{"t":0,"s":[0,1,0,0,0.5,0,1,0,1,0,0,1,0,1,1,0.2]},{"t":59,"s":[0,0,0,1,0.5,1,1,0,1,1,0,0,0,0.5,1,1]}]}},"o":{"a":0,"k":100},"r":1},
            {"ty":"gf","t":3,"s":{"k":[0,0]},"a":{"a":1,"k":[{"t":0,"s":[0]},{"t":60,"s":[360]}]},"g":{"p":2,"k":{"k":[0,1,0,0,1,0,0,1]}}},
            {"ty":"gs","t":1,"s":{"a":0,"k":[0,0]},"e":{"a":0,"k":[30,0]},"g":{"p":2,"k":{"a":0,"k":[0,1,1,1,1,0,0,0]}},"o":{"a":0,"k":100},"w":{"a":0,"k":1},"d":[{"n":"d","v":{"a":0,"k":4}}]},
            {"ty":"rp","c":{"a":0,"k":3},"o":{"a":0,"k":0.5},"m":1,"tr":{"ty":"tr","p":{"a":0,"k":[5,0]},"r":{"a":0,"k":10},"s":{"a":0,"k":[90,90]},"so":{"a":0,"k":100},"eo":{"a":0,"k":30}}}
            """;
        string mask = """{"mode":"a","x":{"a":0,"k":2},"o":{"a":0,"k":80},"pt":{"a":0,"k":{"c":true,"v":[[0,0],[90,0],[90,90],[0,90]],"i":[[0,0],[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0],[0,0]]}}}""";
        // Inverted, feathered and subtracted: drawn with layer operators and a blur.
        string feathered = """{"mode":"s","inv":true,"x":{"a":0,"k":0},"o":{"a":0,"k":70},"f":{"a":0,"k":[6,4]},"pt":{"a":0,"k":{"c":true,"v":[[10,10],[80,10],[80,80],[10,80]],"i":[[0,0],[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0],[0,0]]}}}""";
        string inner = ShapeLayer(shapes, """{"p":""" + moving + ""","s":{"a":0,"k":[90,110]},"sk":{"a":0,"k":10},"sa":{"a":0,"k":30}}""",
            $$""","ao":1,"hasMask":true,"masksProperties":[{{mask}},{{feathered}}]""", index: 2);
        string layers = """
            {"ty":4,"ind":1,"td":1,"ip":0,"op":60,"st":0,"ks":{},"shapes":[{"ty":"el","p":{"a":0,"k":[50,50]},"s":{"a":0,"k":[80,80]}},{"ty":"fl","c":{"a":0,"k":[1,1,1,1]},"o":{"a":0,"k":100}}]},
            {"ty":0,"ind":2,"tt":3,"refId":"inner","w":100,"h":100,"ip":0,"op":60,"st":0,"ks":{},"tm":{"a":1,"k":[{"t":0,"s":[0]},{"t":59,"s":[1.5]}]}},
            {"ty":5,"ind":3,"ip":0,"op":60,"st":0,"ks":{},
             "masksProperties":[{"mode":"n","pt":{"k":{"c":false,"v":[[0,60],[100,60]],"i":[[0,0],[-20,-40]],"o":[[20,-40],[0,0]]}}}],
             "t":{"p":{"m":0,"f":{"a":1,"k":[{"t":0,"s":[0]},{"t":59,"s":[10]}]},"p":1},"d":{"k":[{"s":{"t":"AB\rA","f":"Sans-Bold","s":20,"fc":[1,0,0],"sc":[0,0,0],"sw":1,"tr":10,"lh":24,"j":2,"ps":[0,0]},"t":0}]}}},
            {"ty":5,"ind":4,"ip":0,"op":60,"st":0,"ks":{},
             "masksProperties":[{"mode":"n","pt":{"k":{"c":false,"v":[[0,60],[100,60]],"i":[[0,0],[-20,-40]],"o":[[20,-40],[0,0]]}}}],
             "t":{"p":{"m":0,"f":{"a":1,"k":[{"t":0,"s":[0]},{"t":59,"s":[10]}]},"p":1},"d":{"k":[{"s":{"t":"System","f":"Serif","s":20,"fc":[0,0,0],"sc":[0,0,1],"sw":2},"t":0}]}}},
            {"ty":1,"ind":5,"ip":0,"op":60,"st":0,"ks":{"o":{"a":0,"k":50}},"sw":100,"sh":100,"sc":"#336699","bm":1},
            {"ty":2,"ind":6,"refId":"img","ip":0,"op":60,"st":0,"ks":{}}
            """;
        string extra = """
            ,"assets":[{"id":"inner","layers":[%INNER%]},{"id":"img","w":10,"h":10,"u":"","p":"data:image/png;base64,iVBORw0KGgo=","e":1}],
             "fonts":{"list":[{"fName":"Sans-Bold","fFamily":"Sans","fStyle":"Bold","ascent":72},{"fName":"Serif","fFamily":"Serif","fStyle":"Regular"}]},
             "chars":[{"ch":"A","size":100,"style":"Bold","w":60,"fFamily":"Sans","data":{"shapes":[{"ty":"gr","it":[{"ty":"rc","p":{"a":0,"k":[30,-35]},"s":{"a":0,"k":[60,70]}},{"ty":"tr"}]}]}},
                      {"ch":"B","size":100,"style":"Bold","w":55,"fFamily":"Sans","data":{"shapes":[{"ty":"gr","it":[{"ty":"el","p":{"a":0,"k":[27,-35]},"s":{"a":0,"k":[54,70]}},{"ty":"tr"}]}]}}]
            """;
        return AnimationJson(layers, extra.Replace("%INNER%", inner, StringComparison.Ordinal));
    }

    [TestMethod]
    public void TheFixtureUsesEverything()
    {
        DisplayList list = Evaluate(Everything(), 20);
        foreach (DisplayOp op in Enum.GetValues<DisplayOp>())
            Assert.IsTrue(Commands(list, op).Count > 0, $"No {op}.");
        Assert.IsTrue(list.Masks.Length > 0);
        Assert.IsTrue(list.Dashes.Length > 0);
        Assert.IsTrue(list.Stops.Length > 0);
        Assert.AreEqual(0, Parse(Everything()).Unsupported.Length);
    }

    [TestMethod]
    public void EvaluatingFramesAllocatesNothingOnceWarm()
    {
        var evaluator = new LottieEvaluator(Parse(Everything()));
        var list = new DisplayList();
        Matrix3x2 view = Matrix3x2.CreateScale(2) * Matrix3x2.CreateTranslation(5, 5);
        Allocations.AssertNone(120, i => evaluator.Evaluate(i * 0.5, list, view, 0.125f), "Evaluating 120 frames");
    }

    [TestMethod]
    public void PlayingAndDrawingFramesAllocatesNothingOnceWarm()
    {
        using UITest ui = UITest.Mount(
            () => Fuju.UI.Column(LottieUI.Lottie(LottieSource.FromString(Everything())).Loop().TestId("lottie")), new Size(200, 200));
        LottieNode node = ui.FindByTestId<LottieNode>("lottie");
        ui.AdvanceTime(TimeSpan.FromSeconds(2.5)); // Every frame of the animation once, so that its text is shaped.
        Assert.IsTrue(node.IsRunning);
        double before = node.DisplayList.Frame;
        Allocations.AssertNone(32, _ => ui.AdvanceTime(TimeSpan.FromMilliseconds(16)), "Frames of a playing animation");
        Assert.AreNotEqual(before, node.DisplayList.Frame, "The measured steps painted frames.");
        Assert.IsTrue(node.DisplayList.Commands.Length > 0);
    }
}
