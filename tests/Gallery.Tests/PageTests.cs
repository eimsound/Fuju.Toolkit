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

    // The pull direction rebuilds the list: while a refresh runs the choice is disabled, so the Refresh button cannot be
    // left disabled by a refresh that belonged to the list the choice replaced.
    [TestMethod]
    public void ThePullDirectionCannotBeChangedWhileARefreshRuns()
    {
        using UITest ui = UITest.Mount(PullToRefreshPage.Content, new Size(700, 900));
        Node radio = ui.FindByText("Left to right");
        Assert.IsTrue(radio.IsEffectivelyEnabled);
        ui.Click(ui.FindByTestId("refresh-button"));
        Assert.IsFalse(radio.IsEffectivelyEnabled);
        Assert.IsFalse(ui.FindByTestId("refresh-button").IsEffectivelyEnabled);
        Assert.IsFalse(ui.FindByText("Right to left").IsEffectivelyEnabled);
    }
}
