using Android.App;
using Android.Content;
using BydShare.Receiver.Mirror;

namespace BydShare.Receiver;

/// <summary>
/// Launches the app at boot so it can auto-connect once the phone's hotspot is joined. On Android 10+ starting an
/// activity from the background needs the "display over other apps" permission (see README).
/// </summary>
[BroadcastReceiver(Name = "com.bydshare.receiver.BootReceiver", Enabled = true, Exported = true)]
[IntentFilter([Intent.ActionBootCompleted, "android.intent.action.QUICKBOOT_POWERON", Intent.ActionMyPackageReplaced])]
public class BootReceiver : BroadcastReceiver
{
    public override void OnReceive(Context? context, Intent? intent)
    {
        if (context == null) return;
        try
        {
            var launch = new Intent(context, typeof(MainActivity)).AddFlags(ActivityFlags.NewTask);
            context.StartActivity(launch);
            BydLog.D($"Launched on {intent?.Action}");
        }
        catch (Exception ex)
        {
            BydLog.E("Boot launch failed", ex);
        }
    }
}
