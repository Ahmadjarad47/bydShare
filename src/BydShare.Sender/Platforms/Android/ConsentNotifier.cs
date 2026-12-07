using Android.App;
using Android.Content;

namespace BydShare.Sender.Cast;

/// <summary>High-priority heads-up notification: "screen connected, tap to start casting" (one tap to consent).</summary>
internal sealed class ConsentNotifier(Context context)
{
    public const string ActionRequestCast = "com.bydshare.sender.REQUEST_CAST";
    public const string ChannelId = "bydshare_connect";
    public const int NotificationId = 4202;

    public static void EnsureChannel(Context context)
    {
        var manager = (NotificationManager)context.GetSystemService(Context.NotificationService)!;
        var channel = new NotificationChannel(ChannelId, "BydShare - اتصال الشاشة", NotificationImportance.High)
        {
            Description = "تنبيه عند اتصال شاشة السيارة لبدء البث",
        };
        manager.CreateNotificationChannel(channel);
    }

    public void ShowConsentNeeded()
    {
        EnsureChannel(context);
        var intent = new Intent(context, typeof(MainActivity))
            .SetAction(ActionRequestCast)
            .SetFlags(ActivityFlags.NewTask | ActivityFlags.SingleTop | ActivityFlags.ClearTop);
        var pending = PendingIntent.GetActivity(context, 2, intent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);

        var notification = new Notification.Builder(context, ChannelId)
            .SetContentTitle("BydShare")
            .SetContentText("الشاشة متصلة — اضغط لبدء البث")
            .SetSmallIcon(Android.Resource.Drawable.IcMediaPlay)
            .SetContentIntent(pending)
            .SetAutoCancel(true)
            .SetCategory(Notification.CategoryCall)
            .Build();

        ((NotificationManager)context.GetSystemService(Context.NotificationService)!).Notify(NotificationId, notification);
    }

    public void Cancel() =>
        ((NotificationManager)context.GetSystemService(Context.NotificationService)!).Cancel(NotificationId);
}
