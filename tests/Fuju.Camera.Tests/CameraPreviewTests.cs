using Fuju.Accessibility;
using Fuju.Fluent;
using Fuju.Graphics;
using Fuju.Platform;
using Fuju.Testing;
using Fuju.Theming;
using static Fuju.Camera.CameraUI;
using static Fuju.UI;

namespace Fuju.Camera.Tests;

[TestClass]
[DoNotParallelize]
public sealed class CameraPreviewTests
{
    private static readonly TimeSpan Refresh = TimeSpan.FromMilliseconds(16);

    private SyntheticCamera _camera = null!;

    [TestInitialize]
    public void Start()
    {
        _camera = new SyntheticCamera();
        CameraBackends.Override(_camera);
    }

    [TestCleanup]
    public void End()
    {
        CameraBackends.ClearOverride();
    }

    private static UITest Mount(Func<CameraPreviewNode, CameraPreviewNode>? configure = null)
    {
        return UITest.Mount(() =>
        {
            CameraPreviewNode preview = CameraPreview().TestId("preview");
            return Column(configure is null ? preview : configure(preview)).Padding(0);
        }, new Size(320, 240)).Granted();
    }

    /// <summary>A preview and what a user sees of the permission: its status, and a button to its settings. (A permission is read in a window's scope.)</summary>
    private static UITest MountAsking() => UITest.Mount(() => Column(
        Text(() => Cameras.Permission.Status.ToString()).TestId("permission"),
        Show(() => Cameras.Permission.CanOpenSettings, () => Button("Open settings", () => _ = Cameras.Permission.OpenSettingsAsync())),
        CameraPreview().TestId("preview")), new Size(320, 240));

    private static CameraPreviewNode Preview(UITest ui) => ui.FindByTestId<CameraPreviewNode>("preview");

    /// <summary>One display refresh: the preview takes the newest frame.</summary>
    private static void Refreshes(UITest ui) => ui.AdvanceTime(Refresh);

    [TestMethod]
    public void APreviewAsksForPermissionOnceAndOpensTheCameraWhenGranted()
    {
        _camera.Plug(SyntheticCamera.Device("a"));
        using UITest ui = MountAsking();

        Assert.AreEqual(CameraStatus.AwaitingPermission, Preview(ui).Status);
        CollectionAssert.AreEqual(new[] { "camera" }, ui.Platform.PermissionRequests);
        Assert.AreEqual(0, _camera.Streams.Count);

        ui.Answer(PermissionStatus.Granted);
        ui.Expect("permission").HasText("Granted");
        Assert.AreEqual(CameraStatus.Starting, Preview(ui).Status);
        Assert.IsNotNull(_camera.Open);
        Assert.AreEqual(1, ui.Platform.PermissionRequests.Count, "Asked once.");

        _camera.Open.PushNv12();
        Refreshes(ui);
        Assert.AreEqual(CameraStatus.Running, Preview(ui).Status);
    }

    [TestMethod]
    public void ARequestOneTestLeavesUnansweredDoesNotBlockTheNext()
    {
        _camera.Plug(SyntheticCamera.Device("a"));
        using (UITest first = MountAsking())
        {
            Assert.AreEqual(1, first.Platform.PendingPermissionRequests);
        }

        // The first test ends with the question open: the next one cancels it and asks anew (docs/guide/system-resources.md of Fuju).
        using UITest second = MountAsking();
        Assert.AreEqual(1, second.Platform.PendingPermissionRequests);
        second.Answer(PermissionStatus.Granted);
        second.Expect("permission").HasText("Granted");
    }

