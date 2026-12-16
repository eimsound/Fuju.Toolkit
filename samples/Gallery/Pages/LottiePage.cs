using Fuju;
using Fuju.Fluent;
using Fuju.Lottie;
using static Fuju.UI;

namespace Gallery;

/// <summary>
/// The page of <c>Fuju.Lottie</c>: animations written for it (a spinner of trimmed strokes, a turning gradient shape, a
/// check that draws itself, text in a system font), with play, speed and progress controls.
/// </summary>
public static class LottiePage
{
    /// <summary>Builds the page.</summary>
    public static Node Content() => new LottieDemo();

    // Ease out then in, for one-dimensional keyframes.
    private const string Ease = "\"o\":{\"x\":[0.4],\"y\":[0]},\"i\":{\"x\":[0.2],\"y\":[1]}";

    /// <summary>A ring with a conic stroke, two trimmed ends and a rotation.</summary>
    internal static readonly LottieSource Spinner = LottieSource.FromString("""
        {"v":"5.7.4","nm":"Spinner","fr":60,"ip":0,"op":90,"w":100,"h":100,"layers":[
         {"ty":4,"nm":"Ring","ind":1,"ip":0,"op":90,"st":0,
          "ks":{"a":{"a":0,"k":[50,50]},"p":{"a":0,"k":[50,50]},"r":{"a":1,"k":[{"t":0,"s":[0]},{"t":90,"s":[360]}]}},
          "shapes":[
           {"ty":"el","p":{"a":0,"k":[50,50]},"s":{"a":0,"k":[64,64]}},
           {"ty":"tm","s":{"a":1,"k":[{"t":0,"s":[0],
        """ + Ease + """
           },{"t":45,"s":[0],
        """ + Ease + """
           },{"t":90,"s":[100]}]},"e":{"a":1,"k":[{"t":0,"s":[0],
        """ + Ease + """
           },{"t":45,"s":[100]}]},"o":{"a":0,"k":0},"m":1},
           {"ty":"gs","t":3,"s":{"k":[50,50]},"a":{"a":1,"k":[{"t":0,"s":[0]},{"t":90,"s":[360]}]},
            "g":{"p":4,"k":{"k":[0,0.18,0.42,0.93, 0.33,0.10,0.72,0.74, 0.67,0.56,0.26,0.91, 1,0.18,0.42,0.93]}},
            "o":{"a":0,"k":100},"w":{"a":0,"k":9},"lc":2,"lj":2}
          ]}]}
        """);

    /// <summary>A square that rounds into a circle and back as it turns, filled with a linear gradient.</summary>
    internal static readonly LottieSource Blob = LottieSource.FromString("""
        {"v":"5.7.4","nm":"Blob","fr":60,"ip":0,"op":120,"w":100,"h":100,"layers":[
         {"ty":4,"nm":"Blob","ind":1,"ip":0,"op":120,"st":0,
          "ks":{"a":{"a":0,"k":[0,0]},"p":{"a":0,"k":[50,50]},"r":{"a":1,"k":[{"t":0,"s":[0]},{"t":120,"s":[180]}]},
                "s":{"a":1,"k":[{"t":0,"s":[100,100],"o":{"x":[0.4,0.4],"y":[0,0]},"i":{"x":[0.6,0.6],"y":[1,1]}},
                                {"t":60,"s":[80,80],"o":{"x":[0.4,0.4],"y":[0,0]},"i":{"x":[0.6,0.6],"y":[1,1]}},{"t":120,"s":[100,100]}]}},
          "shapes":[
           {"ty":"rc","p":{"a":0,"k":[0,0]},"s":{"a":0,"k":[60,60]},
            "r":{"a":1,"k":[{"t":0,"s":[4],
        """ + Ease + """
            },{"t":60,"s":[30],
        """ + Ease + """
            },{"t":120,"s":[4]}]}},
           {"ty":"gf","t":1,"s":{"a":0,"k":[-30,-30]},"e":{"a":0,"k":[30,30]},
            "g":{"p":3,"k":{"a":0,"k":[0,0.47,0.27,0.93, 0.5,0.86,0.3,0.62, 1,1,0.6,0.2]}},"o":{"a":0,"k":100},"r":1}
          ]}]}
        """);

