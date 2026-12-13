using Fuju.Graphics;
using Fuju.Testing;
using Fuju.Theming;
using static Fuju.Camera.CameraUI;
using static Fuju.UI;

namespace Fuju.Camera.Tests;

/// <summary>
/// The public seam an application's tests use, <see cref="Cameras.Simulate"/>, and the preview's own turn and mirror:
/// a 64 by 48 test picture fills the 320 by 240 preview exactly, five pixels to each of its own.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class SimulatedCameraTests
{
    private static readonly TimeSpan Refresh = TimeSpan.FromMilliseconds(16);
    private static readonly Color Red = Color.Hex(0xFF0000);
    private static readonly Color Green = Color.Hex(0x00FF00);
    private static readonly Color White = Color.Hex(0xFFFFFF);
    private static readonly Color Black = Color.Hex(0x000000);

    [TestCleanup]
    public void End() => Cameras.UseSystemCameras();

    private static UITest Mount(Func<CameraPreviewNode, CameraPreviewNode>? configure = null)
    {
        UITest ui = UITest.Mount(() =>
        {
            CameraPreviewNode preview = CameraPreview().TestId("preview");
            return Column(configure is null ? preview : configure(preview)).Padding(0);
        }, new Size(320, 240));
        ui.AdvanceTime(Refresh);
        return ui;
    }

    private static CameraPreviewNode Preview(UITest ui) => ui.FindByTestId<CameraPreviewNode>("preview");

    [TestMethod]
    public void SimulatedCamerasAreListedAndShowTheTestPicture()
    {
        Cameras.Simulate([new SimulatedCamera("Desk", width: 64, height: 48), new SimulatedCamera("Selfie", CameraPosition.Front)]);
        using UITest ui = Mount();

        Assert.AreEqual(2, Cameras.Devices.Count);
        Assert.AreEqual("Desk", Cameras.Devices[0].Name);
        Assert.AreEqual(CameraPosition.Front, Cameras.Devices[1].Position);
        Assert.AreEqual(CameraStatus.Running, Preview(ui).Status);
        Assert.AreEqual(new CameraFormat(64, 48, 30, 30), Preview(ui).ActiveFormat);

        Image image = ui.Capture();
        Assert.IsTrue(IsNear(Sample(ui, image, 20, 20), Black), "The square in the top-left corner.");
        Assert.IsTrue(IsNear(Sample(ui, image, 40, 120), Red));
        Assert.IsTrue(IsNear(Sample(ui, image, 120, 120), Green));
        Assert.IsTrue(IsNear(Sample(ui, image, 280, 120), White));
    }

    [TestMethod]
    public void NoSimulatedCameraOrNoPermissionIsAStateNotAFailure()
    {
        Cameras.Simulate([]);
        using (UITest ui = Mount())
            Assert.AreEqual(CameraStatus.NoCamera, Preview(ui).Status);

        Cameras.Simulate([new SimulatedCamera("Desk")], CameraPermission.Denied);
        using (UITest ui = Mount())
        {
            Assert.AreEqual(CameraStatus.PermissionDenied, Preview(ui).Status);
            Assert.AreEqual(CameraPermission.Denied, Cameras.Permission);
        }

        Cameras.Simulate([new SimulatedCamera("Desk")], CameraPermission.NotDetermined);
        using (UITest ui = Mount())
        {
            ui.RunUntilIdle();
            ui.AdvanceTime(Refresh);
            Assert.AreEqual(CameraPermission.Granted, Cameras.Permission, "The preview asked, and a simulated user allowed it.");
            Assert.AreEqual(CameraStatus.Running, Preview(ui).Status);
        }
    }

    [TestMethod]
    public void ASimulatedCameraKeepsStreamingSoAStillIsItsTestPicture()
    {
        Cameras.Simulate([new SimulatedCamera("Phone", CameraPosition.Back, rotation: 90, width: 64, height: 48)]);
        using UITest ui = Mount();

        Task<CameraStill?> still = Preview(ui).CaptureStillAsync();
        ui.AdvanceTime(Refresh);
        CameraStill? result = ui.Await(still);
        Assert.IsNotNull(result, "The next frame came.");
        using Bitmap bitmap = result.Bitmap;
        Assert.AreEqual(90, result.Rotation);
        Assert.AreEqual(64, bitmap.Width);
        Assert.AreEqual(48, bitmap.Height);
        Assert.IsTrue(IsNear(At(bitmap, 4, 4), Black), "The square in the top-left corner.");
        Assert.IsTrue(IsNear(At(bitmap, 8, 30), Red));
        Assert.IsTrue(IsNear(At(bitmap, 60, 30), White));
    }

    [TestMethod]
    public void ThePreviewTurnsThePictureFurtherWhenAsked()
    {
        // Upright 48 by 64, fitted 180 by 240 from x 70: the left of the picture (red) at the top, its top-left corner
        // (the black square) at the top right.
        Cameras.Simulate([new SimulatedCamera("Desk", width: 64, height: 48)]);
        Signal<int> rotation = new(90);
        using UITest ui = Mount(p => p.Rotation(() => rotation.Value));

        Image image = ui.Capture();
        Assert.IsTrue(IsNear(Sample(ui, image, 100, 30), Red));
        Assert.IsTrue(IsNear(Sample(ui, image, 240, 20), Black));
        Assert.IsTrue(IsNear(Sample(ui, image, 160, 210), White));
        Assert.IsTrue(IsNear(Sample(ui, image, 30, 120), ui.Host.Theme.Get(CameraTokens.Background)));

        rotation.Value = 0;
        image = ui.Capture();
        Assert.IsTrue(IsNear(Sample(ui, image, 20, 20), Black));
        Assert.IsTrue(IsNear(Sample(ui, image, 40, 120), Red));
    }

    [TestMethod]
    public void MirroringFollowsTheCameraUnlessTheApplicationSays()
    {
        Cameras.Simulate([new SimulatedCamera("Selfie", CameraPosition.Front, width: 64, height: 48)]);
        Signal<bool?> mirror = new(null);
        using UITest ui = Mount(p => p.Mirror(() => mirror.Value));

        Image image = ui.Capture();
        Assert.IsTrue(IsNear(Sample(ui, image, 300, 20), Black), "A front camera's picture, mirrored: the square at the top right.");
        Assert.IsTrue(IsNear(Sample(ui, image, 40, 120), White));

        mirror.Value = false;
        image = ui.Capture();
        Assert.IsTrue(IsNear(Sample(ui, image, 20, 20), Black), "Not mirrored.");
        Assert.IsTrue(IsNear(Sample(ui, image, 40, 120), Red));
    }

    [TestMethod]
    public void TheFitFollowsABinding()
    {
        // A 2:1 picture in the 4:3 preview: fitted, bands above and below; filling, none.
        Cameras.Simulate([new SimulatedCamera("Wide", width: 64, height: 32)]);
        Signal<bool> fill = new(false);
        using UITest ui = Mount(p => p.Fit(() => fill.Value ? CameraFit.Fill : CameraFit.Fit));
        Color background = ui.Host.Theme.Get(CameraTokens.Background);

        Assert.IsTrue(IsNear(Sample(ui, ui.Capture(), 200, 20), background));
        fill.Value = true;
        Assert.IsTrue(IsNear(Sample(ui, ui.Capture(), 200, 20), Color.Hex(0x0000FF)));
    }

    private static Pixel Sample(UITest ui, Image image, float x, float y)
    {
        float scale = ui.Window.Scale;
        return image[(int)(x * scale), (int)(y * scale)];
    }

    private static Pixel At(Bitmap bitmap, int x, int y)
    {
        int at = ((y * bitmap.Width) + x) * 4;
        return new Pixel(bitmap.Pixels[at], bitmap.Pixels[at + 1], bitmap.Pixels[at + 2], bitmap.Pixels[at + 3]);
    }

    private static bool IsNear(Pixel pixel, Color color) => Pixel.Distance(pixel, Pixel.Of(color)) <= 12;
}
