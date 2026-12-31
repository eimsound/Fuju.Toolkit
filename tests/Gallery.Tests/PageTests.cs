using Fuju.Platform;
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
                // The camera page asks for the camera when it is shown; a question left open would stay the permission's
                // open request for the next test too.
                ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
                if (ui.Platform.PendingPermissionRequests > 0)
                    AnswerCamera(ui, PermissionStatus.Granted);
            }
        });
    }

    // The language and the region chosen above the list are the page's: its component changes its words while it is open.
    [TestMethod]
    public void TheLanguageChosenIsThePagesLanguage()
    {
        UITest.Run(new GalleryApp(), ui =>
        {
            ui.Click(ui.FindByText("Fuju.Rating"));
            ui.Find<Shell>().Region = "de-DE";
            ui.Find<Shell>().Language = "fr";
            ui.RunUntilIdle();
            Assert.IsTrue(ui.FindAllAccessible(Fuju.Accessibility.SemanticRole.Slider)
                .Any(slider => slider.Value is { } value && value.EndsWith("3,5 sur 5", StringComparison.Ordinal)));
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
    }

    // With a camera, the camera page shows it and takes a still of it.
    [TestMethod]
    public void TheCameraPageShowsACameraAndTakesAStill()
    {
        UITest.Run(new GalleryApp(), ui =>
        {
            ui.Click(ui.FindByText("Fuju.Camera"));
            AnswerCamera(ui, PermissionStatus.Granted);
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
            ui.Expect("status").HasText("Showing Simulated camera, 640 × 480, its pictures turned 0° to be upright.");
            ui.Click(ui.FindByText("Take a still"));
            ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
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
            AnswerCamera(ui, PermissionStatus.Granted);
            ui.Expect("status").HasText("No camera is connected.");
        });

        Cameras.Simulate([new SimulatedCamera("Simulated camera")]);
        UITest.Run(new GalleryApp(), ui =>
        {
            ui.Click(ui.FindByText("Fuju.Camera"));
            AnswerCamera(ui, PermissionStatus.Denied);
            ui.Expect("permission").HasText("Permission: Denied");
            ui.Expect("status").ContainsText("Camera access is denied.");
        });
    }

    /// <summary>The user answers the camera question the page's preview asked when it was shown.</summary>
    private static void AnswerCamera(UITest ui, PermissionStatus answer)
    {
        ui.AdvanceTime(TimeSpan.FromMilliseconds(16));
        ui.Platform.AnswerPermissionRequest("camera", answer);
        ui.RunUntilIdle();
    }
}
