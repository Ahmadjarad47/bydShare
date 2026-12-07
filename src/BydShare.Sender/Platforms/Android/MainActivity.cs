using Android;
using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Media.Projection;
using Android.OS;
using Android.Runtime;
using BydShare.Sender.Cast;

namespace BydShare.Sender;

[Activity(Theme = "@style/Maui.SplashTheme", MainLauncher = true, LaunchMode = LaunchMode.SingleTop,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode |
                           ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
public class MainActivity : MauiAppCompatActivity
{
    private const int ProjectionRequestCode = 4101;
    private const int NotificationRequestCode = 4102;

    public static MainActivity? Current { get; private set; }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);
        Current = this;
    }

    protected override void OnDestroy()
    {
        if (ReferenceEquals(Current, this)) Current = null;
        base.OnDestroy();
    }

    /// <summary>Step 1: notification permission (API 33+), step 2: projection consent, step 3: service.</summary>
    public void RequestCast()
    {
        if (OperatingSystem.IsAndroidVersionAtLeast(33) &&
            CheckSelfPermission(Manifest.Permission.PostNotifications) != Permission.Granted)
        {
            RequestPermissions([Manifest.Permission.PostNotifications], NotificationRequestCode);
            return;
        }
        LaunchProjectionConsent();
    }

    public void StopCast() => StopService(new Intent(this, typeof(ScreenCastService)));

    public override void OnRequestPermissionsResult(int requestCode, string[] permissions, [GeneratedEnum] Permission[] grantResults)
    {
        base.OnRequestPermissionsResult(requestCode, permissions, grantResults);
        // The foreground service works without the notification permission (it is just less visible), so continue either way.
        if (requestCode == NotificationRequestCode) LaunchProjectionConsent();
    }

#pragma warning disable CS0672, CA1422 // OnActivityResult is the simplest hook for the projection consent intent
    protected override void OnActivityResult(int requestCode, Result resultCode, Intent? data)
    {
        base.OnActivityResult(requestCode, resultCode, data);
        if (requestCode != ProjectionRequestCode) return;

        if (resultCode == Result.Ok && data != null)
        {
            ProjectionGrant.Set((int)resultCode, data);
            // Projection is obtained inside the service AFTER startForeground (required on Android 14+).
            StartForegroundService(new Intent(this, typeof(ScreenCastService)));
        }
        else
        {
            CastStatus.Set(CastState.Idle, "تم رفض إذن التقاط الشاشة");
        }
    }
#pragma warning restore CS0672, CA1422

    private void LaunchProjectionConsent()
    {
        var manager = (MediaProjectionManager)GetSystemService(MediaProjectionService)!;
        StartActivityForResult(manager.CreateScreenCaptureIntent(), ProjectionRequestCode);
    }
}