    [TestMethod]
    public void ARefusedPermissionKeepsTheCameraClosedUntilTheUserAllowsItInSettings()
    {
        _camera.Plug(SyntheticCamera.Device("a"));
        using UITest ui = MountAsking();

        ui.Answer(PermissionStatus.Denied);
        Assert.AreEqual(CameraStatus.PermissionDenied, Preview(ui).Status);
        Assert.AreEqual(0, _camera.Streams.Count);

        ui.Click(ui.FindByText("Open settings"));
        CollectionAssert.AreEqual(new[] { "camera" }, ui.Platform.OpenedPermissionSettings);

        ui.Platform.SetPermission("camera", PermissionStatus.Granted);
        ui.RunUntilIdle();
        Assert.AreEqual(CameraStatus.Starting, Preview(ui).Status);
        Assert.IsNotNull(_camera.Open);
        Assert.AreEqual(1, ui.Platform.PermissionRequests.Count, "The preview does not ask again.");
    }

    [TestMethod]
    public void ARestrictedPermissionIsDeniedForThePreviewAndAsksNothing()
    {
        _camera.Plug(SyntheticCamera.Device("a"));
        using UITest ui = MountAsking();
        ui.Answer(PermissionStatus.Restricted);
        ui.Expect("permission").HasText("Restricted");
        Assert.AreEqual(CameraStatus.PermissionDenied, Preview(ui).Status);
        Assert.AreEqual(0, _camera.Streams.Count);
    }

    [TestMethod]
    public void APermissionTheUserRevokesInSettingsClosesTheCamera()
    {
        _camera.Plug(SyntheticCamera.Device("a"));
        using UITest ui = Mount();
        Assert.IsNotNull(_camera.Open);

        ui.Platform.SetPermission("camera", PermissionStatus.Denied);
        ui.RunUntilIdle();
        Assert.AreEqual(CameraStatus.PermissionDenied, Preview(ui).Status);
        Assert.IsNull(_camera.Open);
    }

    [TestMethod]
    public void WithoutACameraOrWithoutSupportThePreviewSaysSoAndDoesNothingElse()
    {
        using (UITest ui = Mount())
        {
            Assert.AreEqual(CameraStatus.NoCamera, Preview(ui).Status);
            Assert.AreEqual(0, _camera.Streams.Count);
        }

        CameraBackends.Override(null);
        Assert.IsFalse(Cameras.IsSupported);
        Assert.AreEqual(0, Cameras.Devices.Count);
        using (UITest ui = Mount())
            Assert.AreEqual(CameraStatus.Unsupported, Preview(ui).Status);
    }

    [TestMethod]
    public void TheCameraClosesWhileTheWindowIsHiddenMinimisedOrOccludedOrTheApplicationIsSuspended()
    {
        _camera.Plug(SyntheticCamera.Device("a"));
        using UITest ui = Mount();
        AppWindow window = AppWindow.Of(Preview(ui));
        _camera.Open!.PushNv12();
        Refreshes(ui);
        Assert.AreEqual(CameraStatus.Running, Preview(ui).Status);

        window.IsVisible = false;
        ui.RunUntilIdle();
        Assert.AreEqual(CameraStatus.Paused, Preview(ui).Status);
        Assert.IsTrue(_camera.Streams[0].IsDisposed);
        Assert.AreEqual(0, _camera.Streams[0].Outstanding, "Every frame went back to the camera.");

        window.IsVisible = true;
        ui.RunUntilIdle();
        Assert.AreEqual(CameraStatus.Starting, Preview(ui).Status);
        Assert.AreEqual(2, _camera.Streams.Count);

        window.State = WindowState.Minimized;
        ui.RunUntilIdle();
        Assert.AreEqual(CameraStatus.Paused, Preview(ui).Status);
        Assert.IsNull(_camera.Open);
        window.State = WindowState.Normal;
        ui.RunUntilIdle();
        Assert.IsNotNull(_camera.Open);

        ui.WindowOccluded = true;
        ui.RunUntilIdle();
        Assert.AreEqual(CameraStatus.Paused, Preview(ui).Status);
        Assert.IsNull(_camera.Open);
        ui.WindowOccluded = false;
        ui.RunUntilIdle();
        Assert.AreEqual(4, _camera.Streams.Count);

        ui.Suspended = true;
        Assert.AreEqual(CameraStatus.Paused, Preview(ui).Status);
        Assert.IsNull(_camera.Open);
        ui.Suspended = false;
        Assert.AreEqual(5, _camera.Streams.Count);
    }

