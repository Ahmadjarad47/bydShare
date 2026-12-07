namespace BydShare.Sender.Cast;

/// <summary>User settings persisted with MAUI Preferences.</summary>
public static class AppSettings
{
    private const string ListenOnLaunchKey = "listen_on_launch";
    private const string AudioEnabledKey = "audio_enabled";

    /// <summary>Start the lightweight listener when the app opens so the car can connect first.</summary>
    public static bool ListenOnLaunch
    {
        get => Preferences.Default.Get(ListenOnLaunchKey, true);
        set => Preferences.Default.Set(ListenOnLaunchKey, value);
    }

    /// <summary>Send the phone's media audio to the car screen.</summary>
    public static bool AudioEnabled
    {
        get => Preferences.Default.Get(AudioEnabledKey, true);
        set => Preferences.Default.Set(AudioEnabledKey, value);
    }
}
