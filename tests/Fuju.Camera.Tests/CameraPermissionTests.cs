using Fuju.Testing;
using static Fuju.Camera.CameraUI;
using static Fuju.UI;

namespace Fuju.Camera.Tests;

/// <summary>
/// The camera permission, <see cref="Cameras.Permission"/>, and what a preview does with it: answered by the test
/// platform by the name an application's tests use, and by a camera system's own code where the platform has no channel
/// by name, as on macOS, iOS and Linux.
/// </summary>
[TestClass]
[DoNotParallelize]
public sealed class CameraPermissionTests
{
    private const string Name = "camera";

    private readonly SyntheticPermission _system = new();
    private SyntheticCamera _camera = null!;
    private string? _shown; // What a binding to the permission's status shows.

    [TestInitialize]
    public void Start()
    {
        _camera = new SyntheticCamera { PermissionSource = new CameraPermissionSource(_system, new Uri("settings:camera")) };
        _camera.Plug(SyntheticCamera.Device("a"));
        CameraBackends.Override(_camera);
    }

    [TestCleanup]
    public void End() => CameraBackends.ClearOverride();

    /// <summary>A window without a preview, which <paramref name="shown"/> then shows: the user decides before or after.</summary>
    private UITest Mount(Signal<bool> shown, bool byName = true) => UITest.Mount(
        () => Column(
            Text(() => _shown = Cameras.Permission.Status.ToString()),
            Show(() => shown.Value, () => CameraPreview().TestId("preview"))),
        new Size(320, 240), new TestOptions { AnswersPermissionsByName = byName });

    private static CameraStatus Preview(UITest ui) => ui.FindByTestId<CameraPreviewNode>("preview").Status;

    [TestMethod]
    [DataRow(PermissionStatus.Granted, CameraStatus.Starting)]
    [DataRow(PermissionStatus.Restricted, CameraStatus.PermissionDenied)]
    [DataRow(PermissionStatus.Denied, CameraStatus.PermissionDenied)]
    public void APermissionAlreadyDecidedIsNotAskedForAgain(PermissionStatus status, CameraStatus expected)
    {
        Signal<bool> shown = new(false);
        using UITest ui = Mount(shown);
        ui.Platform.SetPermission(Name, status);
        shown.Value = true;
        ui.RunUntilIdle();

        Assert.AreEqual(expected, Preview(ui));
        Assert.AreEqual(status == PermissionStatus.Granted, _camera.Open is not null);
        Assert.AreEqual(0, ui.Platform.PermissionRequests.Count);
        Assert.AreEqual(status.ToString(), _shown, "A binding follows the status.");
    }

    [TestMethod]
    [DataRow(PermissionStatus.Granted, CameraStatus.Starting)]
    [DataRow(PermissionStatus.Denied, CameraStatus.PermissionDenied)]
    public void TheUsersAnswerReachesThePreviewAndEveryBinding(PermissionStatus answer, CameraStatus expected)
    {
        Signal<bool> shown = new(false);
        using UITest ui = Mount(shown);
        ui.Platform.AnswerPermissionRequests(Name, answer);
        Assert.AreEqual(nameof(PermissionStatus.NotDetermined), _shown);
        Assert.AreEqual(0, ui.Platform.PermissionRequests.Count, "Reading the status asks nothing.");

        shown.Value = true;
        ui.RunUntilIdle();
        Assert.AreEqual(expected, Preview(ui));
        Assert.AreEqual(answer.ToString(), _shown);
        CollectionAssert.AreEqual(new[] { Name }, ui.Platform.PermissionRequests);
    }

    [TestMethod]
    public void ARevokedPermissionClosesTheCameraAndGivingItBackOpensItWithoutAQuestion()
    {
        Signal<bool> shown = new(true);
        using UITest ui = Mount(shown).Granted();
        for (int i = 0; i < 2; i++)
        {
            SyntheticStream stream = _camera.Open!;
            ui.Platform.SetPermission(Name, PermissionStatus.Denied);
            ui.RunUntilIdle();
            Assert.IsTrue(stream.IsDisposed);
            Assert.AreEqual(CameraStatus.PermissionDenied, Preview(ui));

            ui.Platform.SetPermission(Name, PermissionStatus.Granted);
            ui.RunUntilIdle();
            Assert.IsNotNull(_camera.Open);
            Assert.AreEqual(CameraStatus.Starting, Preview(ui));
        }

        Assert.AreEqual(1, ui.Platform.PermissionRequests.Count);
    }