    [TestMethod]
    public void LeavingTheWindowClosesTheCameraAndGivesEveryFrameBack()
    {
        _camera.Plug(SyntheticCamera.Device("a"));
        Signal<bool> shown = new(true);
        using UITest ui = UITest.Mount(() => Column(Show(() => shown.Value, () => CameraPreview().TestId("preview"))), new Size(320, 240)).Granted();
        SyntheticStream stream = _camera.Open!;
        stream.PushSurface(1);
        Refreshes(ui);
        stream.PushNv12();
        Assert.AreEqual(2, stream.Outstanding, "One frame shown, one waiting.");

        shown.Value = false;
        ui.RunUntilIdle();
        Assert.IsTrue(stream.IsDisposed);
        Assert.AreEqual(0, stream.Outstanding);
    }

    [TestMethod]
    public void ALostCameraShowsAsDisconnectedAndResumesWhenItComesBack()
    {
        CameraDevice camera = SyntheticCamera.Device("a");
        _camera.Plug(camera);
        using UITest ui = Mount(p => p.Device(camera));
        _camera.Open!.PushNv12();
        Refreshes(ui);

        _camera.Open.Fail(CameraFailure.Disconnected);
        ui.RunUntilIdle();
        Assert.AreEqual(CameraStatus.Disconnected, Preview(ui).Status);
        Assert.IsNull(_camera.Open);

        _camera.Unplug(camera);
        ui.RunUntilIdle();
        Assert.AreEqual(CameraStatus.Disconnected, Preview(ui).Status);
        Assert.AreEqual(1, _camera.Streams.Count);

        _camera.Plug(SyntheticCamera.Device("a"));
        ui.RunUntilIdle();
        Assert.AreEqual(CameraStatus.Starting, Preview(ui).Status);
        Assert.AreEqual(2, _camera.Streams.Count);
    }

    [TestMethod]
    public void ACameraInUseIsTriedAgainWhenTheCamerasChangeNotInALoop()
    {
        _camera.Plug(SyntheticCamera.Device("a"));
        using UITest ui = Mount();
        _camera.Open!.Fail(CameraFailure.InUse);
        ui.RunUntilIdle();
        Refreshes(ui);
        Assert.AreEqual(CameraStatus.InUse, Preview(ui).Status);
        Assert.AreEqual(1, _camera.Streams.Count);

        _camera.Plug(SyntheticCamera.Device("b"));
        ui.RunUntilIdle();
        Assert.AreEqual(2, _camera.Streams.Count);
        Assert.AreEqual("a", _camera.Open!.Device.Id, "The default camera stays the first.");
    }

    [TestMethod]
    public void TheCameraListFollowsHotPlugAndTheChosenCameraIsOpened()
    {
        CameraDevice back = SyntheticCamera.Device("back", CameraPosition.Back);
        _camera.Plug(SyntheticCamera.Device("front"));
        Signal<CameraDevice?> chosen = new(null);
        using UITest ui = UITest.Mount(() => Column(
            Text(() => Cameras.Devices.Count + " cameras").TestId("count"),
            CameraPreview().Device(() => chosen.Value).TestId("preview")), new Size(320, 280)).Granted();

        ui.Expect("count").HasText("1 cameras");
        _camera.Plug(back);
        ui.RunUntilIdle();
        ui.Expect("count").HasText("2 cameras");
        Assert.AreEqual(CameraPosition.Back, Cameras.Devices[1].Position);

        chosen.Value = Cameras.Devices[1];
        ui.RunUntilIdle();
        Assert.AreEqual("back", _camera.Open!.Device.Id);
        Assert.AreEqual(back, Preview(ui).ActiveDevice);
        Assert.AreEqual(2, _camera.Streams.Count);
        Assert.IsTrue(_camera.Streams[0].IsDisposed);
    }

