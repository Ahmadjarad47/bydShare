using BydShare.Protocol;
using BydShare.Receiver.Controls;
using BydShare.Receiver.Mirror;

namespace BydShare.Receiver;

public partial class MainPage : ContentPage
{
    private const string HostPreferenceKey = "host";

    private readonly MirrorClient _client;
    private CancellationTokenSource? _cts;
    private int _videoWidth = 16;
    private int _videoHeight = 9;

    public MainPage()
    {
        InitializeComponent();

        var context = Platform.CurrentActivity ?? Android.App.Application.Context;
        HostEntry.Text = Preferences.Default.Get(HostPreferenceKey, GatewayResolver.Resolve(context) ?? "");

        _client = new MirrorClient(Video, () => ScreenInfo.Get(Platform.CurrentActivity ?? Android.App.Application.Context));
        _client.StateChanged += (state, message) => MainThread.BeginInvokeOnMainThread(() => OnState(state, message));
        _client.VideoSizeChanged += (w, h) => MainThread.BeginInvokeOnMainThread(() => SetVideoSize(w, h));
        _client.StatsUpdated += s => MainThread.BeginInvokeOnMainThread(() => ShowStats(s));

        Root.SizeChanged += (_, _) => UpdateVideoLayout();
        UpdateVideoLayout();
    }

    private void OnConnectClicked(object? sender, EventArgs e)
    {
        if (_cts != null) return;

        var (host, port) = ParseHost(HostEntry.Text);
        if (string.IsNullOrWhiteSpace(host))
        {
            StatusLabel.Text = "أدخل عنوان الجوال أولاً";
            return;
        }
        Preferences.Default.Set(HostPreferenceKey, HostEntry.Text.Trim());

        _cts = new CancellationTokenSource();
        var ct = _cts.Token;
        ConnectButton.IsEnabled = false;
        _ = Task.Run(() => _client.RunAsync(host, port, ct));
    }

    private static (string Host, int Port) ParseHost(string? text)
    {
        var value = (text ?? "").Trim();
        int colon = value.LastIndexOf(':');
        if (colon > 0 && int.TryParse(value[(colon + 1)..], out var port)) return (value[..colon], port);
        return (value, ProtocolConstants.DefaultPort);
    }

    private void OnState(ConnectionState state, string message)
    {
        StatusLabel.Text = message;
        Overlay.IsVisible = state != ConnectionState.Streaming;
        if (state == ConnectionState.Idle)
        {
            _cts?.Dispose();
            _cts = null;
            ConnectButton.IsEnabled = true;
        }
    }

    private void SetVideoSize(int width, int height)
    {
        _videoWidth = width;
        _videoHeight = height;
        UpdateVideoLayout();
    }

    /// <summary>Letterbox ("Fit"): size the surface to the video's aspect inside the page.</summary>
    private void UpdateVideoLayout()
    {
        var (w, h) = AspectFit.Compute(Root.Width, Root.Height, _videoWidth, _videoHeight);
        if (w <= 0 || h <= 0) return;
        Video.WidthRequest = w;
        Video.HeightRequest = h;
    }

    private void ShowStats(MirrorStats s)
    {
        DebugLabel.Text = $"RTT {(s.RttMs >= 0 ? s.RttMs + " ms" : "-")} | {s.Fps:0} fps | {s.Width}x{s.Height} {s.Codec}";
    }

    private void OnDebugTapped(object? sender, TappedEventArgs e) => DebugLabel.IsVisible = !DebugLabel.IsVisible;
}