    [TestMethod]
    public void ChangesTheSystemDoesNotAnnounceAreSeenWhenTheApplicationIsActiveAgain()
    {
        Signal<bool> shown = new(true);
        using UITest ui = Mount(shown).Granted();
        ui.Suspended = true;
        ui.Platform.SetPermission(Name, PermissionStatus.Denied, announced: false);
        ui.Suspended = false;
        ui.RunUntilIdle();
        Assert.AreEqual(CameraStatus.PermissionDenied, Preview(ui));
        Assert.IsNull(_camera.Open);
    }

    [TestMethod]
    public void TwoPreviewsShareOneQuestion()
    {
        using UITest ui = UITest.Mount(() => Column(CameraPreview().TestId("one"), CameraPreview().TestId("two")), new Size(320, 240));
        Assert.AreEqual(1, ui.Platform.PermissionRequests.Count);
        ui.Answer(PermissionStatus.Granted);
        Assert.AreEqual(CameraStatus.Starting, ui.FindByTestId<CameraPreviewNode>("one").Status);
        Assert.AreEqual(CameraStatus.Starting, ui.FindByTestId<CameraPreviewNode>("two").Status);
    }

    [TestMethod]
    public void AnAnswerAfterThePreviewHasGoneOpensNoCamera()
    {
        Signal<bool> shown = new(true);
        using UITest ui = Mount(shown);
        shown.Value = false;
        ui.RunUntilIdle();
        ui.Answer(PermissionStatus.Granted);
        Assert.AreEqual(0, _camera.Streams.Count);
        Assert.AreEqual(nameof(PermissionStatus.Granted), _shown);
    }

    [TestMethod]
    public void TheSettingsPageOfTheCameraOpensByName()
    {
        Signal<bool> shown = new(false);
        using UITest ui = Mount(shown);
        Assert.IsTrue(Cameras.Permission.CanOpenSettings);
        _ = Cameras.Permission.OpenSettingsAsync();
        CollectionAssert.AreEqual(new[] { Name }, ui.Platform.OpenedPermissionSettings);
    }

    [TestMethod]
    [DataRow(PermissionStatus.Granted, CameraStatus.Starting)]
    [DataRow(PermissionStatus.Denied, CameraStatus.PermissionDenied)]
    [DataRow(PermissionStatus.Restricted, CameraStatus.PermissionDenied)]
    public void TheCameraSystemIsAskedWhereThePlatformHasNoChannelByName(PermissionStatus answer, CameraStatus expected)
    {
        Signal<bool> shown = new(true);
        using UITest ui = Mount(shown, byName: false);
        Assert.AreEqual(CameraStatus.AwaitingPermission, Preview(ui));
        Assert.AreEqual(1, _system.Questions);
        Assert.AreEqual(0, ui.Platform.PermissionRequests.Count);

        _system.Answer(answer);
        SpinWait.SpinUntil(() =>
        {
            ui.RunUntilIdle();
            return Preview(ui) != CameraStatus.AwaitingPermission;
        }, TimeSpan.FromSeconds(10));
        Assert.AreEqual(expected, Preview(ui));
        Assert.AreEqual(answer.ToString(), _shown);
        Assert.AreEqual(1, _system.Questions, "Asked once.");
    }

    [TestMethod]
    public void AChangeTheCameraSystemReportsIsReadAtOnce()
    {
        _system.Status = PermissionStatus.Granted;
        Signal<bool> shown = new(true);
        using UITest ui = Mount(shown, byName: false);
        Assert.IsNotNull(_camera.Open);

        _system.Status = PermissionStatus.Denied;
        _camera.Report();
        ui.RunUntilIdle();
        Assert.AreEqual(nameof(PermissionStatus.Denied), _shown);
        Assert.AreEqual(CameraStatus.PermissionDenied, Preview(ui));
        Assert.IsNull(_camera.Open);

        _system.Status = PermissionStatus.Granted;
        _camera.Report();
        ui.RunUntilIdle();
        Assert.AreEqual(CameraStatus.Starting, Preview(ui));
        Assert.IsNotNull(_camera.Open);
        Assert.AreEqual(0, _system.Questions);
    }

    [TestMethod]
    public void AQuestionTheSystemCouldNotShowLeavesThePreviewWaiting()
    {
        Signal<bool> shown = new(true);
        using UITest ui = Mount(shown, byName: false);
        Task<PermissionStatus> request = Cameras.Permission.RequestAsync();
        _system.Fail();
        SpinWait.SpinUntil(() =>
        {
            ui.RunUntilIdle();
            return request.IsCompleted;
        }, TimeSpan.FromSeconds(10));
        Assert.IsTrue(request.IsFaulted);
        Assert.AreEqual(CameraStatus.AwaitingPermission, Preview(ui));
        Assert.AreEqual(0, _camera.Streams.Count);
        Assert.AreEqual(1, _system.Questions, "The preview does not ask in a loop.");
    }
}