    [TestMethod]
    public void TheWantedResolutionAndFrameRateChooseTheFormat()
    {
        _camera.Plug(SyntheticCamera.Device("a", CameraPosition.Front, 0,
            SyntheticCamera.Nv12(640, 480, 30), SyntheticCamera.Nv12(1280, 720, 30), SyntheticCamera.Nv12(1920, 1080, 30)));
        Signal<PixelSize> size = new(new PixelSize(1280, 720));
        using UITest ui = Mount(p => p.Resolution(() => size.Value).FrameRate(24));
        Assert.AreEqual(1280, _camera.Open!.Format.Width);
        Assert.AreEqual(24, _camera.Open.FrameRate);
        Assert.AreEqual(new CameraFormat(1280, 720, 1, 30), Preview(ui).ActiveFormat);

        size.Value = new PixelSize(1600, 900);
        ui.RunUntilIdle();
        Assert.AreEqual(1920, _camera.Open!.Format.Width);
    }

    [TestMethod]
    public void TheSyntheticPatternIsDrawnFittedOrFillingThePreview()
    {
        // A 2:1 frame in a 4:3 area: fitted, it leaves bands above and below; filling, it covers them.
        _camera.Plug(SyntheticCamera.Device("a", CameraPosition.Front, 0, SyntheticCamera.Nv12(64, 32, 30)));
        using UITest ui = Mount();
        _camera.Open!.PushNv12();
        Refreshes(ui);

        Image image = ui.Capture();
        Color background = ui.Host.Theme.Get(CameraTokens.Background);
        for (int bar = 0; bar < 4; bar++)
            Assert.IsTrue(IsNear(Sample(ui, image, 40 + (bar * 80), 120), SyntheticCamera.Bars[bar]), $"Bar {bar}: {Sample(ui, image, 40 + (bar * 80), 120)}");
        Assert.IsTrue(IsNear(Sample(ui, image, 40, 20), background), "Fitted: the band above the frame.");

        Preview(ui).Fit = CameraFit.Fill;
        image = ui.Capture();
        Assert.IsTrue(IsNear(Sample(ui, image, 200, 20), SyntheticCamera.Bars[2]), "Filling: the frame covers the area, the outer bars cut off.");
        Assert.IsTrue(IsNear(Sample(ui, image, 4, 120), SyntheticCamera.Bars[0]));
    }

    [TestMethod]
    public void AFrameIsTurnedUprightByItsRotation()
    {
        // A 2:1 frame to be turned a quarter clockwise: upright it is 1:2, its bars from left to right now from top to
        // bottom, fitted into the middle of the 4:3 area.
        _camera.Plug(SyntheticCamera.Device("a", CameraPosition.Back, 90, SyntheticCamera.Nv12(64, 32, 30)));
        using UITest ui = Mount();
        _camera.Open!.PushNv12(rotation: 90);
        Refreshes(ui);

        Image image = ui.Capture();
        Color background = ui.Host.Theme.Get(CameraTokens.Background);
        for (int bar = 0; bar < 4; bar++)
            Assert.IsTrue(IsNear(Sample(ui, image, 160, 30 + (bar * 60)), SyntheticCamera.Bars[bar]), $"Bar {bar}: {Sample(ui, image, 160, 30 + (bar * 60))}");
        Assert.IsTrue(IsNear(Sample(ui, image, 60, 120), background), "Fitted: the band left of the upright frame.");
        Assert.IsTrue(IsNear(Sample(ui, image, 260, 120), background), "Fitted: the band right of the upright frame.");
    }

