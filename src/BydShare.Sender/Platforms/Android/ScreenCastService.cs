using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Media.Projection;
using Android.OS;
using BydShare.Core;
using BydShare.Core.Web;

namespace BydShare.Sender.Cast;

/// <summary>
/// Foreground service with two levels:
/// <list type="bullet">
/// <item>Listening: only the TCP listener + NSD advert run (FGS type connectedDevice), so the car can connect
/// first and trigger the "tap to start" notification.</item>
/// <item>Casting: after the user consents, the service is promoted to type mediaProjection (+ connectedDevice),
/// holds the projection and the single VirtualDisplay. Both stay alive between receiver connections; if the
/// receiver stays away longer than the configured time the projection is released again.</item>
/// </list>
/// </summary>
[Service(Exported = false, ForegroundServiceType = ForegroundService.TypeMediaProjection | ForegroundService.TypeConnectedDevice)]
public class ScreenCastService : Service
{
    public const string ActionStop = "com.bydshare.sender.STOP";
    public const string ActionListen = "com.bydshare.sender.LISTEN";
    private const string ChannelId = "bydshare_cast";
    private const int NotificationId = 4201;
    private static readonly TimeSpan IdleCheckInterval = TimeSpan.FromSeconds(15);

    private readonly AsyncGate<ProjectionContext> _gate = new();
    private readonly Handler _main = new(Looper.MainLooper!);
    private MediaProjection? _projection;
    private ProjectionCallback? _callback;
    private VirtualDisplayHost? _display;
    private StreamServer? _server;
    private NsdRegistrar? _nsd;
    private ConsentNotifier? _consent;
    private ScreenChangeWatcher? _screenWatcher;
    private CastOverlay? _overlay;
    private CastWakeLock? _wakeLock;
    private DisconnectWatchdog? _watchdog;
    private Timer? _idleTimer;
    private CancellationTokenSource? _cts;
    private Task? _serverTask;

    public override IBinder? OnBind(Intent? intent) => null;

    public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
    {
        switch (intent?.Action)
        {
            case ActionStop:
                StopSelf();
                return StartCommandResult.NotSticky;

            case ActionListen:
                StartInForeground(ForegroundService.TypeConnectedDevice, "جاهز لاتصال الشاشة");
                EnsureListener();
                return StartCommandResult.NotSticky;

            default:
                // Android 14+: startForeground (with the mediaProjection type) MUST precede getMediaProjection.
                StartInForeground(ForegroundService.TypeMediaProjection | ForegroundService.TypeConnectedDevice, "بث الشاشة نشط");
                EnsureListener();
                try
                {
                    BeginProjection();
                }
                catch (Exception ex)
                {
                    BydLog.E("Failed to start projection", ex);
                    EndProjection();
                    CastStatus.Set(CastState.Listening, "تعذّر بدء التقاط الشاشة");
                }
                return StartCommandResult.NotSticky;
        }
    }

    private void StartInForeground(ForegroundService type, string text)
    {
        var channel = new NotificationChannel(ChannelId, "BydShare", NotificationImportance.Low);
        ((NotificationManager)GetSystemService(NotificationService)!).CreateNotificationChannel(channel);

        var openIntent = new Intent(this, typeof(MainActivity)).SetFlags(ActivityFlags.SingleTop);
        var open = PendingIntent.GetActivity(this, 0, openIntent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);
        var stopIntent = new Intent(this, typeof(ScreenCastService)).SetAction(ActionStop);
        var stop = PendingIntent.GetService(this, 1, stopIntent, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent);

        var notification = new Notification.Builder(this, ChannelId)
            .SetContentTitle("BydShare")
            .SetContentText(text)
            .SetSmallIcon(Android.Resource.Drawable.IcMediaPlay)
            .SetContentIntent(open)
            .SetOngoing(true)
            .AddAction(new Notification.Action.Builder(null, "إيقاف", stop).Build())
            .Build();

        StartForeground(NotificationId, notification, type);
    }

