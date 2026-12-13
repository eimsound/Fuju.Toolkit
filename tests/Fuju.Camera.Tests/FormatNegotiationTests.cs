namespace Fuju.Camera.Tests;

[TestClass]
public sealed class FormatNegotiationTests
{
    private static readonly SyntheticCamera Backend = new();

    private static NegotiatedFormat? Choose(PixelSize size, double rate, params CameraFormat[] formats) =>
        FormatNegotiation.Choose(formats, size, rate, Backend);

    [TestMethod]
    public void TheSmallestFormatThatCoversTheWantedSizeIsChosenElseTheLargest()
    {
        CameraFormat small = SyntheticCamera.Nv12(640, 480, 30), hd = SyntheticCamera.Nv12(1280, 720, 30), fullHd = SyntheticCamera.Nv12(1920, 1080, 30);
        Assert.AreEqual(hd, Choose(new PixelSize(1280, 720), 30, fullHd, small, hd)!.Value.Format);
        Assert.AreEqual(fullHd, Choose(new PixelSize(1600, 900), 30, small, fullHd, hd)!.Value.Format);
        Assert.AreEqual(fullHd, Choose(new PixelSize(3840, 2160), 30, small, fullHd, hd)!.Value.Format);
        Assert.AreEqual(hd, Choose(default, 0, small, fullHd, hd)!.Value.Format, "Nothing asked: 1280 by 720.");
    }

    [TestMethod]
    public void OfEqualSizesTheWantedShapeThenTheFrameRateThenTheCheapestPixelsWin()
    {
        CameraFormat wide = SyntheticCamera.Nv12(1280, 720, 30), square = SyntheticCamera.Nv12(960, 960, 30);
        Assert.AreEqual(wide, Choose(new PixelSize(640, 360), 30, square, wide)!.Value.Format, "Of two of one area, the wanted shape.");

        CameraFormat slow = SyntheticCamera.Nv12(1280, 720, 15), fast = SyntheticCamera.Format(1280, 720, 60, CameraPixelFormat.Yuy2);
        NegotiatedFormat chosen = Choose(new PixelSize(1280, 720), 30, slow, fast)!.Value;
        Assert.AreEqual(fast, chosen.Format);
        Assert.AreEqual(30, chosen.FrameRate, "The wanted rate within the format's range.");

        CameraFormat yuy2 = SyntheticCamera.Format(1280, 720, 30, CameraPixelFormat.Yuy2), nv12 = SyntheticCamera.Nv12(1280, 720, 30);
        Assert.AreEqual(CameraPixelFormat.Nv12, Choose(new PixelSize(1280, 720), 30, yuy2, nv12)!.Value.Format.PixelFormat);

        NegotiatedFormat fastest = Choose(new PixelSize(1280, 720), 60, slow, SyntheticCamera.Nv12(1280, 720, 30))!.Value;
        Assert.AreEqual(30, fastest.Format.MaxFrameRate, "None reaches 60: the fastest.");
        Assert.AreEqual(30, fastest.FrameRate);
    }

    [TestMethod]
    public void FormatsTheSystemCannotDrawAreNeverChosen()
    {
        CameraFormat mjpeg = SyntheticCamera.Format(1280, 720, 30, CameraPixelFormat.Mjpeg);
        Assert.IsNull(Choose(new PixelSize(1280, 720), 30, mjpeg));
        Assert.IsNull(Choose(new PixelSize(1280, 720), 30));
        Assert.AreEqual(640, Choose(new PixelSize(1280, 720), 30, mjpeg, SyntheticCamera.Nv12(640, 480, 30))!.Value.Format.Width);
    }

    [TestMethod]
    public void ADevicesFormatsListEachSizeOnceLargestFirstWithItsWholeRateRange()
    {
        CameraDevice device = SyntheticCamera.Device("a", CameraPosition.External, 0,
            SyntheticCamera.Nv12(640, 480, 30), SyntheticCamera.Format(1280, 720, 10, CameraPixelFormat.Mjpeg),
            SyntheticCamera.Format(1280, 720, 60, CameraPixelFormat.Yuy2));
        CollectionAssert.AreEqual(new[] { new CameraFormat(1280, 720, 1, 60), new CameraFormat(640, 480, 1, 30) }, device.Formats.ToArray());
        Assert.AreEqual(3, device.NativeFormats.Length);
    }
}