    /// <summary>A disc that pops up, then a check mark drawn across it by a trim.</summary>
    internal static readonly LottieSource Check = LottieSource.FromString("""
        {"v":"5.7.4","nm":"Check","fr":60,"ip":0,"op":60,"w":100,"h":100,"layers":[
         {"ty":4,"nm":"Mark","ind":1,"ip":0,"op":60,"st":0,"ks":{},
          "shapes":[
           {"ty":"sh","ks":{"a":0,"k":{"c":false,"v":[[31,52],[45,65],[70,38]],"i":[[0,0],[0,0],[0,0]],"o":[[0,0],[0,0],[0,0]]}}},
           {"ty":"tm","s":{"a":0,"k":0},"e":{"a":1,"k":[{"t":18,"s":[0],
        """ + Ease + """
           },{"t":40,"s":[100]}]},"o":{"a":0,"k":0},"m":1},
           {"ty":"st","c":{"a":0,"k":[1,1,1,1]},"o":{"a":0,"k":100},"w":{"a":0,"k":7},"lc":2,"lj":2}
          ]},
         {"ty":4,"nm":"Disc","ind":2,"ip":0,"op":60,"st":0,
          "ks":{"a":{"a":0,"k":[50,50]},"p":{"a":0,"k":[50,50]},
                "s":{"a":1,"k":[{"t":0,"s":[0,0],"o":{"x":[0.3,0.3],"y":[0,0]},"i":{"x":[0.5,0.5],"y":[1,1]}},
                                {"t":14,"s":[112,112],"o":{"x":[0.5,0.5],"y":[0,0]},"i":{"x":[0.5,0.5],"y":[1,1]}},{"t":22,"s":[100,100]}]}},
          "shapes":[
           {"ty":"el","p":{"a":0,"k":[50,50]},"s":{"a":0,"k":[76,76]}},
           {"ty":"fl","c":{"a":0,"k":[0.13,0.62,0.36,1]},"o":{"a":0,"k":100},"r":1}
          ]}]}
        """);

    /// <summary>A word in the system's sans-serif font that follows an open Bézier and fades.</summary>
    internal static readonly LottieSource Greeting = LottieSource.FromString("""
        {"v":"5.7.4","nm":"Greeting","fr":60,"ip":0,"op":120,"w":200,"h":100,
         "fonts":{"list":[{"fName":"Sans","fFamily":"sans-serif","fStyle":"Semibold","ascent":75}]},
         "layers":[
         {"ty":5,"nm":"Hello","ind":1,"ip":0,"op":120,"st":0,
          "masksProperties":[{"mode":"n","pt":{"k":{"c":false,"v":[[8,72],[192,72]],
             "i":[[0,0],[-60,-34]],"o":[[60,-34],[0,0]]}}}],
          "ks":{"o":{"a":1,"k":[{"t":0,"s":[0],
        """ + Ease + """
                },{"t":30,"s":[100],"h":1},{"t":90,"s":[100],
        """ + Ease + """
                },{"t":120,"s":[0]}]}},
          "t":{"d":{"k":[{"s":{"t":"Hello","f":"Sans","s":40,"fc":[0.18,0.42,0.93],"j":0,"tr":0,"lh":48},"t":0}]},
               "p":{"m":0,"p":{"k":1},"f":{"a":1,"k":[{"t":0,"s":[0],"o":{"x":0.3,"y":0},"i":{"x":0.2,"y":1}},
                   {"t":50,"s":[43],"h":1},{"t":90,"s":[43]},{"t":120,"s":[76]}]}},"a":[]}}]}
        """);
}

internal sealed partial class LottieDemo : Component
{
    [State] public partial bool Playing { get; set; } = true;
    [State] public partial double Speed { get; set; } = 1;
    [State] public partial double Progress { get; set; }
    [State] public partial bool CheckPlaying { get; set; } = true;

    protected override Node Build() =>
        Column(
            Text("Lottie").TextStyle(FluentTextStyles.Title),
            Text("The spinner uses a conic gradient. The greeting follows a curved path. Adjust playback speed to see how the shapes and text move.")
                .Wrap()
                .TextStyle(FluentTextStyles.Body),

            Text("Playing").TextStyle(FluentTextStyles.Subtitle),
            Row(
                LottieUI.Lottie(LottiePage.Spinner)
                    .Loop()
                    .Playing(() => Playing)
                    .Speed(() => Speed)
                    .Progress(() => Progress, v => Progress = v)
                    .Width(120).Height(120)
                    .AccessibleName("Spinner")
                    .TestId("spinner"),
                LottieUI.Lottie(LottiePage.Blob).Loop().Speed(() => Speed).Width(120).Height(120).AccessibleName("Turning shape"),
                LottieUI.Lottie(LottiePage.Greeting).Loop().Speed(() => Speed).Width(240).Height(120).AccessibleName("Hello")
            ).Gap(24),
            ToggleSwitch("Playing", () => Playing, v => Playing = v),
            Text(() => $"Speed {Speed:0.##}×"),
            Slider(() => Speed, v => Speed = v, minimum: 0.25, maximum: 3, step: 0.25).Width(240).AccessibleName("Speed"),
            Text("Progress of the spinner"),
            Slider(() => Progress, v => Progress = v, minimum: 0, maximum: 1, step: 0.01).Width(240).AccessibleName("Progress"),

            Text("Once").TextStyle(FluentTextStyles.Subtitle),
            LottieUI.Lottie(LottiePage.Check)
                .Playing(() => CheckPlaying)
                .OnCompleted(() => CheckPlaying = false)
                .Width(96).Height(96)
                .AccessibleName("Done")
                .TestId("check"),
            Button("Play again", () => CheckPlaying = true)
        ).Gap(12).Padding(24);
}
