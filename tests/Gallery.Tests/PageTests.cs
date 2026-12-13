using Fuju;
using Fuju.Testing;
using Gallery;

namespace Gallery.Tests;

[TestClass]
public sealed class PageTests
{
    // Opens the gallery and each page in turn, as a user would, and draws it: a change to a component that breaks its
    // page fails here.
    [TestMethod]
    public void EveryPageOpensAndDraws()
    {
        UITest.Run(new GalleryApp(), ui =>
        {
            foreach (Page page in Pages.All)
            {
                ui.Click(ui.FindByText(page.Name));
                Assert.AreEqual(Array.IndexOf(Pages.All, page), ui.Find<Shell>().Selected);
                ui.Expect("page:" + page.Name).IsVisible();
                ui.Capture();
            }
        });
    }
}
