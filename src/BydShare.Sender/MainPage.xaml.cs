using BydShare.Protocol;
using BydShare.Sender.Cast;

namespace BydShare.Sender;

public partial class MainPage : ContentPage
{
    private readonly ICastController _cast;
    private bool _refreshing;

    public MainPage(ICastController cast)
    {
        InitializeComponent();
        _cast = cast;
        PortLabel.Text = $"المنفذ: {ProtocolConstants.DefaultPort}";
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

    private void OnAudioToggled(object? sender, ToggledEventArgs e)
    {
        if (!_refreshing) _cast.AudioEnabled = e.Value;
    }

    private void OnListenToggled(object? sender, ToggledEventArgs e)
    {
        if (!_refreshing) _cast.ListenOnLaunch = e.Value;
    }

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
            AddressLabel.Text = addresses.Count == 0 ? "لا يوجد اتصال شبكة" : string.Join(Environment.NewLine, addresses);

            bool accessibility = _cast.IsAccessibilityEnabled;
            AccessibilityLabel.Text = accessibility ? "مفعّل — يمكن التحكم من الشاشة" : "غير مفعّل — فعّل خدمة BydShare";
            AccessibilityButton.IsVisible = !accessibility;

            AudioSwitch.IsToggled = _cast.AudioEnabled;
            ListenSwitch.IsToggled = _cast.ListenOnLaunch;
        }
        finally
        {
            _refreshing = false;
        }
    }
}