    [TestMethod]
    public void AFrontCamerasFrameIsMirrored()
    {
        _camera.Plug(SyntheticCamera.Device("a", CameraPosition.Front, 0, SyntheticCamera.Nv12(64, 32, 30)));
        using UITest ui = Mount();
        _camera.Open!.PushNv12(mirrored: true);
        Refreshes(ui);

        Image image = ui.Capture();
        for (int bar = 0; bar < 4; bar++)
            Assert.IsTrue(IsNear(Sample(ui, image, 40 + (bar * 80), 120), SyntheticCamera.Bars[3 - bar]), $"Bar {bar}: {Sample(ui, image, 40 + (bar * 80), 120)}");
    }

    /// <summary>
    /// A solid frame's colour from its samples, as ITU-R BT.601-7 and BT.709-6 define them (the luma coefficients Kr and
    /// Kb, 8-bit quantisation: limited range puts black at 16, white at 235, chroma 16 to 240 about 128), written out here
    /// and not taken from Fuju.
    /// </summary>
    private static (double R, double G, double B) Expected(byte y8, byte cb8, byte cr8, VideoColorMatrix matrix, VideoColorRange range)
    {
        (double kr, double kb) = matrix == VideoColorMatrix.Bt709 ? (0.2126, 0.0722) : (0.299, 0.114);
        double y = range == VideoColorRange.Full ? y8 / 255.0 : (y8 - 16) / 219.0;
        double cb = (cb8 - 128) / (range == VideoColorRange.Full ? 255.0 : 224.0);
        double cr = (cr8 - 128) / (range == VideoColorRange.Full ? 255.0 : 224.0);
        double r = y + (2 * (1 - kr) * cr), b = y + (2 * (1 - kb) * cb);
        double g = (y - (kr * r) - (kb * b)) / (1 - kr - kb);
        return (Math.Clamp(r, 0, 1) * 255, Math.Clamp(g, 0, 1) * 255, Math.Clamp(b, 0, 1) * 255);
    }

    [TestMethod]
    public void AnNv12OrYuy2FrameIsConvertedWithItsMatrixAndRange()
    {
        _camera.Plug(SyntheticCamera.Device("a"));
        using UITest ui = Mount();
        SyntheticStream stream = _camera.Open!;
        (byte Y, byte Cb, byte Cr)[] samples = [(235, 128, 128), (16, 128, 128), (82, 90, 240), (145, 54, 34), (41, 240, 110), (128, 100, 160)];
        int frames = 0;
        foreach (CameraFrameMemory memory in new[] { CameraFrameMemory.Nv12, CameraFrameMemory.Yuy2 })
        {
            foreach (VideoColorMatrix matrix in new[] { VideoColorMatrix.Bt601, VideoColorMatrix.Bt709 })
            {
                foreach (VideoColorRange range in new[] { VideoColorRange.Limited, VideoColorRange.Full })
                {
                    foreach ((byte y, byte cb, byte cr) in samples)
                    {
                        stream.PushSolid(memory, y, cb, cr, new VideoColorimetry(matrix, range));
                        Refreshes(ui);
                        frames++;
                        Assert.AreEqual(frames, ui.Renderer.VideoTextureUpdateCount, "The frame went through a video texture.");
                        Pixel pixel = Sample(ui, ui.Capture(), 160, 120);
                        (double r, double g, double b) = Expected(y, cb, cr, matrix, range);
                        Assert.IsTrue(Math.Abs(pixel.R - r) <= 3 && Math.Abs(pixel.G - g) <= 3 && Math.Abs(pixel.B - b) <= 3,
                            $"{memory} {matrix} {range} ({y}, {cb}, {cr}): {pixel}, expected ({r:F0}, {g:F0}, {b:F0})");
                    }
                }
            }
        }
    }

