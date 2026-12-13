using Fuju.Graphics;

namespace Fuju.Camera.Tests;

[TestClass]
public sealed class PixelConversionTests
{
    [TestMethod]
    public void Yuy2RowsConvertEachPixelWithItsPairsChroma()
    {
        // Two pairs (Y'0 Cb Y'1 Cr) of BT.601 limited range, one row, a padded stride: black and white over grey chroma,
        // then the 75% red of the colour bars twice.
        byte[] packed = [16, 128, 235, 128, 82, 90, 82, 240, 0xEE, 0xEE];
        byte[] rgba = new byte[4 * 4];
        PixelConversion.Yuy2ToRgba(packed, 10, 4, 1, new VideoColorimetry(VideoColorMatrix.Bt601, VideoColorRange.Limited), rgba);
        CollectionAssert.AreEqual(new byte[] { 0, 0, 0, 255 }, rgba[0..4]);
        CollectionAssert.AreEqual(new byte[] { 255, 255, 255, 255 }, rgba[4..8]);
        Assert.IsTrue(rgba[8] >= 252 && rgba[9] <= 2 && rgba[10] <= 2 && rgba[11] == 255, "red");
        Assert.IsTrue(rgba[12] >= 252 && rgba[13] <= 2 && rgba[14] <= 2 && rgba[15] == 255, "red");
    }
}
