using BydShare.Receiver.Controls;
using Microsoft.Extensions.Logging;

namespace BydShare.Receiver;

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
            })
            .ConfigureMauiHandlers(handlers => handlers.AddHandler<VideoSurface, VideoSurfaceHandler>());

        builder.Services.AddTransient<MainPage>();

#if DEBUG
        builder.Logging.AddDebug();
#endif
        return builder.Build();
    }
}
