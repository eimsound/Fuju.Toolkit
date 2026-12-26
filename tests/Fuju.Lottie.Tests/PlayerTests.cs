using Fuju.Accessibility;
using Fuju.Imaging;
using Fuju.Platform;
using Fuju.Testing;
using static Fuju.Lottie.LottieUI;
using static Fuju.Lottie.Tests.Fixtures;
using static Fuju.UI;

namespace Fuju.Lottie.Tests;

/// <summary>
/// A 16 ms clock tick advances 0.48 frames at 30 fps. Compare positions within one animation frame.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class PlayerTests
{
    private const double OneFrame = 1;

    private static readonly string Json = AnimationJson(ShapeLayer(Rect(50, 50, 20, 20) + "," + Fill(1, 0, 0)), """
        ,"markers":[{"cm":"intro","tm":0,"dr":10},{"cm":"loop","tm":10,"dr":40},{"cm":"outro","tm":50,"dr":10}]
        """);

    private static UITest Mount(Func<LottieNode, LottieNode>? configure = null, bool reduceMotion = false, LottieSource? source = null)
    {
        LottieSource lottie = source ?? LottieSource.FromString(Json);
        return UITest.Mount(() =>
        {
            LottieNode node = LottieUI.Lottie(lottie).TestId("lottie");
            return Column(configure is null ? node : configure(node));
        }, new Size(300, 200), new TestOptions { Appearance = new SystemAppearance(IsDark: false, ReducesMotion: reduceMotion) });
    }

    private static LottieNode Player(UITest ui) => ui.FindByTestId<LottieNode>("lottie");

    [TestMethod]
    public void PlaysOnceOnTheWindowsClockAndCompletes()
    {
        int completed = 0;
        using UITest ui = Mount(n => n.OnCompleted(() => completed++));
        LottieNode player = Player(ui);
        Assert.AreEqual(0.0, player.Frame);
        Assert.IsTrue(player.IsRunning);

        ui.AdvanceTime(TimeSpan.FromSeconds(1));
        Assert.AreEqual(30, player.Frame, OneFrame);
        Assert.AreEqual(0, completed);

        TimeSpan rest = ui.RunAnimations();
        Assert.AreEqual(1, completed);
        Assert.AreEqual(59.0, player.Frame, "It stops on its last frame.");
        Assert.IsTrue(player.IsCompleted);
        Assert.IsFalse(player.IsRunning);
        Assert.AreEqual(29 / 30.0, rest.TotalSeconds, 0.05, "Frame 30 to 59 at 30 fps.");
    }

    [TestMethod]
    public void ACountedSegmentCompletesOnItsLastPass()
    {
        int completed = 0;
        using UITest ui = Mount(n => n.Segment(20, 30).Loop(2).OnCompleted(() => completed++));
        ui.AdvanceTime(TimeSpan.FromSeconds(0.5));
        Assert.AreEqual(25, Player(ui).Frame, OneFrame, "Halfway through the second run.");
        Assert.AreEqual(0, completed);
        TimeSpan rest = ui.RunAnimations();
        Assert.AreEqual(29.0, Player(ui).Frame);
        Assert.AreEqual(1, completed);
        Assert.AreEqual(4 / 30.0, rest.TotalSeconds, 0.05);
    }

    [TestMethod]
    public void SpeedScalesThePaceAndNegativePlaysBackwards()
    {
        Signal<double> speed = new(2);
        using (UITest ui = Mount(n => n.Speed(() => speed.Value)))
        {
            ui.AdvanceTime(TimeSpan.FromMilliseconds(256));
            Assert.AreEqual(15.36, Player(ui).Frame, OneFrame);
            speed.Value = 0;
            ui.AdvanceTime(TimeSpan.FromMilliseconds(32));
            double held = Player(ui).Frame;
            Assert.IsFalse(Player(ui).IsRunning);
            ui.AdvanceTime(TimeSpan.FromSeconds(0.1));
            Assert.AreEqual(held, Player(ui).Frame, "Speed 0 holds the frame.");
            speed.Value = 1;
            ui.AdvanceTime(TimeSpan.FromSeconds(0.2));
            Assert.AreEqual(held + 6, Player(ui).Frame, OneFrame);
        }

        using (UITest ui = Mount(n => n.Segment(10, 20).Speed(-1)))
        {
            Assert.AreEqual(19.0, Player(ui).Frame);
            ui.AdvanceTime(TimeSpan.FromSeconds(0.1));
            Assert.AreEqual(16, Player(ui).Frame, OneFrame);
            ui.RunAnimations();
            Assert.AreEqual(10.0, Player(ui).Frame);
        }
    }

    [TestMethod]
    public void MarkersSetAndReplaceThePlayingSegment()
    {
        int completed = 0;
        using (UITest ui = Mount(n => n.Segment("loop").OnCompleted(() => completed++)))
        {
            Assert.AreEqual(10.0, Player(ui).Frame);
            ui.AdvanceTime(TimeSpan.FromSeconds(0.5));
            Assert.AreEqual(25, Player(ui).Frame, OneFrame);
            ui.RunAnimations();
            Assert.AreEqual(49.0, Player(ui).Frame, "The marker's last frame.");
            Assert.AreEqual(1, completed);
        }

        using (UITest ui = Mount(n => n.Segment("intro", "outro").Playing(false).Progress(() => 1)))
            Assert.AreEqual(49.0, Player(ui).Frame, "The second marker overrides the first marker's duration.");

        Signal<string?> state = new("intro");
        using (UITest ui = Mount(n => n.Segment(() => state.Value).Loop()))
        {
            ui.AdvanceTime(TimeSpan.FromSeconds(0.5));
            Assert.AreEqual(5, Player(ui).Frame, OneFrame, "The intro loops within its frames.");
            Assert.IsTrue(Player(ui).IsRunning);
            state.Value = "outro";
            ui.RunUntilIdle();
            Assert.AreEqual(50.0, Player(ui).Frame, "A new segment plays from its start.");
            ui.AdvanceTime(TimeSpan.FromSeconds(0.2));
            Assert.AreEqual(56, Player(ui).Frame, OneFrame);
            state.Value = null;
            ui.RunUntilIdle();
            Assert.AreEqual(0.0, Player(ui).Frame, "Null: the whole animation.");
        }
    }

    [TestMethod]
    public void ProgressIsWrittenAsItPlaysAndSettingItSeeks()
    {
        Signal<double> progress = new(0);
        using UITest ui = Mount(n => n.Segment(10, 30).Progress(() => progress.Value, v => progress.Value = v));
        ui.AdvanceTime(TimeSpan.FromSeconds(0.2));
        Assert.AreEqual(6 / 19.0, progress.Value, 1 / 19.0);
        Assert.AreEqual(Player(ui).Progress, progress.Value, "The player's own writes are not seeks.");

        progress.Value = 0.25;
        ui.RunUntilIdle();
        Assert.AreEqual(14.75, Player(ui).Frame, 1e-9);
        ui.AdvanceTime(TimeSpan.FromSeconds(0.2));
        Assert.AreEqual(20.75, Player(ui).Frame, OneFrame, "It plays on from there.");

        ui.RunAnimations();
        Assert.AreEqual(1.0, progress.Value);
    }

    [TestMethod]
    public void ScrubbingAPausedAnimation()
    {
        Signal<double> progress = new(0.5);
        using UITest ui = Mount(n => n.Playing(false).Progress(() => progress.Value));
        Assert.AreEqual(29.5, Player(ui).Frame, "The progress set before it was read applies when it is.");
        Assert.IsFalse(Player(ui).IsRunning);
        progress.Value = 1;
        ui.RunUntilIdle();
        Assert.AreEqual(59.0, Player(ui).Frame);
        Assert.IsFalse(Player(ui).IsRunning);
    }

    [TestMethod]
    public void PausingHoldsTheFrameAndResumingPlaysOn()
    {
        Signal<bool> playing = new(true);
        using UITest ui = Mount(n => n.Segment(10, 30).Playing(() => playing.Value));
        ui.AdvanceTime(TimeSpan.FromSeconds(0.2));
        playing.Value = false;
        ui.RunUntilIdle();
        double held = Player(ui).Frame;
        Assert.AreEqual(16, held, OneFrame);
        Assert.IsFalse(Player(ui).IsRunning);
        ui.AdvanceTime(TimeSpan.FromSeconds(0.2));
        Assert.AreEqual(held, Player(ui).Frame);

        playing.Value = true;
        ui.AdvanceTime(TimeSpan.FromSeconds(0.2));
        Assert.AreEqual(held + 6, Player(ui).Frame, OneFrame);

        ui.RunAnimations();
        playing.Value = false;
        ui.RunUntilIdle();
        playing.Value = true;
        ui.RunUntilIdle();
        Assert.AreEqual(10.0, Player(ui).Frame, "Playing again after the end starts over.");
        Assert.IsTrue(Player(ui).IsRunning);
    }

    [TestMethod]
    public void ReducedMotionShowsAStillFrameAndDoesNotStart()
    {
        using (UITest ui = Mount(reduceMotion: true))
        {
            Assert.AreEqual(59.0, Player(ui).Frame, "A single play shows its end.");
            Assert.IsFalse(Player(ui).IsRunning);
        }

        using (UITest ui = Mount(n => n.Loop(), reduceMotion: true))
            Assert.AreEqual(0.0, Player(ui).Frame, "A loop shows its first frame.");

        using (UITest ui = Mount(n => n.Loop().StillFrame(0.5), reduceMotion: true))
            Assert.AreEqual(29.5, Player(ui).Frame);

        // Playing turned on by the user plays it.
        Signal<bool> playing = new(false);
        using (UITest ui = Mount(n => n.Playing(() => playing.Value), reduceMotion: true))
        {
            playing.Value = true;
            ui.AdvanceTime(TimeSpan.FromSeconds(0.5));
            Assert.AreEqual(15, Player(ui).Frame, OneFrame);
        }
    }

    [TestMethod]
    public void ReducedMotionTurnedOnWhilePlayingStopsAtTheStillFrame()
    {
        using UITest ui = Mount();
        ui.AdvanceTime(TimeSpan.FromSeconds(0.5));
        ui.Appearance = new SystemAppearance(IsDark: false, ReducesMotion: true);
        ui.AdvanceTime(TimeSpan.FromSeconds(0.1));
        Assert.AreEqual(59.0, Player(ui).Frame);
        Assert.IsFalse(Player(ui).IsRunning);
    }

    [TestMethod]
    public void AnUnnamedAnimationIsDecorationAndANamedOneAnImage()
    {
        using (UITest ui = Mount())
            Assert.IsFalse(ui.Accessibility.DescendantsAndSelf().Any(e => e.Role == SemanticRole.Image));

        using (UITest ui = Mount(n => n.AccessibleName("Loading")))
            Assert.IsNotNull(ui.FindAccessible(SemanticRole.Image, "Loading"));
    }

    [TestMethod]
    public void ItMeasuresToTheAnimationFittedAsAsked()
    {
        using (UITest ui = Mount())
            Assert.AreEqual(new Size(100, 100), Player(ui).Bounds.Size);

        using (UITest ui = Mount(n => n.Width(300).Height(150)))
        {
            Matrix3x2 view = Player(ui).DisplayList.Commands[0].Transform;
            Assert.AreEqual(new Vector2(75, 0), Vector2.Transform(Vector2.Zero, view), "Uniform: 150 high, centred.");
            Assert.AreEqual(new Vector2(225, 150), Vector2.Transform(new Vector2(100, 100), view));
        }

        Assert.AreEqual(new Size(80, 50), LottieNode.Natural(new Size(100, 50), Constraints.Loose(new Size(80, 100)), Stretch.Fill));
        Matrix3x2 fill = LottieNode.Place(new Size(100, 50), new Rect(0, 0, 300, 100), Stretch.UniformToFill);
        Assert.AreEqual(new Vector2(0, -25), Vector2.Transform(Vector2.Zero, fill), "Three times as large, 150 high, centred and cut.");
    }

    [TestMethod]
    public void AnAnimationThatCannotBeReadIsReportedAndShowsNothing()
    {
        Exception? failure = null;
        using (UITest ui = Mount(n => n.OnFailed(e => failure = e), source: LottieSource.FromString("{\"not\":\"lottie\"}")))
        {
            Assert.IsInstanceOfType<LottieFormatException>(failure);
            Assert.IsNull(Player(ui).Composition);
            Assert.AreEqual(Size.Zero, Player(ui).Bounds.Size);
            Assert.IsFalse(Player(ui).IsRunning);
        }

        Exception? missing = null;
        using (UITest ui = Mount(n => n.OnFailed(e => missing = e), source: LottieSource.FromResource(typeof(PlayerTests).Assembly, "missing.json")))
            Assert.IsInstanceOfType<FileNotFoundException>(missing);
    }

    [TestMethod]
    public void AChangedSourcePlaysFromItsStart()
    {
        LottieSource first = LottieSource.FromString(Json);
        LottieSource second = LottieSource.FromString(Json.Replace("\"op\":60", "\"op\":30"));
        Signal<LottieSource?> source = new(first);
        using UITest ui = UITest.Mount(() => Column(LottieUI.Lottie(() => source.Value).TestId("lottie")), new Size(300, 200));
        ui.AdvanceTime(TimeSpan.FromSeconds(0.1));
        Assert.AreEqual(3, Player(ui).Frame, OneFrame);
        source.Value = second;
        ui.RunUntilIdle();
        Assert.AreEqual(0.0, Player(ui).Frame);
        Assert.AreEqual(30.0, Player(ui).Composition!.OutPoint);
        source.Value = null;
        ui.RunUntilIdle();
        Assert.IsNull(Player(ui).Composition);
    }

    [TestMethod]
    public void ASourceReadsOnceAndFindsImages()
    {
        string json = AnimationJson("", """
            ,"assets":[{"id":"a","w":1,"h":1,"p":"data:image/png;base64,iVBORw0KGgo=","e":1},{"id":"b","w":1,"h":1,"u":"images/","p":"b.png","e":0}]
            """);
        int opened = 0;
        LottieSource source = LottieSource.FromStream(() =>
        {
            opened++;
            return new MemoryStream(System.Text.Encoding.UTF8.GetBytes(json));
        });
        LottieSource withImages = source.WithImages(asset => ImageSource.File("/resolved/" + asset.FileName));
        LottieComposition composition = source.Load();
        Assert.AreSame(composition, withImages.Load());
        Assert.AreEqual(1, opened);

        LottieImageAsset embedded = composition.Images[0], external = composition.Images[1];
        Assert.IsTrue(embedded.IsEmbedded);
        Assert.AreEqual("", embedded.FileName);
        Assert.AreEqual("image/png", embedded.Model.MediaType);
        Assert.AreEqual("images/", external.Directory);
        Assert.IsNull(source.ResolveImage(external), "A source that is not a file has nowhere to look.");
        Assert.AreEqual(ImageSource.File("/resolved/b.png"), withImages.ResolveImage(external));
    }
}
