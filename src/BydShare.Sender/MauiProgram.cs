using BydShare.Sender.Cast;
using Microsoft.Extensions.Logging;

namespace BydShare.Sender;

public static class MauiProgram
{
    public static MauiApp CreateMauiApp()
    {
        var builder = MauiApp.CreateBuilder();
        builder
            .UseMauiApp<App>()
            .ConfigureFonts(fonts =>
            {
                fonts.AddFont("IBMPlexSansArabic_400Regular.ttf", "Plex");
                fonts.AddFont("IBMPlexSansArabic_600SemiBold.ttf", "PlexSemi");
            });

        builder.Services.AddSingleton<ICastController, AndroidCastController>();
        builder.Services.AddTransient<MainPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif
        return builder.Build();
    }
}
