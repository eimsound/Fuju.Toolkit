using Fuju;
using Fuju.Camera;
using Fuju.Testing;
using Gallery;

namespace Gallery.Tests;

[TestClass]
[DoNotParallelize]
public sealed class PageTests
{
    // The camera page shows a simulated camera, so that no test touches the machine's cameras or asks for them.
    [TestInitialize]
    public void Start() => Cameras.Simulate([new SimulatedCamera("Simulated camera")]);

    [TestCleanup]
    public void End() => Cameras.UseSystemCameras();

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

    // With a camera, the camera page shows it and takes a still of it.
    [TestMethod]
    public void TheCameraPageShowsACameraAndTakesAStill()
    {
        UITest.Run(new GalleryApp(), ui =>
        {
            ui.Click(ui.FindByText("Fuju.Camera"));
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            ui.Expect("status").HasText("Showing Simulated camera, 640 × 480, its pictures turned 0° to be upright.");
            ui.Click(ui.FindByText("Take a still"));
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            ui.RunUntilIdle();
            ui.Expect("still").HasText("Took a still of 640 × 480, to be turned 0° to be upright.");
        });
    }

    // Without a camera, or without the permission, the camera page says so.
    [TestMethod]
    public void TheCameraPageSaysWhyNoCameraIsShown()
    {
        Cameras.Simulate([]);
        UITest.Run(new GalleryApp(), ui =>
        {
            ui.Click(ui.FindByText("Fuju.Camera"));
            ui.Expect("status").HasText("No camera is connected.");
        });

        Cameras.Simulate([new SimulatedCamera("Simulated camera")], CameraPermission.Denied);
        UITest.Run(new GalleryApp(), ui =>
        {
            ui.Click(ui.FindByText("Fuju.Camera"));
            ui.Expect("permission").HasText("Permission: Denied");
            ui.Expect("status").ContainsText("Camera access is denied.");
        });
    }
}
