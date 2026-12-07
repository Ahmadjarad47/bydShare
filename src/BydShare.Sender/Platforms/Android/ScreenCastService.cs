using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Media.Projection;
using Android.OS;

namespace BydShare.Sender.Cast;

/// <summary>
/// Foreground service (type mediaProjection) that owns the projection, the virtual display and the TCP server.
/// The projection and listener stay alive between receiver connections, so reconnecting needs no new consent.
/// </summary>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeMediaProjection)]
public class ScreenCastService : Service
{
    public const string ActionStop = "com.bydshare.sender.STOP";
    private const string ChannelId = "bydshare_cast";
    private const int NotificationId = 4201;

    private MediaProjection? _projection;
    private ProjectionCallback? _callback;
    private VirtualDisplayHost? _display;
    private CancellationTokenSource? _cts;
    private Task? _serverTask;

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        if (intent?.Action == ActionStop)
        {
            StopSelf();
            return StartCommandResult.NotSticky;
        }
        if (_serverTask != null) return StartCommandResult.NotSticky; // already running

        // Android 14+: startForeground (with the mediaProjection type) MUST precede getMediaProjection.
        StartInForeground();

        try
        {
            BeginProjection();
        }
        catch (Exception ex)
        {
            BydLog.E("Failed to start projection", ex);
            CastStatus.Set(CastState.Idle, "تعذّر بدء التقاط الشاشة");
            StopSelf();
            return StartCommandResult.NotSticky;
        }
        return StartCommandResult.NotSticky;
    }

    private void StartInForeground()
    {
        var channel = new NotificationChannel(ChannelId, "BydShare", NotificationImportance.Low);
        ((NotificationManager)GetSystemService(NotificationService)!).CreateNotificationChannel(channel);

        var openIntent = new Intent(this, typeof(MainActivity)).SetFlags(ActivityFlags.SingleTop);
        var open = PendingIntent.GetActivity(this, 0, openIntent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        var stopIntent = new Intent(this, typeof(ScreenCastService)).SetAction(ActionStop);
        var stop = PendingIntent.GetService(this, 1, stopIntent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);

        var notification = new Notification.Builder(this, ChannelId)
            .SetContentTitle("BydShare")
            .SetContentText("بث الشاشة نشط")
            .SetSmallIcon(Android.Resource.Drawable.IcMediaPlay)
            .SetContentIntent(open)
            .SetOngoing(true)
            .AddAction(new Notification.Action.Builder(null, "إيقاف", stop).Build())
            .Build();

        StartForeground(NotificationId, notification, ForegroundService.TypeMediaProjection);
    }

    private void BeginProjection()
    {
        var grant = ProjectionGrant.Take() ?? throw new InvalidOperationException("No projection consent available");
        var manager = (MediaProjectionManager)GetSystemService(MediaProjectionService)!;
        _projection = manager.GetMediaProjection(grant.ResultCode, grant.Data)
                      ?? throw new InvalidOperationException("GetMediaProjection returned null");

        // Callback must be registered before createVirtualDisplay (Android 14+).
        _callback = new ProjectionCallback(() => new Handler(Looper.MainLooper!).Post(StopSelf));
        _projection.RegisterCallback(_callback, new Handler(Looper.MainLooper!));

        var screen = ScreenMetrics.Get(this);
        _display = VirtualDisplayHost.Create(_projection, screen);

        var server = new StreamServer(new ClientSession(_display, screen, new NullInputInjector()));
        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        _serverTask = Task.Run(() => server.RunAsync(ct), CancellationToken.None);
    }

    public override void OnDestroy()
    {
        BydLog.D("Service destroying");
        try { _cts?.Cancel(); } catch (ObjectDisposedException) { }
        try { _serverTask?.Wait(TimeSpan.FromSeconds(3)); } catch (Exception) { /* cancellation */ }

        _display?.Dispose();
        _display = null;

        if (_projection != null)
        {
            if (_callback != null) _projection.UnregisterCallback(_callback);
            _projection.Stop();
            _projection.Dispose();
            _projection = null;
        }
        _cts?.Dispose();
        _cts = null;
        _serverTask = null;

        CastStatus.Set(CastState.Idle, "متوقف");
        base.OnDestroy();
    }

    private sealed class ProjectionCallback(Action onStop) : MediaProjection.Callback
    {
        public override void OnStop()
        {
            BydLog.D("MediaProjection stopped by the system/user");
            onStop();
        }
    }
}
