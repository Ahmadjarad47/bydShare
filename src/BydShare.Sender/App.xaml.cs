namespace BydShare.Sender;

public partial class App : Application
{
    private readonly IServiceProvider _services;

    // The page is resolved lazily in CreateWindow: resolving it in the constructor would build it
    // before InitializeComponent loads the app resources it references (StaticResource crash).
    public App(IServiceProvider services)
    {
        InitializeComponent();
        UserAppTheme = AppTheme.Light;
        _services = services;
    }

    protected override Window CreateWindow(IActivationState? activationState) =>
        new(_services.GetRequiredService<MainPage>());
}
