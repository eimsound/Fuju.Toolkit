using Fuju;
using Fuju.Dots;
using Fuju.Graphics;
using Fuju.Testing;

namespace Fuju.Dots.Tests;

[TestClass]
public sealed class DotsTests
{
    [TestMethod]
    public void DrawsOneDotForEachCount()
    {
        using var ui = UITest.Mount(() => new Dots { Count = 2 }, new Size(80, 16));
        Image image = ui.Capture();

        Assert.AreNotEqual(image[0, 0], image[8, 8]);
        Assert.AreNotEqual(image[0, 0], image[24, 8]);
        Assert.AreEqual(image[0, 0], image[40, 8]);
    }
}
