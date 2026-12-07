using Android.Content;
using Android.Provider;
using BydShare.Core;
using BydShare.Protocol;
using BydShare.Receiver.Controls;
using BydShare.Receiver.Mirror;

namespace BydShare.Receiver;

public partial class MainPage : ContentPage
{
    private static readonly TimeSpan BarAutoHide = TimeSpan.FromSeconds(4);

    private readonly MirrorClient _client;
    private readonly NetworkWatcher _network;
    private CancellationTokenSource? _runCts;
    private Task _runTask = Task.CompletedTask;
    private CancellationTokenSource? _barCts;
    private int _videoWidth = 16;
    private int _videoHeight = 9;

    private static Context AppContext => Platform.CurrentActivity ?? Android.App.Application.Context;

    public MainPage()
    {
        InitializeComponent();

        HostEntry.Text = ReceiverSettings.LastEndpoint?.ToString()
                         ?? GatewayResolver.Resolve(AppContext) ?? "";
        AudioSwitch.IsToggled = ReceiverSettings.AudioEnabled;

        _client = new MirrorClient(Video, () => ScreenInfo.Get(AppContext));
        _client.StateChanged += (state, message) => MainThread.BeginInvokeOnMainThread(() => OnState(state, message));
        _client.VideoSizeChanged += (w, h) => MainThread.BeginInvokeOnMainThread(() => SetVideoSize(w, h));
        _client.StatsUpdated += s => MainThread.BeginInvokeOnMainThread(() => ShowStats(s));

        Video.TouchReceived += OnVideoTouch;
        Root.SizeChanged += (_, _) => UpdateVideoLayout();
        UpdateVideoLayout();

        _network = new NetworkWatcher(AppContext);
        _network.WifiChanged += () => _client.WakeUp();

        Loaded += (_, _) => StartAuto();
    }

    // ---- connection modes ----

    private void StartAuto()
    {
        var context = AppContext;
        _ = RestartAsync(new AutoTargetProvider(context, new NsdDiscovery(context)));
    }

    private async Task RestartAsync(ITargetProvider provider)
    {
        _runCts?.Cancel();
        try { await _runTask.ConfigureAwait(true); } catch (Exception) { /* previous run ended */ }

        var cts = _runCts = new CancellationTokenSource();
        _runTask = Task.Run(() => _client.RunAsync(provider, cts.Token));
    }

    private void OnConnectClicked(object? sender, EventArgs e)
    {
        var endpoint = Endpoint.Parse(HostEntry.Text);
        if (endpoint == null)
        {
            StatusLabel.Text = "أدخل عنوان الجوال أولاً";
            return;
        }
        _ = RestartAsync(new FixedTargetProvider(endpoint.Value));
    }

    private void OnAutoClicked(object? sender, EventArgs e) => StartAuto();

    private void OnAdvancedClicked(object? sender, EventArgs e) => AdvancedPanel.IsVisible = !AdvancedPanel.IsVisible;

    private void OnAudioToggled(object? sender, ToggledEventArgs e) => ReceiverSettings.AudioEnabled = e.Value;

    private void OnOverlayPermissionClicked(object? sender, EventArgs e)
    {
        var context = AppContext;
        var intent = new Intent(Settings.ActionManageOverlayPermission, Android.Net.Uri.Parse("package:" + context.PackageName))
            .AddFlags(ActivityFlags.NewTask);
        context.StartActivity(intent);
    }

    private void OnState(ConnectionState state, string message)
    {
        StatusLabel.Text = message;
        bool streaming = state == ConnectionState.Streaming;
        Overlay.IsVisible = !streaming;
        EdgeStrip.IsVisible = streaming;
        if (!streaming) ControlBar.IsVisible = false;
    }

    // ---- video layout ----

    private void SetVideoSize(int width, int height)
    {
        _videoWidth = width;
        _videoHeight = height;
        UpdateVideoLayout();
    }

    /// <summary>Letterbox ("Fit"): size the surface to the video's aspect inside the page.</summary>
    private void UpdateVideoLayout()
    {
        var fit = Letterbox.Fit(Root.Width, Root.Height, _videoWidth, _videoHeight);
        if (fit.Width <= 0 || fit.Height <= 0) return;
        Video.WidthRequest = fit.Width;
        Video.HeightRequest = fit.Height;
    }

    private void ShowStats(MirrorStats s)
    {
        DebugLabel.Text = $"RTT {(s.RttMs >= 0 ? s.RttMs + " ms" : "-")} | {s.Fps:0} fps | {s.Width}x{s.Height} {s.Codec} | audio {s.AudioBufferMs} ms";
    }

    private void OnDebugTapped(object? sender, TappedEventArgs e) => DebugLabel.IsVisible = !DebugLabel.IsVisible;

    // ---- touch + navigation bar ----

    private void OnVideoTouch(RawTouch t)
    {
        if (t.Action == TouchAction.Cancel)
        {
            _client.SendTouch(new TouchPayload(TouchAction.Cancel, 0, 0, 0));
            return;
        }
        bool inside = TouchMapper.TryMap(t.X, t.Y, t.ViewWidth, t.ViewHeight, _videoWidth, _videoHeight, out var x, out var y);
        if (!inside && t.Action == TouchAction.Down) return;
        _client.SendTouch(new TouchPayload(t.Action, t.PointerId, x, y));
    }

    private void OnEdgeTapped(object? sender, TappedEventArgs e) => ShowBar();

    private void OnEdgePanned(object? sender, PanUpdatedEventArgs e)
    {
        if (e.StatusType == GestureStatus.Running && e.TotalY < -15) ShowBar();
    }

    private void OnBackClicked(object? sender, EventArgs e) => SendKey(KeyCode.Back);
    private void OnHomeClicked(object? sender, EventArgs e) => SendKey(KeyCode.Home);
    private void OnRecentsClicked(object? sender, EventArgs e) => SendKey(KeyCode.Recents);

    private void SendKey(KeyCode key)
    {
        _client.SendKey(key);
        ShowBar(); // keep it open while the user is using it
    }

    private void ShowBar()
    {
        ControlBar.IsVisible = true;
        _barCts?.Cancel();
        var cts = _barCts = new CancellationTokenSource();
        _ = HideBarLaterAsync(cts.Token);
    }

    private async Task HideBarLaterAsync(CancellationToken ct)
    {
        try
        {
            await Task.Delay(BarAutoHide, ct);
            ControlBar.IsVisible = false;
        }
        catch (OperationCanceledException) { }
    }
}
