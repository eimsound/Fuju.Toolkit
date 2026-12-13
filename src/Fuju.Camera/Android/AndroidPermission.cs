[assembly: global::Android.App.UsesPermission(global::Android.Manifest.Permission.Camera)]
[assembly: global::Android.App.UsesFeature("android.hardware.camera.any", Required = false)]

namespace Fuju.Camera.Android;

using global::Android;
using global::Android.App;
using global::Android.Content;
using global::Android.Content.PM;
using global::Android.OS;

/// <summary>
/// The camera permission on Android. Android does not say whether it has asked before, so whether this application
/// asked is kept in its preferences: not granted and never asked is <see cref="CameraPermission.NotDetermined"/>, not
/// granted after asking is <see cref="CameraPermission.Denied"/> (asking again shows the system's dialog until the user
/// has refused twice).
/// </summary>
internal static class AndroidPermission
{
    private const string Preferences = "fuju.camera";
    private const string AskedKey = "asked";
    private static TaskCompletionSource<CameraPermission>? s_pending;

    public static CameraPermission Current
    {
        get
        {
            Context context = Application.Context;
            if (context.CheckSelfPermission(Manifest.Permission.Camera) == Permission.Granted)
                return CameraPermission.Granted;
            return context.GetSharedPreferences(Preferences, FileCreationMode.Private)?.GetBoolean(AskedKey, false) == true
                ? CameraPermission.Denied
                : CameraPermission.NotDetermined;
        }
    }

    /// <summary>Shows the system's dialog from a translucent activity of this package; completes with the answer.</summary>
    public static Task<CameraPermission> RequestAsync()
    {
        CameraPermission now = Current;
        if (now == CameraPermission.Granted)
            return Task.FromResult(now);
        var pending = new TaskCompletionSource<CameraPermission>(TaskCreationOptions.RunContinuationsAsynchronously);
        if (Interlocked.CompareExchange(ref s_pending, pending, null) is { } asking)
            return asking.Task;

        Context context = Application.Context;
        context.GetSharedPreferences(Preferences, FileCreationMode.Private)?.Edit()?.PutBoolean(AskedKey, true)?.Apply();
        new Handler(Looper.MainLooper!).Post(() =>
        {
            try
            {
                Activity? from = AndroidActivities.Current;
                var intent = new Intent(from ?? context, typeof(CameraPermissionActivity));
                if (from is null)
                    intent.AddFlags(ActivityFlags.NewTask);
                (from ?? context).StartActivity(intent);
            }
            catch (Exception)
            {
                Complete();
            }
        });
        return pending.Task;
    }

    /// <summary>Completes the request with the permission as it is now; once.</summary>
    internal static void Complete() => Interlocked.Exchange(ref s_pending, null)?.TrySetResult(Current);
}

/// <summary>An invisible activity that asks for the camera permission and finishes with the answer.</summary>
[Activity(Name = "fuju.camera.CameraPermissionActivity", Theme = "@android:style/Theme.Translucent.NoTitleBar", Exported = false,
    NoHistory = true, ExcludeFromRecents = true)]
internal sealed class CameraPermissionActivity : Activity
{
    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        if (savedInstanceState is null)
            RequestPermissions([Manifest.Permission.Camera], 1);
    }

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        AndroidPermission.Complete();
        Finish();
    }

    protected override void OnDestroy()
    {
        base.OnDestroy();
        if (IsFinishing)
            AndroidPermission.Complete(); // Gone without an answer: the request completes all the same.
    }
}

/// <summary>
/// Follows the application's activities: the one in front, from which the permission activity starts, and whether any
/// is started, which <see cref="CameraLifecycle"/> reports (no started activity: the application is in the background).
/// A started activity also reads the cameras and the permission again, as the user may have changed them in Settings.
/// </summary>
internal sealed class AndroidActivities : global::Java.Lang.Object, Application.IActivityLifecycleCallbacks
{
    private static int s_registered;
    private static int s_started;

    /// <summary>The activity resumed last, until it is destroyed.</summary>
    public static Activity? Current { get; private set; }

    /// <summary>The backend's report that the cameras or the permission may have changed.</summary>
    public static Action? Changed { get; set; }

    /// <summary>Registers with the application, once.</summary>
    public static void Start()
    {
        if (Interlocked.Exchange(ref s_registered, 1) == 0 && Application.Context is Application application)
            application.RegisterActivityLifecycleCallbacks(new AndroidActivities());
    }

    public void OnActivityCreated(Activity activity, Bundle? savedInstanceState)
    {
    }

    public void OnActivityDestroyed(Activity activity)
    {
        if (ReferenceEquals(Current, activity))
            Current = null;
    }

    public void OnActivityPaused(Activity activity)
    {
    }

    public void OnActivityResumed(Activity activity)
    {
        if (activity is not CameraPermissionActivity)
            Current = activity;
    }

    public void OnActivitySaveInstanceState(Activity activity, Bundle outState)
    {
    }

    public void OnActivityStarted(Activity activity)
    {
        if (activity is CameraPermissionActivity)
            return;
        if (++s_started == 1)
            CameraLifecycle.Report(false);
        Changed?.Invoke();
    }

    public void OnActivityStopped(Activity activity)
    {
        if (activity is CameraPermissionActivity)
            return;

        // An activity started before this registered is stopped without having been counted.
        s_started = Math.Max(0, s_started - 1);
        if (s_started == 0)
            CameraLifecycle.Report(true);
    }
}