    [TestMethod]
    public void SurfacesAreImportedOnceEachAndShownAgainInPlace()
    {
        _camera.Plug(SyntheticCamera.Device("a"));
        using UITest ui = Mount();
        SyntheticStream stream = _camera.Open!;
        for (int i = 0; i < 12; i++)
        {
            stream.PushSurface(1 + (i % 3)); // A capture's pool of three surfaces, reused in turn.
            Refreshes(ui);
        }

        Assert.AreEqual(3, ui.Renderer.ExternalTextureImportCount);
        Assert.AreEqual(0, ui.Renderer.ExternalTextureReplaceCount);
        Assert.AreEqual(2, stream.Outstanding, "The surface shown and the one before it are held.");
        Assert.AreEqual(CameraStatus.Running, Preview(ui).Status);
    }

    [TestMethod]
    public void SteadyFramesAllocateNothingOnTheUIThread()
    {
        _camera.Plug(SyntheticCamera.Device("a"));
        using UITest ui = Mount();
        SyntheticStream stream = _camera.Open!;
        Allocations.AssertNone(20, _ =>
        {
            stream.PushNv12();
            ui.Window.Frame();
        }, "NV12 frames written into the video texture");
        Allocations.AssertNone(20, _ =>
        {
            stream.PushSolid(CameraFrameMemory.Nv12, 82, 90, 240, new VideoColorimetry(VideoColorMatrix.Bt601, VideoColorRange.Limited));
            ui.Window.Frame();
        }, "NV12 frames of a camera's own colorimetry");
        Allocations.AssertNone(20, _ =>
        {
            stream.PushSolid(CameraFrameMemory.Yuy2, 82, 90, 240, new VideoColorimetry(VideoColorMatrix.Bt709, VideoColorRange.Full));
            ui.Window.Frame();
        }, "YUY2 frames written into the video texture");
        Allocations.AssertNone(20, i =>
        {
            stream.PushSurface(1 + (i % 3));
            ui.Window.Frame();
        }, "surfaces shown in turn");
    }

    [TestMethod]
    public void AStillIsTheNextFrameAsABitmapWithItsRotation()
    {
        _camera.Plug(SyntheticCamera.Device("a", CameraPosition.Back, 90));
        using UITest ui = Mount();
        Task<CameraStill?> still = Preview(ui).CaptureStillAsync();
        Assert.IsFalse(still.IsCompleted);

        _camera.Open!.PushNv12(rotation: 90);
        Refreshes(ui);
        CameraStill? result = ui.Await(still);
        Assert.IsNotNull(result);
        using Bitmap bitmap = result.Bitmap;
        Assert.AreEqual(90, result.Rotation);
        Assert.AreEqual(64, bitmap.Width);
        Assert.AreEqual(48, bitmap.Height);
        for (int bar = 0; bar < 4; bar++)
        {
            int at = ((24 * 64) + 8 + (bar * 16)) * 4;
            var pixel = new Pixel(bitmap.Pixels[at], bitmap.Pixels[at + 1], bitmap.Pixels[at + 2], bitmap.Pixels[at + 3]);
            Assert.IsTrue(IsNear(pixel, SyntheticCamera.Bars[bar]), $"Bar {bar}: {pixel}");
        }

        AppWindow.Of(Preview(ui)).IsVisible = false;
        ui.RunUntilIdle();
        Assert.IsNull(Preview(ui).CaptureStillAsync().Result, "No still while the camera is closed.");
    }

    [TestMethod]
    public void ThePreviewIsAnImageNamedByTheApplication()
    {
        _camera.Plug(SyntheticCamera.Device("a"));
        using UITest ui = Mount(p => p.AccessibleName("Viewfinder"));
        Assert.AreEqual(SemanticRole.Image, ui.FindAccessible(SemanticRole.Image, "Viewfinder").Role);
        ui.Audit();
    }

    private static Pixel Sample(UITest ui, Image image, float x, float y)
    {
        float scale = ui.Window.Scale;
        return image[(int)(x * scale), (int)(y * scale)];
    }

    private static bool IsNear(Pixel pixel, Color color) => Pixel.Distance(pixel, Pixel.Of(color)) <= 12;
}
