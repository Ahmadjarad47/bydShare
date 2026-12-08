namespace BydShare.Receiver;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    // The page is resolved lazily in CreateWindow, after InitializeComponent and ApplyPalette have
    // populated the resources it references; resolving it in the constructor crashes at startup.
    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;
        ApplyPalette();
        RequestedThemeChanged += (_, _) => MainThread.BeginInvokeOnMainThread(ApplyPalette);
    }

    protected override Window CreateWindow(IActivationState? activationState) =>
        new(_services.GetRequiredService<MainPage>());

    /// <summary>Night mode: follow the system theme using the raad-ui dark tokens.</summary>
    private void ApplyPalette()
    {
        bool dark = RequestedTheme == AppTheme.Dark;
        Resources["Primary"] = Color.FromArgb(dark ? "#5A9B8F" : "#1F4D3A");
        Resources["OnPrimary"] = Color.FromArgb(dark ? "#04211E" : "#FFFFFF");
        Resources["Accent"] = Color.FromArgb(dark ? "#C9B98C" : "#D9B26F");
        Resources["Surface"] = Color.FromArgb(dark ? "#111E1C" : "#FFFFFF");
        Resources["Border"] = Color.FromArgb(dark ? "#22332F" : "#E4E0D3");
        Resources["TextMain"] = Color.FromArgb(dark ? "#E8ECE9" : "#1C1F1E");
        Resources["TextMuted"] = Color.FromArgb(dark ? "#A3B0AB" : "#5F6662");
    }
}
