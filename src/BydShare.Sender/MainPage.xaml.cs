using BydShare.Protocol;
using BydShare.Sender.Cast;

namespace BydShare.Sender;

public partial class MainPage : ContentPage
{
    private readonly ICastController _cast;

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
        Refresh();
    }

    protected override void OnDisappearing()
    {
        _cast.StateChanged -= OnStateChanged;
        base.OnDisappearing();
    }

    private void OnStateChanged() => MainThread.BeginInvokeOnMainThread(Refresh);

    private void OnToggleClicked(object? sender, EventArgs e)
    {
        if (_cast.State == CastState.Idle) _cast.Start();
        else _cast.Stop();
    }

    private void Refresh()
    {
        var active = _cast.State != CastState.Idle;
        StatusLabel.Text = _cast.StatusMessage;
        ToggleButton.Text = active ? "أوقف البث" : "ابدأ البث";
        ToggleButton.BackgroundColor = (Color)Application.Current!.Resources[active ? "Danger" : "Primary"];

        var addresses = _cast.GetLocalAddresses();
        AddressLabel.Text = addresses.Count == 0 ? "لا يوجد اتصال شبكة" : string.Join(Environment.NewLine, addresses);
    }
}
