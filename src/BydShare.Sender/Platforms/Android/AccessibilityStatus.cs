using Android.Content;
using Android.Provider;

namespace BydShare.Sender.Cast;

internal static class AccessibilityStatus
{
    public static bool IsEnabled(Context context)
    {
        var enabled = Settings.Secure.GetString(context.ContentResolver, Settings.Secure.EnabledAccessibilityServices);
        return enabled?.Contains(context.PackageName + "/", StringComparison.OrdinalIgnoreCase) == true;
    }
}
