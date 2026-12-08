using BydShare.Core;
using BydShare.Protocol;
using BydShare.Sender.Cast;

namespace BydShare.Sender;

public partial class MainPage : ContentPage
{
    private readonly ICastController _cast;
    private static readonly (string Label, QualityPreset Value)[] Qualities =
    [
        ("تلقائي", QualityPreset.Auto), ("عالية", QualityPreset.High),
        ("متوازنة", QualityPreset.Balanced), ("توفير", QualityPreset.Saver),
    ];

    private static readonly (string Label, int Minutes)[] AutoStops =
    [
        ("بدون", 0), ("5 دقائق", 5), ("10 دقائق", 10), ("30 دقيقة", 30),
    ];

    private bool _refreshing;

    public MainPage(ICastController cast)
    {
        InitializeComponent();
        _cast = cast;
        PortLabel.Text = $"المنفذ: {ProtocolConstants.DefaultPort}";
        QualityPicker.ItemsSource = Qualities.Select(q => q.Label).ToList();
        AutoStopPicker.ItemsSource = AutoStops.Select(a => a.Label).ToList();
        Refresh();
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        _cast.StateChanged += OnStateChanged;
        Refresh(); // also re-checks the accessibility state after returning from Settings
    }

    protected override void OnDisappearing()
    {
        _cast.StateChanged -= OnStateChanged;
        base.OnDisappearing();
    }

    private void OnStateChanged() => MainThread.BeginInvokeOnMainThread(Refresh);

    private void OnToggleClicked(object? sender, EventArgs e)
    {
        if (_cast.State is CastState.WaitingForClient or CastState.Streaming) _cast.Stop();
        else _cast.Start();
    }

    private void OnAccessibilityClicked(object? sender, EventArgs e) => _cast.OpenAccessibilitySettings();

    private void OnAppInfoClicked(object? sender, EventArgs e) => _cast.OpenAppInfo();

    private void OnAudioToggled(object? sender, ToggledEventArgs e)
    {
        if (!_refreshing) _cast.AudioEnabled = e.Value;
    }

    private void OnListenToggled(object? sender, ToggledEventArgs e)
    {
        if (!_refreshing) _cast.ListenOnLaunch = e.Value;
    }

    /// <summary>"ap0: 192.168.43.1" -> "http://192.168.43.1:27184".</summary>
    private static string WebUrl(string address)
    {
        var ip = address[(address.LastIndexOf(' ') + 1)..];
        return $"http://{ip}:{ProtocolConstants.WebPort}{Environment.NewLine}https://{ip}:{ProtocolConstants.WebSecurePort}";
    }

    private void OnNotificationsClicked(object? sender, EventArgs e) => _cast.OpenNotificationSettings();

    private void OnSettingsToggleClicked(object? sender, EventArgs e) => SettingsPanel.IsVisible = !SettingsPanel.IsVisible;

    private void OnQualityChanged(object? sender, EventArgs e)
    {
        if (!_refreshing && QualityPicker.SelectedIndex >= 0) _cast.Quality = Qualities[QualityPicker.SelectedIndex].Value;
    }

    private void OnAutoStopChanged(object? sender, EventArgs e)
    {
        if (!_refreshing && AutoStopPicker.SelectedIndex >= 0) _cast.AutoStopMinutes = AutoStops[AutoStopPicker.SelectedIndex].Minutes;
    }

    private void OnLandscapeToggled(object? sender, ToggledEventArgs e)
    {
        if (!_refreshing) _cast.ForceLandscape = e.Value;
    }

    private void OnAwakeToggled(object? sender, ToggledEventArgs e)
    {
        if (!_refreshing) _cast.KeepAwake = e.Value;
    }

    private void OnOverlayClicked(object? sender, EventArgs e) => _cast.OpenOverlaySettings();

    private void Refresh()
    {
        _refreshing = true;
        try
        {
            bool projecting = _cast.State is CastState.WaitingForClient or CastState.Streaming;
            StatusLabel.Text = _cast.StatusMessage;
            ToggleButton.Text = projecting ? "أوقف البث" : "ابدأ البث";
            ToggleButton.BackgroundColor = (Color)Application.Current!.Resources[projecting ? "Danger" : "Primary"];

            var addresses = _cast.GetLocalAddresses();
            NotificationCard.IsVisible = !_cast.NotificationsEnabled;
            AddressLabel.Text = addresses.Count == 0 ? "لا يوجد اتصال شبكة" : string.Join(Environment.NewLine, addresses);
            WebLabel.Text = addresses.Count == 0 ? "-" : string.Join(Environment.NewLine, addresses.Select(WebUrl));

            bool accessibility = _cast.IsAccessibilityEnabled;
            AccessibilityLabel.Text = accessibility ? "مفعّل — يمكن التحكم من الشاشة" : "غير مفعّل — فعّل خدمة BydShare";
            AccessibilityButton.IsVisible = !accessibility;
            RestrictedHint.IsVisible = !accessibility;
            AppInfoButton.IsVisible = !accessibility;

            AudioSwitch.IsToggled = _cast.AudioEnabled;
            ListenSwitch.IsToggled = _cast.ListenOnLaunch;

            QualityPicker.SelectedIndex = Array.FindIndex(Qualities, q => q.Value == _cast.Quality);
            AutoStopPicker.SelectedIndex = Array.FindIndex(AutoStops, a => a.Minutes == _cast.AutoStopMinutes);
            LandscapeSwitch.IsToggled = _cast.ForceLandscape;
            AwakeSwitch.IsToggled = _cast.KeepAwake;
            OverlayButton.IsVisible = !_cast.CanDrawOverlays;
        }
        finally
        {
            _refreshing = false;
        }
    }
}
