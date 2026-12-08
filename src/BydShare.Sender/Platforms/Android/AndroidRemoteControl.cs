using Android.Content;
using Android.Media;

namespace BydShare.Sender.Cast;

/// <summary>
/// Launches apps and changes volume on behalf of the receiver. Launching from the background relies on the
/// accessibility service context and/or the "display over other apps" permission (see README).
/// </summary>
internal sealed class AndroidRemoteControl : IRemoteControl
{
    private static Context AppContext => Android.App.Application.Context;

    public IReadOnlyList<string> InstalledPackages(IEnumerable<string> candidates)
    {
        var pm = AppContext.PackageManager!;
        // Visibility of these packages is declared with <queries> in the manifest.
        return candidates.Where(p => pm.GetLaunchIntentForPackage(p) != null).ToList();
    }

    public void LaunchApp(string package)
    {
        var intent = AppContext.PackageManager!.GetLaunchIntentForPackage(package);
        if (intent == null)
        {
            BydLog.W($"Cannot launch {package}: not installed");
            return;
        }
        intent.AddFlags(ActivityFlags.NewTask | ActivityFlags.ResetTaskIfNeeded);
        try
        {
            (BydAccessibilityService.Instance ?? AppContext).StartActivity(intent);
        }
        catch (Exception ex)
        {
            BydLog.E($"Launching {package} failed", ex);
        }
    }

    public void AdjustVolume(bool up)
    {
        try
        {
            var audio = (AudioManager)AppContext.GetSystemService(Context.AudioService)!;
            audio.AdjustStreamVolume(Android.Media.Stream.Music, up ? Adjust.Raise : Adjust.Lower, VolumeNotificationFlags.ShowUi);
        }
        catch (Exception ex)
        {
            // e.g. Do Not Disturb can refuse volume changes
            BydLog.W($"Volume change failed: {ex.Message}");
        }
    }
}
