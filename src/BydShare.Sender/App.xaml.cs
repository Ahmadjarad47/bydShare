using BydShare.Core.Branding;

namespace BydShare.Sender;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    // The page is resolved lazily in CreateWindow: resolving it in the constructor would build it
    // before InitializeComponent loads the app resources it references (StaticResource crash).
    public App(IServiceProvider services)
    {
        InitializeComponent();
        _services = services;
        ApplyPalette();
        RequestedThemeChanged += (_, _) => MainThread.BeginInvokeOnMainThread(ApplyPalette);
    }

    protected override Window CreateWindow(IActivationState? activationState) =>
        new(_services.GetRequiredService<MainPage>());

    /// <summary>Follows the system light/dark setting using the raad-ui tokens.</summary>
    private void ApplyPalette()
    {
        foreach (var (key, hex) in Palette.For(RequestedTheme == AppTheme.Dark))
            Resources[key] = Color.FromArgb(hex);
    }
}