    private void EnsureListener()
    {
        if (_serverTask != null) return;

        _consent = new ConsentNotifier(this);
        _screenWatcher = new ScreenChangeWatcher(this);
        _wakeLock = new CastWakeLock(this);
        var session = new ClientSession(() => ScreenMetrics.Get(this), new AccessibilityInjectorProxy(),
            new AndroidRemoteControl(), _screenWatcher);
        var tlsPath = Path.Combine(FilesDir!.AbsolutePath, "web-tls.pfx");
        _server = new StreamServer(session, _gate, _consent.ShowConsentNeeded, new AndroidAssetSource(),
            () => SelfSignedCertificate.LoadOrCreate(tlsPath));
        _server.SessionStarted += OnReceiverConnected;
        _server.SessionEnded += OnReceiverLeft;

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        var server = _server;
        _serverTask = Task.Run(() => server.RunAsync(ct), CancellationToken.None);
        _ = _serverTask.ContinueWith(t => BydLog.E("Stream server stopped unexpectedly", t.Exception?.GetBaseException()),
            TaskContinuationOptions.OnlyOnFaulted);

        _nsd = new NsdRegistrar(this);
        _nsd.Register(BydShare.Protocol.ProtocolConstants.DefaultPort);
        CastStatus.Set(CastState.Listening, "جاهز — بانتظار الشاشة (أو اضغط ابدأ البث)");
    }

    private void BeginProjection()
    {
        // A fresh consent replaces an existing projection. When there is none, do NOT end anything: a receiver that
        // connected first is waiting for exactly this grant and must not be aborted.
        if (_projection != null) EndProjection();

        var grant = ProjectionGrant.Take() ?? throw new InvalidOperationException("No projection consent available");
        var manager = (MediaProjectionManager)GetSystemService(MediaProjectionService)!;
        _projection = manager.GetMediaProjection(grant.ResultCode, grant.Data)
                      ?? throw new InvalidOperationException("GetMediaProjection returned null");

        // Callback must be registered before createVirtualDisplay (Android 14+).
        _callback = new ProjectionCallback(() => _main.Post(OnProjectionStopped));
        _projection.RegisterCallback(_callback, _main);

        _display = VirtualDisplayHost.Create(_projection, ScreenMetrics.Get(this));
        _consent?.Cancel();

        _overlay = new CastOverlay(this);
        _overlay.Show(AppSettings.ForceLandscape, AppSettings.KeepAwake);

        _watchdog = new DisconnectWatchdog(TimeSpan.FromMinutes(AppSettings.AutoStopMinutes));
        _watchdog.Arm(DateTime.UtcNow);
        _idleTimer = new Timer(_ => _main.Post(CheckIdle), null, IdleCheckInterval, IdleCheckInterval);

        _gate.Set(new ProjectionContext(_projection, _display));
        CastStatus.Set(CastState.WaitingForClient, "بانتظار اتصال شاشة السيارة…");
    }

    private void OnReceiverConnected()
    {
        _watchdog?.ClientConnected();
        _wakeLock?.Update(streaming: true);
    }

    private void OnReceiverLeft()
    {
        _watchdog?.Arm(DateTime.UtcNow);
        _wakeLock?.Update(streaming: false);
    }

    /// <summary>Releases an idle projection (and its overlay / wake lock) but keeps listening.</summary>
    private void CheckIdle()
    {
        if (_watchdog?.IsExpired(DateTime.UtcNow) != true) return;
        BydLog.D("Receiver away too long: releasing screen capture");
        OnProjectionStopped();
    }

    private void OnProjectionStopped()
    {
        if (_projection == null) return;
        EndProjection();
        StartInForeground(ForegroundService.TypeConnectedDevice, "جاهز لاتصال الشاشة");
        CastStatus.Set(CastState.Listening, "توقف التقاط الشاشة — اضغط ابدأ البث للمتابعة");
    }

    private void EndProjection()
    {
        _idleTimer?.Dispose();
        _idleTimer = null;
        _watchdog?.Disarm();
        _wakeLock?.Update(streaming: false);
        _overlay?.Dispose();
        _overlay = null;

        _gate.Clear();
        _server?.AbortSession();
        _display?.Dispose();
        _display = null;

        if (_projection != null)
        {
            if (_callback != null) _projection.UnregisterCallback(_callback);
            _projection.Stop();
            _projection.Dispose();
            _projection = null;
        }
        _callback = null;
    }

    public override void OnDestroy()
    {
        BydLog.D("Service destroying");
        try { _cts?.Cancel(); } catch (ObjectDisposedException) { }
        try { _serverTask?.Wait(TimeSpan.FromSeconds(3)); } catch (Exception) { /* cancellation */ }

        EndProjection();
        _wakeLock?.Dispose();
        _wakeLock = null;
        _screenWatcher?.Dispose();
        _screenWatcher = null;
        _nsd?.Dispose();
        _nsd = null;
        _consent?.Cancel();
        _cts?.Dispose();
        _cts = null;
        _serverTask = null;
        _server = null;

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
