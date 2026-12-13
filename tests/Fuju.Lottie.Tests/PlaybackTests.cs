using Fuju.Lottie.Playback;

namespace Fuju.Lottie.Tests;

/// <summary>The arithmetic of a play, without a clock: frames [0, 60), whose last shown frame is 59 (lottie-web's).</summary>
[TestClass]
public sealed class PlaybackTests
{
    private static LottiePlayback Play(int loops, bool backwards = false, double from = 0, double to = 60)
    {
        var playback = new LottiePlayback { Loops = loops };
        playback.SetRange(from, to);
        playback.Restart(backwards);
        return playback;
    }

    [TestMethod]
    public void APlayOnceStopsAtTheLastFrame()
    {
        LottiePlayback playback = Play(1);
        Assert.AreEqual(0.0, playback.Frame);
        Assert.IsFalse(playback.Advance(30));
        Assert.AreEqual(30.0, playback.Frame);
        Assert.IsFalse(playback.Advance(28.5));
        Assert.AreEqual(58.5, playback.Frame);
        Assert.IsTrue(playback.Advance(0.75), "It completes with this step.");
        Assert.AreEqual(59.0, playback.Frame);
        Assert.IsTrue(playback.IsFinished);
        Assert.AreEqual(1.0, playback.Progress);
        Assert.IsFalse(playback.Advance(10), "Once.");
        Assert.AreEqual(59.0, playback.Frame);
    }

    [TestMethod]
    public void ALoopWrapsRoundByTheSegmentsLength()
    {
        LottiePlayback playback = Play(0);
        playback.Advance(59.5);
        Assert.AreEqual(59.5, playback.Frame, "The frames between the last and the end show in a loop.");
        playback.Advance(1);
        Assert.AreEqual(0.5, playback.Frame, 1e-9);
        Assert.AreEqual(1L, playback.LoopsDone);
        playback.Advance(125);
        Assert.AreEqual(5.5, playback.Frame, 1e-9);
        Assert.AreEqual(3L, playback.LoopsDone);
        Assert.IsFalse(playback.IsFinished);
    }

    [TestMethod]
    public void ACountedLoopStopsAtTheEndOfItsLastRun()
    {
        LottiePlayback playback = Play(2);
        Assert.IsFalse(playback.Advance(60));
        Assert.AreEqual(0.0, playback.Frame);
        Assert.IsTrue(playback.Advance(59));
        Assert.AreEqual(59.0, playback.Frame);

        playback = Play(3);
        Assert.IsTrue(playback.Advance(1000), "A long step ends it too.");
        Assert.AreEqual(59.0, playback.Frame);
        Assert.AreEqual(2L, playback.LoopsDone);
    }

    [TestMethod]
    public void BackwardsPlaysFromTheLastFrameToTheFirst()
    {
        LottiePlayback playback = Play(1, backwards: true);
        Assert.AreEqual(59.0, playback.Frame);
        Assert.IsFalse(playback.Advance(-29));
        Assert.AreEqual(30.0, playback.Frame);
        Assert.IsTrue(playback.Advance(-40));
        Assert.AreEqual(0.0, playback.Frame);
        Assert.AreEqual(0.0, playback.Progress);

        playback = Play(0, backwards: true);
        playback.Advance(-59.5);
        Assert.AreEqual(59.5, playback.Frame, 1e-9, "Round to the end.");
        Assert.AreEqual(1L, playback.LoopsDone);
    }

    [TestMethod]
    public void ASegmentPlaysItsFramesOnly()
    {
        LottiePlayback playback = Play(1, from: 10, to: 20);
        Assert.AreEqual(10.0, playback.Frame);
        Assert.AreEqual(19.0, playback.End);
        Assert.IsTrue(playback.Advance(9.5));
        Assert.AreEqual(19.0, playback.Frame);

        playback = Play(0, from: 10, to: 20);
        playback.Advance(12);
        Assert.AreEqual(12.0, playback.Frame, 1e-9);
    }

    [TestMethod]
    public void SeekingMovesByProgressAndLetsAFinishedPlayRunAgain()
    {
        LottiePlayback playback = Play(1);
        playback.Advance(100);
        Assert.IsTrue(playback.IsFinished);
        playback.Seek(0.5);
        Assert.AreEqual(29.5, playback.Frame);
        Assert.IsFalse(playback.IsFinished);
        Assert.AreEqual(0.5, playback.Progress);
        playback.Seek(7);
        Assert.AreEqual(59.0, playback.Frame, "Held within the segment.");
        playback.Seek(double.NaN);
        Assert.AreEqual(0.0, playback.Frame);
    }

    [TestMethod]
    public void AnEmptySegmentDoesNotMove()
    {
        LottiePlayback playback = Play(0, from: 30, to: 30);
        Assert.IsFalse(playback.Advance(10));
        Assert.AreEqual(30.0, playback.Frame);
        Assert.AreEqual(0.0, playback.Progress);
    }
}
